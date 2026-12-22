"""Build a standalone Amiga DD boot block. No assembler, OS files or ROM data."""
import argparse
import hashlib
from pathlib import Path
import struct


def build():
    # Offsets are relative to the boot block. Kickstart loads it in Chip RAM.
    block = bytearray(b"DOS\0" + struct.pack(">II", 0, 880))
    labels = {}
    fixups = {}

    def words(*values):
        block.extend(struct.pack(f">{len(values)}H", *values))

    def relative(op, label):
        words(op)
        fixups[len(block)] = label
        words(0)

    def custom(register, value):
        words(0x3D7C, value, register)  # move.w #value,register(a6)

    def band(index, source=0):
        words(0x3340 | source, 8 * index + 6)  # move.w Dn,COLOR00 operand(a1)

    words(0x2C78, 4)                    # movea.l 4.w,a6
    relative(0x4BFA, "supervisor")      # lea supervisor(pc),a5
    words(0x4EAE, 0xFFE2)               # jsr Exec Supervisor(a6)
    labels["supervisor"] = len(block)
    words(0x46FC, 0x2700, 0x2C7C, 0xDF, 0xF000)
    for reg in (0x09A, 0x096, 0x09E):   # disable interrupts, DMA and modulation
        custom(reg, 0x7FFF)
    custom(0x100, 0x0200)               # no bitplanes or interlace
    custom(0x180, 0)
    relative(0x43FA, "copper")
    words(0x2D49, 0x080)                # move.l a1,COP1LC(a6)
    relative(0x41FA, "wave")
    for base in (0xA0, 0xB0):           # AUD0 left, AUD1 right
        words(0x2D48, base)             # move.l a0,AUDxLC(a6)
        custom(base + 4, 8)             # 16 signed samples
        custom(base + 6, 222)           # about 1 kHz at both board clocks
        custom(base + 8, 0)
    relative(0x41FA, "vblank")
    words(0x21C8, 0x006C)               # move.l a0,level 3 vector
    custom(0x096, 0x8283)               # master, Copper, AUD0 and AUD1
    custom(0x09C, 0x7FFF)
    custom(0x09A, 0xC020)               # enable vertical blank only
    words(0x7E00)                       # moveq #0,d7 (field)

    labels["loop"] = len(block)
    words(0x4E72, 0x2000)               # stop until vertical blank
    words(0x7200)                       # moveq #0,d1 (even parity)
    for bit in range(8):
        words(0x0807, bit, 0x56C0, 0x4880, 0xB141)  # btst, sne d0, ext.w, eor.w d0,d1
        band(2 + bit)
    band(10, 1)
    for bit in (6, 7):                  # active-low CIAA PRA buttons
        words(0x0839, bit, 0xBF, 0xE001, 0x57C0, 0x4880)
        band(11 + bit - 6)
    words(0x3007, 0x0240, 63, 0x0C40, 5, 0x55C0, 0x4880)  # d0 = (field % 64 < 5) ? -1 : 0
    band(13)
    words(0x0240, 32, 0x7200)          # left volume mask, right zero
    words(0x0807, 6, 0x6702, 0xC141)   # alternate stereo sides with exg d0,d1
    words(0x3D40, 0x0A8, 0x3D41, 0x0B8)
    words(0x5247)                       # addq.w #1,d7
    relative(0x6000, "loop")
    labels["vblank"] = len(block)
    custom(0x09C, 0x0020)
    words(0x4E73)                       # rte

    labels["copper"] = len(block)
    for i in range(17):                 # 16 ten-line bands then black
        words(((60 + i * 10) << 8) | 1, 0xFFFE, 0x0180, 0xFFF if i in (0, 15) else 0)
    words(0xFFFF, 0xFFFE)
    labels["wave"] = len(block)
    block.extend(struct.pack("16b", 0, 42, 78, 102, 110, 102, 78, 42,
                             0, -42, -78, -102, -110, -102, -78, -42))
    for offset, label in fixups.items():
        struct.pack_into(">h", block, offset, labels[label] - offset)
    block.extend(bytes(1024 - len(block)))
    total = sum(struct.unpack(">256I", block))
    while total >> 32:
        total = (total & 0xFFFFFFFF) + (total >> 32)
    struct.pack_into(">I", block, 4, total ^ 0xFFFFFFFF)
    return bytes(block) + bytes(901120 - len(block))


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    disk = build()
    with args.output.open("xb") as target:
        target.write(disk)
    print(hashlib.sha256(disk).hexdigest(), args.output)
