namespace CopperScreen;

internal interface ILongplayFrames
{
    int[] Pixels { get; }
    void Write(ReadOnlySpan<byte> stereo);
}

// Measure the gameplay viewport without letting brief flashes or an extended
// title sequence determine the scale of the entire movie.
internal sealed class LongplayFraming : ILongplayFrames
{
    private readonly int _width, _height;
    private readonly PictureFraming _mode;
    private readonly int[] _left, _top, _right, _bottom;
    private int _fields;
    private bool _finished;
    internal void EndGameplay() => _finished = _mode == PictureFraming.CropAndCentre;
    public int[] Pixels { get; }

    internal LongplayFraming(int width, int height, PictureFraming mode)
    {
        _width = width;
        _height = height;
        _mode = mode;
        _left = new int[width];
        _right = new int[width];
        _top = new int[height];
        _bottom = new int[height];
        Pixels = new int[width * height];
    }

    internal void BeginGameplay()
    {
        if (_mode != PictureFraming.CropAndCentre) return;
        Array.Clear(_left);
        Array.Clear(_right);
        Array.Clear(_top);
        Array.Clear(_bottom);
        _fields = 0;
    }

    public void Write(ReadOnlySpan<byte> stereo)
    {
        if (_finished) return;
        int left = _width, right = 0, top = _height, bottom = 0;
        for (int y = 0; y < _height; y++)
        {
            var row = Pixels.AsSpan(y * _width, _width);
            int x = 0;
            while (x < _width && (row[x] & 0xFFFFFF) == 0) x++;
            if (x == _width) continue;
            left = Math.Min(left, x);
            top = Math.Min(top, y);
            bottom = y + 1;
            x = _width;
            while (x > right && (row[x - 1] & 0xFFFFFF) == 0) x--;
            right = x;
        }
        if (right == 0) return;
        _left[left]++;
        _right[_width - right]++;
        _top[top]++;
        _bottom[_height - bottom]++;
        _fields++;
    }

    private int Margin(int[] counts)
    {
        // Count only nonblank fields. Keep the union for short clips and Centre only.
        int skip = _mode == PictureFraming.CropAndCentre ? _fields / 50 : 0;
        for (int i = 0; i < counts.Length; i++)
            if ((skip -= counts[i]) < 0) return i;
        return 0;
    }

    // The map includes the first and last source pixels because the scale
    // is never below one. Wider scenes must retain all their content.
    internal readonly record struct Viewport(int First, int Last)
    {
        internal static Viewport FromMap(int[] map) =>
            new(Array.Find(map, p => p >= 0), Array.FindLast(map, p => p >= 0));

        internal bool Fits(ReadOnlySpan<int> pixels, int width)
        {
            int left = First % width, right = Last % width + 1;
            int top = First - left, bottom = Last - right + 1 + width;
            if (HasColour(pixels[..top]) || HasColour(pixels[bottom..])) return false;
            for (int row = top; row < bottom; row += width)
                if (HasColour(pixels.Slice(row, left)) || HasColour(pixels.Slice(row + right, width - right)))
                    return false;
            return true;
        }

        private static bool HasColour(ReadOnlySpan<int> pixels)
        {
            foreach (int pixel in pixels)
                if ((pixel & 0xFFFFFF) != 0) return true;
            return false;
        }
    }

    // Sample at pixel centres. The same scale on both axes preserves the
    // display aspect of both the standard and half-height Lemmings raster.
    internal int[]? BuildMap()
    {
        if (_fields == 0) return null;
        int leftMargin = Margin(_left), topMargin = Margin(_top);
        int w = _width - leftMargin - Margin(_right), h = _height - topMargin - Margin(_bottom);
        if (w <= 0 || h <= 0) return null;
        double scale = _mode == PictureFraming.Centre ? 1 : Math.Min((double)_width / w, (double)_height / h);
        int targetWidth = (int)Math.Round(w * scale), targetHeight = (int)Math.Round(h * scale);
        int left = (_width - targetWidth) / 2, top = (_height - targetHeight) / 2;
        if (left == leftMargin && top == topMargin && targetWidth == w && targetHeight == h) return null;

        var map = new int[_width * _height];
        Array.Fill(map, -1);
        for (int y = 0; y < targetHeight; y++)
        {
            int row = (topMargin + (2 * y + 1) * h / (2 * targetHeight)) * _width;
            for (int x = 0; x < targetWidth; x++)
                map[(top + y) * _width + left + x] = row + leftMargin + (2 * x + 1) * w / (2 * targetWidth);
        }
        return map;
    }
}
