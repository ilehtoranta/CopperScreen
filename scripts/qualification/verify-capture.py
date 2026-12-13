"""Independently decode both COPPERSCREEN_CAPTURE_PROOF files with PyAV."""
import argparse
import hashlib
import json
from pathlib import Path
import struct

import av
from native_proof import require


def check(path, cycles, clock):
    frames = blocks = pairs = 0
    worst = 0.0
    video = []
    audio = []

    with av.open(str(path)) as clip:
        require([s.codec_context.name for s in clip.streams] == ["png", "pcm_s16le"], f"{path}: wrong tracks")
        for packet in clip.demux():
            for frame in packet.decode():
                time = frame.pts * frame.time_base
                if isinstance(frame, av.VideoFrame):
                    require((frame.width, frame.height) == (24, 16), f"Geometry at picture {frames}")
                    raster = frame.reformat(format="rgb24").planes[0]
                    data = bytes(raster)
                    row = (0x900000 + frames).to_bytes(3, "big") * 24
                    require(all(data[n * raster.line_size:][:72] == row for n in range(16)),
                            f"Missing or reordered picture {frames}")
                    video.append(time)
                    frames += 1
                else:
                    require(frame.sample_rate == 48000 and len(frame.layout.channels) == 2,
                            f"PCM format at block {blocks}")
                    pcm = bytes(frame.planes[0])[:frame.samples * 4]
                    blocks += 1
                    require(struct.unpack_from("<hh", pcm) == (blocks, -blocks) and not any(pcm[4:]),
                            f"Bad stereo cue in block {blocks}")
                    worst = max(worst, abs(float(time) - pairs / 48000))
                    audio.append(time)
                    pairs += frame.samples
                    require(pairs == blocks * 48000 * cycles // clock, f"Sample drift in block {blocks}")
        require(frames == blocks == 1001 and audio == video, "One picture and one PCM block per timestamp required")
        require(abs(clip.duration / 1e6 - pairs / 48000) < 0.000051, "Duration drift")
        require(worst < 0.000051, f"Timestamp error {worst * 1000:g} ms")
    print(f"{path.name}  {frames} pictures, {pairs} stereo pairs, maximum error {worst * 1e6:.2f} µs")


CONTROL_START = {"Pal": 700, "Ntsc": 820}


def check_rasters(folder, region, start, rows):
    """Weave the authored disc's raw interlaced AGA fields without using the desktop renderer."""
    import numpy as np

    pal = region == "Pal"
    width, height = (1816, 313) if pal else (1824, 263)
    # A long NTSC field can start with either length of alternating line.
    durations = {142102: 0, 141648: 1} if pal else {119664: 0, 119666: 0, 119210: 1}
    picture = np.empty((height * 2, width, 3), dtype=np.uint8)
    previous = None
    clock = 0
    for field in range(start, start + len(rows) + 1):
        stem = folder / f"frame-{field:06d}"
        state = json.loads(stem.with_suffix(".json").read_text())
        require((state["width"], state["height"]) == (width, height) and int(state["bplcon0"], 16) & 4,
                f"{region} expected an interlaced field at {field}")
        # The runner writes top-down, 32-bit BMP. Rotate through the next
        # row at fixed horizontal blank and omit the short NTSC line padding.
        raw = np.fromfile(stem.with_suffix(".bmp"), dtype=np.uint8, offset=54).reshape(height, width, 4)
        rgb = raw[:, :, 2::-1]
        cut = 60 if pal else 56
        current = np.roll(rgb.reshape(-1, 3), -cut, axis=0).reshape(rgb.shape)
        if not pal:
            current[::2, -64:] = np.roll(rgb[:, :64], -1, axis=0)[::2]
        stamp = state["beamFieldStartCycle"]
        if previous is not None:
            duration = stamp - clock
            require(duration in durations, f"{region} unexpected field length {duration} at {field}")
            parity = durations[duration]
            picture[parity::2], picture[1 - parity::2] = current, previous
            require(hashlib.sha256(picture).hexdigest().upper() == rows[field - start - 1][3],
                    f"{region} headless pixels at field {field}")
        previous, clock = current, stamp
    print(f"{region}  {len(rows)} pictures matched the headless rasters")


def check_live(folder, region, control=None, rasters=None):
    import numpy as np

    def sha(data):
        return hashlib.sha256(data).hexdigest().upper()

    def bitmap(frame):
        # PNG stores the visible RGB channels. Exclude decoder row padding.
        return np.ascontiguousarray(frame.to_ndarray(format="rgb24"))

    stem = folder / f"live-{region}"
    rows = [line.split() for line in stem.with_suffix(".txt").read_text(encoding="utf-8-sig").splitlines()]
    if control:
        start = CONTROL_START[region]
        signals = list(control.series())[start:start + len(rows)]
        require(len(signals) == len(rows), f"{region} control length")
        for i, row in enumerate(rows):
            require(row[-1] == control.signals[start+i].split()[-1], f"{region} headless PCM at {i}")
        if rasters:
            check_rasters(rasters, region, start, rows)
    pairs = pictures = blocks = 0
    worst = 0.0
    video, audio, flashes, pulses = [], [], [], []
    bright = sounding = False
    with av.open(str(stem.with_suffix(".mkv"))) as clip:
        require([s.codec_context.name for s in clip.streams] == ["png", "pcm_s16le"], f"{region} codecs")
        for frame in clip.decode():
            seconds = float(frame.time_base * frame.pts)
            if isinstance(frame, av.VideoFrame):
                width, height, _, expected, _ = rows[pictures]
                require((frame.width, frame.height) == (int(width), int(height)), f"{region} field {pictures} size")
                image = bitmap(frame)
                require(sha(image) == expected, f"{region} field {pictures} pixels")
                # This is a woven raster. Detect the first bright field
                # independently of which parity the guest started on.
                center = image[frame.height//4:3*frame.height//4, frame.width//3:2*frame.width//3:13, :3]
                white = any(np.all(center[p::14] > 226, axis=2).mean() > 0.9 for p in (0, 1))
                if control and white and not bright:
                    require(signals[pictures][4] >= 900 and signals[pictures-1][4] < 900,
                            f"{region} headless flash at {pictures}")
                if white and not bright:
                    flashes.append(seconds)
                bright = white
                video.append(seconds)
                pictures += 1
            else:
                _, _, count, _, expected = rows[blocks]
                require(frame.samples == int(count) and frame.sample_rate == 48000 and len(frame.layout.channels) == 2,
                        f"{region} block {blocks} size")
                data = bytes(frame.planes[0])[:frame.samples * 4]
                require(sha(data) == expected, f"{region} block {blocks} samples")
                edges = np.flatnonzero(abs(np.frombuffer(data, dtype="<i2").astype(np.int32)) > 2048)
                if len(edges) and not sounding:
                    pulses.append((pairs + int(edges[0]) // 2) / 48000)
                sounding = len(edges) > 0
                audio.append(seconds)
                worst = max(worst, abs(seconds - pairs / 48000))
                pairs += frame.samples
                blocks += 1
        require(144000 <= pairs <= 145024 and pictures == blocks == len(rows) and video == audio,
                f"{region} field order or duration")
        require(abs(clip.duration / 1e6 - pairs / 48000) < 0.000051 and worst < 0.000051,
                f"{region} timestamps")
    require(len(flashes) == len(pulses) == 3, f"{region} flash/tone positions {flashes} {pulses}")
    offsets = [(v - a) * 1000 for v, a in zip(flashes, pulses)]
    require(max(map(abs, offsets)) < (20.1 if region == "Pal" else 16.8), f"{region} sync {offsets}")
    with av.open(str(stem.with_suffix(".png"))) as screenshot:
        require(sha(bitmap(next(screenshot.decode(video=0)))) == rows[-1][3], f"{region} final screenshot")
    print(f"{stem.name}  {pictures} pictures, {pairs} stereo pairs, maximum error {worst * 1e6:.2f} µs, "
          f"flash offsets {[round(value, 2) for value in offsets]} ms")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("directory", type=Path)
    parser.add_argument("--live", action="store_true", help="Also compare the optional native CD32 capture and PNG")
    parser.add_argument("--control", type=Path, help="Compare native output against headless runs. Use a new directory.")
    parser.add_argument("--check-rasters", action="store_true",
                        help="Also compare every woven RGB frame to the native replay (about 1.4 GB of private dumps)")
    for key in ("runner", "roms", "pal", "ntsc"):
        parser.add_argument("--" + key, type=Path)
    opts = parser.parse_args()
    if opts.control and not all((opts.live, opts.runner, opts.roms, opts.pal, opts.ntsc)):
        parser.error("--control needs --live --runner --roms --pal --ntsc")
    if opts.check_rasters and not opts.control:
        parser.error("--check-rasters requires --control")
    folder = opts.directory
    check(folder / "cue-Pal.mkv", 454 * 313, 7093790)
    check(folder / "cue-Ntsc.mkv", 455 * 263, 7159090)
    if opts.live:
        if opts.control:
            from native_proof import NativeProof
            from qualification_media import Firmware, cartridge, cd32
            proof = NativeProof(opts.runner, opts.control)
            # The desktop has a CD32 serial pad on the second port.
            # Attaching it changes the paths taken by the guest firmware.
            pad = proof.script("pad", [dict(Frame=0, Cd32ButtonsPort1=0)])
            roms = Firmware(opts.roms.resolve(), proof.runner)
            console = [*cd32(roms), "--fmv-rom", cartridge(roms),
                       "--input-script", pad, "--signal-probe"]
        for name, source, fields in [("Pal", opts.pal, 851), ("Ntsc", opts.ntsc, 1000)]:
            rasters = None
            if opts.control:
                args = [*console, "--video-standard", name.lower(), "--cd", source.resolve() / "signals.cue"]
                if opts.check_rasters:
                    rasters = proof.directory / (name.lower() + "-rasters")
                    # The first recording already includes half of the previous field.
                    first = CONTROL_START[name]
                    args.extend(["--boot-probe", rasters, "--boot-probe-interval", str(fields),
                                 "--boot-probe-fields", ",".join(map(str, range(first, fields)))])
                replay = proof.run(name.lower(), args, fields)
            else:
                replay = None
            check_live(folder, name, replay, rasters)
