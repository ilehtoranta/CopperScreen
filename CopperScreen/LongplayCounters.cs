namespace CopperScreen;

internal sealed record CounterReading(int Id, ScreenNumber Number, int Samples, long? Delta);
internal sealed record CounterEffect(int X, int Y, string Before, string After, string Control)
{
    public long Difference => long.Parse(After, System.Globalization.CultureInfo.InvariantCulture) -
        long.Parse(Control, System.Globalization.CultureInfo.InvariantCulture);
}

// Tracking is local to one uninterrupted run. Missing readings never imply zero.
internal sealed class LongplayCounters
{
    private sealed record Track(int Id, ScreenNumber Last, int Samples, int Frame);
    private readonly List<Track> tracks = [];
    private int frame, nextId;

    internal CounterReading[] Update(ScreenNumber[] numbers)
    {
        frame++;
        tracks.RemoveAll(t => frame - t.Frame > 3);
        List<CounterReading> readings = [];
        foreach (var number in numbers)
        {
            if (number.Quality < 80) continue;
            // A surviving suffix of a clipped or obscured number isn't a new field.
            if (tracks.Any(t => t.Last.Digits.Length > number.Digits.Length &&
                Math.Abs(t.Last.Y-number.Y) <= 2 && number.X >= t.Last.X-2 &&
                number.Right <= t.Last.Right+2)) continue;
            var hits = tracks.Where(t => t.Frame != frame && Compatible(t.Last,number)).ToArray();
            if (hits.Length > 1) continue;
            if (hits.Length == 0)
            {
                tracks.Add(new(++nextId,number,1,frame));
                continue;
            }
            var old = hits[0];
            if (numbers.Count(n => Compatible(old.Last,n)) != 1) continue;
            tracks.Remove(old);
            tracks.Add(new(old.Id,number,old.Samples+1,frame));
            readings.Add(new(old.Id,number,old.Samples+1,frame-old.Frame == 1 ? number.Value-old.Last.Value : null));
        }
        return readings.ToArray();
    }

    private static bool Compatible(ScreenNumber a, ScreenNumber b) =>
        a.SameField(b) && Math.Abs(a.X-b.X) <= 2 && Math.Abs(a.Right-b.Right) <= 2 &&
        a.Digits.Length == b.Digits.Length &&
        Math.Abs(a.Width-b.Width) <= Math.Max(2,a.Height/4);

    private static ScreenNumber? Unique(ScreenNumber target, ScreenNumber[] numbers)
    {
        ScreenNumber? result = null;
        foreach (var b in numbers)
        {
            if (b.Quality < 80 || !Compatible(target,b)) continue;
            if (result != null) return null;
            result = b;
        }
        return result;
    }

    internal static CounterEffect[] Compare(ScreenNumber[] before, ScreenNumber[] mid, ScreenNumber[] end,
        ScreenNumber[] midControl, ScreenNumber[] endControl)
    {
        List<CounterEffect> effects = [];
        foreach (var n in before)
        {
            if (n.Quality < 80 || Unique(n,end) is not { } a || Unique(n,endControl) is not { } b ||
                a.Value == b.Value || Unique(n,mid) is not { } earlier || Unique(n,midControl) is not { } sham ||
                earlier.Value-sham.Value != a.Value-b.Value) continue;
            effects.Add(new(n.X,n.Y,n.Digits,a.Digits,b.Digits));
        }
        return effects.ToArray();
    }
}

internal sealed partial class CopperScreenGameLongplay
{
    private LongplayCounters? counters;
    internal CounterReading[] CounterReadings { get; private set; } = [];

    internal void ObserveCounters()
    {
        counters ??= new();
        CounterReadings = counters.Update(LongplayNumbers.Read(Picture(_machine, Width, Height), Width, Height));
    }
}
