"""Decode a cold-start PAL 8371 probe from a digital logic-analyzer CSV."""

import argparse
import csv
import json
import math
from bisect import bisect_left, bisect_right
from dataclasses import dataclass, field
from statistics import median


CHANNELS = ("RST", "7M", "E", "HSYNC", "RAS0", "RAS1", "CASL", "CASU", "AS", "DTACK",
            "A21", "D0", *(f"D{bit}" for bit in range(15, 7, -1)))
MASK = {name: 1 << (len(CHANNELS) - index - 1) for index, name in enumerate(CHANNELS)}
RAS = MASK["RAS0"] | MASK["RAS1"]
CAS = MASK["CASL"] | MASK["CASU"]
ACK = MASK["AS"] | MASK["DTACK"]
PAL_LINE_CLOCKS = 454


def samples(path):
    with open(path, newline="", encoding="utf-8-sig") as source:
        rows = csv.reader(source)
        header = [name.strip().upper().strip("/#*") for name in next(rows, [])]
        header = ["TIME" if name in ("TIME [S]", "TIME_S") else name for name in header]
        required = ("TIME", *CHANNELS)
        for name in required:
            if header.count(name) != 1:
                raise ValueError(f"expected one {name} CSV column")
        time_index, *channel_indices = (header.index(name) for name in required)
        previous_time = -math.inf
        previous_bits = None
        for number, row in enumerate(rows, 2):
            if not row:
                continue
            try:
                time = float(row[time_index])
                levels = [row[index].strip() for index in channel_indices]
                if not math.isfinite(time) or time <= previous_time:
                    raise ValueError("timestamps must be finite and strictly increasing")
                if any(level not in ("0", "1") for level in levels):
                    raise ValueError("digital channel values must be 0 or 1")
            except (IndexError, ValueError) as error:
                raise ValueError(f"CSV row {number}: {error}") from error
            bits = int("".join(levels), 2)
            if bits != previous_bits:
                yield time, bits
            previous_time, previous_bits = time, bits


@dataclass
class Edges:
    reset: list[float] = field(default_factory=list)
    clock: list[float] = field(default_factory=list)
    e_rise: list[float] = field(default_factory=list)
    e_fall: list[float] = field(default_factory=list)
    hsync: list[float] = field(default_factory=list)
    refresh: list[float] = field(default_factory=list)
    reads: list[tuple[float, int]] = field(default_factory=list)

    def clocks_between(self, start, end):
        return bisect_right(self.clock, end) - bisect_right(self.clock, start)


def extract_edges(rows):
    edges = Edges()
    previous = None
    ras_start = None
    ack = None
    for time, bits in rows:
        if previous is None:
            previous = bits
            continue
        raised = bits & ~previous
        lowered = previous & ~bits
        for name, changes, events in (("RST", raised, edges.reset), ("7M", raised, edges.clock),
                                      ("E", raised, edges.e_rise), ("E", lowered, edges.e_fall),
                                      ("HSYNC", lowered, edges.hsync)):
            if changes & MASK[name]:
                events.append(time)

        # Timestamp the first /RAS assertion. Qualify against the whole
        # overlapping window so a late /CAS assertion disqualifies a RAM access.
        if bits & RAS != RAS:
            if previous & RAS == RAS:
                ras_start, both_ras, cas_seen = time, False, False
            if ras_start is not None:
                both_ras |= bits & RAS == 0
                cas_seen |= bits & CAS != CAS
        elif ras_start is not None:
            if both_ras and not cas_seen:
                edges.refresh.append(ras_start)
            ras_start = None

        if lowered & MASK["AS"]:
            ack = None
        if bits & ACK == 0:
            ack = (time, bits)
        if raised & MASK["AS"] and ack is not None:
            edges.reads.append(ack)
            ack = None
        previous = bits
    return edges


def raster_reads(reads, reset):
    low_reads = []
    rom_started = False
    for time, bits in reads:
        if time < reset:
            continue
        if bits & MASK["A21"]:
            rom_started = True
        elif rom_started:
            low_reads.append((time, bits))
    if len(low_reads) < 3:
        raise ValueError("missing probe reads after the first acknowledged A21-high ROM access")
    if low_reads[1][1] & MASK["D0"]:
        raise ValueError("VPOSR has V8 set; the startup read is outside the first 256 raster labels")
    # D15–D8 occupy the low eight packed bits in channel order.
    return [(time, bits & 0xFF) for time, bits in [low_reads[0], *low_reads[2:]]]


def find_vpos1(edges, reset):
    bursts = []
    for pulse in edges.refresh:
        if not bursts or edges.clocks_between(bursts[-1][-1], pulse) > 8:
            bursts.append([])
        bursts[-1].append(pulse)
    bursts = [burst for burst in bursts if burst[-1] >= reset]
    starts = [burst[0] for burst in bursts]

    # The compact pinout only captures the high byte of VHPOSR. The elapsed
    # time from the refresh burst selects the middle half of the line.
    labels = {}
    for time, raster in raster_reads(edges.reads, reset):
        index = bisect_right(starts, time) - 1
        if index < 0:
            continue
        age = edges.clocks_between(starts[index], time)
        if PAL_LINE_CLOCKS // 4 <= age <= PAL_LINE_CLOCKS * 3 // 4:
            if index in labels and labels[index] != raster:
                raise ValueError("inconsistent VHPOSR reads in one refresh interval")
            labels[index] = raster
    offsets = {raster - index for index, raster in labels.items()}
    if len(labels) < 3 or len(offsets) != 1:
        raise ValueError("need consistent VHPOSR labels on at least three refresh intervals")
    target = 1 - offsets.pop()
    if not 0 <= target < len(bursts):
        raise ValueError("no recorded burst can be assigned to VPOS 1")

    start = min(target, min(labels))
    for index in range(start, max(target, max(labels)) + 1):
        burst = bursts[index]
        gaps = [edges.clocks_between(a, b) for a, b in zip(burst, burst[1:])]
        if len(burst) != 4 or any(abs(gap - 4) > 1 for gap in gaps):
            raise ValueError(f"incomplete or irregular refresh burst {index + 1}")
        if index > start:
            previous = bursts[index - 1]
            line = edges.clocks_between(previous[0], burst[0])
            syncs = bisect_left(edges.hsync, burst[0]) - bisect_left(edges.hsync, previous[0])
            if abs(line - PAL_LINE_CLOCKS) > 1 or syncs != 1:
                raise ValueError(f"refresh bursts {index} and {index + 1} do not span one PAL line")
    return bursts[target], len(labels)


def e_phase(edges, time, period):
    index = bisect_right(edges.e_rise, time) - 1
    if index < 0 or index + 1 >= len(edges.e_rise):
        return {"status": "no E rising edges bracketing the event"}
    rise, next_rise = edges.e_rise[index:index + 2]
    falls = edges.e_fall[bisect_right(edges.e_fall, rise):bisect_left(edges.e_fall, next_rise)]
    phase = 10 * (time - rise) / (next_rise - rise)
    if (len(falls) != 1 or abs((falls[0] - rise) / period - 4) > 0.5
            or abs((next_rise - rise) / period - 10) > 0.5):
        return {"status": "E waveform does not qualify as four high and six low CPU clocks"}
    return {"status": "measured", "cpu_clock_phase": min(int(phase), 9),
            "fractional_cpu_clock_phase": phase, "cck_phase": min(int(phase / 2), 4),
            "level": int(time < falls[0]),
            "last_rise_s": rise, "since_rise_us": (time - rise) * 1e6}


def decode(path):
    edges = extract_edges(samples(path))
    if len(edges.reset) != 1:
        raise ValueError("capture must include one /RST rising edge and its preceding low state")
    reset, = edges.reset
    if len(edges.clock) < PAL_LINE_CLOCKS or not edges.clock[0] <= reset < edges.clock[-1]:
        raise ValueError("missing 7M clock edges around /RST release")
    burst, labels = find_vpos1(edges, reset)
    first = burst[0]
    if not edges.clock[0] <= first < edges.clock[-1]:
        raise ValueError("missing 7M clock edges around the VPOS 1 refresh")
    intervals = [b - a for a, b in zip(edges.clock, edges.clock[1:])]
    period = median(intervals)
    first_interval = bisect_right(edges.clock, min(reset, first)) - 1
    last_interval = bisect_right(edges.clock, max(reset, first))
    if not 130e-9 <= period <= 150e-9 or any(
        abs(interval - period) > period * 0.25 for interval in intervals[first_interval:last_interval]
    ):
        raise ValueError("7M is missing edges or is not a PAL 68000 clock")
    return {"reset_release_s": reset, "first_vpos1_refresh_s": first,
            "delay_us": (first - reset) * 1e6, "delay_cpu_clocks": edges.clocks_between(reset, first),
            "vpos1_burst_s": burst, "labelled_rasters": labels,
            "e_at_reset_release": e_phase(edges, reset, period),
            "e_at_first_vpos1_refresh": e_phase(edges, first, period)}


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("csv", help="digital capture with timestamps in seconds")
    args = parser.parse_args()
    try:
        print(json.dumps(decode(args.csv), indent=2))
    except (OSError, ValueError) as error:
        parser.exit(1, f"Cannot decode capture: {error}\n")
