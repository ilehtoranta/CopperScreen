// Copyright (C) 2026 Ilkka Lehtoranta. SPDX-License-Identifier: MIT
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Threading;
using CopperPad;
using CopperScreen;

namespace CopperScreen.Tests;

public sealed partial class LaunchWorkflowTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task ConnectingAnUnassignedPadDoesNotReleaseAHeldControl(bool mouse) => UiAsync(async () =>
    {
        var window = new MainWindow([], new CopperScreenRecentSession(_root));
        window.Show();
        try
        {
            var disk = Path.Combine(_root, "held-control.adf");
            File.WriteAllBytes(disk, new byte[901120]);
            window.SelectOriginalRom(InspectorRom());
            var launching = OpenGame(window, disk);
            Click(DialogAction(await GameDialog(window, "Launch floppy game"), "Start game"));
            await launching;
            window.Activate();
            var host = SettingsField<CopperControllerHost>(window, "_gamepadHost");
            host.Stop();
            var runtime = SettingsField<CopperScreenRuntime>(window, "_runtime");
            await Until(() => runtime.CurrentState.FrameNumber > 1);
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
            var view = SettingsField<Control>(window, "_presenter");
            window.UpdateLayout();
            var center = view.TranslatePoint(new Point(view.Bounds.Width / 2, view.Bounds.Height / 2), window)!.Value;
            if (mouse) window.MouseDown(center, MouseButton.Left);
            else window.KeyPress(Key.NumPad5, RawInputModifiers.None, PhysicalKey.NumPad5, null);
            await Until(() => runtime.CurrentState.IsPrimaryFirePressed);
            var pad = new CopperControllerInfo("other", "Other pad", 123, 42, default, true,
                [ControllerProfileKind.ExtendedGamepad], ControllerMappingSource.ProviderNative, null, null);
            typeof(CopperControllerHost).GetMethod("OnControllersChanged", GameInstance)!.Invoke(host,
                [null, new CopperControllersChangedEventArgs([pad])]);
            await Until(() => SettingsField<Border>(window, "_gamepadAssignmentOverlay").IsVisible);
            var after = runtime.CurrentState.FrameNumber;
            await Until(() => runtime.CurrentState.FrameNumber >= after + 3);
            Assert.True(runtime.CurrentState.IsPrimaryFirePressed);
            if (mouse) window.MouseUp(center, MouseButton.Left);
            else window.KeyRelease(Key.NumPad5, RawInputModifiers.None, PhysicalKey.NumPad5, null);
            await Until(() => !runtime.CurrentState.IsPrimaryFirePressed);
        }
        finally { window.Close(); }
    });

    [Fact]
    public Task EitherIdenticalPadCanClaimAPortAndReconnectingInReverseOrderNeedsNoPrompt() => UiAsync(async () =>
    {
        var recent = new CopperScreenRecentSession(_root);
        var library = new CopperScreenGameLibrary(recent.DataDirectory);
        var disk = Path.Combine(_root, "two-players.adf");
        File.WriteAllBytes(disk, new byte[901120]);
        var window = new MainWindow([], recent);
        window.Show();
        try
        {
            window.SelectOriginalRom(InspectorRom());
            var launching = OpenGame(window, disk);
            Click(DialogAction(await GameDialog(window, "Launch floppy game"), "Start game"));
            await launching;
            await Until(() => SettingsField<CopperScreenRuntime>(window, "_runtime").CurrentState.FrameNumber > 1);
            window.Activate();
            var host = SettingsField<CopperControllerHost>(window, "_gamepadHost");
            host.Stop();
            // Feed the real CopperPad host the discovery and snapshot events
            // normally supplied by HidSharp, without a physical controller.
            static CopperControllerInfo Pad(string id) => new(id, "Twin pad", 123, 42, default, true,
                [ControllerProfileKind.ExtendedGamepad], ControllerMappingSource.ProviderNative, null, null);
            void Devices(params string[] ids) => typeof(CopperControllerHost)
                .GetMethod("OnControllersChanged", GameInstance)!.Invoke(host,
                    [null, new CopperControllersChangedEventArgs(ids.Select(Pad))]);
            void Press(string id, ControllerElement? button = null)
            {
                var info = Pad(id);
                var state = new CopperControllerSnapshot(id, DateTimeOffset.UtcNow, true, info.DisplayName,
                    info.VendorId, info.ProductId, info.Transport,
                    button == null ? [] : [new KeyValuePair<ControllerElement, ControllerElementValue>(
                        button.Value, ControllerElementValue.Button(true))],
                    info.SupportedProfiles, info.MappingSource, null, null);
                typeof(CopperControllerHost).GetMethod("OnSnapshotChanged", GameInstance)!.Invoke(host,
                    [null, new CopperControllerSnapshotChangedEventArgs(state)]);
            }

            CopperScreenInputOptions Options() => SettingsField<CopperScreenInputOptions>(window, "_inputOptions");
            var prompt = SettingsField<Border>(window, "_gamepadAssignmentOverlay");
            var a = "port-a";
            var b = "port-b";
            Devices(a, b);
            Press(a, ControllerElement.DPadRight);
            Press(b, ControllerElement.DPadLeft);
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
            Assert.True(prompt.IsVisible);
            var first = SettingsField<string>(window, "_activeGamepadAssignmentControllerId");
            var second = first == a ? b : a;
            var firstProfile = CopperScreenGamepadInput.CreateProfile(Pad(first));
            var secondProfile = CopperScreenGamepadInput.CreateProfile(Pad(second));
            Capture(window, "identical-pads");
            Press(second, ControllerElement.DPadLeft);
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
            Assert.Equal("mouse", Options().Port1ProfileId);
            Assert.Equal("numpad-joystick", Options().Port2ProfileId);
            Press(first);
            Press(second);
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
            // Enumeration cannot tell players which of two identical pads is first.
            Press(second, ControllerElement.DPadRight);
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
            Assert.Equal(secondProfile.Id, Options().Port2ProfileId);
            Press(second);
            Press(first, ControllerElement.DPadLeft);
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
            Assert.Equal(firstProfile.Id, Options().Port1ProfileId);
            Assert.False(prompt.IsVisible);
            var saved = library.Find(disk)!.Value.Settings.Input;
            Assert.Equal(firstProfile.Id, saved.Port1ProfileId);
            Assert.Equal(secondProfile.Id, saved.Port2ProfileId);
            var runtime = SettingsField<CopperScreenRuntime>(window, "_runtime");
            Press(second, ControllerElement.South);
            await Until(() => runtime.CurrentState.IsPrimaryFirePressed);
            Devices();
            await Until(() => !runtime.CurrentState.IsPrimaryFirePressed);
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
            Assert.Empty(SettingsField<HashSet<string>>(window, "_connectedGamepadControllerIds"));
            Devices(b, a);
            Press(b);
            Press(a);
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
            Assert.False(prompt.IsVisible);
            Assert.Equal(firstProfile.Id, Options().Port1ProfileId);
            Assert.Equal(secondProfile.Id, Options().Port2ProfileId);

            // Exercise the real binding dialog while another pad is active.
            typeof(MainWindow).GetMethod("ShowSettingsWindow", GameInstance)!.Invoke(window, null);
            typeof(MainWindow).GetMethod("SelectSettingsPage", GameInstance)!.Invoke(window, [6]);
            var settings = SettingsField<Window>(window, "_settingsWindow");
            var profiles = SettingsField<ComboBox>(window, "_controllerProfileChooser");
            profiles.SelectedItem = profiles.Items.OfType<CopperScreenControllerProfile>()
                .Single(p => p.Id == secondProfile.Id);
            var change = (Task)typeof(MainWindow).GetMethod("CaptureBindingAsync", GameInstance)!
                .Invoke(window, [8, "Play"])!;
            await Until(() => settings.OwnedWindows.Any(d => d.Title == "Set gamepad control"));
            Press(first, ControllerElement.North);
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
            Assert.False(change.IsCompleted);
            Press(second, ControllerElement.Select);
            await Until(() => change.IsCompleted);
            await change;
            Assert.Equal("Select", Options().GetProfileForPort(2).Gamepad.Bindings[8]);
            Assert.Equal("Start", Options().GetProfileForPort(1).Gamepad.Bindings[8]);
            Press(second);
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
            Press(second, ControllerElement.Select);
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
            var labels = SettingsField<TextBlock[]>(window, "_bindingLabels");
            Assert.Equal("Select", labels[8].Text);
            Assert.NotEqual(labels[7].Foreground, labels[8].Foreground);
            labels[8].BringIntoView();
            settings.UpdateLayout();
            Capture(settings, "active-gamepad");
            typeof(MainWindow).GetMethod("HideSettings", GameInstance)!.Invoke(window, null);
            Click(Named<Button>(window, "Stop"));
            await Until(() => typeof(MainWindow).GetField("_runtime", GameInstance)!.GetValue(window) == null);
            Assert.Equal("Select", library.Find(disk)!.Value.Settings.Input.GetProfileForPort(2).Gamepad.Bindings[8]);
        }
        finally
        {
            foreach (var dialog in window.OwnedWindows.SelectMany(settings => settings.OwnedWindows).ToArray())
                dialog.Close();
            window.Close();
        }
    });
}
