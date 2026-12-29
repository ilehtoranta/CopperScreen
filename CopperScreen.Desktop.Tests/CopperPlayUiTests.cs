using System.Reflection;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.Platform.Storage;
using CopperScreen;

namespace CopperScreen.Tests;

internal static class CopperPlayUi
{
    internal static Button Command(Window window, string name) => window.GetLogicalDescendants().OfType<Button>()
        .Single(b => Equals(b.Content, name) || b.Content is TextBlock t && t.Text == name);

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    internal static Button Longplay(MainWindow window, string name)
    {
        var menu = window.GetLogicalDescendants().OfType<Button>().Single(b => AutomationProperties.GetName(b) == "Longplay");
        var panel = Assert.IsType<ScrollViewer>(Assert.IsType<Flyout>(menu.Flyout).Content);
        return panel.GetLogicalDescendants().OfType<Button>()
            .Single(b => Equals(b.Content, name) || b.Content is TextBlock t && t.Text == name);
    }

    internal static Window Open(MainWindow window)
    {
        typeof(MainWindow).GetMethod("ShowSettingsWindow", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, null);
        var settings = window.OwnedWindows.Single(w => w.Title == "CopperScreen Settings");
        Click(Command(settings, "CopperPlay"));
        return settings;
    }

    internal static void UseSessionKey(Window settings)
    {
        var key = settings.GetLogicalDescendants().OfType<TextBox>().Single(b => AutomationProperties.GetName(b) == "OpenAI API key");
        key.Text = "sk-test-local-preview-only";
        var use = Command(settings, "Use key");
        Assert.True(use.IsEnabled);
        Click(use);
        Assert.True(string.IsNullOrEmpty(key.Text));
    }

    internal static void Configure(MainWindow window)
    {
        var settings = Open(window);
        UseSessionKey(settings);
        settings.Close();
    }
}

public sealed partial class LaunchWorkflowTests
{
    [Fact]
    public Task LongplayMenuOffersOfflineSamplesAndVideoDefaults() => Ui(() =>
    {
        var session = new CopperScreenRecentSession(_root);
        var window = new MainWindow([], session);
        window.Show();
        try
        {
            foreach (var name in new[] { "Open playthrough…", "Resume longplay…", "Rainbow Islands · 28 rounds", "Lotus 2 · 8 courses" })
                Assert.True(CopperPlayUi.Longplay(window, name).IsEnabled);
            Click(CopperPlayUi.Longplay(window, "Video export settings"));
            var dialog = window.OwnedWindows.Single(w => w.Title == "Video export settings");
            var mode = dialog.GetLogicalDescendants().OfType<ComboBox>().Single(c => c.Items.Contains("All longplays"));
            mode.SelectedIndex = 1;
            Click(CopperPlayUi.Command(dialog, "Save settings"));
            Assert.Equal(LongplayVideoMode.All, new CopperScreenRecentSession(_root).VideoOptions.Mode);
        }
        finally { window.Close(); }
    });

    [Fact]
    public Task CopperPlayHidesOnlineCommandsUntilConfiguredAndAfterForget() => Ui(() =>
    {
        var window = new MainWindow([], new CopperScreenRecentSession(_root));
        window.Show();
        try
        {
            Window Help()
            {
                Click(Named<Button>(window, "Help"));
                return window.OwnedWindows.Single(w => w.Title == "CopperScreen Help");
            }
            void Offline(Window help)
            {
                Assert.True(help.GetLogicalDescendants().OfType<Expander>().Single().IsExpanded);
                Assert.DoesNotContain(help.GetLogicalDescendants().OfType<Button>(), b =>
                    b.Content is "Analyze startup problem" or "Search game guides" or "Preview question" or "Preview game picture");
                Assert.DoesNotContain(help.GetLogicalDescendants().OfType<Button>(), b => Equals(b.Content, "Longplay"));
                Assert.True(CopperPlayUi.Longplay(window, "New longplay").IsEnabled);
            }
            var help = Help();
            Offline(help);
            Capture(help, "copperplay-offline-help");
            Click(CopperPlayUi.Command(help, "Configure CopperPlay…"));
            var settings = SettingsField<Window>(window, "_settingsWindow");
            Assert.True(settings.IsVisible);
            var status = Named<TextBlock>(settings, "Status");
            var forget = CopperPlayUi.Command(settings, "Forget key");
            var models = settings.GetLogicalDescendants().OfType<Expander>().Single(e => e.Header is "Models");
            Assert.Equal("Not configured", status.Text);
            Assert.False(forget.IsVisible);
            Assert.False(models.IsVisible);
            Capture(settings, "copperplay-empty");
            Named<TextBox>(settings, "OpenAI API key").Text = "invalid";
            Click(CopperPlayUi.Command(settings, "Use key"));
            Assert.False(models.IsVisible);
            CopperPlayUi.UseSessionKey(settings);
            Assert.Equal("Session only", status.Text);
            Assert.True(models.IsVisible);
            Assert.True(forget.IsVisible);
            Assert.True(CopperPlayUi.Command(window, "Explain selection").IsVisible);
            Assert.False(SettingsField<TextBlock>(window, "_settingsStatus").IsVisible);
            Capture(settings, "copperplay-session");
            settings.Close();
            help = Help();
            Assert.True(CopperPlayUi.Command(help, "Search game guides").IsEnabled);
            Capture(help, "copperplay-help");
            help.Close();
            CopperPlayUi.Open(window);
            Click(forget);
            Assert.Equal("Not configured", status.Text);
            Assert.False(CopperPlayUi.Command(window, "Explain selection").IsVisible);
            Assert.True(CopperPlayUi.Command(window, "Mark baseline").IsVisible);
            settings.Close();
            help = Help();
            Offline(help);
            help.Close();
            Assert.DoesNotContain("sk-test-", File.ReadAllText(Path.Combine(_root, "recent-session.json")));
        }
        finally { window.Close(); }
    });

    [Fact]
    public Task CopperPlaySessionOverridePreservesRememberedKeyUntilForget() => Ui(() =>
    {
        if (!OperatingSystem.IsWindows()) return;
        var vault = new CopperScreenAiKeyVault("CopperScreen/tests/" + Guid.NewGuid().ToString("N"));
        var window = new MainWindow([], new CopperScreenRecentSession(_root), vault);
        window.Show();
        try
        {
            var settings = CopperPlayUi.Open(window);
            Named<CheckBox>(settings, "Remember key").IsChecked = true;
            Named<TextBox>(settings, "OpenAI API key").Text = "sk-test-remembered-key";
            Click(CopperPlayUi.Command(settings, "Use key"));
            Assert.True(vault.HasKey);
            Assert.Equal("Remembered", Named<TextBlock>(settings, "Status").Text);
            CopperPlayUi.UseSessionKey(settings);
            Assert.Contains("Session only", Named<TextBlock>(settings, "Status").Text);
            Assert.Equal("sk-test-remembered-key", vault.Read());
            Click(CopperPlayUi.Command(settings, "Forget key"));
            Assert.False(vault.HasKey);
            Assert.Null(vault.Read());
        }
        finally { window.Close(); vault.Forget(); }
    });

    private void SetLongplayPicker(Window run, string? disk = null)
    {
        var file = DispatchProxy.Create<IStorageFile, PickerProxy>();
        var folder = DispatchProxy.Create<IStorageFolder, PickerProxy>();
        ((PickerProxy)file).Handle = m => disk != null && m.Name == "get_Path" ? new Uri(Path.GetFullPath(disk)) : throw new NotSupportedException(m.Name);
        ((PickerProxy)folder).Handle = m => m.Name == "get_Path" ? new Uri(_root) : throw new NotSupportedException(m.Name);
        var provider = DispatchProxy.Create<IStorageProvider, PickerProxy>();
        ((PickerProxy)provider).Handle = m => m.Name switch
        {
            "OpenFolderPickerAsync" => Task.FromResult<IReadOnlyList<IStorageFolder>>([folder]),
            "OpenFilePickerAsync" when disk != null => Task.FromResult<IReadOnlyList<IStorageFile>>([file]),
            _ => throw new NotSupportedException(m.Name)
        };
        typeof(TopLevel).GetField("_storageProvider", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(run, provider);
    }

#if COPPERPLAY_FEEDBACK
    [AutonomousMediaTests.FloppyFact(AutonomousMediaTests.Rainbow)]
    public Task AutonomousMediaRainbowOpening() =>
        OpenAutonomous(AutonomousMediaTests.Rainbow, "Rainbow-Islands", "Play next round");

    [AutonomousMediaTests.FloppyFact(AutonomousMediaTests.Lotus)]
    public Task AutonomousMediaLotusOpening() =>
        OpenAutonomous(AutonomousMediaTests.Lotus, "Lotus-2", "Play next course");

    // Exercise the real picker, menu controls and consent boundary. No Play
    // command is sent. The transport tests use a separate local responder.
    private Task OpenAutonomous(string media, string name, string next) => UiAsync(async () =>
    {
        string disk = Environment.GetEnvironmentVariable(media)!;
        string rom = Environment.GetEnvironmentVariable(AutonomousMediaTests.Rom)!;
        var recent = new CopperScreenRecentSession(_root);
        var options = CopperScreenStartupOptions.Parse(["--profile", "lightweight-a500-kickstart13",
            "--kickstart", rom, "--floppy-sounds", "off"], AppContext.BaseDirectory, CopperScreenEngine.Lightweight, _root);
        Assert.Null(options.Error);
        recent.Save(CopperScreenSettingsDraft.FromStartupOptions(options), 0, true);
        Assert.Null(recent.LastError);

        var window = new MainWindow([], recent);
        window.Show();
        try
        {
            CopperPlayUi.Configure(window);
            Click(CopperPlayUi.Longplay(window, "New longplay"));
            var run = Assert.Single(window.OwnedWindows);
            Button Action(string label) => CopperPlayUi.Command(run, label);
            SetLongplayPicker(run, disk);

            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(30));
            async Task Invoke(string command)
            {
                var button = Action(command);
                Assert.True(button.IsEffectivelyEnabled && button.IsEffectivelyVisible, command);
                Click(button);
                while (!Action("Close").IsEnabled) await Task.Delay(75, timeout.Token);
            }

            await Invoke("Select game media");
            await Invoke("Choose output folder");
            await Invoke("Create private run");
            string checkpoint = Assert.Single(Directory.GetFiles(_root, $"Longplay-{name}-*.game-longplay"));
            Named<ComboBox>(run, "Longplay mode").SelectedItem = "Autonomous";
            var consent = run.GetLogicalDescendants().OfType<CheckBox>().Single(c => c.Content is "Allow AI planning");
            Assert.False(consent.IsEnabled);
            Click(Action("Prepare opening"));
            await Invoke("Cancel setup");
            Assert.Contains("Setup cancelled", Named<TextBlock>(run, "Game longplay status").Text);
            Assert.Empty(GameLongplayCheckpoint.Read(checkpoint).Journal.Steps);

            await Invoke("Prepare opening");
            Assert.Contains("Opening ready", Named<TextBlock>(run, "Game longplay status").Text);
            Assert.False(Action("Play full game").IsEnabled);
            Assert.True(consent.IsEffectivelyEnabled && consent.IsEffectivelyVisible);
            consent.IsChecked = true;
            Assert.True(Action("Play full game").IsEnabled);
            Assert.True(Action(next).IsEnabled);
            Named<NumericUpDown>(run, "Autonomous spending limit").Value = .09m;
            Assert.False(consent.IsChecked);
            Assert.False(Action(next).IsEnabled);
            var journal = GameLongplayCheckpoint.Read(checkpoint).Journal;
            Assert.NotEmpty(journal.Steps);
            Assert.Equal(0, journal.Requests);
            Assert.Null(journal.Feedback);
            run.Close();
        }
        finally { window.Close(); }
    });
#endif

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task CopperPlayManualRunAndConsentAreIndependent(bool configured) => UiAsync(async () =>
    {
        var window = new MainWindow([], new CopperScreenRecentSession(_root));
        window.Show();
        try
        {
            if (configured) CopperPlayUi.Configure(window);
            window.SelectOriginalRom(InspectorRom());
            Click(Button(window, "Start Amiga"));
            await Until(() => Named<Button>(window, "Pause").IsEnabled);
            Click(CopperPlayUi.Longplay(window, "New longplay"));
            var run = Assert.Single(window.OwnedWindows);
            Button Action(string label) => CopperPlayUi.Command(run, label);
            Assert.True(Action("Open playthrough").IsEnabled);
            Assert.True(Action("Rainbow Islands · 28 rounds").IsEnabled);
            Assert.True(Action("Lotus 2 · 8 courses").IsEnabled);
            SetLongplayPicker(run);
            Click(Action("Choose output folder"));
            run.GetLogicalDescendants().OfType<CheckBox>().Single(c => c.Content is "Write guide from start").IsChecked = true;
            Click(Action("Create private run"));
            await Until(() => Action("Close").IsEnabled);
            var status = Named<TextBlock>(run, "Game longplay status");
            Assert.Contains("Private run ready", status.Text);
            var apply = Action("Apply manual move");
            Assert.True(apply.IsEnabled);
            if (configured)
            {
                var mode = Named<ComboBox>(run, "Longplay mode");
                var consent = run.GetLogicalDescendants().OfType<CheckBox>().Single(c => c.Content is "Allow AI planning");
                Assert.Equal("Manual", mode.SelectedItem);
#if COPPERPLAY_FEEDBACK
                mode.SelectedItem = "Autonomous";
                Assert.Contains("supported", Named<TextBlock>(run, "Autonomous instructions").Text);
                Assert.False(Action("Prepare opening").IsVisible);
                Assert.False(Action("Watch verified replay").IsVisible);
                Assert.False(Action("Play full game").IsEnabled);
                Assert.False(consent.IsEnabled);
                Assert.False(apply.IsEnabled);
                mode.SelectedItem = "Manual";
                Assert.True(apply.IsEnabled);
#endif
                mode.SelectedItem = "Direct";
                Assert.False(Action("Play with AI").IsEnabled);
                consent.IsChecked = true;
                Assert.True(Action("One AI move").IsEnabled);
                Assert.False(apply.IsEnabled);
                consent.IsChecked = false;
                Assert.Equal("Manual", mode.SelectedItem);
                mode.SelectedItem = "AI assisted";
                consent.IsChecked = true;
                mode.SelectedItem = "Navigation";
                Assert.False(consent.IsChecked);
                Assert.Contains("Spending limit only", Named<TextBlock>(run, "Run limits").Text);
                Capture(run, "copperplay-navigation");
                mode.SelectedItem = "Manual";
            }
            else
            {
                Assert.DoesNotContain(run.GetLogicalDescendants().OfType<Button>(), b => b.Content is "One AI move" or "Play with AI");
                Capture(run, "copperplay-manual");
            }
            Assert.True(apply.IsEnabled);
            Click(apply);
            await Until(() => Action("Close").IsEnabled);
            Assert.Contains("Wait 20 fields", status.Text);
            Assert.True(Action("Export checked replay").IsEnabled);
            Click(Action("Export checked replay"));
            await Until(() => Action("Close").IsEnabled);
            Assert.Contains("Replay verified", status.Text);
            var checkpoint = GameLongplayCheckpoint.Read(Assert.Single(Directory.GetFiles(_root, "*.game-longplay")));
            Assert.Equal(0, checkpoint.Journal.Requests);
            Assert.Single(checkpoint.Journal.Steps);
            run.Close();
        }
        finally { window.Close(); }
    });
}
