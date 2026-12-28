namespace CopperScreen;

internal interface ILongplayFrames
{
    int[] Pixels { get; }
    void Write(ReadOnlySpan<byte> stereo);
}

// Use one rectangle for the whole marked recording. A title screen, fade or
// late HUD can enlarge it, but can never move the camera during playback.
internal sealed class LongplayFraming : ILongplayFrames
{
    private readonly int _width, _height;
    private readonly PictureFraming _mode;
    private int _left, _top, _right, _bottom;
    public int[] Pixels { get; }

    internal LongplayFraming(int width, int height, PictureFraming mode)
    {
        _left = _width = width;
        _top = _height = height;
        _mode = mode;
        Pixels = new int[width * height];
    }

    public void Write(ReadOnlySpan<byte> stereo)
    {
        if (_left == 0 && _top == 0 && _right == _width && _bottom == _height) return;
        for (int y = 0; y < _height; y++)
        {
            var row = Pixels.AsSpan(y * _width, _width);
            // Inside the known vertical extent only the margins can grow.
            bool outside = y < _top || y >= _bottom;
            int end = outside ? _width : _left;
            int x = 0;
            while (x < end && (row[x] & 0xFFFFFF) == 0) x++;
            if (outside && x == _width) continue;
            _left = Math.Min(_left, x);
            _top = Math.Min(_top, y);
            _bottom = Math.Max(_bottom, y + 1);
            x = _width;
            while (x > _right && (row[x - 1] & 0xFFFFFF) == 0) x--;
            _right = x;
        }
    }

    // Sample at pixel centres. The same scale on both axes preserves the
    // display aspect of both the standard and half-height Lemmings raster.
    internal int[]? BuildMap()
    {
        if (_right == 0 || (_left == 0 && _top == 0 && _right == _width && _bottom == _height))
            return null;
        int w = _right - _left, h = _bottom - _top;
        double scale = _mode == PictureFraming.Centre ? 1 : Math.Min((double)_width / w, (double)_height / h);
        int targetWidth = (int)Math.Round(w * scale), targetHeight = (int)Math.Round(h * scale);
        int left = (_width - targetWidth) / 2, top = (_height - targetHeight) / 2;
        if (left == _left && top == _top && targetWidth == w && targetHeight == h) return null;

        var map = new int[_width * _height];
        Array.Fill(map, -1);
        for (int y = 0; y < targetHeight; y++)
        {
            int row = (_top + (2 * y + 1) * h / (2 * targetHeight)) * _width;
            for (int x = 0; x < targetWidth; x++)
                map[(top + y) * _width + left + x] = row + _left + (2 * x + 1) * w / (2 * targetWidth);
        }
        return map;
    }
}
