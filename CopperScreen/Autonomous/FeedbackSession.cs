using System.Security.Cryptography;
using static CopperScreen.FeedbackRecording;
using Machine = CopperMod.Amiga.Lightweight.LightweightA500Machine;

namespace CopperScreen;

internal sealed partial class CopperScreenGameLongplay
{
    // Steps and Fields describe the interactive setup. The autonomous
    // suffix has no implicit releases and has its own field limit.
    internal FeedbackRecording? Feedback { get; private set; }
    internal int CompletedStages { get; private set; }
    internal bool HasFeedbackInputs => Feedback?.Inputs.Length > 0;
    private byte[]? feedbackOpening;
    private string? feedbackDisk;
    private bool diskChecked;

    internal string? FeedbackEdition
    {
        get
        {
            if (_swapImages.Count != 0 || Faulted || !FeedbackView.SupportsScreen(_machine)) return null;
            if (!diskChecked)
            {
                feedbackDisk = FeedbackDriver.Identify(_machine);
                diskChecked = true;
            }
            return feedbackDisk;
        }
    }

    // The verified Rainbow opening uses an unspent Direct journal of
    // setup holds. Never take over queued inputs or a previous AI grant.
    internal bool FreshForFeedback =>
        Feedback == null && !Faulted && SupportsTrials && !IsCd32 && _swapImages.Count == 0 &&
        Learning == null && Knowledge == null && !Practice && Direct is null or { Length: 0 } &&
        Budget.Requests == 0 && Budget.EstimatedUsd == 0 && Budget.Usage == null &&
        !Budget.StorageFailed && Budget.State is null or { Revision: 0, SpendingUsd: null,
            PreviousRequests: 0, PreviousUsd: 0, Outstanding: null, Pending: null, Uncertain: false };

    internal bool AtFeedbackStart => FeedbackEdition is { } edition &&
        CompletedStages < FeedbackDriver.Stages(edition) && FeedbackDriver.Ready(_machine, edition, CompletedStages);

    private static void AppendFeedbackGuide(System.Text.StringBuilder guide, FeedbackRecording tape,
        List<(int Stage, int Field)> checkpoints)
    {
        guide.AppendLine().Append("## ").AppendLine(FeedbackView.Name(tape.Edition))
            .AppendLine().AppendLine("Fields count from the playable opening. Each row gives the controls held together.")
            .AppendLine();
        foreach (var (stage, field) in checkpoints)
            guide.AppendLine($"* {FeedbackView.Stage(tape.Edition, stage)} completed at field {field}.");
        guide.AppendLine().AppendLine("| First field | Duration | Joystick |").AppendLine("| ---: | ---: | --- |");
        string[] labels = ["Up", "Down", "Left", "Right", "Fire"];
        for (int start = 0; start < tape.Inputs.Length;)
        {
            byte mask = tape.Inputs[start];
            int end = start + 1;
            while (end < tape.Inputs.Length && tape.Inputs[end] == mask) end++;
            string buttons = mask == 0 ? "Release" : string.Join(" + ", labels.Where((_, i) => (mask & (1 << i)) != 0));
            guide.AppendLine($"| {start + 1} | {end - start} | {buttons} |");
            start = end;
        }
    }

    private void RestoreFeedback(CancellationToken token, FeedbackView? view)
    {
        var run = Feedback!;
        if (FeedbackEdition != run.Edition || !AtFeedbackStart)
            throw new InvalidDataException("This recording needs its original disk and playable opening.");
        feedbackOpening = Snapshot(_machine);
        if (Convert.ToHexString(SHA256.HashData(feedbackOpening)) != run.Start)
            throw new InvalidDataException("The autonomous opening has changed.");
        if (run.Inputs.Length != 0)
            CompletedStages = ReplayStages(_machine, run, 0, view, token);
    }

    internal int WatchFeedback(FeedbackView? view, CancellationToken token)
    {
        if (Feedback is not { Inputs.Length: > 0 } run || feedbackOpening == null)
            throw new InvalidOperationException("There is no verified gameplay to replay.");
        using var guest = Fork(_machine, feedbackOpening);
        int observed = ReplayStages(guest, run, 0, view, token);
        if (observed != CompletedStages) throw new InvalidDataException("The replay changed its outcome.");
        return observed;
    }

    private int ReplayStages(Machine guest, FeedbackRecording run, int before, FeedbackView? view,
        CancellationToken token, Action<Machine, int>? capture = null, Action<int, int>? crossed = null)
    {
        int stage = before;
        view?.BeginReplay(run.Inputs.Length, before);
        var proof = FeedbackDriver.Verify(guest, run, token, before, (number, at) =>
        {
            stage = number;
            crossed?.Invoke(number, at);
        }, (current, at) =>
        {
            capture?.Invoke(current, at);
            view?.ReplayFrame(current, at, stage, token);
        });
        int total = FeedbackDriver.Stages(run.Edition);
        if (proof.Count <= before ||
            proof.Count < total && !FeedbackDriver.Ready(guest, run.Edition, proof.Count))
            throw new InvalidDataException("Replay did not reach the next playable stage.");
        if (proof.Count == total)
        {
            int hold = run.Edition == FeedbackDriver.Forest ? FeedbackDriver.EndingFields : FeedbackDriver.FinalRainbowFields;
            if (run.Inputs.Length - proof.Last < hold || run.Inputs.AsSpan(^hold).ContainsAnyExcept((byte)0))
                throw new InvalidDataException("The recording ends before the complete result.");
        }
        token.ThrowIfCancellationRequested();
        return proof.Count;
    }

#if COPPERPLAY_FEEDBACK
    internal async Task<int> PlayFeedbackAsync(HttpClient http, string key, string ledger, decimal grant,
        bool fullGame, FeedbackView? view, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!CopperScreenAiStartup.IsValidKey(key))
            throw new InvalidOperationException("Configure an OpenAI API key in Settings → CopperPlay.");
        if (FeedbackEdition is not { } edition || !AtFeedbackStart || Feedback == null && !FreshForFeedback)
            throw new InvalidOperationException("Start from the first playable screen or a verified autonomous checkpoint.");

        using var initial = ForkForFeedback();
        if (Feedback == null)
        {
            if (grant < .01m || grant > Budget.Limits.BudgetUsd || decimal.Round(grant, 2) != grant)
                throw new ArgumentOutOfRangeException(nameof(grant));
            feedbackOpening = Snapshot(initial);
            string start = Convert.ToHexString(SHA256.HashData(feedbackOpening));
            Budget.AttachLedger(ledger);
            Feedback = new(edition, start, [], start);
            Budget.StartNavigationBudget(grant, FeedbackDriver.Model);
        }
        else
        {
            if (Feedback.End != Hash(initial)) throw new InvalidDataException("The accepted game has changed.");
            Budget.AttachLedger(ledger);
        }

        int target = fullGame ? FeedbackDriver.Stages(edition) : CompletedStages + 1;
        view?.BeginPlay(CompletedStages);
        var driver = new FeedbackDriver(http, key, Budget, edition, target, token)
        {
            Boundary = (number, tape) => AcceptStage(number, tape, view, token),
            TrialProgress = view == null ? null : view.TrialProgress,
            Preview = view == null ? null : view.PlayFrame,
            Notice = view == null ? null : view.Notice
        };
        await driver.Drive(initial, CompletedStages, HasFeedbackInputs ? Feedback : null).ConfigureAwait(false);
        return CompletedStages;
    }

    // The independent verifier advances from the last accepted game.
    // Never install the planner's state or record a timed-out attempt.
    private void AcceptStage(int stage, FeedbackRecording tape, FeedbackView? view, CancellationToken token)
    {
        var previous = Feedback!;
        var section = tape.Since(previous);
        var candidate = ForkForFeedback();
        try
        {
            if (stage != CompletedStages + 1 || ReplayStages(candidate, section, CompletedStages, view, token) != stage)
                throw new InvalidDataException("Replay did not confirm the planned stage.");
            Feedback = tape;
            try { Budget.Changed?.Invoke(); }
            catch
            {
                Feedback = previous;
                Budget.FreezeStorage();
                throw;
            }
            (_machine, candidate) = (candidate, _machine);
            CompletedStages = stage;
            view?.BeginPlay(stage);
        }
        finally { candidate.Dispose(); }
    }
#endif

    internal void CopyFeedbackScreen(int[] pixels) => FeedbackView.CopyScreen(_machine, pixels);

    internal bool CanPrepareFeedback => FreshForFeedback && Direct == null && Steps.Count == 0 &&
        _machine.CompletedFrames == 0 && FeedbackEdition != null;

    // Menu controls only. Use the same input and release semantics as
    // Manual, so setup can be restored or exported without a model.
    internal static IReadOnlyList<GameLongplayAction> OpeningMoves(string edition)
    {
        List<GameLongplayAction> steps = [];
        void Wait(int fields)
        {
            while (fields > 0)
            {
                int duration = fields > 651 ? 601 : fields;
                steps.Add(new("wait", "", duration - 1));
                fields -= duration;
            }
        }

        void Fire() => steps.Add(new("joystick", "fire", 6));

        switch (edition)
        {
            case FeedbackDriver.Islands:
                Wait(1822);
                steps.Add(new("key", "Space", 6)); // insert a credit
                Wait(135);
                steps.Add(new("key", "F1", 6)); // start one player
                Wait(873);
                break;
            case FeedbackDriver.Forest:
                Wait(4207);
                Fire(); // leave the introductory screen
                Wait(201);
                Fire(); // title
                Wait(601);
                Fire(); // Game with the default one-player settings
                Wait(1367);
                break;
            default:
                throw new NotSupportedException("No menu controls for this disk edition.");
        }
        return steps;
    }

    internal int PrepareFeedback(FeedbackView? view, CancellationToken token, IReadOnlyList<GameLongplayAction>? imported = null)
    {
        token.ThrowIfCancellationRequested();
        if (!CanPrepareFeedback || FeedbackEdition is not { } edition)
            throw new InvalidOperationException("Create a fresh A500 floppy run first.");
        var actions = imported ?? OpeningMoves(edition);
        int length = actions.Sum(a => a.Frames + 1);
        if (length > MaxFields || actions.Count > MaxSteps)
            throw new InvalidDataException("Opening exceeds the interactive setup limit.");

        var candidate = ForkForFeedback();
        try
        {
            List<GameLongplayStep> steps = [];
            int fields = 0;
            byte[]? before = null;
            foreach (var action in actions)
            {
                if (steps.Count == actions.Count - 1) before = ContextPreviewOf(candidate);
                GameLongplayAction.Apply(candidate, action, () =>
                {
                    token.ThrowIfCancellationRequested();
                    Step(candidate);
                    fields++;
                    if ((fields & 3) == 0) view?.OpeningFrame(candidate, fields, length);
                });
                steps.Add(new(action, Digest(candidate)));
            }

            token.ThrowIfCancellationRequested();
            if ((imported == null && !FeedbackDriver.Ready(candidate, edition, 0)) || FeedbackDriver.Identify(candidate) != edition)
                throw new InvalidOperationException("The opening did not match. Check the A500 Kickstart 1.3 profile or reach the start in Manual.");
            _steps.AddRange(steps);
            _beforeMove = before;
            Fields = fields;
            (_machine, candidate) = (candidate, _machine);
            return fields;
        }
        finally { candidate.Dispose(); }
    }
}
