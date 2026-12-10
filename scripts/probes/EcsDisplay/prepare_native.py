"""Build an original 68000 OpenScreenTagList probe for a supplied FFS/RDB image.

No ROM, OS, or monitor-driver bytes are distributed. Native Kickstart allocates
the screen, builds its Copper list, draws four panels, and writes the proof file.
Stock probes use NDK library vectors and SA_* tags. Separately named programmed
probes take chipset ownership after native screen allocation and proof I/O.
The physical sprite variant can also be exported as a standalone Amiga program.
"""
import argparse
import hashlib
import json
import struct
from pathlib import Path

from sprite_cases import (
    BPLEN_SWEEP_MARKER, CASE_LAYOUTS, DDFSTOP_MARKER, EXTENDED_MARKER, LIVE_DDFSTOP_MARKER,
    LIVE_SCROLL_MARKER, MARKER, SCROLL_MARKER, SWEEP_MARKER,
)

p = argparse.ArgumentParser(description=__doc__)
p.add_argument('source', type=Path, nargs='?', help='Pristine FFS/RDB image, omitted with --program-only')
p.add_argument('output', type=Path)
p.add_argument('--mode', choices=['super', 'super-lace', 'ntsc-super', 'productivity',
                                'programmed-ntsc-super', 'programmed-productivity', 'super-sprites',
                                'super-sprites-hardware', 'super-sprites-hardware-extended',
                                'super-sprites-hardware-scroll', 'super-sprites-hardware-live-scroll',
                                'super-sprites-hardware-scroll-sweep', 'super-sprites-hardware-ddfstop-sweep',
                                'super-sprites-hardware-live-ddfstop-sweep', 'super-sprites-hardware-bplen-sweep'],
               default='super')
p.add_argument('--program-only', action='store_true', help='Write only the original Amiga Hunk executable')
p.add_argument('--ndk', type=Path, required=True, help='Directory containing supplied FD library definitions')
p.add_argument('--diagnostics', action='store_true', help='Write native mode availability and screen return data')
a = p.parse_args()
if a.program_only and a.source is not None:
    p.error('--program-only takes just the output program path')
if not a.program_only and a.source is None:
    p.error('supply a source hardfile and output path, or use --program-only')
mode, width, height = {
    'super': (0x29020, 1280, 256),
    'super-lace': (0x29024, 1280, 512),
    'ntsc-super': (0x19020, 1280, 200),
    'productivity': (0x39024, 640, 480),  # VGAPRODUCT_KEY; ModeID bits are not BPLCON0 bits
    'programmed-ntsc-super': (0x29020, 1280, 200),
    'programmed-productivity': (0x29020, 640, 480),
    'super-sprites': (0x29020, 1280, 256),
    'super-sprites-hardware': (0x29020, 1280, 256),
    'super-sprites-hardware-extended': (0x29020, 1280, 256),
    'super-sprites-hardware-scroll': (0x29020, 1280, 256),
    'super-sprites-hardware-live-scroll': (0x29020, 1280, 256),
    'super-sprites-hardware-scroll-sweep': (0x29020, 1280, 256),
    'super-sprites-hardware-ddfstop-sweep': (0x29020, 1280, 256),
    'super-sprites-hardware-live-ddfstop-sweep': (0x29020, 1280, 256),
    'super-sprites-hardware-bplen-sweep': (0x29020, 1280, 256),
}[a.mode]
programmed = a.mode.startswith('programmed-')
marker = {
    'super-sprites-hardware-extended': EXTENDED_MARKER,
    'super-sprites-hardware-scroll': SCROLL_MARKER,
    'super-sprites-hardware-live-scroll': LIVE_SCROLL_MARKER,
    'super-sprites-hardware-scroll-sweep': SWEEP_MARKER,
    'super-sprites-hardware-ddfstop-sweep': DDFSTOP_MARKER,
    'super-sprites-hardware-live-ddfstop-sweep': LIVE_DDFSTOP_MARKER,
    'super-sprites-hardware-bplen-sweep': BPLEN_SWEEP_MARKER,
}.get(a.mode, MARKER)
scroll = marker in (SCROLL_MARKER, LIVE_SCROLL_MARKER, SWEEP_MARKER)
extended = marker != MARKER
hardware = extended or a.mode == 'super-sprites-hardware'
sprite_probe = hardware or a.mode == 'super-sprites'
layout = CASE_LAYOUTS[marker]
cases = layout.cases
CAPTURE_FIELDS = 300
CLXDAT_FILE = 'ecs-clxdat.bin'
CLXDAT_BYTES = len(marker) + 4 * len(cases)
GFX_ACTIVE_VIEW, GFX_COPINIT = 34, 38
DMA_DISPLAY = 0x05e0  # BLTPRI, BPLEN, COPEN, BLTEN, SPREN.
HUNKF_CHIP = 0x40000000

def vectors(name):
    result, bias = {}, 0
    for line in (a.ndk / name).read_text().splitlines():
        if line.startswith('##bias'): bias = int(line.split()[1])
        elif line and not line.startswith(('*', '#')):
            result[line.split('(')[0]] = -bias
            bias += 6
    return result

gfx, intuition, dos = [vectors(n + '_LIB.FD') for n in ('GRAPHICS', 'INTUITION', 'DOS')]
code, labels, fixes = bytearray(), {}, []
def words(*values):
    for v in values: code.extend(struct.pack('>H', v & 0xffff))
def long(v): code.extend(struct.pack('>I', v & 0xffffffff))
def label(n): labels[n] = len(code)
def relative(op, n):
    words(op); fixes.append((len(code), n)); words(0)
def lea(n, reg): relative(0x41fa + reg * 0x200, n)
def jsr(v): words(0x4eae, v)
def moveq(reg, value): words(0x7000 + reg * 0x200 + (value & 255))
def immediate(reg, v): words(0x203c + reg * 0x200); long(v)
def custom(r, v):
    words(0x33fc, v); long(0xdff000 + r)
def read_custom(r):
    words(0x3039); long(0xdff000 + r)
def write_custom_d0(r):
    words(0x33c0); long(0xdff000 + r)
def wait_line(name, line):
    label(name)
    read_custom(0x006)
    words(0x0240, 0xff00, 0x0c40, line << 8)  # andi.w / cmpi.w against VHPOSR
    relative(0x6600, name)
def install_copper():
    # d0 holds the list address.
    write_custom_d0(0x082)
    words(0x4840)  # swap d0
    write_custom_d0(0x080)
def restore_mask(reg, mask, custom_register):
    words(0x3000 + reg, 0x0240, mask, 0x0040, 0x8000)  # move.w / andi.w / ori.w
    write_custom_d0(custom_register)

words(0x48e7, 0x3f3e)                     # movem.l d2-d7/a2-a6,-(sp)
if hardware:
    for register in (2, 3, 4, 5):
        words(0x207c + register * 0x200); long(0)  # Clear owned pointers for failure cleanup.
for name, register in [('intuition', 4), ('graphics', 5), ('dos', 2)]:
    words(0x2c78, 4)                       # ExecBase from address 4
    lea(name, 1); moveq(0, 36); jsr(-552)  # OpenLibrary(name,36)
    words(0x4a80); relative(0x6700, 'fail')
    words(0x2040 + register * 0x200)       # movea.l d0,areg
if hardware:
    read_custom(0x07c)
    words(0x0240, 0x00ff, 0x0c40, 0x00fc)  # DENISEID low byte identifies the 8373.
    relative(0x6600, 'fail')
if a.diagnostics:
    words(0x2c4d); immediate(0, mode); jsr(gfx['ModeNotAvailable']); words(0x2e00)
words(0x2c4c, 0x207c); long(0)             # IntuitionBase, newScreen=NULL
lea('tags', 1); jsr(intuition['OpenScreenTagList'])
if a.diagnostics:
    words(0x2640)                         # preserve screen across guest DOS calls
    lea('diagnostic', 0); words(0x2087, 0x2140, 4, 0x4a80)
    relative(0x6700, 'diagnostic-write')
    words(0x316b, 12, 8, 0x316b, 14, 10)
    label('diagnostic-write')
    words(0x2c4a); lea('diagnostic-name', 0); words(0x2208); immediate(2, 1006); jsr(dos['Open'])
    words(0x2800, 0x4a80); relative(0x6700, 'fail')
    words(0x2204); lea('diagnostic', 0); words(0x2408); immediate(3, 12); jsr(dos['Write'])
    words(0x2204); jsr(dos['Close']); words(0x200b)
words(0x4a80); relative(0x6700, 'fail')
words(0x2640)                             # screen -> a3
for offset, value in [(12, width), (14, height)]:
    words(0x302b, offset, 0x0c40, value)    # native Screen geometry must match
    relative(0x6600, 'fail')
words(0x2c4d)                             # GfxBase
for index, rgb in enumerate([(0, 0, 0), (15, 15, 15), (15, 0, 0), (0, 0, 15)]):
    words(0x41eb, 44)                     # &screen->ViewPort
    moveq(0, index)
    for r, value in enumerate(rgb, 1): moveq(r, value)
    jsr(gfx['SetRGB4'])
for pen, bounds in enumerate([(0, 16, width//2-1, height//2-1),
                             (width//2, 16, width-1, height//2-1),
                             (0, height//2, width//2-1, height-1),
                             (width//2, height//2, width-1, height-1)]):
    words(0x43eb, 84); moveq(0, pen); jsr(gfx['SetAPen'])
    words(0x43eb, 84)
    for r, value in enumerate(bounds): immediate(r, value)
    jsr(gfx['RectFill'])
jsr(gfx['WaitBlit'])                       # finish all drawing before taking chipset ownership
proof = f'Native ECS {a.mode} {width}x{height} screen opened\n'.encode()
if not hardware:
    # The replay fixtures retain their original guest DOS proof.
    words(0x2c4a); lea('proofname', 0); words(0x2208); immediate(2, 1006); jsr(dos['Open'])
    words(0x2800, 0x4a80); relative(0x6700, 'fail')
    words(0x2204); lea('proof', 0); words(0x2408)
    immediate(3, len(proof)); jsr(dos['Write']); words(0x2204); jsr(dos['Close'])
if programmed:
    # Non-default monitor launchers are not on the supplied Workbench/Install media.
    # This separate hardware probe takes ownership after native ROM allocation,
    # drawing and DOS proof I/O. It does not stand in for the stock VGA driver.
    words(0x2c78, 4); jsr(-132); jsr(-120)  # Forbid, Disable
    custom(0x096, 0x7fff); custom(0x09a, 0x7fff)
    lea('copper', 0)
    for screen_offset, low_offset, high_offset in [(192, 6, 2), (196, 14, 10)]:
        words(0x202b, screen_offset, 0x3140, low_offset, 0x4840, 0x3140, high_offset)
    words(0x2008, 0x33c0); long(0xdff082)
    words(0x4840, 0x33c0); long(0xdff080)
    timing = [(0x1c0,113), (0x1c8,524), (0x1c2,8), (0x1de,0),
                 (0x1ca,3), (0x1e0,0), (0x1e2,57),
                 (0x1c4,105), (0x1c6,19), (0x1cc,510), (0x1ce,30),
                 (0x1dc,0x5b80), (0x100,0x2271), (0x08e,0x1e29),
                 (0x090,0xfec9), (0x1e4,0x0100), (0x092,0x12),
                 (0x094,0x58), (0x108,0), (0x10a,0)] if a.mode == 'programmed-productivity' else [
                 (0x1dc,0), (0x100,0x2241), (0x08e,0x2c81),
                 (0x090,0xf4c1), (0x1e4,0x2000), (0x092,0x38),
                 (0x094,0xd8), (0x108,0xfff8), (0x10a,0xfff8)]
    for r, v in timing + [(0x102,0), (0x106,0x10), (0x088,0), (0x096,0x8380)]: custom(r,v)
    words(0x60fe)                         # unprivileged task holds mode; STOP would trap
if sprite_probe:
    if hardware:
        words(0x2c4d); jsr(gfx['OwnBlitter']); jsr(gfx['WaitBlit'])
        words(0x282d, GFX_ACTIVE_VIEW)  # move.l GfxBase->ActiView,d4
        words(0x227c); long(0)  # a1 = NULL
        jsr(gfx['LoadView']); jsr(gfx['WaitTOF']); jsr(gfx['WaitTOF'])
    words(0x2c78, 4); jsr(-132); jsr(-120)  # Exec Forbid, Disable
    if hardware:
        read_custom(0x002); words(0x3a00)  # DMACONR -> d5
        read_custom(0x01c); words(0x3c00)  # INTENAR -> d6
    custom(0x096, DMA_DISPLAY if hardware else 0x7fff)
    custom(0x09a, 0x7fff)
    for index, case in enumerate(cases):
        plane_count = 1 if case.plane2 is None else 2
        for plane in range(plane_count):
            data_label = f'sprite-plane-{plane}-{index}'
            lea(data_label, 1); lea(f'sprite-pointer-{index}', 0)
            offset = 8 * plane
            words(0x2009, 0x3140, offset + 6, 0x4840, 0x3140, offset + 2)
    lea('sprite-copper', 0)
    words(0x2008, 0x33c0); long(0xdff082)
    words(0x4840, 0x33c0); long(0xdff080)
    for r, v in [(0x1dc,0x20), (0x100,0x1240), (0x102,0), (0x106,0),
                 (0x08e,0x2c81), (0x090,0x2cc1), (0x1e4,0x2100),
                 (0x092,0x38), (0x094,0x58), (0x108,0), (0x10a,0),
                 (0x098,0x0041), (0x088,0), (0x096,0x8280)]:
        custom(r, v)

    wait_line('sprite-field-anchor', 248)  # Sample the next complete field.
    lea('sprite-results', 0)
    for index in range(len(cases)):
        y = layout.line_for(index)
        wait_line(f'sprite-clear-{index}', y - 1); read_custom(0x00e)
        wait_line(f'sprite-read-{index}', y + 1)
        for _ in range(2):
            read_custom(0x00e); words(0x30c0)  # move.w d0,(a0)+

    # Publish the marker only after the last result. Split it across immediate
    # stores so the native file cache cannot contain a duplicate live marker.
    lea('sprite-marker', 0)
    for offset in range(0, len(marker), 4):
        words(0x20fc); long(int.from_bytes(marker[offset:offset+4], 'big'))  # move.l #imm,(a0)+
    if hardware:
        # A fixed PAL capture window keeps the custom raster available before DOS resumes.
        immediate(7, CAPTURE_FIELDS - 1)
        wait_line('hardware-capture-start', 247)
        wait_line('hardware-capture-end', 248)
        relative(0x51cf, 'hardware-capture-start')  # dbra d7

        # Restore the system Copper before allowing interrupts and task switching.
        custom(0x096, DMA_DISPLAY | 0x0200)
        custom(0x100, 0x0200)
        words(0x202d, GFX_COPINIT)  # move.l GfxBase->copinit,d0
        install_copper()
        custom(0x088, 0)
        restore_mask(5, 0x07ff, 0x096)
        restore_mask(6, 0x7fff, 0x09a)
        jsr(-126); jsr(-138)  # Exec Enable, Permit
        words(0x2c4d, 0x2244)  # GraphicsBase, saved View -> a1
        jsr(gfx['LoadView']); jsr(gfx['WaitTOF']); jsr(gfx['WaitTOF'])
        jsr(gfx['DisownBlitter'])

        words(0x2c4a); lea('clxdat-file', 0); words(0x2208)
        immediate(2, 1006); jsr(dos['Open'])
        words(0x2800, 0x4a80); relative(0x6700, 'fail')
        words(0x2204); lea('sprite-marker', 0); words(0x2408)
        immediate(3, CLXDAT_BYTES); jsr(dos['Write'])
        words(0x2a00, 0x2204); jsr(dos['Close'])  # Save byte count, then close even on short write.
        words(0x4a80); relative(0x6700, 'fail')
        words(0x0c85); long(CLXDAT_BYTES)  # cmpi.l #CLXDAT_BYTES,d5
        relative(0x6600, 'fail')
        moveq(0, 0); relative(0x6000, 'exit')
    else:
        words(0x60fe)
words(0x2c4d); immediate(7, 6000)
label('wait'); jsr(gfx['WaitTOF']); relative(0x51cf, 'wait')  # dbra d7
words(0x2c4c, 0x204b); jsr(intuition['CloseScreen']); moveq(0, 0)
relative(0x6000, 'exit')
label('fail'); moveq(0, 20)
label('exit')
if hardware:
    words(0x2e00, 0x200b)  # Save return code in d7, check the owned Screen.
    relative(0x6700, 'hardware-message')
    words(0x2c4c, 0x204b); jsr(intuition['CloseScreen'])
    label('hardware-message')
    words(0x200a); relative(0x6700, 'hardware-close-libraries')
    lea('hardware-success', 0)
    words(0x4a87); relative(0x6700, 'hardware-print')
    lea('hardware-error', 0)
    label('hardware-print')
    words(0x2c4a, 0x2208); jsr(dos['PutStr'])
    label('hardware-close-libraries')
    words(0x2c78, 4)
    for register in (5, 4, 2):
        words(0x2248 + register); jsr(-414)  # CloseLibrary accepts NULL on V36+.
    words(0x2007)  # Restore Shell return code.
words(0x4cdf, 0x7cfc, 0x4e75)
for name in ('intuition', 'graphics', 'dos'):
    label(name); code.extend((name + '.library\0').encode())
    if len(code) & 1: code.append(0)
if hardware:
    for name, value in [
        ('clxdat-file', f'PROGDIR:{CLXDAT_FILE}'),
        ('hardware-success', f'Saved PROGDIR:{CLXDAT_FILE}\n'),
        ('hardware-error', 'ECS sprite probe failed. Check Denise, PAL mode, and the writable program directory.\n'),
    ]:
        label(name); code.extend(value.encode() + b'\0')
else:
    label('proofname'); code.extend(b'SYS:ecs-screen-proof.txt\0')
    label('proof'); code.extend(proof)
if len(code) & 1: code.append(0)
if a.diagnostics:
    label('diagnostic-name'); code.extend(b'SYS:ecs-mode-diagnostic.bin\0')
    if len(code) & 1: code.append(0)
    label('diagnostic'); code.extend(bytes(12))
label('tags')
for tag, value in [(0x80000023, width), (0x80000024, height), (0x80000025, 2),
                   (0x80000032, mode), (0x8000002d, 15), (0x80000038, 1), (0, 0)]:
    long(tag); long(value)
if programmed:
    label('copper')
    for r in [0x0e0,0x0e2,0x0e4,0x0e6]: words(r,0)
    colors = [(0,0,0),(3,3,3),(3,0,0),(0,0,3)]
    for i in range(16):
        left, right = colors[i&3], colors[i>>2]
        encoded = sum(((left[c]<<2)|right[c]) << (8-c*4) for c in range(3))
        words(0x180+i*2, encoded)
    words(0xffff,0xfffe)
if sprite_probe:
    label('sprite-copper')
    bplcon1 = 0
    if scroll:
        words(0x102, bplcon1)  # Prevent the last scroll case from carrying into the next field.
    palette = {
        1: 0xc03, 4: 0x030, 5: 0x0f3,
        17: 0xc00, 20: 0x300, 21: 0xfff, 25: 0x0f3, 27: 0xc03,
    }
    if extended:
        palette.update({2: 0x303, 7: 0xCC0, 29: 0xFFC})
    for i in range(32):
        words(0x180 + 2*i, palette.get(i, 0))
    for i in range(8):
        words(0x142 + 8*i, 0)
    for index, case in enumerate(cases):
        y = layout.line_for(index)
        words(y << 8 | 1, 0xfffe, 0x104, case.priority)
        if extended:
            bplcon0 = 0x1240 if case.plane2 is None else 0x2240
            if case.dual_playfield: bplcon0 |= 0x0400
            words(0x100, bplcon0, 0x098, case.clxcon)
        if case.ddfstop is not None:
            words(0x094, case.ddfstop)
        # Give both timed rows the same Copper setup even when one already
        # inherits the initial scroll value from the preceding row.
        if case.scroll_write is not None or case.bplcon1 != bplcon1:
            bplcon1 = case.bplcon1
            words(0x102, bplcon1)
        label(f'sprite-pointer-{index}')
        words(0xe0, 0, 0xe2, 0)
        if case.plane2 is not None: words(0xe4, 0, 0xe6, 0)
        words(0x096, 0x8100)
        for channel, control, data, datb, x in case.sprites:
            base = 0x140 + 8*channel
            words(base, (y << 8) | ((x-1) >> 1),
                  base+2, ((y+1) << 8) | ((x-1) & 1) | control,
                  base+6, datb, base+4, data)
        if case.scroll_write is not None:
            horizontal, bplcon1 = case.scroll_write
            # Reload both planes after DDFSTOP so writes issued during DMA
            # contention can still affect later dots on the same scanline.
            odd, even = case.reload_words
            reload_planes = (0x112, even, 0x110, odd)
            moves = ((horizontal, (0x102, bplcon1)), (0x66, reload_planes), (0x76, reload_planes))
            wait_at = None
            for hpos, registers in sorted(moves, key=lambda move: move[0]):
                if hpos != wait_at:
                    words(y << 8 | hpos | 1, 0xfffe)
                    wait_at = hpos
                words(*registers)
        if case.ddfstop_write is not None:
            horizontal, stop = case.ddfstop_write
            words(y << 8 | horizontal | 1, 0xfffe, 0x094, stop)
        line_offset, horizontal = case.bplen_clear_wait
        words((y + line_offset) << 8 | horizontal | 1, 0xfffe, 0x096, 0x0100)
        for sprite in case.sprites:
            words(0x142 + 8*sprite.channel, 0)
    words(0xffff, 0xfffe)
    for index, case in enumerate(cases):
        for plane, value in enumerate((case.plane, case.plane2)):
            if value is not None:
                label(f'sprite-plane-{plane}-{index}')
                pattern = (value,) if isinstance(value, int) else value
                # A missed compare may keep DMA active past the line wrap.
                capacity = 112 if marker == BPLEN_SWEEP_MARKER else 96
                plane_words = [0] * (capacity if case.ddfstop_write is not None else 32)
                plane_words[case.plane_word:case.plane_word + len(pattern)] = pattern
                words(*plane_words)
    label('sprite-marker'); code.extend(bytes(len(marker)))
    label('sprite-results'); code.extend(bytes(len(cases)*4))
for offset, name in fixes: struct.pack_into('>h', code, offset, labels[name] - offset)
while len(code) % 4: code.append(0)
hunk_length = len(code) // 4
allocation = hunk_length | (HUNKF_CHIP if hardware else 0)
executable = struct.pack('>8I', 1011, 0, 1, 0, 0, allocation, 1001, hunk_length) + code + struct.pack('>I', 1010)
receipt = {'mode': a.mode, 'displayId': f'{mode:08X}', 'width': width, 'height': height,
           **({'clxdatFile': CLXDAT_FILE, 'clxdatBytes': CLXDAT_BYTES, 'captureFields': CAPTURE_FIELDS}
              if hardware else {'proof': proof.decode()}),
           'hunkSha256': hashlib.sha256(executable).hexdigest()}
if a.program_only:
    with a.output.open('xb') as f: f.write(executable)
    print(json.dumps(receipt, indent=2))
    raise SystemExit(0)

original = a.source.read_bytes()
assert len(original) == 917504 and original[32*512:32*512+4] == b'DOS\1'
data = bytearray(original[32*512:])
def get(off): return struct.unpack_from('>I', data, off)[0]
def put(off, v): struct.pack_into('>I', data, off, v & 0xffffffff)
def checksum(block, field=20):
    put(block*512+field, 0); put(block*512+field, -sum(struct.unpack_from('>128I', data, block*512)))
root = 880
bitmap = get(root*512+316)
assert 0 < bitmap < 1760
def allocate():
    for block in range(2, 1760):
        word = bitmap*512 + 4 + ((block-2)//32)*4
        mask = 1 << ((block-2)%32)
        if get(word) & mask:
            put(word, get(word) & ~mask); data[block*512:(block+1)*512] = bytes(512)
            return block
    raise ValueError('Fixture has no free blocks')
header = allocate()
blocks = [allocate() for _ in range((len(executable)+511)//512)]
name = b'EcsDisplayProbe'
put(header*512, 2); put(header*512+4, header); put(header*512+8, len(blocks)); put(header*512+16, blocks[0])
for i, block in enumerate(blocks):
    put(header*512+308-i*4, block)
    payload = executable[i*512:(i+1)*512]
    data[block*512:block*512+len(payload)] = payload
put(header*512+324, len(executable)); data[header*512+432] = len(name); data[header*512+433:header*512+433+len(name)] = name
put(header*512+500, root); put(header*512+508, -3)
h = len(name)
for c in name.upper(): h = (h*13+c) & 0x7ff
slot = root*512+24+(h%72)*4
put(header*512+496, get(slot)); put(slot, header)
checksum(header); checksum(root); checksum(bitmap, 0)
startup = next(i for i in range(2,1760) if get(i*512)==2 and get(i*512+508)==0xfffffffd and
               data[i*512+433:i*512+433+data[i*512+432]].lower()==b'startup-sequence')
block = get(startup*512+308)
payload = b'FailAt 21\nMakeDir RAM:ENV RAM:T\nAssign ENV: RAM:ENV\nAssign T: RAM:T\nSYS:EcsDisplayProbe\nEcho "ECS PROBE EXITED"\n'
data[block*512:(block+1)*512] = payload + bytes(512-len(payload))
put(startup*512+324, len(payload)); checksum(startup)
image = original[:32*512] + data
with a.output.open('xb') as f: f.write(image)
receipt.update(sourceSha256=hashlib.sha256(original).hexdigest(), imageSha256=hashlib.sha256(image).hexdigest())
print(json.dumps(receipt, indent=2))
