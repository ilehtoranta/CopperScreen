using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;

namespace CopperScreen;

internal sealed partial class MainWindow
{
    private Task ShowCopperScreenHelpAsync()
    {
        ReleaseInteractiveInput();
        var dialog = new Window
        {
            Title = "CopperScreen Help", Width = 660, Height = 535, MinWidth = 390, MinHeight = 350,
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        var body = new StackPanel { Spacing = 12, Margin = new Thickness(18) };
        dialog.Content = new ScrollViewer { Content = body };

        body.Children.Add(CreateGameHintHelp(dialog));
        body.Children.Add(CreateGameGuideSearchHelp(dialog));
        body.Children.Add(CreatePanelButton("AI longplay", () => _ = OpenGameLongplayAsync(dialog)));
        body.Children.Add(new Expander { Header = "Longplay qualification example",
            Content = CreatePanelButton("AI longplay: Lemmings", () => _ = OpenLemmingsLongplayAsync(dialog)) });
        var startup = CreateSettingsGroupForm();
        var symptom = new ComboBox { ItemsSource = DiagnosticSymptoms.Select(s => s.Label).ToArray(), SelectedIndex = 0 };
        startup.Children.Add(CreateSettingsRow("Observed symptom", symptom));
        var review = new Button { Content = "Analyze startup problem" };
        var startupNote = SettingsNote(_runtime?.IsCd32 == true
            ? "Startup analysis currently covers Amiga computer profiles, not CD32."
            : "Preview a small machine report before deciding whether to send it to OpenAI.");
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
        startup.Children.Add(startupNote);
        startup.Children.Add(review);
        body.Children.Add(CreateSettingsGroup("Startup analysis", startup));

        var usage = CreateSettingsGroupForm();
        usage.Children.Add(SettingsNote("For example: How do I swap floppy disks, release the mouse, or load a save state? Do not include passwords, API keys, or private paths."));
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
        usage.Children.Add(question);
        usage.Children.Add(ask);
        usage.Children.Add(questionStatus);
        body.Children.Add(CreateSettingsGroup("Ask about CopperScreen", usage));

        body.Children.Add(new Expander
        {
            Header = "Quick help (offline)",
            Content = SettingsNote("Drop a game on the launcher to start. Use Inputs to check controls and Num Lock to switch keyboard joystick mode. F10 releases the mouse. More > Save states opens save slots. More > Report a bug copies a local draft.")
        });
        body.Children.Add(SettingsNote("Analyze with AI and Search with AI send their preview using your API key. The longplay experiment requests separate consent for its run. Manage the key in Settings > AI."));
        body.Children.Add(CreatePanelButton("Close", dialog.Close));
        return dialog.ShowDialog(this);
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
