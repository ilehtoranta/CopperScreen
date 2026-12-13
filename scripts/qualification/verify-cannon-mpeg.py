"""Build local decoder references and optionally verify the native Cannon Fodder replay.

Requires PyAV and NumPy. Keep the output private, outside the source tree.
"""
import argparse
from contextlib import ExitStack
import io
from pathlib import Path
import struct

import av
import numpy as np

from native_proof import digest, require
from qualification_media import checked_tracks


def reference(media, dest):
    title = "Cannon Fodder (Europe)"
    parent = checked_tracks(media, title, 2, "b77d783be74a52afaa7170615d7fd065a8a0db41f113a89cc62b15ce05ab2bbc").parent
    sectors = (parent / (title + " (Track 2).bin")).read_bytes()
    # MODE2/2352 Form 2, INDEX 01 at 00:03:00. Drop the lead-in and non-pack padding.
    packs = [sectors[i+24:i+2348] for i in range(225*2352, len(sectors), 2352)
             if sectors[i+24:i+28] in (b"\0\0\1\xba", b"\0\0\1\xb9")]
    require(len(packs) == 12448, "Unexpected pack count")
    dest.mkdir(parents=True, exist_ok=False)
    with ExitStack() as stack:
        def output(name):
            return stack.enter_context((dest / name).open("xb"))
        streams = {"audio": output("sound.mp2"), "video": output("video.m1v")}
        pcm, yuv = output("sound.s16"), output("video.yuv")
        src = stack.enter_context(av.open(io.BytesIO(b"".join(packs)), "r", format="mpeg"))
        pictures = frames = 0
        for packet in src.demux():
            kind = packet.stream.type
            streams[kind].write(bytes(packet))
            for frame in packet.decode():
                if kind == "video":
                    require((frame.width, frame.height, frame.format.name) == (352, 288, "yuv420p"),
                            "Unexpected picture format")
                    if frame.pts is not None:
                        require(frame.pts * frame.time_base * 25 == pictures, "Discontinuous video PTS")
                    yuv.write(frame.to_ndarray().tobytes())
                    pictures += 1
                else:
                    require((frame.samples, frame.sample_rate, frame.format.name) == (1152, 44100, "s16p"),
                            "Unexpected audio format")
                    pcm.write(frame.to_ndarray().T.astype("<i2").tobytes())
                    frames += 1
        require((pictures, frames) == (4142, 6358), "Truncated reference")
    require(digest(dest / "sound.mp2") == "b1db6f2f706bcf214c2359fb2971a35c0bb63eeadb0a2a685608670de23b0cca",
            "Wrong audio stream")
    require(digest(dest / "video.m1v") == "ec3cb43382c3be7a25ee9eed86cca201a1bd167e43b120c13728eb11ef8ae239",
            "Wrong video stream")
    print(f"PyAV {av.__version__} decoded {pictures} pictures and {frames} audio frames")


def bgr(yuv):
    # Compare at original pixel centers, with the same limited-range Rec. 601
    # conversion. Avoid conflating chroma resampling and decoder differences.
    raw = yuv.astype(np.int32)
    y = (raw[:288*352].reshape(288, 352) - 16) * 298 + 128
    chroma = raw[288*352:].reshape(2, 144, 176) - 128
    u, v = np.repeat(np.repeat(chroma, 2, axis=1), 2, axis=2)
    return np.clip(np.stack([y + 516*u, y - 100*u - 208*v, y + 409*v], axis=2) >> 8, 0, 255)


def compare(dest, replay):
    lines = (replay / "cannon-fmv.log").read_text(encoding="utf-8-sig").splitlines()
    numbers = {int(line.split()[1]): int(line.split(" picture ")[1].split()[0])
               for line in lines if line.startswith("CD ")}
    signals = [line.split() for line in lines if line.startswith("SIGNAL ")]
    require(len(numbers) == len(signals) == 21100 and numbers[8772] == 4137, "Need a complete natural-end replay")
    video = np.memmap(dest / "video.yuv", dtype=np.uint8, mode="r").reshape(4142, -1)
    diffs = []
    for field in [520, *range(600, 8701, 100), 8750]:
        # The field uses the image promoted at its *starting* VSYNC.
        picture = numbers[field - 1]
        require(1 <= picture <= 4142, f"No decoded picture before field {field}")
        data = (replay / "cannon-fmv" / f"frame-{field:06d}.bmp").read_bytes()
        offset = struct.unpack_from("<I", data, 10)[0]
        screen = np.frombuffer(data, dtype=np.uint8, offset=offset).reshape(313, 1816, 4)
        sample = screen[25:313, 400:1808:4, :3]
        delta = np.abs(sample - bgr(video[picture - 1]))
        require(delta.mean() < 1 and delta.max() <= 16, f"Picture mismatch at field {field}")
        diffs.append((delta.mean(), delta.max()))
    print(f"{len(diffs)} pictures, mean channel error {np.mean(diffs, axis=0)[0]:.4f}, "
          f"worst sample {max(d[1] for d in diffs)}")

    # Align the recorded stereo energy to the independent source with the
    # first decoded picture as time zero. Measure drift across the movie.
    samples = np.fromfile(dest / "sound.s16", dtype="<i2").reshape(-1, 2).astype(np.float64)
    cumulative = np.r_[0, np.cumsum((samples * samples).mean(axis=-1))]
    origin = next(int(line.split()[1]) for line in lines if line.startswith("FMV ") and " PIC " in line)
    lags, correlations = [], []
    for start in range(540, 8600, 700):
        events = signals[start-1:min(start+635, 8700)]
        actual = np.sqrt([int(e[9]) / (2 * int(e[6])) for e in events])
        ends = np.array([round((int(e[2]) - origin) * 44100 / 7093790) for e in events])
        sizes = np.array([round(int(e[6]) * 44100 / 48000) for e in events])
        def score(lag):
            rms = np.sqrt((cumulative[ends + lag] - cumulative[ends + lag - sizes]) / sizes)
            return np.corrcoef(actual, rms)[0, 1], lag
        correlation, lag = max(score(k) for k in range(-4410, 4411, 44))
        require(correlation > 0.99 and abs(lag) < 441, f"Audio mismatch near field {start}")
        lags.append(lag / 44.1)
        correlations.append(correlation)
    require(max(lags) - min(lags) < 2, "Audio drift exceeds two milliseconds")
    print(f"{len(lags)} audio windows, minimum correlation {min(correlations):.5f}, "
          f"lag {min(lags):.2f} to {max(lags):.2f} ms")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--media", type=Path, default=Path(r"D:\DATA\Images"))
    parser.add_argument("--reference", type=Path, required=True, help="New folder for private decoder input and output")
    parser.add_argument("--replay", type=Path, help="Optional directory produced by the cannon-fmv regression")
    parser.add_argument("--reuse", action="store_true", help="Compare a replay with an existing reference directory")
    args = parser.parse_args()
    if not args.reuse:
        reference(args.media, args.reference)
    elif not args.replay:
        parser.error("--reuse requires --replay")
    if args.replay:
        compare(args.reference, args.replay)


if __name__ == "__main__":
    main()
