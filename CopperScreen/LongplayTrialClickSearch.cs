namespace CopperScreen;

internal sealed partial class CopperScreenAiStartup
{
    // Keep tool selection, positioning, button duration, release and follow-through
    // identical. Remove only the final press, even if it includes a relative move.
    internal static LongplayTrialPlan? WithoutFinalClick(LongplayTrialPlan plan)
    {
        int index = FinalClick(plan.Actions);
        if (index < 0) return null;
        var actions = plan.Actions.ToArray();
        actions[index] = actions[index] with { Control = "move" };
        return plan with { Actions = actions };
    }

    internal static int FinalClick(GameLongplayAction[] actions)
    {
        int i = actions.Length - 1;
        while (i >= 0 && actions[i].Kind == "wait") i--;
        // A single withdrawal after a press can uncover the target or stop
        // edge scrolling. Keep it in both branches of the comparison.
        if (i >= 0 && actions[i] is { Kind: "mouse", Control: "move" })
        {
            i--;
            while (i >= 0 && actions[i].Kind == "wait") i--;
        }
        return i >= 0 && actions[i] is { Kind: "mouse", Control: "left" } ? i : -1;
    }

    // One bounded time/aim sweep after two failed proposals at this anchor.
    private async Task<LongplayTrialOutcome?> TryMatchedClickSearchAsync(string key, CopperScreenGameLongplay game,
        CancellationToken token)
    {
        var sameAnchor = game.TrialMemory.Where(n => n.Anchor == game.Steps.Count).ToArray();
        if (sameAnchor.Length != 2 || !game.Budget.CanRequest || game.UseMilestones && game.Milestones.Active == null) return null;
        var seed = sameAnchor.LastOrDefault(n => n.Strategic == game.UseMilestones &&
            (n.NoClickEffect || n.Actions is [{ Kind: "mouse", Control: "left" }, { Kind: "wait" }]) &&
            FinalClick(n.Actions) >= 0);
        if (seed is null) return null;

        int remaining = 2400; // Combined cost of both sides, independent of the run's accepted field count.
        LongplayTrial? nullResult = null;
        try
        {
            foreach (var variant in MatchedClickVariants(seed))
            {
                var plan = variant with { Milestone = game.UseMilestones ? game.Milestones.Active : null, Spatial=seed.Spatial };
                token.ThrowIfCancellationRequested();
                int fields = plan.Actions.Sum(a => a.Frames + 1);
                if (!plan.IsValid() || game.PreviouslyTried(plan) || game.Steps.Count + plan.Actions.Length > CopperScreenGameLongplay.MaxSteps ||
                    game.Fields + fields > CopperScreenGameLongplay.MaxFields || 2 * fields > remaining) continue;
                remaining -= 2 * fields;
                LongplayTrial? trial = game.BeginTrial(plan, token);
                try
                {
                    if (trial.VisibleChange)
                    {
                        using var sham = game.BeginTrial(WithoutFinalClick(plan)!, token, comparisonOnly: true);
                        if (!trial.After.AsSpan().SequenceEqual(sham.After))
                        {
                            if (plan.Milestone != null)
                                return await EvaluateMatchedAsync(key,game,trial,sham,token).ConfigureAwait(false);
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
                var judgment = new LongplayTrialJudgment("failed", "A bounded timing and aim sweep found no visible effect beyond the matched non-click branches.", NoClickEffect: true);
                game.ResolveTrial(nullResult, judgment, token);
                return new("retry", judgment.Evidence);
            }
            return null;
        }
        finally { nullResult?.Dispose(); }
    }

    internal static IEnumerable<LongplayTrialPlan> MatchedClickVariants(LongplayTrialNote seed)
    {
        int index = FinalClick(seed.Actions);
        if (index < 0) yield break;
        var click = seed.Actions[index];
        int aimIndex = index - 1;
        while (aimIndex >= 0 && seed.Actions[aimIndex].Kind == "wait") aimIndex--;
        if (aimIndex >= 0 && seed.Actions[aimIndex] is { Kind: "mouse", Control: "move" } aim)
        {
            // A wait at a scrolling edge moves the target out from under the pointer.
            // Try the same press time with the delay before aiming, and an earlier
            // press with no intervening wait. Both preserve the setup and follow-through.
            bool waited = aimIndex + 1 < index;
            int timing = waited ? index - 1 : aimIndex - 1;
            bool longWait = timing >= 0 && seed.Actions[timing] is { Kind: "wait", Frames: >= 60 };
            if (longWait)
            {
                // Long follow-through can leave room for only one or two matched
                // pairs. Vary the actual wait before trying small aim corrections.
                var wait = seed.Actions[timing];
                int shift = Math.Min(30, wait.Frames / 5);
                foreach (int change in new[] { -shift, shift })
                {
                    var timed = seed.Actions.ToArray();
                    timed[timing] = wait with { Frames = wait.Frames + change };
                    if (LongplayTrialPlan.ValidActions(timed, seed.Strategic))
                        yield return new("probe", seed.Expected, timed);
                }
            }
            else if (waited)
            {
                var delayedAim = seed.Actions.ToArray();
                Array.Copy(delayedAim, aimIndex + 1, delayedAim, aimIndex, index - aimIndex - 1);
                delayedAim[index - 1] = aim;
                yield return new("probe", seed.Expected, delayedAim);
                yield return new("probe", seed.Expected,
                    [..seed.Actions[..(aimIndex + 1)], ..seed.Actions[index..]]);
            }
            // Adjust the last aim in place so even a full eight-action batch fits.
            foreach (var (dx, dy, delay) in new (int, int, int)[]
                { (-4, 0, 0), (4, 0, 0), (0, -4, 0), (0, 4, 0), (0, 0, -6), (0, 0, 6),
                  (-8, 0, 0), (8, 0, 0), (0, -8, 0), (0, 8, 0) })
            {
                if ((waited || longWait) && Math.Abs(dy) == 8) continue; // At most ten variants.
                var actions = seed.Actions.ToArray();
                actions[aimIndex] = aim with { X = aim.X + dx, Y = aim.Y + dy, Frames = aim.Frames + delay };
                if (LongplayTrialPlan.ValidActions(actions, seed.Strategic))
                    yield return new("probe", seed.Expected, actions);
            }
            yield break;
        }
        // Same offsets and timing in every game. The seed comes from the planner,
        // not from a game-specific target or walkthrough.
        foreach (int delay in new[] { 18, 30 })
        foreach (var (dx, dy) in new (int, int)[] { (0, 0), (0, -2), (0, 2), (-2, 0), (2, 0) })
        {
            GameLongplayAction[] actions =
            [
                ..seed.Actions[..index],
                new("mouse", "move", delay - 1, click.X + dx, click.Y + dy),
                click with { X = 0, Y = 0, Frames = Math.Max(4, click.Frames) },
                ..seed.Actions[(index + 1)..]
            ];
            if (LongplayTrialPlan.ValidActions(actions, seed.Strategic))
                yield return new("probe", seed.Expected, actions);
        }
    }
}
