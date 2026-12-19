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
            Assert.True(Command(settings, "Analyze startup problem").IsEnabled);
            Assert.DoesNotContain(settings.GetLogicalDescendants().OfType<Button>(), b => Equals(b.Content, "Preview bug report"));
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

    private static T Named<T>(Window root, string name) where T : Control => root.GetLogicalDescendants()
        .OfType<T>().Single(c => AutomationProperties.GetName(c) == name);
    private static Button Command(Window root, string text) => root.GetLogicalDescendants()
        .OfType<Button>().Single(b => Equals(b.Content, text) || b.Content is TextBlock label && label.Text == text);
    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
}
