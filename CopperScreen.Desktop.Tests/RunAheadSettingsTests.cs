using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using CopperScreen;

namespace CopperScreen.Tests;

public sealed partial class LaunchWorkflowTests
{
    [Fact]
    public Task RunAheadUsesPopupHelpAndPersistsOutsideMachineProfiles() => Ui(() =>
    {
        var window = new MainWindow([], new CopperScreenRecentSession(_root));
        window.Show();
        try
        {
            window.SelectOriginalRom(DefaultRomFixture(0, "run-ahead"));
            var settings = OpenHostPage(window, "Run-ahead");
            var lead = SettingsNamed<ComboBox>(settings, "Video lead");
            Assert.Equal("Off", lead.SelectedItem);
            var button = SettingsNamed<Button>(settings, "Video lead help");
            var flyout = Assert.IsType<Flyout>(button.Flyout);
            var hint = Assert.IsType<TextBlock>(flyout.Content).Text;
            Assert.Contains("68000", hint);
            Assert.Equal(hint, AutomationProperties.GetHelpText(lead));
            Assert.Equal(hint, Assert.IsType<TextBlock>(ToolTip.GetTip(lead)).Text);
            Assert.True(button.Focus());
            settings.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.Space, null);
            settings.KeyRelease(Key.Space, RawInputModifiers.None, PhysicalKey.Space, null);
            Assert.True(flyout.IsOpen);
            flyout.Hide();

            var path = Path.Combine(_root, "last-machine.json");
            var machine = File.ReadAllText(path);
            lead.SelectedItem = "2 fields";
            Assert.Equal(2, new CopperScreenRecentSession(_root).RunAheadFields);
            Assert.Equal(machine, File.ReadAllText(path));
            Capture(settings, "run-ahead");
            SettingsCall(window, "SelectSettingsPage", 1);
            var cpu = SettingsNamed<ComboBox>(settings, "Amiga CPU");
            cpu.SelectedItem = M68kBackendKind.JitM68040.ToString();
            var status = SettingsField<TextBlock>(window, "_runAheadStatus");
            Assert.Equal("Requires OCS and 68000", status.Text);
            cpu.SelectedItem = M68kBackendKind.AccurateM68000.ToString();
            Assert.False(status.IsVisible);
            Assert.Equal("2 fields", lead.SelectedItem);
        }
        finally { window.Close(); }

        var reopened = new MainWindow([], new CopperScreenRecentSession(_root));
        reopened.Show();
        try
        {
            var lead = SettingsNamed<ComboBox>(OpenHostPage(reopened, "Run-ahead"), "Video lead");
            Assert.Equal("2 fields", lead.SelectedItem);
            lead.SelectedItem = "Off";
            Assert.Equal(0, new CopperScreenRecentSession(_root).RunAheadFields);
        }
        finally { reopened.Close(); }
    });

    [Fact]
    public Task RunAheadRejectsInvalidDepthAndRecoversFromSaveFailure() => Ui(() =>
    {
        var path = Path.Combine(_root, "recent-session.json");
        File.WriteAllText(path, """{"Version":1,"RunAheadFields":3,"Volume":20}""");
        var history = new CopperScreenRecentSession(_root);
        Assert.Equal(0, history.RunAheadFields);
        Assert.Equal(20, history.Volume);
        var window = new MainWindow([], history);
        window.Show();
        try
        {
            window.SelectOriginalRom(DefaultRomFixture(0, "run-ahead-error"));
            var lead = SettingsNamed<ComboBox>(OpenHostPage(window, "Run-ahead"), "Video lead");
            File.Move(path, path + ".bak");
            Directory.CreateDirectory(path);
            lead.SelectedItem = "1 field";
            Assert.Equal("Off", lead.SelectedItem);
            Assert.Equal(0, history.RunAheadFields);
            var status = SettingsField<TextBlock>(window, "_settingsStatus");
            Assert.Contains("Could not save preferences", status.Text);
            Directory.Delete(path);
            lead.SelectedItem = "1 field";
            Assert.DoesNotContain("Could not save preferences", status.Text);
            Assert.Equal(1, new CopperScreenRecentSession(_root).RunAheadFields);
        }
        finally { window.Close(); }
    });

    [Fact]
    public Task RunAheadChangesApplyWithoutRestart() => UiAsync(async () =>
    {
        var rom = DefaultRomFixture(0, "run-ahead-live");
        var data = File.ReadAllBytes(rom);
        Convert.FromHexString("0007000000FC0100").CopyTo(data, 0);
        data[0x100] = 0x60; data[0x101] = 0xFE;
        File.WriteAllBytes(rom, data);
        var history = new CopperScreenRecentSession(_root) { RunAheadFields = 2 };
        history.Save(null, 100, false);
        var window = new MainWindow([], new CopperScreenRecentSession(_root));
        window.Show();
        try
        {
            window.SelectOriginalRom(rom);
            Click(Button(window, "Start Amiga"));
            await Until(() => Named<Button>(window, "Pause").IsEnabled);
            var runtime = SettingsField<CopperScreenRuntime>(window, "_runtime");
            var settings = OpenHostPage(window, "Run-ahead");
            var lead = SettingsNamed<ComboBox>(settings, "Video lead");
            Assert.Equal("2 fields", lead.SelectedItem);
            await Until(() => runtime.RunAheadStatus != null);
            Assert.Equal("Active", runtime.RunAheadStatus);
            lead.SelectedItem = "Off";
            await Until(() => runtime.RunAheadStatus == null);
            lead.SelectedItem = "1 field";
            await Until(() => runtime.RunAheadStatus != null);
            Assert.Equal("Active", runtime.RunAheadStatus);
            Assert.False(SettingsField<Button>(window, "_settingsRevertButton").IsEnabled);
            lead.SelectedItem = "Off";
            await Until(() => runtime.RunAheadStatus == null);
            Assert.Same(runtime, SettingsField<CopperScreenRuntime>(window, "_runtime"));
        }
        finally { window.Close(); }
    });
}
