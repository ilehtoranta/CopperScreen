using System.Buffers.Binary;
using System.Security.Cryptography;
using Copper68k;
using CopperScreen;

namespace CopperScreen.Tests;

public sealed class CopperStartMiniRomTests
{
    // Boot-screen receipt and state values from the pinned Mini ROM.
    private const int ScreenStateAddress = 0x740 + 12;
    private const uint Splash = 6, WaitingForDisk = 1;

    [Fact]
    public void HistoricalMiniSwitchSelectsTheBundledRom()
    {
        var options = CopperScreenStartupOptions.Parse(["--minimal-disk-boot"], AppContext.BaseDirectory);
        Assert.Null(options.Error);
        Assert.Equal(CopperScreenKickstartSource.MinimalDiskBoot, options.Profile.KickstartSource);
        Assert.Equal(KickstartVersion.CopperStartMini, options.Profile.KickstartVersion);
        Assert.Null(options.KickstartRomPath);
        Assert.Equal(CopperScreenBundledMiniRom.Included ? null : CopperScreenBundledMiniRom.UnavailableMessage,
            CopperScreenLightweightSession.GetValidationError(options));
    }

    [Theory]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    [InlineData(10)]
    public void MiniOffersMachineFastRamChoices(int startChoice)
    {
        var draft = CopperScreenLaunchWorkflow.SelectStartChoice(new(), startChoice);
        Assert.Equal(startChoice, CopperScreenLaunchWorkflow.StartChoice(draft));
        Assert.True(CopperScreenMachinePresets.CanUseFastRam(draft));
        Assert.Contains(8192, CopperScreenMachinePresets.FastRamChoices(draft));
    }

    [BundledMiniTheory]
    [InlineData((int)M68kBackendKind.AccurateM68EC020)]
    [InlineData((int)M68kBackendKind.AccurateM68060)]
    public void A1200WithFastRamBootsWithThreeDisksInserted(int cpu)
    {
        var directory = Directory.CreateTempSubdirectory("copperscreen-mini-a1200-fast-");
        try
        {
            var bootDisk = Path.Combine(directory.FullName, "boot.adf");
            var dataDisk = Path.Combine(directory.FullName, "data.adf");
            File.WriteAllBytes(bootDisk, TakeoverDisk("move.l #$CAFEBABE,$200000\n"));
            File.WriteAllBytes(dataDisk, new byte[901120]);

            var draft = CopperScreenLaunchWorkflow.SelectStartChoice(new(), 8);
            CopperScreenMachinePresets.SetFastRam(draft, 2048);
            CopperScreenMachinePresets.SetCpu(draft, (M68kBackendKind)cpu);
            draft.FloppyDriveCount = 3;
            draft.DriveDiskPaths[0] = bootDisk;
            draft.DriveDiskPaths[1] = draft.DriveDiskPaths[2] = dataDisk;
            var profilePath = CopperScreenProfileStore.Save(draft, directory.FullName, directory.FullName);
            Assert.True(CopperScreenProfile.TryLoad(profilePath, directory.FullName, out var profile, out var error), error);
            var restored = CopperScreenSettingsDraft.FromProfile(profile);

            using var session = new CopperScreenLightweightSession(restored.ToStartupOptions(directory.FullName));
            RunUntil(session, 0x800, 0x12345678);
            Assert.All(Enumerable.Range(0, 3), drive => Assert.True(session.Machine.IsDriveMounted(drive)));
            Assert.Equal(0x200000u, session.Machine.FastRamBase);
            Assert.Equal(2 * 1024 * 1024, session.Machine.FastRam.Length);
            Assert.Equal(0xCAFEBABEu, BinaryPrimitives.ReadUInt32BigEndian(session.Machine.FastRam.Span));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [BundledMiniTheory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void BundledRomMatchesTheExternalSplashAndBootsAnInsertedDisk(int model)
    {
        var directory = Directory.CreateTempSubdirectory("copperscreen-mini-bundle-");
        try
        {
            var rom = CopperScreenBundledMiniRom.Read();
#if COPPERSCREEN_TRACKDISK_MINI
            const string expected = "066598DCAC2409C69552ED7E580DBAF68B1763A0108DAEC87E8249D39BDAC23B";
#else
            const string expected = "2DC9C8C37D4316032982420059963A07011F86B81FC812AA9B15F4851150B2D0";
#endif
            Assert.Equal(expected, Convert.ToHexString(SHA256.HashData(rom)));
            var path = Path.Combine(directory.FullName, "CopperStart-Mini.rom");
            File.WriteAllBytes(path, rom);

            var draft = CopperScreenLaunchWorkflow.SelectStartChoice(new(), 6 + model);
            var bundledOptions = draft.ToStartupOptions(AppContext.BaseDirectory);
            Assert.Null(bundledOptions.KickstartRomPath);
            draft.KickstartSource = CopperScreenKickstartSource.KickstartRom;
            draft.KickstartRomPath = path;
            draft.RomVersion = KickstartVersion.CopperStartMini;
            using var bundled = new CopperScreenLightweightSession(bundledOptions);
            using var external = new CopperScreenLightweightSession(draft.ToStartupOptions(AppContext.BaseDirectory));
            var splashFrames = RunToScreen(bundled, Splash);
            Assert.Equal(model == (int)CopperScreenMachineModel.Amiga1200 ? 1u : 0u,
                bundled.Machine.Cpu.CacheControlRegister);
            Run(external, splashFrames);
            Assert.True(bundled.Framebuffer.AsSpan().SequenceEqual(external.Framebuffer), "Splash differs from the external ROM.");
            Assert.True(bundled.Framebuffer.Distinct().Count() > 2, "The ROM splash did not render.");
            var splash = bundled.Framebuffer.ToArray();

            var promptFrames = RunToScreen(bundled, WaitingForDisk);
            Run(external, promptFrames);
            Assert.True(bundled.Framebuffer.AsSpan().SequenceEqual(external.Framebuffer), "Insert-disk screen differs from the external ROM.");
            Assert.True(bundled.Framebuffer.Distinct().Count() > 2, "The insert-disk screen did not render.");
            Assert.False(bundled.Framebuffer.AsSpan().SequenceEqual(splash), "The insert-disk screen did not replace the splash.");

            var diskPath = Path.Combine(directory.FullName, "takeover.adf");
            File.WriteAllBytes(diskPath, TakeoverDisk());
            Assert.True(bundled.InsertLoadedDisk(0, diskPath, CopperScreenDiskImageArchive.LoadDiskImage(diskPath), markChanged: true));
            RunUntil(bundled, 0x800, 0x12345678u);

            bundled.Reset();
            Assert.True(bundled.Machine.IsDriveMounted(0));
            RunToScreen(bundled, Splash);
            Assert.True(bundled.Framebuffer.Distinct().Count() > 2, "A mounted disk suppressed the splash.");
            RunUntil(bundled, 0x800, 0x12345678u);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [BundledMiniTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void A1200With68060BootsAFloppyAndBootsItAgainAfterReset(bool diskPresentAtColdStart)
    {
        var directory = Directory.CreateTempSubdirectory("copperscreen-mini-68060-");
        try
        {
            var diskPath = Path.Combine(directory.FullName, "takeover.adf");
            File.WriteAllBytes(diskPath, TakeoverDisk());
            var draft = CopperScreenLaunchWorkflow.SelectStartChoice(new(), 8);
            CopperScreenMachinePresets.SetCpu(draft, M68kBackendKind.AccurateM68060);
            if (diskPresentAtColdStart) draft.DriveDiskPaths[0] = diskPath;
            using var session = new CopperScreenLightweightSession(draft.ToStartupOptions(directory.FullName));
            Assert.Equal(M68kCpuModel.M68060, session.Machine.CpuModel);
            RunToScreen(session, Splash);
            Assert.True(session.Framebuffer.Distinct().Count() > 2, "The ROM splash did not render.");
            if (!diskPresentAtColdStart)
            {
                RunToScreen(session, WaitingForDisk);
                Assert.True(session.Framebuffer.Distinct().Count() > 2, "The insert-disk screen did not render.");
                Assert.True(session.InsertLoadedDisk(0, diskPath, CopperScreenDiskImageArchive.LoadDiskImage(diskPath), markChanged: true));
            }
            RunUntil(session, 0x800, 0x12345678u);

            // Chip RAM survives reset. Require the boot block to write a new marker.
            var cycle = session.Machine.Cycle;
            session.Machine.WriteLong(0x800, 0, ref cycle, M68kBusAccessKind.CpuDataWrite);
            Assert.Equal(0u, BinaryPrimitives.ReadUInt32BigEndian(session.Machine.ChipRam.Span[0x800..]));
            session.Reset();
            Assert.True(session.Machine.IsDriveMounted(0));
            RunToScreen(session, Splash);
            RunUntil(session, 0x800, 0x12345678u);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private static int RunToScreen(CopperScreenLightweightSession session, uint state)
    {
        var frames = RunUntil(session, ScreenStateAddress, state);
        Run(session, 2); // Allow the guest's Copper list to finish presenting a complete field.
        return frames + 2;
    }

    [ExternalCopperStartTheory]
    [InlineData(0, "Full")]
    [InlineData(1, "Full")]
    [InlineData(2, "Full")]
    [InlineData(9, "Full")]
    [InlineData(0, "Mini")]
    [InlineData(1, "Mini")]
    [InlineData(2, "Mini")]
    [InlineData(9, "Mini")]
    [InlineData(0, "Full", true)]
    [InlineData(0, "Mini", true)]
    public void ExternalCopperStartBootsTakeoverDisk(int choice, string product, bool ntsc = false)
    {
        var path = Path.Combine(Environment.GetEnvironmentVariable("COPPERSCREEN_COPPERSTART_PAIR")!, $"CopperStart-{product}.rom");
        var image = CopperScreenRomLibrary.Identify(path, File.ReadAllBytes(path));
        var machine = CopperScreenLaunchWorkflow.SelectStartChoice(new(), choice);
        if (ntsc) machine.Chipset = new(DmaChipModel.Agnus8372A, DisplayChipModel.OcsDenise, VideoStandard.Ntsc);
        var draft = CopperScreenLaunchWorkflow.SelectCopperStart(machine, image);
        Assert.Equal(machine.Chipset, draft.Chipset);
        var disk = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.adf");
        try
        {
            File.WriteAllBytes(disk, TakeoverDisk());
            draft.DriveDiskPaths[0] = disk;
            using var session = new CopperScreenLightweightSession(draft.ToStartupOptions(AppContext.BaseDirectory));
            RunUntil(session, 0x800, 0x12345678u);
        }
        finally { File.Delete(disk); }
    }

    internal static byte[] TakeoverDisk(string setup = "")
    {
        var disk = new byte[901120];
        "DOS\0"u8.CopyTo(disk);
        new CopperScreenBootAssembler(12).Assemble(setup + "move.l #$12345678,$800\nloop:\nbra loop").CopyTo(disk, 12);
        uint sum = 0;
        for (var i = 0; i < 1024; i += 4)
        {
            var next = unchecked(sum + BinaryPrimitives.ReadUInt32BigEndian(disk.AsSpan(i, 4)));
            sum = next < sum ? next + 1 : next;
        }
        BinaryPrimitives.WriteUInt32BigEndian(disk.AsSpan(4), ~sum);
        return disk;
    }

    private static int RunUntil(CopperScreenLightweightSession session, int address, uint value)
    {
        const int frameLimit = 300;
        for (var frame = 0; frame < frameLimit; frame++)
        {
            if (BinaryPrimitives.ReadUInt32BigEndian(session.Machine.ChipRam.Span[address..]) == value) return frame;
            Run(session, 1);
        }
        throw new InvalidOperationException($"CopperStart did not reach {value:X8} at ${address:X} within {frameLimit} fields. PC={session.Machine.Cpu.ProgramCounter:X8}");
    }

    private static void Run(CopperScreenLightweightSession session, int frameCount)
    {
        for (var frame = 0; frame < frameCount; frame++) session.RenderNextFrame(session.Framebuffer);
        Assert.Null(session.FaultMessage);
    }

    [Theory]
    [InlineData((int)CopperScreenMachineModel.Amiga500, 512)]
    [InlineData((int)CopperScreenMachineModel.Amiga500Ecs, 1024)]
    [InlineData((int)CopperScreenMachineModel.Amiga1200, 2048)]
    public void ExternalRomSelectionSurvivesSaveAndReset(int model, int chipKiB)
    {
        var directory = Directory.CreateTempSubdirectory("copperscreen-mini-");
        try
        {
            var rom = new byte[524288];
            BinaryPrimitives.WriteUInt32BigEndian(rom, 0x8000);
            BinaryPrimitives.WriteUInt32BigEndian(rom.AsSpan(4), 0xF80010);
            "CSMI\0\u0001\0\0"u8.CopyTo(rom.AsSpan(8));
            BinaryPrimitives.WriteUInt16BigEndian(rom.AsSpan(16), 0x60FE);
            var path = Path.Combine(directory.FullName, "CopperStart-Mini.rom");
            File.WriteAllBytes(path, rom);

            var draft = CopperScreenMachinePresets.Apply(new CopperScreenSettingsDraft(), (CopperScreenMachineModel)model);
            draft.KickstartRomPath = path;
            draft.RomVersion = CopperScreenKickstartRomArchive.IdentifyNativeVersion(rom);
            Assert.Equal(KickstartVersion.CopperStartMini, draft.RomVersion);
            var saved = CopperScreenProfileStore.Save(draft, directory.FullName, directory.FullName);
            Assert.True(CopperScreenProfile.TryLoad(saved, directory.FullName, out var profile, out var error), error);
            var restored = CopperScreenSettingsDraft.FromProfile(profile);
            Assert.Equal(KickstartVersion.CopperStartMini, restored.RomVersion);
            Assert.Equal(CopperScreenKickstartSource.KickstartRom, restored.KickstartSource);

            using var session = new CopperScreenLightweightSession(restored.ToStartupOptions(directory.FullName));
            Assert.Equal(chipKiB * 1024, session.Machine.ChipRam.Length);
            session.RenderNextFrame(session.Framebuffer);
            Assert.Null(session.FaultMessage);
            session.Reset();
            Assert.Equal(0xF80010u, session.Machine.Cpu.ProgramCounter);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }
}

public sealed class BundledMiniTheoryAttribute : TheoryAttribute
{
    public BundledMiniTheoryAttribute()
    {
        if (!CopperScreenBundledMiniRom.Included)
            Skip = "Stage the qualified CopperStart Mini ROM to exercise the bundled boot path.";
    }
}

public sealed class ExternalCopperStartTheoryAttribute : TheoryAttribute
{
    public ExternalCopperStartTheoryAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("COPPERSCREEN_COPPERSTART_PAIR")))
            Skip = "Set COPPERSCREEN_COPPERSTART_PAIR to a directory containing Mini and Full ROMs.";
    }
}
