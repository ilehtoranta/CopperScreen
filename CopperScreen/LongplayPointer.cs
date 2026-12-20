namespace CopperScreen;

// Coordinates in the low-resolution guest raster, including the borders.
internal sealed record LongplayPoint(int X, int Y);
internal sealed record LongplayMotion(LongplayPoint At12, LongplayPoint DriftPer12);
internal sealed record MotionTrack(int WaitFields, LongplayMotion Start, LongplayPoint After24, string Direction);
internal sealed record SceneMotion(int Width, int Height, MotionTrack[] Tracks);
internal sealed record LongplayPointer(int Width, int Height, LongplayPoint Cursor, LongplayMotion[] Motion)
{
    public MotionTrack[] Tracks { get; init; } = [];

    // Require unique matches in both directions across three difference centres.
    internal static IEnumerable<MotionTrack> Track(LongplayMotion[][] windows)
    {
        static bool Near(LongplayMotion a, LongplayMotion b) =>
            Math.Abs(a.At12.X+a.DriftPer12.X-b.At12.X) <= 5 &&
            Math.Abs(a.At12.Y+a.DriftPer12.Y-b.At12.Y) <= 5;
        LongplayMotion? Next(int i, LongplayMotion a)
        {
            var matches = windows[i+1].Where(b => Near(a,b)).ToArray();
            return matches.Length == 1 && windows[i].Count(p => Near(p,matches[0])) == 1 ? matches[0] : null;
        }
        static int Sign(int a,int b,int c) =>
            a<b && b<c && c-a>=4 ? 1 : a>b && b>c && a-c>=4 ? -1 : 0;
        for (int i=0; i+2<windows.Length; i++)
        foreach (var start in windows[i])
        {
            if (Next(i,start) is not { } mid || Next(i+1,mid) is not { } end) continue;
            var a = start.At12;
            var b = mid.At12;
            var c = end.At12;
            int x = Sign(a.X,b.X,c.X), y = Sign(a.Y,b.Y,c.Y);
            if (x == 0 && y == 0) continue;
            if (new[] {start,mid,end}.Any(m => x*m.DriftPer12.X < -1 || y*m.DriftPer12.Y < -1)) continue;
            string horizontal = x < 0 ? "left" : x > 0 ? "right" : "";
            string vertical = y < 0 ? "up" : y > 0 ? "down" : "";
            yield return new(i*Interval,start,c,string.Join("-",new[] {vertical,horizontal}.Where(s => s.Length > 0)));
        }
    }
    internal const int Offset = 20;
    internal const int Interval = 12;

    internal LongplayPoint NumberCentre(ScreenNumber n) => new(
        (2*n.X+n.Width)*Width/(2*CopperScreenGameLongplay.Width),
        (2*n.Y+n.Height)*Height/(2*CopperScreenGameLongplay.Height));

    // At the same future field, look for a small pattern that moved by exactly
    // the requested distance in BOTH directions. Omit hints on ambiguous screens.
    internal static LongplayPointer? Measure(int width, int height, int[] current, int[] idle, int[] later,
        int[] negative, int[] positive, bool horizontal = false)
    {
        int left = width, right = -1, top = height, bottom = -1, matches = 0;
        int margin = horizontal ? 0 : Offset;
        int shift = margin * width + Offset;
        for (int y = margin; y < height - margin; y++)
        for (int x = Offset; x < width - Offset; x++)
        {
            int i = y * width + x;
            int color = idle[i];
            if (current[i] != color || negative[i] == color || positive[i] == color ||
                negative[i - shift] != color || positive[i + shift] != color) continue;
            left = Math.Min(left, x);
            right = Math.Max(right, x);
            top = Math.Min(top, y);
            bottom = Math.Max(bottom, y);
            matches++;
        }
        if (matches < 6 || right - left > 30 || bottom - top > 30) return null;
        var cursor = new LongplayPoint((left + right) / 2, (top + bottom) / 2);
        return new(width, height, cursor, FindMotion(width, height, current, idle, later));
    }

    // A compact moving shape changes two nearby sets of pixels in successive
    // intervals. Their centres give an approximate position and direction.
    internal static LongplayMotion[] FindMotion(int width, int height, int[] a, int[] b, int[] c)
    {
        var changed = new bool[a.Length];
        int count = 0;
        for (int i = 0; i < a.Length; i++)
        {
            if (a[i] == b[i] && b[i] == c[i]) continue;
            if (++count > 4096) return []; // Scrolling or a scene change.
            changed[i] = true;
        }
        var result = new List<LongplayMotion>();
        var pending = new Stack<int>();
        for (int i = 0; i < a.Length && result.Count < 12; i++)
        {
            if (!changed[i]) continue;
            int x1 = 0, y1 = 0, n1 = 0, x2 = 0, y2 = 0, n2 = 0;
            changed[i] = false;
            pending.Push(i);
            while (pending.TryPop(out int p))
            {
                int x = p % width, y = p / width;
                if (a[p] != b[p]) { x1 += x; y1 += y; n1++; }
                if (b[p] != c[p]) { x2 += x; y2 += y; n2++; }
                for (int row = Math.Max(0, y - 2); row <= Math.Min(height - 1, y + 2); row++)
                for (int col = Math.Max(0, x - 2); col <= Math.Min(width - 1, x + 2); col++)
                {
                    int next = row * width + col;
                    if (!changed[next]) continue;
                    changed[next] = false;
                    pending.Push(next);
                }
            }
            if (n1 is < 6 or > 200 || n2 is < 6 or > 200) continue;
            x1 = (x1 + n1 / 2) / n1;
            y1 = (y1 + n1 / 2) / n1;
            x2 = (x2 + n2 / 2) / n2;
            y2 = (y2 + n2 / 2) / n2;
            if (Math.Abs(x2 - x1) + Math.Abs(y2 - y1) < 2) continue;
            result.Add(new(new((x1 + x2) / 2, (y1 + y2) / 2), new(x2 - x1, y2 - y1)));
        }
        return result.ToArray();
    }
}

internal sealed partial class CopperScreenGameLongplay
{
    // Keep the full scene for orientation. Sample the guest grid directly so a
    // magnified detail has an exact mapping back to relative pointer units.
    internal static (LongplayPoint Origin, int[] Pixels) Magnify(int[] raster, LongplayPointer pointer)
    {
        int left = Math.Clamp(pointer.Cursor.X - 64, 0, pointer.Width - 128);
        int top = Math.Clamp(pointer.Cursor.Y - 48, 0, pointer.Height - 96);
        var pixels = new int[512 * 384];
        for (int y = 0; y < 384; y++)
        for (int x = 0; x < 512; x++)
            pixels[y * 512 + x] = raster[(top + y / 4) * pointer.Width + left + x / 4];
        return (new(left, top), pixels);
    }

    internal (LongplayPoint Origin, byte[] Picture) PointerDetail(LongplayPointer pointer)
    {
        var detail = Magnify(Picture(_machine, pointer.Width, pointer.Height), pointer);
        using var buffer = new MemoryStream();
        CopperScreenPng.Encode(buffer, detail.Pixels, 512, 384);
        return (detail.Origin, buffer.ToArray());
    }

    internal List<(int Fields, byte[] Picture)> IdleForecast(CancellationToken token) =>
        IdleForecast(token,out _);

    internal List<(int Fields, byte[] Picture)> IdleForecast(CancellationToken token,out RouteMap? routes)
    {
        routes=null;
        List<(int, byte[])> frames = [];
        if (!SupportsTrials || Faulted || Fields + 120 > MaxFields) return frames;
        token.ThrowIfCancellationRequested();
        using var state = new MemoryStream();
        _machine.SaveLongplayState(state);
        if (state.Length > MaxOriginBytes) return frames;
        state.Position = 0;
        using var branch = _machine.CreateStateCandidate(state);
        branch.SubmitInput(default);
        int[]? middle=null;
        for (int i = 1; i <= 240 && Fields + i <= MaxFields; i++)
        {
            token.ThrowIfCancellationRequested();
            branch.ExecuteFrame();
            if (branch.UnsupportedActiveFeature != null) break;
            if (i==60) middle=Picture(branch,Width,Height);
            if (i==120) routes=RouteMap.Observe(Picture(_machine,Width,Height),middle!,Picture(branch,Width,Height));
            if (i % 120 == 0) frames.Add((i, Preview(branch)));
        }
        return frames;
    }

    internal LongplayPointer? MeasurePointer(CancellationToken token, GameLongplayAction[]? setup = null) =>
        MeasurePointer(token,out _,setup);

    internal LongplayPointer? MeasurePointer(CancellationToken token, out SceneMotion? unlocated,
        GameLongplayAction[]? setup = null)
    {
        unlocated = null;
        if (!SupportsTrials || Faulted || Fields + (setup?.Sum(a => a.Frames+1) ?? 0) +
            2 * LongplayPointer.Interval > MaxFields) return null;
        token.ThrowIfCancellationRequested();
        using var state = new MemoryStream();
        _machine.SaveLongplayState(state);
        if (state.Length > MaxOriginBytes) throw new InvalidDataException("The pointer probe exceeds the private memory limit.");
        const int width = 454;
        int height = _machine.FramebufferHeight;
        var current = Picture(_machine, width, height);
        if (setup is { Length: > 0 })
        {
            state.Position = 0;
            using var branch = _machine.CreateStateCandidate(state);
            foreach (var input in setup)
                GameLongplayAction.Apply(branch, input, () => { token.ThrowIfCancellationRequested(); Step(branch); });
            current = Picture(branch, width, height);
            state.SetLength(0);
            branch.SaveLongplayState(state);
            if (state.Length > MaxOriginBytes) throw new InvalidDataException("Pointer setup state too large.");
        }
        var windows = new List<LongplayMotion[]>();
        int[] Sample(int delta, out int[]? later, bool horizontal = false)
        {
            state.Position = 0;
            using var branch = _machine.CreateStateCandidate(state);
            void Advance()
            {
                token.ThrowIfCancellationRequested();
                Step(branch);
            }
            GameLongplayAction.Apply(branch, new("mouse", "move", LongplayPointer.Interval - 1,
                delta, horizontal ? 0 : delta), Advance);
            var sample = Picture(branch, width, height);
            later = null;
            if (delta == 0)
            {
                for (int i = 0; i < LongplayPointer.Interval; i++) Advance();
                later = Picture(branch, width, height);
                if (setup == null)
                {
                    windows.Add(LongplayPointer.FindMotion(width,height,current,sample,later));
                    var previous = sample;
                    var last = later;
                    for (int t=3; t<=12 && Fields+t*LongplayPointer.Interval <= MaxFields; t++)
                    {
                        for (int i=0; i<LongplayPointer.Interval; i++) Advance();
                        var next = Picture(branch,width,height);
                        windows.Add(LongplayPointer.FindMotion(width,height,previous,last,next));
                        previous = last;
                        last = next;
                    }
                }
            }
            return sample;
        }
        var idle = Sample(0, out var later);
        if (later == null) return null;
        var measured = LongplayPointer.Measure(width, height, current, idle, later,
            Sample(-LongplayPointer.Offset, out _), Sample(LongplayPointer.Offset, out _));
        // A clipped vertical displacement near a screen edge can hide the
        // translation. Require both horizontal translations in that case.
        measured ??= LongplayPointer.Measure(width, height, current, idle, later,
            Sample(-LongplayPointer.Offset, out _, true), Sample(LongplayPointer.Offset, out _, true), true);
        var tracks = LongplayPointer.Track(windows.ToArray()).DistinctBy(t => t.Direction).ToArray();
        if (measured != null) return measured with { Tracks=tracks };
        if (tracks.Length > 0) unlocated = new(width,height,tracks);
        return null;
    }
}
