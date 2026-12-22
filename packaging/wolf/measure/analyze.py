"""Measure guest fields and marker edges on the original recording PTS timeline."""
import argparse
import csv
import hashlib
import json
from pathlib import Path
from statistics import median

import av
import numpy as np


def read_bands(gray, strip):
    """Sample band centres. The first and last white bars bracket the entire strip."""
    x, top, bottom = strip
    if not (4 <= x < gray.shape[1] - 4 and 0 <= top < bottom <= gray.shape[0]
            and bottom - top >= 80):
        raise ValueError("strip must cover 16 bands at least five pixels high inside the image")
    rows = (top + (np.arange(16) + 0.5) * (bottom - top) / 16).astype(int)
    levels = np.median(gray[rows[:, None] + [-1, 0, 1], x-4:x+5], axis=(1, 2))
    white, black = min(levels[0], levels[15]), max(levels[1], levels[14])
    if white - black < 80:
        return None
    scaled = (levels - black) / (white - black)
    if np.any((scaled > 0.32) & (scaled < 0.68)):
        return None
    bits = scaled >= 0.5
    field = sum(int(bits[i+2]) << i for i in range(8))
    if field.bit_count() % 2 != bits[10] or (field % 64 < 5) != bits[13]:
        return None
    return field, bool(bits[11]), bool(bits[12])


def luma(frame):
    if frame.format.name in ("yuv420p", "yuv422p", "yuv444p", "nv12", "gray"):
        plane = frame.planes[0]
        if plane.line_size > 0:
            return np.ndarray((frame.height, frame.width), dtype=np.uint8, buffer=plane,
                              strides=(plane.line_size, 1))
    return frame.to_ndarray(format="gray")


def audio_blocks(frame):
    """Return ~4 ms blocks with 1 kHz amplitude, in the recording's time base."""
    channels = len(frame.layout.channels)
    if channels not in (1, 2):
        raise ValueError("use mono or stereo audio")
    data = frame.to_ndarray()
    samples = data.T if frame.format.is_planar else data.reshape(-1, channels)
    if samples.dtype.kind in "iu":
        scale = 2 ** (samples.dtype.itemsize * 8 - 1)
        samples = samples.astype(float) / scale - (samples.dtype.kind == "u")
    # Keep a nearly uniform window length even for short codec packets.
    for block in np.array_split(samples, max(1, round(frame.samples * 250 / frame.sample_rate))):
        phase = np.arange(len(block)) * (2j * np.pi * 1000 / frame.sample_rate)
        yield len(block), 2 * abs(np.exp(phase) @ block) / len(block)


def read_capture(path, strip, led, threshold, *, require_stereo=False):
    frames, tones = [], []
    last_audio_end = onset = None
    audio_gaps = 0
    with av.open(str(path)) as clip:
        if not clip.streams.video:
            raise ValueError("missing video")
        if require_stereo and (len(clip.streams.audio) != 1 or clip.streams.audio[0].cctx.channels != 2 or
                               clip.streams.audio[0].cctx.rate != 48000):
            raise ValueError("expected one 48 kHz stereo monitor recording")
        streams = [clip.streams.video[0], *clip.streams.audio[:1]]
        for frame in clip.decode(*streams):
            if frame.pts is None:
                raise ValueError("capture has missing timestamps")
            time = float(frame.pts * frame.time_base)
            if isinstance(frame, av.VideoFrame):
                if frames and time <= frames[-1][0]:
                    raise ValueError("video timestamps must increase")
                gray = luma(frame)
                state = read_bands(gray, strip)
                light = None
                if led:
                    x, y = led
                    if not (2 <= x < frame.width-2 and 2 <= y < frame.height-2):
                        raise ValueError("LED patch outside image")
                    light = bool(np.median(gray[y-2:y+3, x-2:x+3]) >= threshold)
                frames.append((time, state, light))
                continue

            if last_audio_end is not None and abs(time - last_audio_end) > 0.002:
                audio_gaps += 1
                onset = None
            last_audio_end = time + frame.samples / frame.sample_rate
            for count, amplitude in audio_blocks(frame):
                if max(amplitude) < 0.02:
                    onset = None
                elif onset is None:
                    onset, energy, emitted = time, amplitude, False
                else:
                    energy += amplitude
                    if not emitted and time - onset >= 0.016:
                        side = "mono" if len(energy) == 1 else (
                            "both" if max(energy) < 2 * min(energy) else "LR"[energy.argmax()])
                        tones.append((onset, side))
                        emitted = True
                time += count / frame.sample_rate
    return frames, tones, audio_gaps


def metrics(values):
    if not values:
        return None
    return dict(count=len(values), median=round(float(median(values)), 3),
                p95=round(float(np.percentile(values, 95)), 3),
                min=round(float(min(values)), 3), max=round(float(max(values)), 3))


def match(starts, responses, lower, upper):
    """Reject ambiguous pairs and do not reuse an edge after a lost response."""
    pairs = []
    for i, t in enumerate(starts):
        hits = [r for r in responses if lower <= r - t <= upper]
        if len(hits) == 1 and sum(lower <= hits[0] - s <= upper for s in starts) == 1:
            pairs.append((i, hits[0]))
    return pairs


def summarize(frames, tones, gaps, fps, button, presses=None, *, sync_margin=0):
    if len(frames) < 2:
        raise ValueError("need at least two recorded frames")
    if not any(state for _, state, _ in frames):
        raise ValueError("no valid field markers; check strip coordinates and boot")
    times = [t for t, _, _ in frames]
    duration = times[-1] - times[0]
    capture_fps = (len(times)-1) / duration
    intervals = np.diff(times) * 1000
    warnings = []
    if capture_fps < fps * 0.99:
        warnings.append("Recording undersamples the requested stream.")
    if max(intervals) > 1.6 * median(intervals):
        warnings.append("Recording has long presentation gaps.")
    changes, flashes, reactions, lights = [], [], [], []
    transitions = 0
    hold_start = None
    longest_hold = 0
    invalid = repeats = missing = resets = 0
    previous = last_change = last_light = None
    index = 1 if button == "mouse" else 2
    for t, state, light in frames:
        if light and last_light is False:
            lights.append(t)
        last_light = light
        if not state:
            invalid += 1
            previous = last_change = hold_start = None
            continue
        if hold_start is None:
            hold_start = t
        if previous is not None:
            delta = (state[0] - previous[0]) % 256
            longest_hold = max(longest_hold, t - hold_start)
            if delta:
                hold_start = t
            if delta > 127 or (delta == 0 and state != previous):
                resets += 1
                last_change = None
            elif delta == 0:
                repeats += 1
            else:
                transitions += 1
                missing += delta - 1
                if last_change is not None:
                    changes.append((t - last_change) * 1000)
                last_change = t
                if state[index] and not previous[index]:
                    reactions.append(t)
                if state[0] % 64 < 5 and previous[0] % 64 >= 5:
                    flashes.append((t, "LR"[(state[0] >> 6) & 1]))
        previous = state
    if invalid or resets:
        warnings.append("Unreadable markers or discontinuities; affected intervals excluded.")
    if not changes:
        warnings.append("Too few field transitions for pacing.")
    if longest_hold >= 2:
        warnings.append("Long freeze; counter wrap or reset ambiguity.")
    if gaps:
        warnings.append("Audio timestamps are discontinuous.")
    starts = lights if presses is None else presses
    input_pairs = match(starts, reactions, 0, 0.5)
    latencies = [(r - starts[i]) * 1000 for i, r in input_pairs]
    if len(input_pairs) < len(starts) or (starts and len(reactions) != len(input_pairs)):
        warnings.append("Unmatched input edges; check for stuck or missing inputs.")
    if frames[0][2] is not None and not starts:
        warnings.append("No LED rising edges detected.")
    if frames[-1][1] and frames[-1][1][index]:
        warnings.append("Button held at the end of the clip.")

    if sync_margin:
        # A leading or trailing flash can have its tone outside the capture.
        flashes = [(t, side) for t, side in flashes if times[0] + sync_margin <= t <= times[-1] - sync_margin]
    sides = dict(tones)
    pairs = match([t for t, _ in flashes], list(sides), -0.45, 0.45)
    offsets = [(t - flashes[i][0]) * 1000 for i, t in pairs]
    wrong = sum(sides[t] not in ("mono", flashes[i][1]) for i, t in pairs)
    if wrong:
        warnings.append("Unexpected stereo side or weak channel separation.")
    if not pairs or len(pairs) != len(flashes):
        warnings.append("Missing or unmatched flash/tone events.")
    drift = None
    if not gaps and len(pairs) >= 10 and pairs[-1][1] - pairs[0][1] >= 60:
        drift = round(float(np.polyfit([flashes[i][0] for i, _ in pairs], offsets, 1)[0] * 60), 3)

    return dict(
        warnings=warnings,
        capture=dict(frames=len(frames), seconds=round(duration, 4), fps=round(capture_fps, 3),
                     intervals_ms=metrics(list(intervals)), audio_gaps=gaps),
        pacing=dict(observed_fields=len(frames)-invalid-repeats, repeated_samples=repeats,
                    transitions_per_second=round(transitions/duration, 3),
                    longest_hold_ms=round(longest_hold * 1000, 3),
                    unobserved_fields=missing, unreadable_samples=invalid, discontinuities=resets,
                    field_intervals_ms=metrics(changes)),
        input=dict(button=button, reference_edges=len(starts), response_edges=len(reactions),
                   latency_ms=metrics(latencies), held_at_end=frames[-1][1] and frames[-1][1][index],
                   pairs_seconds=[[starts[i], r] for i, r in input_pairs]),
        sync=dict(flashes=len(flashes), tones=len(tones), wrong_side=wrong,
                  audio_minus_video_ms=metrics(offsets), drift_ms_per_minute=drift,
                  pairs=[[flashes[i][0], t, flashes[i][1], sides[t]] for i, t in pairs]))


def analyze(args):
    strip = tuple(map(int, args.strip.split(",")))
    led = tuple(map(int, args.led.split(","))) if args.led else None
    frames, tones, gaps = read_capture(args.clip, strip, led, args.threshold)
    presses = None
    if args.press_frames:
        indices = [int(i) for i in args.press_frames.read_text().split()]
        if not indices or indices != sorted(set(indices)) or indices[0] < 0 or indices[-1] >= len(frames):
            raise ValueError("use increasing zero-based press frame numbers inside the recording")
        presses = [frames[i][0] for i in indices]
    report = summarize(frames, tones, gaps, args.fps, args.button, presses)
    write_report(args.out, args.clip, frames, report, label=args.label, source=args.source,
                 stream_fps=args.fps, display_hz=args.display_hz,
                 standard="PAL" if args.fps in (50, 100) else "NTSC",
                 strip=strip, led=led, threshold=args.threshold, manual_presses=presses)
    for section in ("capture", "pacing", "input", "sync"):
        print(section, {k: v for k, v in report[section].items() if not k.startswith("pairs")})
    for warning in report["warnings"]:
        print("WARNING", warning)
    return report


def write_report(out, clip, frames, report, **metadata):
    with clip.open("rb") as file:
        digest = hashlib.file_digest(file, "sha256").hexdigest()
    report["run"] = dict(protocol=1, clip=clip.name, sha256=digest,
                         pyav=av.__version__, numpy=np.__version__, **metadata)
    out.mkdir(parents=True, exist_ok=False)
    with (out / "frames.csv").open("w", newline="") as file:
        writer = csv.writer(file)
        writer.writerow(["index", "pts_seconds", "field", "mouse", "fire", "led"])
        for i, (t, state, light) in enumerate(frames):
            writer.writerow([i, t, *(state or (None, None, None)), light])
    (out / "report.json").write_text(json.dumps(report, indent=2, allow_nan=False) + "\n")


if __name__ == "__main__":
    cli = argparse.ArgumentParser(description=__doc__)
    cli.add_argument("clip", type=Path)
    cli.add_argument("--out", required=True, type=Path, help="new directory for report.json and frames.csv")
    cli.add_argument("--strip", required=True, help="x,top,bottom of all 16 bands (bottom exclusive)")
    cli.add_argument("--source", required=True, choices=["client", "camera", "reference", "synthetic"])
    cli.add_argument("--label", required=True, help="run identifier and setup details")
    cli.add_argument("--fps", type=int, required=True, choices=[50, 100, 60, 120])
    cli.add_argument("--display-hz", type=float)
    cli.add_argument("--button", choices=["mouse", "fire"], default="fire")
    group = cli.add_mutually_exclusive_group()
    group.add_argument("--led", help="x,y of the physical press indicator")
    group.add_argument("--press-frames", type=Path, help="file of observed press frame indices")
    cli.add_argument("--threshold", type=int, default=128, help="bright LED luma threshold")
    try:
        analyze(cli.parse_args())
    except (OSError, ValueError, av.FFmpegError) as error:
        cli.error(str(error))
