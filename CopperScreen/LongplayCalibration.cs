namespace CopperScreen;

internal sealed record ClickCalibration(LongplayPointer? Pointer, TrialSearch Search)
{
    public GameLongplayAction[]? Correction => Search.Results is [_, .., var last] &&
        last.Effect.Immediate > 0 && last.Effect.Delayed > 0 ? last.Actions : null;
}

internal sealed partial class CopperScreenGameLongplay
{
    // Keep earlier presses intact. Measure after setup so clipping at an edge
    // and motion during setup don't accumulate as errors in the last move.
    internal ClickCalibration? CalibrateClick(GameLongplayAction[] seed, CancellationToken token)
    {
        if (!SupportsTrials || Faulted || !LongplayTrialPlan.ValidActions(seed,true)) return null;
        int click = CopperScreenAiStartup.FinalClick(seed);
        const int horizon = 16;
        int length = seed.Sum(a => a.Frames+1);
        if (click < 0 || seed[click].X != 0 || seed[click].Y != 0 ||
            Steps.Count+seed.Length > MaxSteps || Fields+length+horizon > MaxFields ||
            2*(length+horizon) > 2400) return null;
        int aim = click-1;
        while (aim >= 0 && seed[aim].Kind == "wait") aim--;
        if (aim < 0 || seed[aim] is not { Kind: "mouse", Control: "move" }) aim = click;
        var pointer = MeasurePointer(token, seed[..aim]);
        var variants = AimVariants(seed,aim,click,pointer)
            .Where(a => !TrialMemory.Any(n => n.Anchor == Steps.Count && n.Actions.SequenceEqual(a)));
        var search = Explore(seed, 9, horizon, token, variants.Prepend(seed), true);
        return new(pointer,search);
    }

    internal static IEnumerable<GameLongplayAction[]> AimVariants(GameLongplayAction[] seed,
        int aim, int click, LongplayPointer? pointer)
    {
        var move = seed[aim];
        var press = seed[click];
        int elapsed = seed[aim..click].Sum(a => a.Frames+1);
        var candidates = new List<(int X,int Y,int Hold,int Delay)>();
        if (pointer != null && aim < click && elapsed <= 2*LongplayPointer.Interval)
        {
            int Predict(int at,int drift) => at + (int)Math.Round(
                drift*(elapsed+1-LongplayPointer.Interval)/(double)LongplayPointer.Interval);
            var targets = pointer.Motion.Select(m => (
                X: Predict(m.At12.X,m.DriftPer12.X)-pointer.Cursor.X,
                Y: Predict(m.At12.Y,m.DriftPer12.Y)-pointer.Cursor.Y))
                .Where(t => Math.Abs(t.X-move.X) <= LongplayPointer.Offset &&
                    Math.Abs(t.Y-move.Y) <= LongplayPointer.Offset)
                .OrderBy(t => Math.Abs(t.X-move.X)+Math.Abs(t.Y-move.Y)).Take(2).ToArray();
            foreach (var t in targets) candidates.Add((t.X,t.Y,press.Frames,0));
            foreach (var t in targets) candidates.Add((t.X,t.Y,press.Frames+3,0));
        }
        // Vary the sampling instant separately from how long the button is down.
        // Change an existing wait or the move's settling time, never an earlier press.
        if (aim < click)
        {
            candidates.Add((move.X,move.Y,press.Frames,6));
            candidates.Add((move.X,move.Y,press.Frames,-Math.Min(6,seed[click-1].Frames-1)));
        }
        candidates.Add((move.X,move.Y,press.Frames+3,0));
        candidates.Add((move.X,move.Y,Math.Max(1,press.Frames/2),0));
        if (aim < click && pointer != null)
            foreach (var (dx,dy) in new[] { (-2,0),(2,0),(0,-2),(0,2) })
                candidates.Add((move.X+dx,move.Y+dy,press.Frames,0));
        foreach (var (x,y,hold,delay) in candidates.Distinct())
        {
            var a = seed.ToArray();
            a[aim] = move with { X=x,Y=y };
            a[click] = a[click] with { Frames=hold };
            if (delay != 0) a[click-1] = a[click-1] with { Frames=a[click-1].Frames+delay };
            if (!a.SequenceEqual(seed) && LongplayTrialPlan.ValidActions(a,true)) yield return a;
        }
    }
}
