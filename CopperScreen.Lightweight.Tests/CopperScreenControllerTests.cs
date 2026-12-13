using System.Diagnostics;
using Avalonia.Input;
using Copper68k;
using CopperMod.Amiga.Lightweight;
using CopperPad;
using Actions = CopperScreen.CopperScreenJoystickActions;

namespace CopperScreen.Lightweight.Tests;

public sealed class CopperScreenControllerTests
{
    private static CopperScreenControllerProfile Pad(string id) =>
        new(CopperScreenGamepadInput.CreateProfileId(id), "Same name", CopperScreenControllerKind.Gamepad,
            CopperScreenJoystickKeyMap.Empty);

    private static CopperControllerSnapshot Snapshot(bool connected,
        params KeyValuePair<ControllerElement, ControllerElementValue>[] signals) =>
        new("same-controller-id", DateTimeOffset.UnixEpoch, connected, "Same name", 0, 0, default,
            signals, [ControllerProfileKind.ExtendedGamepad], default, null, null);

    [Fact]
    public void IdentityAndRemappingSurviveProfileRoundTripAndReorderedIdenticalPads()
    {
        var first = Pad("same-controller-id") with { Gamepad = CopperScreenGamepadMap.Standard.Bind(8, "Select") };
        var second = Pad("another-controller-id");
        Assert.Equal("gamepad-v2-64aa0a9a60d9b30c0eedf4be68506b95", first.Id);
        Assert.NotEqual(first.Id, second.Id);
        var profile = CopperScreenControllerProfile.WasdJoystick with
        {
            JoystickKeys = CopperScreenJoystickKeyMap.Wasd.Bind(9, "T")
        };
        var draft = CopperScreenSettingsDraft.FromStartupOptions(CopperScreenStartupOptions.Parse([], AppContext.BaseDirectory));
        draft.Input = CopperScreenInputOptions.Create(first.Id, second.Id, [first, second, profile]);
        var file = Path.Combine(Path.GetTempPath(), $"pad-{Guid.NewGuid():N}.json");
        try
        {
            CopperScreenProfileStore.SaveToPath(draft, file);
            Assert.True(CopperScreenProfile.TryLoad(file, AppContext.BaseDirectory, out var saved, out var error), error);
            var input = CopperScreenGamepadInput.Reconnect(saved.Input, [second, Pad("same-controller-id")]);
            Assert.Equal(first.Id, input.Port1ProfileId);
            Assert.Equal(second.Id, input.Port2ProfileId);
            Assert.Equal(Actions.Play, input.GetProfileForPort(1).Gamepad.GetActions(
                Snapshot(true, new KeyValuePair<ControllerElement, ControllerElementValue>(ControllerElement.Select, ControllerElementValue.Button(true)))));
            Assert.Equal(Actions.Reverse, input.ControllerProfiles.Single(p => p.Id == profile.Id)
                .JoystickKeys.GetActions(Key.T, PhysicalKey.None, cd32: true));
        }
        finally { File.Delete(file); }
    }

    [Fact]
    public async Task ReorderedGamepadsAndTwoGamesRetainTheirOwnMappingsAcrossProcesses()
    {
        const string variable = "COPPERSCREEN_INPUT_REOPEN_ROOT";
        var parent = Environment.GetEnvironmentVariable(variable);
        var directory = parent == null ? Directory.CreateTempSubdirectory("CopperScreen-Pads-") : new DirectoryInfo(parent);
        var library = new CopperScreenGameLibrary(directory.FullName);
        var left = Pad("identical-left");
        var right = Pad("identical-right");
        var first = Path.Combine(directory.FullName, "one", "Disk 1.adf");
        var swap = Path.Combine(directory.FullName, "one", "Disk 2.adf");
        var other = Path.Combine(directory.FullName, "two", "Disk 1.adf");
        if (parent != null)
        {
            // The new process sees the two devices in reverse order.
            Assert.Equal(2, library.Recent().Count());
            var a = library.Find(first)!.Value;
            var b = library.Find(other)!.Value;
            Assert.Equal([first, swap], a.Entry.Media.Items);
            Assert.Equal([other], b.Entry.Media.Items);
            Assert.Equal(CopperScreenMachineModel.Amiga500, CopperScreenMachinePresets.Identify(a.Settings));
            Assert.Equal(CopperScreenMachineModel.Amiga1200, CopperScreenMachinePresets.Identify(b.Settings));
            var selectedA = CopperScreenGamepadInput.Reconnect(a.Settings.Input, [right, left]);
            var selectedB = CopperScreenGamepadInput.Reconnect(b.Settings.Input, [right, left]);
            Assert.Equal((left.Id, right.Id), (selectedA.Port1ProfileId, selectedA.Port2ProfileId));
            Assert.Equal((right.Id, left.Id), (selectedB.Port1ProfileId, selectedB.Port2ProfileId));
            var down = Snapshot(true, KeyValuePair.Create(ControllerElement.Select, ControllerElementValue.Button(true)));
            Assert.Equal(Actions.Play, selectedA.GetProfileForPort(1).Gamepad.GetActions(down));
            Assert.Equal(Actions.Reverse, selectedB.GetProfileForPort(2).Gamepad.GetActions(down));
            return;
        }

        try
        {
            foreach (var path in new[] { first, swap, other })
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllBytes(path, new byte[901120]);
            }
            var draft = CopperScreenSettingsDraft.FromStartupOptions(CopperScreenStartupOptions.Parse([], AppContext.BaseDirectory));
            foreach (var second in new[] { false, true })
            {
                var game = CopperScreenMachinePresets.Apply(draft,
                    second ? CopperScreenMachineModel.Amiga1200 : CopperScreenMachineModel.Amiga500);
                var mapped = left with { Gamepad = left.Gamepad.Bind(second ? 9 : 8, "Select") };
                game.Input = CopperScreenInputOptions.Create(second ? right.Id : left.Id,
                    second ? left.Id : right.Id, [mapped, right]);
                var media = CopperScreenLaunchMedia.Inspect(second ? [other] : [first, swap]);
                game.DriveDiskPaths[0] = media.Items[0];
                library.Remember(new(media.Items[0], media), game);
            }
            var start = new ProcessStartInfo("dotnet")
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true
            };
            start.ArgumentList.Add("vstest");
            start.ArgumentList.Add(typeof(CopperScreenControllerTests).Assembly.Location);
            start.ArgumentList.Add("--TestCaseFilter:FullyQualifiedName~" + nameof(ReorderedGamepadsAndTwoGamesRetainTheirOwnMappingsAcrossProcesses));
            start.Environment[variable] = directory.FullName;
            using var child = Process.Start(start)!;
            var stdout = child.StandardOutput.ReadToEndAsync();
            var stderr = child.StandardError.ReadToEndAsync();
            using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(2));
            try { await child.WaitForExitAsync(deadline.Token); }
            finally
            {
                if (!child.HasExited) { child.Kill(entireProcessTree: true); await child.WaitForExitAsync(); }
            }
            Assert.True(child.ExitCode == 0, await stdout + await stderr);
        }
        finally { directory.Delete(recursive: true); }
    }

    [Fact]
    public void OnlyAnUnambiguousLegacyAssignmentIsMigrated()
    {
        var legacy = Pad("old") with { Id = "gamepad-1234abcd" };
        var saved = CopperScreenInputOptions.Create("mouse", legacy.Id, [legacy]);
        Assert.Equal(legacy.Id, CopperScreenGamepadInput.Reconnect(saved, [Pad("a"), Pad("b")]).Port2ProfileId);
        Assert.Equal(Pad("b").Id, CopperScreenGamepadInput.Reconnect(saved, [Pad("b")]).Port2ProfileId);
    }

    private static CopperScreenControllerProfile HidPad(string path, int product = 42) =>
        CopperScreenGamepadInput.CreateProfile(new CopperControllerInfo(path, "Twin pad", 123, product,
            default, true, [ControllerProfileKind.ExtendedGamepad], default, null, null));

    [Fact]
    public void DevicePathReusedByAnotherModelDoesNotInheritTheAssignment()
    {
        var original = HidPad("/dev/hidraw1");
        var different = HidPad("/dev/hidraw1", 43);
        var input = CopperScreenInputOptions.Create("mouse", original.Id, [original]);
        var result = CopperScreenGamepadInput.Reconnect(input, [different]);
        Assert.NotEqual(different.Id, result.Port2ProfileId);
        Assert.Equal(original.Id, result.Port2ProfileId);
    }

    [Fact]
    public void UniqueModelRetainsItsPortNameAndButtonsWhenPathsAreExchanged()
    {
        var a = HidPad("/dev/hidraw1") with
        {
            DisplayName = "Left sofa",
            Gamepad = CopperScreenGamepadMap.Standard.Bind(8, "Select")
        };
        var b = HidPad("/dev/hidraw4", 43);
        var input = CopperScreenInputOptions.Create(a.Id, b.Id, [a, b]);
        var right = HidPad("/dev/hidraw1", 43);
        var left = HidPad("/dev/hidraw4");
        var live = CopperScreenGamepadInput.Reconnect(input, [right, left]);
        Assert.Equal(left.Id, live.Port1ProfileId);
        Assert.Equal(right.Id, live.Port2ProfileId);
        Assert.Equal("Left sofa", live.GetProfileForPort(1).DisplayName);
        Assert.Equal("Select", live.GetProfileForPort(1).Gamepad.Bindings[8]);
        Assert.Equal(2, live.ControllerProfiles.Count(p => p.Kind == CopperScreenControllerKind.Gamepad));
        Assert.DoesNotContain("hidraw", live.Port2ProfileId);
        var back = CopperScreenGamepadInput.Reconnect(live, [b, HidPad("/dev/hidraw1")]);
        Assert.Equal(a.Id, back.Port1ProfileId);
        Assert.Equal(b.Id, back.Port2ProfileId);
    }

    [Fact]
    public void IndistinguishableModelsKeepSeparateLabelsAndRequireExplicitChoiceWhenPathsChange()
    {
        var a = HidPad("old1");
        var b = HidPad("old2");
        var input = CopperScreenInputOptions.Create(a.Id, b.Id, [a, b]);
        var x = HidPad("moved1");
        var y = HidPad("moved2");
        Assert.NotEqual(a.ToString(), b.ToString());
        Assert.DoesNotContain("old2", b.ToString());
        Assert.Equal(b.ToString(), HidPad("old2").ToString());
        foreach (var devices in new[] { new[] { x }, [x, y], [b, x], [b, a] })
        {
            var next = CopperScreenGamepadInput.Reconnect(input, devices);
            Assert.Equal(a.Id, next.Port1ProfileId);
            Assert.Equal(b.Id, next.Port2ProfileId);
        }
        var single = CopperScreenInputOptions.Create("mouse", a.Id, [a]);
        Assert.Equal(a.Id, CopperScreenGamepadInput.Reconnect(single, [y, x]).Port2ProfileId);
    }

    [Fact]
    public void MigratingOldIdsRetainsCustomBindings()
    {
        var current = HidPad("wired-a");
        foreach (var id in new[] { "gamepad-1234abcd", CopperScreenGamepadInput.CreateProfileId("wired-a") })
        {
            var old = current with { Id = id, Gamepad = current.Gamepad.Bind(8, "Select") };
            var input = CopperScreenInputOptions.Create("mouse", old.Id, [old]);
            var next = CopperScreenGamepadInput.Reconnect(input, [current]);
            Assert.Equal(current.Id, next.Port2ProfileId);
            Assert.Equal("Select", next.GetProfileForPort(2).Gamepad.Bindings[8]);
        }
    }

    [Fact]
    public void RemapAndDisconnectDoNotLatchButtonsOrStickDirections()
    {
        var map = CopperScreenGamepadMap.Standard.Bind(6, "-RightStickY");
        var south = ControllerElementValue.Button(true);
        var negative = ControllerElementValue.Axis(-0.9);
        var pad = Snapshot(true, new KeyValuePair<ControllerElement, ControllerElementValue>(ControllerElement.LeftStickX, negative),
            new KeyValuePair<ControllerElement, ControllerElementValue>(ControllerElement.RightStickY, negative), new KeyValuePair<ControllerElement, ControllerElementValue>(ControllerElement.South, south));
        Assert.Equal(Actions.Green | Actions.Left | Actions.Fire, map.GetActions(pad));
        Assert.Equal(Actions.None, map.GetActions(Snapshot(false, new KeyValuePair<ControllerElement, ControllerElementValue>(ControllerElement.South, south))));
        Assert.Equal("-RightStickY", CopperScreenGamepadMap.PressedInput(
            Snapshot(true, new KeyValuePair<ControllerElement, ControllerElementValue>(ControllerElement.RightStickY, negative))));
        Assert.Throws<InvalidOperationException>(() => map.Bind(0, "missing"));
        Assert.Throws<InvalidOperationException>(() => map.Bind(0, "-South"));
    }

    [Fact]
    public void KeyboardPreservesOverlappingDirectionsAndReleasesAllKeysOnFocusLoss()
    {
        var map = CopperScreenJoystickKeyMap.Numpad;
        var state = new CopperScreenKeyboardJoystick();
        Assert.True(state.Set(map, Key.NumPad7, PhysicalKey.None, false, true));
        Assert.True(state.Set(map, Key.NumPad8, PhysicalKey.None, false, true));
        Assert.True(state.Set(map, Key.NumPad8, PhysicalKey.None, false, false));
        Assert.Equal(Actions.Up | Actions.Left, state.Actions);
        Assert.False(state.Set(map, Key.NumPad0, PhysicalKey.None, false, true));
        Assert.True(state.Set(map, Key.NumPad0, PhysicalKey.None, true, true));
        Assert.Equal(Actions.Up | Actions.Left | Actions.Green, state.Actions);
        state.Clear();
        Assert.Equal(Actions.None, state.Actions);
        foreach (var keys in new[] { map, CopperScreenJoystickKeyMap.Wasd })
        {
            for (var index = 4; index < 11; index++)
            {
                var name = keys.Binding(index)[0];
                Enum.TryParse<Key>(name, true, out var key);
                Enum.TryParse<PhysicalKey>(name, true, out var physical);
                Assert.True(key != Key.None || physical != PhysicalKey.None, name);
                Assert.Equal((Actions)(1 << index), keys.GetActions(key, physical, true));
            }
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void AllCd32ButtonsReachThePhysicalSerialOrder(int port)
    {
        using var machine = new LightweightA500Machine(LightweightA500Configuration.CreateCd32());
        const M68kBusAccessKind read = M68kBusAccessKind.CpuDataRead, write = M68kBusAccessKind.CpuDataWrite;
        ControllerElement[] order = [ControllerElement.East, ControllerElement.South, ControllerElement.North,
            ControllerElement.West, ControllerElement.RightShoulder, ControllerElement.LeftShoulder, ControllerElement.Start];
        var fire = (byte)(0x40 << port);
        var data = 0x0400 << (4 * port);
        long cycle = 0;
        for (var mask = 0; mask <= 127; mask++)
        {
            var pad = Snapshot(true, order.Select((element, index) => KeyValuePair.Create(element,
                ControllerElementValue.Button((mask & (1 << index)) != 0))).ToArray());
            var actions = CopperScreenGamepadInput.GetActions(pad);
            var direct = (byte)((int)actions & 63);
            machine.SubmitInput(port == 0 ? new((byte)(direct | 128), 0, 0, 0, 0, 0) : new(0, direct, 0, 0, 0, 0));
            machine.SetCd32PadButtons(port, CopperScreenLightweightSession.Cd32Buttons(actions));
            machine.WriteWord(0xDFF034, (ushort)(0x0200 << (4 * port)), ref cycle, write);
            machine.WriteByte(0xBFE201, (byte)(fire | 3), ref cycle, write);
            for (var bit = 0; bit < 7; bit++)
            {
                Assert.Equal((mask & (1 << bit)) != 0, (machine.ReadWord(0xDFF016, ref cycle, read) & data) == 0);
                machine.WriteByte(0xBFE001, fire, ref cycle, write);
                machine.WriteByte(0xBFE001, 0, ref cycle, write);
            }
            machine.WriteWord(0xDFF034, 0, ref cycle, write);
        }
    }
}
