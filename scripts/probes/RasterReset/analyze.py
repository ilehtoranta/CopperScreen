"""Label refresh bursts by independent guest VHPOSR values."""

import csv
import re
import sys
from bisect import bisect_right
from dataclasses import dataclass
from pathlib import Path


@dataclass(frozen=True)
class Event:
    kind: str
    cpu_clock: int
    raster: int
    slot: int
    tag: int
    value: int


def load_events(path):
    events = []
    for line in path.read_text(errors="replace").splitlines():
        if line.startswith("RASTER-RESET,"):
            _, kind, clock, raster, slot, tag, value = line.split(",")
            events.append(Event(kind, int(clock), int(raster), int(slot), int(tag, 16), int(value, 16)))
    return events


def label_bursts(events):
    refresh = [event for event in events if event.kind == "REFRESH"]
    assert refresh and len(refresh) % 4 == 0
    bursts = [refresh[i:i + 4] for i in range(0, len(refresh), 4)]
    starts = [burst[0].cpu_clock for burst in bursts]
    for previous, current in zip(starts, starts[1:]):
        assert current - previous == 454, (previous, current)
    for burst in bursts:
        assert [event.tag for event in burst] == [0, 1, 2, 3], burst
        assert [event.cpu_clock - burst[0].cpu_clock for event in burst] == [0, 4, 8, 12], burst

    reads = [event for event in events if event.kind == "READ" and event.tag == 0xDFF006]
    ids = [event for event in events if event.kind == "READ" and event.tag == 0xDFF004]
    assert len(reads) == 129 and len(ids) == 1, (len(reads), ids)
    assert ids[0].value & 0x7F01 == 0, ids

    # A mid-line read labels the preceding burst. Count earlier bursts back
    # from that label without consulting the emulator's raster field.
    offsets = set()
    anchored_bursts = set()
    for read in reads:
        if 0x20 <= (read.value & 0xFF) <= 0xBF:
            index = bisect_right(starts, read.cpu_clock) - 1
            assert index >= 0 and 40 <= read.cpu_clock - starts[index] <= 400, read
            offsets.add((read.value >> 8) - index)
            anchored_bursts.add(index)
    assert len(offsets) == 1 and len(anchored_bursts) >= 3, (offsets, anchored_bursts)
    offset = offsets.pop()
    for index, burst in enumerate(bursts):
        assert all(event.raster == index + offset for event in burst), burst
    index = 1 - offset
    assert 0 <= index < len(bursts), (offset, starts)
    resets = [event for event in events if event.kind == "RESET"]
    assert len(resets) == 1 and resets[0].cpu_clock == 0, resets
    return bursts[index], reads[0], ids[0], len(anchored_bursts)


def check_stock_slots(path):
    lines = path.read_text(errors="replace").splitlines()
    start = next(i for i, line in enumerate(lines) if "steady-state refresh reference" in line)
    header = next(i for i in range(start, len(lines)) if re.search(r"\[02 [0-9A-F]{3}/", lines[i]))
    columns = list(re.finditer(r"\[([0-9A-F]{2}) ", lines[header]))
    row = next(line for line in lines[header + 1:header + 7] if "RFS0" in line)
    slots = [int(col[1], 16) for col, nxt in zip(columns, columns[1:]) if "RFS" in row[col.start():nxt.start()]]
    assert slots == [3, 5, 7, 9], (path, slots)


def main(root):
    for run in ("stock", "stock-early"):
        check_stock_slots(root / run / "winuaelog.txt")
    runs = [
        ("Lightweight", root / "native.csv", 454, [0, 2, 4, 6]),
        ("WinUAE Jim Power seed", root / "winuae/winuaelog.txt", 6, [3, 5, 7, 9]),
        ("WinUAE early CPU seed", root / "winuae-early/winuaelog.txt", 6, [3, 5, 7, 9]),
    ]
    with (root / "predictions.csv").open("w", newline="") as output:
        writer = csv.writer(output)
        writer.writerow(("emulator", "vpos1_refresh_cpu_clocks", "vpos1_raw_refresh_slots",
                         "first_vhposr_cpu_clock", "first_vhposr", "vposr", "beam_label_count"))
        for name, path, expected_clock, expected_slots in runs:
            burst, first, chip_id, labels = label_bursts(load_events(path))
            slots = [event.slot for event in burst]
            assert burst[0].cpu_clock == expected_clock and slots == expected_slots, (name, burst)
            clocks = " ".join(str(event.cpu_clock) for event in burst)
            writer.writerow((name, clocks, " ".join(map(str, slots)), first.cpu_clock,
                             f"{first.value:04X}", f"{chip_id.value:04X}", labels))
            print(f"{name}: raster 1 refresh clocks {clocks}; first VHPOSR ${first.value:04X} at {first.cpu_clock}.")


if __name__ == "__main__":
    main(Path(sys.argv[1]))
