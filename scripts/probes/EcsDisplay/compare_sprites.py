"""Compare original-size RGB and guest CLXDAT reads from the SuperHires probe."""
import argparse
import json
import struct
from pathlib import Path

from PIL import Image, ImageChops

from sprite_cases import (
    BPLEN_SWEEP_MARKER, CASE_LAYOUTS, DDFSTOP_MARKER, EXTENDED_MARKER, FIRST_LINE, LIVE_DDFSTOP_MARKER,
    LIVE_SCROLL_MARKER, MARKER, SCROLL_MARKER, SPRITE_X, SWEEP_MARKER,
)


def read_results(path, chipram, *, extended=False, marker=None):
    data = path.read_bytes()
    if marker is None:
        marker = EXTENDED_MARKER if extended else MARKER
    if marker not in CASE_LAYOUTS:
        raise ValueError(f'{path}: unknown guest result marker {marker!r}')
    start = data.find(marker) if chipram else 0
    size = len(marker) + 4 * len(CASE_LAYOUTS[marker].cases)
    if (start < 0 or data[start:start+len(marker)] != marker or
            data.find(marker, start + 1) != -1 or start + size > len(data) or
            (not chipram and len(data) != size)):
        raise ValueError(f'{path}: missing, duplicate or incomplete guest result')
    return list(struct.iter_unpack('>HH', data[start+len(marker):start+size]))


def find_alignment(image):
    # The first stripe is sprite-free, with four green/cyan palette quads.
    # Search near its expected PAL row so test stripe colors cannot align a run.
    pattern = bytes((0, 255, 0, 0, 255, 0, 0, 255, 255, 0, 255, 255)) * 4
    matches = []
    for y in range(FIRST_LINE - 16, min(FIRST_LINE + 2, image.height)):
        row = image.crop((0, y, image.width, y + 1)).tobytes()
        start = row.find(pattern)
        while start >= 0:
            if start % 3 == 0:
                matches.append((start // 3, y))
            start = row.find(pattern, start + 1)
    if len(matches) != 1:
        raise ValueError(f'expected one sprite-free alignment stripe, found {matches}')
    return matches[0]


def rgb_at(image, x, y):
    return '%02X%02X%02X' % image.getpixel((x, y))


def compare(capture, capture_words, reference, reference_words, *, hardware_anchor=None, disk_record=False):
    hardware = hardware_anchor is not None
    source = 'hardware' if hardware else 'lightweight'
    with Image.open(capture) as image:
        ours = image.convert('RGB')
    with Image.open(reference) as image:
        theirs = image.convert('RGB')
    with reference_words.open('rb') as record:
        marker = record.read(len(MARKER))
    theirs_words = read_results(reference_words, chipram=False, marker=marker)
    ours_words = read_results(capture_words, chipram=not (hardware or disk_record), marker=marker)
    layout = CASE_LAYOUTS[marker]
    x, y = hardware_anchor if hardware else find_alignment(ours)
    rx, ry = find_alignment(theirs)
    if not hardware and (x, y) != (SPRITE_X * 4, FIRST_LINE):
        raise ValueError(f'bitplane stripe is at {(x, y)}, outside the programmed sprite position')
    last_row_offset = layout.line_for(len(layout.cases) - 1) - FIRST_LINE
    start, end = layout.rgb_window
    for label, image, (anchor_x, anchor_y) in ((source, ours, (x, y)), ('WinUAE', theirs, (rx, ry))):
        if not (-start <= anchor_x <= image.width - end and 0 <= anchor_y < image.height - last_row_offset):
            raise ValueError(f'{label} capture at {(anchor_x, anchor_y)} must include all {len(layout.cases)} case rows '
                             'and the pixels around the stripe')
    dx, dy = x-rx, y-ry
    left, top = max(0, dx), max(0, dy)
    right, bottom = min(ours.width, theirs.width+dx), min(ours.height, theirs.height+dy)
    overlap = ours.crop((left, top, right, bottom))
    reference_overlap = theirs.crop((left-dx, top-dy, right-dx, bottom-dy))
    red, green, blue = ImageChops.difference(overlap, reference_overlap).split()
    mask = ImageChops.lighter(ImageChops.lighter(red, green), blue)

    cases = []
    for index, case in enumerate(layout.cases):
        line = layout.line_for(index)
        capture_line = y + line - FIRST_LINE
        ours_rgb = [rgb_at(ours, x+i, capture_line) for i in range(start, end)]
        theirs_rgb = [rgb_at(theirs, rx+i, capture_line-dy) for i in range(start, end)]
        registers = {}
        if marker in (SCROLL_MARKER, LIVE_SCROLL_MARKER, SWEEP_MARKER):
            registers.update(bplcon1=f'{case.bplcon1:04X}', dualPlayfield=case.dual_playfield)
        if case.scroll_write is not None:
            horizontal, value = case.scroll_write
            registers.update(copperWaitHorizontal=f'{horizontal:02X}', newBplcon1=f'{value:04X}')
        if case.ddfstop is not None:
            registers.update(ddfstop=f'{case.ddfstop:02X}', dualPlayfield=case.dual_playfield)
        if case.ddfstop_write is not None:
            horizontal, value = case.ddfstop_write
            registers.update(copperWaitHorizontal=f'{horizontal:02X}', newDdfstop=f'{value:02X}')
        if marker == BPLEN_SWEEP_MARKER:
            line_offset, horizontal = case.bplen_clear_wait
            registers.update(bplenClearWaitLine=line + line_offset, bplenClearWaitHorizontal=f'{horizontal:02X}')
        if marker in (BPLEN_SWEEP_MARKER, DDFSTOP_MARKER, LIVE_DDFSTOP_MARKER, SWEEP_MARKER):
            registers['sprites'] = [{'channel': sprite.channel, 'loresX': sprite.x, 'oddPhase': bool(sprite.control & 0x10)}
                                    for sprite in case.sprites]
        cases.append({
            'case': case.name, 'line': line, 'firstSuperHiresPixel': x+start, **registers,
            **({'hardwareCaptureLine': capture_line} if hardware else {}),
            'rgbDifferences': sum(a != b for a, b in zip(ours_rgb, theirs_rgb)),
            f'{source}Rgb': ours_rgb, 'winuaeRgb': theirs_rgb,
            f'{source}Clxdat': [f'{word:04X}' for word in ours_words[index]],
            'winuaeClxdat': [f'{word:04X}' for word in theirs_words[index]],
            'clxdatMatch': ours_words[index] == theirs_words[index],
        })
    return {
        f'{source}Size': ours.size, 'winuaeSize': theirs.size,
        f'winuaeOriginIn{source.capitalize()}': [dx, dy], 'sharedRaster': [left, top, right, bottom],
        'sharedPixels': overlap.width * overlap.height,
        'sharedRgbDifferences': overlap.width * overlap.height - mask.histogram()[0],
        'differentRasterLines': [top + i for i in range(mask.height) if mask.crop((0, i, mask.width, i+1)).getbbox()],
        'cases': cases,
    }


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('capture_image', type=Path)
    parser.add_argument('capture_record', type=Path, help='Lightweight Chip RAM or a disk record')
    parser.add_argument('winuae_image', type=Path)
    parser.add_argument('winuae_clxdat', type=Path)
    parser.add_argument('--hardware-anchor', nargs=2, type=int, metavar=('X', 'Y'),
                        help='Leftmost pixel of the alignment stripe in the normalized hardware RGB capture')
    parser.add_argument('--disk-record', action='store_true', help='Read the Lightweight result extracted from disk')
    args = parser.parse_args()
    print(json.dumps(compare(args.capture_image, args.capture_record, args.winuae_image, args.winuae_clxdat,
                             hardware_anchor=args.hardware_anchor, disk_record=args.disk_record), indent=2))
