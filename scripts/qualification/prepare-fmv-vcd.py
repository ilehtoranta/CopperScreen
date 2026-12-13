"""Author a small, redistributable test Video CD using FFmpeg and GNU VCDImager."""
import argparse
import hashlib
from pathlib import Path
import subprocess


def finish_sequence(path):
    """Use the last pack's padding for an explicit, word-aligned video end."""
    data = bytearray(path.read_bytes())
    # FFmpeg's VCD target uses fixed 2324-byte packs. Retain every original
    # compressed byte, timestamp, sector offset and mux rate.
    total = 0
    packet = end = 0
    for start in range(0, len(data), 2324):
        p = start + 12
        if data[p:p+4] != b"\0\0\1\xe0":
            continue
        length = int.from_bytes(data[p+4:p+6], "big")
        header = {0x0f: 1, 0x21: 5, 0x31: 10}.get(data[p+6])
        if header is None or length < header or length + 18 > 2324:
            raise ValueError(f"Unknown video pack layout at {start}")
        packet, end = p, p + 6 + length
        total += length - header
    if not packet or data[end:end+4] != b"\0\0\1\xbe":
        raise ValueError("Expected padding directly after the last video packet")
    n = int.from_bytes(data[end+4:end+6], "big")
    suffix = (b"\0" if total & 1 else b"") + b"\0\0\1\xb7"
    if n < len(suffix) + 1 or end + 6 + n != packet - 12 + 2324:
        raise ValueError("Final video pack has insufficient padding")
    data[packet+4:packet+6] = (end - (packet + 6) + len(suffix)).to_bytes(2, "big")
    data[end:end+6+n] = (suffix + b"\0\0\1\xbe" + (n - len(suffix)).to_bytes(2, "big")
                          + data[end+6:end+6+n-len(suffix)])
    path.write_bytes(data)
    print(f"Video payload {total} bytes, with sequence end {total + len(suffix)} bytes")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("directory", type=Path)
    parser.add_argument("--ffmpeg", default="ffmpeg")
    parser.add_argument("--vcdimager", default="vcdimager")
    parser.add_argument("--ntsc", action="store_true")
    parser.add_argument("--unterminated", action="store_true",
                        help="Leave FFmpeg's original tail in place for the underflow control")
    args = parser.parse_args()
    args.directory.mkdir(parents=True, exist_ok=False)
    standard, height, rate = ("ntsc", 240, "30000/1001") if args.ntsc else ("pal", 288, "25")
    # Three bright frames per second in PAL. A 997 Hz audio pulse starts on
    # the same second as the flash. The pattern keeps motion compensation busy.
    subprocess.run([
        args.ffmpeg, "-hide_banner", "-loglevel", "error", "-nostdin",
        "-f", "lavfi", "-i", f"testsrc2=size=352x{height}:rate={rate}:duration=24",
        "-f", "lavfi", "-i", r"aevalsrc=0.5*sin(2*PI*997*t)*lt(mod(t\,1)\,0.12):s=44100:d=24",
        "-vf", r"drawbox=x=0:y=0:w=iw:h=ih:color=white:t=fill:enable=lt(mod(t\,1)\,0.12)",
        "-target", f"{standard}-vcd", "-g", "12", "-bf", "2", "-threads", "1",
        "-ac", "2", "sequence.mpg",
    ], cwd=args.directory, check=True)
    if not args.unterminated:
        finish_sequence(args.directory / "sequence.mpg")
    subprocess.run([args.vcdimager, "-t", "vcd2", "-l", "COPPERSCREEN", "-c", "signals.cue",
                    "-b", "signals.bin", "sequence.mpg"], cwd=args.directory, check=True)
    for name in ("signals.cue", "signals.bin", "sequence.mpg"):
        with (args.directory / name).open("rb") as source:
            print(hashlib.file_digest(source, "sha256").hexdigest(), name)


if __name__ == "__main__":
    main()
