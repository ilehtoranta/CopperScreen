/*
 * Copyright (C) 2026 Ilkka Lehtoranta
 * SPDX-License-Identifier: MIT
 */


namespace CopperScreen;

internal sealed class CopperScreenStartupOptions
{
	private CopperScreenStartupOptions(
		CopperScreenProfile profile,
		string? diskPath,
		string?[] driveDiskPaths,
		bool?[] driveWriteProtected,
		IReadOnlyList<CopperScreenHardfileSettings> hardDrives,
		string? kickstartRomPath,
		M68kBackendKind? cpuBackendOverride,
		bool copperQuiescentFastPath,
		bool copperQuiescentFastPathVerify,
		bool copperQuiescentDiagnostics,
		bool deferredCpuBusBatch,
		bool deferredCpuBusBatchConfigured,
		bool deferredCpuChipWriteJournal,
		bool deferredCpuChipWriteJournalConfigured,
		bool deferredCpuChipReadSegments,
		bool deferredCpuChipReadSegmentsConfigured,
		bool deferredCpuCustomPointerWrites,
		bool deferredCpuCustomPointerWritesConfigured,
		bool deferredCpuCustomCompositionWrites,
		bool deferredCpuCustomCompositionWritesConfigured,
		bool cpuWaitSlotReference,
		bool hardwareSpecialization,
		FloppyDriveAudioOptions floppyDriveAudio,
		CopperScreenInputOptions input,
		string baseDirectory,
		bool hasExplicitProfile,
		string? error,
		bool deferredCpuChipInstructionFetchBatch = false,
		bool deferredCpuChipInstructionFetchBatchConfigured = false,
		bool deferredCpuChipInstructionFetchShadow = false,
		bool deferredCpuChipInstructionFetchShadowConfigured = false,
		AgnusBusArbitrationMode agnusBusArbitration = AgnusBusArbitrationMode.Legacy,
        CopperScreenEngine engine = CopperScreenEngine.Lightweight,
        IReadOnlyList<CopperMod.Amiga.Lightweight.LightweightHostDirectoryConfiguration>? hostDirectories = null)
	{
		Profile = profile;
		DiskPath = diskPath;
		DriveDiskPaths = driveDiskPaths;
		DriveWriteProtected = driveWriteProtected;
        HardDrives = hardDrives;
        HostDirectories = (hostDirectories ?? profile.HostDirectories).Select(m => m with { Path = ResolveOptionalPath(m.Path, baseDirectory) ?? m.Path }).ToArray();
		KickstartRomPath = kickstartRomPath;
		CpuBackendOverride = cpuBackendOverride;
		CopperQuiescentFastPath = copperQuiescentFastPath;
		CopperQuiescentFastPathVerify = copperQuiescentFastPathVerify;
		CopperQuiescentDiagnostics = copperQuiescentDiagnostics;
		DeferredCpuBusBatch = deferredCpuBusBatch;
		DeferredCpuBusBatchConfigured = deferredCpuBusBatchConfigured;
		DeferredCpuChipWriteJournal = deferredCpuChipWriteJournal;
		DeferredCpuChipWriteJournalConfigured = deferredCpuChipWriteJournalConfigured;
		DeferredCpuChipReadSegments = deferredCpuChipReadSegments;
		DeferredCpuChipReadSegmentsConfigured = deferredCpuChipReadSegmentsConfigured;
		DeferredCpuCustomPointerWrites = deferredCpuCustomPointerWrites;
		DeferredCpuCustomPointerWritesConfigured = deferredCpuCustomPointerWritesConfigured;
		DeferredCpuCustomCompositionWrites = deferredCpuCustomCompositionWrites;
		DeferredCpuCustomCompositionWritesConfigured = deferredCpuCustomCompositionWritesConfigured;
		CpuWaitSlotReference = cpuWaitSlotReference;
		HardwareSpecialization = hardwareSpecialization;
		FloppyDriveAudio = floppyDriveAudio;
		Input = input;
		BaseDirectory = baseDirectory;
		HasExplicitProfile = hasExplicitProfile;
		Error = error;
		DeferredCpuChipInstructionFetchBatch = deferredCpuChipInstructionFetchBatch;
		DeferredCpuChipInstructionFetchBatchConfigured = deferredCpuChipInstructionFetchBatchConfigured;
		DeferredCpuChipInstructionFetchShadow = deferredCpuChipInstructionFetchShadow;
		DeferredCpuChipInstructionFetchShadowConfigured = deferredCpuChipInstructionFetchShadowConfigured;
		AgnusBusArbitration = agnusBusArbitration;
		Engine = engine;
	}

	public CopperScreenProfile Profile { get; }

	public CopperScreenEngine Engine { get; }
	internal bool? LowLatencyOverride { get; private init; }
    internal bool WhdLoadFull { get; private init; }

	public string? DiskPath { get; }

	public string?[] DriveDiskPaths { get; }

	public bool?[] DriveWriteProtected { get; }

    internal CopperScreenGameEntry? FloppyGame { get; set; }
    public IReadOnlyList<CopperScreenHardfileSettings> HardDrives { get; }
    public IReadOnlyList<CopperMod.Amiga.Lightweight.LightweightHostDirectoryConfiguration> HostDirectories { get; }

	public string? KickstartRomPath { get; }

	public M68kBackendKind? CpuBackendOverride { get; }

	public bool CopperQuiescentFastPath { get; }

	public bool CopperQuiescentFastPathVerify { get; }

	public bool CopperQuiescentDiagnostics { get; }

	public bool DeferredCpuBusBatch { get; }

	public bool DeferredCpuBusBatchConfigured { get; }

	public bool DeferredCpuChipWriteJournal { get; }

	public bool DeferredCpuChipWriteJournalConfigured { get; }

	public bool DeferredCpuChipReadSegments { get; }

	public bool DeferredCpuChipReadSegmentsConfigured { get; }

	public bool DeferredCpuChipInstructionFetchBatch { get; }

	public bool DeferredCpuChipInstructionFetchBatchConfigured { get; }

	public bool DeferredCpuChipInstructionFetchShadow { get; }

	public bool DeferredCpuChipInstructionFetchShadowConfigured { get; }

	public AgnusBusArbitrationMode AgnusBusArbitration { get; }

	public bool DeferredCpuCustomPointerWrites { get; }

	public bool DeferredCpuCustomPointerWritesConfigured { get; }

	public bool DeferredCpuCustomCompositionWrites { get; }

	public bool DeferredCpuCustomCompositionWritesConfigured { get; }

	public bool CpuWaitSlotReference { get; }

	public bool HardwareSpecialization { get; }

	public FloppyDriveAudioOptions FloppyDriveAudio { get; }

	public CopperScreenInputOptions Input { get; }

	public string BaseDirectory { get; }

	public bool HasExplicitProfile { get; }

	public string? Error { get; }

	internal static CopperScreenStartupOptions FromSettings(
		CopperScreenProfile profile,
		string?[] driveDiskPaths,
		bool?[] driveWriteProtected,
		string? kickstartRomPath,
		M68kBackendKind? cpuBackendOverride,
		FloppyDriveAudioOptions floppyDriveAudio,
		CopperScreenInputOptions input,
		string baseDirectory,
		bool hasExplicitProfile = true,
		string? error = null,
		bool copperQuiescentFastPath = false,
		bool copperQuiescentFastPathVerify = false,
		bool copperQuiescentDiagnostics = false,
		bool deferredCpuBusBatch = false,
		bool deferredCpuChipWriteJournal = false,
		bool deferredCpuChipReadSegments = false,
		bool deferredCpuChipInstructionFetchBatch = false,
		bool deferredCpuChipInstructionFetchShadow = false,
		bool deferredCpuCustomPointerWrites = false,
		bool deferredCpuCustomCompositionWrites = false,
		bool cpuWaitSlotReference = false,
		bool hardwareSpecialization = true,
		AgnusBusArbitrationMode agnusBusArbitration = AgnusBusArbitrationMode.Legacy,
		CopperScreenEngine engine = CopperScreenEngine.Lightweight,
		bool whdLoadFull = false)
	{
		var normalizedDriveDiskPaths = NormalizeDrivePaths(driveDiskPaths, baseDirectory);
		var normalizedWriteProtected = NormalizeDriveWriteProtected(driveWriteProtected);
		var normalizedHardDrives = NormalizeHardDrivePaths(profile.HardDrives, baseDirectory);
		return new CopperScreenStartupOptions(
			profile,
			normalizedDriveDiskPaths[0],
			normalizedDriveDiskPaths,
			normalizedWriteProtected,
			normalizedHardDrives,
			profile.KickstartSource == CopperScreenKickstartSource.MinimalDiskBoot ? null : ResolveRomPath(kickstartRomPath ?? profile.KickstartRomPath, baseDirectory),
			cpuBackendOverride,
			copperQuiescentFastPath,
			copperQuiescentFastPathVerify,
			copperQuiescentDiagnostics,
			deferredCpuBusBatch,
			deferredCpuBusBatch,
			deferredCpuChipWriteJournal,
			deferredCpuChipWriteJournal,
			deferredCpuChipReadSegments,
			deferredCpuChipReadSegments,
			deferredCpuCustomPointerWrites,
			deferredCpuCustomPointerWrites,
			deferredCpuCustomCompositionWrites,
			deferredCpuCustomCompositionWrites,
			cpuWaitSlotReference,
			hardwareSpecialization,
			floppyDriveAudio,
			input,
			baseDirectory,
			hasExplicitProfile,
			error,
			deferredCpuChipInstructionFetchBatch,
			deferredCpuChipInstructionFetchBatch,
			deferredCpuChipInstructionFetchShadow,
			deferredCpuChipInstructionFetchShadow,
			agnusBusArbitration, engine) { WhdLoadFull = whdLoadFull };
	}

	public static CopperScreenStartupOptions Default(string baseDirectory, string? userDataDirectory = null)
	{
		var profile = CopperScreenProfile.LoadDefault(baseDirectory, out var error, userDataDirectory: userDataDirectory);
		var driveDiskPaths = CreateDriveDiskPathArray(profile, null, baseDirectory);
		return FromSettings(
			profile,
			driveDiskPaths,
			CreateDriveWriteProtectedArray(profile),
			profile.KickstartRomPath,
			null,
			profile.FloppyDriveAudio,
			profile.Input,
			baseDirectory,
			hasExplicitProfile: false,
			error: error);
	}

	public static CopperScreenStartupOptions Parse(string[]? args, string baseDirectory,
		CopperScreenEngine defaultEngine = CopperScreenEngine.Lightweight, string? userDataDirectory = null)
	{
		var startupArgs = args ?? Array.Empty<string>();
		// Direct Legacy APIs retain their historical profile; application startup
		// always defaults to Lightweight, regardless of the requested hardware.
		var profile = CopperScreenProfile.LoadDefault(baseDirectory, out var defaultProfileError,
			defaultEngine == CopperScreenEngine.Legacy ? "expanded-m68040-kickstart-rom" : CopperScreenProfile.DefaultProfileId, userDataDirectory);
		var error = defaultProfileError;
        bool? lowLatency = null;
		var profileExplicit = false;
		string? diskPath = null;
        string? copperOsSeed = null, copperOsWorkspace = null;
		string? kickstartRomPath = null;
		M68kBackendKind? cpuBackendOverride = null;
		var copperQuiescentFastPath = false;
		var copperQuiescentFastPathVerify = false;
		var copperQuiescentDiagnostics = false;
		var deferredCpuBusBatch = false;
		var deferredCpuBusBatchConfigured = false;
		var deferredCpuChipWriteJournal = false;
		var deferredCpuChipWriteJournalConfigured = false;
		var deferredCpuChipReadSegments = false;
		var deferredCpuChipReadSegmentsConfigured = false;
		var deferredCpuChipInstructionFetchBatch = false;
		var deferredCpuChipInstructionFetchBatchConfigured = false;
		var deferredCpuChipInstructionFetchShadow = false;
		var deferredCpuChipInstructionFetchShadowConfigured = false;
		var agnusBusArbitration = AgnusBusArbitrationMode.Legacy;
		var engine = defaultEngine;
		var deferredCpuCustomPointerWrites = false;
		var deferredCpuCustomPointerWritesConfigured = false;
		var deferredCpuCustomCompositionWrites = false;
		var deferredCpuCustomCompositionWritesConfigured = false;
		var cpuWaitSlotReference = false;
        var hardwareSpecialization = true;
        var hostDirectories = new List<CopperMod.Amiga.Lightweight.LightweightHostDirectoryConfiguration>();
        var hostBootPriorities = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
		bool? floppySoundsEnabledOverride = null;
		FloppyDriveAudioMode? floppySoundModeOverride = null;
		string? floppySoundPackOverride = null;
		float? floppySoundVolumeOverride = null;
		var hardDriveOverrides = new List<CopperScreenHardfileSettings>();

		for (var i = 0; i < startupArgs.Length; i++)
		{
			var arg = startupArgs[i];
			if (string.IsNullOrWhiteSpace(arg))
			{
				continue;
			}

            if (arg is "--copperos" or "--copperos-workspace")
            {
                if (i + 1 >= startupArgs.Length) { error ??= arg + " requires a value."; break; }
                if (arg == "--copperos") copperOsSeed = startupArgs[++i];
                else copperOsWorkspace = startupArgs[++i];
                continue;
            }
            if (arg is "--host-dir" or "--host-dir-rw")
            {
                if (i + 3 >= startupArgs.Length) { error ??= "--host-dir requires device, volume and folder path."; break; }
                var mount = new CopperMod.Amiga.Lightweight.LightweightHostDirectoryConfiguration(startupArgs[++i], startupArgs[++i], startupArgs[++i], arg == "--host-dir");
                try { mount.Validate(); hostDirectories.Add(mount); } catch (ArgumentException ex) { error ??= ex.Message; }
                continue;
            }
            if (arg == "--host-dir-boot-priority")
            {
                if (i + 2 >= startupArgs.Length) { error ??= "--host-dir-boot-priority requires device and priority."; break; }
                var device = startupArgs[++i];
                if (!int.TryParse(startupArgs[++i], out var priority) || priority is < -127 or > 127)
                    error ??= "Shared-folder boot priority must be from -127 to 127.";
                else hostBootPriorities[device] = priority;
                continue;
            }
            if (TryReadOptionValue(startupArgs, ref i, arg, "--latency-mode", null, out var latency))
            {
                if (latency == "standard") lowLatency = false;
                else if (latency == "low") lowLatency = true;
                else error ??= "Use --latency-mode standard or low.";
                continue;
            }
            if (TryReadOptionValue(startupArgs, ref i, arg, "--engine", null, out var engineValue))
			{
				engine = engineValue?.ToLowerInvariant() switch
				{
					"legacy" => CopperScreenEngine.Legacy,
					"lightweight" => CopperScreenEngine.Lightweight,
					_ => (CopperScreenEngine)(-1)
				};
				continue;
			}

			if (TryReadOptionValue(startupArgs, ref i, arg, "--profile", "-p", out var profileValue))
			{
				if (!CopperScreenProfile.TryLoad(profileValue, baseDirectory, out profile, out var profileError, userDataDirectory))
				{
					error ??= profileError;
				}
				else if (error == defaultProfileError)
				{
					error = null;
				}

				profileExplicit = true;
				continue;
			}

			if (TryReadOptionValue(startupArgs, ref i, arg, "--kickstart", "--kickstart-rom", out var romValue) ||
				TryReadOptionValue(startupArgs, ref i, arg, "--rom", null, out romValue))
			{
				kickstartRomPath = ResolveOptionalPath(romValue, baseDirectory);
				continue;
			}

			if (TryReadOptionValue(startupArgs, ref i, arg, "--cpu", null, out var cpuBackendValue))
			{
				try
				{
					cpuBackendOverride = CopperScreenProfile.ParseCpuBackend(cpuBackendValue);
				}
				catch (InvalidOperationException ex)
				{
					error ??= ex.Message;
				}

				continue;
			}

			if (IsOption(arg, "--jit"))
			{
				error ??= "The --jit option is not yet benchmark-stable. Use --cpu accurateM68000.";
				continue;
			}

			if (IsOption(arg, "--copper-quiescence-fastpath"))
			{
				copperQuiescentFastPath = true;
				continue;
			}

			if (IsOption(arg, "--copper-quiescence-fastpath-verify"))
			{
				copperQuiescentFastPath = true;
				copperQuiescentFastPathVerify = true;
				continue;
			}

			if (IsOption(arg, "--copper-quiescence-diagnostics"))
			{
				copperQuiescentDiagnostics = true;
				continue;
			}

			if (IsOption(arg, "--cpu-deferred-bus-batch"))
			{
				deferredCpuBusBatch = true;
				deferredCpuBusBatchConfigured = true;
				continue;
			}

			if (IsOption(arg, "--no-cpu-deferred-bus-batch"))
			{
				deferredCpuBusBatch = false;
				deferredCpuBusBatchConfigured = true;
				continue;
			}

			if (IsOption(arg, "--cpu-deferred-chip-instruction-fetch-batch"))
			{
				deferredCpuChipInstructionFetchBatch = true;
				deferredCpuChipInstructionFetchBatchConfigured = true;
				continue;
			}

			if (IsOption(arg, "--no-cpu-deferred-chip-instruction-fetch-batch"))
			{
				deferredCpuChipInstructionFetchBatch = false;
				deferredCpuChipInstructionFetchBatchConfigured = true;
				continue;
			}

			if (IsOption(arg, "--cpu-deferred-chip-instruction-fetch-shadow"))
			{
				deferredCpuChipInstructionFetchShadow = true;
				deferredCpuChipInstructionFetchShadowConfigured = true;
				continue;
			}

			if (IsOption(arg, "--no-cpu-deferred-chip-instruction-fetch-shadow"))
			{
				deferredCpuChipInstructionFetchShadow = false;
				deferredCpuChipInstructionFetchShadowConfigured = true;
				continue;
			}

			if (IsOption(arg, "--agnus-slot-kernel"))
			{
				agnusBusArbitration = AgnusBusArbitrationMode.SlotKernel;
				continue;
			}

			if (IsOption(arg, "--agnus-legacy"))
			{
				agnusBusArbitration = AgnusBusArbitrationMode.ForcedLegacy;
				continue;
			}

			if (IsOption(arg, "--cpu-deferred-chip-read-segments"))
			{
				deferredCpuChipReadSegments = true;
				deferredCpuChipReadSegmentsConfigured = true;
				continue;
			}

			if (IsOption(arg, "--no-cpu-deferred-chip-read-segments"))
			{
				deferredCpuChipReadSegments = false;
				deferredCpuChipReadSegmentsConfigured = true;
				continue;
			}

			if (IsOption(arg, "--cpu-deferred-chip-write-journal"))
			{
				deferredCpuChipWriteJournal = true;
				deferredCpuChipWriteJournalConfigured = true;
				continue;
			}

			if (IsOption(arg, "--no-cpu-deferred-chip-write-journal"))
			{
				deferredCpuChipWriteJournal = false;
				deferredCpuChipWriteJournalConfigured = true;
				continue;
			}

			if (IsOption(arg, "--cpu-deferred-custom-pointer-writes"))
			{
				deferredCpuCustomPointerWrites = true;
				deferredCpuCustomPointerWritesConfigured = true;
				continue;
			}

			if (IsOption(arg, "--no-cpu-deferred-custom-pointer-writes"))
			{
				deferredCpuCustomPointerWrites = false;
				deferredCpuCustomPointerWritesConfigured = true;
				continue;
			}

			if (IsOption(arg, "--cpu-deferred-custom-composition-writes"))
			{
				deferredCpuCustomCompositionWrites = true;
				deferredCpuCustomCompositionWritesConfigured = true;
				continue;
			}

			if (IsOption(arg, "--no-cpu-deferred-custom-composition-writes"))
			{
				deferredCpuCustomCompositionWrites = false;
				deferredCpuCustomCompositionWritesConfigured = true;
				continue;
			}

			if (IsOption(arg, "--cpu-wait-slot-reference"))
			{
				cpuWaitSlotReference = true;
				continue;
			}

			if (IsOption(arg, "--hardware-specialization") ||
				IsOption(arg, "--hw-specialization"))
			{
				hardwareSpecialization = true;
				continue;
			}

			if (IsOption(arg, "--jit-m68040") ||
				IsOption(arg, "--jit-68040") ||
				IsOption(arg, "--m68040-jit"))
			{
				cpuBackendOverride = M68kBackendKind.JitM68040;
				continue;
			}

			if (IsOption(arg, "--m68020") || IsOption(arg, "--68020"))
			{
				cpuBackendOverride = M68kBackendKind.AccurateM68020;
				continue;
			}

			if (IsOption(arg, "--m68ec020") || IsOption(arg, "--68ec020"))
			{
				cpuBackendOverride = M68kBackendKind.AccurateM68EC020;
				continue;
			}

			if (IsOption(arg, "--m68030") || IsOption(arg, "--68030"))
			{
				cpuBackendOverride = M68kBackendKind.AccurateM68030;
				continue;
			}

			if (IsOption(arg, "--m68040") || IsOption(arg, "--68040"))
			{
				cpuBackendOverride = M68kBackendKind.AccurateM68040;
				continue;
			}

			if (TryReadOptionValue(startupArgs, ref i, arg, "--floppy-sounds", null, out var floppySoundsValue))
			{
				if (TryParseOnOff(floppySoundsValue, out var enabled))
				{
					floppySoundsEnabledOverride = enabled;
				}
				else
				{
					error ??= $"Unsupported floppy sound setting '{floppySoundsValue}'. Use on or off.";
				}

				continue;
			}

			if (TryReadOptionValue(startupArgs, ref i, arg, "--floppy-sound-pack", null, out var floppySoundPack))
			{
				floppySoundPackOverride = floppySoundPack;
				continue;
			}

			if (TryReadOptionValue(startupArgs, ref i, arg, "--floppy-sound-mode", null, out var floppySoundMode))
			{
				if (FloppyDriveAudioOptions.TryParseMode(floppySoundMode, out var mode))
				{
					floppySoundModeOverride = mode;
				}
				else
				{
					error ??= $"Unsupported floppy sound mode '{floppySoundMode}'. Use synthetic or samples.";
				}

				continue;
			}

			if (TryReadOptionValue(startupArgs, ref i, arg, "--floppy-sound-volume", null, out var floppySoundVolume))
			{
				if (float.TryParse(floppySoundVolume, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var volume))
				{
					floppySoundVolumeOverride = FloppyDriveAudioOptions.ClampVolume(volume);
				}
				else
				{
					error ??= $"Unsupported floppy sound volume '{floppySoundVolume}'.";
				}

				continue;
			}

            if (TryReadOptionValue(startupArgs, ref i, arg, "--hdf-rdb", null, out var rdbPath) ||
                TryReadOptionValue(startupArgs, ref i, arg, "--hdf-rdb-writable", null, out rdbPath))
            {
                if (string.IsNullOrWhiteSpace(rdbPath) || rdbPath.StartsWith("--", StringComparison.Ordinal))
                { error ??= "--hdf-rdb requires an existing RDB image path."; continue; }
                hardDriveOverrides.Add(new(hardDriveOverrides.Count,
                    ResolveOptionalPath(rdbPath, baseDirectory) ?? rdbPath,
                    !arg.StartsWith("--hdf-rdb-writable", StringComparison.OrdinalIgnoreCase), 0,
                    AmigaHardfileMountMode.RigidDiskBlock));
                continue;
            }
            if (arg is "--hdf-ffs" or "--hdf-ffs-writable")
            {
                if (i + 2 >= startupArgs.Length) { error ??= arg + " requires an image path and DEVICE:HEADS:BLOCKS-PER-TRACK:FIRST-CYLINDER:LAST-CYLINDER."; break; }
                var path = startupArgs[++i];
                var geometry = startupArgs[++i];
                try { hardDriveOverrides.Add(CopperScreenHardfileSettings.Ffs(hardDriveOverrides.Count,
                    ResolveOptionalPath(path, baseDirectory) ?? path, arg != "--hdf-ffs-writable", geometry)); }
                catch (ArgumentException ex) { error ??= ex.Message; }
                continue;
            }
			if (TryReadOptionValue(startupArgs, ref i, arg, "--hdf", null, out var hardfileValue) ||
				TryReadOptionValue(startupArgs, ref i, arg, "--hardfile", null, out hardfileValue) ||
                TryReadOptionValue(startupArgs, ref i, arg, "--hdf-writable", null, out hardfileValue) ||
                TryReadOptionValue(startupArgs, ref i, arg, "--hardfile-writable", null, out hardfileValue))
			{
				hardDriveOverrides.Add(new CopperScreenHardfileSettings(
					hardDriveOverrides.Count,
					ResolveOptionalPath(hardfileValue, baseDirectory) ?? hardfileValue,
					ReadOnly: arg.StartsWith("--hdf-writable", StringComparison.OrdinalIgnoreCase) || arg.StartsWith("--hardfile-writable", StringComparison.OrdinalIgnoreCase) ? false : true,
					CreateSizeBytes: 0));
				continue;
			}

			if (TryReadOptionValue(startupArgs, ref i, arg, "--hdf-readonly", null, out var readonlyHardfileValue) ||
				TryReadOptionValue(startupArgs, ref i, arg, "--hardfile-readonly", null, out readonlyHardfileValue))
			{
				hardDriveOverrides.Add(new CopperScreenHardfileSettings(
					hardDriveOverrides.Count,
					ResolveOptionalPath(readonlyHardfileValue, baseDirectory) ?? readonlyHardfileValue,
					ReadOnly: true,
					CreateSizeBytes: 0));
				continue;
			}

			if (IsOption(arg, "--real-kickstart"))
			{
				if (!CopperScreenProfile.TryLoadWithKickstartSource(
					profile,
					CopperScreenKickstartSource.Kickstart13Rom,
					baseDirectory,
					out profile,
					out var profileError, userDataDirectory))
				{
					error ??= profileError;
				}
				else if (error == defaultProfileError)
				{
					error = null;
				}

				profileExplicit = true;
				continue;
			}

			if (IsOption(arg, "--minimal-disk-boot"))
			{
				if (!CopperScreenProfile.TryLoad("minimal-disk-boot", baseDirectory, out profile, out error, userDataDirectory)) break;
				profileExplicit = true;
				continue;
			}
			if (IsOption(arg, "--copperstart"))
			{
				if (!CopperScreenProfile.TryLoadWithKickstartSource(
					profile,
					CopperScreenKickstartSource.CopperStart,
					baseDirectory,
					out profile,
					out var profileError, userDataDirectory))
				{
					error ??= profileError;
				}
				else if (error == defaultProfileError)
				{
					error = null;
				}

				profileExplicit = true;
				continue;
			}

			if (arg.StartsWith("-", StringComparison.Ordinal))
			{
				error ??= $"Unknown CopperScreen option '{arg}'.";
				continue;
			}

			// A profile followed by a disk image is the compact command-line form used
			// by file associations and launchers.  Resolve profiles before media so a
			// JSON profile is not silently discarded as an unsupported disk image.
			if (!profileExplicit &&
				CopperScreenProfile.TryLoad(arg, baseDirectory, out var positionalProfile, out _, userDataDirectory))
			{
				profile = positionalProfile;
				profileExplicit = true;
				if (error == defaultProfileError)
				{
					error = null;
				}

				continue;
			}

			if (diskPath == null)
			{
				diskPath = ResolveExistingFile(arg, baseDirectory);
			}
		}

		if (kickstartRomPath != null && !profileExplicit &&
			profile.Id != CopperScreenProfile.DefaultProfileId)
		{
			if (!CopperScreenProfile.TryLoadWithKickstartSource(
				profile,
				CopperScreenKickstartSource.Kickstart13Rom,
				baseDirectory,
				out profile,
				out var profileError, userDataDirectory))
			{
				error ??= profileError;
			}
			else if (error == defaultProfileError)
			{
				error = null;
			}
		}
		else if (kickstartRomPath != null && !profile.UsesKickstartRom)
		{
			error ??= profile.KickstartSource == CopperScreenKickstartSource.MinimalDiskBoot
				? "Choose either the bundled CopperStart Mini ROM or the supplied Kickstart ROM."
				: "A Kickstart ROM path was supplied with a CopperStart profile.";
		}

        var managedCopperOs = copperOsSeed != null || copperOsWorkspace != null;
        if (!managedCopperOs && kickstartRomPath != null &&
            profile.KickstartSource is (CopperScreenKickstartSource.KickstartRom or CopperScreenKickstartSource.Kickstart13Rom or CopperScreenKickstartSource.Kickstart31Rom) &&
            CopperScreenDiskImageArchive.DiskPathExists(kickstartRomPath))
        {
            try
            {
                var bytes = CopperScreenKickstartRomArchive.ReadRomImage(kickstartRomPath,
                    CopperScreenKickstartSource.KickstartRom, profile.KickstartVersion);
                if (CopperScreenRomIdentity.IdentifyFirmware(kickstartRomPath, bytes) is { IsCopperStart: true } image)
                    profile = CopperScreenLaunchWorkflow.SelectCopperStart(CopperScreenSettingsDraft.FromProfile(profile), image).ToProfile();
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or InvalidOperationException or NotSupportedException)
            { error ??= ex.Message; }
        }
        if (managedCopperOs)
        {
            try
            {
                if (engine != CopperScreenEngine.Lightweight) throw new NotSupportedException("CopperOS storage requires the standard engine.");
                if (!CopperScreenProfile.TryLoadWithKickstartSource(profile, CopperScreenKickstartSource.CopperStart,
                    baseDirectory, out profile, out var osProfileError, userDataDirectory)) throw new InvalidOperationException(osProfileError);
                if (error == defaultProfileError) error = null;
                if (error == null) diskPath = CopperOsWorkspace.Prepare(CopperScreenUserData.GetDirectory(userDataDirectory),
                    copperOsWorkspace ?? "default", copperOsSeed == null ? null : Path.GetFullPath(copperOsSeed));
                profileExplicit = true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or NotSupportedException or System.Text.Json.JsonException)
            { error ??= ex.Message; }
        }

		var floppyDriveAudio = profile.FloppyDriveAudio.WithOverrides(
			floppySoundsEnabledOverride,
			floppySoundModeOverride,
			floppySoundPackOverride,
			floppySoundVolumeOverride);
		var driveDiskPaths = CreateDriveDiskPathArray(profile, diskPath, baseDirectory);
		var driveWriteProtected = CreateDriveWriteProtectedArray(profile);
        if (managedCopperOs) driveWriteProtected[0] = false;
		var hardDrives = hardDriveOverrides.Count == 0
			? NormalizeHardDrivePaths(profile.HardDrives, baseDirectory)
			: hardDriveOverrides;
		var resolvedKickstartRomPath = ResolveRomPath(kickstartRomPath ?? profile.KickstartRomPath, baseDirectory);
        if (hostDirectories.Count == 0) hostDirectories.AddRange(profile.HostDirectories);
        foreach (var (device, priority) in hostBootPriorities)
        {
            var index = hostDirectories.FindIndex(m => m.DeviceName.Equals(device, StringComparison.OrdinalIgnoreCase));
            if (index < 0) error ??= $"No shared folder named {device}.";
            else hostDirectories[index] = hostDirectories[index] with { BootPriority = priority };
        }
        if (hostDirectories.Select(m => m.DeviceName).Distinct(StringComparer.OrdinalIgnoreCase).Count() != hostDirectories.Count ||
            hostDirectories.Select(m => m.VolumeName).Distinct(StringComparer.OrdinalIgnoreCase).Count() != hostDirectories.Count)
            error ??= "Shared folders require unique device and volume names.";
		return new CopperScreenStartupOptions(
			profile,
			driveDiskPaths[0],
			driveDiskPaths,
			driveWriteProtected,
			hardDrives,
			resolvedKickstartRomPath,
			cpuBackendOverride,
			copperQuiescentFastPath,
			copperQuiescentFastPathVerify,
			copperQuiescentDiagnostics,
			deferredCpuBusBatch,
			deferredCpuBusBatchConfigured,
			deferredCpuChipWriteJournal,
			deferredCpuChipWriteJournalConfigured,
			deferredCpuChipReadSegments,
			deferredCpuChipReadSegmentsConfigured,
			deferredCpuCustomPointerWrites,
			deferredCpuCustomPointerWritesConfigured,
			deferredCpuCustomCompositionWrites,
			deferredCpuCustomCompositionWritesConfigured,
			cpuWaitSlotReference,
			hardwareSpecialization,
			floppyDriveAudio,
			profile.Input,
			baseDirectory,
			profileExplicit,
			error,
			deferredCpuChipInstructionFetchBatch,
			deferredCpuChipInstructionFetchBatchConfigured,
			deferredCpuChipInstructionFetchShadow,
			deferredCpuChipInstructionFetchShadowConfigured,
            agnusBusArbitration, engine, hostDirectories) { LowLatencyOverride = lowLatency };
	}

	private static string?[] CreateDriveDiskPathArray(CopperScreenProfile profile, string? diskPath, string baseDirectory)
	{
		var paths = new string?[4];
		if (profile.MediaDrives.Count > 0)
		{
			for (var i = 0; i < profile.MediaDrives.Count; i++)
			{
				var drive = profile.MediaDrives[i];
				if ((uint)drive.Index < (uint)paths.Length)
				{
					paths[drive.Index] = ResolveOptionalPath(drive.DiskPath, baseDirectory);
				}
			}
		}

		if (diskPath != null)
		{
			paths[0] = diskPath;
			PopulateArchiveDiskSetPaths(paths, diskPath);
		}

		return paths;
	}

	private static void PopulateArchiveDiskSetPaths(string?[] paths, string diskPath)
	{
		if (!CopperScreenDiskImageArchive.TryReadDiskSet(diskPath, out var diskSet, out _) ||
			diskSet == null ||
			diskSet.Entries.Count < 2)
		{
			return;
		}

		foreach (var assignment in diskSet.CreateDefaultAssignments())
		{
			if ((uint)assignment.DriveIndex >= (uint)paths.Length ||
				string.IsNullOrWhiteSpace(assignment.DiskPath))
			{
				continue;
			}

			if (assignment.DriveIndex != 0 && !string.IsNullOrWhiteSpace(paths[assignment.DriveIndex]))
			{
				continue;
			}

			paths[assignment.DriveIndex] = assignment.DiskPath;
		}
	}

	private static bool?[] CreateDriveWriteProtectedArray(CopperScreenProfile profile)
	{
		var writeProtected = new bool?[4];
		foreach (var drive in profile.MediaDrives)
		{
			if ((uint)drive.Index < (uint)writeProtected.Length)
			{
				writeProtected[drive.Index] = drive.WriteProtected;
			}
		}

		return writeProtected;
	}

	private static string?[] NormalizeDrivePaths(string?[] driveDiskPaths, string baseDirectory)
	{
		var paths = new string?[4];
		for (var i = 0; i < Math.Min(paths.Length, driveDiskPaths.Length); i++)
		{
			paths[i] = ResolveOptionalPath(driveDiskPaths[i], baseDirectory);
		}

		if (!string.IsNullOrWhiteSpace(paths[0]))
		{
			PopulateArchiveDiskSetPaths(paths, paths[0]!);
		}

		return paths;
	}

	private static bool?[] NormalizeDriveWriteProtected(bool?[] driveWriteProtected)
	{
		var values = new bool?[4];
		for (var i = 0; i < Math.Min(values.Length, driveWriteProtected.Length); i++)
		{
			values[i] = driveWriteProtected[i];
		}

		return values;
	}

	private static IReadOnlyList<CopperScreenHardfileSettings> NormalizeHardDrivePaths(
		IReadOnlyList<CopperScreenHardfileSettings> hardDrives,
		string baseDirectory)
	{
		if (hardDrives.Count == 0)
		{
			return Array.Empty<CopperScreenHardfileSettings>();
		}

		var normalized = new List<CopperScreenHardfileSettings>(hardDrives.Count);
		foreach (var drive in hardDrives)
		{
			var path = ResolveOptionalPath(drive.Path, baseDirectory) ?? Path.GetFullPath(Path.Combine(baseDirectory, drive.Path));
			normalized.Add(drive with { Path = path, SparseStorage = drive.SparseStorage ?? (drive.CreateSizeBytes > 0 && !File.Exists(path) ? true : null) });
		}

		return normalized;
	}

	private static bool TryParseOnOff(string value, out bool enabled)
	{
		switch (value.Trim().ToLowerInvariant())
		{
			case "on":
			case "true":
			case "1":
			case "yes":
			case "enabled":
				enabled = true;
				return true;
			case "off":
			case "false":
			case "0":
			case "no":
			case "disabled":
				enabled = false;
				return true;
			default:
				enabled = false;
				return false;
		}
	}

	private static bool TryReadOptionValue(
		string[] args,
		ref int index,
		string arg,
		string longName,
		string? shortName,
		out string value)
	{
		value = string.Empty;
		if (arg.StartsWith(longName + "=", StringComparison.OrdinalIgnoreCase))
		{
			value = arg[(longName.Length + 1)..];
			return true;
		}

		if (shortName != null && arg.StartsWith(shortName + "=", StringComparison.OrdinalIgnoreCase))
		{
			value = arg[(shortName.Length + 1)..];
			return true;
		}

		if (!IsOption(arg, longName) && (shortName == null || !IsOption(arg, shortName)))
		{
			return false;
		}

		if (index + 1 < args.Length)
		{
			index++;
			value = args[index];
		}

		return true;
	}

	private static bool IsOption(string arg, string option)
	{
		return string.Equals(arg, option, StringComparison.OrdinalIgnoreCase);
	}

	private static string? ResolveExistingFile(string path, string baseDirectory)
	{
		var resolved = ResolveOptionalPath(path, baseDirectory);
		return resolved != null && CopperScreenDiskImageArchive.DiskPathExists(resolved) ? resolved : null;
	}

	internal static string? ResolveOptionalPath(string? path, string baseDirectory)
	{
		if (string.IsNullOrWhiteSpace(path))
		{
			return null;
		}

		if (CopperScreenDiskImageArchive.TrySplitEntryPathRaw(path, out var archivePath, out var entryName))
		{
			var resolvedArchivePath = ResolvePlainOptionalPath(archivePath, baseDirectory);
			return resolvedArchivePath == null ? null : CopperScreenDiskImageArchive.CreateEntryPath(resolvedArchivePath, entryName);
		}

		return ResolvePlainOptionalPath(path, baseDirectory);
	}

	private static string? ResolvePlainOptionalPath(string path, string baseDirectory)
	{
		if (Path.IsPathFullyQualified(path))
		{
			return Path.GetFullPath(path);
		}

		foreach (var candidate in EnumerateRelativePathCandidates(path, baseDirectory))
		{
			if (File.Exists(candidate))
			{
				return Path.GetFullPath(candidate);
			}
		}

		return Path.GetFullPath(Path.Combine(baseDirectory, path));
	}

	private static string? ResolveRomPath(string? path, string baseDirectory)
	{
		if (string.IsNullOrWhiteSpace(path))
		{
			return null;
		}

		if (CopperScreenDiskImageArchive.TrySplitEntryPathRaw(path, out var archive, out var entry))
			return CopperScreenDiskImageArchive.CreateEntryPath(ResolvePlainOptionalPath(archive, baseDirectory)!, entry);

		if (Path.IsPathFullyQualified(path))
		{
			return Path.GetFullPath(path);
		}

		foreach (var candidate in EnumerateRelativePathCandidates(path, baseDirectory))
		{
			if (File.Exists(candidate))
			{
				return Path.GetFullPath(candidate);
			}
		}

		return Path.GetFullPath(Path.Combine(baseDirectory, path));
	}

	private static IEnumerable<string> EnumerateRelativePathCandidates(string path, string baseDirectory)
	{
		yield return Path.GetFullPath(path);
		yield return Path.GetFullPath(Path.Combine(baseDirectory, path));

		var directory = new DirectoryInfo(baseDirectory);
		while (directory != null)
		{
			yield return Path.Combine(directory.FullName, path);
			yield return Path.Combine(directory.FullName, "CopperScreen", path);
			directory = directory.Parent;
		}
	}
}
