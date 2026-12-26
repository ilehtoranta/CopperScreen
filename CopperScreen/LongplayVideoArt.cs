using System.Runtime.InteropServices;
using SkiaSharp;

namespace CopperScreen;

// Draw once at export time with the desktop renderer's CPU rasterizer.
// Coordinates use the 640 x 400 preview, including for double-scan video.
internal static class LongplayVideoArt
{
    private static readonly SKColor Ink = new(0x17, 0x17, 0x16);
    private static readonly SKColor Paper = new(0xF2, 0xF1, 0xEE);
    private static readonly SKColor Muted = new(0xBD, 0xBC, 0xB8);

    // Foreground channels are already premultiplied by alpha.
    internal readonly record struct Mark(int Index, int Color)
    {
        internal int Blend(int rgb)
        {
            int inverse = 255 - (int)((uint)Color >> 24);
            int Channel(int shift) => (((rgb >> shift) & 255) * inverse + 127) / 255;
            return (Color & 0xFFFFFF) + (Channel(16) << 16) + (Channel(8) << 8) + Channel(0);
        }
    }

    internal static Mark[] Watermark(int width, int height, int outputHeight, LongplayVideoOptions options, bool credit)
    {
        using var bitmap = new SKBitmap(width, outputHeight, SKColorType.Bgra8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.Transparent);
        canvas.Scale(1, height / 400f);
        using var face = SKTypeface.FromFamilyName("Segoe UI", SKFontStyle.Normal);
        using var font = new SKFont(face, 14);
        using var paint = new SKPaint { IsAntialias = true };
        bool left = options.Position is WatermarkPosition.TopLeft or WatermarkPosition.BottomLeft;
        float y = options.Position switch
        {
            WatermarkPosition.BelowPicture => 418,
            WatermarkPosition.TopLeft or WatermarkPosition.TopRight => 25,
            _ => 385
        };
        var align = left ? SKTextAlign.Left : SKTextAlign.Right;
        string text = credit ? "CopperScreen  /  CopperPlay" : "CopperScreen";
        int x = left ? 14 : width - 14;
        paint.Color = SKColors.Black.WithAlpha(190);
        canvas.DrawText(text, x + 1, y + 2, align, font, paint);
        paint.Color = SKColors.White;
        canvas.DrawText(text, x, y, align, font, paint);

        var marks = new List<Mark>();
        var pixels = MemoryMarshal.Cast<byte, int>(bitmap.GetPixelSpan());
        // Apply opacity to the flattened mask. An overlapping pair of
        // glyphs must never become brighter than the selected percentage.
        int Scale(int channel) => ((channel & 255) * options.Opacity + 50) / 100;
        for (int i = 0; i < pixels.Length; i++)
        {
            int p = pixels[i];
            if (p == 0) continue;
            marks.Add(new(i, (Scale(p >> 24) << 24) | (Scale(p >> 16) << 16) | (Scale(p >> 8) << 8) | Scale(p)));
        }
        return marks.ToArray();
    }

    internal static int[] Card(int width, int height, int outputHeight, string title,
        LongplayVideoInfo info, bool credit, List<(string Label, string Value)>? stats)
    {
        using var bitmap = new SKBitmap(width, outputHeight, SKColorType.Bgra8888, SKAlphaType.Opaque);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(Ink);
        canvas.Scale(1, height / 400f);
        canvas.Translate(0, (outputHeight - height) * 200f / height);
        using var regular = SKTypeface.FromFamilyName("Segoe UI", SKFontStyle.Normal);
        using var heading = SKTypeface.FromFamilyName("Segoe UI Semibold", SKFontStyle.Normal);
        using var paint = new SKPaint { IsAntialias = true };
        float center = width / 2f;

        void Text(string value, float y, float size, SKColor color, bool emphasis = false,
            SKTextAlign align = SKTextAlign.Center, float offset = 0)
        {
            using var font = new SKFont(emphasis ? heading : regular, size);
            float length = font.MeasureText(value);
            if (length > width - 80) font.Size *= (width - 80) / length;
            paint.Color = color;
            canvas.DrawText(value, center + offset, y, align, font, paint);
        }

        if (stats == null)
        {
            title = title.ReplaceLineEndings(" ").Replace('\t', ' ');
            using var measure = new SKFont(heading, 32);
            bool wrap = measure.MeasureText(title) > width - 80;
            if (wrap)
            {
                var breaks = System.Globalization.StringInfo.ParseCombiningCharacters(title);
                int middle = title.Length / 2;
                int split = breaks.Where(i => char.IsWhiteSpace(title[i]) && Math.Abs(i - middle) <= title.Length / 5)
                    .OrderBy(i => Math.Abs(i - middle)).FirstOrDefault(breaks[breaks.Length / 2]);
                Text(title[..split].Trim(), 156, 34, Paper, true);
                Text(title[split..].Trim(), 198, 34, Paper, true);
            }
            else Text(title, 178, 44, Paper, true);
            Text(title == "Longplay" ? info.Platform : info.Platform + " longplay", wrap ? 240 : 222, 21, Muted);
            if (credit)
                Text("Played with CopperPlay" + (info.Model == null ? "" : $" ({info.Model})"), 330, 17, Muted);
            Text("Recorded with CopperScreen", 356, 17, Muted);
        }
        else
        {
            float y = 166 - (stats.Count - 1) * 17;
            Text("Replay verified", y, 32, Paper, true);
            y += 55;
            foreach (var (label, value) in stats)
            {
                Text(label, y, 20, Muted, align: SKTextAlign.Left, offset: -174);
                Text(value, y, 20, Paper, align: SKTextAlign.Right, offset: 174);
                y += 34;
            }
            if (info.Attempts.Partial)
                Text("Retries counted since the recording was resumed.", 374, 16, Muted);
        }
        var result = new int[width * outputHeight];
        Marshal.Copy(bitmap.GetPixels(), result, 0, result.Length);
        return result;
    }
}
