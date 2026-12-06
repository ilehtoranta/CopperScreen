"""Inputs and row layout of the native ECS SuperHires sprite probe."""
from typing import NamedTuple


class Sprite(NamedTuple):
    channel: int
    control: int
    data: int
    datb: int = 0


class Case(NamedTuple):
    name: str
    plane: int
    priority: int = 0
    sprites: tuple[Sprite, ...] = ()
    plane2: int | None = None
    dual_playfield: bool = False
    clxcon: int = 0x0041


MARKER = b'ECSCLX01'
EXTENDED_MARKER = b'ECSCLX02'
SPRITE_X = 141  # Lores coordinate in the uncropped Lightweight raster.
PLANE_WORD = 6  # DDFSTART $38 and zero scroll put this word at lores x=141.
FIRST_LINE = 64
LINE_SPACING = 12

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


def line_for(index, *, extended=False):
    return FIRST_LINE + (7 if extended else LINE_SPACING) * index
