using System.Buffers.Binary;
using System.Text;
using CopperScreen;

namespace CopperScreen.Tests;

public sealed class WhdLoadSaveFactAttribute : FactAttribute
{
    public WhdLoadSaveFactAttribute(bool full)
    {
        if (full && !CopperScreenWhdLoadFirmware.IsAvailable(AppContext.BaseDirectory))
            Skip = "Stage the qualified CopperStart Full WHDLoad bundle.";
        if (!full && !File.Exists(Environment.GetEnvironmentVariable("COPPERSCREEN_WHDLOAD_TEST_ROM")))
            Skip = "Supply an A1200 Kickstart ROM in COPPERSCREEN_WHDLOAD_TEST_ROM.";
        foreach (var name in new[] { "COPPERSCREEN_WHDLOAD_TEST_WORKBENCH", "COPPERSCREEN_WHDLOAD_TEST_LOADER" })
            if (!File.Exists(Environment.GetEnvironmentVariable(name))) Skip ??= "Supply " + name + ".";
    }
}

public sealed class WhdLoadGuestSaveTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("CopperWhdSave-");

    public void Dispose() => _root.Delete(recursive: true);

    [WhdLoadSaveFact(full: false)]
    public Task NativeKickstartRestoresTheGuestFileInAPrivateSaveDrawer() => CheckProgress(full: false);

    [WhdLoadSaveFact(full: true)]
    public Task FullRestoresTheGuestFileWithoutExportingTheOldBranch() => CheckProgress(full: true);

    [WhdLoadSaveFact(full: false)]
    public Task NativeKickstartLongplayUsesPrivateHdfAndSaveDrawer() => CheckLongplay(full: false);

    [WhdLoadSaveFact(full: true)]
    public Task CopperStartLongplayUsesAnIndependentGeneratedBootDisk() => CheckLongplay(full: true);

    private async Task CheckLongplay(bool full)
    {
        var setup = new CopperScreenWhdLoadSetup(
            Environment.GetEnvironmentVariable("COPPERSCREEN_WHDLOAD_TEST_ROM") ?? "",
            Environment.GetEnvironmentVariable("COPPERSCREEN_WHDLOAD_TEST_WORKBENCH")!,
            Environment.GetEnvironmentVariable("COPPERSCREEN_WHDLOAD_TEST_LOADER")!, "",
            UseOriginalKickstart: !full);
        var game = Path.Combine(_root.FullName, "Longplay.lha");
        var checkpointPath = Path.Combine(_root.FullName, "branch.game-longplay");
        var media = checkpointPath + ".media";
        WhdLoadLaunchTests.WriteLha(game, ("Game/A.slave", ProgressSlave()), ("Game/Data/Seed", [2]));
        async Task<CopperScreenSettingsDraft> Prepare(CopperScreenWhdLoadLaunch launch)
            => await launch.PrepareAsync(new(), setup, launch.Slaves.Single(), "Data", _root.FullName);

        string progress;
        using (var launch = await CopperScreenWhdLoadLaunch.OpenAsync(game))
        {
            var draft = await Prepare(launch);
            var hardfile = Assert.Single(draft.HardDrives);
            progress = Path.Combine(_root.FullName, "WHDLoad", "Saves",
                Path.GetFileName(hardfile.StateBaseDirectory!), "Game", "Progress");
            using var live = new CopperScreenLightweightSession(draft.ToStartupOptions(AppContext.BaseDirectory));
            WaitFor(live, "WAIT", 6000);
            long start = live.Machine.CompletedFrames;
            string? before = File.Exists(progress) ? File.ReadAllText(progress) : null;
            using (var fork = live.CreateGameLongplay("Save the current level", null, LongplayLimits.Default,
                privateMedia: media))
            {
                fork.GuideStart = 0;
                Assert.Equal("WAIT", Probe(fork).Tag[..4]);
                fork.Apply(new("joystick", "fire", 120));
                var afterFire = Probe(fork);
                fork.Apply(new("wait", "", 480));
                var afterWait = Probe(fork);
                Assert.True(afterWait.Tag == "DONEL003", $"After fire: {afterFire}; after wait: {afterWait}");
                fork.Save(checkpointPath, replace: false);
                Assert.NotNull(fork.Export(_root.FullName, CancellationToken.None).Guide);
            }
            Assert.Equal(start, live.Machine.CompletedFrames);
            Assert.False(File.Exists(hardfile.Path + ".copper-delta"));
            Assert.Equal(before, File.Exists(progress) ? File.ReadAllText(progress) : null);
        }
        Assert.Equal("L002", File.ReadAllText(progress));
        using (var launch = await CopperScreenWhdLoadLaunch.OpenAsync(game))
        {
            var draft = await Prepare(launch);
            using var fresh = new CopperScreenLightweightSession(draft.ToStartupOptions(AppContext.BaseDirectory));
            var saved = GameLongplayCheckpoint.Read(checkpointPath);
            using var fork = fresh.CreateGameLongplay(saved.Journal.Goal, null, LongplayLimits.Default, saved,
                privateMedia: media);
            fork.RestoreJournal(saved.Journal.Steps, CancellationToken.None);
            Assert.Equal(602, fork.Fields);
            Assert.Equal("DONEL003", Probe(fork).Tag);
            Assert.NotNull(fork.Export(_root.FullName, CancellationToken.None).Guide);
        }
        Assert.Equal("L002", File.ReadAllText(progress));
    }

    private static (string Tag, string Hex, uint Pc) Probe(CopperScreenGameLongplay run)
    {
        var field = typeof(CopperScreenGameLongplay).GetField("_machine",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        var machine = Assert.IsType<CopperMod.Amiga.Lightweight.LightweightA500Machine>(field!.GetValue(run));
        var bytes = machine.ChipRam.Span.Slice(0x6000, 8);
        return (Encoding.ASCII.GetString(bytes), Convert.ToHexString(bytes), machine.Cpu.ProgramCounter);
    }

    private async Task CheckProgress(bool full)
    {
        var setup = new CopperScreenWhdLoadSetup(
            Environment.GetEnvironmentVariable("COPPERSCREEN_WHDLOAD_TEST_ROM") ?? "",
            Environment.GetEnvironmentVariable("COPPERSCREEN_WHDLOAD_TEST_WORKBENCH")!,
            Environment.GetEnvironmentVariable("COPPERSCREEN_WHDLOAD_TEST_LOADER")!, "",
            UseOriginalKickstart: !full);
        var game = Path.Combine(_root.FullName, "Progress.lha");
        var slot = Path.Combine(_root.FullName, "two.slot");
        var recovery = Path.Combine(_root.FullName, "recovery.slot");
        WhdLoadLaunchTests.WriteLha(game, ("Game/A.slave", ProgressSlave()), ("Game/B.slave", ProgressSlave()),
            ("Game/Data/Seed", [2]));
        async Task<CopperScreenSettingsDraft> Prepare(CopperScreenWhdLoadLaunch launch)
        {
            Assert.Equal(2, launch.Slaves.Count);
            var slave = launch.Slaves.Single(path => Path.GetFileName(path) == "B.slave");
            return await launch.PrepareAsync(new(), setup, slave, "Data", _root.FullName);
        }

        string path;
        string key;
        using (var launch = await CopperScreenWhdLoadLaunch.OpenAsync(game))
        {
            var draft = await Prepare(launch);
            path = Path.Combine(_root.FullName, "WHDLoad", "Saves",
                Path.GetFileName(Assert.Single(draft.HardDrives).StateBaseDirectory!), "Game", "Progress");
            using var live = new CopperScreenLightweightSession(draft.ToStartupOptions(AppContext.BaseDirectory));
            key = live.StateKey;
            WaitFor(live, "WAIT", 6000);
            live.SaveSlot(slot);
            ReadProgress(live, "L002");
            WriteProgress(live, "L003", alternate: false);
        }
        Assert.Equal("L003", File.ReadAllText(path));
        using (var launch = await CopperScreenWhdLoadLaunch.OpenAsync(game))
        {
            var draft = await Prepare(launch);
            using var older = new CopperScreenLightweightSession(draft.ToStartupOptions(AppContext.BaseDirectory));
            Assert.Equal(key, older.StateKey);
            older.LoadSlot(slot, recovery);
            ReadProgress(older, "L002");
            WriteProgress(older, "L004", alternate: true);
        }
        Assert.Equal("L003", File.ReadAllText(path));
        using (var launch = await CopperScreenWhdLoadLaunch.OpenAsync(game))
        {
            var draft = await Prepare(launch);
            using var fresh = new CopperScreenLightweightSession(draft.ToStartupOptions(AppContext.BaseDirectory));
            WaitFor(fresh, "WAIT", 6000);
            ReadProgress(fresh, "L003");
        }
        Assert.Equal("L003", File.ReadAllText(path));
    }

    private static void ReadProgress(CopperScreenLightweightSession session, string expected)
    {
        session.SetJoystickPort(1, false, false, false, false, true, false);
        WaitFor(session, "READ", 600);
        Assert.Equal(expected, Text(session, 0x6004));
    }

    private static void WriteProgress(CopperScreenLightweightSession session, string expected, bool alternate)
    {
        session.SetMouseButtons(alternate, false);
        session.SetJoystickPort(1, false, false, false, false, false, false);
        WaitFor(session, "DONE", 600);
        Assert.Equal(expected, Text(session, 0x6004));
        session.SetMouseButtons(false, false);
    }

    private static string Text(CopperScreenLightweightSession session, int start)
        => Encoding.ASCII.GetString(session.Machine.ChipRam.Span.Slice(start, 4));

    private static void WaitFor(CopperScreenLightweightSession session, string tag, int limit)
    {
        var machine = session.Machine;
        var marker = Encoding.ASCII.GetBytes(tag);
        for (var n = 0; n < limit; n++)
        {
            session.RenderNextFrame(session.Framebuffer);
            var value = machine.ChipRam.Span.Slice(0x6000, 4);
            if (value.SequenceEqual(marker)) return;
            if (value.SequenceEqual("FAIL"u8)) break;
        }
        Assert.Fail($"Waiting for {tag} at field {machine.CompletedFrames}, PC " +
            $"{machine.Cpu.ProgramCounter:X8}, D0 {machine.Cpu.D[0]:X8}, D1 {machine.Cpu.D[1]:X8}, " +
            $"mailbox {Convert.ToHexString(machine.ChipRam.Span.Slice(0x6000, 12))}.");
    }

    // Original, position-independent WHDLoad slave. HUNK_CODE, v17 header
    // and resload calls follow whdload.i in the WHDLoad 20.1 development kit.
    // The guest uses no test hooks. CIA fire gates the read and its release
    // writes the next level. Holding the mouse button selects the other save.
    private static byte[] ProgressSlave()
    {
        var code = new byte[512];
        var pos = 0;
        void Words(params ushort[] words)
        {
            foreach (var word in words)
            {
                BinaryPrimitives.WriteUInt16BigEndian(code.AsSpan(pos), word);
                pos += 2;
            }
        }
        void Tag(ushort hi, ushort lo) => Words(0x21fc, hi, lo, 0x6000); // MOVE.L #tag,$6000
        void FileName() => Words(0x41fa, unchecked((ushort)(0x70 - pos - 2))); // LEA Progress(PC),A0
        void Call(ushort function, ushort address)
        {
            FileName();
            Words(0x43f8, address, 0x4eae, function); // LEA address.W,A1 / JSR function(A6)
            Words(0x4a80, 0x660a);                   // TST.L D0 / BNE success
            Tag(0x4641, 0x494c);                    // FAIL
            Words(0x60fe);
        }
        void Save()
        {
            Words(0x7004);                      // MOVEQ #4,D0
            Call(12, 0x6008);                   // resload_SaveFile
        }
        void Load()
        {
            Words(0x42b8, 0x6004);
            Call(8, 0x6004);                    // resload_LoadFile
        }
        Words(0x70ff, 0x4e75);
        "WHDLOADS"u8.CopyTo(code.AsSpan(4));
        pos = 12;
        Words(17, 0, 8, 0, 0, 0, 0x80, 0, 0, 0x0058, 0, 0, 0x38, 0x48, 0x50, 0, 0, 0, 0, 0);
        "Progress"u8.CopyTo(code.AsSpan(0x38));
        "2026"u8.CopyTo(code.AsSpan(0x48));
        "CopperScreen save probe"u8.CopyTo(code.AsSpan(0x50));
        "Progress"u8.CopyTo(code.AsSpan(0x70));

        pos = 0x80;
        Words(0x2c48);                          // MOVEA.L A0,A6
        FileName();
        Words(0x4eae, 36, 0x4a80, 0x6600);     // resload_GetFileSize / TST.L D0 / BNE existing
        var skip = pos;
        Words(0, 0x21fc, 0x4c30, 0x3032, 0x6008); // MOVE.L #'L002',$6008
        Save();
        BinaryPrimitives.WriteUInt16BigEndian(code.AsSpan(skip), (ushort)(pos - skip));
        Tag(0x5741, 0x4954);                    // WAIT
        Words(0x0839, 7, 0x00bf, 0xe001, 0x66f6); // wait until joystick fire
        Load();
        Tag(0x5245, 0x4144);                    // READ
        Words(0x0839, 7, 0x00bf, 0xe001, 0x67f6); // wait until released
        Words(0x2038, 0x6004, 0x5280);             // MOVE.L $6004,D0 / ADDQ.L #1,D0
        Words(0x0839, 6, 0x00bf, 0xe001, 0x6602, 0x5280); // mouse adds one more
        Words(0x21c0, 0x6008);
        Save();
        Load();
        Tag(0x444f, 0x4e45);                    // DONE
        Words(0x60fe);

        var longs = (uint)(pos + 3) / 4;
        using var output = new MemoryStream();
        void Long(uint value)
        {
            Span<byte> data = stackalloc byte[4];
            BinaryPrimitives.WriteUInt32BigEndian(data, value);
            output.Write(data);
        }
        Long(0x3f3); Long(0); Long(1); Long(0); Long(0); Long(longs);
        Long(0x3e9); Long(longs);
        output.Write(code, 0, (int)longs * 4);
        Long(0x3f2);
        return output.ToArray();
    }
}
