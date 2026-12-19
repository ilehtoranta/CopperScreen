using System.Reflection;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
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
            Click(Command(dialog, "Close"));
            await first;
            Assert.Equal(0, sent);

            var second = MainWindow.OpenStartupAnalysisAsync(owner, report, Analyze);
            dialog = Assert.Single(owner.OwnedWindows);
            Click(Command(dialog, "Send report to OpenAI"));
            Assert.Equal(1, sent);
            Assert.Contains("Insert a bootable floppy.", Named<TextBox>(dialog, "Startup analysis result").Text);
            Assert.False(Command(dialog, "Send report to OpenAI").IsEnabled);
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

    private static T Named<T>(Window root, string name) where T : Control => root.GetLogicalDescendants()
        .OfType<T>().Single(c => AutomationProperties.GetName(c) == name);
    private static Button Command(Window root, string text) => root.GetLogicalDescendants()
        .OfType<Button>().Single(b => Equals(b.Content, text) || b.Content is TextBlock label && label.Text == text);
    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
}
