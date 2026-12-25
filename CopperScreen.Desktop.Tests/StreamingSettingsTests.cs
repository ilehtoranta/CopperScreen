using System.Buffers.Binary;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using CopperScreen;

namespace CopperScreen.Tests;

public sealed partial class LaunchWorkflowTests
{
    private static Window OpenHostPage(MainWindow window, string title)
    {
        Click(Button(window, "Configure Amiga…"));
        var navigation = SettingsField<Button[]>(window, "_settingsNavigationButtons");
        Click(navigation.Single(b => b.Content is TextBlock label && label.Text == title));
        var settings = SettingsField<Window>(window, "_settingsWindow");
        settings.UpdateLayout();
        return settings;
    }

    [Fact]
    public Task StreamingSettingsOfferKeyboardHintsAndPersistOutsideMachineProfiles() => Ui(() =>
    {
        var window = new MainWindow([], new CopperScreenRecentSession(_root));
        window.Show();
        try
        {
            window.SelectOriginalRom(DefaultRomFixture(0, "streaming"));
            var settings = OpenHostPage(window, "Streaming");
            var profile = SettingsNamed<ComboBox>(settings, "Host profile");
            var buffer = SettingsNamed<ComboBox>(settings, "Audio buffer");
            var video = SettingsNamed<ComboBox>(settings, "Video mode");
            Assert.False(buffer.IsEnabled);
            Assert.False(video.IsEnabled);
            foreach (var choice in new[] { profile, buffer, video })
            {
                var button = SettingsNamed<Button>(settings, AutomationProperties.GetName(choice) + " help");
                var flyout = Assert.IsType<Flyout>(button.Flyout);
                var hint = Assert.IsType<TextBlock>(flyout.Content).Text;
                Assert.False(string.IsNullOrWhiteSpace(hint));
                Assert.Equal(hint, AutomationProperties.GetHelpText(choice));
                Assert.Equal(hint, Assert.IsType<TextBlock>(ToolTip.GetTip(choice)).Text);
                button.Focus();
                settings.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.Space, null);
                settings.KeyRelease(Key.Space, RawInputModifiers.None, PhysicalKey.Space, null);
                Assert.True(flyout.IsOpen);
                flyout.Hide();
            }
            if (CopperScreenStreaming.Host == StreamingHost.Unsupported)
            {
                Assert.False(profile.IsEnabled);
                return;
            }
            var machinePath = Path.Combine(_root, "last-machine.json");
            var machine = File.ReadAllText(machinePath);
            profile.SelectedIndex = 1;
            Assert.True(buffer.IsEnabled);
            buffer.SelectedItem = "4 fields";
            if (OperatingSystem.IsWindows())
            {
                Assert.False(video.IsEnabled);
                buffer.SelectedItem = "2 fields";
                video.SelectedItem = "Display sync (NTSC)";
                buffer.SelectedItem = "3 fields";
                Assert.Equal("Queued", video.SelectedItem);
            }
            Assert.True(video.IsEnabled);
            video.SelectedItem = "Latest frame";
            Capture(settings, "streaming");
            Assert.Equal(machine, File.ReadAllText(machinePath));
            Assert.Equal(new CopperScreenStreaming(true, OperatingSystem.IsWindows() ? 3 : 4, StreamingVideo.Latest),
                new CopperScreenRecentSession(_root).Streaming);
        }
        finally { window.Close(); }

        var reopened = new MainWindow([], new CopperScreenRecentSession(_root));
        reopened.Show();
        try
        {
            var settings = OpenHostPage(reopened, "Streaming");
            Assert.Equal(OperatingSystem.IsWindows() ? "Sunshine" : "Wolf", SettingsNamed<ComboBox>(settings, "Host profile").SelectedItem);
            Assert.Equal("Latest frame", SettingsNamed<ComboBox>(settings, "Video mode").SelectedItem);
        }
        finally { reopened.Close(); }
    });

    [Fact]
    public Task StreamingChangesCanBeRevertedOrAppliedWithRestart() => UiAsync(async () =>
    {
        if (CopperScreenStreaming.Host == StreamingHost.Unsupported || StreamingLaunch.Read().HasOverride) return;
        var rom = DefaultRomFixture(0, "streaming-restart");
        var bytes = File.ReadAllBytes(rom);
        BinaryPrimitives.WriteUInt32BigEndian(bytes, 0x70000);
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(4), 0xF80100);
        bytes[0x100] = 0x60; bytes[0x101] = 0xFE;
        File.WriteAllBytes(rom, bytes);
        var window = new MainWindow([], new CopperScreenRecentSession(_root));
        window.Show();
        try
        {
            window.SelectOriginalRom(rom);
            Click(Button(window, "Start Amiga"));
            await Until(() => Named<Button>(window, "Pause").IsEnabled);
            var original = SettingsField<CopperScreenRuntime>(window, "_runtime");
            var settings = OpenHostPage(window, "Streaming");
            var profile = SettingsNamed<ComboBox>(settings, "Host profile");
            profile.SelectedIndex = 1;
            Assert.Contains("Restart required: streaming", SettingsField<TextBlock>(window, "_settingsStatus").Text);
            Click(SettingsField<Button>(window, "_settingsRevertButton"));
            Assert.Equal("Off", profile.SelectedItem);
            Assert.False(new CopperScreenRecentSession(_root).Streaming.Enabled);
            profile.SelectedIndex = 1;
            Click(SettingsField<Button>(window, "_settingsCloseButton"));
            Assert.True(Named<Border>(window, "Pending restart notice").IsVisible);
            Click(Named<Button>(window, "Restart"));
            await Until(() => SettingsField<CopperScreenRuntime>(window, "_runtime") != original && !SettingsField<bool>(window, "_applyingSettings"));
            Assert.False(Named<Border>(window, "Pending restart notice").IsVisible);
            Assert.True(SettingsField<CopperScreenStreaming>(window, "_activeStreaming").Enabled);
        }
        finally { window.Close(); }
    });
}
