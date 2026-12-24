namespace CopperScreen;

internal sealed record ScreenNumber(int X, int Y, int Width, int Height, string Digits, int Quality)
{
    public long Value => long.Parse(Digits, System.Globalization.CultureInfo.InvariantCulture);
    internal int Right => X + Width;

    internal bool SameField(ScreenNumber b) =>
        Math.Abs(Y - b.Y) <= 2 && Math.Abs(Height - b.Height) <= 2 &&
        Math.Min(Math.Abs(Right - b.Right), Math.Abs(X - b.X)) <= Math.Max(2, Height / 5) &&
        Math.Abs(Digits.Length - b.Digits.Length) <= 1;
}

// Fixed-raster decimal OCR for high contrast bitmap displays. No regions,
// palettes or glyphs learned from a particular game are required.
internal static class LongplayNumbers
{
    private sealed record Glyph(int X, int Y, int W, int H, int Digit, int Error);
    private static readonly List<(int Digit, UInt128 Mask)> Templates = [];

    static LongplayNumbers()
    {
        void Font(int width, params int[][] rows)
        {
            for (int digit = 0; digit < rows.Length; digit++)
            {
                var lines = rows[digit];
                Templates.Add((digit, Sample(width, lines.Length, (x,y) => (lines[y] & (1 << x)) != 0)));
            }
        }
        // Rows are written most significant bit first; Sample reads from the right.
        Font(5, [14,17,17,17,17,17,14], [4,12,4,4,4,4,14], [14,17,1,2,4,8,31],
            [30,1,1,14,1,1,30], [2,6,10,18,31,2,2], [31,16,16,30,1,1,30],
            [6,8,16,30,17,17,14], [31,1,2,4,8,8,8], [14,17,17,14,17,17,14], [14,17,17,15,1,2,12]);
        Font(5, [14,17,19,21,25,17,14], [4,12,20,4,4,4,31], [30,1,1,14,16,16,31],
            [14,17,1,6,1,17,14], [2,6,10,18,18,31,2], [31,16,30,1,1,17,14],
            [14,16,16,30,17,17,14], [31,1,1,2,4,8,16], [14,17,17,14,17,17,14], [14,17,17,15,1,1,14]);
        Font(3, [7,5,5,5,7], [2,6,2,2,7], [7,1,7,4,7], [7,1,7,1,7], [5,5,7,1,1],
            [7,4,7,1,7], [7,4,7,5,7], [7,1,2,2,2], [7,5,7,5,7], [7,5,7,1,7]);
        Font(3, [7,5,5,5,5,5,7], [2,6,2,2,2,2,7], [7,1,1,7,4,4,7], [7,1,1,7,1,1,7],
            [5,5,5,7,1,1,1], [7,4,4,7,1,1,7], [7,4,4,7,5,5,7], [7,1,1,2,2,4,4],
            [7,5,5,7,5,5,7], [7,5,5,7,1,1,7]);
    }

    private static UInt128 Sample(int w, int h, Func<int,int,bool> ink)
    {
        UInt128 mask = 0;
        for (int y = 0; y < 14; y++)
        for (int x = 0; x < 9; x++)
            if (ink((2*x+1)*w/18, (2*y+1)*h/28)) mask |= UInt128.One << (9*y+x);
        return mask;
    }

    private static (int Digit, int Error) Match(int w, int h, Func<int,int,bool> ink, bool wide=false)
    {
        if (w * 3 <= h) return (1, 16);
        // A short flag can make a narrow one look wider than its stem.
        if (w * 2 <= h && Enumerable.Range(0,h).All(y => ink(w-1,y)) &&
            Enumerable.Range(h/3,h-h/3).All(y => !ink(0,y))) return (1,16);
        UInt128 pixels = Sample(w, h, (x,y) => ink(w-1-x,y));
        foreach (var t in Templates)
            if (t.Mask == pixels) return (t.Digit,0);
        // A continuous hollow centre distinguishes a thick zero from an
        // eight, even when resampling leaves just one column of background.
        int longest = 0, length = 0, closed = 0, widest = 0;
        int upper = 0, lower = 0, belt = 0, start = -1, end = -1;
        bool crossbar = false;
        for (int y = 0; y < h; y++)
        {
            int l = 0, r = w-1;
            while (l < w && !ink(l,y)) l++;
            while (r >= 0 && !ink(r,y)) r--;
            widest = Math.Max(widest,r-l+1);
            int space = 0;
            for (int x = l+1; x < r; x++) if (!ink(x,y)) space++;
            bool gap = space >= Math.Max(1,w/5);
            if (gap && (r-l+1)*4 >= (wide ? 2 : 3)*w)
            {
                if (start < 0) start = y;
                end = y;
                length++;
                if (y < h/2) upper++;
                else lower++;
            }
            else length = 0;
            if (!gap && r-l+1 >= w*2/3 && y*10 >= h*4 && y*10 <= h*6) belt++;
            if (!gap && r-l+1 == w && y*10 >= h*6 && y*10 < h*8) crossbar = true;
            if (!gap && r-l+1 >= (wide ? w*2/5 : w*2/3)) closed++;
            longest = Math.Max(longest,length);
        }
        if (widest * 2 < w) return (-1,127);
        if (crossbar && w >= 4 && start >= h/5 && end < h*0.8 &&
            !ink(0,0) && !ink(w/3,h-1) && ink(w*3/4,h-1)) return (4,16);
        if (start > 0 && end < h-1 && closed >= 2 && (w*10 <= h*9 || wide && w*4<=h*5))
        {
            if (longest*2 >= h && upper*6 >= h && lower*6 >= h && end >= h*0.68 &&
                start <= h*0.34) return (0,10);
            if (belt > 0 && closed >= 3 && upper*6 >= h && lower*6 >= h) return (8,13);
            if (longest*4 >= h && end < h*0.68) return (9,16);
            if (longest*4 >= h && start > h*0.34) return (6,16);
        }
        bool Band(int a, int b, int c, int d)
        {
            for (int y = a*h/10; y < b*h/10; y++)
            for (int x = c*w/10; x < d*w/10; x++)
                if (ink(x,y)) return true;
            return false;
        }
        // A five has an upper left stem and an open lower left bowl.
        if (w >= 4 && Band(0,2,0,3) && Band(0,2,7,10) && Band(3,4,0,3) &&
            !Band(3,4,7,10) && Band(4,6,3,7) && !Band(6,7,0,3) && !ink(0,h*2/3) &&
            Band(6,8,7,10) && Band(8,10,0,4)) return (5,19);
        // A two crosses from the upper right to the lower left and has a foot.
        if(wide && w>=h && w*4<=h*5 && Band(0,3,0,3) && Band(1,4,8,10) &&
            !Band(4,6,0,2) && Band(4,6,4,7) && Band(7,9,0,3) &&
            !Band(7,9,7,10) && Enumerable.Range(0,w).All(x=>ink(x,h-1))) return (2,14);
        if (w >= 4 && Band(0,2,1,5) && Band(2,4,7,10) && Band(4,7,3,7) &&
            Band(7,8,0,4) && !Band(7,8,6,10) && Band(8,10,7,10) && !Band(3,5,0,2))
            return (2,18);
        // A rounded three has two right-hand lobes and an open left side.
        // A bright fringe on the top stroke can fill a single sample row.
        // Look for an opening across several rows before the middle stroke.
        if (w >= 4 && !Band(4,7,0,4) && Band(0,4,0,3) && Band(8,10,0,3) &&
            Band(4,7,4,8) && Band(2,4,8,10) && Band(7,9,8,10))
        {
            for (int y = h*3/10; y < (h*5+9)/10; y++)
            {
                bool open = true;
                for (int x = w*4/10; x < w*6/10; x++) open &= !ink(x,y);
                if (open) return (3,21);
            }
        }
        int best = 127, next = 127, digit = -1;
        foreach (var t in Templates)
        {
            int error = (int)UInt128.PopCount(t.Mask ^ pixels);
            if (error < best)
            {
                if (digit != t.Digit) next = best;
                best = error;
                digit = t.Digit;
            }
            else if (digit != t.Digit) next = Math.Min(next, error);
        }
        return (digit, best + Math.Max(0, 5 - (next - best)));
    }

    internal static ScreenNumber[] Read(int[] pixels, int width, int height, bool wide = false)
    {
        if (width <= 0 || height <= 0 || checked(width * height) != pixels.Length)
            throw new ArgumentException("Expected a complete raster.");
        var levels = new byte[pixels.Length];
        for (int i = 0; i < pixels.Length; i++)
        {
            int c = pixels[i];
            levels[i] = (byte)Math.Max((c >> 16) & 255, Math.Max((c >> 8) & 255, c & 255));
        }
        var marks = new int[pixels.Length];
        var queue = new int[pixels.Length];
        List<ScreenNumber> found = [];
        foreach (var (threshold, dark) in new[] { (72,false), (96,false), (144,false), (208,false), (50,true), (128,true) })
        {
            for (int i = 0; i < marks.Length; i++)
                marks[i] = (levels[i] < threshold) == dark ? -1 : 0;
            List<Glyph> glyphs = [];
            for (int i = 0; i < marks.Length; i++)
            {
                if (marks[i] != -1) continue;
                int left = width, right = 0, top = height, bottom = 0, count = 1;
                queue[0] = i;
                marks[i] = i+1;
                for (int k = 0; k < count; k++)
                {
                    int p = queue[k], x = p % width, y = p / width;
                    left = Math.Min(left,x); right = Math.Max(right,x);
                    top = Math.Min(top,y); bottom = Math.Max(bottom,y);
                    for (int row = Math.Max(0,y-1); row <= Math.Min(height-1,y+1); row++)
                    for (int col = Math.Max(0,x-1); col <= Math.Min(width-1,x+1); col++)
                    {
                        int n = row*width+col;
                        if (marks[n] != -1) continue;
                        marks[n] = i+1;
                        queue[count++] = n;
                    }
                }
                int w = right-left+1, h = bottom-top+1;
                if (h < 5 || h > 64 || w*2 > h*3 || count * 5 < w*h) continue;
                // In a tight crop the opposite polarity can be a solid frame.
                if (w == width && h == height &&
                    Enumerable.Range(0,w).All(x => marks[x] == i+1 && marks[(h-1)*w+x] == i+1) &&
                    Enumerable.Range(0,h).All(y => marks[y*w] == i+1 && marks[y*w+w-1] == i+1)) continue;
                if (w*3 > h && count*100 >= 96*w*h) continue;
                // Include disconnected stroke fragments inside the glyph bounds.
                bool Ink(int x,int y) => marks[(top+y)*width+left+x] != 0;
                var (digit,error) = Match(w,h,Ink,wide);
                if (w >= 6 && w*10 >= h*9 && (error >= 26 || w >= h && (!wide || error>16)))
                {
                    int cut = (w+1)/2;
                    int joins = Enumerable.Range(0,h).Count(y => Ink(cut-1,y) && Ink(cut,y));
                    var a = Match(cut,h,Ink);
                    var b = Match(w-cut,h,(x,y) => Ink(x+cut,y));
                    bool paired = w >= h && a.Error <= 21 && b.Error <= 21;
                    if (paired || joins*2 <= h && a.Error <= 45 && b.Error <= 45 &&
                        (w > h || a.Error+b.Error < 2*error))
                    {
                        glyphs.Add(new(left,top,cut,h,a.Digit,a.Error));
                        glyphs.Add(new(left+cut,top,w-cut,h,b.Digit,b.Error));
                        continue;
                    }
                }
                if ((w <= h || wide && w*4<=h*5) && error <= 37) glyphs.Add(new(left,top,w,h,digit,error));
            }

            if (glyphs.Count > 512) continue; // Dense texture is not a readable display.
            var used = new HashSet<Glyph>();
            foreach (var first in glyphs.OrderBy(g => g.X))
            {
                if (!used.Add(first)) continue;
                List<Glyph> run = [first];
                while (run.Count <= 12)
                {
                    int edge = run[^1].X + run[^1].W;
                    var next = glyphs.Where(g => !used.Contains(g) && g.X >= edge &&
                        g.X-edge <= Math.Max(2,first.H/3) && Math.Abs(g.Y-first.Y) <= 1 &&
                        Math.Abs(g.H-first.H) <= 1).MinBy(g => g.X);
                    if (next == null) break;
                    used.Add(next);
                    run.Add(next);
                }
                if (run.Count > 12 || run.Average(g => g.Error) > 32 ||
                    run.All(g => g.W < 2) || run.Count == 1 && first.Error > 24) continue;
                if (run.Count == 1 && first.W*3 <= first.H)
                {
                    // A standalone one needs a flag above its stem to
                    // distinguish it from a vertical panel separator.
                    bool LeftInk(int y) => marks[(first.Y+y)*width+first.X] != 0;
                    if (first.W < 4 || !Enumerable.Range(0,first.H/3).Any(LeftInk) ||
                        Enumerable.Range(first.H/2,first.H/3).Any(LeftInk)) continue;
                }
                found.Add(new(first.X,first.Y,run[^1].X+run[^1].W-first.X,first.H,
                    string.Concat(run.Select(g => (char)('0'+g.Digit))), 100-(int)run.Average(g => g.Error)*100/126));
            }
        }
        List<ScreenNumber> result = [];
        foreach (var n in found.OrderByDescending(n => Math.Min(2,n.Digits.Length))
            .ThenByDescending(n => n.Quality + 8*found.Count(b => b.SameField(n) && b.Digits == n.Digits) +
                3*Math.Min(5,found.Count(b => b.Y == n.Y && b.Height == n.Height && b.X != n.X))))
        {
            if (result.Any(r => r.Right > n.X && n.Right > r.X && r.Y+r.Height > n.Y && n.Y+n.Height > r.Y)) continue;
            // Holes in touching digits can themselves resemble a smaller
            // number in the opposite polarity. Prefer the enclosing strokes.
            if (n.Digits.Length > 1 && found.Any(b => b.Quality >= n.Quality &&
                b.Width <= 2*n.Width && b.Height <= 2*n.Height &&
                b.Digits.Length == n.Digits.Length && b.X < n.X && b.Right > n.Right &&
                b.Y < n.Y && b.Y+b.Height > n.Y+n.Height)) continue;
            // A second threshold can resolve a sharp edge digit while losing
            // its neighbour. Use that independent match to support the full
            // reading, without accepting the fragment as a separate field.
            bool supported = n.Digits.Length > 1 && found.Any(b =>
                b.Digits.Length == 1 && b.Quality >= 90 && Math.Abs(b.Y-n.Y) <= 1 &&
                Math.Abs(b.Height-n.Height) <= 1 &&
                ((Math.Abs(b.X-n.X) <= 1 && n.Digits[0] == b.Digits[0]) ||
                 (Math.Abs(b.Right-n.Right) <= 1 && n.Digits[^1] == b.Digits[0])));
            result.Add(supported ? n with { Quality = Math.Min(100,n.Quality+2) } : n);
        }
        // Different strokes can survive at different thresholds. Rejoin
        // neighbouring digits only after suppressing overlapping detections.
        List<ScreenNumber> joined = [];
        foreach (var n in result.OrderBy(n => n.X))
        {
            int previous = joined.FindLastIndex(p => p.Right <= n.X && n.X-p.Right <=
                (p.Digits == "1" && p.Width*3 <= p.Height ?
                    (n.Digits == "1" ? p.Height*2/5 : p.Height/3) : p.Height/4) &&
                Math.Abs(p.Y-n.Y) <= 1 && Math.Abs(p.Height-n.Height) <= Math.Max(1,p.Height/8) &&
                p.Digits.Length+n.Digits.Length <= 12);
            if (previous < 0) joined.Add(n);
            else
            {
                var p = joined[previous];
                joined[previous] = p with { Width = n.Right-p.X, Digits = p.Digits+n.Digits,
                    Quality = Math.Min(p.Quality,n.Quality) };
            }
        }
        return joined.OrderBy(n => n.Y).ThenBy(n => n.X).Take(64).ToArray();
    }
}
