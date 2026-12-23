using CopperScreen;

namespace CopperScreen.Tests;

public sealed class MachinePresetTests
{
    [Fact]
    public void FreshStartupDefaultsToAmiga500()
    {
        var draft = CopperScreenSettingsDraft.FromStartupOptions(CopperScreenStartupOptions.Parse([], AppContext.BaseDirectory));
        Assert.Equal(CopperScreenMachineModel.Amiga500, CopperScreenMachinePresets.Identify(draft));
        Assert.Equal(512, draft.ChipRamKb);
        Assert.Equal(M68kBackendKind.AccurateM68000, draft.CpuBackend);
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("--hdf-rdb", true)]
    [InlineData("--hdf-rdb-writable", false)]
    public void A600CommandLinePresetKeepsTheNativeBoardAndExplicitIdeAccess(string? diskOption, bool readOnly)
    {
        var rom = Path.Combine(AppContext.BaseDirectory, "amiga-os-205.rom");
        var image = Path.Combine(AppContext.BaseDirectory, "master.hdf");
        string[] command = ["--profile", "a600-ecs-pal", "--kickstart", rom];
        if (diskOption != null) command = [.. command, diskOption, image];
        var options = CopperScreenStartupOptions.Parse(command, AppContext.BaseDirectory);
        Assert.Null(options.Error);
        var draft = CopperScreenSettingsDraft.FromStartupOptions(options);
        Assert.Equal(CopperScreenMachineModel.Amiga600, CopperScreenMachinePresets.Identify(draft));
        var preset = CopperScreenMachinePresets.Apply(new(), CopperScreenMachineModel.Amiga600);
        Assert.Equal(preset.Chipset, draft.Chipset);
        Assert.Equal(KickstartVersion.Kickstart20, draft.RomVersion);
        Assert.Equal(CopperScreenKickstartSource.KickstartRom, draft.KickstartSource);
        Assert.Equal(rom, draft.KickstartRomPath);
        Assert.Equal(M68kBackendKind.AccurateM68000, draft.CpuBackend);
        Assert.Equal(1024, draft.ChipRamKb);
        Assert.Equal(0, draft.PseudoFastRamKb);
        Assert.False(draft.RtcEnabled);
        if (diskOption == null)
        {
            Assert.Empty(draft.HardDrives);
            return;
        }

        var master = Assert.Single(draft.HardDrives);
        Assert.Equal(0, master.Unit);
        Assert.Equal(image, master.Path);
        Assert.Equal(readOnly, master.ReadOnly);
        Assert.Equal(0, master.CreateSizeBytes);
        Assert.Equal(AmigaHardfileMountMode.RigidDiskBlock, master.Mode);
    }

    [Fact]
    public void NewA1200SetupsRecommendKickstart31AndRetainASelectedNativeRom()
    {
        var fresh = CopperScreenMachinePresets.Apply(new(), CopperScreenMachineModel.Amiga1200);
        Assert.Equal(KickstartVersion.Kickstart31, fresh.RomVersion);
        Assert.Equal(KickstartVersion.Kickstart31, CopperScreenLaunchWorkflow.SelectStartChoice(new(), 2).RomVersion);
        Assert.Contains("Kickstart 3.1", CopperScreenLaunchWorkflow.RomGuidance(fresh));
        foreach (var name in new[] { "a1200-aga-pal", "a1200-aga-ntsc" })
        {
            var path = Path.Combine(AppContext.BaseDirectory, "Presets", name + ".json");
            Assert.True(CopperScreenProfile.TryLoad(path, AppContext.BaseDirectory, out var profile, out var error), error);
            Assert.Equal(KickstartVersion.Kickstart31, profile.KickstartVersion);
        }
        var selected = new CopperScreenSettingsDraft { KickstartRomPath = "selected.rom", RomVersion = KickstartVersion.Kickstart20 };
        var carried = CopperScreenMachinePresets.Apply(selected, CopperScreenMachineModel.Amiga1200);
        Assert.Equal("selected.rom", carried.KickstartRomPath);
        Assert.Equal(KickstartVersion.Kickstart20, carried.RomVersion);
    }

    [Theory]
    [InlineData(0, 512)]
    [InlineData(1, 1024)]
    [InlineData(2, 2048)]
    [InlineData(3, 1024)]
    public void EveryPresetSurvivesProfileRoundTripAndPassesSessionValidation(int value, int chipRam)
    {
        var model = (CopperScreenMachineModel)value;
        var draft = CopperScreenMachinePresets.Apply(new(), model);
        var restored = CopperScreenSettingsDraft.FromProfile(draft.ToProfile());
        Assert.Equal(model, CopperScreenMachinePresets.Identify(restored));
        Assert.Equal(chipRam, restored.ChipRamKb);
        Assert.Null(CopperScreenAvailability.GetUnavailableReason(restored, AppContext.BaseDirectory));
    }

    [Fact]
    public void ChangingModelsPreservesMediaAndHostSettingsWithoutMutatingCommittedMachine()
    {
        var original = new CopperScreenSettingsDraft { KickstartRomPath = "my.rom", FloppyDriveCount = 4, RealFastRamKb = 4096 };
        original.Input = original.Input.WithPortAssignment(2, "none");
        original.DriveDiskPaths[3] = "four.adf";
        original.DriveWriteProtected[3] = false;
        var changed = CopperScreenMachinePresets.Apply(original, CopperScreenMachineModel.Amiga1200);
        Assert.Equal("my.rom", changed.KickstartRomPath);
        Assert.Equal(4, changed.FloppyDriveCount);
        Assert.Equal("four.adf", changed.DriveDiskPaths[3]);
        Assert.False(changed.DriveWriteProtected[3]);
        Assert.Equal(original.Input, changed.Input);
        Assert.True(changed.NeedsRestartComparedWith(original));
        Assert.Equal(4096, original.RealFastRamKb);
        Assert.Equal(512, original.ChipRamKb);
        Assert.Equal(0, changed.RealFastRamKb);
        Assert.Equal(KickstartVersion.Kickstart13, changed.RomVersion);
    }

    [Fact]
    public void SwitchingBackFromA1200RestoresSupportedA500CpuAndRomRequirements()
    {
        var aga = CopperScreenMachinePresets.Apply(new(), CopperScreenMachineModel.Amiga1200);
        var a500 = CopperScreenMachinePresets.Apply(aga, CopperScreenMachineModel.Amiga500);
        Assert.Equal(M68kBackendKind.AccurateM68000, a500.CpuBackend);
        Assert.Equal(KickstartVersion.Kickstart13, a500.RomVersion);
        Assert.Equal(CopperScreenKickstartSource.KickstartRom, a500.KickstartSource);
        Assert.Null(CopperScreenAvailability.GetUnavailableReason(a500, AppContext.BaseDirectory));
    }

    [Fact]
    public void OptionalMemoryEligibilityTracksHardwareAndBootMethod()
    {
        var draft = new CopperScreenSettingsDraft { PseudoFastRamKb = 0, RealFastRamKb = 2048, RtcEnabled = true };
        Assert.True(CopperScreenMachinePresets.CanUseSlowRam(draft));
        Assert.True(CopperScreenMachinePresets.CanUseFastRam(draft));
        Assert.Equal(CopperScreenBundledMiniRom.Included, CopperScreenMachinePresets.CanUseMinimalBoot(draft));
        Assert.Null(CopperScreenAvailability.GetUnavailableReason(draft, AppContext.BaseDirectory));
        draft.RealFastRamKb = 0;
        Assert.Equal(CopperScreenBundledMiniRom.Included, CopperScreenMachinePresets.CanUseMinimalBoot(draft));
        draft.KickstartSource = CopperScreenKickstartSource.MinimalDiskBoot;
        Assert.True(CopperScreenMachinePresets.CanUseFastRam(draft));
        var ecs = CopperScreenMachinePresets.Apply(draft, CopperScreenMachineModel.Amiga500Ecs);
        Assert.False(CopperScreenMachinePresets.CanUseSlowRam(ecs));
        Assert.True(CopperScreenMachinePresets.CanUseFastRam(ecs));
        Assert.Equal(CopperScreenKickstartSource.MinimalDiskBoot, ecs.KickstartSource);
        Assert.Equal(CopperScreenBundledMiniRom.Included, CopperScreenMachinePresets.CanUseMinimalBoot(ecs));
        var aga = CopperScreenMachinePresets.Apply(ecs, CopperScreenMachineModel.Amiga1200);
        Assert.False(CopperScreenMachinePresets.CanUseSlowRam(aga));
        Assert.True(CopperScreenMachinePresets.CanUseFastRam(aga));
        Assert.Contains(8192, CopperScreenMachinePresets.FastRamChoices(aga));
        Assert.Equal(CopperScreenKickstartSource.MinimalDiskBoot, aga.KickstartSource);
        Assert.Equal(CopperScreenBundledMiniRom.Included, CopperScreenMachinePresets.CanUseMinimalBoot(aga));
    }
}
