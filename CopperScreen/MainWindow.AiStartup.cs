using System.ComponentModel;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace CopperScreen;

internal sealed partial class MainWindow
{
    private static readonly (CopperScreenBootSymptom Symptom, string Label)[] DiagnosticSymptoms =
    [
        (CopperScreenBootSymptom.NoBoot, "Amiga or game does not start"),
        (CopperScreenBootSymptom.BlankScreen, "Black or blank screen"),
        (CopperScreenBootSymptom.InsertDisk, "Insert disk screen"),
        (CopperScreenBootSymptom.CorruptGraphics, "Corrupt graphics"),
        (CopperScreenBootSymptom.StopsAfterBoot, "Freezes or stops after startup"),
        (CopperScreenBootSymptom.Other, "Other problem")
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
        layout.Children.Add(CreateAiModelSettings());
        layout.Children.Add(CreateAiLongplayLimitSettings());

        layout.Children.Add(SettingsNote("Open Help on the main screen for game hints, startup analysis, and usage questions."));
        return CreateScrollableSettingsPage(layout);
    }

    private Control CreateAiModelSettings()
    {
        var form = CreateSettingsGroupForm();
        var current = _recentSession.AiModels;
        ComboBox AddChoice(string label, IReadOnlyList<CopperScreenAiModel> options, CopperScreenAiModel selected)
        {
            var choice = new ComboBox { ItemsSource = options, SelectedItem = selected };
            AutomationProperties.SetName(choice, label);
            form.Children.Add(CreateSettingsRow(label, choice));
            return choice;
        }

        var gameHint = AddChoice("Game hint model", CopperScreenAiModels.GameHintOptions, current.GameHint);
        var debugger = AddChoice("Debugger model", CopperScreenAiModels.DebuggerOptions, current.Debugger);
        form.Children.Add(SettingsNote("Startup analysis, usage questions and game guide search use GPT-5.4 mini. Game guide search may incur a separate search charge."));
        form.Children.Add(SettingsNote("Selections apply to future previews. Saving does not contact OpenAI or test model access."));
        var status = SettingsNote("");
        AutomationProperties.SetName(status, "Model settings status");
        form.Children.Add(CreatePanelButton("Save model choices", () =>
        {
            if (gameHint.SelectedItem is not CopperScreenAiModel hint || debugger.SelectedItem is not CopperScreenAiModel debug) return;
            status.Text = _recentSession.RememberAiModels(new(hint.Id, debug.Id))
                ? "Model choices saved." : "Could not save model choices. The previous choices are still in use.";
        }));
        form.Children.Add(status);
        return new Expander
        {
            Header = "Advanced model settings",
            Content = form,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
    }

    private Control CreateAiLongplayLimitSettings()
    {
        var current = _recentSession.AiLongplayLimits;
        var form = CreateSettingsGroupForm();
        var requests = new NumericUpDown
        {
            Value = current.MaxRequests,
            Minimum = 1, Maximum = LongplayLimits.MaximumRequests, Increment = 1, FormatString = "0"
        };
        var usd = new NumericUpDown
        {
            Value = current.BudgetUsd,
            Minimum = LongplayLimits.RequestReserve, Maximum = LongplayLimits.MaximumUsd, Increment = .05m, FormatString = "0.00"
        };
        form.Children.Add(CreateSettingsRow("Requests per run", requests));
        form.Children.Add(CreateSettingsRow("Estimated USD per run", usd));
        AutomationProperties.SetName(requests, "Maximum longplay requests");
        AutomationProperties.SetName(usd, "Estimated longplay budget in USD");
        form.Children.Add(SettingsNote("Applies to each future Lemmings longplay run. CopperScreen stops before either limit; it does not change your OpenAI project limits or control billing for other apps."));
        var status = SettingsNote("");
        AutomationProperties.SetName(status, "Longplay limits status");
        form.Children.Add(CreatePanelButton("Save usage limits", () =>
        {
            if (requests.Value is not { } count || usd.Value is not { } money ||
                count != decimal.Truncate(count) || count < 1 || count > LongplayLimits.MaximumRequests ||
                money < LongplayLimits.RequestReserve || money > LongplayLimits.MaximumUsd)
            {
                status.Text = "Enter a whole request count and a budget within the shown ranges.";
                return;
            }

            var limits = LongplayLimits.Normalize((int)count, money);
            if (_recentSession.RememberAiLongplayLimits(limits))
            {
                requests.Value = limits.MaxRequests;
                usd.Value = limits.BudgetUsd;
                status.Text = "Longplay limits saved.";
            }
            else status.Text = "Could not save. The previous longplay limits are still in use.";
        }));
        form.Children.Add(status);
        return new Expander
        {
            Header = "Usage limits",
            Content = form,
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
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
        Func<CopperScreenAiReport, CancellationToken, Task<CopperScreenAiDiagnosis>> analyze)
    {
        return OpenAiPreviewAsync(owner, "Review startup report",
            "Only the report below is sent as diagnostic data to OpenAI, with your API key used for authorization. CopperScreen will not change settings.",
            report.Preview(), "Startup analysis result", async token =>
            {
                var response = await analyze(report, token);
                return $"AI suggestion, not a verified diagnosis\n\nObservation: {response.Observation}\n\nNext test: {response.NextTest}";
            });
    }

    private static Task OpenAiPreviewAsync(Window owner, string title, string notice, string input, string resultName,
        Func<CancellationToken, Task<string>> analyze, Control? imagePreview = null,
        string? confirmationNotice = null, string confirmationLabel = "Analyze with AI",
        string? previewName = null, Control? resultContent = null, CopperScreenAiModel? model = null)
    {
        var dialog = new Window
        {
            Title = title,
            Width = 660, Height = 670, MinWidth = 390, MinHeight = 350,
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        var body = new StackPanel { Spacing = 10, Margin = new Thickness(18) };
        body.Children.Add(SettingsNote(notice));
        var modelNote = SettingsNote($"Model: {(model ?? CopperScreenAiModels.Default).Name}. API charges may apply.");
        AutomationProperties.SetName(modelNote, "AI model for this request");
        body.Children.Add(modelNote);
        if (imagePreview != null) body.Children.Add(imagePreview);
        var preview = new TextBox
        {
            Text = input, IsReadOnly = true, AcceptsReturn = true, MaxHeight = 320,
            TextWrapping = TextWrapping.Wrap, FontFamily = FontFamily.Parse("monospace")
        };
        AutomationProperties.SetName(preview, previewName ?? (imagePreview == null
            ? "Report to send to OpenAI" : "Game question to send to OpenAI"));
        body.Children.Add(preview);
        var result = new TextBox { IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, IsVisible = false };
        AutomationProperties.SetName(result, resultName);
        body.Children.Add(result);
        if (resultContent != null) body.Children.Add(resultContent);
        var buttons = new WrapPanel();
        var send = new Button { Content = confirmationLabel };
        var sendNotice = confirmationNotice ?? "The previewed diagnostic data will be sent to OpenAI using your API key.";
        ToolTip.SetTip(send, sendNotice);
        AutomationProperties.SetHelpText(send, sendNotice);
        var close = new Button { Content = "Close" };
        buttons.Children.Add(send);
        buttons.Children.Add(close);
        body.Children.Add(buttons);
        dialog.Content = new ScrollViewer { Content = body };
        close.Click += (_, _) => dialog.Close();

        CancellationTokenSource? activeRequest = null;
        dialog.Closed += (_, _) => activeRequest?.Cancel();
        send.Click += async (_, _) =>
        {
            if (!send.IsEnabled || activeRequest != null) return;
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(45));
            activeRequest = timeout;
            send.IsEnabled = false;
            result.IsVisible = true;
            result.Text = "Waiting for OpenAI…";
            try
            {
                result.Text = await analyze(timeout.Token);
                result.IsVisible = !string.IsNullOrEmpty(result.Text);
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
