"""Verify a Lightweight and WinUAE comparison of the PAL live-scroll probe."""
import argparse
import json
from pathlib import Path

from sprite_cases import CASE_LAYOUTS, LIVE_SCROLL_MARKER, SPRITE_X


def verify(report):
    layout = CASE_LAYOUTS[LIVE_SCROLL_MARKER]
    rows = report['cases']
    if report['sharedPixels'] != 474320 or report['sharedRgbDifferences']:
        raise ValueError('expected an exact match across the 474,320 shared PAL RGB pixels')
    if [row['case'] for row in rows] != [case.name for case in layout.cases]:
        raise ValueError('comparison must contain all 61 live-scroll rows in capture order')

    start, end = layout.rgb_window
    for row in rows:
        if (row['firstSuperHiresPixel'] != SPRITE_X * 4 + start or
                len(row['lightweightRgb']) != end - start):
            raise ValueError(f"{row['case']}: comparison omits part of the live-scroll window")
        if (row['lightweightRgb'] != row['winuaeRgb'] or
                row['lightweightClxdat'] != row['winuaeClxdat'] or
                len(row['lightweightClxdat']) != 2 or row['lightweightClxdat'][1] != '8000'):
            raise ValueError(f"{row['case']}: RGB, collision, or read-to-clear mismatch")

    by_name = {row['case']: row for row in rows}
    for name, off in by_name.items():
        if not name.startswith(('scroll-', 'live-')) or not name.endswith('-dpf-off'):
            continue
        on = by_name[name.removesuffix('off') + 'on']
        if (off['lightweightRgb'] != on['lightweightRgb'] or
                off['lightweightClxdat'] != on['lightweightClxdat']):
            raise ValueError(f'{name}: toggling DPF changed the result')

    control = by_name['live-zero-control-dpf-off']['lightweightRgb']
    expected = {
        'zero-control': (0, None, None, '8022'),
        'odd-at-44': (17, 321, 555, '8022'),
        'odd-at-6e': (8, 541, 555, '8022'),
        'even-at-44': (14, 321, 559, '8022'),
        'even-at-6e': (7, 545, 559, '8022'),
        'both-at-6e': (6, 541, 555, '8022'),
        'reset-at-6e': (55, -42, 331, '8001'),
    }
    for name, outcome in expected.items():
        row = by_name[f'live-{name}-dpf-off']
        changes = [dot for dot, pixel, reference in zip(range(start, end), row['lightweightRgb'], control)
                   if pixel != reference]
        observed = (len(changes), min(changes, default=None), max(changes, default=None), row['lightweightClxdat'][0])
        if observed != outcome:
            raise ValueError(f'{name}: expected {outcome}, measured {observed}')


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('comparison', type=Path, help='JSON from compare_sprites.py using the live-scroll fixture')
    args = parser.parse_args()
    try:
        verify(json.loads(args.comparison.read_text(encoding='utf-8-sig')))
    except (OSError, KeyError, TypeError, ValueError) as error:
        parser.exit(1, f'Live-scroll comparison failed: {error}\n')
    print('Verified 61 rows, 122 CLXDAT reads, and all seven timed scroll cases.')
