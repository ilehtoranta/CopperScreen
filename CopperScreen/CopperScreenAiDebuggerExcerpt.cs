using System.Text.Json;

namespace CopperScreen;

internal enum CopperScreenAiDebuggerView { Disassembly, CopperTrace }

internal sealed class CopperScreenAiDebuggerExcerpt
{
    internal const int MaxLines = 24;
    internal const int MaxChars = 4000;
    private static readonly JsonSerializerOptions PreviewOptions = new() { WriteIndented = true };
    private readonly CopperScreenAiDebuggerView _view;
    private readonly string[] _lines;

    private CopperScreenAiDebuggerExcerpt(CopperScreenAiDebuggerView view, string[] lines)
    {
        _view = view;
        _lines = lines;
    }

    internal static CopperScreenAiDebuggerExcerpt? FromDisassembly(IReadOnlyList<string> viewRows, IEnumerable<int> selected)
    {
        var indices = selected.Distinct().Order().Take(MaxLines + 1).ToArray();
        if (indices.Length is 0 or > MaxLines || indices.Any(i => (uint)i >= (uint)viewRows.Count))
            return null;
        return Create(CopperScreenAiDebuggerView.Disassembly, indices.Select(i => viewRows[i]).ToArray());
    }

    internal static CopperScreenAiDebuggerExcerpt? FromCopperTrace(string? selectedText)
    {
        if (string.IsNullOrWhiteSpace(selectedText) || selectedText.Length > MaxChars) return null;
        var lines = selectedText.ReplaceLineEndings("\n").TrimEnd('\n').Split('\n');
        return Create(CopperScreenAiDebuggerView.CopperTrace, lines);
    }

    private static CopperScreenAiDebuggerExcerpt? Create(CopperScreenAiDebuggerView view, string[] lines)
    {
        if (lines.Length is 0 or > MaxLines || lines.Sum(line => line.Length) > MaxChars ||
            lines.All(string.IsNullOrWhiteSpace) ||
            lines.Any(line => line.Any(ch => char.IsControl(ch) && ch != '\t')))
            return null;
        return new(view, lines);
    }

    internal string Preview() => JsonSerializer.Serialize(new
    {
        view = _view == CopperScreenAiDebuggerView.Disassembly ? "68k disassembly" : "Copper execution trace",
        lines = _lines
    }, PreviewOptions);
}

internal sealed record CopperScreenAiDebugExplanation(string Observation, string Interpretation);
