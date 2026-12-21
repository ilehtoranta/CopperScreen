namespace CopperScreen;

internal sealed record LongplayMilestone(string Goal, string Proof)
{
    internal const int MaxText = 180;
    internal bool IsValid() => Goal != null && Proof != null &&
        CopperScreenGameLongplay.ValidText(Goal, MaxText) && CopperScreenGameLongplay.ValidText(Proof, MaxText);
}

internal sealed record LongplayMilestoneTrack(LongplayMilestone? Active, int PartialAdvances, LongplayMilestone[] Completed)
{
    internal const int MaxPartialAdvances = 3;
    internal const int MaxCompleted = 6;
    internal static readonly LongplayMilestoneTrack Empty = new(null, 0, []);

    internal bool IsValid() => PartialAdvances is >= 0 and <= MaxPartialAdvances &&
        (Active == null ? PartialAdvances == 0 : Active.IsValid()) &&
        Completed is { Length: <= MaxCompleted } &&
        Completed.All(m => m != null && m.IsValid()) &&
        Completed.Distinct().Count() == Completed.Length &&
        (Active == null || !Completed.Contains(Active));
}

internal sealed partial class CopperScreenGameLongplay
{
    internal bool UseMilestones { get; set; }
    internal LongplayMilestoneTrack Milestones { get; private set; } = LongplayMilestoneTrack.Empty;

    private void ValidateMilestone(LongplayMilestone? milestone)
    {
        if (milestone == null)
        {
            if (UseMilestones) throw new InvalidDataException("A verified milestone is required for this mode.");
            return;
        }
        if (!UseMilestones || !milestone.IsValid() ||
            Milestones.Active != null && Milestones.Active != milestone || Milestones.Completed.Contains(milestone))
            throw new InvalidDataException("A trial must keep its current milestone until verified.");
    }

    private LongplayMilestoneTrack TrackMilestone(LongplayMilestone? milestone, LongplayTrialJudgment judgment)
    {
        ValidateMilestone(milestone);
        if (milestone == null)
        {
            if (judgment.MilestoneReached) throw new InvalidDataException("There is no active milestone to complete.");
            return Milestones;
        }
        if (judgment.MilestoneReached && judgment.Verdict != "confirmed")
            throw new InvalidDataException("An unconfirmed trial cannot complete a milestone.");
        // A contradicted first proposal must not lock retries to its route.
        if (judgment.SpatialVeto && judgment.Verdict=="uncertain" && Milestones.Active==null)
            return Milestones;
        if (judgment.MilestoneReached)
            return new(null, 0, Milestones.Completed.Append(milestone).TakeLast(LongplayMilestoneTrack.MaxCompleted).ToArray());
        var advances = Milestones.PartialAdvances + (judgment.Verdict == "confirmed" ? 1 : 0);
        if (advances > LongplayMilestoneTrack.MaxPartialAdvances)
            throw new InvalidDataException("The current milestone needs completion evidence before more inputs can be kept.");
        return new(milestone, advances, Milestones.Completed);
    }
}
