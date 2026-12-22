
using CopperMod.Amiga.Lightweight;

namespace CopperScreen;

// One owner, one machine. Host commands run on CopperScreenRuntime's thread.
internal sealed partial class CopperScreenLightweightSession : ICopperScreenSession
{
    private const int PalAgaRasterWidth = 1816, NtscAgaRasterWidth = 1824;
    private LightweightA500Machine _machine;
    private readonly CopperScreenAdaptiveCpuClock? _adaptiveCpuClock;
    private readonly IReadOnlyList<LightweightFloppyDriveType> _driveTypes;
    private readonly bool _bundledMini;
    private readonly string? _externalIdentity;
    private readonly bool _copperStart;
    private readonly bool _whdLoadFull;
    private readonly CopperOsWorkspace? _workspace;
    private readonly string? _cd32NvramPath;
    private readonly CopperScreenStartupDiagnostics _startupDiagnostics = CopperScreenStartupDiagnostics.Default;
    private int _checkpointFields;
    private bool _disposed;
    private readonly bool _hasLongplayUnsafeStorage;
    private bool _workspaceSaveFailed, _discardWorkspaceChanges;
    private CopperScreenInputOptions _inputOptions;
    private byte _mouseButtons, _joystick0, _joystick1;
    private int _fireFrames;
    private bool _haveFrame, _audioAvailable, _faulted;
    private int _nativeWidth, _nativeHeight;
    private readonly CopperScreenAdfImage?[] _pendingAdf = new CopperScreenAdfImage?[4];
    private readonly long[] _insertField = new long[4];
    private readonly string?[] _diskPaths = new string?[4];

    internal CopperScreenLightweightSession(CopperScreenCd32Launch launch, CopperScreenInputOptions input,
        string baseDirectory, string nvramPath, string? gameSource = null)
    {
        BaseDirectory = baseDirectory;
        _driveTypes = [];
        _inputOptions = input;
        FloppyDriveAudioOptions = FloppyDriveAudioOptions.Default with { Enabled = false };
        _cd32NvramPath = nvramPath;
        StateKey = MakeStateKey(launch.FmvRomPath == null ? "CD32" : "CD32-FMV",
            gameSource ?? launch.DiscPath ?? launch.KickstartPath);
        ProfileName = $"CD32{(launch.FmvRomPath != null ? " + FMV" : "")} {launch.Region.ToString().ToUpperInvariant()} (Experimental)";
        _machine = new LightweightA500Machine(LightweightA500Configuration.CreateCd32(launch.Region) with
        {
            FastRamBytes = checked(launch.FastRamKiB * 1024),
            Cd32FmvRom = launch.FmvRomPath is { } board ? ReadRom(board) : default
        });
        try
        {
            var kickstart = ReadRom(launch.KickstartPath);
            var extension = launch.ExtendedRomPath is { } path ? ReadRom(path) : [];
            _machine.LoadCd32Rom(kickstart, extension);
            if (File.Exists(nvramPath)) _machine.LoadCd32Nvram(File.ReadAllBytes(nvramPath));
            if (launch.DiscPath is { } disc) MountCd32Disc(disc);
            ResetHostState();
        }
        catch { _machine.Dispose(); throw; }

        static byte[] ReadRom(string path) => CopperScreenKickstartRomArchive.ReadRomImage(
            path, CopperScreenKickstartSource.KickstartRom, KickstartVersion.Kickstart31);
    }

    public CopperScreenLightweightSession(CopperScreenStartupOptions options, CopperScreenLightweightSession? previous = null)
    {
        Validate(options);
        // Only app-owned WHDLoad GAME0/SAVE0 drawers can be isolated. Ordinary
        // shared folders and CopperOS workspaces must not be copied by longplay.
        _hasLongplayUnsafeStorage = CopperOsWorkspace.IsWorkspace(options.DriveDiskPaths.FirstOrDefault()) ||
            options.HostDirectories.Count != 0 && !(options.HardDrives.Count == 1 &&
                options.HardDrives[0].StateBaseDirectory != null &&
                options.HostDirectories.Count == 2 &&
                options.HostDirectories.Any(folder => folder is { DeviceName: "GAME0", ReadOnly: true, SnapshotOnRestore: false }) &&
                options.HostDirectories.Any(folder => folder is { DeviceName: "SAVE0", ReadOnly: false, SnapshotOnRestore: true }));
        var boot = options.HardDrives.FirstOrDefault();
        if (options.FloppyGame is { } game)
        {
            _floppyGame = game.Media;
            StateKey = game.SetKey() is { } set
                ? MakeStateKey("Floppy set", set) : MakeStateKey("Floppy game", game.Source);
        }
        else
        {
            StateKey = MakeStateKey(options.Profile.DisplayName,
                boot?.StateBaseDirectory ?? options.DriveDiskPaths.FirstOrDefault(path => path != null)
                ?? boot?.Path ?? options.KickstartRomPath ?? options.Profile.DisplayName);
        }
        _startupDiagnostics = options.Profile.StartupDiagnostics;
        _driveTypes = options.Profile.FloppyDriveTypes;
        _copperStart = options.Profile.KickstartSource == CopperScreenKickstartSource.CopperStart ||
            options.Profile.ExternalCopperStart && options.Profile.KickstartVersion == KickstartVersion.CopperStartFull;
        _whdLoadFull = options.WhdLoadFull;
        _bundledMini = options.Profile.KickstartSource == CopperScreenKickstartSource.MinimalDiskBoot;
        byte[] rom;
        if (options.WhdLoadFull) rom = CopperScreenWhdLoadFirmware.ReadRom(options.BaseDirectory);
        else if (_bundledMini) rom = CopperScreenBundledMiniRom.Read();
        else if (options.Profile.ExternalCopperStart)
        {
            rom = CopperScreenKickstartRomArchive.ReadSelectedCopperStart(options.KickstartRomPath!, options.Profile.KickstartVersion, out var identity);
            _externalIdentity = identity.Identity;
        }
        else if (_copperStart) rom = CopperScreenCopperStartRom.Read(options.KickstartRomPath, options.Profile.Chipset.DisplayChip == DisplayChipModel.AgaLisa);
        else rom = CopperScreenKickstartRomArchive.ReadNativeRom(options.KickstartRomPath!, options.Profile.KickstartVersion);
        var a600 = options.Profile.Chipset.A600;
        var ide = a600 ? options.HardDrives.SingleOrDefault() : null;
        if (ide != null)
        {
            var major = System.Buffers.Binary.BinaryPrimitives.ReadUInt16BigEndian(rom.AsSpan(12));
            var revision = System.Buffers.Binary.BinaryPrimitives.ReadUInt16BigEndian(rom.AsSpan(14));
            if (major < 37 || major == 37 && revision < 300 ||
                rom.AsSpan().IndexOf("scsi.device"u8) < 0)
                throw new NotSupportedException($"Kickstart {major}.{revision} has no supported A600 IDE driver. Choose Kickstart 2.05 revision 37.350 for an Amiga 600HD.");
        }
        BaseDirectory = options.BaseDirectory;
        var backend = options.CpuBackendOverride ?? options.Profile.CpuBackend;
        if (backend == M68kBackendKind.JitM68040 && options.Profile.CpuFastestPossible)
            _adaptiveCpuClock = new();
        if (backend == M68kBackendKind.AccurateM68060 && !_bundledMini && !options.Profile.ExternalCopperStart &&
            CopperScreenKickstartRomArchive.IdentifyNativeVersion(rom) != KickstartVersion.Kickstart31)
            throw new NotSupportedException(CopperScreenMachinePresets.Cpu68060Requirement);
        var modelName = options.Profile.Chipset.DisplayChip == DisplayChipModel.AgaLisa ? "Amiga 1200" : options.Profile.Chipset.DisplayChip == DisplayChipModel.EcsDenise ? "Amiga 500+" : "Amiga 500";
        ProfileName = a600 ? ide == null ? "Amiga 600" : "Amiga 600HD · Gayle IDE" : options.WhdLoadFull ? modelName + " · 68040 · CopperStart Full" : _externalIdentity != null ? modelName + " · " + _externalIdentity : _bundledMini ? modelName + " · CopperStart Mini" : options.Profile.DisplayName + (backend == M68kBackendKind.AccurateM68000
            ? string.Empty : $" [{CopperScreenAvailability.ChoiceLabel(backend.ToString())}]");
        FloppyDriveAudioOptions = options.FloppyDriveAudio;
        _inputOptions = options.Input;
        var ntsc = options.Profile.Chipset.VideoStandard == VideoStandard.Ntsc;
        var configuration = new LightweightA500Configuration
            { FramebufferWidth = options.Profile.Chipset.DisplayChip != DisplayChipModel.OcsDenise ? 1816 : 908,
                NtscFloppy = ntsc, FramebufferHeight = ntsc ? 263 : 313,
                DeniseModel = options.Profile.Chipset.DisplayChip switch { DisplayChipModel.AgaLisa => LightweightDeniseModel.Lisa4203, DisplayChipModel.EcsDenise => LightweightDeniseModel.Mos8373, _ => LightweightDeniseModel.Mos8362 }, FloppyDriveCount = options.Profile.FloppyDriveCount,
                FloppyDriveTypes = _driveTypes.Take(options.Profile.FloppyDriveCount).ToArray(),
                CpuModel = GetCpuModel(backend),
                DisableM68060FpuOnReset = backend == M68kBackendKind.AccurateM68060,
                CpuExecutionMode = backend == M68kBackendKind.JitM68040 ? Copper68k.M68kExecutionMode.Jit : Copper68k.M68kExecutionMode.Interpreter,
                CpuClockMultiplier = _adaptiveCpuClock is null ? 1 : CopperScreenAdaptiveCpuClock.InitialMultiplier,
                AgnusModel = GetAgnusModel(options.Profile.Chipset.DmaChip),
                ChipRamBytes = options.Profile.ChipRamSize, SlowRamBytes = options.Profile.ExpansionRamSize,
                FastRamBytes = options.Profile.RealFastRamSize,
                // Full installs Exec vectors assuming a zeroed allocator context.
                ClearChipRamOnPowerUp = options.WhdLoadFull ||
                    (_copperStart && CopperScreenCopperStartRom.RequiresClearedChipRam(rom)),
                RtcEnabled = options.Profile.RtcEnabled,
                A600 = a600,
                IdeMaster = ide == null ? null : new(new CopperDisk.AmigaHardfileConfiguration(0, ide.Path, ide.ReadOnly,
                    ide.CreateSizeBytes) { SparseStorage = ide.SparseStorage, ExposeBootNode = false }),
                Hardfiles = a600 ? [] : options.HardDrives.Select(h => new CopperDisk.AmigaHardfileConfiguration(h.Unit, h.Path, h.ReadOnly, h.CreateSizeBytes, (CopperDisk.AmigaHardfileMountMode)h.Mode, ConvertPartition(h.Partition)) { SparseStorage = h.SparseStorage, StateBaseDirectory = h.StateBaseDirectory }).ToArray(),
                HostDirectories = options.HostDirectories };
        if (previous is not null && !previous.IsPaused) throw new InvalidOperationException("Pause before preparing a replacement machine.");
        _machine = previous is { IsCd32: false } ? previous._machine.CreateRestartCandidate(configuration) : new(configuration);
        try
        {
            if (_copperStart && CopperOsWorkspace.IsWorkspace(options.DriveDiskPaths[0]))
            {
                if (previous?._workspace?.ImagePath.Equals(options.DriveDiskPaths[0], StringComparison.OrdinalIgnoreCase) == true)
                {
                    if (previous._machine.IsDriveDirty(0) || previous._machine.DriveState is { ActiveDma: true } or { MotorOn: true })
                        throw new InvalidOperationException("Save CopperOS changes on the running session before replacing the Amiga.");
                    _workspace = previous._workspace.Retain();
                }
                else _workspace = CopperOsWorkspace.Open(options.DriveDiskPaths[0]!);
            }
            var integratedExtension = _copperStart && rom.Length == 1048576;
            _machine.LoadKickstart(integratedExtension ? rom.AsSpan(524288) : rom);
            if (integratedExtension)
            {
                _machine.LoadExtensionRom(rom.AsSpan(0, 524288));
                _machine.Reset();
            }
            else if (_copperStart && !_machine.IsAga && !string.IsNullOrWhiteSpace(options.KickstartRomPath))
            {
                var romDirectory = Path.GetDirectoryName(Path.GetFullPath(options.KickstartRomPath))!;
                foreach (var name in new[] { "CopperStart-SfsExtension.rom", "CopperStart-DesktopExtension.rom" })
                {
                    var companion = Path.Combine(romDirectory, name);
                    if (!File.Exists(companion)) continue;
                    _machine.LoadExtensionRom(File.ReadAllBytes(companion));
                    _machine.Reset();
                    break;
                }
            }
            for (var i = 0; i < _machine.FloppyDriveCount; i++)
            {
                var path = options.DriveDiskPaths[i];
                if (path != null)
                {
                    var image = CopperScreenDiskImageArchive.LoadDiskImage(path);
                    image.Mount(_machine, i);
                    if (i != 0 || _workspace == null) _adfMounts[i] = CopperScreenFloppyHistory.Mount.Attach(image, DiskSelector(path));
                }
                _machine.SetDriveWriteProtected(i, (_machine.IsDriveMounted(i) && !_machine.CanWriteDrive(i)) || (options.DriveWriteProtected[i] ?? true));
                _diskPaths[i] = path;
            }
            ApplyStartupDiagnostics();
            ResetHostState();
#if LOCAL_LATENCY
            Prediction = LocalPrediction.Create(options, configuration, rom, _machine);
#elif COPPERSCREEN_LIVE_PROBE
            Prediction = LivePrediction.Create(options, configuration, rom, _machine);
#endif
        }
        catch { _workspace?.Dispose(); _machine.Dispose(); throw; }
    }

    internal static CopperDisk.AmigaHardfilePartitionMetadata? ConvertPartition(AmigaHardfilePartitionMetadata? p)
        => p is null ? null : new()
        {
            DeviceName = p.DeviceName,
            TableSize = p.TableSize,
            SizeBlockLongs = p.SizeBlockLongs,
            SectorOrigin = p.SectorOrigin,
            Surfaces = p.Surfaces,
            SectorsPerBlock = p.SectorsPerBlock,
            BlocksPerTrack = p.BlocksPerTrack,
            ReservedBlocks = p.ReservedBlocks,
            PreAllocBlocks = p.PreAllocBlocks,
            Interleave = p.Interleave,
            LowCylinder = p.LowCylinder,
            HighCylinder = p.HighCylinder,
            NumBuffers = p.NumBuffers,
            BufferMemoryType = p.BufferMemoryType,
            MaxTransfer = p.MaxTransfer,
            Mask = p.Mask,
            BootPriority = p.BootPriority,
            DosType = p.DosType,
        };

    internal static void Validate(CopperScreenStartupOptions options, bool requireRomPath = true)
    {
        if (options.Error != null) throw new ArgumentException(options.Error);
        if (GetValidationError(options, requireRomPath) is { } error) throw new NotSupportedException(error);
    }

    // Preset menus ask this for unsupported configurations during ordinary refreshes.
    // Keep the same checks as launch validation without throwing for expected choices.
    internal static string? GetValidationError(CopperScreenStartupOptions options, bool requireRomPath = true)
    {
        if (options.Error != null) return options.Error;
        var p = options.Profile;
        var cpu = options.CpuBackendOverride ?? p.CpuBackend;
        var bundledMini = p.KickstartSource == CopperScreenKickstartSource.MinimalDiskBoot;
        var minimal = bundledMini || p.ExternalCopperStart && p.KickstartVersion == KickstartVersion.CopperStartMini;
        var externalFull = p.ExternalCopperStart && p.KickstartVersion == KickstartVersion.CopperStartFull;
        var copperStart = p.KickstartSource == CopperScreenKickstartSource.CopperStart || externalFull;
        if (p.Chipset.A600)
        {
            if (minimal || copperStart || options.WhdLoadFull || cpu != M68kBackendKind.AccurateM68000 ||
                p.Chipset.DisplayChip != DisplayChipModel.EcsDenise || p.Chipset.DmaChip != DmaChipModel.Agnus8375Pal2M ||
                p.KickstartVersion is KickstartVersion.Kickstart13 or KickstartVersion.CopperStartMini)
                return "Amiga 600 requires a PAL ECS 68000 and a native ROM. Choose Kickstart 2.05 (37.350) for IDE.";
            if (options.HardDrives.Count > 1 || options.HardDrives.Any(h => h.Unit != 0 || h.Mode == AmigaHardfileMountMode.Partition))
                return "Amiga 600HD accepts one whole disk image on unit 0. Select an RDB image for native boot.";
        }
        if (bundledMini && !CopperScreenBundledMiniRom.Included) return CopperScreenBundledMiniRom.UnavailableMessage;
        if (options.WhdLoadFull)
        {
            if (!copperStart || p.Chipset != new AmigaChipset(DmaChipModel.AgaAlice, DisplayChipModel.AgaLisa, VideoStandard.Pal) ||
                cpu != M68kBackendKind.AccurateM68040 || p.ChipRamSize != 2097152 || p.ExpansionRamSize != 0 ||
                p.RealFastRamSize != CopperScreenWhdLoadFirmware.FastRamKiB * 1024 || p.RtgVramSize != 0 || p.RtcEnabled ||
                p.FloppyDriveCount != 1 || options.DriveDiskPaths.Any(path => path != null) || options.HostDirectories.Count != 0 ||
                options.HardDrives.Count != 1 || options.HardDrives[0].Mode != AmigaHardfileMountMode.RigidDiskBlock)
                return "CopperStart Full WHDLoad requires the PAL A1200 preset with a 68040, 2 MiB Chip RAM, 128 MiB Fast RAM and one RDB HDF.";
            if (!CopperScreenWhdLoadFirmware.IsAvailable(options.BaseDirectory)) return CopperScreenWhdLoadFirmware.UnavailableMessage;
        }
        if (!externalFull && copperStart && !options.WhdLoadFull && !CopperScreenBootMethods.CopperStartEnabled) return "CopperStart is not enabled in this build. Choose a Kickstart ROM or use a CopperStart-enabled edition.";
        if (cpu == M68kBackendKind.AccurateM68060 && !CopperScreenMachinePresets.CanUse68060(p.Chipset, p.KickstartSource, p.KickstartVersion))
            return CopperScreenMachinePresets.Cpu68060Requirement;
        var copperStartA1200 = p.Chipset == new AmigaChipset(DmaChipModel.AgaAlice, DisplayChipModel.AgaLisa, VideoStandard.Pal) &&
            cpu == M68kBackendKind.AccurateM68EC020 && p.ChipRamSize == 2097152 && p.ExpansionRamSize == 0 &&
            (externalFull || options.HardDrives.Count == 1 || options.DriveDiskPaths[0] != null);
        if (externalFull && !copperStartA1200) return "CopperStart Full requires a PAL A1200 with a 68EC020 and 2 MiB Chip RAM.";
        var copperStartA500 = p.Chipset == AmigaChipset.OcsPal && cpu == M68kBackendKind.AccurateM68000 &&
            p.ChipRamSize == 524288 && p.ExpansionRamSize == 524288;
        var copperStartA500Plus = p.Chipset == new AmigaChipset(DmaChipModel.Agnus8375Pal2M, DisplayChipModel.EcsDenise, VideoStandard.Pal) &&
            cpu == M68kBackendKind.AccurateM68000 && p.ChipRamSize == 1048576 && p.ExpansionRamSize == 0;
        if (copperStart && !options.WhdLoadFull && ((!copperStartA500 && !copperStartA500Plus && !copperStartA1200) || p.RealFastRamSize != 0 ||
            p.FloppyDriveCount != 1 || (options.DriveWriteProtected[0] == false && !copperStartA1200 && !CopperOsWorkspace.IsWorkspace(options.DriveDiskPaths[0])) || p.RtcEnabled || options.HardDrives.Count > 1 || options.HostDirectories.Count != 0))
            return "CopperStart requires a standard PAL A500, experimental A500+ (68000, 1 MiB Chip RAM), or A1200 (68EC020, 2 MiB Chip RAM, an OFS/FFS DF0 disk or one OFS/FFS/SFS/SFS2 HDF). Use one drive; writable DD/HD DF0 is qualified on A1200. A500/A500+ require read-only DF0 outside an owned CopperOS workspace. Fast RAM, RTC and shared folders are unavailable.";
        if (copperStart && CopperOsWorkspace.IsWorkspace(options.DriveDiskPaths[0]))
            CopperOsWorkspace.ValidateOwnership(options.DriveDiskPaths[0]!);
        if (copperStart && options.HardDrives.Count == 1)
            options.HardDrives[0].ValidateCopperStart(checkImage: requireRomPath,
                fullFileSystems: CopperScreenCopperStartRom.HasFullFileSystemsFor(copperStartA1200));

        var minimalA500 = p.Chipset == AmigaChipset.OcsPal && cpu == M68kBackendKind.AccurateM68000 &&
            p.ChipRamSize == 524288 && p.ExpansionRamSize is 0 or 524288;
        var minimalA1200 = p.Chipset == new AmigaChipset(DmaChipModel.AgaAlice, DisplayChipModel.AgaLisa, VideoStandard.Pal) &&
            cpu is (M68kBackendKind.AccurateM68EC020 or M68kBackendKind.AccurateM68060) &&
            p.ChipRamSize == 2097152 && p.ExpansionRamSize == 0;
        if (minimal && ((!minimalA500 && !copperStartA500Plus && !minimalA1200) ||
            options.HardDrives.Count != 0 || options.HostDirectories.Count != 0))
            return "CopperStart Mini requires a PAL A500 (OCS, 68000, 512 KiB Chip and optional 512 KiB slow RAM), A500+ (ECS, 68000, 1 MiB Chip RAM), or A1200 (Alice/Lisa, 68EC020 or 68060, 2 MiB Chip RAM). Hard drives and shared folders require an original Kickstart ROM.";
        if (minimal && p.RealFastRamSize != 0 && (!minimalA1200 || p.RealFastRamSize != CopperScreenMachinePresets.MiniFastRamKiB * 1024))
            return "CopperStart Mini supports 2 MiB of Fast RAM on PAL A1200. Use an original Kickstart ROM for other Fast RAM configurations.";
        var aga = p.Chipset.DisplayChip == DisplayChipModel.AgaLisa;
        if (aga != (p.Chipset.DmaChip == DmaChipModel.AgaAlice) ||
            aga && cpu is not (M68kBackendKind.AccurateM68EC020 or M68kBackendKind.AccurateM68020 or M68kBackendKind.AccurateM68030 or M68kBackendKind.AccurateM68040 or M68kBackendKind.JitM68040 or M68kBackendKind.AccurateM68060))
            return "A1200 requires PAL Alice/Lisa, 68EC020 or a 68020/030/040/060 upgrade, 2 MiB Chip RAM and no slow RAM.";
        if (p.Chipset.VideoStandard != VideoStandard.Pal &&
            (p.Chipset != new AmigaChipset(DmaChipModel.Agnus8372A, DisplayChipModel.OcsDenise, VideoStandard.Ntsc) ||
             cpu != M68kBackendKind.AccurateM68000 || p.KickstartSource == CopperScreenKickstartSource.CopperStart))
            return "NTSC floppy operation requires an A500 with 8372A, OCS Denise, 68000 and compatible firmware.";
        if (p.Chipset.DisplayChip is not (DisplayChipModel.OcsDenise or DisplayChipModel.EcsDenise or DisplayChipModel.AgaLisa) ||
            p.ExpansionRamBase != 0xC00000 ||
            p.RtgVramSize != 0 ||
            p.FloppyDriveCount is < 1 or > 4 ||
            cpu is not (M68kBackendKind.AccurateM68000 or M68kBackendKind.AccurateM68010 or M68kBackendKind.AccurateM68EC020 or M68kBackendKind.AccurateM68020 or M68kBackendKind.AccurateM68030 or M68kBackendKind.AccurateM68040 or M68kBackendKind.JitM68040 or M68kBackendKind.AccurateM68060) ||
            p.KickstartSource is not (CopperScreenKickstartSource.KickstartRom or CopperScreenKickstartSource.Kickstart13Rom or CopperScreenKickstartSource.Kickstart31Rom or CopperScreenKickstartSource.MinimalDiskBoot or CopperScreenKickstartSource.CopperStart) ||
            (!minimal && !copperStart && p.KickstartVersion is not (KickstartVersion.Kickstart13 or KickstartVersion.Kickstart20 or KickstartVersion.Kickstart30 or KickstartVersion.Kickstart31 or KickstartVersion.CopperStartMini)))
            return "CopperScreen requires a supported chipset and CPU, compatible Chip/slow RAM, a supported ROM and one to four floppy drives. RTG is unavailable.";
        if (p.Chipset.DmaChip is not (DmaChipModel.OcsAgnus or DmaChipModel.Agnus8372A or DmaChipModel.Agnus8375Pal2M or DmaChipModel.AgaAlice))
            return "Select an explicit supported PAL Agnus: 8371, 8372A, 8375 (318069-10) or A1200 Alice.";
        try { LightweightAgnus.ValidateMemory(GetAgnusModel(p.Chipset.DmaChip), p.ChipRamSize, p.ExpansionRamSize); }
        catch (ArgumentException ex) { return ex.Message; }
        if (requireRomPath && !bundledMini && !options.WhdLoadFull && string.IsNullOrWhiteSpace(options.KickstartRomPath))
            return copperStart ? CopperScreenCopperStartRom.RecoveryFor(aga) : "Choose a supported native Kickstart ROM in Settings > Setup, or supply --kickstart <path>. Recommended versions are 1.3 for A500, 2.04 for A500+ and 3.0 for A1200; other supported combinations may have compatibility issues.";
        var maxFast = LightweightA500Configuration.MaximumFastRamBytes(GetCpuModel(cpu));
        if (!LightweightA500Configuration.IsSupportedFastRamSize(p.RealFastRamSize) || p.RealFastRamSize > maxFast)
            return $"Fast RAM must use a standard size up to {maxFast / 1048576} MiB for the selected CPU.";
        if (!options.WhdLoadFull && p.RealFastRamSize > 8388608 && p.KickstartVersion is not (KickstartVersion.Kickstart30 or KickstartVersion.Kickstart31))
            return "More than 8 MiB Fast RAM requires a full 32-bit CPU and native Kickstart 3.x Zorro III Autoconfig. Choose a supported Kickstart 3.x ROM.";
        if (p.RealFastRamSize != 0 && p.RealFastRamBase != CopperScreenDefaults.GetDefaultFastRamBase(p.RealFastRamSize))
            return "Fast RAM uses guest Autoconfig; restore the default assignment hint for its size.";
        if (options.DriveDiskPaths.Skip(p.FloppyDriveCount).Any(path => path != null))
            return "Insert media in a connected floppy drive.";
        if (options.AgnusBusArbitration != AgnusBusArbitrationMode.Legacy ||
            options.CopperQuiescentFastPath || options.CopperQuiescentFastPathVerify || options.CopperQuiescentDiagnostics ||
            options.DeferredCpuBusBatchConfigured || options.DeferredCpuChipWriteJournalConfigured ||
            options.DeferredCpuChipReadSegmentsConfigured || options.DeferredCpuChipInstructionFetchBatchConfigured ||
            options.DeferredCpuChipInstructionFetchShadowConfigured || options.DeferredCpuCustomPointerWritesConfigured ||
            options.DeferredCpuCustomCompositionWritesConfigured || options.CpuWaitSlotReference || !options.HardwareSpecialization)
            return "Legacy execution overrides are unavailable.";
        if (options.Input.IsMousePort(1)) return "Connect the mouse to port 1.";
        return null;
    }

    internal static LightweightAgnusModel GetAgnusModel(DmaChipModel model) => model switch
    {
        DmaChipModel.AgaAlice => LightweightAgnusModel.Mos8374Alice,
        DmaChipModel.OcsAgnus => LightweightAgnusModel.Mos8371,
        DmaChipModel.Agnus8372A => LightweightAgnusModel.Mos8372A,
        DmaChipModel.Agnus8375Pal2M => LightweightAgnusModel.Mos8375Pal2M,
        _ => throw new NotSupportedException("Select an explicit supported PAL Agnus: 8371, 8372A, 8375 (318069-10) or A1200 Alice.")
    };

    internal static Copper68k.M68kCpuModel GetCpuModel(M68kBackendKind backend) => backend switch
    {
        M68kBackendKind.AccurateM68000 => Copper68k.M68kCpuModel.M68000,
        M68kBackendKind.AccurateM68010 => Copper68k.M68kCpuModel.M68010,
        M68kBackendKind.AccurateM68EC020 => Copper68k.M68kCpuModel.M68EC020,
        M68kBackendKind.AccurateM68020 => Copper68k.M68kCpuModel.M68020,
        M68kBackendKind.AccurateM68030 => Copper68k.M68kCpuModel.M68030,
        M68kBackendKind.AccurateM68040 => Copper68k.M68kCpuModel.M68040,
        M68kBackendKind.JitM68040 => Copper68k.M68kCpuModel.M68040,
        M68kBackendKind.AccurateM68060 => Copper68k.M68kCpuModel.M68060,
        _ => throw new NotSupportedException($"CPU backend {backend} is unavailable.")
    };

    private static void ValidateInput(CopperScreenInputOptions input)
    {
        if (input.IsMousePort(1))
            throw new NotSupportedException("Connect the mouse to port 1.");
    }

    public int Width => _nativeWidth;
    public int Height => _nativeHeight * 2;
    public int[] Framebuffer { get; private set; } = [];
    public int AudioSampleRate => 48_000;
    public double VideoVBlankHz => _machine.VideoVBlankHz;
    internal static CopperScreenPresentationGeometry NativePresentationGeometry(int rightOverscan) =>
        new(356 + rightOverscan / 2, 285, 320, 256, 2, 2, true, false)
        {
            // Presentation moves the start of the beam row left by its wrapped tail.
            FullViewport = new(196 - rightOverscan, 52, 712 + rightOverscan, 570),
            StandardViewport = new(258 - rightOverscan, 88, 640, 512)
        };
    public CopperScreenPresentationGeometry PresentationGeometry
    {
        get
        {
            var scale = _machine.DeniseModel != LightweightDeniseModel.Mos8362 ? 4 : 2;
            var variable = _machine.ProgrammableBeamEnabled;
            var wrap = RightOverscanSamples;
            if (!variable && Width == 908 && Height == 626) return NativePresentationGeometry(wrap);
            var productivity = variable && Width == 912 && Height is 1050 or 1052 && scale == 4;
            var pal = Height >= 626;
            var (_, blankEnd) = _machine.FixedHorizontalBlank ?? (0, 98);
            var x = variable ? 0 : blankEnd * scale - wrap;
            var y = variable ? 0 : pal ? 52 : 42;
            var standardStart = 129 * scale - wrap;
            return new(Width / scale - x / scale, Height / 2 - y / 2,
                Math.Min(320, Width / scale), Math.Min(pal ? 256 : 200, Height / 2), scale, 2, pal, scale == 4)
            { // Standard 31 kHz Productivity samples are square before progressive row doubling.
              HorizontalPixelAspectOverride = productivity ? (IsInterlaced ? 1.0 : 2.0) : null,
              FullViewport = new(x, y, Width - x, Height - y),
              StandardViewport = variable ? new(0, 0, Width, Height) :
                new(standardStart, 88, Math.Min(320 * scale, Width - standardStart), Math.Min(pal ? 512 : 400, Height - 88)) };
        }
    }
    private int RightOverscanSamples => _machine.FixedHorizontalBlank is { Start: > 0 } blank
        ? _machine.IsAga
            ? Width is PalAgaRasterWidth or NtscAgaRasterWidth ? blank.Start * 4 - (Width - PalAgaRasterWidth) / 2 : 0
            : blank.Start * 2
        : 0;

    public CopperScreenEmulatorFrameTiming LastFrameTiming => default; // No invented CPU/device timing split.
    public bool IsInterlaced { get; private set; }
    public int CompletedInterlaceField { get; private set; }
    public string ProfileName { get; }
    public string DiskName => CopperScreenDiskImageArchive.GetDisplayName(DiskPath);
    public string? DiskPath => _diskPaths[0];
    public string BaseDirectory { get; }
    public FloppyDriveAudioOptions FloppyDriveAudioOptions { get; }
    public CopperScreenCpuState CpuState => new(_machine.Cpu.ProgramCounter,
        _machine.Cpu.LastInstructionProgramCounter, _machine.Cpu.StatusRegister);
    public CopperScreenDebugSnapshot? DebugSnapshot { get; private set; }
    public string StatusText { get; private set; } = "Amiga 500";
    public string? FaultMessage => _faulted ? StatusText : null;
    public bool IsPaused { get; private set; }
    public bool IsWorkbenchHandoffPending => false;
    public bool IsDiskSwapPending => Array.Exists(_pendingAdf, adf => adf != null);
    public bool IsPrimaryFirePressed => (_mouseButtons & 1) != 0 || ((_joystick0 | _joystick1) & 16) != 0 || _fireFrames > 0;
    public bool AudioFilterEnabled => _machine.AudioFilterControlEnabled;
    internal LightweightA500Machine Machine => _machine;
    internal bool IsCd32 => _cd32NvramPath != null;
    internal string? Cd32DiscPath { get; private set; }

    internal void MountCd32Disc(string path)
    {
        _machine.MountCd32Image(path);
        Cd32DiscPath = path;
        SetStatusText("Mounted " + CopperScreenDiskImageArchive.GetDisplayName(path));
    }

    internal void EjectCd32Disc()
    {
        _machine.EjectCd32Disc();
        Cd32DiscPath = null;
        SetStatusText("CD ejected");
    }
    internal string? WorkspaceSeedPairId => _workspace?.PairId;
    internal bool UsesAdaptiveCpuClock => _adaptiveCpuClock is not null;

    internal void AdaptCpuClock(double workFraction, bool audioLow, bool audioReserveHealthy)
    {
        if (_adaptiveCpuClock?.ObserveField(workFraction, audioLow, _machine.Cpu.Stopped || _machine.Cpu.Halted,
            audioReserveHealthy, _machine.JitStatistics.GetValueOrDefault()) is { } multiplier)
            _machine.SetAcceleratedCpuClockMultiplier(multiplier);
    }

    public int AudioFramesPerAppFrame(int sampleRate)
        // Capacity, not a fixed sample count: a sync hold can extend a field.
        => sampleRate == AudioSampleRate ? 1024 : throw new NotSupportedException("Audio requires 48 kHz stereo.");

    private void PreparePendingDisks()
    {
        for (var i = 0; i < _machine.FloppyDriveCount; i++)
        {
            if (_pendingAdf[i] is not { } adf || _machine.CompletedFrames < _insertField[i]) continue;
            adf.Mount(_machine, i);
            _machine.SetDriveWriteProtected(i, true);
            _pendingAdf[i] = null;
            StatusText = $"DF{i} inserted " + CopperScreenDiskImageArchive.GetDisplayName(_diskPaths[i]);
        }
    }

    public void RenderNextFrame(int[] destination)
    {
        if (destination.Length != Framebuffer.Length) throw new ArgumentException("Wrong framebuffer size.");
        if (IsPaused) { Framebuffer.CopyTo(destination, 0); return; }
        PreparePendingDisks();
        var field = _machine.IsLongField ? 0 : 1;
        if (_debugger is { } debugger && (debugger.Recording || debugger.HasStops))
        {
            var before = _machine.CompletedFrames;
            var stop = debugger.Run(LightweightDebugCommand.Continue);
            if (stop != LightweightDebugStop.Frame)
            {
                // A watchpoint can fire on the same instruction that finishes
                // the field. Only that case has new output to present and record.
                var completed = before != _machine.CompletedFrames;
                if (completed) CompleteField(destination, field);
                else Framebuffer.CopyTo(destination, 0);
                PauseForDebugger(stop.ToString(), stop);
                _audioAvailable = completed;
                return;
            }
        }
        else if (_adaptiveCpuClock is { } adaptiveCpuClock)
            adaptiveCpuClock.ExecuteFrame(_machine);
        else
            _machine.ExecuteFrame();
        CompleteField(destination, field);
    }

    private void CompleteField(int[] destination, int field)
    {
        if (_workspace != null && !_privateState && !_discardWorkspaceChanges && ++_checkpointFields >= 50)
        {
            _checkpointFields = 0;
            try
            {
                if (_workspace.Checkpoint(_machine) && _workspaceSaveFailed)
                { _workspaceSaveFailed = false; SetStatusText("CopperOS workspace - changes saved automatically"); }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            { _workspaceSaveFailed = true; SetStatusText("CopperOS changes are not saved: " + ex.Message); }
        }
        if (_machine.UnsupportedActiveFeature is { } feature)
        {
            CaptureFatalException(new NotSupportedException("Unsupported feature: " + feature));
            throw new NotSupportedException(StatusText);
        }
        PresentCompletedField(destination, field);
        if (_fireFrames > 0 && --_fireFrames == 0) ApplyInput();
    }

    private void PresentCompletedField(int[] destination, int field)
    {
        // Vertical weaving and the fixed raster's overscan layout are host presentation only.
        var interlaced = _machine.InterlaceEnabled;
        var pixels = _machine.Framebuffer.Span;
        if (_nativeWidth != _machine.FramebufferWidth || _nativeHeight != _machine.FramebufferHeight)
        {
            _nativeWidth = _machine.FramebufferWidth;
            _nativeHeight = _machine.FramebufferHeight;
            _haveFrame = false;
        }
        if (Framebuffer.Length != Width * Height)
        {
            Framebuffer = new int[Width * Height];
            _haveFrame = false;
        }
        var rightOverscan = RightOverscanSamples;
        var shortLinePadding = rightOverscan != 0 && _machine.IsAga ? Width - PalAgaRasterWidth : 0;
        for (var y = 0; y < _machine.FramebufferHeight; y++)
        {
            var row = pixels.Slice(y * Width, Width);
            var output = Framebuffer.AsSpan((y * 2 + (interlaced ? field : 0)) * Width, Width);
            var padding = (y & 1) == 0 ? shortLinePadding : 0;
            row[rightOverscan..^padding].CopyTo(output);
            if (rightOverscan != 0)
            {
                // The early samples of the following Agnus line finish the displayed row.
                var next = (y + 1) % _machine.FramebufferHeight;
                var tail = rightOverscan + padding;
                pixels.Slice(next * Width, tail).CopyTo(output[^tail..]);
            }
            if (!interlaced || !_haveFrame || !IsInterlaced)
                output.CopyTo(Framebuffer.AsSpan((y * 2 + (interlaced ? 1 - field : 1)) * Width, Width));
        }
        IsInterlaced = interlaced;
        CompletedInterlaceField = field;
        _haveFrame = _audioAvailable = true;
        if (!ReferenceEquals(destination, Framebuffer) && destination.Length == Framebuffer.Length) Framebuffer.CopyTo(destination, 0);
    }

    public int RenderAudio(Span<float> destination, int sampleRate, int channels)
    {
        if (sampleRate != AudioSampleRate || channels != 2) throw new NotSupportedException("48 kHz stereo required.");
        if (IsPaused) { destination.Clear(); return 0; }
        return TakeCompletedAudio(destination);
    }

    internal int TakeCompletedAudio(Span<float> destination)
    {
        if (!_audioAvailable) { destination.Clear(); return 0; }
        var pcm = _machine.AudioSamples.Span;
        if (destination.Length < pcm.Length) throw new ArgumentException("Audio buffer too small.");
        for (var i = 0; i < pcm.Length; i++) destination[i] = pcm[i] * (1.0f / 32768);
        _audioAvailable = false;
        return pcm.Length / 2;
    }

    public void CaptureDriveStates(Span<CopperScreenDriveState> destination)
    {
        for (var i = 0; i < destination.Length; i++)
        {
            if (i >= _machine.FloppyDriveCount)
            {
                destination[i] = new(i, false, false, "Not connected", null, 0, 0, false, false, true, false);
                continue;
            }
            var drive = _machine.GetDriveState(i);
            destination[i] = new(i, true, _machine.IsDriveMounted(i),
                CopperScreenDiskImageArchive.GetDisplayName(_diskPaths[i]), _diskPaths[i], drive.Cylinder, drive.Head,
                drive.MotorOn, drive.Selected, _machine.IsDriveWriteProtected(i), drive.ActiveDma)
                { IsSwapPending = _pendingAdf[i] != null, HasUnsavedChanges = _machine.IsDriveDirty(i),
                    Format = _pendingAdf[i]?.Format ?? _machine.GetDriveFormat(i),
                    CanExportAdf = _pendingAdf[i] is null && _machine.CanWriteDrive(i) };
        }
    }

    public bool InsertLoadedDisk(string path, CopperScreenAdfImage disk, bool markChanged)
        => InsertLoadedDisk(0, path, disk, markChanged);

    public bool InsertLoadedDisk(int drive, string path, CopperScreenAdfImage disk, bool markChanged)
    {
        if (_workspace != null && drive == 0) return Reject("Close this CopperOS session before changing its workspace disk.");
        if ((uint)drive >= (uint)_machine.FloppyDriveCount) return Reject("Floppy drive is not connected.");
        if (disk.Format == LightweightFloppyFormat.Adf && !Path.GetExtension(disk.Name).Equals(".adf", StringComparison.OrdinalIgnoreCase))
            throw new NotSupportedException("ADF media must have an .adf filename.");
        if (disk.RequiresHighDensityDrive && _driveTypes[drive] != LightweightFloppyDriveType.HighDensity)
            return Reject($"DF{drive} is a DD drive. Select HD in Floppy Drives settings and restart the Amiga before inserting HD media.");
        var adf = disk; // Fully prepared by the loader before changing the existing medium.
        if (_machine.IsDriveDirty(drive)) return Reject($"DF{drive} has unsaved changes. Save ADF or choose Eject to save or discard them before replacing the disk.");
        if (markChanged)
        {
            _machine.EjectAdf(drive);
            _pendingAdf[drive] = adf;
            _insertField[drive] = _machine.CompletedFrames + 25;
        }
        else { adf.Mount(_machine, drive); _pendingAdf[drive] = null; }
        _machine.SetDriveWriteProtected(drive, true);
        _diskPaths[drive] = path;
        _adfMounts[drive] = CopperScreenFloppyHistory.Mount.Attach(disk, DiskSelector(path));
        StatusText = $"DF{drive} " + (markChanged ? "swapping " : "inserted ") + CopperScreenDiskImageArchive.GetDisplayName(path);
        return true;
    }

    public bool EjectDisk(int drive)
    {
        if (_workspace != null && drive == 0) return Reject("Close this CopperOS session before changing its workspace disk.");
        if ((uint)drive >= (uint)_machine.FloppyDriveCount) return Reject("Floppy drive is not connected.");
        if (_machine.IsDriveDirty(drive)) return Reject($"DF{drive} has unsaved changes. Save ADF or confirm discarding the changes before ejecting.");
        return DiscardAndEjectDisk(drive);
    }

    public bool DiscardAndEjectDisk(int drive)
    {
        if (_workspace != null && drive == 0) return Reject("Close this CopperOS session before changing its workspace disk.");
        if ((uint)drive >= (uint)_machine.FloppyDriveCount) return Reject("Floppy drive is not connected.");
        _pendingAdf[drive] = null;
        _machine.EjectAdf(drive);
        _diskPaths[drive] = null;
        _adfMounts[drive] = null;
        StatusText = $"DF{drive} ejected";
        return true;
    }
    public bool SetDriveWriteProtected(int drive, bool writeProtected)
    {
        if ((uint)drive >= (uint)_machine.FloppyDriveCount) return Reject("Floppy drive is not connected.");
        if (!writeProtected && _pendingAdf[drive] != null) return Reject("Wait for the disk swap to finish before enabling writes.");
        if (_copperStart && !writeProtected && _workspace == null &&
            !(_machine.IsAga && CopperScreenCopperStartRom.HasFullFileSystemsFor(true))) return Reject("CopperStart writes require a user-owned CopperOS workspace. The seed stays read-only.");
        if (!writeProtected && _machine.IsDriveMounted(drive) && !_machine.CanWriteDrive(drive))
            return Reject("This disk format is permanently read-only.");
        _machine.SetDriveWriteProtected(drive, writeProtected);
        SetStatusText($"DF{drive}: " + (writeProtected ? "write protected" : "writable in memory; use Save ADF to keep changes"));
        return true;
    }

    internal bool OwnsWorkspacePath(string path) => _workspace?.ImagePath.Equals(Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase) == true;
    internal void ExportWorkspaceBackup(string destination)
    {
        if (_workspace == null) throw new NotSupportedException("Start a CopperOS workspace before exporting a workspace backup.");
        _workspace.ExportBackup(destination, ExportAdf(0));
    }
    internal bool IsInsideWorkspace(string path) => _workspace != null && Path.GetFullPath(path).StartsWith(
        _workspace.DirectoryPath.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    public byte[] ExportAdf(int drive)
    {
        if (_workspace == null || drive != 0) return _machine.ExportAdf(drive);
        var paused = IsPaused;
        try
        {
            IsPaused = false;
            for (var n=0;n<6000;n++)
            {
                if (_machine.DriveState is not ({ActiveDma:true} or {MotorOn:true}))
                {
                    var bytes = _machine.ExportAdf(0);
                    try { CopperOsWorkspace.ValidateImage(bytes); return bytes; } catch (InvalidDataException) { }
                }
                if (_faulted) break;
                RenderNextFrame(Framebuffer);
            }
            throw new IOException("CopperOS disk activity is unfinished. Keep the session open and retry after the guest finishes writing.");
        }
        finally { IsPaused=paused; }
    }
    public byte[] ExportFloppyImage(int drive)
        => _workspace != null && drive == 0 ? ExportAdf(drive) : _machine.ExportFloppyImage(drive);

    // A private restore can only export a copy. An export of the primary
    // workspace must leave its autosave pending until it really commits.
    internal bool IsRestoredSlot => _privateState;
    public void MarkAdfSaved(int drive) { if (_privateState || _workspace == null || drive != 0) _machine.MarkAdfSaved(drive); }
    public void DiscardPersistentStorage() { _discardWorkspaceChanges = true; } // Direct host writes already made cannot be rolled back.
    private bool Reject(string message) { SetStatusText(message); return false; }
    public void SetStatusText(string message) { if (!_faulted) StatusText = message; }
    public void CaptureFatalException(Exception exception)
    { _faulted = IsPaused = true; _audioAvailable = false; StatusText = exception.Message; }
    public bool TogglePaused()
    {
        if (_faulted) return true;
        IsPaused = !IsPaused;
        if (!IsPaused) DebugSnapshot = null;
        else CancelRunTo();
        _audioAvailable = false;
        return IsPaused;
    }
    public void Reset()
    {
        for (var i = 0; i < _machine.FloppyDriveCount; i++)
            if (_pendingAdf[i] is { } adf) adf.Mount(_machine, i);
        _machine.Reset();
        ApplyStartupDiagnostics();
        ResetHostState();
    }

    private void ApplyStartupDiagnostics()
    {
        if (_startupDiagnostics.Enabled)
            _machine.PrepareStartupDiagnostic(_startupDiagnostics.RamPattern, _startupDiagnostics.RamSeed, _startupDiagnostics.CpuDelayCycles);
    }

    private void ResetHostState()
    {
        CancelRunTo();
        DebugSnapshot = null;
        _lastTraceField = null;
        _adaptiveCpuClock?.Reset(_machine.JitStatistics.GetValueOrDefault());
        Array.Clear(_pendingAdf);
        Array.Clear(_insertField);
        _mouseButtons = _joystick0 = _joystick1 = 0;
        _fireFrames = 0;
        _haveFrame = _audioAvailable = _faulted = IsPaused = IsInterlaced = false;
        CompletedInterlaceField = 0;
        _nativeWidth = _machine.FramebufferWidth; _nativeHeight = _machine.FramebufferHeight;
        Framebuffer = new int[Width * Height];
        Array.Fill(Framebuffer, unchecked((int)0xFF000000));
        ApplyInput();
        if (IsCd32) UpdateCd32Pads();
        StatusText = _privateState ? "Restored session · save to a slot to keep changes"
            : IsCd32 ? ProfileName
            : _workspace != null ? "CopperOS workspace - changes saved automatically"
            : _externalIdentity != null || _bundledMini || _whdLoadFull ? ProfileName
            : _copperStart ? CopperScreenCopperStartRom.DescriptionFor(_machine.IsAga)
            : _machine.IsAga ? "Amiga 1200 (experimental) — native Kickstart 3.0, initial AGA display"
            : "Amiga 500 — native Kickstart, ADF / read-only IPF / CopperHDF";
        if (_startupDiagnostics.Enabled) StatusText += " · Startup diagnostics";
    }
#if LOCAL_LATENCY || COPPERSCREEN_LIVE_PROBE
#if LOCAL_LATENCY
    internal LocalPrediction? Prediction { get; }
#else
    internal LivePrediction? Prediction { get; }
#endif
    internal int ProbeOverscan => RightOverscanSamples;
    private void ApplyInput(short dx = 0, short dy = 0)
    {
        var input = new LightweightInputState((byte)(_joystick0 | (_inputOptions.IsMousePort(0) ? 0 : 128)),
            _joystick1, (byte)(_mouseButtons | (_fireFrames > 0 ? 1 : 0)), dx, dy, 0);
        Prediction?.Input(input);
        _machine.SubmitInput(input);
    }
#else
    private void ApplyInput(short dx = 0, short dy = 0)
        => _machine.SubmitInput(new((byte)(_joystick0 | (_inputOptions.IsMousePort(0) ? 0 : 128)),
            _joystick1, (byte)(_mouseButtons | (_fireFrames > 0 ? 1 : 0)), dx, dy, 0));
#endif
    public void MoveMousePort(int x, int y)
    {
        if (!_inputOptions.IsMousePort(0)) return;
        // Relative counters wrap at eight bits; reducing large host deltas preserves that result.
        ApplyInput(unchecked((short)x), unchecked((short)y));
    }
    // CopperStart-only absolute cursor hints. MainWindow separately submits relative
    // hardware deltas; applying both would double movement on a native-ROM machine.
    public void SetMousePortPosition(int x, int y) { }
    public void SetMousePresentationPosition(int x, int y) { }
    public void SetMouseButtons(bool primary, bool secondary)
    { _mouseButtons = (byte)((primary ? 1 : 0) | (secondary ? 2 : 0)); ApplyInput(); }
    public void PulsePrimaryFire(int frames) { _fireFrames = Math.Max(0, frames); ApplyInput(); }
    public void SetJoystickPort(bool up, bool down, bool left, bool right, bool primary, bool secondary)
        => SetJoystickPort(_inputOptions.JoystickPortIndex, up, down, left, right, primary, secondary);
    public void SetJoystickPort(int port, bool up, bool down, bool left, bool right, bool primary, bool secondary)
    {
        SetJoystickActions(port, (CopperScreenJoystickActions)((up ? 1 : 0) | (down ? 2 : 0) | (left ? 4 : 0) |
            (right ? 8 : 0) | (primary ? 16 : 0) | (secondary ? 32 : 0)));
    }
    public void SetInputOptions(CopperScreenInputOptions options)
    {
        ValidateInput(options);
        _inputOptions = options;
        _joystick0 = _joystick1 = _mouseButtons = 0;
        ApplyInput();
        if (IsCd32) UpdateCd32Pads();
    }

    public void SetJoystickActions(int port, CopperScreenJoystickActions actions)
    {
        if ((uint)port > 1) throw new ArgumentOutOfRangeException(nameof(port));
        var joystick = (byte)((int)actions & 63);
        if (port == 0) _joystick0 = joystick; else _joystick1 = joystick;
        ApplyInput();
        if (IsCd32) UpdateCd32Pad(port, actions);
    }

    private void UpdateCd32Pads()
    {
        UpdateCd32Pad(0, (CopperScreenJoystickActions)_joystick0);
        UpdateCd32Pad(1, (CopperScreenJoystickActions)_joystick1);
    }

    internal static LightweightCd32Buttons Cd32Buttons(CopperScreenJoystickActions actions)
    {
        var buttons = LightweightCd32Buttons.None;
        if ((actions & CopperScreenJoystickActions.Fire) != 0) buttons |= LightweightCd32Buttons.Red;
        if ((actions & CopperScreenJoystickActions.SecondFire) != 0) buttons |= LightweightCd32Buttons.Blue;
        if ((actions & CopperScreenJoystickActions.Green) != 0) buttons |= LightweightCd32Buttons.Green;
        if ((actions & CopperScreenJoystickActions.Yellow) != 0) buttons |= LightweightCd32Buttons.Yellow;
        if ((actions & CopperScreenJoystickActions.Play) != 0) buttons |= LightweightCd32Buttons.Play;
        if ((actions & CopperScreenJoystickActions.Reverse) != 0) buttons |= LightweightCd32Buttons.Reverse;
        if ((actions & CopperScreenJoystickActions.Forward) != 0) buttons |= LightweightCd32Buttons.Forward;
        return buttons;
    }

    private void UpdateCd32Pad(int port, CopperScreenJoystickActions actions)
        => _machine.SetCd32PadButtons(port, _inputOptions.IsMousePort(port) ? null : Cd32Buttons(actions));

    public void SetPresentationOptions(CopperScreenPresentationOptions options) { /* Host presenter owns these options. */ }
    public void KeyDown(AmigaRawKey key)
    {
#if LOCAL_LATENCY || COPPERSCREEN_LIVE_PROBE
        Prediction?.RejectKeyboard();
#endif
        _machine.SetKeyState((byte)key, true);
    }
    public void KeyUp(AmigaRawKey key) => _machine.SetKeyState((byte)key, false);
    public bool ConsumeCopperBenchRequest() => false;
    public bool LaunchCopperBenchPath(string path, out string message)
    { message = "Legacy CopperBench host services are unavailable. Standalone CopperStart uses guest floppy services only."; return Reject(message); }
    public void QueueHostClipboardText(string text) => SetStatusText("Host clipboard integration is unavailable.");
    public void QueueHostClipboardImage(ClipboardImage image) => SetStatusText("Host clipboard integration is unavailable.");
    public bool TryTakeHostClipboardText(out string text) { text = string.Empty; return false; }
    public bool TryTakeHostClipboardImage(out ClipboardImage? image) { image = null; return false; }
    public void SavePersistentStorage()
    {
        _machine.FlushPersistentStorage();
        if (_privateState) return;
        if (_cd32NvramPath is { } nvramPath)
        {
            var image = _machine.GetCd32NvramForSave(out bool changed);
            if (changed)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(nvramPath)!);
                CopperScreenAtomicFile.Write(nvramPath, image.Span, overwrite: true);
                _machine.MarkCd32NvramSaved();
            }
        }
        if (_workspace == null) return;
        var paused = IsPaused;
        try
        {
            IsPaused = false;
            for (var n = 0; n < 6000; n++)
            {
                if (_workspace.Checkpoint(_machine)) return;
                if (_faulted) break;
                RenderNextFrame(Framebuffer);
            }
            throw new IOException("CopperOS disk activity did not finish. The last complete workspace is retained; keep the app open and retry after the guest finishes writing.");
        }
        finally { IsPaused = paused; }
    }
    public void Dispose()
    {
#if LOCAL_LATENCY || COPPERSCREEN_LIVE_PROBE
        Prediction?.Dispose();
#endif
        if (_disposed) return;
        // On failure retain both machine and lease so callers can retry/export.
        if (!_discardWorkspaceChanges) SavePersistentStorage();
        try { _machine.Dispose(); }
        finally { _workspace?.Dispose(); _disposed = true; }
    }
}
