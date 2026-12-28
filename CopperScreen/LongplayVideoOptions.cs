namespace CopperScreen;

internal enum LongplayVideoMode { AiOnly, All, Clean }
internal enum PictureFraming { CropAndCentre, Centre, Original }
internal enum WatermarkPosition { BelowPicture, BottomRight, BottomLeft, TopRight, TopLeft }

// Stored locally with the other workstation preferences. A public title
// belongs to one export and must never be inferred from a private goal.
internal sealed record LongplayVideoOptions(
    LongplayVideoMode Mode = LongplayVideoMode.AiOnly,
    bool Watermark = true, bool AiCredit = true, bool TitleCard = true, bool Statistics = true,
    WatermarkPosition Position = WatermarkPosition.BelowPicture, int Opacity = 40,
    int TitleSeconds = 3, int StatisticsSeconds = 5,
    PictureFraming Framing = PictureFraming.CropAndCentre)
{
    internal LongplayVideoOptions Normalize() => this with
    {
        Mode = Enum.IsDefined(Mode) ? Mode : LongplayVideoMode.AiOnly,
        Framing = Enum.IsDefined(Framing) ? Framing : PictureFraming.CropAndCentre,
        Position = Enum.IsDefined(Position) ? Position : WatermarkPosition.BelowPicture,
        Opacity = Math.Clamp(Opacity, 10, 100),
        TitleSeconds = Math.Clamp(TitleSeconds, 1, 10),
        StatisticsSeconds = Math.Clamp(StatisticsSeconds, 1, 10)
    };

    internal bool Applies(long requests) => Mode == LongplayVideoMode.All ||
        (Mode == LongplayVideoMode.AiOnly && requests > 0);
}

internal sealed record LongplayVideoExport(LongplayVideoOptions Options, string Title = "");

// Actual level/section restores and rejected, judged trials. Do not count
// preview frames, input verification or time spent waiting for a model.
internal sealed record LongplayAttempts(int Restarts = 0, int Rejected = 0, long DiscardedFields = 0,
    bool Partial = false)
{
    internal bool Valid => Restarts >= 0 && Rejected >= 0 && DiscardedFields is >= 0 and <= 1_000_000_000_000;
    internal LongplayAttempts Restart(int fields) => this with
        { Restarts = checked(Restarts + 1), DiscardedFields = checked(DiscardedFields + fields) };
    internal LongplayAttempts Reject(int fields) => this with
        { Rejected = checked(Rejected + 1), DiscardedFields = checked(DiscardedFields + fields) };
}

internal sealed record LongplayVideoInfo(string Game, string Platform, long Requests, string? Model,
    LongplayAttempts Attempts)
{
    internal static LongplayVideoInfo Create(string game, string platform, LongplayBudget budget, LongplayAttempts attempts)
    {
        long requests = (long)(budget.State?.PreviousRequests ?? 0) + budget.Requests;
        // Usage retains only a rolling sample. Name a model only when the
        // complete request history supports it. Never print raw journal text.
        string? model = null;
        if (budget.Usage?.Recent is { Length: > 0 } recent && recent.Length == requests &&
            recent.All(r => r?.Model != null && r.Model == recent[0].Model))
            model = recent[0].Model switch
            {
                "gpt-6-luna" => "GPT-6 Luna",
                CopperScreenAiStartup.LongplayModel => "GPT-6.3 Astra",
                _ => null
            };
        return new(game, platform, requests, model, attempts);
    }
}
