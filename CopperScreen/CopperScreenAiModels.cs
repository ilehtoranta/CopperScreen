
namespace CopperScreen;

internal sealed record CopperScreenAiModel(string Id, string Name, string Label)
{
    public override string ToString() => Label;
}

// Separate allowlists keep a game or debugger preference from silently changing
// the cost or capabilities of startup help and the web-search request.
internal sealed record CopperScreenAiModels(string? GameHintId = null, string? DebuggerId = null)
{
    internal static CopperScreenAiModel Default { get; } =
        new(CopperScreenAiStartup.Model, "GPT-5.4 mini", "GPT-5.4 mini (default)");

    internal static IReadOnlyList<CopperScreenAiModel> GameHintOptions { get; } =
        Array.AsReadOnly(new[] { Default, new("gpt-6-luna", "GPT-6 Luna", "GPT-6 Luna (lower token rates)") });

    internal static IReadOnlyList<CopperScreenAiModel> DebuggerOptions { get; } =
        Array.AsReadOnly(new[] { Default, new("gpt-5.4", "GPT-5.4", "GPT-5.4 (higher token rates)") });

    internal CopperScreenAiModel GameHint => Resolve(GameHintOptions, GameHintId);
    internal CopperScreenAiModel Debugger => Resolve(DebuggerOptions, DebuggerId);

    private static CopperScreenAiModel Resolve(IReadOnlyList<CopperScreenAiModel> options, string? id)
        => options.FirstOrDefault(model => model.Id == id) ?? Default;
}
