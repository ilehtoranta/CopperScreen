using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;

namespace CopperScreen;

internal sealed partial class MainWindow
{
    private const string CopperTraceView = "Copper trace";
    private Button? _explainSelection, _explainStop, _markDebugBaseline, _compareStops, _clearDebugBaseline;
    private TextBlock? _debugBaselineStatus;
    private (CopperScreenRuntime Runtime, CopperScreenDebugStopContext Stop, CopperScreenAiDebuggerStop Data)? _debugBaseline;

    private void AddDebuggerStopActions(WrapPanel buttons)
    {
        Button Add(string caption, string help, Action click)
        {
            var button = CreatePanelButton(caption, click);
            button.Margin = new Thickness(0, 0, 5, 3);
            button.IsEnabled = false;
            ToolTip.SetTip(button, help);
            AutomationProperties.SetHelpText(button, help);
            buttons.Children.Add(button);
            return button;
        }

        _explainStop = Add("Explain this stop", "Review a small CPU excerpt for this stop.",
            () => _ = ReviewDebuggerStopAsync(compare: false));
        _markDebugBaseline = Add("Mark baseline", "Keep this stop locally. Then step or continue to the second stop.",
            () =>
            {
                if (_executingDebugCommand || _runtime is not { } runtime ||
                    _visibleDebugSnapshot is not { StopContext: { } stop } snapshot ||
                    CopperScreenAiDebuggerStop.Capture(snapshot) is not { } data) return;
                _debugBaseline = (runtime, stop, data);
                UpdateDebuggerStopActions(snapshot);
            });
        _compareStops = Add("Compare two stops", "Review the differences from the marked baseline.",
            () => _ = ReviewDebuggerStopAsync(compare: true));
        _clearDebugBaseline = Add("Clear baseline", "Forget the comparison baseline.", ClearDebuggerStopBaseline);
        _debugBaselineStatus = SettingsNote("");
        _debugBaselineStatus.IsVisible = false;
        AutomationProperties.SetName(_debugBaselineStatus, "Debugger comparison baseline");
    }

    private void UpdateDebuggerStopActions(CopperScreenDebugSnapshot? snapshot)
    {
        if (_debugBaseline is { } marked && _runtime != marked.Runtime) _debugBaseline = null;
        if (_explainStop == null) return;
        var stop = snapshot?.StopContext;
        _explainStop.IsEnabled = _markDebugBaseline!.IsEnabled = stop != null && _runtime != null;
        _compareStops!.IsEnabled = stop != null && _debugBaseline is { } baseline && !ReferenceEquals(baseline.Stop, stop);
        _clearDebugBaseline!.IsEnabled = _debugBaseline != null;
        _debugBaselineStatus!.IsVisible = _debugBaseline != null;
        _debugBaselineStatus.Text = _debugBaseline is { } b
            ? $"Baseline: {b.Data.Location.Pc}, field {b.Data.Location.Field}. " +
              (_compareStops.IsEnabled ? "Ready to compare." : "Step or continue to another stop.")
            : "";
    }

    private void ClearDebuggerStopBaseline()
    {
        _debugBaseline = null;
        UpdateDebuggerStopActions(_visibleDebugSnapshot);
    }

    private async Task ReviewDebuggerStopAsync(bool compare)
    {
        if ((!compare && !CopperPlayConfigured) || _executingDebugCommand || _runtime is not { } runtime ||
            _visibleDebugSnapshot is not { StopContext: { } stop } snapshot ||
            CopperScreenAiDebuggerStop.Capture(snapshot) is not { } current) return;

        if (compare && (_debugBaseline is not { } baseline || baseline.Runtime != runtime ||
            ReferenceEquals(baseline.Stop, stop))) return;
        var input = compare ? _debugBaseline!.Value.Data.CompareWith(current) : current.Explain();
        if (!CopperPlayConfigured)
        {
            var comparison = new Window
            {
                Title = "Debugger stop comparison", Width = 660, Height = 500,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Content = new TextBox { Text = input.Preview, IsReadOnly = true, AcceptsReturn = true,
                    TextWrapping = Avalonia.Media.TextWrapping.Wrap, Margin = new Thickness(12) }
            };
            await comparison.ShowDialog(this);
            return;
        }
        var models = _recentSession.AiModels;
        await OpenDebuggerStopPreviewAsync(this, input, (reviewed, token) =>
        {
            if (ReadAiKey(out var message) is not { } key) throw new CopperScreenAiException(message);
            return new CopperScreenAiStartup(AiHttp.Value, models).ExplainDebuggerStopAsync(key, reviewed, token);
        }, models.Debugger);
    }

    internal static Task OpenDebuggerStopPreviewAsync(Window owner, CopperScreenAiDebuggerStopRequest request,
        Func<CopperScreenAiDebuggerStopRequest, CancellationToken, Task<CopperScreenAiDebugExplanation>> explain,
        CopperScreenAiModel? model = null)
        => OpenAiPreviewAsync(owner, request.Compare ? "Review debugger stop comparison" : "Review debugger stop",
            request.Compare
                ? "CopperScreen computed these CPU differences locally. Only the two short excerpts and listed differences are sent to OpenAI if you confirm. No debugger command will run."
                : "Only this short stop excerpt is sent to OpenAI if you confirm. Review any guest instructions first. No debugger command will run.",
            request.Preview, "Debugger stop result", async token =>
            {
                var result = await explain(request, token);
                return $"What the debugger shows: {result.Observation}\n\nPossible explanation and next check: {result.Interpretation}";
            }, previewName: "Debugger stop excerpt to send to OpenAI", model: model);

    private async Task ExplainDebuggerSelectionAsync()
    {
        if (!CopperPlayConfigured || _visibleDebugSnapshot is not { } snapshot) return;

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

        var models = _recentSession.AiModels;
        await OpenDebuggerExplanationAsync(this, excerpt, (selection, token) =>
        {
            if (ReadAiKey(out var message) is not { } key)
                throw new CopperScreenAiException(message);
            return new CopperScreenAiStartup(AiHttp.Value, models).ExplainDebuggerAsync(key, selection, token);
        }, models.Debugger);
    }

    internal static Task OpenDebuggerExplanationAsync(Window owner, CopperScreenAiDebuggerExcerpt excerpt,
        Func<CopperScreenAiDebuggerExcerpt, CancellationToken, Task<CopperScreenAiDebugExplanation>> explain,
        CopperScreenAiModel? model = null)
        => OpenAiPreviewAsync(owner, "Review debugger selection",
            "Only the selected excerpt below is sent to OpenAI. Review any guest code before sending. No debugger command will run.",
            excerpt.Preview(), "Debugger explanation", async token =>
            {
                var response = await explain(excerpt, token);
                return $"AI explanation, not a verified diagnosis\n\nWhat the lines show: {response.Observation}\n\nInterpretation and limits: {response.Interpretation}";
            }, model: model);
}
