namespace CopperScreen;

internal sealed class CopperScreenAiGameHint
{
    internal const int MaxQuestionLength = 400;
    internal const int MaxDimension = 2048;
    private const int MaxPngBytes = 4 * 1024 * 1024;
    private readonly byte[] _png;

    private CopperScreenAiGameHint(byte[] png, string question) => (_png, Question) = (png, question);

    internal string Question { get; }

    internal static string? ValidateQuestion(string? question)
    {
        var trimmed = (question ?? "").Trim();
        if (trimmed.Length > MaxQuestionLength) return null;
        return trimmed.Length == 0 || CopperScreenUsageQuestion.Create(trimmed) != null ? trimmed : null;
    }

    internal static CopperScreenAiGameHint? Create(ReadOnlySpan<int> pixels, int width, int height, string question)
    {
        if (ValidateQuestion(question) is not { } valid || width is < 1 or > MaxDimension ||
            height is < 1 or > MaxDimension || width * height != pixels.Length) return null;
        using var buffer = new MemoryStream();
        CopperScreenPng.Encode(buffer, pixels, width, height);
        return buffer.Length <= MaxPngBytes ? new(buffer.ToArray(), valid) : null;
    }

    internal Stream OpenImage() => new MemoryStream(_png, writable: false);
    internal string ImageDataUrl() => "data:image/png;base64," + Convert.ToBase64String(_png);
}

internal sealed record CopperScreenAiGameHintAnswer(string Observation, string Hint, bool Declined = false);
