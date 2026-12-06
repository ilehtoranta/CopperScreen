using System.Buffers.Binary;
using System.IO.Compression;
using System.Reflection;
using System.Text;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.LogicalTree;
using CopperDisk.FileSystem;

namespace CopperScreen.Tests;

public class WhdLoadFullFactAttribute : FactAttribute
{
    public WhdLoadFullFactAttribute()
    {
        if (!CopperScreenWhdLoadFirmware.IsAvailable(AppContext.BaseDirectory)) Skip = "Stage the qualified CopperStart Full WHDLoad bundle.";
    }
}

public sealed class WhdLoadHighwayReplayFactAttribute : WhdLoadFullFactAttribute
{
    public WhdLoadHighwayReplayFactAttribute()
    {
        foreach (var variable in new[] { "COPPERSCREEN_WHDLOAD_TEST_GAME", "COPPERSCREEN_WHDLOAD_TEST_WORKBENCH", "COPPERSCREEN_WHDLOAD_TEST_LOADER" })
            if (!File.Exists(Environment.GetEnvironmentVariable(variable)))
                Skip ??= "Supply the local Highway 1930 install, Workbench ADF and WHDLoad executable or package.";
    }
}

public sealed class WhdLoadLaunchTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("CopperWhdTest-");
    public void Dispose() => _root.Delete(recursive: true);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PreparesBothInputsAsIsolatedGuestLaunchesWithPersistentSaves(bool archive)
    {
        var setup = NewSetup(compressWorkbench: archive);
        var data = Path.Combine(_root.FullName, "User");
        var title = NewGame(archive);
        var original = File.ReadAllBytes(title);
        var baseline = new CopperScreenSettingsDraft();
        baseline.HardDrives.Add(new(0, "existing.hdf", true, 0));
        string saveFolder, system;
        using (var launch = await CopperScreenWhdLoadLaunch.OpenAsync(title))
        {
            if (archive) Assert.Equal(2, launch.Slaves.Count);
            var selected = Assert.Single(launch.Slaves, path => Path.GetFileName(path) == "A title.slave");
            var draft = await launch.PrepareAsync(baseline, setup, selected, "Data", data);
            Assert.Equal(CopperScreenMachineModel.Amiga1200, CopperScreenMachinePresets.Identify(draft));
            Assert.Equal(M68kBackendKind.AccurateM68040, draft.CpuBackend);
            Assert.Equal(2048, draft.ChipRamKb);
            Assert.Equal(128 * 1024, draft.RealFastRamKb);
            Assert.All(draft.DriveDiskPaths, Assert.Null);
            Assert.Single(baseline.HardDrives);
            Assert.All(draft.HostDirectories, mount => Assert.Null(mount.BootPriority));
            var boot = Assert.Single(draft.HardDrives);
            Assert.Equal(AmigaHardfileMountMode.RigidDiskBlock, boot.Mode);
            system = boot.Path;
            using var image = DiskImageSession.Open(system);
            var volume = Assert.Single(image.Volumes);
            volume.Mount();
            Assert.Equal("DH0", volume.DeviceName);
            var script = Encoding.Latin1.GetString(ReadDiskFile(volume, "S", "Startup-Sequence"));
            Assert.Contains("CD GAME0:\nSYS:C/WHDLoad Slave=\"A title.slave\" Data=\"Data\"", script);
            Assert.Contains("SavePath=SAVE0: SaveDir=Game", script);
            Assert.Contains("QuitKey=88", script);
            Assert.DoesNotContain("OLD-STARTUP", script);
            Assert.Equal(FakeLoader, ReadDiskFile(volume, "C", "WHDLoad"));
            var game = Assert.Single(draft.HostDirectories, mount => mount.DeviceName == "GAME0");
            Assert.True(game.ReadOnly);
            Assert.Equal(new byte[] { 42 }, File.ReadAllBytes(Path.Combine(game.Path, "Data", "Disk.1")));
            saveFolder = Assert.Single(draft.HostDirectories, mount => mount.DeviceName == "SAVE0").Path;
            File.WriteAllText(Path.Combine(saveFolder, "persist"), "saved");
        }
        Assert.False(File.Exists(system));
        Assert.Equal(original, File.ReadAllBytes(title));
        using var reopened = await CopperScreenWhdLoadLaunch.OpenAsync(title);
        var replay = await reopened.PrepareAsync(baseline, setup, reopened.Slaves[0], null, data);
        Assert.Equal(saveFolder, replay.HostDirectories.Single(m => m.DeviceName == "SAVE0").Path);
        Assert.Equal("saved", File.ReadAllText(Path.Combine(saveFolder, "persist")));
    }

    private static byte[] ReadDiskFile(DiskVolume volume, string drawer, string name)
    {
        var directory = Assert.Single(volume.ReadDirectory(volume.Root), entry => entry.Name == drawer);
        var file = Assert.Single(volume.ReadDirectory(directory), entry => entry.Name == name);
        using var input = volume.OpenRead(file);
        using var output = new MemoryStream();
        input.CopyTo(output);
        return output.ToArray();
    }

    [WhdLoadFullFact]
    public async Task DefaultStagesTheFullRomGuestAndPersistsHdfSaves()
    {
        var setup = NewSetup() with { UseOriginalKickstart = false };
        var game = NewGame(archive: true);
        var user = Path.Combine(_root.FullName, "User");
        const string slaveName = "A title.slave";
        using (var launch = await CopperScreenWhdLoadLaunch.OpenAsync(game))
        {
            var slave = launch.Slaves.Single(path => Path.GetFileName(path) == slaveName);
            var draft = await launch.PrepareAsync(new(), setup, slave, "Data", user);
            Assert.True(draft.WhdLoadFull);
            Assert.True(draft.Clone().ToStartupOptions(AppContext.BaseDirectory).WhdLoadFull);
            Assert.Null(draft.KickstartRomPath);
            Assert.Equal(CopperScreenKickstartSource.CopperStart, draft.KickstartSource);
            Assert.Equal(M68kBackendKind.AccurateM68040, draft.CpuBackend);
            Assert.Equal(128 * 1024, draft.RealFastRamKb);
            Assert.Empty(draft.HostDirectories);
            var hardfile = Assert.Single(draft.HardDrives);
            Assert.Equal(AmigaHardfileMountMode.RigidDiskBlock, hardfile.Mode);
            using var image = DiskImageSession.Open(hardfile.Path);
            var volume = Assert.Single(image.Volumes);
            volume.Mount();
            Assert.Equal(FakeSlave, ReadDiskFile(volume, "Game", slaveName));
            Assert.NotEmpty(ReadDiskFile(volume, "L", "CopperDesktop"));
            Assert.NotEmpty(ReadDiskFile(volume, "L", "CopperShell"));
            var script = Encoding.Latin1.GetString(ReadDiskFile(volume, "S", "Startup-Sequence"));
            Assert.Contains("CD SYS:Game\nSYS:C/WHDLoad Slave=\"A title.slave\" Data=\"Data\" SavePath=SYS:Saves", script);
            Assert.Contains("QuitKey=88", script);
            Assert.DoesNotContain("LoadWB", script);
            Assert.DoesNotContain("SplashDelay", script);
            var saves = volume.ReadDirectory(volume.Root).Single(entry => entry.Name == "Saves");
            var save = Path.Combine(_root.FullName, "Score");
            File.WriteAllBytes(save, [42]);
            image.Import(volume, saves, [save]);
        }
        using var replay = await CopperScreenWhdLoadLaunch.OpenAsync(game);
        var source = replay.Slaves.Single(path => Path.GetFileName(path) == slaveName);
        var restart = await replay.PrepareAsync(new(), setup, source, "Data", user);
        using var reopened = DiskImageSession.Open(Assert.Single(restart.HardDrives).Path);
        var mounted = Assert.Single(reopened.Volumes);
        mounted.Mount();
        Assert.Equal(new byte[] { 42 }, ReadDiskFile(mounted, "Saves", "Score"));
    }

    [Fact]
    public async Task ExtractionRejectsAbsolutePathsAndKeepsRelativePathsInsideStaging()
    {
        var archive = Path.Combine(_root.FullName, "title.lha");
        WriteLha(archive, ("../outside.slave", FakeSlave));
        var staged = Directory.CreateDirectory(Path.Combine(_root.FullName, "Stage")).FullName;
        var files = await CopperScreenLhaArchive.ExtractAsync(archive, staged, default);
        Assert.Equal(Path.Combine(staged, "outside.slave"), Assert.Single(files));
        Assert.False(File.Exists(Path.Combine(_root.FullName, "outside.slave")));
        WriteLha(archive, ("/absolute.slave", FakeSlave));
        await Assert.ThrowsAnyAsync<IOException>(() => CopperScreenWhdLoadLaunch.OpenAsync(archive));
    }

    [Fact]
    public async Task OnlyOneLaunchCanWriteTheSameTitleSaves()
    {
        var setup = NewSetup();
        var title = NewGame(archive: false);
        var current = new CopperScreenSettingsDraft();
        using var first = await CopperScreenWhdLoadLaunch.OpenAsync(title);
        using var second = await CopperScreenWhdLoadLaunch.OpenAsync(title);
        _ = await first.PrepareAsync(current, setup, first.Slaves[0], null, _root.FullName);
        await Assert.ThrowsAnyAsync<IOException>(() => second.PrepareAsync(current, setup, second.Slaves[0], null, _root.FullName));
    }

    private static byte[] FakeLoader => [0, 0, 3, 0xf3, 0, 0, 0, 0];
    private static byte[] FakeSlave => [.. FakeLoader, .. "WHDLOADS"u8];

    private CopperScreenWhdLoadSetup NewSetup(bool compressWorkbench = false) => NewSetup(_root.FullName, compressWorkbench);

    internal static CopperScreenWhdLoadSetup NewSetup(string root, bool compressWorkbench = false)
    {
        var rom = Path.Combine(root, "native-test.rom");
        var romBytes = new byte[524288];
        BinaryPrimitives.WriteUInt32BigEndian(romBytes, 0x001ff000);
        BinaryPrimitives.WriteUInt32BigEndian(romBytes.AsSpan(4), 0x00f80020);
        BinaryPrimitives.WriteUInt16BigEndian(romBytes.AsSpan(12), 40);
        // STOP #$2700 gives the runtime a stable target without a guest ROM dependency.
        BinaryPrimitives.WriteUInt32BigEndian(romBytes.AsSpan(0x20), 0x4e722700);
        File.WriteAllBytes(rom, romBytes);
        var workbench = Path.Combine(root, "workbench-test.adf");
        using (var disk = File.Create(workbench))
        {
            disk.SetLength(901120);
            CopperScreenFileSystemFormatter.Format(disk, 0, disk.Length, CopperScreenHardDiskSetup.FileSystem.Ffs, "Test", default);
        }
        var commands = Directory.CreateDirectory(Path.Combine(root, "C")).FullName;
        foreach (var command in new[] { "Assign", "MakeDir", "LoadWB" }) File.WriteAllBytes(Path.Combine(commands, command), FakeLoader);
        var scripts = Directory.CreateDirectory(Path.Combine(root, "S")).FullName;
        File.WriteAllText(Path.Combine(scripts, "Startup-Sequence"), "OLD-STARTUP");
        using (var image = DiskImageSession.Open(workbench))
        {
            var volume = Assert.Single(image.Volumes);
            volume.Mount();
            image.Import(volume, volume.Root, [commands, scripts]);
        }
        if (compressWorkbench)
        {
            using var input = File.OpenRead(workbench);
            workbench += ".gz";
            using var output = File.Create(workbench);
            using var gzip = new GZipStream(output, CompressionMode.Compress);
            input.CopyTo(gzip);
        }
        var runtime = Path.Combine(root, "WHDLoad_usr.lha");
        WriteLha(runtime, ("WHDLoad/C/WHDLoad", FakeLoader), ("WHDLoad/C/WHDLoad.VFS", FakeLoader));
        return new(rom, workbench, runtime, "", UseOriginalKickstart: true);
    }

    private string NewGame(bool archive) => NewGame(_root.FullName, archive);

    internal static string NewGame(string root, bool archive)
    {
        if (archive)
        {
            var path = Path.Combine(root, "game.lha");
            WriteLha(path, ("Game/A title.slave", FakeSlave), ("Game/B alternate.slave", FakeSlave), ("Game/Data/Disk.1", [42]));
            return path;
        }
        var folder = Directory.CreateDirectory(Path.Combine(root, "Game", "Data")).Parent!.FullName;
        var slave = Path.Combine(folder, "A title.slave");
        File.WriteAllBytes(slave, FakeSlave);
        File.WriteAllBytes(Path.Combine(folder, "Data", "Disk.1"), [42]);
        return slave;
    }

    private static void WriteLha(string path, params (string Name, byte[] Data)[] files)
    {
        using var output = File.Create(path);
        foreach (var (name, data) in files)
        {
            var filename = Encoding.ASCII.GetBytes(name);
            var header = new byte[filename.Length + 24];
            header[0] = (byte)(header.Length - 2);
            "-lh0-"u8.CopyTo(header.AsSpan(2));
            BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(7), data.Length);
            BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(11), data.Length);
            header[19] = 0x20;
            header[21] = (byte)filename.Length;
            filename.CopyTo(header, 22);
            ushort crc = 0;
            foreach (var value in data)
            {
                crc ^= value;
                for (var bit = 0; bit < 8; bit++) crc = (ushort)((crc >> 1) ^ ((crc & 1) != 0 ? 0xa001 : 0));
            }
            BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(header.Length - 2), crc);
            header[1] = unchecked((byte)header.Skip(2).Sum(value => value));
            output.Write(header);
            output.Write(data);
        }
        output.WriteByte(0);
    }
}

public sealed partial class LaunchWorkflowTests
{
    [Fact]
    public Task WhdLoadRemembersTheGameOnlyAfterTheRuntimeStarts() => UiAsync(async () =>
    {
        var title = WhdLoadLaunchTests.NewGame(_root, archive: false);
        var oldTitle = WhdLoadLaunchTests.NewGame(Path.Combine(_root, "Previous"), archive: false);
        var previousGame = Path.Combine(Path.GetDirectoryName(oldTitle)!, "Previous title.slave");
        File.Move(oldTitle, previousGame);
        var setup = WhdLoadLaunchTests.NewSetup(_root);
        var saved = setup with { Game = previousGame, Data = "Data", Slave = Path.GetFileName(previousGame) };
        saved.Save(_root);
        var window = new MainWindow([title], new CopperScreenRecentSession(_root));
        window.Show();
        try
        {
            await Until(() => window.OwnedWindows.Any(w => w.Title == "Open WHDLoad game"));
            var dialog = window.OwnedWindows.Single(w => w.Title == "Open WHDLoad game");
            SettingsNamed<TextBox>(dialog, "Data drawer (optional)").Text = "Missing";
            Click(dialog.GetLogicalDescendants().OfType<Button>().Single(b => b.Content is "Launch game"));
            var status = Named<TextBlock>(window, "Startup guidance");
            await Until(() => status.Text?.Contains("Data drawer 'Missing' was not found", StringComparison.Ordinal) == true);
            Assert.Equal(saved, CopperScreenWhdLoadSetup.Load(_root));
            Assert.True(Button(window, "Launch Previous title").IsEnabled);

            Click(Button(window, "Open WHDLoad…"));
            dialog = window.OwnedWindows.Single(w => w.Title == "Open WHDLoad game");
            SettingsNamed<TextBox>(dialog, "Game file").Text = title;
            var data = SettingsNamed<TextBox>(dialog, "Data drawer (optional)");
            Assert.Empty(data.Text!);
            data.Text = "Data";
            Click(dialog.GetLogicalDescendants().OfType<Button>().Single(b => b.Content is "Launch game"));
            await Until(() => CopperScreenWhdLoadSetup.Load(_root)?.Game == title);
            var runtime = typeof(MainWindow).GetField("_runtime", BindingFlags.Instance | BindingFlags.NonPublic)!;
            Assert.IsType<CopperScreenRuntime>(runtime.GetValue(window));
            Assert.Equal(setup with { Game = title, Data = "Data", Slave = Path.GetFileName(title) }, CopperScreenWhdLoadSetup.Load(_root));
        }
        finally
        {
            var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            window.Closed += (_, _) => closed.TrySetResult();
            window.Close();
            await closed.Task.WaitAsync(TimeSpan.FromSeconds(30));
        }
    });

    [WhdLoadHighwayReplayFact]
    public Task DesktopLaunchesHighwayWithFullAndF9RestoresShell() => UiAsync(async () =>
    {
        const BindingFlags Fields = BindingFlags.Instance | BindingFlags.NonPublic;
        var game = Environment.GetEnvironmentVariable("COPPERSCREEN_WHDLOAD_TEST_GAME")!;
        new CopperScreenWhdLoadSetup("", Environment.GetEnvironmentVariable("COPPERSCREEN_WHDLOAD_TEST_WORKBENCH")!,
            Environment.GetEnvironmentVariable("COPPERSCREEN_WHDLOAD_TEST_LOADER")!, "").Save(_root);
        var window = new MainWindow([game], new CopperScreenRecentSession(_root));
        window.Show();
        try
        {
            await Until(() => window.OwnedWindows.Any(w => w.Title == "Open WHDLoad game"));
            var dialog = window.OwnedWindows.Single(w => w.Title == "Open WHDLoad game");
            Assert.False(dialog.GetLogicalDescendants().OfType<CheckBox>().Single(b => b.Content is "Use an original Kickstart ROM").IsChecked);
            Click(dialog.GetLogicalDescendants().OfType<Button>().Single(b => b.Content is "Launch game"));
            var field = typeof(MainWindow).GetField("_runtime", Fields)!;
            await Until(() => field.GetValue(window) != null || typeof(MainWindow).GetField("_settingsStartupError", Fields)!.GetValue(window) != null);
            Assert.Null(typeof(MainWindow).GetField("_settingsStartupError", Fields)!.GetValue(window));
            var runtime = Assert.IsType<CopperScreenRuntime>(field.GetValue(window));
            var session = Assert.IsType<CopperScreenLightweightSession>(typeof(CopperScreenRuntime).GetField("_emulator", Fields)!.GetValue(runtime));
            var machine = session.Machine;
            Assert.Equal("Amiga 1200 · 68040 · CopperStart Full", session.ProfileName);
            Assert.Equal(Copper68k.M68kCpuModel.M68040, machine.CpuModel);
            Assert.Equal(128 * 1024 * 1024, machine.FastRam.Length);
            var active = Assert.IsType<CopperScreenSettingsDraft>(typeof(MainWindow).GetField("_committedSettings", Fields)!.GetValue(window));
            Assert.Equal(AmigaHardfileMountMode.RigidDiskBlock, Assert.Single(active.HardDrives).Mode);
            Assert.Empty(active.HostDirectories);

            uint Read(uint address)
            {
                if (address < machine.ChipRam.Length - 4) return BinaryPrimitives.ReadUInt32BigEndian(machine.ChipRam.Span[(int)address..]);
                if (machine.FastRamBase is { } start && address >= start && address - start < machine.FastRam.Length - 4)
                    return BinaryPrimitives.ReadUInt32BigEndian(machine.FastRam.Span[(int)(address - start)..]);
                return 0;
            }
            async Task WaitForGuest(Func<bool> ready)
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(4));
                while (!ready())
                {
                    Assert.Null(runtime.CurrentState.FaultMessage);
                    await Task.Delay(50, timeout.Token);
                }
            }
            await WaitForGuest(() => machine.CompletedFrames >= 1750);
            Capture(window, "highway1930-copperscreen-splash");
            await WaitForGuest(() => machine.CompletedFrames >= 4800 && Read(0x880) == 0 && machine.Cpu.ProgramCounter is > 0x30000 and < 0x50000);
            Capture(window, "highway1930-copperscreen-running");
            window.KeyPress(Key.F9, RawInputModifiers.None, PhysicalKey.F9, null);
            var press = machine.CompletedFrames;
            await WaitForGuest(() => machine.CompletedFrames >= press + 6);
            window.KeyRelease(Key.F9, RawInputModifiers.None, PhysicalKey.F9, null);
            await WaitForGuest(() => Read(0x880) is > 0 and var control && Read(control + 52) == 1);
            var cli = Read(Read(Read(0x880) + 16) + 172) << 2;
            Assert.NotEqual(0u, cli);
            Assert.Equal(0u, Read(cli + 12));
            Assert.Equal(0u, Read(cli + 60));
            var shellRestored = machine.CompletedFrames;
            await WaitForGuest(() => machine.CompletedFrames >= shellRestored + 120);
            Capture(window, "highway1930-copperscreen-shell");
        }
        finally
        {
            var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            window.Closed += (_, _) => closed.TrySetResult();
            window.Close();
            await closed.Task.WaitAsync(TimeSpan.FromSeconds(30));
        }
    });

    [Fact]
    public Task OpeningAnLhaAtStartupGoesToTheWhdLoadLauncher() => UiAsync(async () =>
    {
        var title = Path.Combine(_root, "Game.lha");
        var window = new MainWindow([title], new CopperScreenRecentSession(_root));
        window.Show();
        try
        {
            await Until(() => window.OwnedWindows.Any(w => w.Title == "Open WHDLoad game"));
            var dialog = window.OwnedWindows.Single(w => w.Title == "Open WHDLoad game");
            Assert.Equal(title, SettingsNamed<TextBox>(dialog, "Game file").Text);
            Click(dialog.GetLogicalDescendants().OfType<Button>().Single(b => b.Content is "Cancel"));
            Assert.Empty(MenuDraft(window).HostDirectories);
        }
        finally { window.Close(); }
    });
}
