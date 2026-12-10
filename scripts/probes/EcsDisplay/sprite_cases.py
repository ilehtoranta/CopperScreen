"""Inputs and row layout of the native ECS SuperHires sprite probe."""
from typing import NamedTuple


PLANE_WORD = 6  # DDFSTART $38 and zero scroll put this word at lores x=141.
SPRITE_X = 141  # Lores coordinate in the uncropped Lightweight raster.


class Sprite(NamedTuple):
    channel: int
    control: int
    data: int
    datb: int = 0
    x: int = SPRITE_X


class Case(NamedTuple):
    name: str
    plane: int | tuple[int, ...]
    priority: int = 0
    sprites: tuple[Sprite, ...] = ()
    plane2: int | tuple[int, ...] | None = None
    dual_playfield: bool = False
    clxcon: int = 0x0041
    bplcon1: int = 0
    plane_word: int = PLANE_WORD
    scroll_write: tuple[int, int] | None = None  # Copper horizontal WAIT and new BPLCON1.
    reload_words: tuple[int, int] = (0x6124, 0x2461)  # BPL1DAT, BPL2DAT.
    ddfstop: int | None = None
    ddfstop_write: tuple[int, int] | None = None  # Copper horizontal WAIT and new DDFSTOP.
    bplen_clear_wait: tuple[int, int] = (1, 0)  # Relative scanline and Copper horizontal WAIT.


MARKER = b'ECSCLX01'
EXTENDED_MARKER = b'ECSCLX02'
SCROLL_MARKER = b'ECSCLX03'
LIVE_SCROLL_MARKER = b'ECSCLX04'
SWEEP_MARKER = b'ECSCLX05'
DDFSTOP_MARKER = b'ECSCLX06'
LIVE_DDFSTOP_MARKER = b'ECSCLX07'
BPLEN_SWEEP_MARKER = b'ECSCLX08'
FIRST_LINE = 64

EVEN = Sprite(0, 0, 0x8000)
ODD = Sprite(0, 0x10, 0x8000)
PAIR_EVEN = Sprite(0, 0, 0x8000, 0x4000)
CASES = (
    Case('alignment', 0xFFFF),
    Case('priority-even-front', 0xFFFF, 8, (EVEN,)),
    Case('priority-odd-front', 0xFFFF, 8, (ODD,)),
    Case('priority-behind', 0xFFFF, 0, (EVEN,)),
    Case('unattached', 0, 0, (PAIR_EVEN, Sprite(1, 0, 0x4000, 0x8000))),
    Case('attached', 0, 0, (PAIR_EVEN, Sprite(1, 0x80, 0x4000, 0x8000))),
    Case('plane-first-sprite-even', 0x8000, 0, (EVEN,)),
    Case('plane-first-sprite-odd', 0x8000, 0, (ODD,)),
    Case('plane-second-sprite-even', 0x4000, 0, (EVEN,)),
    Case('plane-third-sprite-even', 0x2000, 0, (EVEN,)),
    Case('plane-fourth-sprite-even', 0x1000, 0, (EVEN,)),
    Case('lores-sprite-four', 0x0800, 0, (Sprite(4, 0x10, 0x4000),)),
    Case('sprite-pair-even', 0, 0, (EVEN, Sprite(2, 0, 0x8000))),
    Case('sprite-pair-odd', 0, 0, (ODD, Sprite(2, 0x10, 0x8000))),
    Case('plane-first-alone', 0x8000),
    Case('plane-third-alone', 0x2000),
)


# Put every sprite pair ahead of both playfields to test disabled color output.
SPRITES_IN_FRONT = 0x003F
EXTENDED_CASES = CASES + (
    Case('hires-sprite-0-control', 0xFFFF, SPRITES_IN_FRONT, (EVEN,)),
    Case('lores-sprite-5-alone', 0xFFFF, SPRITES_IN_FRONT, (Sprite(5, 0, 0xC000),), clxcon=0x4041),
    Case('lores-sprite-5-with-0', 0xFFFF, SPRITES_IN_FRONT, (EVEN, Sprite(5, 0, 0xC000)), clxcon=0x4041),
    Case('lores-sprite-6-alone', 0xFFFF, SPRITES_IN_FRONT, (Sprite(6, 0, 0xC000),)),
    Case('lores-sprite-6-with-0', 0xFFFF, SPRITES_IN_FRONT, (EVEN, Sprite(6, 0, 0xC000))),
    Case('lores-sprite-7-alone', 0xFFFF, SPRITES_IN_FRONT, (Sprite(7, 0, 0xC000),), clxcon=0x8041),
    Case('lores-sprite-7-with-0', 0xFFFF, SPRITES_IN_FRONT, (EVEN, Sprite(7, 0, 0xC000)), clxcon=0x8041),
    Case('dpf-off-mixed', 0xAAAA, plane2=0xCCCC, clxcon=0x00C3),
    Case('dpf-on-mixed', 0xAAAA, plane2=0xCCCC, dual_playfield=True, clxcon=0x00C3),
    Case('dpf-off-priority', 0x8AAA, 0x0078, (Sprite(0, 0, 0xA000),), plane2=0xCCCC, clxcon=0x00C2),
    Case('dpf-on-priority', 0x8AAA, 0x0078, (Sprite(0, 0, 0xA000),), plane2=0xCCCC,
         dual_playfield=True, clxcon=0x00C2),
)


# Keep the first dot of the odd plane under sprite 0 at zero scroll. Shifting
# only the odd plane moves that match to an even-plane dot clear of the sprite.
DPF_SETTINGS = (('off', False), ('on', True))
SCROLL_CASES = EXTENDED_CASES + tuple(
    Case(f'scroll-{profile}-dpf-{state}', 0x8440, SPRITES_IN_FRONT, (EVEN,),
         plane2=0x8880, dual_playfield=dual_playfield, clxcon=0x00C3, bplcon1=scroll)
    for profile, scroll in (('zero', 0x0000), ('odd', 0x0001), ('even', 0x0020), ('both', 0x0021))
    for state, dual_playfield in DPF_SETTINGS
)


STATIC_SCROLL_CASES = tuple(
    Case(f'scroll-{profile}-dpf-{state}', 0x8440, SPRITES_IN_FRONT, (EVEN,),
         plane2=0x8880, dual_playfield=dual_playfield, clxcon=0x00C3, bplcon1=scroll)
    for profile, scroll in (('odd-2', 0x0002), ('odd-3', 0x0003), ('even-1', 0x0010),
                            ('even-3', 0x0030), ('odd-bit-2', 0x0004), ('even-bit-2', 0x0040))
    for state, dual_playfield in DPF_SETTINGS
)

# The strip starts before the live write and ends after it. Only the word
# under sprite 0 has bits in the first position of a four-dot group, so the
# surrounding detail shows the transition without saturating CLXDAT bit 0.
LIVE_ODD_WORDS = (0x4214, 0x2424, 0x5201, 0x8440, 0x4112, 0x2424, 0x1241, 0x2400)
LIVE_EVEN_WORDS = (0x1421, 0x1412, 0x2454, 0x8880, 0x2141, 0x1242, 0x4142, 0x1200)
LIVE_SCROLL_CASES = SCROLL_CASES + STATIC_SCROLL_CASES + tuple(
    Case(f'live-{profile}-dpf-{state}', LIVE_ODD_WORDS, SPRITES_IN_FRONT, (EVEN,),
         plane2=LIVE_EVEN_WORDS, dual_playfield=dual_playfield, clxcon=0x00C3,
         bplcon1=initial, plane_word=PLANE_WORD - 3, scroll_write=(horizontal, new))
    for profile, initial, horizontal, new in (
        ('zero-control', 0x0000, 0x6E, 0x0000),
        ('odd-at-44', 0x0000, 0x44, 0x0003), ('odd-at-6e', 0x0000, 0x6E, 0x0003),
        ('even-at-44', 0x0000, 0x44, 0x0030), ('even-at-6e', 0x0000, 0x6E, 0x0030),
        ('both-at-6e', 0x0000, 0x6E, 0x0033), ('reset-at-6e', 0x0033, 0x6E, 0x0000),
    )
    for state, dual_playfield in DPF_SETTINGS
)


# Leave the first dot of each DMA quad clear. CLXDAT then reports the matching
# bits in the manual reloads, where sprites 0 and 2 have separate overlap sites.
SWEEP_ODD_WORDS = tuple(word & 0x7777 for word in LIVE_ODD_WORDS)
SWEEP_EVEN_WORDS = tuple(word & 0x7777 for word in LIVE_EVEN_WORDS)
SWEEP_WAIT_POSITIONS = (0x54, 0x56, 0x58, 0x5A, 0x5C,
                        0x62, 0x64, 0x66, 0x68,
                        0x72, 0x74, 0x76, 0x78)
SWEEP_OVERLAPS = (
    ('clear', ()),
    ('even', (Sprite(0, 0, 0xAAAA, x=221), Sprite(2, 0, 0xAAAA, x=277))),
    ('odd', (Sprite(0, 0x10, 0xAAAA, x=221), Sprite(2, 0x10, 0xAAAA, x=277))),
)
SWEEP_WRITES = (('control', 0x70, 0),) + tuple(
    (f'wait-{hpos:02x}', hpos, 0x0033) for hpos in SWEEP_WAIT_POSITIONS
)
SWEEP_CASES = (CASES[0],) + tuple(
    Case(f'{profile}-{overlap}-dpf-{state}', SWEEP_ODD_WORDS, SPRITES_IN_FRONT, sprites,
         plane2=SWEEP_EVEN_WORDS, dual_playfield=dual_playfield, clxcon=0x00C3,
         plane_word=PLANE_WORD - 3, scroll_write=(horizontal, value), reload_words=(0xC484, 0xC888))
    for profile, horizontal, value in SWEEP_WRITES
    for overlap, sprites in SWEEP_OVERLAPS
    for state, dual_playfield in DPF_SETTINGS
)


# Write all low-bit variants around $58. Distinct tail words make early or
# late DMA termination visible. Both planes have a first-dot match at the
# sprite 0 and sprite 2 positions, in successive fetch units.
DDFSTOP_VALUES = tuple(range(0x51, 0x60))
DDFSTOP_ODD_WORDS = (0x4214, 0x2424, 0x5201, 0x2410, 0x4112, 0x2424,
                    0x1241, 0x8440, 0x4524, 0x1514, 0x2421, 0x8840)
DDFSTOP_EVEN_WORDS = (0x1421, 0x1412, 0x2454, 0x1200, 0x2141, 0x1242,
                     0x4142, 0x8880, 0x1242, 0x4241, 0x1412, 0x8440)
DDFSTOP_EVEN_SPRITES = (Sprite(0, 0, 0x8000, x=193), Sprite(2, 0, 0x8000, x=209))
DDFSTOP_OVERLAPS = (
    ('clear', ()),
    ('even', DDFSTOP_EVEN_SPRITES),
    ('odd', (Sprite(0, 0x10, 0x8000, x=193), Sprite(2, 0x10, 0x8000, x=209))),
)
DDFSTOP_CASES = (CASES[0]._replace(ddfstop=0x58),) + tuple(
    Case(f'ddfstop-{stop:02x}-{overlap}-dpf-{state}', DDFSTOP_ODD_WORDS, SPRITES_IN_FRONT, sprites,
         plane2=DDFSTOP_EVEN_WORDS, dual_playfield=dual_playfield, clxcon=0x00C3,
         plane_word=12, ddfstop=stop)
    for stop in DDFSTOP_VALUES
    for overlap, sprites in DDFSTOP_OVERLAPS
    for state, dual_playfield in DPF_SETTINGS
)


# One SuperHires plane leaves Copper slots within the fetch window. Two
# planes occupy every slot there, so their writes show the effect of contention.
LIVE_DDFSTOP_CASES = (DDFSTOP_CASES[0],) + tuple(
    Case(f'ddfstop-{profile}-{wait:02x}-{planes}pl-dpf-{state}',
         DDFSTOP_ODD_WORDS + DDFSTOP_EVEN_WORDS, SPRITES_IN_FRONT,
         DDFSTOP_EVEN_SPRITES if planes == 1 else (),
         plane2=DDFSTOP_EVEN_WORDS + DDFSTOP_ODD_WORDS if planes == 2 else None,
         dual_playfield=dual_playfield, clxcon=0x0041 if planes == 1 else 0x00C3,
         plane_word=12, ddfstop=initial, ddfstop_write=(wait, new))
    for planes, waits in ((1, range(0x48, 0x5C, 2)), (2, (0x4C, 0x52, 0x58)))
    for profile, initial, new in (('extend', 0x58, 0x68), ('shorten', 0x60, 0x58), ('rewrite', 0x58, 0x58))
    for wait in waits
    for state, dual_playfield in DPF_SETTINGS
)
# A normal stop separates groups. Reverse DPF order in one group and hold
# DPF clear in the other to distinguish a preceding row's DMA from a DPF effect.
LIVE_DDFSTOP_ORDER_CONTROL = next(case for case in LIVE_DDFSTOP_CASES
                                  if case.name == 'ddfstop-shorten-52-1pl-dpf-off')
LIVE_DDFSTOP_CASES += tuple(
    LIVE_DDFSTOP_ORDER_CONTROL._replace(name=f'ddfstop-order-{group}-{position}',
                                         ddfstop=0x58 if position == 'settle' else 0x60,
                                         ddfstop_write=None if position == 'settle' else (0x52, 0x58),
                                         dual_playfield=dual_playfield)
    for group, first_dpf in (('reverse', True), ('clear', False))
    for position, dual_playfield in (('settle', False), ('first', first_dpf), ('second', False))
)


BPLEN_SWEEP_WAITS = tuple((0, hpos) for hpos in range(0xCC, 0xE4, 2)) + tuple(
    (1, hpos) for hpos in range(0, 0x14, 2)
)
BPLEN_RESTART = Case('restart', DDFSTOP_ODD_WORDS + DDFSTOP_EVEN_WORDS,
                     SPRITES_IN_FRONT,
                     (Sprite(0, 0, 0x8000, x=129), Sprite(2, 0, 0x8000, x=145)),
                     plane_word=0, ddfstop=0x58)
BPLEN_SWEEP_CASES = (DDFSTOP_CASES[0],) + tuple(
    row
    for line_offset, hpos in BPLEN_SWEEP_WAITS
    for name in (f'bplen-{"next" if line_offset else "end"}-{hpos:02x}',)
    for row in (LIVE_DDFSTOP_ORDER_CONTROL._replace(name=f'{name}-miss',
                                                  bplen_clear_wait=(line_offset, hpos)),
                BPLEN_RESTART._replace(name=f'{name}-restart'))
) + (
    LIVE_DDFSTOP_ORDER_CONTROL._replace(name='bplen-normal-stop', ddfstop=0x58, ddfstop_write=None),
    BPLEN_RESTART._replace(name='bplen-normal-restart'),
)


class CaseLayout(NamedTuple):
    cases: tuple[Case, ...]
    spacing: int
    rgb_window: tuple[int, int] = (-4, 20)

    def line_for(self, index):
        line = FIRST_LINE + self.spacing * index
        case = self.cases[index]
        # PAL lines have an odd number of CCKs. Keep each timed off/on pair
        # on the same scanline parity for the Copper bus phase.
        return line + (self.spacing & 1 if case.scroll_write is not None and case.dual_playfield else 0)


CASE_LAYOUTS = {
    MARKER: CaseLayout(CASES, 12),
    EXTENDED_MARKER: CaseLayout(EXTENDED_CASES, 7),
    SCROLL_MARKER: CaseLayout(SCROLL_CASES, 5),
    LIVE_SCROLL_MARKER: CaseLayout(LIVE_SCROLL_CASES, 3, (-52, 592)),
    SWEEP_MARKER: CaseLayout(SWEEP_CASES, 2, (-52, 700)),
    DDFSTOP_MARKER: CaseLayout(DDFSTOP_CASES, 2, (-116, 324)),
    LIVE_DDFSTOP_MARKER: CaseLayout(LIVE_DDFSTOP_CASES, 2, (-116, 1200)),
    BPLEN_SWEEP_MARKER: CaseLayout(BPLEN_SWEEP_CASES, 2, (-116, 1200)),
}


def line_for(index, *, extended=False):
    return CASE_LAYOUTS[EXTENDED_MARKER if extended else MARKER].line_for(index)
