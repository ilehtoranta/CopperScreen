using CopperPlay;

namespace CopperScreen;

internal sealed record BeamDecision(GameLongplayAction Input,LongplayPoint? Aim,int WaitFields=0);
internal sealed record BeamProof(string Result,string Control)
{
    internal void Verify(LongplayTrial trial,LongplayTrial sham)
    {
        if (trial.Steps[^1].Picture!=Result || sham.Steps[^1].Picture!=Control)
            throw new InvalidDataException("A search branch or its control did not reproduce. The game is unchanged.");
    }
}

internal sealed record BeamOption(string Id,BeamDecision[] Decisions,GameLongplayAction[] Inputs,
    TrialEffect Effect,CounterEffect[] Counters,BeamProof Proof,int[] Row)
{
    public int Fields => Inputs.Sum(a => a.Frames+1);
}

internal sealed record BeamSurvey(int Transitions,int Fields,BeamOption[] Options)
{
    internal BeamOption[] Menu(int anchor,IReadOnlyList<LongplayTrialNote> history,VerifiedAction[] verified)
    {
        // Keep stable IDs as retries remove options. Do not present an existing
        // sequence again just because it has a different observation wait.
        static bool Same(GameLongplayAction[] a,GameLongplayAction[] b) =>
            a.AsSpan(0,TrialVariants.Target(a)+1).SequenceEqual(b.AsSpan(0,TrialVariants.Target(b)+1));
        var available=Options.Where(b => !history.Any(n => n.Anchor==anchor && Same(n.Actions,b.Inputs)) &&
            !verified.Any(v => Same(v.Inputs,b.Inputs))).ToList();
        var menu=new List<BeamOption>();
        while (menu.Count<3 && available.Count>0)
        {
            // Take the strongest option first. Prefer a different setup and
            // depth before spending another slot on timing variations.
            var choice=available.OrderBy(b => menu.Any(m => m.Decisions[0]==b.Decisions[0]))
                .ThenBy(b => menu.Any(m => m.Decisions.Length==b.Decisions.Length)).First();
            menu.Add(choice);
            available.Remove(choice);
        }
        return menu.ToArray();
    }
}

internal sealed partial class CopperScreenGameLongplay
{
    internal bool UseBeamSearch { get; set; }
    internal const int BeamFieldLimit=3200;
    internal const int BeamHorizon=2*LongplayPointer.Interval;
    private (int Steps,int Fields,string Picture,BeamSurvey Survey)? lastBeam;

    private sealed record BranchState(LongplayPoint? Cursor,BeamDecision[] Decisions,
        GameLongplayAction[] Inputs,LongplayMotion[] Motion,double Score);

    // Every edge replays its complete prefix and a matched omission of the last
    // active input. No branch simulation modifies the accepted guest or journal.
    internal BeamSurvey SearchBranches(LongplayPointer? pointer,ControlSurvey survey,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!SupportsTrials || Faulted || !UseMilestones || TrialLimitReached) return new(0,0,[]);
        int anchor=Steps.Count;
        string picture=Digest(_machine);
        if (lastBeam is { } cache && cache.Steps==anchor && cache.Fields==Fields && cache.Picture==picture)
            return cache.Survey;
        using var origin=new ExperimentOrigin(this);
        static ScreenNumber[] Read(int[] pixels) => LongplayNumbers.Read(pixels,Width,Height);
        var before=Read(Picture(_machine,Width,Height));
        var seeds=survey.Responses.OrderByDescending(r => r.Sequence!=null)
            .Select(r => new BeamDecision(r.Input,r.Aim)).Distinct().Take(8).ToList();
        if (seeds.Count==0 && pointer!=null)
            foreach (var point in ControlLocations(pointer,before).Take(8))
                seeds.Add(new(new("mouse","left",5),point));
        if (seeds.Count==0)
            foreach (var control in new[] { "left","right","up","down","fire" })
                seeds.Add(new(new("joystick",control,5),null));
        var candidates=new List<(double Score,BeamOption Option)>();
        int serial=0;

        IEnumerable<BeamDecision> Proposals(BranchState parent)
        {
            if (parent.Decisions.Length==0)
            {
                foreach (var seed in seeds) yield return seed;
                yield break;
            }
            // Remeasure motion after each speculative action. Try a second
            // sampling instant if only a single track survives.
            bool retargeted=false;
            if (pointer!=null && parent.Cursor is { } cursor)
            {
                foreach (int delay in new[] { 0,LongplayPointer.Interval })
                foreach (var motion in parent.Motion)
                {
                    var aim=PredictPress(cursor,motion,delay);
                    if (aim.X>=0 && aim.Y>=0 && aim.X<pointer.Width && aim.Y<pointer.Height)
                    {
                        // After an interaction keep room for a different control.
                        if (parent.Decisions.Length>1 && retargeted) continue;
                        retargeted=true;
                        yield return new(new("mouse","left",5),aim,delay);
                    }
                }
            }
            // Static controls and non-pointer games can require a second
            // button even when the first had no visible effect by itself.
            int previous=seeds.IndexOf(parent.Decisions[^1]);
            if (previous<0) previous=seeds.IndexOf(parent.Decisions[0]);
            for (int i=1;i<=seeds.Count;i++)
                yield return seeds[(previous+i)%seeds.Count];
        }

        IEnumerable<(BeamDecision Decision,GameLongplayAction[] Inputs)> Actions(BranchState parent)
        {
            int remaining=parent.Decisions.Length==0 ? 8 : 2;
            foreach (var step in Proposals(parent).Distinct())
            {
                if (step.Aim!=null && parent.Cursor==null) continue;
                GameLongplayAction[] travel=step.Aim==null ? [] : Travel(parent.Cursor!,step.Aim);
                GameLongplayAction[] wait=step.WaitFields==0 ? [] : [new("wait","",step.WaitFields-1)];
                GameLongplayAction[] inputs=[..parent.Inputs,..wait,..travel,step.Input];
                int length=inputs.Sum(a => a.Frames+1)+BeamHorizon;
                if (!LongplayTrialPlan.ValidActions(inputs,true) || inputs.Any(a=>!a.Supported(IsCd32)) || anchor+inputs.Length>MaxSteps ||
                    Fields+length>MaxFields || origin.Fields+2*length>BeamFieldLimit) continue;
                yield return (step,inputs);
                if (--remaining==0) break;
            }
        }

        BranchState Advance(BranchState parent,(BeamDecision Decision,GameLongplayAction[] Inputs) edge,
            CancellationToken cancel)
        {
            var (step,inputs)=edge;
            BeamDecision[] decisions=[..parent.Decisions,step];
            bool endpoint=decisions.Length>=2;
            var actual=origin.Simulate(inputs,BeamHorizon,cancel,endpoint,out var result);
            var baseline=origin.Simulate(TrialVariants.Control(inputs),BeamHorizon,cancel,endpoint,out var control);
            var effect=TrialEffect.Compare(actual.Now,baseline.Now,actual.Mid,baseline.Mid,actual.End,baseline.End);
            CounterEffect[] counters=effect.Delayed==0 ? [] : LongplayCounters.Compare(before,
                Read(actual.Mid),Read(actual.End),Read(baseline.Mid),Read(baseline.End));

            // Rank information for the planner, never game progress. Neutral
            // setups remain eligible for expansion even when this score is zero.
            double score=effect.Interest+Math.Min(3,counters.Length);
            if (endpoint && effect.Delayed>0)
            {
                var proof=new BeamProof(result,control);
                int similar=candidates.FindIndex(c => c.Option.Effect.Similar(effect) &&
                    c.Option.Counters.SequenceEqual(counters) && c.Option.Decisions.Length==decisions.Length);
                if (similar<0 || score>candidates[similar].Score)
                {
                    if (similar>=0) candidates.RemoveAt(similar);
                    var option=new BeamOption($"B{anchor}-{++serial}",decisions,inputs,effect,counters,proof,
                        ExperimentRow(actual.Now,actual.End,baseline.End));
                    candidates.Add((score,option));
                }
            }
            LongplayMotion[] motion=[];
            if (pointer!=null && decisions.Length<3)
            {
                LongplayPoint Scale(LongplayPoint p) => new((int)Math.Round(p.X*(double)pointer.Width/Width),
                    (int)Math.Round(p.Y*(double)pointer.Height/Height));
                motion=LongplayPointer.FindMotion(Width,Height,actual.Now,actual.Mid,actual.End)
                    .Select(m => new LongplayMotion(Scale(m.At12),Scale(m.DriftPer12))).ToArray();
            }
            return new(step.Aim ?? parent.Cursor,decisions,inputs,motion,score);
        }

        var search=BeamSearch.Run<BranchState,(BeamDecision,GameLongplayAction[])>(
            new(pointer?.Cursor,[],[],[],0),Actions,Advance,b => new(b.Score),
            new(MaxDepth:3,BeamWidth:4,MaxSimulations:24),cancellationToken:token);
        var ranked=candidates.OrderByDescending(c => c.Score).Select(c => c.Option).ToArray();
        var options=ranked.DistinctBy(b => (b.Decisions[0],b.Decisions.Length))
            .Concat(ranked).DistinctBy(b => b.Id).Take(8).ToArray();
        var report=new BeamSurvey(search.Simulations,origin.Fields,options);
        lastBeam=(anchor,Fields,picture,report);
        return report;
    }
}
