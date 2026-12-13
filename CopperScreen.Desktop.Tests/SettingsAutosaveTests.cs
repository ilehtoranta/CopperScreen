using System.Reflection;
using Avalonia.Controls;
using Avalonia.LogicalTree;
using Avalonia.Automation;
using CopperScreen;

namespace CopperScreen.Tests;

public sealed partial class LaunchWorkflowTests
{
    private static T SettingsField<T>(MainWindow window, string name) =>
        (T)typeof(MainWindow).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(window)!;

    [Fact]
    public Task FastestPossibleCpuSpeedIsOptInAndRestoredForThe68040Jit() => Ui(() =>
    {
        var recent = new CopperScreenRecentSession(_root);
        var window = new MainWindow([], recent); window.Show();
        try
        {
            // The JIT is a native Kickstart option. A bundled build starts
            // on Mini, whose qualified CPU list deliberately omits it.
            window.SelectOriginalRom(DefaultRomFixture(0, "clock"));
            Click(Button(window, "Configure Amiga…"));
            var settings = SettingsField<Window>(window, "_settingsWindow");
            var clock = SettingsNamed<CheckBox>(settings, "Fastest possible CPU speed");
            var cpu = SettingsNamed<ComboBox>(settings, "Amiga CPU");
            Assert.False(clock.IsEffectivelyVisible);

            Assert.Contains(nameof(M68kBackendKind.JitM68040), cpu.Items.Cast<string>());
            cpu.SelectedItem = M68kBackendKind.JitM68040.ToString();
            Assert.True(clock.IsEffectivelyVisible);
            Assert.True(clock.IsEnabled);
            Assert.False(clock.IsChecked);
            var fixedDraft = recent.LoadMachine(AppContext.BaseDirectory)!;
            Assert.False(fixedDraft.CpuFastestPossible);

            clock.IsChecked = true;
            var fastest = recent.LoadMachine(AppContext.BaseDirectory)!;
            Assert.True(fastest.CpuFastestPossible);
            Assert.True(fastest.NeedsRestartComparedWith(fixedDraft));
            Assert.Equal("CPU speed", fastest.RestartChangeSummary(fixedDraft));
        }
        finally { window.Close(); }

        var reopened = new MainWindow([], recent); reopened.Show();
        try
        {
            Click(Button(reopened, "Configure Amiga…"));
            var settings = SettingsField<Window>(reopened, "_settingsWindow");
            var clock = SettingsNamed<CheckBox>(settings, "Fastest possible CPU speed");
            Assert.True(clock.IsEffectivelyVisible);
            Assert.True(clock.IsChecked);
            SettingsNamed<ComboBox>(settings, "Amiga CPU").SelectedItem = M68kBackendKind.AccurateM68040.ToString();
            Assert.False(clock.IsEffectivelyVisible);
            Assert.False(recent.LoadMachine(AppContext.BaseDirectory)!.CpuFastestPossible);
        }
        finally { reopened.Close(); }
    });

    [Fact]
    public Task StartupDiagnosticsAreOptInAndSavedFromMemorySettings() => UiAsync(async () =>
    {
        var window = new MainWindow([], new CopperScreenRecentSession(_root)); window.Show();
        try
        {
            Click(Button(window, "Configure Amiga…"));
            SettingsCall(window, "SelectSettingsPage", 2);
            var enabled = SettingsField<CheckBox>(window, "_startupDiagnosticsEnabledBox");
            var pattern = SettingsField<ComboBox>(window, "_startupRamPatternBox");
            var seed = SettingsField<TextBox>(window, "_startupRamSeedBox");
            var delay = SettingsField<TextBox>(window, "_startupCpuDelayBox");
            Assert.True(enabled.IsEffectivelyVisible);
            Assert.False(enabled.IsChecked == true);
            Assert.False(pattern.IsEnabled);
            Assert.False(seed.IsEnabled);
            Assert.False(delay.IsEnabled);

            enabled.IsChecked = true;
            Assert.Equal("Seeded pattern", pattern.SelectedItem);
            seed.Text = "12345";
            delay.Text = "913";
            await Task.Delay(25);
            pattern.SelectedItem = "Alternating AA / 55";
            Assert.False(seed.IsEnabled);
            pattern.SelectedItem = "Seeded pattern";
            Assert.True(seed.IsEnabled);

            var saved = new CopperScreenRecentSession(_root).LoadMachine(AppContext.BaseDirectory)!;
            Assert.True(saved.StartupDiagnostics.Enabled);
            Assert.Equal(12345u, saved.StartupDiagnostics.RamSeed);
            Assert.Equal(913, saved.StartupDiagnostics.CpuDelayCycles);
            enabled.IsChecked = false;
            var disabled = new CopperScreenRecentSession(_root).LoadMachine(AppContext.BaseDirectory)!;
            Assert.False(disabled.StartupDiagnostics.Enabled);
            Assert.Equal(12345u, disabled.StartupDiagnostics.RamSeed);
            Assert.Equal(913, disabled.StartupDiagnostics.CpuDelayCycles);
        }
        finally { window.Close(); }
    });

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public Task SettingsEditsSurviveClosingWithoutStartingOrSwitching(int model) => UiAsync(async () =>
    {
        var window = new MainWindow([], new CopperScreenRecentSession(_root)); window.Show();
        var cpu = model == 2 ? M68kBackendKind.AccurateM68060 : M68kBackendKind.AccurateM68010;
        try
        {
            LaunchSelection.Select(window, model);
            Click(Button(window, "Configure Amiga…"));
            var settings = SettingsField<Window>(window, "_settingsWindow");
            var cpuSelector = SettingsNamed<ComboBox>(settings, "Amiga CPU");
            Assert.True(cpuSelector.IsEffectivelyVisible);
            Assert.True(cpuSelector.IsEnabled);
            Assert.DoesNotContain(cpuSelector.Items.Cast<string>(), value => CopperScreenAvailability.ChoiceLabel(value).Contains("experimental", StringComparison.OrdinalIgnoreCase));
            cpuSelector.SelectedItem = cpu.ToString();
            SettingsField<TextBox>(window, "_realFastRamBox").Text = "2048";
            SettingsField<CheckBox>(window, "_rtcEnabledBox").IsChecked = true;
            await Task.Delay(25); // Deliver queued text-change notifications.
            var saved = new CopperScreenRecentSession(_root).LoadMachine(AppContext.BaseDirectory)!;
            Assert.Equal(cpu, saved.CpuBackend);
            Assert.Equal(2048, saved.RealFastRamKb);
            Assert.True(saved.RtcEnabled);
        }
        finally { window.Close(); }
        var reopened = new MainWindow([], new CopperScreenRecentSession(_root)); reopened.Show();
        try
        {
            Assert.Equal(model, LaunchSelection.Current(reopened));
            Assert.Equal(cpu, MenuDraft(reopened).CpuBackend);
            Assert.Equal(2048, MenuDraft(reopened).RealFastRamKb);
            Assert.True(MenuDraft(reopened).RtcEnabled);
            Assert.False(Named<Button>(reopened, "Pause").IsEnabled);
        }
        finally { reopened.Close(); }
    });

    [Fact]
    public Task PartialNumericEditKeepsTheLastCompleteConfiguration() => UiAsync(async () =>
    {
        var window = new MainWindow([], new CopperScreenRecentSession(_root)); window.Show();
        try
        {
            Click(Button(window, "Configure Amiga…"));
            var ram = SettingsField<TextBox>(window, "_realFastRamBox");
            ram.Text = "2048";
            await Task.Delay(25); // Save the completed edit before beginning another.
            Assert.Equal(2048, new CopperScreenRecentSession(_root).LoadMachine(AppContext.BaseDirectory)!.RealFastRamKb);
            ram.Text = "invalid";
        }
        finally { window.Close(); }
        Assert.Equal(2048, new CopperScreenRecentSession(_root).LoadMachine(AppContext.BaseDirectory)!.RealFastRamKb);
    });

    [Fact]
    public Task ClosingImmediatelyAfterTypingFlushesTheEdit() => Ui(() =>
    {
        var window = new MainWindow([], new CopperScreenRecentSession(_root)); window.Show();
        Click(Button(window, "Configure Amiga…"));
        SettingsField<TextBox>(window, "_realFastRamBox").Text = "2048";
        window.Close();
        Assert.Equal(2048, new CopperScreenRecentSession(_root).LoadMachine(AppContext.BaseDirectory)!.RealFastRamKb);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task ClosingSettingsKeepsEditsWhenReopeningOrClosingApp(bool windowClose) => Ui(() =>
    {
        var window = new MainWindow([], new CopperScreenRecentSession(_root)); window.Show();
        try
        {
            Click(Button(window, "Configure Amiga…"));
            SettingsField<TextBox>(window, "_realFastRamBox").Text = "2048";
            var settings = SettingsField<Window>(window, "_settingsWindow");
            SettingsField<Slider>(window, "_masterVolumeSlider").Value = 17;
            SettingsField<CheckBox>(window, "_masterMuteBox").IsChecked = true;
            if (windowClose) settings.Close();
            else Click(SettingsField<Button>(window, "_settingsCloseButton"));
            Assert.False(settings.IsVisible);
            Assert.Equal(2048, MenuDraft(window).RealFastRamKb);
            Click(Button(window, "Configure Amiga…"));
            Assert.Equal("2048", SettingsField<TextBox>(window, "_realFastRamBox").Text);
            Assert.Equal(17, SettingsField<Slider>(window, "_masterVolumeSlider").Value);
            Assert.True(SettingsField<CheckBox>(window, "_masterMuteBox").IsChecked);
            Assert.Equal("Close", SettingsField<Button>(window, "_settingsCloseButton").Content);
            SettingsField<TextBox>(window, "_realFastRamBox").Text = "invalid";
            Click(SettingsField<Button>(window, "_settingsCloseButton"));
            Assert.Equal(2048, MenuDraft(window).RealFastRamKb);
        }
        finally { window.Close(); }
        Assert.Equal(2048, new CopperScreenRecentSession(_root).LoadMachine(AppContext.BaseDirectory)!.RealFastRamKb);
    });
}
