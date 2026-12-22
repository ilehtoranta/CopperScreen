'''Local signal reader. Adapted from the CopperScreen signal fixture.'''
import numpy as np

WIDTH = 24


def read_bands(gray, strip):
    """Sample band centres. The first and last white bars bracket the entire strip."""
    x, top, bottom = strip
    if not (4 <= x < gray.shape[1] - 4 and 0 <= top < bottom <= gray.shape[0]
            and bottom - top >= 80):
        raise ValueError("strip must cover 16 bands at least five pixels high inside the image")
    rows = (top + (np.arange(16) + 0.5) * (bottom - top) / 16).astype(int)
    levels = np.median(gray[rows[:, None] + [-1, 0, 1], x-4:x+5], axis=(1, 2))
    white, black = min(levels[0], levels[15]), max(levels[1], levels[14])
    if white - black < 80:
        return None
    scaled = (levels - black) / (white - black)
    if np.any((scaled > 0.32) & (scaled < 0.68)):
        return None
    bits = scaled >= 0.5
    field = sum(int(bits[i+2]) << i for i in range(8))
    if field.bit_count() % 2 != bits[10] or (field % 64 < 5) != bits[13]:
        return None
    return field, bool(bits[11]), bool(bits[12])


def locate(image):
    """Find two permanent guard bars, allowing for borders and desktop chrome."""
    column = np.median(image[:, WIDTH//2-4:WIDTH//2+5], axis=1)
    edges = np.flatnonzero(np.diff(np.r_[False, column > 150, False])).reshape(-1, 2)
    bars = [(a, b) for a, b in edges if b - a >= 5]
    # A lit flash can look like the bottom guard. Prefer the outermost pair.
    for i, (a, b) in enumerate(bars):
        for c, d in reversed(bars[i+1:]):
            step = (d - a) / 16
            if step >= 5 and max(abs(b-a-step), abs(d-c-step)) <= max(2, 0.15 * step):
                strip = (WIDTH//2, int(a), int(d))
                if read_bands(image, strip) is not None:
                    return strip
    return None
