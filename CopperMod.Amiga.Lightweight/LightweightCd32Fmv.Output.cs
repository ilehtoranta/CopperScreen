using PLMpegSharp.Container;

namespace CopperMod.Amiga.Lightweight;

internal sealed partial class LightweightCd32Fmv
{
    // SetWindow, SetBorder and SetBlank affect the first field starting at
    // the next VSYNC. The host can issue these while the decoder is paused.
    private readonly ushort[] _activeWindow = new ushort[4];
    private bool _activeBlank, _displayDirty;
    private ushort _activeFormat, _layoutFormat, _topBorder;

    private void LatchDisplay(bool newSequence)
    {
        _activeBlank = _blank;
        _vid[7] = _colorMode;
        _vid[10] = _border[2];
        _vid[11] = _border[3];
        _displayDirty = false;

        // CL450 table 10-2 and SetVideoFormat (§11). The new cadence
        // is immediate. Auto-sizing/centering only samples the format
        // at SetWindow, SetBorder or the next sequence.
        if (!newSequence && _layoutFormat == 0) return;
        _activeFormat = newSequence ? _videoFormat : _layoutFormat;
        _layoutFormat = 0;
        _window.CopyTo(_activeWindow, 0);
        _topBorder = _border[1];
        int w = _window[2] == 0 ? (_width == 0 ? 704 : 2 * _width) : _window[2];
        if (_border[0] == 0 && _width > 352)
        {
            w = 704;
            _activeWindow[0] = (ushort)((_width - 352) / 2);
        }
        _activeWindow[2] = (ushort)w;
        _vid[8] = (ushort)((Math.Min(w, 1024) - 1) / 8 << 4 | 15);
        _vid[9] = _border[0] == 0 ? (ushort)Math.Max(0, 60 + (704 - w) / 2) : _border[0];
    }

    private void TransferDisplay(LightweightStatePort p)
    {
        p.Block(_activeWindow);
        _topBorder = p.Value(_topBorder);
        _activeBlank = p.Value(_activeBlank);
        _activeFormat = p.Value(_activeFormat);
        _layoutFormat = p.Value(_layoutFormat);
        _displayDirty = p.Value(_displayDirty);
        LightweightStatePort.Check(_activeFormat is 3 or 4 && _layoutFormat is 0 or 3 or 4 &&
            (_layoutFormat == 0 || _displayDirty) && _vid[7] <= 1 && _vid[9] <= 1023 && _vid[10] <= 255);
    }

    private static void ConvertPicture(Frame picture, ref int[] output)
    {
        if (output.Length != picture.Width * picture.Height) output = new int[picture.Width * picture.Height];
        for (int y = 0; y < picture.Height; y++)
        {
            int yRow = y * picture.Y.Width;
            int uvRow = (y >> 1) * picture.CB.Width;
            for (int x = 0; x < picture.Width; x++)
            {
                int uv = uvRow + (x >> 1);
                output[y * picture.Width + x] = FromYuv(picture.Y.Data[yRow + x], picture.CB.Data[uv], picture.CR.Data[uv]);
            }
        }
    }

    private static int FromYuv(int y, int cb, int cr)
    {
        int l = (y - 16) * 298 + 128;
        cb -= 128;
        cr -= 128;
        return unchecked((int)0xFF000000) | Math.Clamp((l + 409 * cr) >> 8, 0, 255) << 16 |
            Math.Clamp((l - 100 * cb - 208 * cr) >> 8, 0, 255) << 8 |
            Math.Clamp((l + 516 * cb) >> 8, 0, 255);
    }

    internal void Composite(Span<int> native, int stride, int lines, long cycle, bool lowerField = false)
    {
        // The field that just completed used the picture latched at its
        // *starting* VSYNC. Promote a finished decode for the following one.
        Paint(native, stride, lines, lowerField);
        bool newSequence = _present && ((_displayFlags & SequenceV) != 0 ||
            _width != _pendingWidth || _height != _pendingHeight);
        if (_slowFields > 0 && --_slowFields == 0) _pictureDue = cycle;
        if (!_present)
        {
            if (_displayDirty) LatchDisplay(newSequence: false);
            return;
        }
        (_pendingScreen, _screen) = (_screen, _pendingScreen);
        _lowerScreen = _pendingLower;
        _pendingLower = [];
        _width = _pendingWidth;
        _height = _pendingHeight;
        if (_displayDirty || newSequence) LatchDisplay(newSequence);
        if (!_activeBlank) Post(_displayFlags, cycle);
        _present = false;
    }

    private void Paint(Span<int> native, int stride, int lines, bool lowerField)
    {
        if ((_control & 0x4000) == 0 || !IsConfigured || stride <= 0 || lines <= 0) return;
        int[] source = lowerField && _lowerScreen.Length != 0 ? _lowerScreen : _screen;
        int border = _vid[7] != 0
            ? unchecked((int)0xFF000000) | (_vid[10] << 16) | _vid[11]
            : FromYuv(_vid[11] >> 8, (byte)_vid[11], _vid[10]);
        // The analog keyer combines the two sources after the native raster.
        // PAL and NTSC contain 704 display pixels (two per source sample).
        int scale = Math.Max(1, stride / 454);
        int start = 100 * scale;
        int end = Math.Min(stride, start + 352 * scale);
        int rows = _activeFormat == 4 ? 240 : 288;
        int top = _activeFormat == 4 ? 21 : 25;
        int sx = _activeWindow[0];
        int sy = _activeWindow[1];
        int w = _activeWindow[2];
        // CL450 §11, SetBorder. The picture store fits 396 PAL or 330
        // NTSC macroblocks. Center on the usable full-width rows even
        // when the sequence advertises a taller picture.
        int across = Math.Max(1, (_width + 15) / 16);
        int height = Math.Min(_height, 16 * ((_activeFormat == 4 ? 330 : 396) / across));
        int h = _activeWindow[3] == 0 ? height : _activeWindow[3];
        // CL450 §11, tables 11-4 and 11-8. Offsets are source samples.
        // Borders count from sync, with (60,18) the full window's origin.
        // A zero border selects independent auto-centering on that axis.
        if (_topBorder == 0 && height > rows)
        {
            h = rows;
            sy = 0;
        }
        int x0 = _vid[9] - 60;
        int y0 = _topBorder == 0 ? (rows - h) / 2 : _topBorder - 18;
        // The keyer follows native sync even before the first MPEG
        // sequence. A pending layout change must not crop the border.
        bool pal = lines >= LightweightClock.PalShortFieldLines;
        int first = pal ? 25 : 21;
        int last = Math.Min(lines, first + (pal ? 288 : 240));
        for (int row = first; row < last; row++)
        {
            int dy = row - top - y0;
            bool show = !_activeBlank && (uint)(row - top) < rows && (uint)dy < h && dy + sy < height;
            int src = (dy + sy) * _width + sx;
            int pos = row * stride + start;
            for (int x = start; x < end; x++, pos++)
            {
                int rgb = native[pos];
                // Alpha carries the active Lisa transparency key. The native
                // player also relies on the module's dark RGB level key.
                if ((rgb & 0xFF000000) != 0 &&
                    ((rgb & 0xFF0000) > 0x110000 || (rgb & 0xFF00) > 0x1100 || (rgb & 255) > 0x11)) continue;
                int dx = (x - start) * 2 / scale - x0;
                if (!show || (uint)dx >= w || (dx >> 1) + sx >= _width)
                {
                    native[pos] = border;
                    continue;
                }
                int index = src + (dx >> 1);
                int pixel = source[index];
                if ((dx & 1) != 0 && (dx >> 1) + sx + 1 < _width)
                {
                    int next = source[index + 1];
                    pixel = (pixel & next) + (((pixel ^ next) & 0xFEFEFE) >> 1);
                }
                native[pos] = pixel;
            }
        }
    }
}

internal sealed partial class LightweightVideo
{
    internal void CompositeFmv(LightweightCd32Fmv board, long cycle, bool lowerField) =>
        board.Composite(_completed, FramebufferWidth, FramebufferHeight, cycle, lowerField);
}
