namespace CopperScreen;

internal sealed record TrialEffect(int Immediate, int Delayed, int Persistent, int Moving,
    int[] StableTiles, int[] MotionTiles, int[] PossibleCounterTiles)
{
    // Information value, never a reward. Large changes can also be scene cuts or losses.
    public double Interest => Math.Round(Math.Log2(1 + Persistent) + Math.Log2(1 + Delayed) +
        .5 * Math.Log2(1 + Moving) + (Immediate == 0 && Delayed > 0 ? 2 : 0), 3);

    internal static TrialEffect Compare(int[] now, int[] control, int[] middle, int[] baseline,
        int[] later, int[] futureControl)
    {
        int initial = 0, delayed = 0, stable = 0, motion = 0;
        int[] fixedCounts = new int[32 * 20], movingCounts = new int[32 * 20];
        for (int i = 0; i < now.Length; i++)
        {
            bool first = now[i] != control[i], last = later[i] != futureControl[i];
            if (first) initial++;
            if (last) delayed++;
            if (!first && !last && middle[i] == baseline[i]) continue;
            int tile = i / 640 / 20 * 32 + i % 640 / 20;
            if (last && middle[i] != baseline[i] && middle[i] == later[i] && baseline[i] == futureControl[i])
            {
                stable++;
                fixedCounts[tile]++;
            }
            else if (now[i] != later[i] || middle[i] != now[i])
            {
                motion++;
                movingCounts[tile]++;
            }
        }
        var tiles = Enumerable.Range(0, fixedCounts.Length);
        return new(initial, delayed, stable, motion, tiles.Where(i => fixedCounts[i] > 0).ToArray(),
            tiles.Where(i => movingCounts[i] > 0).ToArray(),
            tiles.Where(i => fixedCounts[i] is >= 4 and <= 100 && movingCounts[i] == 0).ToArray());
    }

    internal bool Similar(TrialEffect other)
    {
        static bool Close(int[] a, int[] b) => a.Length + b.Length == 0 ||
            4 * a.Intersect(b).Count() >= 3 * a.Union(b).Count();
        return (Delayed == 0) == (other.Delayed == 0) && (Immediate == 0) == (other.Immediate == 0) &&
            Close(StableTiles, other.StableTiles) && Close(MotionTiles, other.MotionTiles);
    }
}

internal sealed record TrialOption(GameLongplayAction[] Actions, TrialEffect Effect, int Group, CounterEffect[] Counters)
{
    public double Interest => Effect.Interest + Math.Min(3, Counters.Length);
}
internal sealed record TrialSearch(int Horizon, int FieldsSimulated, TrialOption[] Results,
    TrialOption[] Representatives, [property: System.Text.Json.Serialization.JsonIgnore] byte[]? Sheet);

internal static class TrialVariants
{
    internal static int Target(GameLongplayAction[] actions) =>
        Array.FindLastIndex(actions, a => a.Kind != "wait" && a.Control != "move");

    internal static GameLongplayAction[] Control(GameLongplayAction[] actions)
    {
        var copy = actions.ToArray();
        int i = Target(copy);
        var a = copy[i];
        copy[i] = a.Kind == "mouse" ? a with { Control = "move" } : new("wait", "", a.Frames);
        return copy;
    }

    internal static IEnumerable<GameLongplayAction[]> Generate(GameLongplayAction[] seed)
    {
        int i = Target(seed);
        if (i < 0) yield break;
        yield return seed;
        int previous = i == 0 ? -1 : Array.FindLastIndex(seed, i - 1, a => a.Kind != "wait" && a.Control != "move");
        int pause = Array.FindLastIndex(seed, i, a => a.Kind == "wait");
        if (pause <= previous) pause = -1;
        int aim = Array.FindLastIndex(seed, i, a => a.Control == "move");
        if (aim <= previous || seed[i].Kind != "mouse") aim = i;
        var offsets = new (int X, int Y)[] { (0,0), (-2,0), (2,0), (0,-2), (0,2),
            (-4,-2), (4,2), (-4,2), (4,-2), (-6,0), (6,0), (0,4), (0,-4) };
        int[] durations = [0, 3, -2, 8, 16, 32, 64, 96];
        int[] delays = [0, 6, -6, 12, -12, 24, -24, 48, -48, 96, 160, 240];
        // Interleave dimensions even for a short live search.
        foreach (var index in (from d in Enumerable.Range(0, durations.Length)
                               from t in Enumerable.Range(0, delays.Length)
                               from p in Enumerable.Range(0, offsets.Length)
                               orderby d + t + p
                               select (d,t,p)))
        {
            int duration = durations[index.d], delay = delays[index.t];
            var (x,y) = offsets[index.p];
            if (x == 0 && y == 0 && delay == 0 && duration == 0) continue;
            if (seed[i].Kind != "mouse" && (x != 0 || y != 0)) continue;
            var actions = seed.ToArray();
            var a = actions[aim];
            actions[aim] = a with { X = a.X + x, Y = a.Y + y };
            actions[i] = actions[i] with { Frames = actions[i].Frames + duration };
            if (delay != 0)
            {
                if (pause >= 0) actions[pause] = actions[pause] with { Frames = actions[pause].Frames + delay };
                else if (delay > 1 && actions.Length < LongplayTrialPlan.MaxMilestoneActions)
                    actions = [.. actions[..i], new("wait", "", delay - 1), .. actions[i..]];
                else continue;
            }
            if (LongplayTrialPlan.ValidActions(actions, true)) yield return actions;
        }
    }
}

internal sealed partial class CopperScreenGameLongplay
{
    internal bool EnableExperiments { get; set; }
    internal TrialSearch? LatestSearch { get; private set; }
    internal TrialSearch? TakeSearch()
    {
        var result = LatestSearch;
        LatestSearch = null;
        return result;
    }

    internal TrialSearch Explore(GameLongplayAction[] seed, int count, int horizon, CancellationToken token) =>
        Explore(seed, count, horizon, token, TrialVariants.Generate(seed), false);

    private sealed class ExperimentOrigin : IDisposable
    {
        private readonly MemoryStream state = new();
        private readonly CopperScreenGameLongplay game;
        private readonly string start;
        internal int Fields { get; private set; }

        internal ExperimentOrigin(CopperScreenGameLongplay game)
        {
            this.game = game;
            game._machine.SaveLongplayState(state);
            if (state.Length > MaxOriginBytes) throw new InvalidDataException("Experiment state too large.");
            start = Digest(game._machine);
        }

        public void Dispose()
        {
            state.Dispose();
            if (start != Digest(game._machine)) throw new InvalidDataException("Experiment changed the guest.");
        }

        internal (int[] Now, int[] Mid, int[] End) Simulate(GameLongplayAction[] inputs, int horizon, CancellationToken token) =>
            Simulate(inputs,horizon,token,false,out _);

        internal (int[] Now, int[] Mid, int[] End) Simulate(GameLongplayAction[] inputs, int horizon,
            CancellationToken token,bool captureDigest,out string digest)
        {
            token.ThrowIfCancellationRequested();
            state.Position = 0;
            using var branch = game._machine.CreateStateCandidate(state);
            if (Digest(branch) != start) throw new InvalidDataException("Experiment origin mismatch.");
            void Advance()
            {
                token.ThrowIfCancellationRequested();
                Step(branch);
                Fields++;
            }
            foreach (var input in inputs) GameLongplayAction.Apply(branch, input, Advance);
            digest = captureDigest ? Digest(branch) : "";
            var now = Picture(branch, Width, Height);
            for (int i = 0; i < horizon / 2; i++) Advance();
            var mid = Picture(branch, Width, Height);
            for (int i = horizon / 2; i < horizon; i++) Advance();
            return (now, mid, Picture(branch, Width, Height));
        }
    }

    private TrialSearch Explore(GameLongplayAction[] seed, int count, int horizon, CancellationToken token,
        IEnumerable<GameLongplayAction[]> variants, bool calibrating)
    {
        if (!SupportsTrials || Faulted || count is < 1 or > 256 || horizon is < 2 or > 600 ||
            !LongplayTrialPlan.ValidActions(seed, true) || TrialVariants.Target(seed) < 0)
            throw new ArgumentException("Expected a bounded experiment with an active input.");
        using var origin = new ExperimentOrigin(this);

        ScreenNumber[] Read(int[] pixels) => LongplayNumbers.Read(pixels, Width, Height);
        var before = Read(Picture(_machine, Width, Height));
        List<TrialOption> results = [];
        List<TrialOption> groups = [];
        var best = new List<(TrialOption Option, int[] Now, int[] End, int[] Control)>();
        foreach (var actions in variants)
        {
            int length = actions.Sum(a => a.Frames + 1);
            if (Steps.Count + actions.Length > MaxSteps || Fields + length + horizon > MaxFields) continue;
            if (origin.Fields + 2 * (length + horizon) > (calibrating ? 2400 : 160000)) break;
            var actual = origin.Simulate(actions,horizon,token);
            var sham = origin.Simulate(TrialVariants.Control(actions),horizon,token);
            var effect = TrialEffect.Compare(actual.Now, sham.Now, actual.Mid, sham.Mid, actual.End, sham.End);
            CounterEffect[] differences = effect.Delayed == 0 ? [] : LongplayCounters.Compare(before,
                Read(actual.Mid), Read(actual.End), Read(sham.Mid), Read(sham.End));
            int group = groups.FindIndex(g => effect.Similar(g.Effect) && differences.SequenceEqual(g.Counters));
            var option = new TrialOption(actions, effect, group < 0 ? groups.Count : group, differences);
            results.Add(option);
            if (calibrating)
            {
                // Never replace a seed with any evidence of an effect. For
                // alternatives require a difference both now and later.
                if (results.Count == 1 && (effect.Immediate > 0 || effect.Delayed > 0 ||
                    !actual.Mid.AsSpan().SequenceEqual(sham.Mid)) ||
                    effect.Immediate > 0 && effect.Delayed > 0 || results.Count == count) break;
                continue;
            }
            if (group < 0) groups.Add(option);
            if (group < 0 || option.Interest > groups[group].Interest)
            {
                groups[option.Group] = option;
                best.RemoveAll(b => b.Option.Group == option.Group);
                best.Add((option, actual.Now, actual.End, sham.End));
                best.Sort((a,b) => b.Option.Interest.CompareTo(a.Option.Interest));
                if (best.Count > 4) best.RemoveAt(4);
            }
            if (results.Count == count) break;
        }
        int fields = origin.Fields;
        if (calibrating) return new(horizon, fields, results.ToArray(), [], null);
        var sheet=ExperimentSheet(best.Select(b => ExperimentRow(b.Now,b.End,b.Control)).ToArray());
        return LatestSearch = new(horizon, fields, results.ToArray(), best.Select(b => b.Option).ToArray(), sheet);
    }

    private static int[] ExperimentRow(int[] now,int[] end,int[] control)
    {
        var row=new int[960*200];
        int col=0;
        foreach (var frame in new[] { now,end,control })
        {
            for (int y=0;y<200;y++)
            for (int x=0;x<320;x++)
                row[y*960+col*320+x]=frame[2*y*Width+2*x];
            col++;
        }
        return row;
    }

    internal static byte[]? ExperimentSheet(int[][] rows)
    {
        if (rows.Length==0) return null;
        using var stream=new MemoryStream();
        CopperScreenPng.Encode(stream,rows.SelectMany(r => r).ToArray(),960,rows.Length*200);
        return stream.Length<=LongplayContext.MaxImageBytes ? stream.ToArray() : null;
    }
}
