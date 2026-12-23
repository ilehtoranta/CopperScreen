using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.LogicalTree;
using CopperScreen;
using System.Buffers.Binary;
using System.Reflection;

namespace CopperScreen.Tests;

public sealed class Cd32ZipGameFactAttribute : FactAttribute
{
    public Cd32ZipGameFactAttribute()
    {
        if (!Directory.Exists(Environment.GetEnvironmentVariable("COPPERSCREEN_CD32_ROM_DIR")) ||
            !File.Exists(Environment.GetEnvironmentVariable("COPPERSCREEN_CD32_GAME_ZIP")))
            Skip = "Supply a CD32 ROM folder with the FMV cartridge and a game ZIP with one CUE and companion tracks.";
    }
}

public sealed partial class LaunchWorkflowTests
{
    private const BindingFlags GameInstance = BindingFlags.Instance | BindingFlags.NonPublic;
    private static Task OpenGame(MainWindow window, params string[] paths) =>
        (Task)typeof(MainWindow).GetMethod("LaunchGameAsync", GameInstance)!.Invoke(window, [paths])!;
    private static Button DialogAction(Window dialog, string label) =>
        dialog.GetLogicalDescendants().OfType<Button>().Single(b => Equals(label, b.Content));
    private static async Task<Window> GameDialog(MainWindow window, string name)
    {
        await Until(() => window.OwnedWindows.Any(d => d.Title == name));
        var dialog = window.OwnedWindows.Single(d => d.Title == name);
        dialog.UpdateLayout();
        return dialog;
    }

    [Fact]
    public Task GamePreviewRequiresUsableFirmwareAndCancelRetainsTheLaunchDraft() => UiAsync(async () =>
    {
        var path = Path.Combine(_root, "Blank.adf");
        File.WriteAllBytes(path, new byte[901120]);
        var recent = new CopperScreenRecentSession(_root);
        var window = new MainWindow([], recent);
        window.Show();
        try
        {
            var draft = CopperScreenProfileStore.Serialize(MenuDraft(window), AppContext.BaseDirectory);
            var pending = OpenGame(window, path);
            var dialog = await GameDialog(window, "Launch floppy game");
            var boxes = dialog.GetLogicalDescendants().OfType<ComboBox>().ToList();
            var machine = boxes[0];
            var rom = boxes[1];
            machine.SelectedIndex = Array.IndexOf(Enum.GetValues<CopperScreenMachineModel>(), CopperScreenMachineModel.Amiga600);
            Assert.Equal(CopperScreenBundledMiniRom.Included, rom.Items.OfType<string>().Contains("CopperStart Mini"));
            Assert.Equal(CopperScreenBundledMiniRom.Included, DialogAction(dialog, "Start game").IsEnabled);
            Assert.True(DialogAction(dialog, "Choose ROM…").IsEnabled);
            Capture(dialog, "game-no-firmware");
            Click(DialogAction(dialog, "Cancel"));
            await pending;
            Assert.Equal(draft, CopperScreenProfileStore.Serialize(MenuDraft(window), AppContext.BaseDirectory));
            Assert.Empty(new CopperScreenGameLibrary(recent.DataDirectory).Recent());
        }
        finally
        {
            foreach (var dialog in window.OwnedWindows.ToArray()) dialog.Close();
            window.Close();
        }
    });

    [Fact]
    public Task ImportPreviewCancelLeavesOriginalSettingsAndReportsMissingMedia() => UiAsync(async () =>
    {
        var path = Path.Combine(_root, "fixture.fs-uae");
        File.WriteAllText(path, "[fs-uae]\namiga_model = A500\nfloppy_drive_0 = missing.adf\n");
        var recent = new CopperScreenRecentSession(_root);
        var window = new MainWindow([], recent);
        window.Show();
        try
        {
            var draft = CopperScreenProfileStore.Serialize(MenuDraft(window), AppContext.BaseDirectory);
            var pending = OpenGame(window, path);
            var dialog = await GameDialog(window, "Review fixture.fs-uae");
            Assert.False(DialogAction(dialog, "Import and start").IsEnabled);
            Assert.Contains(dialog.GetLogicalDescendants().OfType<TextBlock>(), t => t.Text?.Contains("missing.adf") == true);
            Capture(dialog, "game-import-errors");
            Click(DialogAction(dialog, "Cancel"));
            await pending;
            Assert.Equal(draft, CopperScreenProfileStore.Serialize(MenuDraft(window), AppContext.BaseDirectory));
            Assert.Empty(new CopperScreenGameLibrary(recent.DataDirectory).Recent());
        }
        finally
        {
            foreach (var dialog in window.OwnedWindows.ToArray()) dialog.Close();
            window.Close();
        }
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task ImportedSetKeepsItsEmptyDriveAndSwapListOnReviewAfterRestart(bool fs) => UiAsync(async () =>
    {
        var path = Path.Combine(_root, fs ? "layout.fs-uae" : "layout.uae");
        var rom = InspectorRom();
        string Disk(string name)
        {
            var disk = Path.Combine(_root, name);
            File.WriteAllBytes(disk, new byte[901120]);
            return disk;
        }
        var boot = Disk("Boot.adf");
        var game = Disk("Game.adf");
        var spare = Disk("Spare.adf");
        var contents = fs
            ? $"[fs-uae]\namiga_model=A500\nkickstart_file={rom}\nfloppy_drive_count=4\nfloppy_drive_0=$config/Boot.adf\nfloppy_drive_2=Game.adf\nfloppy_image_1=Spare.adf\n"
            : $"quickstart=A500,0\nkickstart_rom_file={rom}\nnr_floppies=4\nfloppy0=Boot.adf\nfloppy2=Game.adf\ndiskimage1=Spare.adf\n";
        File.WriteAllText(path, contents);
        var recent = new CopperScreenRecentSession(_root);
        var window = new MainWindow([], recent);
        CopperScreenRuntime? Runtime() =>
            (CopperScreenRuntime?)typeof(MainWindow).GetField("_runtime", GameInstance)!.GetValue(window);
        void Check()
        {
            var state = Assert.IsType<CopperScreenRuntime>(Runtime()).CurrentState;
            Assert.Equal(new[] { boot, null, game, null }, state.Drives.Select(d => d.DiskPath));
            Assert.All(state.Drives, d => Assert.True(d.Connected && (!d.HasDisk || d.WriteProtected)));
            var entry = Assert.Single(new CopperScreenGameLibrary(recent.DataDirectory).Recent());
            Assert.Equal(new[] { boot, game, spare }, entry.Media.Items);
            Assert.Equal(contents, File.ReadAllText(path));
        }

        window.Show();
        try
        {
            var pending = OpenGame(window, path);
            var dialog = await GameDialog(window, "Review " + Path.GetFileName(path));
            var start = DialogAction(dialog, "Import and start");
            Assert.True(start.IsEnabled);
            Click(start);
            await pending;
            Check();
            Click(Named<Button>(window, "Stop"));
            await Until(() => Runtime() == null);
            window.Close();

            window = new MainWindow([], new CopperScreenRecentSession(_root));
            window.Show();
            Click(Button(window, "Review game…"));
            dialog = await GameDialog(window, "Launch floppy game");
            Capture(dialog, fs ? "review-fs-uae" : "review-uae");
            Click(DialogAction(dialog, "Start game"));
            await Until(() => Runtime() != null &&
                !(bool)typeof(MainWindow).GetField("_openingGame", GameInstance)!.GetValue(window)!);
            Check();
        }
        finally
        {
            foreach (var dialog in window.OwnedWindows.ToArray()) dialog.Close();
            window.Close();
        }
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task RecentDiscWithMissingFilesCanBeRepairedBeforeStarting(bool missingRom) => UiAsync(async () =>
    {
        var path = Path.Combine(_root, "disc.cue");
        var kick = Path.Combine(_root, "kick.rom");
        var track = Path.Combine(_root, "data.bin");
        File.WriteAllText(path, "FILE \"data.bin\" BINARY\n  TRACK 01 MODE1/2048\n    INDEX 01 00:00:00\n");
        if (missingRom) File.WriteAllBytes(track, new byte[2048]);
        else File.WriteAllBytes(kick, []);
        var recent = new CopperScreenRecentSession(_root);
        var library = new CopperScreenGameLibrary(recent.DataDirectory);
        var launch = new CopperScreenCd32Launch(kick, null, path, CopperMod.Amiga.Lightweight.LightweightCd32Region.Pal, 0);
        library.Remember(new(path, new(CopperScreenLaunchKind.CompactDisc, [path]), Cd32: launch),
            CopperScreenSettingsDraft.FromStartupOptions(CopperScreenStartupOptions.Parse([], AppContext.BaseDirectory)));
        var window = new MainWindow([], recent);
        window.Show();
        try
        {
            var pending = OpenGame(window, path);
            await Until(() => window.OwnedWindows.Any() || pending.IsCompleted);
            var dialog = Assert.Single(window.OwnedWindows);
            var missing = missingRom ? "kick.rom" : "data.bin";
            Assert.Contains(dialog.GetLogicalDescendants().OfType<TextBlock>(), t => t.Text?.Contains(missing) == true);
            Assert.Equal(path, Named<TextBox>(dialog, "CD32 disc (optional)").Text);
            Click(DialogAction(dialog, "Cancel"));
            await pending;
            Assert.Equal(launch, library.Find(path)!.Value.Entry.Cd32);
            Assert.Null(typeof(MainWindow).GetField("_runtime", GameInstance)!.GetValue(window));
        }
        finally
        {
            foreach (var dialog in window.OwnedWindows.ToArray()) dialog.Close();
            window.Close();
        }
    });

    [Cd32ZipGameFact]
    public Task NativeCd32ArchiveReopensTheIndexedRomsDiscAndQuickSlot() => UiAsync(async () =>
    {
        var path = Path.Combine(_root, "original.zip");
        File.Copy(Environment.GetEnvironmentVariable("COPPERSCREEN_CD32_GAME_ZIP")!, path);
        var recent = new CopperScreenRecentSession(_root);
        var library = new CopperScreenGameLibrary(recent.DataDirectory);
        var index = await Task.Run(() => CopperScreenRomLibrary.Scan(
            Environment.GetEnvironmentVariable("COPPERSCREEN_CD32_ROM_DIR")!));
        index.Save(recent.DataDirectory);
        var window = new MainWindow([], recent);
        CopperScreenRuntime? Runtime() => (CopperScreenRuntime?)typeof(MainWindow).GetField("_runtime", GameInstance)!.GetValue(window);
        window.Show();
        try
        {
            var pending = OpenGame(window, path);
            await Until(() => window.OwnedWindows.Any() || pending.IsCompleted);
            var dialog = Assert.Single(window.OwnedWindows);
            var source = Named<TextBox>(dialog, "CD32 disc (optional)").Text!;
            Assert.Contains("#/", source);
            Assert.EndsWith(".cue", source, StringComparison.OrdinalIgnoreCase);
            var main = Named<TextBox>(dialog, "Stock CD32 or CopperStart Full ROM").Text;
            Assert.Contains(index.Images, r => r.Path == main &&
                r.Kind is CopperScreenRomKind.Cd32 or CopperScreenRomKind.Cd32Combined);
            var cartridge = Named<TextBox>(dialog, "FMV cartridge ROM (optional)");
            Assert.True(string.IsNullOrEmpty(cartridge.Text));
            Click(DialogAction(dialog, "Use indexed cartridge"));
            Assert.Contains(index.Images, r => r.Path == cartridge.Text && r.Kind == CopperScreenRomKind.Fmv);
            Named<ComboBox>(dialog, "Fast RAM").SelectedIndex = 5;
            Click(DialogAction(dialog, "Start CD32"));
            Assert.True(dialog.IsVisible);
            Named<ComboBox>(dialog, "Fast RAM").SelectedIndex = 0;
            Assert.DoesNotContain(dialog.GetLogicalDescendants().OfType<TextBlock>(), t => t.Text?.Contains("at most 4 MiB") == true);
            Capture(dialog, "cd32-archive-review");
            Click(DialogAction(dialog, "Start CD32"));
            await pending.WaitAsync(TimeSpan.FromSeconds(60));
            var runtime = Assert.IsType<CopperScreenRuntime>(Runtime());
            Assert.True(runtime.IsCd32);
            var saved = Assert.Single(library.Recent());
            Assert.Equal(source, saved.Source);
            Assert.Equal(main, saved.Cd32!.KickstartPath);
            Assert.Equal(cartridge.Text, saved.Cd32.FmvRomPath);
            Assert.Equal(source, saved.Cd32.DiscPath);
            await Until(() => runtime.CurrentState.FrameNumber >= 550);
            Assert.Equal(source, runtime.CurrentState.Cd32DiscPath);
            Task Debug(string command) => (Task)typeof(MainWindow).GetMethod("RunDebuggerCommandAsync", GameInstance)!
                .Invoke(window, [command])!;
            await Debug("pause");
            var view = Named<ComboBox>(window, "Debugger view");
            view.SelectedItem = "CD32";
            window.UpdateLayout();
            var pane = SettingsField<TextBlock>(window, "_debuggerInspector");
            Assert.True(pane.IsEffectivelyVisible);
            Assert.Contains("Akiko", pane.Text);
            Assert.Contains("CL450", pane.Text);
            Assert.Contains("L64111", pane.Text);
            await Debug("step");
            Assert.Equal("CD32", view.SelectedItem);
            Capture(window, "debug-cd32");
            await Debug("close");
            var directory = runtime.StateDirectory(recent.DataDirectory)!;
            Assert.True((await runtime.TogglePausedAsync()).State.IsPaused);
            var original = await runtime.SaveSlotAsync(directory, 0);
            Assert.True(original.Success, original.Message);
            var before = Preview(0);
            Assert.True(before.Field >= 500);
            CopperScreenSlotPreview Preview(int slot)
            {
                using var input = File.OpenRead(CopperScreenRuntime.SlotPath(directory, slot));
                return CopperScreenSlotPreview.Read(input);
            }
            Click(Named<Button>(window, "Stop"));
            await Until(() => Runtime() == null);
            window.Close();
            window = new MainWindow([], new CopperScreenRecentSession(_root));
            window.Show();
            await OpenGame(window, path).WaitAsync(TimeSpan.FromSeconds(60));
            runtime = Assert.IsType<CopperScreenRuntime>(Runtime());
            Assert.Equal(directory, runtime.StateDirectory(recent.DataDirectory));
            Assert.Equal(saved.Cd32, Assert.Single(library.Recent()).Cd32);
            Assert.True((await runtime.TogglePausedAsync()).State.IsPaused);
            var result = await runtime.LoadSlotAsync(directory, 0);
            Assert.True(result.Success, result.Message);
            Assert.Equal(original.State.Cpu, result.State.Cpu);
            Assert.Equal(source, result.State.Cd32DiscPath);
            // Presentation serials are local to the new window. Compare
            // the actual guest field and picture at the paused boundary.
            var verification = await runtime.SaveSlotAsync(directory, 1);
            Assert.True(verification.Success, verification.Message);
            var after = Preview(1);
            Assert.Equal(before.Field, after.Field);
            Assert.Equal(before.Pixels, after.Pixels);
            Click(Named<Button>(window, "Stop"));
            await Until(() => Runtime() == null);
            window.Close();

            // Work only on our own temporary copy. Locate a missing disc
            // through Play again, then re-drop it by its new ZIP name.
            var moved = Path.Combine(_root, "moved.zip");
            File.Move(path, moved);
            var expected = source.Replace(path, moved, StringComparison.OrdinalIgnoreCase);
            window = new MainWindow([], new CopperScreenRecentSession(_root));
            window.Show();
            Click(Button(window, "Play again"));
            await Until(() => window.OwnedWindows.Any());
            var repair = Assert.Single(window.OwnedWindows);
            Assert.Equal(source, Named<TextBox>(repair, "CD32 disc (optional)").Text);
            var keep = Assert.Single(repair.GetLogicalDescendants().OfType<CheckBox>(),
                box => box.Content?.ToString()?.Contains("slots") == true);
            Assert.True(keep.IsChecked);
            Capture(repair, "cd32-relocate");
            Named<TextBox>(repair, "CD32 disc (optional)").Text = moved;
            Click(DialogAction(repair, "Start CD32"));
            await Until(() => Runtime()?.CurrentState.FrameNumber > 1);
            runtime = Runtime()!;
            Assert.Equal(directory, runtime.StateDirectory(recent.DataDirectory));
            var updated = Assert.Single(library.Recent());
            Assert.Equal(expected, updated.Cd32!.DiscPath);
            Assert.Contains("moved", updated.ToString());
            Assert.Equal(expected, runtime.CurrentState.Cd32DiscPath);
            Click(Named<Button>(window, "Stop"));
            await Until(() => Runtime() == null);
            window.Close();
            window = new MainWindow([], new CopperScreenRecentSession(_root));
            window.Show();
            await OpenGame(window, moved).WaitAsync(TimeSpan.FromSeconds(60));
            runtime = Assert.IsType<CopperScreenRuntime>(Runtime());
            Assert.Equal(directory, runtime.StateDirectory(recent.DataDirectory));
            Assert.Equal(saved.Cd32.FmvRomPath, Assert.Single(library.Recent()).Cd32!.FmvRomPath);
            Assert.True((await runtime.TogglePausedAsync()).State.IsPaused);
            result = await runtime.LoadSlotAsync(directory, 0);
            Assert.True(result.Success, result.Message);
            Assert.Equal(original.State.Cpu, result.State.Cpu);
            Assert.Equal(expected, result.State.Cd32DiscPath);
        }
        finally
        {
            foreach (var dialog in window.OwnedWindows.ToArray()) dialog.Close();
            window.Close();
        }
    });

    [Fact]
    public Task ImportedCd32SettingsCanBeReviewedAndCancelledWithTheirOriginalRegion() => UiAsync(async () =>
    {
        var file = Path.Combine(_root, "game.uae");
        var iso = Path.Combine(_root, "data.iso");
        var rom = Path.Combine(_root, "system.rom");
        File.WriteAllBytes(iso, new byte[2048]);
        File.WriteAllBytes(rom, []);
        File.WriteAllText(file, "quickstart=CD32,0\nkickstart_rom_file=system.rom\ncdimage0=data.iso,image\nntsc=true\n");
        var recent = new CopperScreenRecentSession(_root);
        var window = new MainWindow([], recent);
        window.Show();
        try
        {
            var pending = OpenGame(window, file);
            var preview = await GameDialog(window, "Review game.uae");
            Click(DialogAction(preview, "Import and start"));
            await Until(() => window.OwnedWindows.Any(w => w != preview) || pending.IsCompleted);
            var dialog = Assert.Single(window.OwnedWindows, w => w != preview);
            Assert.Equal(1, Named<ComboBox>(dialog, "Video standard").SelectedIndex);
            Assert.Equal(rom, Named<TextBox>(dialog, "Stock CD32 or CopperStart Full ROM").Text);
            Assert.Equal(iso, Named<TextBox>(dialog, "CD32 disc (optional)").Text);
            Click(DialogAction(dialog, "Cancel"));
            await pending;
            Assert.Empty(new CopperScreenGameLibrary(recent.DataDirectory).Recent());
        }
        finally
        {
            foreach (var dialog in window.OwnedWindows.ToArray()) dialog.Close();
            window.Close();
        }
    });

    [Fact]
    public Task SharedBootDiskOffersDistinctSavedSetsAndKeepsTheirAssignmentsOnRestart() => UiAsync(async () =>
    {
        string Disk(string name)
        {
            var path = Path.Combine(_root, name);
            File.WriteAllBytes(path, new byte[901120]);
            return path;
        }
        var boot = Disk("Boot.adf");
        var first = Disk("Level One.adf");
        var second = Disk("Level Two.adf");
        var rom = InspectorRom();
        var recent = new CopperScreenRecentSession(_root);
        var library = new CopperScreenGameLibrary(recent.DataDirectory);
        var draft = CopperScreenMachinePresets.Apply(CopperScreenSettingsDraft.FromStartupOptions(
            CopperScreenStartupOptions.Parse([], AppContext.BaseDirectory)), CopperScreenMachineModel.Amiga500);
        draft.KickstartSource = CopperScreenKickstartSource.KickstartRom;
        draft.KickstartRomPath = rom;
        draft.FloppyDriveCount = 2;
        draft.DriveDiskPaths[0] = boot;
        foreach (var data in new[] { first, second })
        {
            draft.DriveDiskPaths[1] = data;
            draft.Input = draft.Input.WithPortAssignment(2, data == first
                ? CopperScreenControllerProfile.WasdJoystick.Id : CopperScreenControllerProfile.NumpadJoystick.Id);
            library.Remember(new(boot, new(CopperScreenLaunchKind.Floppy, [boot, data])), draft);
        }

        var window = new MainWindow([], recent);
        CopperScreenRuntime? Runtime() =>
            (CopperScreenRuntime?)typeof(MainWindow).GetField("_runtime", GameInstance)!.GetValue(window);
        window.Show();
        try
        {
            var pending = OpenGame(window, boot);
            await Until(() => window.OwnedWindows.Any() || pending.IsCompleted);
            var prompt = Assert.Single(window.OwnedWindows);
            var choices = prompt.GetLogicalDescendants().OfType<ListBox>().Single();
            Assert.Equal(3, choices.Items.Count);
            choices.SelectedItem = choices.Items.Cast<object>().Single(x => x.ToString()!.Contains("Level One"));
            Capture(prompt, "choose-shared-boot");
            Click(DialogAction(prompt, "Select"));
            await pending;
            var firstRuntime = Assert.IsType<CopperScreenRuntime>(Runtime());
            Assert.Equal(first, firstRuntime.CurrentState.Drives[1].DiskPath);
            Assert.Equal(CopperScreenControllerProfile.WasdJoystick.Id, MenuDraft(window).Input.Port2ProfileId);
            var folder = firstRuntime.StateDirectory(recent.DataDirectory);
            Click(Named<Button>(window, "Stop"));
            await Until(() => Runtime() == null);
            window.Close();
            window = new MainWindow([], new CopperScreenRecentSession(_root));
            window.Show();
            await OpenGame(window, second, boot).WaitAsync(TimeSpan.FromSeconds(15));
            var other = Assert.IsType<CopperScreenRuntime>(Runtime());
            Assert.Equal(second, other.CurrentState.Drives[1].DiskPath);
            Assert.Equal(CopperScreenControllerProfile.NumpadJoystick.Id, MenuDraft(window).Input.Port2ProfileId);
            Assert.NotEqual(folder, other.StateDirectory(recent.DataDirectory));
            Assert.Equal(2, library.Recent().Count());
        }
        finally
        {
            foreach (var dialog in window.OwnedWindows.ToArray()) dialog.Close();
            window.Close();
        }
    });

    [Fact]
    public Task RecentSetCanBeReviewedOrRelocatedBeforeRestartWithoutLosingItsProfile() => UiAsync(async () =>
    {
        var a = Path.Combine(_root, "Boot disk.adf");
        var b = Path.Combine(_root, "Data disk.adf");
        File.WriteAllBytes(a, new byte[901120]);
        File.WriteAllBytes(b, new byte[901120]);
        var recent = new CopperScreenRecentSession(_root);
        var library = new CopperScreenGameLibrary(recent.DataDirectory);
        var draft = CopperScreenSettingsDraft.FromStartupOptions(CopperScreenStartupOptions.Parse([], AppContext.BaseDirectory));
        draft = CopperScreenMachinePresets.Apply(draft, CopperScreenMachineModel.Amiga600);
        draft.KickstartSource = CopperScreenKickstartSource.KickstartRom;
        draft.KickstartRomPath = DefaultRomFixture(1, "review");
        draft.DriveDiskPaths[0] = a;
        draft.FloppyDriveCount = 1;
        library.Remember(new(b, new(CopperScreenLaunchKind.Floppy, [a, b])), draft);
        var window = new MainWindow([], recent);
        window.Show();
        try
        {
            var original = CopperScreenProfileStore.Serialize(MenuDraft(window), AppContext.BaseDirectory);
            window.UpdateLayout();
            var recentGames = Named<ComboBox>(window, "Recently played games");
            Assert.True(recentGames.IsEffectivelyVisible);
            Assert.Equal(b, Assert.IsType<CopperScreenGameEntry>(recentGames.SelectedItem).Source);
            Assert.True(recentGames.Bounds.Width >= 260, "Recent titles need room beside the actions.");
            Capture(window, "recent-game");
            Click(Button(window, "Review game…"));
            var dialog = await GameDialog(window, "Launch floppy game");
            var boxes = dialog.GetLogicalDescendants().OfType<ComboBox>().ToList();
            Assert.Equal("Amiga 600 / 600HD", boxes[0].SelectedItem);
            Assert.Equal(0, boxes[2].SelectedIndex);
            boxes[0].SelectedIndex = 0;
            Click(DialogAction(dialog, "Cancel"));
            await Until(() => !(bool)typeof(MainWindow).GetField("_openingGame", GameInstance)!.GetValue(window)!);
            Assert.Equal(original, CopperScreenProfileStore.Serialize(MenuDraft(window), AppContext.BaseDirectory));

            // The original source itself has moved. The rest of the set is still available.
            File.Move(b, Path.Combine(_root, "Moved.adf"));
            Click(Button(window, "Play again"));
            dialog = await GameDialog(window, "Launch floppy game");
            var disks = dialog.GetLogicalDescendants().OfType<ListBox>().Single();
            Assert.Contains("Missing", disks.SelectedItem?.ToString());
            Assert.Contains("Data disk.adf", disks.SelectedItem?.ToString());
            Assert.True(DialogAction(dialog, "Locate disk…").IsEnabled);
            Assert.False(DialogAction(dialog, "Start game").IsEnabled);
            Capture(dialog, "game-locate-disk");
            Click(DialogAction(dialog, "Cancel"));
            Assert.Equal(new[] { a, b }, Assert.Single(library.Recent()).Media.Items);
            Assert.Equal(CopperScreenMachineModel.Amiga600,
                CopperScreenMachinePresets.Identify(library.Find(b)!.Value.Settings));
        }
        finally
        {
            foreach (var dialog in window.OwnedWindows.ToArray()) dialog.Close();
            window.Close();
        }
    });

    [Fact]
    public Task GameLaunchRemembersOrderedSetAndLoadsQuickThumbnailInFreshWindow() => UiAsync(async () =>
    {
        var rom = DefaultRomFixture(0, "play");
        var bytes = File.ReadAllBytes(rom);
        BinaryPrimitives.WriteUInt32BigEndian(bytes, 0x70000);
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(4), 0xFC0100);
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(0x100), 0x60FE);
        File.WriteAllBytes(rom, bytes);
        var a = Path.Combine(_root, "First.adf");
        var b = Path.Combine(_root, "Second.adf");
        File.WriteAllBytes(a, new byte[901120]);
        var second = new byte[901120];
        second[512] = 0xA7;
        File.WriteAllBytes(b, second);
        var recent = new CopperScreenRecentSession(_root);
        var library = new CopperScreenGameLibrary(recent.DataDirectory);
        var window = new MainWindow([], recent);
        window.Show();
        try
        {
            window.SelectOriginalRom(rom);
            var pending = OpenGame(window, b, a);
            var dialog = await GameDialog(window, "Launch floppy game");
            var disks = dialog.GetLogicalDescendants().OfType<ListBox>().Single();
            disks.SelectedIndex = 1;
            Click(DialogAction(dialog, "Move up"));
            Assert.Contains("First.adf", disks.SelectedItem?.ToString());
            dialog.GetLogicalDescendants().OfType<ComboBox>().Single(box =>
                box.Items.OfType<string>().Any(label => label.StartsWith("DF0 only"))).SelectedIndex = 0;
            Capture(dialog, "game-ordered-set");
            Click(DialogAction(dialog, "Start game"));
            await pending;
            var saved = Assert.Single(library.Recent());
            Assert.Equal(new[] { a, b }, saved.Media.Items);
            var source = saved.Source;
            var runtime = (CopperScreenRuntime)typeof(MainWindow).GetField("_runtime", GameInstance)!.GetValue(window)!;
            await Until(() => runtime.CurrentState.FrameNumber > 1);
            Assert.Equal(a, runtime.CurrentState.DiskPath);
            await (Task)typeof(MainWindow).GetMethod("InsertNextDiskAsync", GameInstance)!.Invoke(window, null)!;
            var swappedAt = runtime.CurrentState.FrameNumber;
            await Until(() => runtime.CurrentState.FrameNumber > swappedAt + 30);
            Assert.Equal(b, runtime.CurrentState.DiskPath);
            Assert.True((await runtime.SetDriveWriteProtectedAsync(0, false)).Success);
            var directory = runtime.StateDirectory(recent.DataDirectory)!;
            await (Task)typeof(MainWindow).GetMethod("UseStateSlotAsync", GameInstance)!.Invoke(window, [0, false])!;
            var quick = CopperScreenRuntime.SlotPath(directory, 0);
            Assert.True(File.Exists(quick));
            Click(Named<Button>(window, "Stop"));
            await Until(() => typeof(MainWindow).GetField("_runtime", GameInstance)!.GetValue(window) == null);
            window.Close();

            window = new MainWindow([], new CopperScreenRecentSession(_root));
            window.Show();
            // The original drop was B,A, but the remembered order is A,B.
            // Dropping the same set in another order must find the same game.
            await OpenGame(window, a, b).WaitAsync(TimeSpan.FromSeconds(15));
            runtime = (CopperScreenRuntime)typeof(MainWindow).GetField("_runtime", GameInstance)!.GetValue(window)!;
            Assert.Equal(directory, runtime.StateDirectory(recent.DataDirectory));
            Assert.Equal(new[] { a, b }, Assert.Single(library.Recent()).Media.Items);
            Assert.Equal(a, runtime.CurrentState.DiskPath);
            var slots = (Task)typeof(MainWindow).GetMethod("ShowStateSlotsAsync", GameInstance)!.Invoke(window, null)!;
            dialog = await GameDialog(window, "Save states");
            Capture(dialog, "game-slots");
            var load = dialog.GetLogicalDescendants().OfType<Button>().Single(b => AutomationProperties.GetName(b) == "Load Quick");
            Assert.True(load.IsEnabled);
            Click(load);
            await slots;
            Assert.True(File.Exists(CopperScreenRuntime.SlotPath(directory, -1)));
            Assert.Equal(b, runtime.CurrentState.DiskPath);
            Assert.Equal(b, MenuDraft(window).DriveDiskPaths[0]);
            Assert.False(runtime.CurrentState.Drives[0].WriteProtected);

            var input = MenuDraft(window).Input.WithPortAssignment(2, CopperScreenControllerProfile.WasdJoystick.Id);
            typeof(MainWindow).GetMethod("ApplyQuickInputs", GameInstance)!.Invoke(window, [input, true]);
            // Closing the window directly must also retain a committed change.
            window.Close();
            await Until(() => !window.IsVisible);
            var reloaded = new CopperScreenGameLibrary(recent.DataDirectory).Find(source)!.Value;
            Assert.Equal(CopperScreenControllerProfile.WasdJoystick.Id, reloaded.Settings.Input.Port2ProfileId);
            Assert.Equal(new[] { a, b }, reloaded.Entry.Media.Items);
            Assert.Equal(a, reloaded.Settings.DriveDiskPaths[0]);
            Assert.True(reloaded.Settings.DriveWriteProtected[0]);
        }
        finally
        {
            foreach (var dialog in window.OwnedWindows.ToArray()) dialog.Close();
            window.Close();
        }
    });
}
