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

    private const int CopperPlayPage = 7;
    private static readonly Lazy<HttpClient> AiHttp = new(CopperScreenAiStartup.CreateClient);
    private readonly CopperScreenAiKeyVault? _aiVault;
    private string? _sessionAiKey;
    private bool _hasSavedKey;
    private bool CopperPlayConfigured => _sessionAiKey != null || _hasSavedKey;
    private TextBox _aiKeyBox = null!;
    private TextBlock _aiKeyStatus = null!;
    private Button _forgetKey = null!;
    private Control _modelSettings = null!, _limitSettings = null!;

    private void UpdateSettingsFooter()
    {
        if (_settingsStatus != null)
            _settingsStatus.IsVisible = _settingsPageIndex != CopperPlayPage || _settingsStartupError != null ||
                _recentSession.LastError != null || _settingsRevertButton.IsEnabled;
    }

    private Control CreateAiSettingsPage()
    {
        var layout = CreateSettingsPageLayout();
        var form = CreateSettingsGroupForm();
        _aiKeyStatus = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = CopperScreenAppearance.Accent };
        form.Children.Add(CreateSettingsRow("Status", _aiKeyStatus));
        _aiKeyBox = new TextBox { PasswordChar = '●', IsUndoEnabled = false, MaxLength = 512, PlaceholderText = "OpenAI API key" };
        var remember = new CheckBox { Content = "Remember key" };
        _aiKeyBox.DetachedFromVisualTree += (_, _) =>
        {
            _aiKeyBox.Clear();
            remember.IsChecked = false;
        };
        form.Children.Add(CreateSettingsRow("API key", WithPopupHint(_aiKeyBox, "OpenAI API key",
            "Use your own OpenAI key. Saving checks the format locally. Sending requests may incur charges.")));
        if (_aiVault != null)
            form.Children.Add(WithPopupHint(remember, "Remember key",
                "Store this key in Windows Credential Manager. Leave unchecked to use it for this session and keep any saved key."));
        var use = CreatePanelButton("Use key", () =>
        {
            var key = (_aiKeyBox.Text ?? "").Trim();
            if (!CopperScreenAiStartup.IsValidKey(key))
            {
                _aiKeyStatus.Text = CopperPlayConfigured ? "Invalid format · previous key active" : "Invalid key format";
                return;
            }
            try
            {
                if (_aiVault != null && remember.IsChecked == true)
                {
                    _aiVault.Save(key);
                    _sessionAiKey = null;
                }
                else _sessionAiKey = key;
                remember.IsChecked = false;
                RefreshCopperPlay();
            }
            catch (Win32Exception) { _aiKeyStatus.Text = "Could not save key"; }
            finally { _aiKeyBox.Clear(); }
        });
        use.IsEnabled = false;
        _aiKeyBox.PropertyChanged += (_, e) =>
        {
            if (e.Property != TextBox.TextProperty) return;
            use.IsEnabled = !string.IsNullOrWhiteSpace(_aiKeyBox.Text);
            if (!use.IsEnabled) remember.IsChecked = false;
        };
        _forgetKey = CreatePanelButton("Forget key", () =>
        {
            _aiKeyBox.Clear();
            _sessionAiKey = null;
            remember.IsChecked = false;
            try { _aiVault?.Forget(); RefreshCopperPlay(); }
            catch (Win32Exception)
            {
                RefreshCopperPlay();
                _aiKeyStatus.Text = "Could not remove saved key";
            }
        });
        ToolTip.SetTip(_forgetKey, "Remove both the session key and the remembered key.");
        form.Children.Add(CommandGroup(use, _forgetKey));
        layout.Children.Add(CreateSettingsGroup("CopperPlay", form));
        _modelSettings = CreateAiModelSettings();
        _limitSettings = CreateAiLongplayLimitSettings();
        layout.Children.Add(_modelSettings);
        layout.Children.Add(_limitSettings);
        RefreshCopperPlay();
        return CreateScrollableSettingsPage(layout);
    }

    private void RefreshCopperPlay()
    {
        bool vaultError = false;
        try { _hasSavedKey = _aiVault?.HasKey == true; }
        catch (Win32Exception) { _hasSavedKey = false; vaultError = true; }
        _aiKeyStatus.Text = _sessionAiKey != null ? (_hasSavedKey ? "Session only · saved key retained" : "Session only") :
            vaultError ? "Cannot read saved key" : _hasSavedKey ? "Remembered" : "Not configured";
        _forgetKey.IsVisible = CopperPlayConfigured || vaultError;
        _modelSettings.IsVisible = _limitSettings.IsVisible = CopperPlayConfigured;
        if (_explainSelection != null) _explainSelection.IsVisible = CopperPlayConfigured;
        if (_explainStop != null) _explainStop.IsVisible = CopperPlayConfigured;
    }

    private Control CreateAiModelSettings()
    {
        var form = CreateSettingsGroupForm();
        var current = _recentSession.AiModels;
        ComboBox AddChoice(string label, IReadOnlyList<CopperScreenAiModel> options, CopperScreenAiModel selected, string hint)
        {
            var choice = new ComboBox { ItemsSource = options, SelectedItem = selected };
            form.Children.Add(CreateSettingsRow(label, WithPopupHint(choice, label + " model", hint)));
            return choice;
        }

        var gameHint = AddChoice("Game hint", CopperScreenAiModels.GameHintOptions, current.GameHint,
            "Applies to game pictures. Startup, usage questions and guide searches use GPT-5.4 mini. Search may cost extra.");
        var debugger = AddChoice("Debugger", CopperScreenAiModels.DebuggerOptions, current.Debugger,
            "Applies to future debugger previews. Saving a choice does not test access.");
        var status = SettingsNote("");
        status.IsVisible = false;
        AutomationProperties.SetName(status, "Model settings status");
        form.Children.Add(status);
        bool updating = false;
        void Save()
        {
            if (updating || gameHint.SelectedItem is not CopperScreenAiModel hint ||
                debugger.SelectedItem is not CopperScreenAiModel debug) return;
            status.IsVisible = !_recentSession.RememberAiModels(new(hint.Id, debug.Id));
            if (!status.IsVisible) return;
            status.Text = "Could not save models.";
            updating = true;
            gameHint.SelectedItem = _recentSession.AiModels.GameHint;
            debugger.SelectedItem = _recentSession.AiModels.Debugger;
            updating = false;
        }
        gameHint.SelectionChanged += (_, _) => Save();
        debugger.SelectionChanged += (_, _) => Save();
        return new Expander { Header = "Models", Content = form, HorizontalAlignment = HorizontalAlignment.Stretch };
    }

    private Control CreateAiLongplayLimitSettings()
    {
        var current = _recentSession.AiLongplayLimits;
        var form = CreateSettingsGroupForm();
        var requests = new NumericUpDown
        {
            Minimum = 1, Maximum = LongplayLimits.MaximumRequests, Increment = 1, FormatString = "0", Value = current.MaxRequests
        };
        var usd = new NumericUpDown
        {
            Minimum = LongplayLimits.RequestReserve, Maximum = LongplayLimits.MaximumUsd, Increment = .05m, FormatString = "0.00",
            Value = current.BudgetUsd
        };
        form.Children.Add(CreateSettingsRow("Requests per run", WithPopupHint(requests, "Maximum longplay requests",
            "Applies to assisted play and Lemmings. Direct and Navigation use the spending limit only.")));
        form.Children.Add(CreateSettingsRow("Estimated USD", WithPopupHint(usd, "Estimated longplay budget in USD",
            "Estimated spending per new run or renewal, including checks. Checkpoints retain their limits. Provider charges may differ.")));
        var status = SettingsNote("");
        status.IsVisible = false;
        AutomationProperties.SetName(status, "Longplay limits status");
        form.Children.Add(status);
        void Save()
        {
            if (requests.Value is not { } count || usd.Value is not { } money ||
                count != decimal.Truncate(count) || count < 1 || count > LongplayLimits.MaximumRequests ||
                money < LongplayLimits.RequestReserve || money > LongplayLimits.MaximumUsd || decimal.Round(money, 2) != money)
            {
                status.IsVisible = true;
                status.Text = "Enter whole requests and up to two decimal places for USD.";
                return;
            }
            status.IsVisible = !_recentSession.RememberAiLongplayLimits(new((int)count, money));
            if (status.IsVisible) status.Text = "Could not save limits.";
        }
        requests.ValueChanged += (_, _) => Save();
        usd.ValueChanged += (_, _) => Save();
        return new Expander { Header = "Usage limits", Content = form, HorizontalAlignment = HorizontalAlignment.Stretch };
    }

    private string? ReadAiKey(out string message)
    {
        message = CopperScreenAiStartup.MissingKeyMessage;
        if (_sessionAiKey != null) return _sessionAiKey;
        try
        {
            if (_aiVault?.Read() is { } saved) return saved;
        }
        catch (Win32Exception) { message = "Cannot read the saved key. Check Settings → CopperPlay."; }
        RefreshCopperPlay();
        return null;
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
