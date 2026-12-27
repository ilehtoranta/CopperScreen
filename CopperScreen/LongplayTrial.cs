using CopperMod.Amiga.Lightweight;

namespace CopperScreen;

internal sealed record LongplayTrialPlan(string Status, string Expected, GameLongplayAction[] Actions, LongplayMilestone? Milestone = null)
{
    internal const int MaxActions = 4;
    internal string? SelectedSequence { get; init; }
    internal BeamProof? BeamProof { get; init; }
    internal SpatialGoal? Spatial { get; init; }
    internal SceneRoute? Route { get; init; }
    internal GameLongplayAction[]? BeforeContinuation { get; init; }
    internal const int MaxFields = 650;
    internal const int MaxMilestoneActions = 8;
    internal const int MaxMilestoneFields = 1400;
    internal const int MaxExpected = 180;

    internal static bool ValidActions(GameLongplayAction[]? actions, bool milestone = false) =>
        actions is { Length: > 0 } && actions.Length <= (milestone ? MaxMilestoneActions : MaxActions) &&
        actions.All(a => a != null && GameLongplayAction.Valid(a)) &&
        actions.Sum(a => a.Frames + 1) <= (milestone ? MaxMilestoneFields : MaxFields);

    internal bool IsValid() => Status == "probe"
        ? ValidActions(Actions, Milestone != null) && CopperScreenGameLongplay.ValidText(Expected, MaxExpected) &&
            (Milestone == null || Milestone.IsValid())
        : Status is "help" or "goal" or "verify" && Actions.Length == 0 && Expected.Length == 0 && Milestone == null;
}

internal sealed record LongplayTrialNote(int Anchor, GameLongplayAction[] Actions, string Expected, string Verdict, string Evidence,
    bool Strategic = false, bool NoClickEffect = false, SpatialGoal? Spatial = null)
{
    internal const int MaxNotes = 12;
    internal const int MaxEvidence = 240;
    internal const int MaxAtAnchor = 4;

    internal static bool ValidAll(LongplayTrialNote[]? notes, int steps) =>
        notes == null || notes.Length <= MaxNotes &&
        notes.All(n => n != null && n.Anchor >= 0 && n.Anchor <= steps &&
            LongplayTrialPlan.ValidActions(n.Actions, n.Strategic) &&
            (n.Spatial == null || n.Strategic && n.Spatial.Valid()) &&
            n.Expected != null && CopperScreenGameLongplay.ValidText(n.Expected, LongplayTrialPlan.MaxExpected) &&
            n.Verdict is "confirmed" or "failed" or "uncertain" &&
            (!n.NoClickEffect || n.Verdict == "failed") &&
            n.Evidence != null && CopperScreenGameLongplay.ValidText(n.Evidence, MaxEvidence)) &&
        notes.GroupBy(n => n.Anchor).All(g => g.Count() <= MaxAtAnchor);
}

internal sealed record LongplayTrialJudgment(string Verdict, string Evidence, bool MilestoneReached = false, bool NoClickEffect = false,
    int ExtraFields = 0, bool SpatialVeto = false);
internal sealed record LongplayTrialOutcome(string Status, string Evidence, string? SelectedSequence = null);

internal sealed partial class CopperScreenGameLongplay
{
    private readonly List<LongplayTrialNote> _trialMemory = [];
    private byte[]? _lastRejectedPicture;
    private byte[]? _missedAim;
    internal byte[]? MissedAim => _lastRejectedAnchor == Steps.Count ? _missedAim : null;
    private int _lastRejectedAnchor = -1;
    internal byte[]? LastRejectedPicture => _lastRejectedAnchor == Steps.Count ? _lastRejectedPicture : null;
    internal IReadOnlyList<LongplayTrialNote> TrialMemory => _trialMemory;
    internal bool SupportsTrials => !_machine.LongplayHasPrivateMedia;
    internal string? AbandonedBranch { get; set; }
    internal IReadOnlyList<GameLongplayJournal> PriorBranches { get; set; } = [];

    // Keep alternative outcomes separate from notes about the current guest.
    // A changed input can make a previous result useful but no longer true.
    internal static IEnumerable<(string Effect, string Setback)> StalledAlternatives(
        IReadOnlyList<GameLongplayStep> steps, IEnumerable<GameLongplayJournal> branches)
    {
        var seen = new HashSet<string>();
        foreach (var branch in branches)
        {
            if (branch.TrialMemory is not { } notes || Math.Abs(branch.Steps.Length - steps.Count) > 48 ||
                notes.Count(n => n.Anchor == branch.Steps.Length) < LongplayTrialNote.MaxAtAnchor) continue;
            int shared = 0;
            while (shared < steps.Count && shared < branch.Steps.Length && steps[shared] == branch.Steps[shared]) shared++;
            if (shared == 0 || Math.Max(steps.Count, branch.Steps.Length) - shared > 64) continue;
            var change = notes.LastOrDefault(n => n.Verdict == "confirmed" && n.Anchor + n.Actions.Length > shared);
            var failure = notes.LastOrDefault(n => n.Anchor == branch.Steps.Length && !n.NoClickEffect && n.Verdict != "confirmed");
            if (change == null || failure == null || !seen.Add(change.Evidence)) continue;
            yield return (change.Evidence, failure.Evidence);
            if (seen.Count == 4) yield break;
        }
    }

    // Repeated stalls just beyond the same prefix can reflect a much earlier
    // commitment. Prefer a verified checkpoint before the shared interaction,
    // skipping intervening waits and pointer travel.
    internal static int? SharedStallPivot(GameLongplayStep[] steps, IReadOnlyList<GameLongplayJournal> history)
    {
        var stalls = history.Take(10).Where(j => j.TrialMemory?.Count(n => n.Anchor == j.Steps.Length)
            >= LongplayTrialNote.MaxAtAnchor).Take(8).ToArray();
        if (stalls.Length < 8) return null;
        int common = 0;
        while (common < steps.Length && stalls.All(j => common < j.Steps.Length && steps[common] == j.Steps[common]))
            common++;
        if (common == 0 || stalls.Any(j => j.Steps.Length - common > 32) || steps.Length - common > 32) return null;
        var boundaries = ReplayDecisions(steps, history).Select(n => n.Anchor)
            .Concat(history.Where(j => j.Steps.Length < common && steps.AsSpan(0, j.Steps.Length).SequenceEqual(j.Steps))
                .Select(j => j.Steps.Length)).Distinct().OrderDescending();
        int end = common;
        int interactions = 0;
        foreach (int start in boundaries)
        {
            if (start >= end) continue;
            if (start == 0 || steps.Length - start > 64) break;
            if (steps[start..end].Any(s => s.Action.Kind != "wait" && s.Action.Control != "move") &&
                ++interactions == 2) return start;
            end = start;
        }
        return null;
    }

    // Recent failures can evict an earlier decision from the bounded trial log.
    // Recover it only if the entire decision is still on the current replay.
    internal static IEnumerable<LongplayTrialNote> ReplayDecisions(GameLongplayStep[] steps,
        IEnumerable<GameLongplayJournal> history) =>
        history.SelectMany(j => (j.TrialMemory ?? []).Where(n =>
        {
            int end = n.Anchor + n.Actions.Length;
            return n.Verdict == "confirmed" && end <= steps.Length && end <= j.Steps.Length &&
                steps.AsSpan(0, end).SequenceEqual(j.Steps.AsSpan(0, end)) &&
                n.Actions.SequenceEqual(steps.Skip(n.Anchor).Take(n.Actions.Length).Select(s => s.Action));
        })).DistinctBy(n => n.Anchor).OrderByDescending(n => n.Anchor);

    internal static LongplayTrialNote[] RecallDecisions(IReadOnlyList<GameLongplayStep> steps,
        IReadOnlyList<GameLongplayJournal> branches)
    {
        var matches = new List<LongplayTrialNote>();
        foreach (var branch in branches)
        {
            if (branch.Steps.Length <= steps.Count || !steps.SequenceEqual(branch.Steps.Take(steps.Count))) continue;
            var decision = branch.TrialMemory?.LastOrDefault(n => n.Anchor == steps.Count && n.Verdict == "confirmed");
            if (decision == null || matches.Any(n => n.Actions.SequenceEqual(decision.Actions))) continue;
            matches.Add(decision);
            if (matches.Count == 3) break;
        }
        return matches.ToArray();
    }
    internal bool TrialLimitReached => _trialMemory.Count(n => n.Anchor == Steps.Count) >= LongplayTrialNote.MaxAtAnchor;

    internal bool PreviouslyTried(LongplayTrialPlan plan) =>
        _trialMemory.Any(n => n.Anchor == Steps.Count && n.Actions.SequenceEqual(plan.Actions));

    internal static byte[]? PreviewContinuation(LongplayTrial trial, CancellationToken token)
    {
        if (trial.Plan.Milestone == null || trial.EndFields + 60 > MaxFields) return null;
        token.ThrowIfCancellationRequested();
        using var state = new MemoryStream();
        trial.Candidate.SaveLongplayState(state);
        if (state.Length > MaxOriginBytes) return null;
        state.Position = 0;
        using var future = trial.Candidate.CreateStateCandidate(state);
        for (int i = 0; i < 60; i++)
        {
            token.ThrowIfCancellationRequested();
            future.ExecuteFrame();
            if (future.UnsupportedActiveFeature != null) return null;
        }
        return Preview(future);
    }

    // Explicit player intervention only. A new hint must not cost a field of
    // guest time, undo an accepted move, release a milestone or refund calls.
    internal void ClearStalledProbes()
    {
        if (!TrialLimitReached || Faulted) throw new InvalidOperationException("There is no stalled trial to clear.");
        _trialMemory.RemoveAll(n => n.Anchor == Steps.Count && n.Verdict != "confirmed");
        _lastRejectedPicture = null;
        _lastRejectedAnchor = -1;
    }

    internal LongplayTrial BeginTrial(LongplayTrialPlan plan, CancellationToken token, bool comparisonOnly = false)
    {
        if (!SupportsTrials) throw new NotSupportedException("Verified trials do not yet support hardfile or shared-directory media.");
        if (Faulted || !plan.IsValid() || plan.Status != "probe" || TrialLimitReached || !comparisonOnly && PreviouslyTried(plan) ||
            Steps.Count + plan.Actions.Length > MaxSteps || Fields + plan.Actions.Sum(a => a.Frames + 1) > MaxFields)
            throw new InvalidOperationException("The trial repeats an input or exceeds the run limits.");
        ValidateMilestone(plan.Milestone);
        token.ThrowIfCancellationRequested();
        using var state = new MemoryStream();
        _machine.SaveLongplayState(state);
        if (state.Length > MaxOriginBytes) throw new InvalidDataException("The trial state exceeds the private memory limit.");
        state.Position = 0;
        var candidate = _machine.CreateStateCandidate(state);
        try
        {
            var before = Preview(_machine);
            var expectedOrigin = Digest(_machine);
            if (Digest(candidate) != expectedOrigin) throw new InvalidDataException("The trial start did not match.");
            // The candidate owns only cloned guest state. Sample motion within
            // the planned wait so the evidence never advances the accepted game.
            var steps = new List<GameLongplayStep>(plan.Actions.Length);
            int fields = Fields;
            byte[] beforeLast = before;
            byte[]? preceding = null;
            byte[]? aim = null;
            int click = comparisonOnly ? -1 : CopperScreenAiStartup.FinalClick(plan.Actions);
            int sampleAt = !comparisonOnly && plan.Milestone != null && plan.Actions[^1] is { Kind: "wait", Frames: >= 48 }
                ? Fields + plan.Actions.Sum(a => a.Frames + 1) - LongplayTrial.MotionFields : -1;
            foreach (var action in plan.Actions)
            {
                if (steps.Count == click && click > 0) aim = Preview(candidate);
                if (steps.Count == plan.Actions.Length - 1 && steps.Count > 0) beforeLast = Preview(candidate);
                GameLongplayAction.Apply(candidate, action, () =>
                {
                    token.ThrowIfCancellationRequested();
                    Step(candidate);
                    fields++;
                    if (fields == sampleAt) preceding = Preview(candidate);
                });
                steps.Add(new(action, Digest(candidate)));
            }
            return new(this, candidate, plan, Fields, Steps.Count, expectedOrigin, fields, steps.ToArray(), before, Preview(candidate), beforeLast, preceding, comparisonOnly) { Aim = aim };
        }
        catch { candidate.Dispose(); throw; }
    }

    internal void ResolveTrial(LongplayTrial trial, LongplayTrialJudgment judgment, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (trial.Owner != this || !trial.IsOpen || trial.ComparisonOnly || trial.AnchorSteps != Steps.Count || trial.AnchorFields != Fields ||
            trial.AnchorPicture != Digest(_machine) || TrialLimitReached || PreviouslyTried(trial.Plan))
            throw new InvalidOperationException("The trial no longer matches the current anchor.");
        if (judgment.Verdict is not ("failed" or "uncertain" or "confirmed") ||
            judgment.NoClickEffect && judgment.Verdict != "failed" ||
            !ValidText(judgment.Evidence, LongplayTrialNote.MaxEvidence))
            throw new InvalidDataException("The trial verdict has no usable observation.");
        if (judgment.Verdict == "confirmed" && !trial.VisibleChange)
            throw new InvalidDataException("An unchanged picture cannot verify a trial.");

        var milestones = TrackMilestone(trial.Plan.Milestone, judgment);
        RecordControlResult(trial,judgment);
        _trialMemory.Add(new(Steps.Count, trial.Plan.Actions, trial.Plan.Expected, judgment.Verdict, judgment.Evidence,
            trial.Plan.Milestone != null, judgment.NoClickEffect,trial.Plan.Spatial));
        if (UseBeamSearch && UseMilestones && judgment.Verdict!="confirmed" && milestones.PartialAdvances==0 &&
            StrategyReview.Matches(CopperPlay.Exploration.Stalled(
                StrategyReview.Attempts(Steps.Count,_trialMemory),StrategyReview.Radius),trial.Plan.Spatial))
            milestones=milestones with { Active=null };
        Milestones = milestones;
        // A cursor animation or a small incidental change can defeat the
        // byte comparison even when the checker sees no useful effect.
        _missedAim = judgment.Verdict == "failed" ? trial.Aim : null;
        if (_trialMemory.Count > LongplayTrialNote.MaxNotes) _trialMemory.RemoveAt(0);
        if (judgment.Verdict == "confirmed")
        {
            lastBeam = null;
            _lastRejectedPicture = null;
            _lastRejectedAnchor = -1;
            var previous = _machine;
            _machine = trial.TakeMachine();
            _steps.AddRange(trial.Steps);
            Fields = trial.EndFields;
            _beforeMove = trial.BeforeLast;
            previous.Dispose();
        }
        else
        {
            _videoAttempts = _videoAttempts.Reject(trial.EndFields - trial.AnchorFields);
            _lastRejectedPicture = trial.VisibleChange ? trial.After : null;
            _lastRejectedAnchor = Steps.Count;
            trial.Dispose();
        }
    }
}

internal sealed class LongplayTrial(CopperScreenGameLongplay owner, LightweightA500Machine candidate,
    LongplayTrialPlan plan, int anchorFields, int anchorSteps, string anchorPicture, int endFields,
    GameLongplayStep[] steps, byte[] before, byte[] after, byte[] beforeLast, byte[]? preceding, bool comparisonOnly) : IDisposable
{
    internal byte[]? Aim { get; init; }
    internal const int MotionFields = 24;
    internal byte[]? Preceding { get; } = preceding;
    private LightweightA500Machine? _candidate = candidate;
    internal CopperScreenGameLongplay Owner { get; } = owner;
    internal LongplayTrialPlan Plan { get; } = plan;
    internal int AnchorFields { get; } = anchorFields;
    internal int AnchorSteps { get; } = anchorSteps;
    internal string AnchorPicture { get; } = anchorPicture;
    internal int EndFields { get; } = endFields;
    internal GameLongplayStep[] Steps { get; } = steps;
    internal byte[] Before { get; } = before;
    internal byte[] After { get; } = after;
    internal byte[] BeforeLast { get; } = beforeLast;
    internal bool ComparisonOnly { get; } = comparisonOnly;
    internal bool VisibleChange => !Before.AsSpan().SequenceEqual(After);
    internal bool IsOpen => _candidate != null;
    internal LightweightA500Machine Candidate => _candidate ?? throw new ObjectDisposedException(nameof(LongplayTrial));
    internal LightweightA500Machine TakeMachine() =>
        Interlocked.Exchange(ref _candidate, null) ?? throw new InvalidOperationException("The trial has already ended.");
    public void Dispose() => Interlocked.Exchange(ref _candidate, null)?.Dispose();
}
