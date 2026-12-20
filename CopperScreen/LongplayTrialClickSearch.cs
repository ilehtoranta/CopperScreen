namespace CopperScreen;

internal sealed partial class CopperScreenAiStartup
{
    // One small time/aim sweep after two failed model proposals. Compare each click
    // with an otherwise identical non-click branch before spending a verifier call.
    private async Task<LongplayTrialOutcome?> TryMatchedClickSearchAsync(string key, CopperScreenGameLongplay game,
        CancellationToken token)
    {
        var sameAnchor = game.TrialMemory.Where(n => n.Anchor == game.Steps.Count).ToArray();
        if (sameAnchor.Length != 2 || !game.Budget.CanRequest || game.UseMilestones && game.Milestones.Active == null) return null;
        var seed = sameAnchor.FirstOrDefault(n => n.Actions is
            [{ Kind: "mouse", Control: "left" }, { Kind: "wait" }]);
        if (seed is null) return null;

        LongplayTrial? nullResult = null;
        try
        {
            foreach (var variant in MatchedClickVariants(seed))
            {
                var plan = variant with { Milestone = game.UseMilestones ? game.Milestones.Active : null };
                token.ThrowIfCancellationRequested();
                if (game.PreviouslyTried(plan) || game.Steps.Count + plan.Actions.Length > CopperScreenGameLongplay.MaxSteps ||
                    game.Fields + plan.Actions.Sum(a => a.Frames + 1) > CopperScreenGameLongplay.MaxFields) continue;
                LongplayTrial? trial = game.BeginTrial(plan, token);
                try
                {
                    if (trial.VisibleChange)
                    {
                        var comparison = plan.Actions.ToArray();
                        comparison[1] = new("wait", "", comparison[1].Frames);
                        using var sham = game.BeginTrial(plan with { Actions = comparison }, token, comparisonOnly: true);
                        if (!trial.After.AsSpan().SequenceEqual(sham.After))
                        {
                            var judgment = await JudgeTrialAsync(key, game, trial, token, sham.After).ConfigureAwait(false);
                            game.ResolveTrial(trial, judgment, token);
                            return new(judgment.Verdict == "confirmed" ? "accepted" : "retry", judgment.Evidence);
                        }
                    }
                    nullResult ??= trial;
                    if (nullResult == trial) trial = null;
                }
                finally { trial?.Dispose(); }
            }

            if (nullResult != null)
            {
                var judgment = new LongplayTrialJudgment("failed", "A bounded timing and aim sweep found no visible effect beyond the matched non-click branches.");
                game.ResolveTrial(nullResult, judgment, token);
                return new("retry", judgment.Evidence);
            }
            return null;
        }
        finally { nullResult?.Dispose(); }
    }

    internal static IEnumerable<LongplayTrialPlan> MatchedClickVariants(LongplayTrialNote seed)
    {
        var click = seed.Actions[0];
        int settle = Math.Clamp(seed.Actions[1].Frames, 30, 120);
        // Same offsets and timing in every game. The seed comes from the planner,
        // not from a game-specific target or walkthrough.
        foreach (int delay in new[] { 18, 30 })
        foreach (var (dx, dy) in new (int, int)[] { (0, 0), (0, -2), (0, 2), (-2, 0), (2, 0) })
        {
            int x = Math.Clamp(click.X + dx, -100, 100), y = Math.Clamp(click.Y + dy, -100, 100);
            yield return new("probe", seed.Expected,
            [
                new("mouse", "move", delay - 1, x, y),
                new("mouse", "left", Math.Max(4, click.Frames)),
                new("wait", "", settle)
            ]);
        }
    }
}
