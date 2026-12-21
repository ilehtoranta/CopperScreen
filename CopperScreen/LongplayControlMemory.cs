namespace CopperScreen;

// Evidence belongs to one checkpoint lineage. A menu ordinal can be reused
// after a rollback, so match the control and the affected counter instead.
internal sealed record ControlMemory(string Kind, string Control, LongplayPoint? Aim, LongplayPoint? Counter, string? StatusWord,
    bool ConflictingWords, long CounterDelta, int StablePixels, int ChangingPixels,
    int Confirmed = 0, int Rejected = 0, string? LastObservation = null)
{
    internal const int Limit = 24;
    internal bool Matches(LongplayPoint aim,CounterEffect counter) =>
        Kind=="mouse" && Control=="left" && Near(Aim,aim) && Near(Counter,new(counter.X,counter.Y));

    private static bool Near(LongplayPoint? a,LongplayPoint? b) => a==null || b==null
        ? a==b : Math.Abs(a.X-b.X)<=2 && Math.Abs(a.Y-b.Y)<=2;

    internal bool SameControl(ControlMemory other) => Kind==other.Kind && Control==other.Control &&
        Near(Aim,other.Aim) && Near(Counter,other.Counter);

    internal static bool Valid(ControlMemory[]? memory) => memory == null ||
        memory.Length <= Limit && memory.All(m => m != null &&
            m.Kind is "mouse" or "key" or "joystick" && m.Control != "move" &&
            GameLongplayAction.Valid(new(m.Kind,m.Control,1)) &&
            (m.Kind=="mouse" ? m.Aim is { X: >= 0 and < 640, Y: >= 0 and < 400 } : m.Aim==null) &&
            (m.Counter==null ? m.CounterDelta==0 : m.Counter is { X: >= 0 and < 640, Y: >= 0 and < 400 } && m.CounterDelta!=0) &&
            (m.StatusWord == null || !m.ConflictingWords && m.StatusWord.Length is >= 3 and <= 16 &&
                m.StatusWord.All(c => c is >= 'A' and <= 'Z')) &&
            m.CounterDelta is >= -999999999999 and <= 999999999999 &&
            m.StablePixels is >= 0 and <= 256000 && m.ChangingPixels is >= 0 and <= 256000 &&
            m.Confirmed is >= 0 and <= 10000 && m.Rejected is >= 0 and <= 10000 &&
            (m.LastObservation == null || CopperScreenGameLongplay.ValidText(m.LastObservation,LongplayTrialNote.MaxEvidence)));

    internal ControlMemory Merge(ControlMemory prior)
    {
        bool conflict = prior.ConflictingWords || ConflictingWords ||
            prior.StatusWord != null && StatusWord != null && prior.StatusWord != StatusWord;
        return this with { StatusWord = conflict ? null : StatusWord ?? prior.StatusWord,
            ConflictingWords = conflict, Confirmed = prior.Confirmed, Rejected = prior.Rejected,
            LastObservation = prior.LastObservation };
    }

    internal static ControlMemory Direct(GameLongplayAction input,LongplayPoint? aim,int repeated,
        int[] first,int[] baseline,int[] second,int[] control)
    {
        const int w = CopperScreenGameLongplay.Width, h = CopperScreenGameLongplay.Height;
        var labels = LongplayWords.Changed(first,baseline,w,h)
            .Intersect(LongplayWords.Changed(second,control,w,h)).ToArray();
        return new(input.Kind,input.Control,aim,null,labels.Length==1 ? labels[0] : null,false,0,repeated,0);
    }

    internal static ControlMemory Observe(LongplayPoint aim, LongplayPoint target, CounterEffect effect,
        (int[] Now,int[] Mid,int[] End) both, (int[] Now,int[] Mid,int[] End) first,
        (int[] Now,int[] Mid,int[] End) last)
    {
        const int w = CopperScreenGameLongplay.Width, h = CopperScreenGameLongplay.Height;
        string[] Words(int[] a,int[] b) => LongplayWords.Changed(a,b,w,h);
        var labels = Words(both.Now,first.Now).Intersect(Words(both.Now,last.Now))
            .Intersect(Words(both.Mid,first.Mid)).Intersect(Words(both.Mid,last.Mid)).ToArray();
        int stable = 0, changing = 0;
        for (int i=0;i<both.End.Length;i++)
        {
            // Measure local activity separately from distant text and counters.
            if (Math.Abs(i%w-target.X)>w/16 || Math.Abs(i/w-target.Y)>h/16) continue;
            if (Math.Abs(i%w-effect.X)<32 && Math.Abs(i/w-effect.Y)<20) continue;
            bool mid = both.Mid[i]!=first.Mid[i] && both.Mid[i]!=last.Mid[i];
            bool end = both.End[i]!=first.End[i] && both.End[i]!=last.End[i];
            if (mid && end && both.Mid[i]==both.End[i]) stable++;
            else if (mid || end) changing++;
        }
        return new("mouse","left",aim,new(effect.X,effect.Y),labels.Length == 1 ? labels[0] : null,
            false,effect.Difference,stable,changing);
    }
}

internal sealed partial class CopperScreenGameLongplay
{
    private readonly List<ControlMemory> controlMemory = [];
    internal IReadOnlyList<ControlMemory> KnownControls => controlMemory;

    private void Remember(ControlMemory observation)
    {
        var old = controlMemory.FirstOrDefault(observation.SameControl);
        if (old != null)
        {
            controlMemory.Remove(old);
            observation = observation.Merge(old);
        }
        controlMemory.Add(observation);
        if (controlMemory.Count>ControlMemory.Limit) controlMemory.RemoveAt(0);
    }

    private void RecordControlResult(LongplayTrial trial,LongplayTrialJudgment judgment)
    {
        if (lastSurvey is not { } current || current.Steps!=trial.AnchorSteps ||
            current.Fields!=trial.AnchorFields || judgment.Verdict=="uncertain") return;
        var response = current.Survey.Responses.FirstOrDefault(r =>
            r.Sequence != null && r.Sequence.SequenceEqual(trial.Plan.BeforeContinuation ?? trial.Plan.Actions));
        if (response?.Aim == null || response.JointCounters.Length == 0) return;
        int i = controlMemory.FindIndex(m => m.Matches(response.Aim,response.JointCounters[0]));
        if (i<0) return;
        var prior = controlMemory[i];
        controlMemory[i] = prior with
        {
            Confirmed = Math.Min(10000,prior.Confirmed+(judgment.Verdict=="confirmed"?1:0)),
            Rejected = Math.Min(10000,prior.Rejected+(judgment.Verdict=="failed"?1:0)),
            LastObservation = judgment.Evidence
        };
    }
}
