"""Generate Wolf probe entries, then run a paired Moonlight test matrix."""
import argparse
import csv
import json
import math
import os
from pathlib import Path
import re
import shutil
import signal
import subprocess as sp
import sys
import time
import tomllib

import analyze
import compare
import gamepad
import live_client as client


def cases(fps, policies, repeats):
    for trial in range(1, repeats + 1):
        for rate in (fps if trial % 2 else fps[::-1]):
            standard = "pal" if rate in (50, 100) else "ntsc"
            for policy in (policies if trial % 2 else policies[::-1]):
                audio, latest = policy[1:].split("-v")
                yield dict(app=f"CopperScreen Probe {standard.upper()} {policy}",
                           label=f"{standard}{rate}-{policy}-{trial}", standard=standard, fps=rate,
                           audio=int(audio), latest=int(latest))


def apps(media, matrix):
    """Reuse the production runner and its isolation settings. Never edit Wolf's config."""
    if not re.fullmatch(r"/[A-Za-z0-9_./ -]+", media) or ".." in media.split("/") or not Path(media).name:
        raise ValueError("use an absolute dedicated media directory on the Docker host")
    template = (Path(__file__).resolve().parents[1] / "app.toml").read_text()
    entries = []
    for title, spec in {s["app"]: s for s in matrix}.items():
        text = template.replace('title = "CopperScreen"', 'title = ' + json.dumps(title))
        name = "Wolf" + title.replace(" ", "").replace("-", "")
        text = text.replace('name = "WolfCopperScreen"', 'name = ' + json.dumps(name))
        text = text.replace("mounts = []", "mounts = " + json.dumps([media + ":/media/probe:ro"]))
        env = ["COPPERSCREEN_KICKSTART=/media/probe/Kickstart_1.3.rom",
               "COPPERSCREEN_DISK=/media/probe/stream.adf", "COPPERSCREEN_STANDARD=" + spec["standard"],
               f"COPPERSCREEN_WOLF_AUDIO_FIELDS={spec['audio']}", f"COPPERSCREEN_WOLF_LATEST_FRAME={spec['latest']}"]
        text = text.replace("env = [\n", "env = [\n" + "".join(f'    "{item}",\n' for item in env))
        entries.append(text)
    fragment = "\n".join(entries)
    tomllib.loads("[[profiles]]\n" + fragment)
    return fragment


def assess(report, limits):
    capture, pacing, button, sync = (report[key] for key in ("capture", "pacing", "input", "sync"))
    invalid = list(report["warnings"])
    failures = []
    latency = button["latency_ms"]
    offset = sync["audio_minus_video_ms"]
    if not latency or latency["count"] != limits.presses:
        invalid.append("Missing input measurements.")
    if not offset or not pacing["field_intervals_ms"]:
        invalid.append("Missing audio sync or field interval measurements.")
    if capture["seconds"] < limits.seconds:
        invalid.append("Incomplete capture.")
    if limits.seconds >= 70 and sync["drift_ms_per_minute"] is None:
        invalid.append("Missing long-run drift estimate.")
    if limits.input == "gamepad":
        recovery = report.get("gamepad", {})
        release = recovery.get("release_ms")
        if recovery.get("status") == "FAIL":
            failures.append(recovery["reason"])
        elif recovery.get("status") != "PASS" or release is None or not math.isfinite(release) or release < 0:
            invalid.append("Missing gamepad recovery evidence.")
        elif limits.max_release_ms is not None and release > limits.max_release_ms:
            failures.append(f"Unplug release (ms) {release} exceeds {limits.max_release_ms}")
    if invalid:
        return "INVALID", invalid

    minimum = getattr(limits, "min_transitions", None)
    if minimum is not None and pacing["transitions_per_second"] < minimum:
        failures.append(f"Visible transitions per second {pacing['transitions_per_second']} below {minimum}")
    tests = [
        ("Field interval p95 (ms)", pacing["field_intervals_ms"]["p95"], limits.max_field_ms),
        ("Longest hold (ms)", pacing["longest_hold_ms"], limits.max_hold_ms),
        ("Unobserved guest fields", pacing["unobserved_fields"], limits.max_missing),
        ("Input latency p95 (ms)", latency["p95"], limits.max_input_ms),
        ("Absolute A/V offset p95 (ms)", sync["absolute_offset_ms"]["p95"], limits.max_av_ms),
    ]
    if limits.max_drift is not None:
        tests.append(("Absolute drift (ms/min)", abs(sync["drift_ms_per_minute"]), limits.max_drift))
    for name, value, limit in tests:
        if limit is not None and value > limit:
            failures.append(f"{name} {value} exceeds {limit}")
    return ("FAIL", failures) if failures else ("PASS", [])


def minute_windows(frames, pairs):
    """Bucket a transition at its ending sample and input at dispatch."""
    windows = []
    previous = None
    for t, state, _ in frames:
        minute = max(0, int(t // 60))
        while len(windows) <= minute:
            windows.append(dict(start_s=len(windows) * 60, samples=0,
                                unobserved_fields=0, repeated_samples=0, latency=[]))
        window = windows[minute]
        window["samples"] += 1
        if state and previous:
            delta = (state[0] - previous[0]) % 256
            if 0 < delta <= 127:
                window["unobserved_fields"] += delta - 1
            elif state == previous:
                window["repeated_samples"] += 1
        previous = state
    for down, response in pairs:
        windows[max(0, int(down // 60))]["latency"].append((response - down) * 1000)
    for window in windows:
        window["input_ms"] = analyze.metrics(window.pop("latency"))
    return windows


def evaluate(options, folder, spec, evidence):
    path = folder / "capture.nut"
    if not path.exists():  # Windows captures and older Wolf recordings
        path = folder / "capture.mkv"
    frames, tones, gaps = analyze.read_capture(path, evidence["strip"], None, 128, require_stereo=True)
    presses = [event["pts_seconds"] for event in evidence["events"]]
    if (not frames or len(presses) != options.presses or not presses or presses[0] <= frames[0][0]
            or presses[-1] + 0.5 >= frames[-1][0] or frames[0][0] < -0.05
            or abs(frames[-1][0] - evidence["duration"]) > 0.25
            or any(b - a <= 1 for a, b in zip(presses, presses[1:]))):
        raise ValueError("Input events and recording do not cover the expected common timeline")
    pad = options.input == "gamepad"
    report = analyze.summarize(frames, tones, gaps, spec["fps"], "fire" if pad else "mouse", presses, sync_margin=0.45)
    if "latest_markers" in evidence:
        # Same packets and recording timestamps, with newest-only presentation.
        if len(frames) != evidence["sample_ticks"]:
            raise ValueError("Recording and decoder tick counts differ")
        latest = list(frames)
        for index, state in evidence["latest_markers"]:
            stamp, _, light = frames[index]
            latest[index] = (stamp, state, light)
        shadow = analyze.summarize(latest, tones, gaps, spec["fps"], "mouse", presses, sync_margin=0.45)
        evidence["video_queue"]["latest_only_unobserved_fields"] = (
            None if shadow["warnings"] else shadow["pacing"]["unobserved_fields"])
        evidence["latest_only_warnings"] = shadow["warnings"]
    if "decoder_input" in evidence:
        report["minute_windows"] = minute_windows(frames, report["input"]["pairs_seconds"])
    if pad:
        report["gamepad"] = evidence.get("recovery", {})
        if any(state and state[1] for _, state, _ in frames):
            report["warnings"].append("Unexpected mouse input during gamepad capture.")
    sync = report["sync"]
    sync["absolute_offset_ms"] = analyze.metrics([abs(t - f) * 1000 for f, t, _, _ in sync["pairs"]])
    matched = {t for _, t, _, _ in sync["pairs"]}
    if any(frames[0][0] + 0.9 < t < frames[-1][0] - 0.9 and t not in matched for t, _ in tones):
        report["warnings"].append("Unexpected tone inside the capture.")
    status, reasons = assess(report, options)
    reference = "client uinput BTN_SOUTH dispatch" if pad else "client XTEST dispatch"
    report["live"] = dict(status=status, reasons=reasons, session=spec, **evidence)
    report["live"].setdefault("input_reference", reference)
    analyze.write_report(folder / "analysis", path, frames, report, label=spec["label"], source="client",
                         stream_fps=spec["fps"], display_hz=spec["display_hz"], standard=spec["standard"].upper(),
                         strip=evidence["strip"], led=None, manual_presses=None, injected_presses=presses)
    return report


def save(path, data):
    path.write_text(json.dumps(data, indent=2, allow_nan=False, default=str) + "\n")


def run(options, matrix, record=None):
    options.out.mkdir(parents=True, exist_ok=False)
    save(options.out / "plan.json", dict(options=vars(options), sessions=matrix, started_utc=time.time()))
    results, rows = [], []
    for spec in matrix:
        folder = options.out / spec["label"]
        folder.mkdir()
        print(f"Starting {spec['label']}", flush=True)
        try:
            evidence = (record or client.record)(options, spec, folder)
            save(folder / "session.json", dict(session=spec, **evidence))
            report = evaluate(options, folder, spec, evidence)
            status, reasons = report["live"]["status"], report["live"]["reasons"]
            row = compare.row(report)
            row["absolute_av_p95_ms"] = (report["sync"]["absolute_offset_ms"] or {}).get("p95")
            if "decoder_input" in evidence:
                row["decoded_responses"] = evidence["decoder_input"]["count"]
                row["decoder_input_median_ms"] = evidence["decoder_input"]["median_ms"]
                row["max_missing_in_minute"] = max(w["unobserved_fields"] for w in report["minute_windows"])
            if "prediction" in evidence:
                row.update(evidence["prediction"])
            if spec.get("pal_burst"):
                row.update(evidence["video_queue"])
            if "playout" in evidence:
                for key in ("raw_drift_ms_per_minute", "raw_peak_ms", "correction_ms", "residual_peak_ms"):
                    row[key] = evidence["playout"][key]
            if options.input == "gamepad":
                row["gamepad_recovery"] = report["gamepad"].get("status")
                row["unplug_release_ms"] = report["gamepad"].get("release_ms")
            rows.append(dict(status=status, **row))
            with (options.out / "summary.csv").open("w", newline="") as output:
                writer = csv.DictWriter(output, fieldnames=list(dict.fromkeys(key for item in rows for key in item)))
                writer.writeheader()
                writer.writerows(rows)
        except (Exception, KeyboardInterrupt) as error:
            status, reasons = "INVALID", [f"{type(error).__name__}: {error}"]
        result = dict(label=spec["label"], status=status, reasons=reasons)
        results.append(result)
        save(folder / "result.json", result)
        save(options.out / "results.json", dict(planned=len(matrix), results=results))
        print(status, spec["label"], *reasons, flush=True)
        if status == "INVALID":
            return 2
    return int(any(r["status"] == "FAIL" for r in results))


def parse(argv, *, windows=False, loopback=False):
    cli = argparse.ArgumentParser(description=__doc__)
    modes = cli.add_subparsers(dest="mode", required=True)
    live = modes.add_parser("run", help="launch, drive, record and qualify each trial")
    if windows:
        cli.description = "Run a paired Windows Sunshine and Moonlight matrix"
        live.add_argument("--status", required=True, type=Path, help="read-only host session JSON")
        live.add_argument("--require-nvenc", action="store_true")
        if loopback:
            live.add_argument("--pal-burst", action="store_true",
                              help="Phase 24 bounded PAL decoder burst recovery on a2-v3 or a2-v4")
            live.add_argument("--pal-comparison", action="store_true",
                              help="Phase 22 PAL run-ahead at 50, 60 and latest 60 fps")
            live.add_argument("--prediction", choices=["ordinary", "parallel", "both"])
            live.add_argument("--dll", type=Path, required=True)
            live.add_argument("--identity", type=Path, required=True)
            live.add_argument("--pal-transport", type=int, choices=[50, 60, 100, 120],
                              help="override the encoded fps for the PAL probe only")
            live.add_argument("--focus-retries", type=int, choices=range(4), default=0,
                              help="restart interrupted mouse recordings after focus returns")
            live.set_defaults(host="127.0.0.1")
        else:
            live.add_argument("--vigem-client", type=Path, help="trusted x64 ViGEmClient.dll")
        live.add_argument("--policy", nargs="+", choices=["a2-v4", "a2-v3", "a2-v2", "a3-v1", "a2-v1", "a2-v0", "a3-v0", "a4-v0", "a10-v0"], default=["a10-v0"])
    else:
        config = modes.add_parser("apps", help="print the Wolf profile fragment")
        config.add_argument("--media", required=True, help="dedicated read-only directory on the Docker host")
        live.add_argument("--context", required=True, help="Docker context for that Wolf host")
    for mode in ([live] if windows else [config, live]):
        mode.add_argument("--fps", nargs="+", type=int, choices=[50, 100, 60, 120], default=[50, 100, 60, 120])
        if not windows:
            mode.add_argument("--policy", nargs="+", default=["a10-v0"], help="e.g. a10-v0 a4-v0 a10-v1 a4-v1")
    if not loopback:
        live.add_argument("--host", required=True, help="paired Moonlight host")
        live.add_argument("--moonlight", default="moonlight", help="native Moonlight Qt executable")
    live.add_argument("--input", choices=["mouse", "gamepad"], default="mouse",
                      help="gamepad adds a virtual controller and held-fire hotplug checks")
    live.add_argument("--bitrate", type=int, default=20000, help="fixed Moonlight video bitrate in Kbps")
    live.add_argument("--codec", choices=["H.264"] if loopback else ["H.264", "HEVC", "AV1"], default="H.264")
    live.add_argument("--out", type=Path, required=True, help="new, private run directory")
    live.add_argument("--repeat", type=int, default=3)
    live.add_argument("--warmup", type=int, default=30)
    live.add_argument("--seconds", type=int, default=300)
    live.add_argument("--presses", type=int, default=30)
    live.add_argument("--max-field-ms", type=float, help="maximum p95 field interval")
    live.add_argument("--max-hold-ms", type=float, help="maximum longest visible hold")
    live.add_argument("--max-missing", type=int, help="maximum unobserved field count")
    live.add_argument("--min-transitions", type=float, help="minimum visible field transitions per second")
    live.add_argument("--max-input-ms", type=float, help="maximum p95 dispatch-to-picture latency")
    live.add_argument("--max-release-ms", type=float, help="maximum gamepad unplug-to-neutral delay")
    live.add_argument("--max-av-ms", type=float, help="maximum p95 absolute flash-to-tone offset")
    live.add_argument("--max-drift", type=float, help="maximum absolute drift in ms/min, 70 s or longer")
    opts = cli.parse_args(argv)
    if windows and "a2-v4" in opts.policy and (not loopback or opts.fps != [50] or opts.pal_transport != 60
            or opts.prediction != "parallel" or not opts.pal_burst):
        cli.error("a2-v4 requires --pal-burst --prediction parallel --fps 50 --pal-transport 60")
    if windows and "a2-v3" in opts.policy and (not loopback or opts.fps != [50] or opts.pal_transport != 60
            or not opts.prediction):
        cli.error("a2-v3 requires a loopback prediction probe with --fps 50 --pal-transport 60")
    if windows and "a2-v2" in opts.policy and opts.fps != [60]:
        cli.error("a2-v2 requires --fps 60")
    if loopback:
        if opts.pal_burst and (opts.prediction != "parallel" or not set(opts.policy) <= {"a2-v3", "a2-v4"}):
            cli.error("--pal-burst requires --prediction parallel and a2-v3 or a2-v4")
        if opts.pal_comparison and (opts.prediction != "parallel" or opts.fps != [50]
                                    or opts.policy != ["a10-v0"] or opts.pal_transport):
            cli.error("--pal-comparison requires --prediction parallel --fps 50 and sets policy and transport")
        if opts.prediction and opts.input != "mouse":
            cli.error("--prediction requires mouse input")
        if opts.pal_transport and len(set(opts.fps) & {50, 100}) != 1:
            cli.error("--pal-transport requires exactly one PAL mode (50 or 100)")
        if opts.focus_retries and opts.input != "mouse":
            cli.error("--focus-retries requires mouse input")
    if windows and not loopback and opts.input == "gamepad" and not opts.vigem_client:
        cli.error("gamepad requires --vigem-client")
    if not windows and any(not re.fullmatch(r"a([4-9]|10)-v[01]", p) for p in opts.policy):
        cli.error("expected a4-v0 through a10-v1")
    if len(set(opts.fps)) != len(opts.fps) or len(set(opts.policy)) != len(opts.policy):
        cli.error("use distinct modes and policies")
    if opts.mode == "run":
        if opts.max_release_ms is not None and opts.input != "gamepad":
            cli.error("--max-release-ms requires --input gamepad")
        if not 500 <= opts.bitrate <= 500000:
            cli.error("use a bitrate between 500 and 500000 Kbps")
        if opts.max_drift is not None and opts.seconds < 70:
            cli.error("use at least 70 seconds to test audio drift")
        if (opts.repeat < 1 or opts.warmup < 0 or opts.seconds < 10 or opts.presses < 1
                or opts.presses * 1.5 > opts.seconds or opts.host.startswith("-") or not opts.host):
            cli.error("use a paired host, positive repeat/press counts and at least 10 seconds and 1.5 s per press")
        for key, value in vars(opts).items():
            if (key.startswith("max_") or key == "min_transitions") and value is not None and (not math.isfinite(value) or value < 0):
                cli.error("limits must be finite and nonnegative")
    return opts


def main(argv=None):
    options = parse(argv)
    matrix = list(cases(options.fps, options.policy, getattr(options, "repeat", 1)))
    if options.mode == "apps":
        print(apps(options.media, matrix))
        return 0
    if options.input == "gamepad":
        for spec in matrix:
            spec["label"] += "-gamepad"
    if sys.platform != "linux" or not os.environ.get("DISPLAY") or os.getenv("XDG_SESSION_TYPE", "x11") != "x11":
        raise RuntimeError("Run on a dedicated Linux X11 Moonlight client")
    for binary in ("docker", "pactl", "xrandr", "ffmpeg", options.moonlight):
        if not shutil.which(binary):
            raise RuntimeError(f"Missing executable: {binary}")
    if options.input == "gamepad":
        gamepad.preflight()
    os.umask(0o077)
    signal.signal(signal.SIGTERM, signal.default_int_handler)
    return run(options, matrix)


if __name__ == "__main__":
    try:
        sys.exit(main())
    except (OSError, RuntimeError, ValueError, sp.SubprocessError) as error:
        print(f"Live test unavailable: {error}", file=sys.stderr)
        sys.exit(2)
