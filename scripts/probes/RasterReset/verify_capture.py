"""Project saved emulator events to digital CSVs and verify the pin decoder."""

import argparse
import csv
import json
from collections import defaultdict
from pathlib import Path

from analyze import label_bursts, load_events
from decode_capture import CHANNELS, decode


CPU_HZ = 28_375_160 / 4
TICKS_PER_CLOCK = 8  # Synthetic subcycle timing for staggered signal edges.


def project(path, events, e_origin=0, omit_refresh=None, missing_e=False, reset_clock=0):
    transitions = defaultdict(dict)

    def set_pins(clock, tick, **pins):
        transitions[clock * TICKS_PER_CLOCK + tick].update(pins)

    reads = [event for event in events if event.kind == "READ"]
    end = reads[-1].cpu_clock + 500
    set_pins(reset_clock, 0, RST=1)
    for clock in range(-24, end + 1):
        set_pins(clock, 0, **{"7M": 1})
        set_pins(clock, 4, **{"7M": 0})
        if not missing_e:
            phase = (clock - e_origin) % 10
            if phase in (0, 4):
                set_pins(clock, 1, E=int(phase == 0))

    for event in events:
        clock = event.cpu_clock
        if clock > end:
            break
        if event.kind != "REFRESH":
            continue
        if event.tag == 0:
            set_pins(clock + 18, 2, HSYNC=0)
            set_pins(clock + 35, 2, HSYNC=1)
        if clock == omit_refresh:
            continue
        set_pins(clock, 2, RAS0=0)
        set_pins(clock, 3, RAS1=0)
        set_pins(clock + 1, 0, RAS0=1, RAS1=1)

    # Give recognition both an earlier acknowledged overlay-vector read and
    # an A21-high ROM access before the real beam reads. These bus strobes
    # and their subcycle offsets are fixture encoding, not emulator pin traces.
    set_pins(2, 1, A21=0, AS=0)
    set_pins(3, 0, DTACK=0)
    set_pins(4, 0, AS=1, DTACK=1)
    clock = reads[0].cpu_clock - 6
    set_pins(clock, 0, A21=1, AS=0)
    set_pins(clock + 1, 0, DTACK=0)
    set_pins(clock + 2, 0, AS=1, DTACK=1)

    for read in reads:
        clock = read.cpu_clock
        set_pins(clock - 1, 0, A21=0, AS=0)
        data = {f"D{bit}": (read.value >> bit) & 1 for bit in (0, *range(8, 16))}
        set_pins(clock, 0, DTACK=0, **data)
        # Clear the bus at the same timestamp as /AS release to exercise the
        # requirement to use the last acknowledged sample.
        set_pins(clock, 6, AS=1, DTACK=1, **dict.fromkeys(data, 0))

    # A two-RAS cycle with delayed CAS must not enter the refresh train.
    set_pins(70, 2, RAS0=0, RAS1=0)
    set_pins(70, 4, CASU=0)
    set_pins(71, 0, RAS0=1, RAS1=1, CASU=1)

    state = dict.fromkeys(CHANNELS, 0)
    state.update(HSYNC=1, RAS0=1, RAS1=1, CASL=1, CASU=1, AS=1, DTACK=1)
    with path.open("w", newline="", encoding="utf-8-sig") as output:
        writer = csv.writer(output)
        writer.writerow(("Time [s]", *(f"/{name}" if name in
                          ("RST", "HSYNC", "RAS0", "RAS1", "CASL", "CASU", "AS", "DTACK") else name
                          for name in CHANNELS)))
        for tick in sorted(transitions):
            state.update(transitions[tick])
            writer.writerow((f"{tick / (TICKS_PER_CLOCK * CPU_HZ):.13f}",
                             *(state[name] for name in CHANNELS)))


def verify(root, output):
    output.mkdir(parents=True, exist_ok=True)
    runs = (("lightweight", root / "native.csv", 454),
            ("winuae-jim-power", root / "winuae/winuaelog.txt", 6),
            ("winuae-early", root / "winuae-early/winuaelog.txt", 6))
    results = {}
    for name, trace, expected_delay in runs:
        events = load_events(trace)
        reference, _, _, _ = label_bursts(events)
        assert reference[0].cpu_clock == expected_delay
        for origin in (0, 3):
            path = output / f"{name}-e{origin}.csv"
            project(path, events, e_origin=origin)
            result = decode(path)
            phase = result["e_at_first_vpos1_refresh"]
            assert result["delay_cpu_clocks"] == expected_delay, result
            assert abs(result["delay_us"] * CPU_HZ / 1e6 - expected_delay - 0.25) < 1e-4, result
            assert phase["cpu_clock_phase"] == (expected_delay - origin) % 10, result
            assert phase["cck_phase"] == phase["cpu_clock_phase"] // 2, result
            assert phase["level"] == int(phase["cpu_clock_phase"] < 4), result
            assert result["e_at_reset_release"]["cpu_clock_phase"] == (-origin - 1) % 10, result
            results[f"{name}-e{origin}"] = result
            print(f"{name}, projected E origin {origin}: {expected_delay} CPU clocks, E phase {phase['cpu_clock_phase']}")

    events = load_events(runs[1][1])
    path = output / "reset-within-vpos1-burst.csv"
    project(path, events, reset_clock=8)
    result = decode(path)
    assert result["first_vpos1_refresh_s"] == result["vpos1_burst_s"][0], result
    assert result["delay_cpu_clocks"] == -2, result
    results["reset-within-vpos1-burst"] = result
    print("A refresh burst spanning reset release retains its first pulse and signed delay.")

    events = load_events(runs[0][1])
    path = output / "missing-vpos1-refresh.csv"
    project(path, events, omit_refresh=runs[0][2])
    try:
        decode(path)
    except ValueError as error:
        assert "incomplete or irregular refresh burst" in str(error), error
    else:
        raise AssertionError("decoder accepted a missing VPOS 1 refresh pulse")

    path = output / "missing-e.csv"
    project(path, events, missing_e=True)
    result = decode(path)
    assert result["delay_cpu_clocks"] == runs[0][2], result
    assert result["e_at_first_vpos1_refresh"]["status"] == "no E rising edges bracketing the event", result
    print("Missing refresh rejected. Missing E leaves refresh timing available.")
    report = {"source": "saved emulator events projected to synthetic pin waveforms", "cases": results}
    (output / "decoded.json").write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("trace_root", type=Path)
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    verify(args.trace_root, args.output)
