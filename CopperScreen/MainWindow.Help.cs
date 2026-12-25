using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;

namespace CopperScreen;

internal sealed partial class MainWindow
{
    private Task ShowCopperScreenHelpAsync()
    {
        ReleaseInteractiveInput();
        RefreshCopperPlay();
        var dialog = new Window
        {
            Title = "CopperScreen Help", Width = 660, Height = 535, MinWidth = 390, MinHeight = 350,
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        var body = new StackPanel { Spacing = 12, Margin = new Thickness(18) };
        dialog.Content = new ScrollViewer { Content = body };

        var quick = CreateSettingsGroupForm();
        foreach (var (action, shortcut) in new[]
        {
            ("Start a game", "Drop it on the launcher"),
            ("Joystick mode", "Num Lock"),
            ("Release mouse", "F10"),
            ("Shortcuts", "F1"),
            ("Save slots", "More → Save states"),
            ("Bug report", "More → Report a bug")
        })
            quick.Children.Add(CreateSettingsRow(action, new TextBlock { Text = shortcut, TextWrapping = Avalonia.Media.TextWrapping.Wrap }));
        var offline = SettingsHelp("Quick help (offline)", quick);
        offline.IsExpanded = !CopperPlayConfigured;
        body.Children.Add(offline);
        body.Children.Add(CommandGroup(
            CreatePanelButton("Longplay", () => _ = OpenGameLongplayAsync(dialog)),
            CreatePanelButton("Lemmings longplay", () => _ = OpenLemmingsLongplayAsync(dialog))));
        if (CopperPlayConfigured) AddCopperPlayHelp(dialog, body);
        else body.Children.Add(CreatePanelButton("Configure CopperPlay…", () =>
        {
            dialog.Close();
            ShowSettingsWindow();
            SelectSettingsPage(CopperPlayPage);
        }));
        body.Children.Add(CreatePanelButton("Close", dialog.Close));
        return dialog.ShowDialog(this);
    }

    private void AddCopperPlayHelp(Window dialog, StackPanel body)
    {
        body.Children.Add(SettingsHelp("Game hint", CreateGameHintHelp(dialog)));
        body.Children.Add(SettingsHelp("Game guides", CreateGameGuideSearchHelp(dialog)));
        var startup = CreateSettingsGroupForm();
        var symptom = new ComboBox { ItemsSource = DiagnosticSymptoms.Select(s => s.Label).ToArray(), SelectedIndex = 0 };
        startup.Children.Add(CreateSettingsRow("Observed symptom", symptom));
        var review = new Button { Content = "Analyze startup problem" };
        var startupHint = _runtime?.IsCd32 == true ? "Unavailable for CD32." :
            "Preview a small machine report before deciding whether to send it to OpenAI.";
        review.IsEnabled = _runtime?.IsCd32 != true;
        review.Click += async (_, _) =>
        {
            if (_runtime?.IsCd32 == true || (uint)symptom.SelectedIndex >= (uint)DiagnosticSymptoms.Length) return;
            var report = CaptureReportForSymptom(DiagnosticSymptoms[symptom.SelectedIndex].Symptom);
            await OpenStartupAnalysisAsync(dialog, report, (payload, token) =>
            {
                if (ReadAiKey(out var message) is not { } key) throw new CopperScreenAiException(message);
                return new CopperScreenAiStartup(AiHttp.Value).AnalyzeAsync(key, payload, token);
            });
        };
        startup.Children.Add(WithPopupHint(review, "Analyze startup problem", startupHint));
        body.Children.Add(SettingsHelp("Startup analysis", startup));

        var usage = CreateSettingsGroupForm();
        var question = new TextBox
        {
            PlaceholderText = "Ask how to use CopperScreen", AcceptsReturn = true, MinHeight = 65,
            MaxLength = CopperScreenUsageQuestion.MaxLength, TextWrapping = Avalonia.Media.TextWrapping.Wrap
        };
        AutomationProperties.SetName(question, "Question about CopperScreen");
        var questionStatus = SettingsNote("");
        AutomationProperties.SetName(questionStatus, "Usage question status");
        var ask = new Button { Content = "Preview question" };
        ask.Click += async (_, _) =>
        {
            if (CopperScreenUsageQuestion.Create(question.Text) is not { } safeQuestion)
            {
                questionStatus.Text = "Enter a short question without an API key.";
                return;
            }
            questionStatus.Text = "";
            await OpenUsageQuestionAsync(dialog, safeQuestion, (payload, token) =>
            {
                if (ReadAiKey(out var message) is not { } key) throw new CopperScreenAiException(message);
                return new CopperScreenAiStartup(AiHttp.Value).AskUsageAsync(key, payload, token);
            });
        };
        usage.Children.Add(WithPopupHint(question, "Question about CopperScreen",
            "Ask about controls, disks or save states. Leave out passwords, API keys and private paths."));
        usage.Children.Add(ask);
        usage.Children.Add(questionStatus);
        body.Children.Add(SettingsHelp("Ask about CopperScreen", usage));
    }

    internal static Task OpenUsageQuestionAsync(Window owner, CopperScreenUsageQuestion question,
        Func<CopperScreenUsageQuestion, CancellationToken, Task<CopperScreenUsageAnswer>> ask)
        => OpenAiPreviewAsync(owner, "Review usage question",
            "The question below and built-in CopperScreen guide notes are sent only if you choose Analyze with AI. No machine state is included.",
            question.Text, "CopperScreen usage answer", async token =>
            {
                var response = await ask(question, token);
                return response.Declined
                    ? "This request couldn't be answered here. Try asking how to use CopperScreen, for example how to swap a disk or configure controls."
                    : $"AI help\n\n{response.Answer}\n\nGuide reference: {response.Reference}";
            });
}
