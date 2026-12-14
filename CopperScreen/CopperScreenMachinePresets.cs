namespace CopperScreen;

internal enum CopperScreenMachineModel { Amiga500, Amiga500Ecs, Amiga1200, Amiga600 }

// Desktop presets only; the session validator remains the hardware authority.
internal static class CopperScreenMachinePresets
{
    public const string Cpu68060Requirement = "The 68060 option requires a PAL Amiga 1200 with CopperStart Mini or an original Kickstart 3.1 ROM.";
    public const int MiniFastRamKiB = 2048;

    public static KickstartVersion RecommendedKickstartVersion(CopperScreenMachineModel model) => model switch
    {
        CopperScreenMachineModel.Amiga500 => KickstartVersion.Kickstart13,
        CopperScreenMachineModel.Amiga500Ecs or CopperScreenMachineModel.Amiga600 => KickstartVersion.Kickstart20,
        CopperScreenMachineModel.Amiga1200 => KickstartVersion.Kickstart31,
        _ => throw new ArgumentOutOfRangeException(nameof(model))
    };

    public static string Label(CopperScreenMachineModel model) => model switch
    {
        CopperScreenMachineModel.Amiga500 => "Amiga 500",
        CopperScreenMachineModel.Amiga500Ecs => "Amiga 500+",
        CopperScreenMachineModel.Amiga600 => "Amiga 600 / 600HD",
        CopperScreenMachineModel.Amiga1200 => "Amiga 1200",
        _ => throw new ArgumentOutOfRangeException(nameof(model))
    };

    public static CopperScreenMachineModel Identify(CopperScreenSettingsDraft draft)
        => draft.Chipset.A600 ? CopperScreenMachineModel.Amiga600
            : draft.Chipset.DisplayChip == DisplayChipModel.AgaLisa || draft.Chipset.DmaChip == DmaChipModel.AgaAlice
            ? CopperScreenMachineModel.Amiga1200
            : draft.Chipset.DisplayChip == DisplayChipModel.EcsDenise || draft.Chipset.DmaChip == DmaChipModel.Agnus8375Pal2M
                ? CopperScreenMachineModel.Amiga500Ecs : CopperScreenMachineModel.Amiga500;

    public static CopperScreenSettingsDraft Apply(CopperScreenSettingsDraft current, CopperScreenMachineModel model)
    {
        var draft = current.Clone();
        draft.DisplayName = Label(model) + " PAL";
        draft.Engine = CopperScreenEngine.Lightweight;
        draft.Chipset = model switch
        {
            CopperScreenMachineModel.Amiga500 => AmigaChipset.OcsPal,
            CopperScreenMachineModel.Amiga500Ecs => new(DmaChipModel.Agnus8375Pal2M, DisplayChipModel.EcsDenise, VideoStandard.Pal),
            CopperScreenMachineModel.Amiga600 => new(DmaChipModel.Agnus8375Pal2M, DisplayChipModel.EcsDenise, VideoStandard.Pal) { A600 = true },
            CopperScreenMachineModel.Amiga1200 => new(DmaChipModel.AgaAlice, DisplayChipModel.AgaLisa, VideoStandard.Pal),
            _ => throw new ArgumentOutOfRangeException(nameof(model))
        };
        draft.ChipRamKb = model == CopperScreenMachineModel.Amiga500 ? 512 : model is CopperScreenMachineModel.Amiga500Ecs or CopperScreenMachineModel.Amiga600 ? 1024 : 2048;
        draft.PseudoFastRamKb = model == CopperScreenMachineModel.Amiga500 ? 512 : 0;
        draft.PseudoFastBase = "$C00000";
        draft.RealFastRamKb = 0;
        draft.RealFastBase = "$200000";
        draft.RtgVramMb = 0;
        draft.RtcEnabled = model == CopperScreenMachineModel.Amiga500Ecs;
        draft.CpuBackend = model == CopperScreenMachineModel.Amiga1200 ? M68kBackendKind.AccurateM68EC020 : M68kBackendKind.AccurateM68000;
        draft.CpuFastestPossible = false;
        var hasSelectedNativeRom = current.KickstartSource is (CopperScreenKickstartSource.KickstartRom or CopperScreenKickstartSource.Kickstart13Rom or CopperScreenKickstartSource.Kickstart31Rom) &&
            !string.IsNullOrWhiteSpace(current.KickstartRomPath);
        draft.RomVersion = hasSelectedNativeRom ? current.RomVersion : RecommendedKickstartVersion(model);
        draft.KickstartSource = current.KickstartSource == CopperScreenKickstartSource.CopperStart ? CopperScreenKickstartSource.CopperStart
            : current.KickstartSource == CopperScreenKickstartSource.MinimalDiskBoot && draft.HardDrives.Count == 0 && draft.HostDirectories.Count == 0
                ? CopperScreenKickstartSource.MinimalDiskBoot
                : CopperScreenKickstartSource.KickstartRom;
        if (draft.Chipset.A600 && current.KickstartSource != CopperScreenKickstartSource.CopperStart)
        {
            draft.KickstartSource = CopperScreenKickstartSource.KickstartRom;
            if (!hasSelectedNativeRom || current.RomVersion == KickstartVersion.Kickstart13)
            {
                draft.RomVersion = KickstartVersion.Kickstart20;
                draft.KickstartRomPath = null;
            }
        }
        draft.MarkRequiresRestart();
        return draft;
    }

    public static bool CanUseSlowRam(CopperScreenSettingsDraft draft)
        => CanUseSlowRam(draft.Chipset.DmaChip, draft.ChipRamKb);

    public static bool CanUseSlowRam(DmaChipModel model, int chipRamKiB) => model switch
    {
        DmaChipModel.OcsAgnus => chipRamKiB == 512,
        DmaChipModel.Agnus8372A => chipRamKiB is 512 or 1024,
        _ => false
    };

    public static bool CanUseFastRam(CopperScreenSettingsDraft draft) => draft.KickstartSource switch
    {
        _ when draft.ExternalFull => false,
        _ when draft.ExternalMini || draft.KickstartSource == CopperScreenKickstartSource.MinimalDiskBoot => draft.Chipset == new AmigaChipset(DmaChipModel.AgaAlice, DisplayChipModel.AgaLisa, VideoStandard.Pal),
        CopperScreenKickstartSource.CopperStart => false,
        _ => true
    };

    public static string[] CpuChoices(CopperScreenSettingsDraft draft)
    {
        if (draft.Chipset.A600) return [nameof(M68kBackendKind.AccurateM68000)];
        if (draft.ExternalFull) return [nameof(M68kBackendKind.AccurateM68EC020)];
        if (draft.ExternalMini) return Identify(draft) == CopperScreenMachineModel.Amiga1200
            ? [nameof(M68kBackendKind.AccurateM68EC020), nameof(M68kBackendKind.AccurateM68060)]
            : [nameof(M68kBackendKind.AccurateM68000)];
        if (draft.WhdLoadFull) return [nameof(M68kBackendKind.AccurateM68040)];
        var a1200 = Identify(draft) == CopperScreenMachineModel.Amiga1200;
        if (draft.KickstartSource is CopperScreenKickstartSource.CopperStart or CopperScreenKickstartSource.MinimalDiskBoot)
            return [a1200 ? "AccurateM68EC020" : "AccurateM68000", "AccurateM68060"];
        return a1200
            ? ["AccurateM68EC020", "AccurateM68020", "AccurateM68030", "AccurateM68040", "JitM68040", "AccurateM68060"]
            : ["AccurateM68000", "AccurateM68010", "AccurateM68EC020", "AccurateM68020", "AccurateM68030", "AccurateM68040", "JitM68040", "AccurateM68060"];
    }

    public static bool CanUse68060(AmigaChipset chipset, CopperScreenKickstartSource source, KickstartVersion version)
        => chipset == new AmigaChipset(DmaChipModel.AgaAlice, DisplayChipModel.AgaLisa, VideoStandard.Pal) &&
            (source == CopperScreenKickstartSource.MinimalDiskBoot ||
                source is (CopperScreenKickstartSource.KickstartRom or CopperScreenKickstartSource.Kickstart31Rom) &&
                version is (KickstartVersion.Kickstart31 or KickstartVersion.CopperStartMini));

    public static int MaximumFastRamKb(M68kBackendKind cpu)
        => CopperMod.Amiga.Lightweight.LightweightA500Configuration.MaximumFastRamBytes(CopperScreenLightweightSession.GetCpuModel(cpu)) / 1024;

    public static int[] FastRamChoices(CopperScreenSettingsDraft draft)
        => draft.WhdLoadFull ? [CopperScreenWhdLoadFirmware.FastRamKiB]
            : !CanUseFastRam(draft) ? [0]
            : draft.ExternalMini || draft.KickstartSource == CopperScreenKickstartSource.MinimalDiskBoot ? [0, MiniFastRamKiB]
            : new[] { 0, 512, 1024, 2048, 4096, 8192, 16384, 32768, 65536, 131072, 262144, 524288, 1048576 }
                .Where(size => size <= MaximumFastRamKb(draft.CpuBackend)).ToArray();

    public static void SetFastRam(CopperScreenSettingsDraft draft, int kib)
    {
        if (!FastRamChoices(draft).Contains(kib)) throw new ArgumentOutOfRangeException(nameof(kib), "Select a supported Fast RAM size for this CPU and boot method.");
        draft.RealFastRamKb = kib;
        draft.RealFastBase = CopperScreenSettingsDraft.FormatAddress(kib == 0 ? 0x200000 : CopperScreenDefaults.GetDefaultFastRamBase(checked(kib * 1024)));
    }

    public static void SetCpu(CopperScreenSettingsDraft draft, M68kBackendKind cpu)
    {
        if (!CpuChoices(draft).Contains(cpu.ToString())) throw new ArgumentOutOfRangeException(nameof(cpu), "Select a supported CPU for this Amiga model.");
        draft.CpuBackend = cpu;
        if (cpu != M68kBackendKind.JitM68040) draft.CpuFastestPossible = false;
        // A downgrade cannot retain RAM outside the new configuration's choices.
        SetFastRam(draft, FastRamChoices(draft).LastOrDefault(size => size <= draft.RealFastRamKb));
    }

    public static bool CanUseMinimalBoot(CopperScreenSettingsDraft draft)
    {
        if (draft.Chipset.A600) return false;
        var candidate = draft.Clone();
        candidate.KickstartSource = CopperScreenKickstartSource.MinimalDiskBoot;
        return CopperScreenAvailability.GetUnavailableReason(candidate, AppContext.BaseDirectory) == null;
    }
}
