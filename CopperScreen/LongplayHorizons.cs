namespace CopperScreen;

internal sealed record TrialHorizon(int ExtraFields, LongplayTrialPlan Plan, byte[] Actual, byte[] Control,
    string Picture, string ControlPicture, SpatialChanges? Changes = null)
{
    internal bool DistinctFrom(byte[] before) =>
        !Actual.AsSpan().SequenceEqual(Control) && !Actual.AsSpan().SequenceEqual(before);
}

internal sealed partial class CopperScreenGameLongplay
{
    internal static LongplayTrialPlan? ExtendTrial(LongplayTrialPlan plan,int extra,int steps,int fields)
    {
        if (extra is < 2 or > 360 || plan.Milestone == null || !plan.IsValid() ||
            TrialVariants.Target(plan.Actions) < 0) return null;
        var actions = plan.Actions;
        if (steps+actions.Length < MaxSteps && actions.Length < LongplayTrialPlan.MaxMilestoneActions)
            actions = [..actions,new("wait","",extra-1)]; // release counts as a field
        else if (actions[^1].Kind == "wait")
            actions = [..actions[..^1],actions[^1] with { Frames=actions[^1].Frames+extra }];
        else return null;
        var extended = plan with { Actions=actions, BeforeContinuation=plan.Actions };
        return extended.IsValid() && steps+actions.Length <= MaxSteps &&
            fields+actions.Sum(a => a.Frames+1) <= MaxFields ? extended : null;
    }

    internal TrialHorizon[] Horizons(LongplayTrial trial,LongplayTrial sham,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (trial.Owner!=this || sham.Owner!=this || trial.ComparisonOnly || !sham.ComparisonOnly ||
            trial.AnchorSteps!=Steps.Count || trial.AnchorFields!=Fields || trial.AnchorPicture!=sham.AnchorPicture ||
            trial.EndFields!=sham.EndFields || TrialVariants.Target(trial.Plan.Actions)<0 ||
            !TrialVariants.Control(trial.Plan.Actions).SequenceEqual(sham.Plan.Actions))
            throw new InvalidOperationException("The trial and control must share setup, origin and timing.");
        var goal = trial.Plan.Spatial is { Mode: "approach" or "avoid" } spatial ? spatial : null;
        var before = goal == null ? null : Picture(_machine,Width,Height);
        SpatialChanges? Compare(int[]? actualPixels,int[]? controlPixels) =>
            goal == null ? null : SpatialChanges.Measure(goal,before!,actualPixels!,controlPixels!);
        List<TrialHorizon> pairs = [new(0,trial.Plan,trial.After,sham.After,
            trial.Steps[^1].Picture,sham.Steps[^1].Picture,
            goal == null ? null : Compare(Picture(trial.Candidate,Width,Height),Picture(sham.Candidate,Width,Height)))];
        var candidates = new[] { 60,180,360 }.Select(extra =>
            (extra, plan: ExtendTrial(trial.Plan,extra,Steps.Count,Fields)))
            .Where(item => item.plan != null && !PreviouslyTried(item.plan)).ToArray();
        if (candidates.Length==0) return pairs.ToArray();

        // Walk each disposable continuation once. The original candidates
        // remain available if the checker selects the immediate endpoint.
        List<(byte[] Image,string Digest,int[]? Pixels)> Sample(LongplayTrial source)
        {
            using var state = new MemoryStream();
            source.Candidate.SaveLongplayState(state);
            if (state.Length>MaxOriginBytes) return [];
            state.Position=0;
            using var branch=source.Candidate.CreateStateCandidate(state);
            if (Digest(branch)!=source.Steps[^1].Picture)
                throw new InvalidDataException("Continuation origin mismatch.");
            var samples = new List<(byte[],string,int[]?)>();
            int elapsed=0;
            foreach (var (extra,_) in candidates)
            {
                while (elapsed<extra)
                {
                    token.ThrowIfCancellationRequested();
                    branch.ExecuteFrame();
                    if (branch.UnsupportedActiveFeature!=null) return samples;
                    elapsed++;
                }
                var image = Preview(branch);
                if (image.Length>LongplayContext.MaxImageBytes) break;
                samples.Add((image,Digest(branch),goal == null ? null : Picture(branch,Width,Height)));
            }
            return samples;
        }
        var actual = Sample(trial);
        var control = Sample(sham);
        for (int i=0;i<Math.Min(actual.Count,control.Count);i++)
            pairs.Add(new(candidates[i].extra,candidates[i].plan!,actual[i].Image,control[i].Image,
                actual[i].Digest,control[i].Digest,Compare(actual[i].Pixels,control[i].Pixels)));
        return pairs.ToArray();
    }

    internal LongplayTrial ReplayHorizon(TrialHorizon horizon,CancellationToken token)
    {
        var replay = BeginTrial(horizon.Plan,token);
        if (replay.Steps[^1].Picture==horizon.Picture && replay.After.AsSpan().SequenceEqual(horizon.Actual))
            return replay;
        replay.Dispose();
        throw new InvalidDataException("The selected continuation did not reproduce the checked picture.");
    }
}
