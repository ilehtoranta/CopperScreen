using System.Reflection;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Input.Platform;
using Avalonia.LogicalTree;
using CopperScreen;

namespace CopperScreen.Tests;

[Collection("Desktop UI")]
public sealed class AiStartupUiTests(LaunchUiFixture ui)
{
    [Fact]
    public Task DesktopSettingsHaveAnAiPageWithAMaskedKeyField() => ui.Session.Dispatch(() =>
    {
        var path = Path.Combine(Path.GetTempPath(), "copperscreen-ai-ui-" + Guid.NewGuid().ToString("N"));
        var app = new MainWindow([], new CopperScreenRecentSession(path));
        app.Show();
        try
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            typeof(MainWindow).GetMethod("ShowSettingsWindow", flags)!.Invoke(app, null);
            var settings = (Window)typeof(MainWindow).GetField("_settingsWindow", flags)!.GetValue(app)!;
            Click(Command(settings, "AI"));
            var input = Named<TextBox>(settings, "OpenAI API key");
            Assert.NotEqual('\0', input.PasswordChar);
            Assert.False(input.IsUndoEnabled);
            Assert.DoesNotContain(settings.GetLogicalDescendants().OfType<Button>(), b => Equals(b.Content, "Analyze startup problem"));
            Assert.DoesNotContain(settings.GetLogicalDescendants().OfType<Button>(), b => Equals(b.Content, "Preview bug report"));
        }
        finally
        {
            app.Close();
            if (Directory.Exists(path)) Directory.Delete(path, true);
        }
    }, CancellationToken.None);

    [Fact]
    public Task AdvancedModelChoicesAreOptInAndPersistWithoutAnApiKey() => ui.Session.Dispatch(() =>
    {
        var path = Path.Combine(Path.GetTempPath(), "copperscreen-ai-model-ui-" + Guid.NewGuid().ToString("N"));
        var session = new CopperScreenRecentSession(path);
        var app = new MainWindow([], session);
        app.Show();
        try
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            typeof(MainWindow).GetMethod("ShowSettingsWindow", flags)!.Invoke(app, null);
            var settings = (Window)typeof(MainWindow).GetField("_settingsWindow", flags)!.GetValue(app)!;
            Click(Command(settings, "AI"));
            var advanced = settings.GetLogicalDescendants().OfType<Expander>()
                .Single(c => Equals(c.Header, "Advanced model settings"));
            Assert.False(advanced.IsExpanded);
            advanced.IsExpanded = true;
            var hint = Named<ComboBox>(settings, "Game hint model");
            var debug = Named<ComboBox>(settings, "Debugger model");
            Assert.False(hint.IsEditable);
            Assert.False(debug.IsEditable);
            Assert.Equal(0, hint.SelectedIndex);
            Assert.Equal(0, debug.SelectedIndex);
            hint.SelectedIndex = 1;
            debug.SelectedIndex = 1;
            Assert.Equal(CopperScreenAiStartup.Model, session.AiModels.Debugger.Id);
            // Do not touch the user's session key or Credential Manager.
            Click(Command(settings, "Save model choices"));
            Assert.Equal("Model choices saved.", Named<TextBlock>(settings, "Model settings status").Text);
            var reloaded = new CopperScreenRecentSession(path);
            Assert.Equal("gpt-6-luna", reloaded.AiModels.GameHint.Id);
            Assert.Equal("gpt-5.4", reloaded.AiModels.Debugger.Id);
            hint.SelectedIndex = 0;
            debug.SelectedIndex = 0;
            Click(Command(settings, "Save model choices"));
            Assert.Equal(CopperScreenAiStartup.Model, new CopperScreenRecentSession(path).AiModels.GameHint.Id);
            Assert.Equal(CopperScreenAiStartup.Model, new CopperScreenRecentSession(path).AiModels.Debugger.Id);
        }
        finally
        {
            app.Close();
            if (Directory.Exists(path)) Directory.Delete(path, true);
        }
    }, CancellationToken.None);

    [Fact]
    public Task OfflineBugReportCanBeOpenedAndCopiedFromMore() => ui.Session.Dispatch(async () =>
    {
        var path = Path.Combine(Path.GetTempPath(), "copperscreen-bug-report-ui-" + Guid.NewGuid().ToString("N"));
        var app = new MainWindow([], new CopperScreenRecentSession(path));
        app.Show();
        try
        {
            var flyout = Assert.IsType<Flyout>(Named<Button>(app, "More").Flyout);
            var menu = Assert.IsType<StackPanel>(Assert.IsType<ScrollViewer>(flyout.Content).Content);
            Click(menu.Children.OfType<Button>().Single(b => Equals(b.Content, "Report a bug")));
            var dialog = Assert.Single(app.OwnedWindows);
            Assert.Equal("Report a bug", dialog.Title);
            Named<ComboBox>(dialog, "Observed symptom").SelectedIndex = 2;
            var preview = Named<TextBox>(dialog, "Bug report draft");
            Assert.True(preview.IsReadOnly);
            Assert.DoesNotContain(dialog.GetLogicalDescendants().OfType<Button>(), b => Equals(b.Content, "Analyze with AI"));
            Assert.Contains("Selected symptom: Insert disk screen", preview.Text);
            Click(Command(dialog, "Copy bug report"));
            Assert.Contains("## Steps to reproduce", preview.Text);
            Assert.Equal(preview.Text, await dialog.Clipboard!.TryGetTextAsync());
            Click(Command(dialog, "Close"));
            return true;
        }
        finally
        {
            app.Close();
            if (Directory.Exists(path)) Directory.Delete(path, true);
        }
    }, CancellationToken.None);

    [Fact]
    public Task PreviewDoesNotUseTheApiBeforeExplicitSend() => ui.Session.Dispatch(async () =>
    {
        var owner = new Window();
        owner.Show();
        try
        {
            var report = CopperScreenAiReport.Capture(new(), null, false, false, CopperScreenBootSymptom.InsertDisk);
            var sent = 0;
            Task<CopperScreenAiDiagnosis> Analyze(CopperScreenAiReport actual, CancellationToken token)
            {
                Assert.Same(report, actual);
                Assert.False(token.IsCancellationRequested);
                sent++;
                return Task.FromResult(new CopperScreenAiDiagnosis("No floppy.", "Insert a bootable floppy."));
            }

            var first = MainWindow.OpenStartupAnalysisAsync(owner, report, Analyze);
            var dialog = Assert.Single(owner.OwnedWindows);
            Assert.Equal(report.Preview(), Named<TextBox>(dialog, "Report to send to OpenAI").Text);
            Assert.Equal(0, sent);
            Assert.DoesNotContain(dialog.GetLogicalDescendants().OfType<Button>(), b => Equals(b.Content, "Copy bug report"));
            Assert.Equal(0, sent);
            Click(Command(dialog, "Close"));
            await first;
            Assert.Equal(0, sent);

            var second = MainWindow.OpenStartupAnalysisAsync(owner, report, Analyze);
            dialog = Assert.Single(owner.OwnedWindows);
            var analyzeButton = Command(dialog, "Analyze with AI");
            Assert.Equal("The previewed diagnostic data will be sent to OpenAI using your API key.", ToolTip.GetTip(analyzeButton));
            Assert.Equal(ToolTip.GetTip(analyzeButton), AutomationProperties.GetHelpText(analyzeButton));
            Click(analyzeButton);
            Assert.Equal(1, sent);
            Assert.Contains("Insert a bootable floppy.", Named<TextBox>(dialog, "Startup analysis result").Text);
            Assert.False(analyzeButton.IsEnabled);
            Click(Command(dialog, "Close"));
            await second;
            return true;
        }
        finally
        {
            foreach (var dialog in owner.OwnedWindows.ToArray()) dialog.Close();
            owner.Close();
        }
    }, CancellationToken.None);

    [Fact]
    public Task DebuggerPreviewDoesNotSendUntilConfirmed() => ui.Session.Dispatch(async () =>
    {
        var owner = new Window();
        owner.Show();
        try
        {
            var excerpt = CopperScreenAiDebuggerExcerpt.FromDisassembly(["MOVEQ #1,D0", "PRIVATE LINE", "RTS"], [2, 0])!;
            var sent = 0;
            var opened = MainWindow.OpenDebuggerExplanationAsync(owner, excerpt, (actual, _) =>
            {
                Assert.Same(excerpt, actual);
                sent++;
                return Task.FromResult(new CopperScreenAiDebugExplanation("Line 1 sets D0.", "No register trace is shown."));
            });
            var dialog = Assert.Single(owner.OwnedWindows);
            Assert.Equal(0, sent);
            Assert.DoesNotContain("PRIVATE LINE", Named<TextBox>(dialog, "Report to send to OpenAI").Text);
            Assert.DoesNotContain(dialog.GetLogicalDescendants().OfType<Button>(), b => Equals(b.Content, "Copy bug report"));
            Click(Command(dialog, "Analyze with AI"));
            Assert.Equal(1, sent);
            var output = Named<TextBox>(dialog, "Debugger explanation").Text;
            Assert.Contains("What the lines show: Line 1 sets D0.", output);
            Assert.Contains("Interpretation and limits: No register trace is shown.", output);
            Click(Command(dialog, "Close"));
            await opened;
            return true;
        }
        finally
        {
            foreach (var dialog in owner.OwnedWindows.ToArray()) dialog.Close();
            owner.Close();
        }
    }, CancellationToken.None);

    [Fact]
    public Task MainScreenHelpOpensBothPreviewsWithoutSending() => ui.Session.Dispatch(async () =>
    {
        var path = Path.Combine(Path.GetTempPath(), "copperscreen-help-ui-" + Guid.NewGuid().ToString("N"));
        var app = new MainWindow([], new CopperScreenRecentSession(path));
        app.Show();
        try
        {
            Click(Named<Button>(app, "Help"));
            var help = Assert.Single(app.OwnedWindows);
            Assert.Equal("CopperScreen Help", help.Title);
            Assert.False(Command(help, "Preview game picture").IsEnabled);
            Assert.True(Command(help, "Search game guides").IsEnabled);
            Click(Command(help, "Search game guides"));
            Assert.Empty(help.OwnedWindows);
            Named<TextBox>(help, "Game name for guide search").Text = "Lemmings";
            Named<TextBox>(help, "Guide search question").Text = "How does the basher work?";
            Click(Command(help, "Search game guides"));
            var search = Assert.Single(help.OwnedWindows);
            Assert.Equal("Review game guide search", search.Title);
            Assert.Contains("Game: Lemmings", Named<TextBox>(search, "Game guide search to send to OpenAI").Text);
            Assert.Empty(search.GetLogicalDescendants().OfType<Image>());
            Click(Command(search, "Close"));
            Assert.Contains(help.GetLogicalDescendants().OfType<Expander>(), c => Equals(c.Header, "Quick help (offline)"));
            var question = Named<TextBox>(help, "Question about CopperScreen");
            var previewQuestion = Command(help, "Preview question");
            Named<ComboBox>(help, "Observed symptom").SelectedIndex = 2;
            Click(Command(help, "Analyze startup problem"));
            var preview = Assert.Single(help.OwnedWindows);
            Assert.Equal("Review startup report", preview.Title);
            Assert.Contains("InsertDisk", (await WaitForPreview(preview)).Text);
            Click(Command(preview, "Close"));

            Assert.True(help.IsVisible);
            question.Text = "How do I release the mouse?";
            Click(previewQuestion);
            preview = Assert.Single(help.OwnedWindows);
            Assert.Equal("Review usage question", preview.Title);
            Assert.Equal(question.Text, (await WaitForPreview(preview)).Text);
            Click(Command(preview, "Close"));
            Click(Command(help, "Close"));
            await Task.Yield();
            return true;
        }
        finally
        {
            foreach (var dialog in app.OwnedWindows.ToArray())
            {
                foreach (var child in dialog.OwnedWindows.ToArray()) child.Close();
                dialog.Close();
            }
            app.Close();
            if (Directory.Exists(path)) Directory.Delete(path, true);
        }
    }, CancellationToken.None);

    [Fact]
    public Task UsagePreviewRequiresConfirmationAndDisplaysTheAnswer() => ui.Session.Dispatch(async () =>
    {
        var owner = new Window();
        owner.Show();
        try
        {
            var question = CopperScreenUsageQuestion.Create("How do I release the mouse?")!;
            var sent = 0;
            var opened = MainWindow.OpenUsageQuestionAsync(owner, question, (actual, _) =>
            {
                Assert.Same(question, actual);
                sent++;
                return Task.FromResult(new CopperScreenUsageAnswer("Press F10.", "PLAYING.md — Controls"));
            });
            var dialog = Assert.Single(owner.OwnedWindows);
            Assert.Equal(0, sent);
            Click(Command(dialog, "Analyze with AI"));
            Assert.Equal(1, sent);
            Assert.Contains("Press F10.", Named<TextBox>(dialog, "CopperScreen usage answer").Text);
            Click(Command(dialog, "Close"));
            await opened;
            return true;
        }
        finally
        {
            foreach (var dialog in owner.OwnedWindows.ToArray()) dialog.Close();
            owner.Close();
        }
    }, CancellationToken.None);

    [Fact]
    public Task GameHintRequiresConfirmationAndUsesTheReviewedPicture() => ui.Session.Dispatch(async () =>
    {
        var owner = new Window();
        owner.Show();
        try
        {
            var hint = CopperScreenAiGameHint.Create([0xFF00, 0xFF0000], 2, 1, "What should I try?")!;
            var sent = 0;
            Task<CopperScreenAiGameHintAnswer> Ask(CopperScreenAiGameHint actual, CancellationToken token)
            {
                Assert.Same(hint, actual);
                Assert.False(token.IsCancellationRequested);
                sent++;
                return Task.FromResult(new CopperScreenAiGameHintAnswer("Two colors.", "Look for a match."));
            }
            var preview = MainWindow.OpenGameHintAsync(owner, hint, Ask, CopperScreenAiModels.GameHintOptions[1]);
            var dialog = Assert.Single(owner.OwnedWindows);
            Assert.Contains("GPT-6 Luna", Named<TextBlock>(dialog, "AI model for this request").Text);
            Assert.NotNull(Named<Image>(dialog, "Game picture to send to OpenAI").Source);
            Assert.Equal(hint.Question, Named<TextBox>(dialog, "Game question to send to OpenAI").Text);
            Assert.Equal(0, sent);
            Click(Command(dialog, "Close"));
            await preview;
            Assert.Equal(0, sent);

            preview = MainWindow.OpenGameHintAsync(owner, hint, Ask);
            dialog = Assert.Single(owner.OwnedWindows);
            var button = Command(dialog, "Analyze with AI");
            Assert.Equal(ToolTip.GetTip(button), AutomationProperties.GetHelpText(button));
            Click(button);
            Assert.Equal(1, sent);
            Assert.False(button.IsEnabled);
            Assert.Contains("Hint: Look for a match.", Named<TextBox>(dialog, "Game hint result").Text);
            Click(Command(dialog, "Close"));
            await preview;
            return true;
        }
        finally
        {
            foreach (var dialog in owner.OwnedWindows.ToArray()) dialog.Close();
            owner.Close();
        }
    }, CancellationToken.None);

    [Fact]
    public Task GameHintDeclineShowsOnlyTheAppRedirect() => ui.Session.Dispatch(async () =>
    {
        var owner = new Window();
        owner.Show();
        try
        {
            var hint = CopperScreenAiGameHint.Create([0xFFFFFF], 1, 1, "Off-topic test")!;
            var opened = MainWindow.OpenGameHintAsync(owner, hint, (_, _) =>
                Task.FromResult(new CopperScreenAiGameHintAnswer("DO-NOT-SHOW", "DO-NOT-SHOW", Declined: true)));
            var dialog = Assert.Single(owner.OwnedWindows);
            var button = Command(dialog, "Analyze with AI");
            Click(button);
            var result = Named<TextBox>(dialog, "Game hint result");
            Assert.Contains("Try asking about your next move", result.Text);
            Assert.DoesNotContain("DO-NOT-SHOW", result.Text);
            Assert.False(button.IsEnabled);
            dialog.Close();
            await opened;
            return true;
        }
        finally
        {
            foreach (var dialog in owner.OwnedWindows.ToArray()) dialog.Close();
            owner.Close();
        }
    }, CancellationToken.None);

    [Fact]
    public Task GameGuideSearchRequiresConfirmationAndRendersAnExplicitSourceLink() => ui.Session.Dispatch(async () =>
    {
        var owner = new Window();
        owner.Show();
        try
        {
            var query = CopperScreenAiGuideQuery.Create("Lemmings", "How does the basher work?")!;
            var source = new Uri("https://www.lemonamiga.com/doc/lemmings/1100");
            var calls = 0;
            Task<CopperScreenAiGuideAnswer?> Search(CopperScreenAiGuideQuery actual, CancellationToken token)
            {
                Assert.Same(query, actual);
                Assert.False(token.IsCancellationRequested);
                calls++;
                return Task.FromResult<CopperScreenAiGuideAnswer?>(new("Bash sideways.", [source]));
            }
            var first = MainWindow.OpenGameGuideSearchAsync(owner, query, Search);
            var dialog = Assert.Single(owner.OwnedWindows);
            Assert.Equal(query.Preview(), Named<TextBox>(dialog, "Game guide search to send to OpenAI").Text);
            Assert.Equal(0, calls);
            Click(Command(dialog, "Close"));
            await first;
            Assert.Equal(0, calls);

            var second = MainWindow.OpenGameGuideSearchAsync(owner, query, Search);
            dialog = Assert.Single(owner.OwnedWindows);
            var send = Command(dialog, "Search with AI");
            Click(send);
            Click(send);
            Assert.Equal(1, calls);
            Assert.False(send.IsEnabled);
            var output = Named<TextBlock>(dialog, "Sourced game guide hint");
            Assert.True(output.IsVisible);
            var inline = Assert.Single(output.Inlines!.OfType<Avalonia.Controls.Documents.InlineUIContainer>());
            Assert.Equal(source, Assert.IsType<HyperlinkButton>(inline.Child).NavigateUri);
            Click(Command(dialog, "Close"));
            await second;
            return true;
        }
        finally
        {
            foreach (var dialog in owner.OwnedWindows.ToArray()) dialog.Close();
            owner.Close();
        }
    }, CancellationToken.None);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task DebuggerStopOnlySendsOnConfirmation(bool compare) => ui.Session.Dispatch(async () =>
    {
        var owner = new Window();
        owner.Show();
        try
        {
            var input = new CopperScreenAiDebuggerStopRequest("exact reviewed stop text", compare);
            var count = 0;
            Task<CopperScreenAiDebugExplanation> Explain(CopperScreenAiDebuggerStopRequest actual, CancellationToken token)
            {
                Assert.Same(input, actual);
                Assert.False(token.IsCancellationRequested);
                count++;
                return Task.FromResult(new CopperScreenAiDebugExplanation("Recorded reason.", "Inspect the previous register value."));
            }
            var first = MainWindow.OpenDebuggerStopPreviewAsync(owner, input, Explain, CopperScreenAiModels.DebuggerOptions[1]);
            var dialog = Assert.Single(owner.OwnedWindows);
            Assert.Equal("Model: GPT-5.4. API charges may apply.", Named<TextBlock>(dialog, "AI model for this request").Text);
            Assert.Equal(input.Preview, Named<TextBox>(dialog, "Debugger stop excerpt to send to OpenAI").Text);
            Assert.Equal(0, count);
            Click(Command(dialog, "Close"));
            await first;
            Assert.Equal(0, count);

            var second = MainWindow.OpenDebuggerStopPreviewAsync(owner, input, Explain);
            dialog = Assert.Single(owner.OwnedWindows);
            Click(Command(dialog, "Analyze with AI"));
            Assert.Equal(1, count);
            Assert.Contains("Possible explanation and next check:", Named<TextBox>(dialog, "Debugger stop result").Text);
            Click(Command(dialog, "Close"));
            await second;
            return true;
        }
        finally
        {
            foreach (var dialog in owner.OwnedWindows.ToArray()) dialog.Close();
            owner.Close();
        }
    }, CancellationToken.None);

    private static async Task<TextBox> WaitForPreview(Window window)
    {
        for (var attempt = 0; attempt < 30; attempt++)
        {
            window.UpdateLayout();
            var preview = window.GetLogicalDescendants().OfType<TextBox>()
                .FirstOrDefault(c => AutomationProperties.GetName(c) == "Report to send to OpenAI");
            if (preview is not null) return preview;
            await Task.Delay(20);
        }
        throw new InvalidOperationException("The preview field did not appear in " + window.Title);
    }

    private static T Named<T>(Window root, string name) where T : Control => root.GetLogicalDescendants()
        .OfType<T>().Single(c => AutomationProperties.GetName(c) == name);
    private static Button Command(Window root, string text) => root.GetLogicalDescendants()
        .OfType<Button>().Single(b => Equals(b.Content, text) || b.Content is TextBlock label && label.Text == text);
    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
}
