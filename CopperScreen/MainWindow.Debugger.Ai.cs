using Avalonia.Controls;

namespace CopperScreen;

internal sealed partial class MainWindow
{
    private const string CopperTraceView = "Copper trace";

    private async Task ExplainDebuggerSelectionAsync()
    {
        if (_visibleDebugSnapshot is not { } snapshot) return;

        CopperScreenAiDebuggerExcerpt? excerpt = (_debugView.SelectedItem as string) switch
        {
            CpuView => CopperScreenAiDebuggerExcerpt.FromDisassembly(snapshot.Disassembly,
                _debuggerDisassembly.Selection?.SelectedIndexes ?? []),
            CopperTraceView => CopperScreenAiDebuggerExcerpt.FromCopperTrace(_debuggerInspector.SelectedText),
            _ => null
        };
        if (excerpt == null)
        {
            _debuggerMessage.Text = "Select up to 24 short lines (4,000 characters) in Disassembly or Copper trace first.";
            return;
        }

        await OpenDebuggerExplanationAsync(this, excerpt, (selection, token) =>
        {
            if (ReadAiKey(out var message) is not { } key)
                throw new CopperScreenAiException(message);
            return new CopperScreenAiStartup(AiHttp.Value).ExplainDebuggerAsync(key, selection, token);
        });
    }

    internal static Task OpenDebuggerExplanationAsync(Window owner, CopperScreenAiDebuggerExcerpt excerpt,
        Func<CopperScreenAiDebuggerExcerpt, CancellationToken, Task<CopperScreenAiDebugExplanation>> explain)
        => OpenAiPreviewAsync(owner, "Review debugger selection",
            "Only the selected excerpt below is sent to OpenAI. Review any guest code before sending. No debugger command will run.",
            excerpt.Preview(), "Debugger explanation", markdown: null, async token =>
            {
                var response = await explain(excerpt, token);
                return $"AI explanation, not a verified diagnosis\n\nWhat the lines show: {response.Observation}\n\nInterpretation and limits: {response.Interpretation}";
            });
}
