using System.ComponentModel;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Input.Platform;
using Avalonia.Media;

namespace CopperScreen;

internal sealed partial class MainWindow
{
    private static readonly (CopperScreenBootSymptom Symptom, string Label)[] AiBootSymptoms =
    [
        (CopperScreenBootSymptom.NoBoot, "Amiga or game does not start"),
        (CopperScreenBootSymptom.BlankScreen, "Black or blank screen"),
        (CopperScreenBootSymptom.InsertDisk, "Insert disk screen"),
        (CopperScreenBootSymptom.CorruptGraphics, "Corrupt graphics"),
        (CopperScreenBootSymptom.StopsAfterBoot, "Freezes or stops after startup"),
        (CopperScreenBootSymptom.Other, "Other startup problem")
    ];

    private static readonly CopperScreenAiKeyVault AiKeyVault = new("CopperScreen/OpenAI/ApiKey");
    private static readonly Lazy<HttpClient> AiHttp = new(CopperScreenAiStartup.CreateClient);
    private string? _sessionAiKey;
    private TextBox _aiKeyBox = null!;

    private Control CreateAiSettingsPage()
    {
        var layout = CreateSettingsPageLayout();
        var keyForm = CreateSettingsGroupForm();
        _aiKeyBox = new TextBox { PasswordChar = '●', IsUndoEnabled = false, MaxLength = 512, PlaceholderText = "Paste your own OpenAI API key" };
        AutomationProperties.SetName(_aiKeyBox, "OpenAI API key");
        _aiKeyBox.DetachedFromVisualTree += (_, _) => _aiKeyBox.Clear();
        keyForm.Children.Add(CreateSettingsRow("OpenAI API key", _aiKeyBox));
        var remember = new CheckBox { Content = "Remember in Windows Credential Manager", IsVisible = CopperScreenAiKeyVault.IsAvailable };
        keyForm.Children.Add(remember);
        var status = SettingsNote("Enter a key for this session, or use one you previously remembered.");
        keyForm.Children.Add(SettingsNote(CopperScreenAiKeyVault.IsAvailable
            ? "Saving a key does not test it or send anything. Only a confirmed analysis uses the OpenAI API."
            : "On this platform the key is kept for this session only. Nothing is written to app settings."));
        var keyButtons = new WrapPanel();
        keyButtons.Children.Add(CreatePanelButton("Use API key", () =>
        {
            var key = (_aiKeyBox.Text ?? "").Trim();
            if (!CopperScreenAiStartup.IsValidKey(key))
            {
                status.Text = "Paste a valid OpenAI API key.";
                return;
            }

            try
            {
                if (CopperScreenAiKeyVault.IsAvailable)
                {
                    if (remember.IsChecked == true) AiKeyVault.Save(key);
                    else AiKeyVault.Forget();
                }
                _sessionAiKey = key;
                status.Text = remember.IsChecked == true ? "Key saved in Windows Credential Manager." : "Key set for this session only.";
            }
            catch (Win32Exception)
            {
                status.Text = "Windows could not update Credential Manager. The existing key was not changed.";
            }
            finally { _aiKeyBox.Clear(); }
        }));
        keyButtons.Children.Add(CreatePanelButton("Forget key", () =>
        {
            _aiKeyBox.Clear();
            _sessionAiKey = null;
            try
            {
                if (CopperScreenAiKeyVault.IsAvailable) AiKeyVault.Forget();
                status.Text = "Key removed.";
            }
            catch (Win32Exception) { status.Text = "Windows could not remove the saved key. Remove it in Credential Manager."; }
        }));
        keyForm.Children.Add(keyButtons);
        keyForm.Children.Add(status);
        layout.Children.Add(CreateSettingsGroup("OpenAI API key", keyForm));

        var analysisForm = CreateSettingsGroupForm();
        analysisForm.Children.Add(SettingsNote("Review a small startup report before sending it directly to OpenAI. Usage is billed to your API project. No ROM, disk image, save state, path, or raw log is sent."));
        var symptom = new ComboBox { ItemsSource = AiBootSymptoms.Select(s => s.Label).ToArray(), SelectedIndex = 0 };
        analysisForm.Children.Add(CreateSettingsRow("Observed symptom", symptom));
        CopperScreenAiReport? CaptureReport()
        {
            if (_runtime?.IsCd32 == true)
            {
                status.Text = "Startup reports currently cover Amiga computer profiles, not CD32.";
                return null;
            }
            if (symptom.SelectedIndex < 0) return null;
            var active = _runtime;
            return CopperScreenAiReport.Capture(active == null ? _settingsDraft : _committedSettings,
                active?.CurrentState, cd32: false, _settingsStartupError != null, AiBootSymptoms[symptom.SelectedIndex].Symptom);
        }

        var review = new Button { Content = "Analyze startup problem" };
        review.Click += async (_, _) =>
        {
            if (CaptureReport() is not { } report || !_settingsWindow.IsVisible) return;
            if (ReadAiKey(out var keyMessage) is not { } key)
            {
                status.Text = keyMessage;
                _aiKeyBox.Focus();
                return;
            }
            _aiKeyBox.Clear();

            await OpenStartupAnalysisAsync(_settingsWindow, report, (payload, token) =>
                new CopperScreenAiStartup(AiHttp.Value).AnalyzeAsync(key, payload, token));
        };
        var bugReport = new Button { Content = "Preview bug report" };
        bugReport.Click += async (_, _) =>
        {
            if (CaptureReport() is { } report && _settingsWindow.IsVisible)
                await OpenStartupAnalysisAsync(_settingsWindow, report);
        };
        var actions = new WrapPanel();
        actions.Children.Add(review);
        actions.Children.Add(bugReport);
        analysisForm.Children.Add(actions);
        layout.Children.Add(CreateSettingsGroup("Startup analysis", analysisForm));
        return CreateScrollableSettingsPage(layout);
    }

    private string? ReadAiKey(out string message)
    {
        try
        {
            message = "Set an OpenAI API key in Settings > AI first.";
            return _sessionAiKey ?? (CopperScreenAiKeyVault.IsAvailable ? AiKeyVault.Read() : null);
        }
        catch (Win32Exception)
        {
            message = "The saved key could not be read. Enter a key in Settings > AI or check Credential Manager.";
            return null;
        }
    }

    internal static Task OpenStartupAnalysisAsync(Window owner, CopperScreenAiReport report,
        Func<CopperScreenAiReport, CancellationToken, Task<CopperScreenAiDiagnosis>>? analyze = null)
    {
        var markdown = report.ToBugReportMarkdown();
        return OpenAiPreviewAsync(owner, analyze == null ? "Preview bug report" : "Review startup report",
            analyze == null
                ? "Copy this draft, then fill in the steps and expected behavior before sharing it. Nothing is sent."
                : "Only the report below is sent as diagnostic data to OpenAI, with your API key used for authorization. CopperScreen will not change settings.",
            analyze == null ? markdown : report.Preview(), "Startup analysis result", markdown,
            analyze == null ? null : async token =>
            {
                var response = await analyze(report, token);
                return $"AI suggestion, not a verified diagnosis\n\nObservation: {response.Observation}\n\nNext test: {response.NextTest}";
            });
    }

    private static Task OpenAiPreviewAsync(Window owner, string title, string notice, string input, string resultName,
        string? markdown, Func<CancellationToken, Task<string>>? analyze)
    {
        var dialog = new Window
        {
            Title = title,
            Width = 660, Height = 670, MinWidth = 390, MinHeight = 350,
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        var body = new StackPanel { Spacing = 10, Margin = new Thickness(18) };
        body.Children.Add(SettingsNote(notice));
        var preview = new TextBox
        {
            Text = input, IsReadOnly = true, AcceptsReturn = true, MaxHeight = 320,
            TextWrapping = TextWrapping.Wrap, FontFamily = FontFamily.Parse("monospace")
        };
        AutomationProperties.SetName(preview, analyze == null ? "Bug report draft" : "Report to send to OpenAI");
        body.Children.Add(preview);
        var result = new TextBox { IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, IsVisible = false };
        AutomationProperties.SetName(result, resultName);
        body.Children.Add(result);
        var buttons = new WrapPanel();
        var send = new Button { Content = "Analyze with AI", IsVisible = analyze != null };
        const string sendNotice = "The previewed diagnostic data will be sent to OpenAI using your API key.";
        ToolTip.SetTip(send, sendNotice);
        AutomationProperties.SetHelpText(send, sendNotice);
        var close = new Button { Content = "Close" };
        var copy = new Button { Content = "Copy bug report", IsVisible = markdown != null };
        ToolTip.SetTip(copy, "Copy a Markdown draft to the clipboard. Nothing is sent.");
        buttons.Children.Add(send);
        buttons.Children.Add(copy);
        buttons.Children.Add(close);
        body.Children.Add(buttons);
        var copyStatus = SettingsNote("");
        AutomationProperties.SetName(copyStatus, "Bug report copy status");
        body.Children.Add(copyStatus);
        copy.Click += async (_, _) =>
        {
            if (markdown == null) return;
            if (dialog.Clipboard is not { } clipboard)
            {
                copyStatus.Text = "Clipboard not available. You can select and copy the draft from Preview bug report.";
                return;
            }
            try
            {
                await clipboard.SetTextAsync(markdown);
                copyStatus.Text = "Bug report copied.";
            }
            catch (Exception ex) when (ex is IOException or InvalidOperationException or System.Runtime.InteropServices.ExternalException)
            {
                copyStatus.Text = "Could not copy the report. You can select and copy the draft from Preview bug report.";
            }
        };
        dialog.Content = new ScrollViewer { Content = body };
        close.Click += (_, _) => dialog.Close();

        CancellationTokenSource? activeRequest = null;
        dialog.Closed += (_, _) => activeRequest?.Cancel();
        send.Click += async (_, _) =>
        {
            if (analyze == null || activeRequest != null) return;
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(45));
            activeRequest = timeout;
            send.IsEnabled = false;
            result.IsVisible = true;
            result.Text = "Waiting for OpenAI…";
            try
            {
                result.Text = await analyze(timeout.Token);
            }
            catch (CopperScreenAiException ex) { result.Text = ex.Message; send.IsEnabled = true; }
            catch (OperationCanceledException) { if (dialog.IsVisible) { result.Text = "The request timed out."; send.IsEnabled = true; } }
            catch (Exception ex) when (ex is HttpRequestException or IOException)
            {
                result.Text = "Could not reach OpenAI. Check your connection and try again.";
                send.IsEnabled = true;
            }
            finally { activeRequest = null; }
        };
        return dialog.ShowDialog(owner);
    }
}
