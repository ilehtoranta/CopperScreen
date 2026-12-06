"""Compare original-size RGB and guest CLXDAT reads from the SuperHires probe."""
import argparse
import json
import struct
from pathlib import Path

from PIL import Image, ImageChops

from sprite_cases import CASES, EXTENDED_CASES, EXTENDED_MARKER, MARKER, SPRITE_X, line_for


def read_results(path, chipram, *, extended=False):
    data = path.read_bytes()
    marker = EXTENDED_MARKER if extended else MARKER
    cases = EXTENDED_CASES if extended else CASES
    start = data.find(marker) if chipram else 0
    size = len(marker) + 4 * len(cases)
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
    for y in range(line_for(0) - 16, line_for(0) + 2):
        row = image.crop((0, y, image.width, y + 1)).tobytes()
        start = row.find(pattern)
        if start >= 0 and start % 3 == 0:
            matches.append((start // 3, y))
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
        extended = record.read(len(EXTENDED_MARKER)) == EXTENDED_MARKER
    layout = EXTENDED_CASES if extended else CASES
    ours_words = read_results(capture_words, chipram=not (hardware or disk_record), extended=extended)
    theirs_words = read_results(reference_words, chipram=False, extended=extended)
    x, y = hardware_anchor if hardware else find_alignment(ours)
    rx, ry = find_alignment(theirs)
    if not hardware and (x, y) != (SPRITE_X * 4, line_for(0)):
        raise ValueError(f'bitplane stripe is at {(x, y)}, outside the programmed sprite position')
    last_row_offset = line_for(len(layout) - 1, extended=extended) - line_for(0)
    if not (4 <= x <= ours.width - 20 and 0 <= y < ours.height - last_row_offset):
        raise ValueError(f'capture at {(x, y)} must include all {len(layout)} case rows and the pixels around the stripe')
    dx, dy = x-rx, y-ry
    left, top = max(0, dx), max(0, dy)
    right, bottom = min(ours.width, theirs.width+dx), min(ours.height, theirs.height+dy)
    overlap = ours.crop((left, top, right, bottom))
    reference_overlap = theirs.crop((left-dx, top-dy, right-dx, bottom-dy))
    red, green, blue = ImageChops.difference(overlap, reference_overlap).split()
    mask = ImageChops.lighter(ImageChops.lighter(red, green), blue)

    cases = []
    for index, case in enumerate(layout):
        line = line_for(index, extended=extended)
        capture_line = y + line - line_for(0)
        ours_rgb = [rgb_at(ours, x+i, capture_line) for i in range(-4, 20)]
        theirs_rgb = [rgb_at(theirs, rx+i, capture_line-dy) for i in range(-4, 20)]
        cases.append({
            'case': case.name, 'line': line, 'firstSuperHiresPixel': x-4,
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
