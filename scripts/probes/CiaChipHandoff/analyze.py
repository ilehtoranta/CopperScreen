"""Extract comparable CCK timings from the two probe captures."""
import argparse
from collections import defaultdict
import csv
from dataclasses import dataclass
from pathlib import Path
import re


@dataclass(frozen=True)
class Slot:
    cck: int
    kind: str
    address: int = 0
    request: int | None = None


def lightweight(path):
    fields = defaultdict(lambda: defaultdict(list))
    guest = {}
    with path.open() as stream:
        for row in csv.reader(stream):
            tag, field = row[:2]
            if tag == "RAM":
                guest[int(row[2], 16)] = int(row[3], 16)
                continue
            line, _, cycle = map(int, row[2:5])
            assert cycle % 2 == 0
            if tag == "CPU":
                address = int(row[5], 16)
                request = int(row[6])
                assert request % 2 == 0
                slot = Slot(cycle // 2, tag, address, request // 2)
            elif tag == "CIA":
                slot = Slot(cycle // 2, tag, int(row[6], 16))
            else:
                slot = Slot(cycle // 2, f"{tag}{row[5]}", int(row[6], 16))
            fields[int(field)][line].append(slot)
    count = guest[0x020004]
    assert count == guest[0x020006] == 128
    return fields, [tuple(guest[0x020008 + 12 * i + 2 * j] for j in range(6))
                    for i in range(count)]


def winuae(path):
    fields = defaultdict(lambda: defaultdict(list))
    marker = re.compile(r"CIA probe field=(\d+) line=(\d+)")
    cell = re.compile(r"\[([0-9A-F]{2}) [0-9A-F]{3}/[0-9A-F]{3} ")
    lines = path.read_text(errors="replace").splitlines()
    field, raster = 0, 0
    for i, line in enumerate(lines):
        if match := marker.search(line):
            field, raster = map(int, match.groups())
        if not field or not (cells := list(cell.finditer(line))):
            continue
        for match in cells:
            column = slice(match.start(), match.start() + 17)
            bus = lines[i + 3][column].strip().split()
            address = re.search(r"\b[0-9A-F]{8}\b", lines[i + 5][column])
            cia = re.search(r"\bRA0\b", lines[i + 6][column])
            cck = raster * 227 + int(match[1], 16)
            if cia:
                fields[field][raster].append(Slot(cck, "CIA"))
            if bus and address:
                kind = bus[0].replace("BLT-", "BLT")
                if kind.startswith("CPU-"):
                    kind = "CPU"
                fields[field][raster].append(Slot(cck, kind, int(address[0], 16)))
    with path.with_name("guest-winuae.csv").open() as stream:
        guest = [tuple(int(word, 16) for word in row) for row in csv.reader(stream)]
    assert len(guest) == 128
    return fields, guest


def one(slots, kind, address=None):
    candidates = [s for s in slots if s.kind == kind and (address is None or s.address == address)]
    if len(candidates) != 1:
        raise ValueError(f"{kind} {address!r}: wanted one slot, got {candidates}")
    return candidates[0]


# Relative to BLTSIZE. The original source includes both lores bitplane slots.
JIM_PREFIX = (
    (1, "BPL1"), (2, "0614BE"), (4, "BLTA"), (5, "BPL2"), (6, "0614C0"),
    (7, "BLTA"), (8, "BLTD"), (9, "BPL1"), (10, "BLTA"), (11, "0614C2"),
    (12, "BLTD"), (13, "BPL2"), (14, "BLTA"), (15, "BLTD"), (16, "0614C4"),
)


def analyze(fields, guest):
    traces = [(field, rays) for field, rays in sorted(fields.items())
              if any(s.address == 0xDFF058 for s in rays.get(66, []))]
    assert len(traces) == len(guest), (len(traces), len(guest))
    for i, ((field, rays), row) in enumerate(zip(traces, guest)):
        trial, threshold, calibration, launch, post, pressed = row
        assert trial == i and launch >= threshold
        assert calibration >> 8 == 64 and launch >> 8 == post >> 8 == 66 and not pressed
        slots = rays[66]
        start = one(slots, "CPU", 0xDFF058)
        fetch = one(slots, "CPU", 0x0614C4)
        next_fetch = one(slots, "CPU", 0x0614C6)
        reference = one(rays[64], "CIA")
        target = one(slots, "CIA")
        # The earliest CPU read of VHPOSR after the short branch is the guest marker.
        marker = min(s.cck for s in slots if s.address == 0xDFF006 and s.cck > next_fetch.cck)
        prefix = tuple(sorted(
            (s.cck - start.cck, f"{s.address:06X}" if s.kind == "CPU" else s.kind)
            for s in slots if start.cck < s.cck <= fetch.cck
            and s.kind in {"CPU", "BLTA", "BLTD", "BPL1", "BPL2"}))
        phase = (fetch.cck - reference.cck) % 5
        assert (target.cck - reference.cck) % 5 == 0
        yield dict(trial=trial, field=field, e_phase=phase, threshold=f"{threshold:04X}",
                   calibration_beam=f"{calibration:04X}", launch=f"{launch:04X}",
                   marker_beam=f"{post:04X}", final_fetch_from_bltsize=fetch.cck-start.cck,
                   fetch_wait=None if fetch.request is None else fetch.cck-fetch.request,
                   cia_from_fetch=target.cck-fetch.cck, next_fetch_from_fetch=next_fetch.cck-fetch.cck,
                   marker_from_fetch=marker-fetch.cck, exact_jim_prefix=prefix == JIM_PREFIX,
                   prefix=" ".join(f"{seq}:{kind}" for seq, kind in prefix))


def compare(directory):
    predictions = []
    phase_timings = {}
    timing_columns = ("cia_from_fetch", "next_fetch_from_fetch", "marker_from_fetch")
    for model, result in (("lightweight", lightweight(directory / "native.csv")),
                          ("winuae", winuae(directory / "winuae" / "winuaelog.txt"))):
        rows = list(analyze(*result))
        with (directory / f"{model}-trials.csv").open("w", newline="") as stream:
            writer = csv.DictWriter(stream, fieldnames=rows[0].keys())
            writer.writeheader()
            writer.writerows(rows)
        for phase in range(5):
            subset = [row for row in rows if row["e_phase"] == phase and row["exact_jim_prefix"]]
            if not subset:
                raise ValueError(f"{model}: No exact Jim Power prefix at E phase {phase}")
            timings = {tuple(row[name] for name in timing_columns) for row in subset}
            if len(timings) != 1:
                raise ValueError(f"{model}: Multiple timing results at E phase {phase}: {timings}")
            values = next(iter(timings))
            if model == "lightweight":
                phase_timings[phase] = values
            elif values != phase_timings[phase]:
                raise ValueError(f"E phase {phase}: Lightweight {phase_timings[phase]} differs from WinUAE {values}")
            predictions.append(dict(emulator=model, phase=phase, qualified_rows=len(subset),
                                    **dict(zip(timing_columns, values))))
            print(model, phase, len(subset), *values)
    with (directory / "predictions.csv").open("w", newline="") as stream:
        writer = csv.DictWriter(stream, fieldnames=predictions[0].keys())
        writer.writeheader()
        writer.writerows(predictions)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("output", type=Path)
    compare(parser.parse_args().output)
