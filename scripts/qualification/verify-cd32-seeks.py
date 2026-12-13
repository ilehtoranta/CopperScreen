"""Measure guest-visible CD32 read times on a disposable, padded data disc.

The input CD supplies the boot environment. Its game and movie are omitted.
The result, including that boot environment and all captures, stays private.
See README.md for the hardware comparison and measurement limits.
"""
import argparse
from pathlib import Path
from struct import pack, pack_into, unpack_from

from native_proof import NativeProof, digest, require
from qualification_media import Firmware, cd32

SOURCE = "3d20151840bb8668e8c29e62002cc0ef9defa7646472931c5aab95bdfe73649a"
PROBE = "c513964355c9efd9ff82e36c5aaddcd88bf007586b91555a33ba874ab58cd989"
MARKER = b"COPPERSCREEN.DRIVE.21---"
# Minima from two physical PAL CD32 runs. The 1k measurement varied.
# https://github.com/CopperlineHQ/Copperline/tree/main/tools/cd32-probe
HOPS = {500: (253, 254), 1000: (301, 433), 10000: (579, 579),
        100000: (1023, 1023), 200000: (1365, 1365)}
JOBS = [(1000 + delta, 1) for hop in HOPS for _ in range(3) for delta in (0, hop)]
JOBS += [(1200, 1), (1201, 64)]


def program():
    """A relocatable 68k AmigaDOS HUNK. Use only native Exec and device calls."""
    code = bytearray()
    patches = []
    data = {}

    def words(*values):
        for value in values:
            code.extend(pack(">H", value & 65535))

    def longword(*values):
        for value in values:
            code.extend(pack(">I", value))

    def lea(reg, label):
        words(0x41FA | (reg << 9))                 # LEA label(PC),An
        patches.append((len(code), label))
        words(0)

    def call(vector):
        words(0x4EAE, -vector)                    # JSR -vector(A6)

    def execbase():
        words(0x2C78, 4)                          # MOVEA.L 4.W,A6

    def clock(offset):
        words(0x2C4D, 0x41EC, offset)             # TimerBase in A5, result in d(A4)
        call(60)                                  # ReadEClock
        execbase()

    execbase()
    lea(4, "results")
    call(666)                                     # CreateMsgPort
    words(0x2440)                                 # A2 holds the reply port
    for name in ("timer", "cd"):
        words(0x204A, 0x7040)                     # A0 = port, D0 = 64
        call(654)                                 # CreateIORequest
        words(0x2640, 0x224B)                     # A3 and A1 = request
        lea(0, name)
        words(0x7000, 0x7200)                     # unit 0, flags 0
        call(444)                                 # OpenDevice
        words(0x28C0)                             # save result
        if name == "timer":
            words(0x2A6B, 20)                    # save io_Device as TimerBase

    words(0x377C, 33, 28, 0x42AB, 36)            # CD_CONFIG, io_Length = 0
    lea(0, "config")
    words(0x2748, 40, 0x224B)                     # io_Data = tags, A1 = request
    call(456)                                     # DoIO
    words(0x81AC, -4)                             # include config error in status
    words(0x203C)
    longword(64 * 2048)
    words(0x223C)
    longword(0x10003)                             # MEMF_CHIP | PUBLIC | CLEAR
    call(198)                                     # AllocMem
    words(0x2440, 0x28C0)                         # A2 holds the data buffer
    clock(0)
    words(0x2940, 8, 0x49EC, 12)                 # frequency, advance A4

    for sector, count in JOBS:
        words(0x377C, 2, 28, 0x426B, 30, 0x42AB, 32)  # CMD_READ, clear flags/error/actual
        words(0x277C)
        longword(count * 2048)
        words(36, 0x274A, 40)                    # length and data
        words(0x277C)
        longword(sector * 2048)
        words(44)                                # byte offset
        clock(0)
        words(0x224B)
        call(456)                                # DoIO
        words(0x2940, 20)                        # save error
        clock(8)
        words(0x296B, 32, 16, 0x296B, 44, 24, 0x49EC, 28)  # actual, offset, advance

    words(0x28BC)
    longword(0x454E4421)                         # "END!"
    words(0x7000)
    call(318)                                    # Wait(0), keeping results in Chip RAM
    words(0x60F8)
    data["config"] = len(code)
    longword(2, 150, 0, 0)                       # TAGCD_READSPEED, double speed, TAG_END
    for label, name in (("timer", b"timer.device\0"), ("cd", b"cd.device\0")):
        data[label] = len(code)
        code.extend(name)
    code.extend(bytes(-len(code) % 4))
    code.extend(MARKER)
    data["results"] = len(code)
    code.extend(bytes(24 + 28 * len(JOBS) + 4))
    for pos, label in patches:
        pack_into(">h", code, pos, data[label] - pos)
    length = len(code) // 4
    return pack(">8I", 0x3F3, 0, 1, 0, 0, length, 0x3E9, length) + code + pack(">I", 0x3F2)


def prepare(source, target):
    require(digest(source) == SOURCE, "Supply the Gods CD32 ISO specified in the qualification record")
    sectors = 220000
    with source.open("rb") as original, target.open("xb") as disc:
        disc.truncate(sectors * 2048)

        def put(lba, block):
            disc.seek(lba * 2048)
            disc.write(block)

        def copy(lba, length):
            original.seek(lba * 2048)
            put(lba, original.read(length))

        # Root, path tables, boot record, startup files, ROM driver support.
        # Leave the game and movie area blank. Preserve original file offsets.
        copy(0, 35 * 2048)
        copy(34442, 4096)
        for location, size in [(34461, 92), (34462, 13484), (34469, 2168), (34471, 10484),
                               (34477, 7684), (34481, 232), (34482, 7360)]:
            copy(location, size)
        payload = program()
        require(len(payload) <= 34776, "Guest program no longer fits the reserved region")
        put(34444, payload)
        put(34486, b"cd0:c/freeanim\ncd0:c/setpatch quiet\ncd0:c/cdgsxl\n;".ljust(137, b" ") + b"\n")
        # ISO 9660 stores both endian forms of each length.
        for lba, field, length in [(16, 80, sectors), (33, 78, len(payload))]:
            disc.seek(lba * 2048 + field)
            disc.write(pack("<I", length) + pack(">I", length))
    require(digest(target) == PROBE, "The generated probe disc differs from the measured input")


def check(memory):
    results = []
    pos = 0
    size = 24 + 28 * len(JOBS)
    while (hit := memory.find(MARKER, pos)) >= 0:
        pos = hit + len(MARKER)
        if memory[pos + size:pos + size + 4] == b"END!":
            results.append(pos)
    require(len(results) == 1, "Expected one completed probe in Chip RAM")
    start = results[0]
    timer, cd, pointer, entry, frequency = unpack_from(">IIIQI", memory, start)
    require(not timer and not cd and pointer and frequency == 709379, "Guest setup or PAL E-clock failed")
    print(f"PAL probe entry at {entry / frequency:.3f} s")
    times = {}
    for i, (lba, count) in enumerate(JOBS):
        before, after, actual, error, offset = unpack_from(">QQIII", memory, start + 24 + i * 28)
        require(not error and actual == count * 2048 and offset == lba * 2048 and after > before,
                f"Bad read for LBA {lba}, count {count}")
        if lba != 1000:
            times.setdefault(lba, []).append((after - before) * 1000 / frequency)
    failures = []
    for hop, (low, high) in HOPS.items():
        durations = times[1000 + hop]
        print(f"+{hop} sectors, three trials in ms " + ", ".join(f"{n:.2f}" for n in durations))
        # Two sector times of slack for spindle and guest dispatch phase.
        if not low - 2000 / 150 <= min(durations) <= high + 2000 / 150:
            failures.append(str(hop))
    sequential = times[1201][0]
    print(f"64 sequential sectors in {sequential:.2f} ms")
    require(abs(sequential - 64000 / 150) < 1000 / 150, "Double-speed streaming rate changed")
    require(not failures, "Read latency outside the reference range for " + ", ".join(failures))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--media", type=Path, default=Path(r"D:\DATA\Images"))
    parser.add_argument("--roms", type=Path, required=True)
    parser.add_argument("--runner", type=Path, required=True)
    parser.add_argument("--directory", type=Path, required=True, help="New directory for the private disc and capture")
    options = parser.parse_args()
    proof = NativeProof(options.runner, options.directory)
    args = cd32(Firmware(options.roms.resolve(), proof.runner))
    name = "Gods (2015-12-31)(Renegade)[f www.cd32.co.uk]"
    iso = proof.directory / "probe.iso"
    prepare(options.media / "Games" / "CD32" / name / (name + ".iso"), iso)
    output = proof.directory / "captures"
    proof.run("seeks", args + ["--cd", iso, "--cd-trace", "--boot-probe", output,
                               "--boot-probe-interval", "2350"], 2350)
    check((output / "frame-002350.chipram").read_bytes())


if __name__ == "__main__":
    main()
