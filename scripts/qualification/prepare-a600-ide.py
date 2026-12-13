"""Create or verify a disposable AmigaDOS boot disk. Requires amitools 0.10.1.

Use --create on a new directory, boot the resulting HDF twice with writable
Gayle IDE and native Kickstart 37.350, then use --verify on that directory.
No firmware, host gateway, Workbench files or assembler are required.
"""
import argparse
import os
import struct
from pathlib import Path
from amitools.tools import rdbtool, xdftool

DATA = bytes((n * 17 + (n >> 5)) & 255 for n in range(1200))
MARK = b"Second boot compared 1200 bytes through dos.library.\n"


def program():
    code = bytearray()
    labels, refs = {}, []

    def op(*words):
        code.extend(struct.pack(f">{len(words)}H", *[w & 65535 for w in words]))

    def label(name):
        labels[name] = len(code)

    def relative(opcode, name):
        op(opcode)
        refs.append((len(code), name))
        op(0)

    def library(offset):
        op(0x4eae, -offset)

    def filename(name, mode):
        relative(0x43fa, name)  # lea name(pc),a1
        op(0x2209, 0x243c, 0, mode)
        library(30)  # dos.Open
        op(0x2800)  # move.l d0,d4

    def write_file(name, source, length):
        filename(name, 1006)
        relative(0x6700, "error")
        op(0x2204)  # move.l d4,d1
        relative(0x43fa, source)
        op(0x2409, 0x263c, 0, length)
        library(48)  # dos.Write
        op(0x2a00, 0x2204)
        library(36)  # dos.Close
        op(0x0c85, 0, length)  # cmpi.l #length,d5
        relative(0x6600, "error")

    op(0x48e7, 0x3f3e, 0x2c78, 4)  # save D2-D7/A2-A6 and fetch ExecBase
    relative(0x43fa, "dos")
    op(0x7000)
    library(552)  # exec.OpenLibrary
    op(0x4a80)
    relative(0x6700, "exit")
    op(0x2c40)
    filename("proof", 1005)
    relative(0x6700, "first")
    op(0x2204)
    relative(0x43fa, "buffer")
    op(0x2409, 0x263c, 0, len(DATA))
    library(42)  # dos.Read
    op(0x2a00, 0x2204)
    library(36)
    op(0x0c85, 0, len(DATA))
    relative(0x6600, "error")
    relative(0x41fa, "buffer")
    relative(0x43fa, "data")
    op(0x3a3c, len(DATA) - 1)
    label("check")
    op(0xb308)  # cmpm.b (a0)+,(a1)+
    relative(0x6600, "error")
    relative(0x51cd, "check")  # dbra d5,check
    write_file("verified", "message", len(MARK))
    relative(0x43fa, "message")
    op(0x2a09, 0x7c00 + len(MARK))
    relative(0x6000, "print")
    label("first")
    write_file("proof", "data", len(DATA))
    relative(0x43fa, "created")
    op(0x2a09, 0x7c00 + len(CREATED))
    relative(0x6000, "print")
    label("error")
    relative(0x43fa, "failure")
    op(0x2a09, 0x7c00 + len(FAIL))
    label("print")
    library(60)  # dos.Output
    op(0x2200, 0x2405, 0x2606)
    library(48)
    op(0x224e, 0x2c78, 4)
    library(414)  # exec.CloseLibrary
    label("exit")
    op(0x4cdf, 0x7cfc, 0x7000, 0x4e75)
    for name, value in [("dos", b"dos.library\0"), ("proof", b"SYS:proof.bin\0"),
                        ("verified", b"SYS:verified.txt\0"), ("created", CREATED),
                        ("message", MARK), ("failure", FAIL), ("data", DATA),
                        ("buffer", bytes(len(DATA)))]:
        label(name)
        code.extend(value)
        if len(code) & 1:
            code.append(0)
    for pos, name in refs:
        struct.pack_into(">h", code, pos, labels[name] - pos)
    code.extend(bytes(-len(code) % 4))
    size = len(code) // 4
    return struct.pack(">8I", 1011, 0, 1, 0, 0, size, 1001, size) + code + struct.pack(">I", 1010)


CREATED = b"Guest wrote 1200 bytes. Cold boot to check them.\n"
FAIL = b"IDE guest read, write or comparison failed.\n"


def disk(*args):
    if xdftool.main(["boot.hdf", "open", "part=DH0", "+", *args]):
        raise RuntimeError("Image operation failed")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    mode = parser.add_mutually_exclusive_group(required=True)
    mode.add_argument("--create", action="store_true")
    mode.add_argument("--verify", action="store_true")
    parser.add_argument("directory", type=Path)
    args = parser.parse_args()
    if args.create:
        args.directory.mkdir(parents=True, exist_ok=False)
    os.chdir(args.directory)
    if args.create:
        Path("probe").write_bytes(program())
        Path("startup").write_bytes(b"SYS:probe\n")
        if rdbtool.main("boot.hdf create size=8M + init + add size=100% bootable automount dostype=DOS1 name=DH0".split()):
            raise RuntimeError("Failed to build a disposable RDB")
        disk("format", "SYSTEM", "ffs", "+", "makedir", "S", "+", "write", "startup",
             "S/Startup-Sequence", "+", "write", "probe", "probe")
    else:
        from amitools.fs.ADFSVolume import ADFSVolume
        from amitools.fs.FSString import FSString
        from amitools.fs.blkdev.BlkDevFactory import BlkDevFactory
        device = BlkDevFactory().open("boot.hdf", read_only=True, options={"part": "DH0"})
        try:
            volume = ADFSVolume(device)
            volume.open()
            for name, expected in [("proof.bin", DATA), ("verified.txt", MARK)]:
                if bytes(volume.read_file(FSString(name))) != expected:
                    raise RuntimeError("Incorrect file contents for " + name)
            print("PASS 1200-byte guest write and second-boot comparison")
        finally:
            device.close()


if __name__ == "__main__":
    main()
