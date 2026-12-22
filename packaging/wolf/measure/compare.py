"""Print one CSV row per recording without pooling different clocks or devices."""
import argparse
import csv
import json
from pathlib import Path
import sys


def row(report):
    run, capture = report["run"], report["capture"]
    pacing, button, sync = report["pacing"], report["input"], report["sync"]
    latency = button["latency_ms"] or {}
    offset = sync["audio_minus_video_ms"] or {}
    return {
        "label": run["label"], "source": run["source"], "standard": run["standard"],
        "stream_fps": run["stream_fps"], "display_hz": run["display_hz"],
        "recorded_fps": capture["fps"], "seconds": capture["seconds"],
        "changes_per_second": pacing["transitions_per_second"],
        "observed": pacing["observed_fields"], "unobserved": pacing["unobserved_fields"],
        "repeated_samples": pacing["repeated_samples"], "unreadable": pacing["unreadable_samples"],
        "field_p95_ms": (pacing["field_intervals_ms"] or {}).get("p95"),
        "longest_hold_ms": pacing["longest_hold_ms"], "button": button["button"],
        "presses": button["reference_edges"], "matched": latency.get("count"),
        "input_median_ms": latency.get("median"), "input_p95_ms": latency.get("p95"),
        "flashes": sync["flashes"], "matched_tones": offset.get("count"),
        "audio_minus_video_ms": offset.get("median"), "drift_ms_per_min": sync["drift_ms_per_minute"],
        "warnings": " / ".join(report["warnings"]), "sha256": run["sha256"],
    }


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("reports", type=Path, nargs="+")
    writer = None
    for path in parser.parse_args().reports:
        report = json.loads(path.read_text())
        if report["run"]["protocol"] != 1:
            parser.error(f"unsupported protocol in {path}")
        item = row(report)
        if writer is None:
            writer = csv.DictWriter(sys.stdout, fieldnames=list(item), lineterminator="\n")
            writer.writeheader()
        writer.writerow(item)
