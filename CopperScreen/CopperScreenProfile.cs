/*
 * Copyright (C) 2026 Ilkka Lehtoranta
 * SPDX-License-Identifier: MIT
 */

using System.Globalization;
using CopperMod.Amiga.Lightweight;
using System.Text.Json;
using ExecMemoryAllocatorKind = CopperScreen.CopperScreenMemoryAllocator;

namespace CopperScreen;

internal enum CopperScreenKickstartSource
{
	CopperStart,
	KickstartRom,
	Kickstart13Rom,
	DiagRom,
	Kickstart31Rom,
	MinimalDiskBoot
}

internal sealed class CopperScreenProfile
{
	// Default hardware matches the lightweight engine; other profiles remain explicit.
	public const string DefaultProfileId = "lightweight-a500-kickstart13";
	private const int Kilobyte = 1024;
	private static readonly JsonSerializerOptions JsonOptions = new()
	{
		AllowTrailingCommas = true,
		PropertyNameCaseInsensitive = true,
		ReadCommentHandling = JsonCommentHandling.Skip
	};

	private CopperScreenProfile(
		string id,
		string displayName,
		string description,
		AmigaChipset chipset,
		int chipRamSize,
		int expansionRamSize,
		uint expansionRamBase,
		int realFastRamSize,
		uint realFastRamBase,
		long rtgVramSize,
		bool rtcEnabled,
		int floppyDriveCount,
		M68kBackendKind cpuBackend,
		FloppyDriveAudioOptions floppyDriveAudio,
		CopperScreenKickstartSource kickstartSource,
		KickstartVersion kickstartVersion,
		string? kickstartRomPath,
		ExecMemoryAllocatorKind memoryAllocator,
		IReadOnlyList<CopperScreenMediaDriveSettings> mediaDrives,
		IReadOnlyList<CopperScreenHardfileSettings> hardDrives,
		CopperScreenInputOptions input,
		CopperScreenPresentationOptions presentationOptions,
		bool autoStartWorkbenchStartupSequence,
        string? configPath,
        IReadOnlyList<CopperMod.Amiga.Lightweight.LightweightHostDirectoryConfiguration>? hostDirectories = null,
        IReadOnlyList<LightweightFloppyDriveType>? floppyDriveTypes = null,
        CopperScreenStartupDiagnostics? startupDiagnostics = null,
        bool cpuFastestPossible = false)
	{
		Id = id;
		DisplayName = displayName switch
		{
			"Lightweight A500 + Kickstart 1.3" => "Amiga 500 + Kickstart 1.3",
			"Lightweight A500 + Kickstart 3.1" => "Amiga 500 + Kickstart 3.1",
			_ => displayName
		};
		Description = description;
		Chipset = chipset;
		ChipRamSize = chipRamSize;
		ExpansionRamSize = expansionRamSize;
		ExpansionRamBase = expansionRamBase;
		RealFastRamSize = realFastRamSize;
		RealFastRamBase = realFastRamBase;
		RtgVramSize = rtgVramSize;
		RtcEnabled = rtcEnabled;
		StartupDiagnostics = (startupDiagnostics ?? CopperScreenStartupDiagnostics.Default).Validate(chipset.DmaChip);
		FloppyDriveCount = floppyDriveCount;
        if (floppyDriveTypes is { Count: > 4 } || floppyDriveTypes?.Any(type => !Enum.IsDefined(type)) == true)
            throw new InvalidOperationException("machine.floppyDriveTypes must contain up to four DD or HD drive types.");
        var types = new LightweightFloppyDriveType[4];
        if (floppyDriveTypes != null)
            for (var i = 0; i < floppyDriveTypes.Count; i++) types[i] = floppyDriveTypes[i];
        FloppyDriveTypes = Array.AsReadOnly(types);
		CpuBackend = cpuBackend;
		CpuFastestPossible = cpuBackend == M68kBackendKind.JitM68040 && cpuFastestPossible;
		FloppyDriveAudio = floppyDriveAudio;
		KickstartSource = kickstartSource;
		KickstartVersion = kickstartVersion;
		KickstartRomPath = kickstartRomPath;
		MemoryAllocator = memoryAllocator;
		MediaDrives = mediaDrives;
        HardDrives = hardDrives;
        HostDirectories = hostDirectories?.ToArray() ?? [];
        foreach (var mount in HostDirectories) mount.Validate();
        // Auto/RDB names come from media and are checked by the replacement
        // machine. Do not invent DH0 and reject a valid RDB with a DH7 partition.
        var storageNames = HardDrives.Where(h => h.Mode == AmigaHardfileMountMode.Partition).Select(h => h.Partition?.DeviceName ?? $"DH{h.Unit}").ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var mount in HostDirectories)
            if (!storageNames.Add(mount.DeviceName)) throw new ArgumentException($"Duplicate storage device name {mount.DeviceName}.");
        if (HostDirectories.Select(m => m.VolumeName).Distinct(StringComparer.OrdinalIgnoreCase).Count() != HostDirectories.Count)
            throw new ArgumentException("Shared folders require unique volume names.");
		Input = input;
		PresentationOptions = presentationOptions;
		AutoStartWorkbenchStartupSequence = autoStartWorkbenchStartupSequence;
		ConfigPath = configPath;
	}

	public string Id { get; }

	public string DisplayName { get; }

	public string Description { get; }

	public AmigaChipset Chipset { get; }

	public int ChipRamSize { get; }

	public int ExpansionRamSize { get; }

	public uint ExpansionRamBase { get; }

	public int RealFastRamSize { get; }

	public uint RealFastRamBase { get; }

	public long RtgVramSize { get; }

	public bool RtcEnabled { get; }

	public CopperScreenStartupDiagnostics StartupDiagnostics { get; }

	public int FloppyDriveCount { get; }
    public IReadOnlyList<LightweightFloppyDriveType> FloppyDriveTypes { get; }

	public M68kBackendKind CpuBackend { get; }
	public bool CpuFastestPossible { get; }

	public FloppyDriveAudioOptions FloppyDriveAudio { get; }

	public CopperScreenKickstartSource KickstartSource { get; }

	public KickstartVersion KickstartVersion { get; }

	public string? KickstartRomPath { get; }

	public ExecMemoryAllocatorKind MemoryAllocator { get; }

	public IReadOnlyList<CopperScreenMediaDriveSettings> MediaDrives { get; }

    public IReadOnlyList<CopperScreenHardfileSettings> HardDrives { get; }
    public IReadOnlyList<CopperMod.Amiga.Lightweight.LightweightHostDirectoryConfiguration> HostDirectories { get; }

	public CopperScreenInputOptions Input { get; }

	public CopperScreenPresentationOptions PresentationOptions { get; }

	public bool AutoStartWorkbenchStartupSequence { get; }

	public string? ConfigPath { get; }

	public bool ExternalCopperStart => KickstartSource == CopperScreenKickstartSource.KickstartRom &&
		KickstartVersion is KickstartVersion.CopperStartMini or KickstartVersion.CopperStartFull;

	public bool UsesKickstartRom => KickstartSource != CopperScreenKickstartSource.MinimalDiskBoot;

	public bool BootsWithoutDisk => KickstartSource == CopperScreenKickstartSource.DiagRom;

	public static CopperScreenProfile LoadDefault(string baseDirectory, out string? error,
		string profileId = DefaultProfileId, string? userDataDirectory = null)
	{
		if (TryLoad(profileId, baseDirectory, out var profile, out error, userDataDirectory))
		{
			return profile;
		}

		return CreateFallbackDefault();
	}

	public static bool TryLoad(string? specifier, string baseDirectory, out CopperScreenProfile profile, out string? error, string? userDataDirectory = null)
	{
		profile = CreateFallbackDefault();
		error = null;
		try
		{
			var resolvedSpecifier = string.IsNullOrWhiteSpace(specifier) ? DefaultProfileId : NormalizeProfileId(specifier);
			var profilePath = ResolveProfilePath(resolvedSpecifier, baseDirectory, userDataDirectory);
			if (profilePath == null)
			{
				error = $"CopperScreen profile '{specifier}' was not found.";
				return false;
			}
			profile = FromJsonFile(profilePath);
			return true;
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException or InvalidOperationException or OverflowException or FormatException or NotSupportedException)
		{
			error = $"Could not load CopperScreen profile '{specifier}': {ex.Message}";
			return false;
		}
	}

	public static bool TryLoadWithKickstartSource(
		CopperScreenProfile current,
		CopperScreenKickstartSource source,
		string baseDirectory,
		out CopperScreenProfile profile,
		out string? error, string? userDataDirectory = null)
	{
		var id = source switch
		{
			CopperScreenKickstartSource.CopperStart => "lightweight-a500-copperstart",
			CopperScreenKickstartSource.DiagRom => "expanded-diagrom",
			CopperScreenKickstartSource.Kickstart31Rom => "lightweight-a500-kickstart31",
			CopperScreenKickstartSource.MinimalDiskBoot => "lightweight-a500-minimal-disk-boot",
			_ => current.ExpansionRamSize == 0 ? "vanilla-kickstart13" : "expanded-kickstart13"
		};
		return TryLoad(id, baseDirectory, out profile, out error, userDataDirectory);
	}

	public static string NormalizeProfileId(string value)
	{
		var trimmed = value.Trim();
		if (trimmed.EndsWith(".json", StringComparison.OrdinalIgnoreCase) ||
			trimmed.IndexOf(Path.DirectorySeparatorChar) >= 0 ||
			trimmed.IndexOf(Path.AltDirectorySeparatorChar) >= 0)
		{
			return trimmed;
		}

		var normalized = trimmed
			.ToLowerInvariant()
			.Replace('_', '-')
			.Replace(' ', '-');
		return normalized switch
		{
			"default" => DefaultProfileId,
			"minimal-disk-boot" => "lightweight-a500-minimal-disk-boot",
			"copperstart" => "lightweight-a500-copperstart",
			"expanded" => "expanded-copperstart",
			"vanilla" => "vanilla-copperstart",
			"expanded-rom" or "expanded-kickstart" or "expanded-kickstart-13" => "expanded-kickstart13",
			"vanilla-rom" or "vanilla-kickstart" or "vanilla-kickstart-13" => "vanilla-kickstart13",
			"expanded-m68040-rom" or "expanded-m68040-kickstart" or "expanded-68040-kickstart-rom" => "expanded-m68040-kickstart-rom",
			"expanded-m68040-jit-rom" or "expanded-m68040-jit-kickstart" or "expanded-68040-jit-kickstart-rom" => "expanded-m68040-jit-kickstart-rom",
			"copperhdf" or "kickstart31-copperhdf" or "copperhdf-040jit" or "expanded-m68040-jit-copperhdf" => "expanded-m68040-jit-kickstart31-copperhdf",
			"diagrom" or "diag-rom" or "diagnostic-rom" => "expanded-diagrom",
			_ => normalized
		};
	}

	private static CopperScreenProfile FromJsonFile(string path)
	{
		var json = File.ReadAllText(path);
		var config = JsonSerializer.Deserialize<ProfileFile>(json, JsonOptions) ??
			throw new InvalidOperationException("The profile file was empty.");
		if (config.Media?.Drives?.Any(drive => drive is null) == true ||
			config.HardDrives?.Any(drive => drive is null) == true ||
			config.HostDirectories?.Any(folder => folder is null) == true)
			throw new InvalidOperationException("Profile storage entries cannot be null. Remove or repair the empty entry.");
		return FromConfig(config, path);
	}

	private static CopperScreenProfile FromConfig(ProfileFile config, string path)
	{
		var id = Required(config.Id, "id");
		var displayName = Required(config.DisplayName, "displayName");
		var machine = config.Machine ?? throw new InvalidOperationException("The profile is missing machine settings.");
		var kickstart = config.Kickstart ?? throw new InvalidOperationException("The profile is missing kickstart settings.");
		if (!string.Equals(machine.Model, "A500PAL", StringComparison.OrdinalIgnoreCase) &&
			!string.Equals(machine.Model, "A500NTSC", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(machine.Model, "A500Plus", StringComparison.OrdinalIgnoreCase) &&
			!string.Equals(machine.Model, "A600", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(machine.Model, "A600HD", StringComparison.OrdinalIgnoreCase) &&
			!string.Equals(machine.Model, "A1200", StringComparison.OrdinalIgnoreCase))
		{
			throw new InvalidOperationException($"Unsupported machine model '{machine.Model}'.");
		}

		if (string.Equals(machine.Model, "A500NTSC", StringComparison.OrdinalIgnoreCase) &&
            ParseVideoStandard(machine.VideoStandard) != VideoStandard.Ntsc)
            throw new InvalidOperationException("The A500NTSC model requires NTSC timing.");
        var chipset = new AmigaChipset(
			ParseDmaChipModel(machine.Agnus),
			ParseDisplayChipModel(machine.Denise),
			ParseVideoStandard(machine.VideoStandard))
        {
            A600 = string.Equals(machine.Model, "A600", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(machine.Model, "A600HD", StringComparison.OrdinalIgnoreCase)
        };

		var chipRamSize = CheckedKilobytes(machine.ChipRamKb, "machine.chipRamKb");
		var expansionRamSize = CheckedKilobytes(machine.PseudoFastRamKb, "machine.pseudoFastRamKb");
		var expansionRamBase = ParseAddress(machine.PseudoFastBase, CopperScreenDefaults.A500BootPseudoFastRamBase);
		var realFastRamSize = CheckedKilobytes(machine.RealFastRamKb, "machine.realFastRamKb");
		var realFastRamBase = string.IsNullOrWhiteSpace(machine.RealFastBase) && realFastRamSize > 0
			? CopperScreenDefaults.GetDefaultFastRamBase(realFastRamSize)
			: ParseAddress(machine.RealFastBase, CopperScreenDefaults.A500RealFastRamBase);
		var rtgVramSize = CheckedMegabytes(machine.RtgVramMb, "machine.rtgVramMb");
		var rtcEnabled = machine.RtcEnabled ?? expansionRamSize > 0;
		var floppyDriveCount = machine.FloppyDriveCount ?? (expansionRamSize > 0 ? 2 : 1);
		var cpuBackend = ParseCpuBackend(config.Cpu?.Backend);
		var floppyDriveAudio = ParseFloppyDriveAudio(config.Audio?.FloppyDriveSounds);
		var mediaDrives = ParseMediaDrives(config.Media);
		var hardDrives = ParseHardDrives(config.HardDrives);
		var input = ParseInputOptions(config.Input);
		var presentationOptions = ParsePresentationOptions(config.Presentation);
		var autoStartWorkbenchStartupSequence = config.Workbench?.AutoStartStartupSequence ?? true;
		if (floppyDriveCount is < 1 or > 4)
		{
			throw new InvalidOperationException("machine.floppyDriveCount must be between 1 and 4.");
		}

		var kickstartSource = ParseKickstartSource(kickstart.Source);
		var kickstartVersion = ParseKickstartVersion(kickstart.Version);
		var memoryAllocator = ParseMemoryAllocator(kickstart.MemoryAllocator, kickstartSource);
		var description = string.IsNullOrWhiteSpace(config.Description)
			? displayName
			: config.Description.Trim();

		return new CopperScreenProfile(
			id,
			displayName,
			description,
			chipset,
			chipRamSize,
			expansionRamSize,
			expansionRamBase,
			realFastRamSize,
			realFastRamBase,
			rtgVramSize,
			rtcEnabled,
			floppyDriveCount,
			cpuBackend,
			floppyDriveAudio,
			kickstartSource,
			kickstartVersion,
			string.IsNullOrWhiteSpace(kickstart.Path) ? null : kickstart.Path.Trim(),
			memoryAllocator,
			mediaDrives,
			hardDrives,
			input,
			presentationOptions,
			autoStartWorkbenchStartupSequence,
            Path.GetFullPath(path), config.HostDirectories, machine.FloppyDriveTypes?.Select(ParseFloppyDriveType).ToArray(),
            machine.StartupDiagnostics, config.Cpu?.FastestPossible == true);
	}

	internal static CopperScreenProfile Create(
		string id,
		string displayName,
		string description,
		int chipRamSize,
		int expansionRamSize,
		uint expansionRamBase,
		int realFastRamSize,
		uint realFastRamBase,
		bool rtcEnabled,
		int floppyDriveCount,
		M68kBackendKind cpuBackend,
		FloppyDriveAudioOptions floppyDriveAudio,
		CopperScreenKickstartSource kickstartSource,
		IReadOnlyList<CopperScreenMediaDriveSettings> mediaDrives,
		IReadOnlyList<CopperScreenHardfileSettings> hardDrives,
		CopperScreenInputOptions input,
		string? configPath = null,
		CopperScreenPresentationOptions? presentationOptions = null,
		string? kickstartRomPath = null,
		bool autoStartWorkbenchStartupSequence = true,
		long rtgVramSize = 0,
		AmigaChipset? chipset = null,
        KickstartVersion kickstartVersion = KickstartVersion.Kickstart13,
        IReadOnlyList<CopperMod.Amiga.Lightweight.LightweightHostDirectoryConfiguration>? hostDirectories = null,
        IReadOnlyList<LightweightFloppyDriveType>? floppyDriveTypes = null,
        CopperScreenStartupDiagnostics? startupDiagnostics = null,
        bool cpuFastestPossible = false)
	{
		if (floppyDriveCount is < 1 or > 4)
		{
			throw new InvalidOperationException("machine.floppyDriveCount must be between 1 and 4.");
		}

		return new CopperScreenProfile(
			Required(id, "id"),
			Required(displayName, "displayName"),
			string.IsNullOrWhiteSpace(description) ? Required(displayName, "displayName") : description.Trim(),
			chipset ?? AmigaChipset.OcsPal,
			chipRamSize,
			expansionRamSize,
			expansionRamBase,
			realFastRamSize,
			realFastRamBase,
			rtgVramSize,
			rtcEnabled,
			floppyDriveCount,
			cpuBackend,
			floppyDriveAudio,
			kickstartSource,
			kickstartVersion,
			string.IsNullOrWhiteSpace(kickstartRomPath) ? null : kickstartRomPath.Trim(),
			ExecMemoryAllocatorKind.Tlsf,
			mediaDrives,
			hardDrives,
			input,
			presentationOptions ?? CopperScreenPresentationOptions.Default,
			autoStartWorkbenchStartupSequence,
            configPath, hostDirectories, floppyDriveTypes, startupDiagnostics, cpuFastestPossible);
	}

	private static string? ResolveProfilePath(string specifier, string baseDirectory, string? userDataDirectory)
	{
		foreach (var candidate in EnumerateProfilePathCandidates(specifier, baseDirectory, userDataDirectory))
		{
			if (File.Exists(candidate))
			{
				return Path.GetFullPath(candidate);
			}
		}

		return null;
	}

	private static IEnumerable<string> EnumerateProfilePathCandidates(string specifier, string baseDirectory, string? userDataDirectory)
	{
		var hasExtension = Path.HasExtension(specifier);
		var fileName = hasExtension ? specifier : specifier + ".json";
		if (Path.IsPathFullyQualified(specifier))
		{
			yield return specifier;
			if (!hasExtension)
			{
				yield return specifier + ".json";
			}

			yield break;
		}

		// Explicit paths keep their working-directory/base-directory interpretation.
		if (hasExtension || specifier.Contains('/') || specifier.Contains('\\'))
		{
			yield return Path.GetFullPath(specifier);
			if (!hasExtension) yield return Path.GetFullPath(specifier + ".json");
			yield return Path.GetFullPath(Path.Combine(baseDirectory, specifier));
			if (!hasExtension) yield return Path.GetFullPath(Path.Combine(baseDirectory, specifier + ".json"));
		}
		if (!specifier.Contains('/') && !specifier.Contains('\\'))
		{
			yield return Path.Combine(CopperScreenProfileStore.GetUserProfilesDirectory(userDataDirectory), fileName);
			yield return Path.Combine(CopperScreenProfileStore.FindBundledPresetsDirectory(baseDirectory), fileName);
		}
		for (var directory = new DirectoryInfo(baseDirectory); directory != null; directory = directory.Parent)
		{
			yield return Path.Combine(directory.FullName, specifier);
			if (!hasExtension) yield return Path.Combine(directory.FullName, specifier + ".json");
			yield return Path.Combine(directory.FullName, "Presets", fileName);
			yield return Path.Combine(directory.FullName, "CopperScreen", "Presets", fileName);
			yield return Path.Combine(directory.FullName, "Profiles", fileName);
			yield return Path.Combine(directory.FullName, "CopperScreen", "Profiles", fileName);
		}
	}

	private static string Required(string? value, string name)
	{
		if (string.IsNullOrWhiteSpace(value))
		{
			throw new InvalidOperationException($"The profile is missing {name}.");
		}

		return value.Trim();
	}

	private static int CheckedKilobytes(int value, string name)
	{
		if (value < 0)
		{
			throw new InvalidOperationException($"{name} cannot be negative.");
		}

		return checked(value * Kilobyte);
	}

	private static long CheckedMegabytes(int value, string name)
	{
		if (value < 0 || value > 2048)
		{
			throw new InvalidOperationException($"{name} must be between 0 and 2048.");
		}

		return checked((long)value * 1024 * 1024);
	}

	private static uint ParseAddress(string? value, uint defaultValue)
	{
		if (string.IsNullOrWhiteSpace(value))
		{
			return defaultValue;
		}

		var trimmed = value.Trim();
		if (trimmed.StartsWith("$", StringComparison.Ordinal))
		{
			return uint.Parse(trimmed[1..], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
		}

		if (trimmed.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
		{
			return uint.Parse(trimmed[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
		}

		return uint.Parse(trimmed, CultureInfo.InvariantCulture);
	}

	private static CopperScreenKickstartSource ParseKickstartSource(string? value)
	{
		var source = Required(value, "kickstart.source");
		return source.Trim().ToLowerInvariant().Replace("-", string.Empty) switch
		{
			"copperstart" => CopperScreenKickstartSource.CopperStart,
			"minimaldiskboot" or "minimal-disk-boot" => CopperScreenKickstartSource.MinimalDiskBoot,
			"kickstartrom" or "kickstart" or "rom" => CopperScreenKickstartSource.KickstartRom,
			"kickstart13rom" or "kickstart13" => CopperScreenKickstartSource.Kickstart13Rom,
			"kickstart31rom" or "kickstart31" => CopperScreenKickstartSource.Kickstart31Rom,
			"diagrom" or "diagromv2" => CopperScreenKickstartSource.DiagRom,
			_ => throw new InvalidOperationException($"Unsupported kickstart source '{source}'.")
		};
	}

	private static KickstartVersion ParseKickstartVersion(string? value)
	{
		if (string.IsNullOrWhiteSpace(value))
		{
			return KickstartVersion.Kickstart13;
		}

		var version = value.Trim();
		if (version.Equals("CopperStart Full", StringComparison.OrdinalIgnoreCase))
			return KickstartVersion.CopperStartFull;
		if (version.Equals("CopperStart Mini", StringComparison.OrdinalIgnoreCase))
			return KickstartVersion.CopperStartMini;
		return version.StartsWith("3.0", StringComparison.Ordinal)
			? KickstartVersion.Kickstart30
			: version.StartsWith("3.1", StringComparison.Ordinal)
			? KickstartVersion.Kickstart31
			: version.StartsWith("2", StringComparison.Ordinal)
				? KickstartVersion.Kickstart20
				: KickstartVersion.Kickstart13;
	}

	private static ExecMemoryAllocatorKind ParseMemoryAllocator(string? value, CopperScreenKickstartSource source)
	{
		if (source != CopperScreenKickstartSource.CopperStart)
		{
			if (!string.IsNullOrWhiteSpace(value))
				throw new InvalidOperationException("kickstart.memoryAllocator is valid only for CopperStart profiles.");
			return ExecMemoryAllocatorKind.Tlsf;
		}
		if (string.IsNullOrWhiteSpace(value))
			return ExecMemoryAllocatorKind.Tlsf;
		return value.Trim().ToLowerInvariant() switch
		{
			"tlsf" => ExecMemoryAllocatorKind.Tlsf,
			"classic" => ExecMemoryAllocatorKind.Classic,
			_ => throw new InvalidOperationException($"Unsupported CopperStart memory allocator '{value}'.")
		};
	}

	private static DmaChipModel ParseDmaChipModel(string? value)
	{
		if (string.IsNullOrWhiteSpace(value))
		{
			return DmaChipModel.OcsAgnus;
		}

		return value.Trim().ToLowerInvariant() switch
		{
			"ocs" or "8371" => DmaChipModel.OcsAgnus,
			"8372a" => DmaChipModel.Agnus8372A,
			"8375-318069-10" => DmaChipModel.Agnus8375Pal2M,
			"ecs" => DmaChipModel.EcsAgnus,
			"aga" or "alice" => DmaChipModel.AgaAlice,
			_ => throw new InvalidOperationException($"Unsupported Agnus model '{value}'.")
		};
	}

	private static DisplayChipModel ParseDisplayChipModel(string? value)
	{
		if (string.IsNullOrWhiteSpace(value))
		{
			return DisplayChipModel.OcsDenise;
		}

		return value.Trim().ToLowerInvariant() switch
		{
			"ocs" => DisplayChipModel.OcsDenise,
			"ecs" => DisplayChipModel.EcsDenise,
			"aga" or "lisa" => DisplayChipModel.AgaLisa,
			_ => throw new InvalidOperationException($"Unsupported Denise model '{value}'.")
		};
	}

	private static VideoStandard ParseVideoStandard(string? value)
	{
		if (string.IsNullOrWhiteSpace(value))
		{
			return VideoStandard.Pal;
		}

		return value.Trim().ToLowerInvariant() switch
		{
			"pal" => VideoStandard.Pal,
			"ntsc" => VideoStandard.Ntsc,
			_ => throw new InvalidOperationException($"Unsupported video standard '{value}'.")
		};
	}

	internal static M68kBackendKind ParseCpuBackend(string? value)
	{
		if (string.IsNullOrWhiteSpace(value))
		{
			return M68kBackendKind.AccurateM68000;
		}

		var backend = value.Trim().ToLowerInvariant().Replace("-", string.Empty).Replace("_", string.Empty);
		return backend switch
		{
			"interpreter" or "accurate" or "accuratem68000" or "m68000" => M68kBackendKind.AccurateM68000,
			"accuratem68010" or "m68010" or "68010" or "010" => M68kBackendKind.AccurateM68010,
			"accuratem68020" or "m68020" or "68020" or "020" or "ocs6802014mhz" => M68kBackendKind.AccurateM68020,
			"accuratem68ec020" or "m68ec020" or "68ec020" or "ec020" or "020ec" => M68kBackendKind.AccurateM68EC020,
			"accuratem68030" or "m68030" or "68030" or "030" or "ocs6803014mhz" => M68kBackendKind.AccurateM68030,
			"accuratem68040" or "m68040" or "68040" or "040" or "ocs6804025mhz" => M68kBackendKind.AccurateM68040,
			"jit" or "jitm68000" => throw new InvalidOperationException(
				"The Amiga MC68000 JIT is not yet benchmark-stable. Use 'accuratem68000'."),
			"accuratem68060" or "m68060" or "68060" or "060" => M68kBackendKind.AccurateM68060,
			"jitm68040" or "jit68040" or "m68040jit" or "040jit" => M68kBackendKind.JitM68040,
			_ => throw new InvalidOperationException($"Unsupported CPU backend '{value}'.")
		};
	}

	private static FloppyDriveAudioOptions ParseFloppyDriveAudio(FloppyDriveSoundFile? config)
	{
		if (config == null)
		{
			return FloppyDriveAudioOptions.Default;
		}

		return new FloppyDriveAudioOptions(
			config.Enabled,
			ParseFloppyDriveAudioMode(config.Mode),
			string.IsNullOrWhiteSpace(config.SoundPack)
				? FloppyDriveAudioOptions.DefaultSoundPack
				: config.SoundPack.Trim(),
			FloppyDriveAudioOptions.ClampVolume(config.Volume ?? FloppyDriveAudioOptions.DefaultVolume));
	}

	private static IReadOnlyList<CopperScreenMediaDriveSettings> ParseMediaDrives(MediaFile? config)
	{
		if (config?.Drives == null || config.Drives.Length == 0)
		{
			return Array.Empty<CopperScreenMediaDriveSettings>();
		}

		var drives = new List<CopperScreenMediaDriveSettings>(config.Drives.Length);
		for (var i = 0; i < config.Drives.Length; i++)
		{
			var drive = config.Drives[i];
			var index = drive.Index ?? i;
			if (index is < 0 or > 3)
			{
				throw new InvalidOperationException("media.drives[].index must be between 0 and 3.");
			}

			drives.Add(new CopperScreenMediaDriveSettings(
				index,
				string.IsNullOrWhiteSpace(drive.DiskPath) ? null : drive.DiskPath.Trim(),
				drive.WriteProtected));
		}

		return drives;
	}

	private static IReadOnlyList<CopperScreenHardfileSettings> ParseHardDrives(HardDriveFile[]? config)
	{
		if (config == null || config.Length == 0)
		{
			return Array.Empty<CopperScreenHardfileSettings>();
		}

		var drives = new List<CopperScreenHardfileSettings>(config.Length);
		for (var i = 0; i < config.Length; i++)
		{
			var drive = config[i];
			var unit = drive.Unit ?? i;
			if (unit < 0)
			{
				throw new InvalidOperationException("hardDrives[].unit cannot be negative.");
			}

			if (string.IsNullOrWhiteSpace(drive.Path))
			{
				throw new InvalidOperationException("hardDrives[].path is required.");
			}

			var sizeMb = drive.SizeMb ?? 0;
			if (sizeMb < 0)
			{
				throw new InvalidOperationException("hardDrives[].sizeMb cannot be negative.");
			}

			drives.Add(new CopperScreenHardfileSettings(
				unit,
				drive.Path.Trim(),
				drive.ReadOnly,
				sizeMb == 0 ? 0 : checked((long)sizeMb * 1024L * 1024L),
				ParseHardfileMountMode(drive.Mode),
				ParseHardfilePartition(drive.Partition), drive.SparseStorage));
		}

		return drives;
	}

	private static AmigaHardfileMountMode ParseHardfileMountMode(string? value)
	{
		if (string.IsNullOrWhiteSpace(value))
		{
			return AmigaHardfileMountMode.Auto;
		}

		return value.Trim().ToLowerInvariant().Replace("-", string.Empty).Replace("_", string.Empty) switch
		{
			"auto" => AmigaHardfileMountMode.Auto,
			"rdb" or "rigiddiskblock" => AmigaHardfileMountMode.RigidDiskBlock,
			"partition" or "partitionhdf" => AmigaHardfileMountMode.Partition,
			_ => throw new InvalidOperationException($"Unsupported hardDrives[].mode '{value}'.")
		};
	}

	private static AmigaHardfilePartitionMetadata? ParseHardfilePartition(HardDrivePartitionFile? config)
	{
		if (config == null)
		{
			return null;
		}

		return new AmigaHardfilePartitionMetadata
		{
			DeviceName = string.IsNullOrWhiteSpace(config.DeviceName) ? null : config.DeviceName.Trim(),
			TableSize = config.TableSize,
			SizeBlockLongs = config.SizeBlockLongs,
			SectorOrigin = config.SectorOrigin,
			Surfaces = config.Surfaces,
			SectorsPerBlock = config.SectorsPerBlock,
			BlocksPerTrack = config.BlocksPerTrack,
			ReservedBlocks = config.ReservedBlocks,
			PreAllocBlocks = config.PreAllocBlocks,
			Interleave = config.Interleave,
			LowCylinder = config.LowCylinder,
			HighCylinder = config.HighCylinder,
			NumBuffers = config.NumBuffers,
			BufferMemoryType = config.BufferMemoryType,
			MaxTransfer = ParseOptionalUInt(config.MaxTransfer, "hardDrives[].partition.maxTransfer"),
			Mask = ParseOptionalUInt(config.Mask, "hardDrives[].partition.mask"),
			BootPriority = config.BootPriority,
			DosType = ParseOptionalDosType(config.DosType)
		};
	}

	private static uint? ParseOptionalUInt(string? value, string name)
	{
		if (string.IsNullOrWhiteSpace(value))
		{
			return null;
		}

		var trimmed = value.Trim();
		if (trimmed.StartsWith("$", StringComparison.Ordinal))
		{
			return uint.Parse(trimmed[1..], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
		}

		if (trimmed.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
		{
			return uint.Parse(trimmed[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
		}

		if (!uint.TryParse(trimmed, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
		{
			throw new InvalidOperationException($"{name} must be an unsigned integer, $hex, or 0xhex value.");
		}

		return parsed;
	}

	private static uint? ParseOptionalDosType(string? value)
	{
		if (string.IsNullOrWhiteSpace(value))
		{
			return null;
		}

		var trimmed = value.Trim();
		if (trimmed.StartsWith("$", StringComparison.Ordinal))
		{
			return uint.Parse(trimmed[1..], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
		}

		if (trimmed.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
		{
			return uint.Parse(trimmed[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
		}

		if (trimmed.Length is >= 5 and <= 6 && trimmed[3] == '\\')
		{
			var suffix = trimmed[4..];
			var lastByte = byte.Parse(suffix, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
			return ((uint)trimmed[0] << 24) |
				((uint)trimmed[1] << 16) |
				((uint)trimmed[2] << 8) |
				lastByte;
		}

		if (trimmed.Length == 4)
		{
			return ((uint)trimmed[0] << 24) |
				((uint)trimmed[1] << 16) |
				((uint)trimmed[2] << 8) |
				trimmed[3];
		}

		throw new InvalidOperationException("hardDrives[].partition.dosType must be $hex, 0xhex, a 4-byte tag, or a DOS\\n tag.");
	}

	private static CopperScreenInputOptions ParseInputOptions(InputFile? config)
	{
		if (config == null)
		{
			return CopperScreenInputOptions.Default;
		}

		if (config.Ports != null || config.ControllerProfiles is { Length: > 0 })
		{
			return CopperScreenInputOptions.Create(
				config.Ports?.Port1?.ProfileId,
				config.Ports?.Port2?.ProfileId,
				ParseControllerProfiles(config.ControllerProfiles));
		}

		return CopperScreenInputOptions.Create(
			config.MousePort ?? CopperScreenInputOptions.DefaultMousePort,
			ParseJoystickKeyMap(config.JoystickKeys));
	}

	private static CopperScreenPresentationOptions ParsePresentationOptions(PresentationFile? config)
	{
		return new CopperScreenPresentationOptions(
			CopperScreenPresentationOptions.ParseLacedMode(config?.LacedMode),
			CopperScreenPresentationOptions.ParsePixelAspectMode(config?.PixelAspectMode));
	}

	private static IReadOnlyList<CopperScreenControllerProfile> ParseControllerProfiles(ControllerProfileFile[]? profiles)
	{
		if (profiles == null || profiles.Length == 0)
		{
			return CopperScreenInputOptions.DefaultControllerProfiles;
		}

		var parsed = new List<CopperScreenControllerProfile>(profiles.Length);
		foreach (var profile in profiles)
		{
			var id = CopperScreenInputOptions.NormalizeProfileId(profile.Id);
			if (string.IsNullOrWhiteSpace(id))
			{
				continue;
			}

			parsed.Add(new CopperScreenControllerProfile(
				id,
				string.IsNullOrWhiteSpace(profile.DisplayName) ? id : profile.DisplayName.Trim(),
				ParseControllerKind(profile.Kind),
				ParseJoystickKeyMap(profile.JoystickKeys, id))
			{
				Gamepad = profile.GamepadBindings is { } bindings
					? new CopperScreenGamepadMap(bindings) : CopperScreenGamepadMap.Standard
			});
		}

		return parsed;
	}

	private static CopperScreenControllerKind ParseControllerKind(string? value)
	{
		if (Enum.TryParse<CopperScreenControllerKind>(value, ignoreCase: true, out var kind))
		{
			return kind;
		}

		return CopperScreenControllerKind.None;
	}

	private static CopperScreenJoystickKeyMap ParseJoystickKeyMap(JoystickKeysFile? keys, string? id = null)
	{
		var defaults = id == CopperScreenControllerProfile.WasdJoystick.Id
			? CopperScreenJoystickKeyMap.Wasd : CopperScreenJoystickKeyMap.Numpad;
		if (keys == null) return defaults;
		return CopperScreenJoystickKeyMap.Create(keys.Up, keys.Down, keys.Left, keys.Right, keys.Fire, keys.SecondFire) with
		{
			Green = CopperScreenJoystickKeyMap.Normalize(keys.Green, defaults.Green),
			Yellow = CopperScreenJoystickKeyMap.Normalize(keys.Yellow, defaults.Yellow),
			Play = CopperScreenJoystickKeyMap.Normalize(keys.Play, defaults.Play),
			Reverse = CopperScreenJoystickKeyMap.Normalize(keys.Reverse, defaults.Reverse),
			Forward = CopperScreenJoystickKeyMap.Normalize(keys.Forward, defaults.Forward)
		};
	}

	private static FloppyDriveAudioMode ParseFloppyDriveAudioMode(string? value)
	{
		if (FloppyDriveAudioOptions.TryParseMode(value, out var mode))
		{
			return mode;
		}

		throw new InvalidOperationException($"Unsupported floppy drive sound mode '{value}'.");
	}

    private static LightweightFloppyDriveType ParseFloppyDriveType(string value) => value?.Trim().ToLowerInvariant() switch
    {
        "dd" => LightweightFloppyDriveType.DoubleDensity,
        "hd" => LightweightFloppyDriveType.HighDensity,
        _ => throw new InvalidOperationException("machine.floppyDriveTypes entries must be DD or HD.")
    };

	internal static CopperScreenProfile CreateFallbackDefault()
	{
		return new CopperScreenProfile(
			DefaultProfileId,
			"Amiga 500 + Kickstart 1.3",
			"PAL OCS, 512 KiB Chip + 512 KiB slow, native Kickstart 1.3, read-only DF0 ADF.",
			AmigaChipset.OcsPal,
			CopperScreenDefaults.A500BootChipRamSize,
			CopperScreenDefaults.A500BootPseudoFastRamSize,
			CopperScreenDefaults.A500BootPseudoFastRamBase,
			0,
			CopperScreenDefaults.A500RealFastRamBase,
			0,
			false,
			1,
			M68kBackendKind.AccurateM68000,
			FloppyDriveAudioOptions.Default,
			CopperScreenKickstartSource.Kickstart13Rom,
			KickstartVersion.Kickstart13,
			null,
			ExecMemoryAllocatorKind.Tlsf,
			Array.Empty<CopperScreenMediaDriveSettings>(),
			Array.Empty<CopperScreenHardfileSettings>(),
			CopperScreenInputOptions.Default,
			CopperScreenPresentationOptions.Default,
			false,
			null);
	}

	private sealed class ProfileFile
	{
		public string? Id { get; set; }

		public string? DisplayName { get; set; }

		public string? Description { get; set; }

		public MachineFile? Machine { get; set; }

		public CpuFile? Cpu { get; set; }

		public AudioFile? Audio { get; set; }

		public KickstartFile? Kickstart { get; set; }

		public MediaFile? Media { get; set; }

        public HardDriveFile[]? HardDrives { get; set; }
        public CopperMod.Amiga.Lightweight.LightweightHostDirectoryConfiguration[]? HostDirectories { get; set; }

		public InputFile? Input { get; set; }

		public PresentationFile? Presentation { get; set; }

		public WorkbenchFile? Workbench { get; set; }
	}

	private sealed class WorkbenchFile
	{
		public bool? AutoStartStartupSequence { get; set; }
	}

	private sealed class MachineFile
	{
		public string? Model { get; set; }

		public string? Agnus { get; set; }

		public string? Denise { get; set; }

		public string? VideoStandard { get; set; }

		public int ChipRamKb { get; set; }

		public int PseudoFastRamKb { get; set; }

		public string? PseudoFastBase { get; set; }

		public int RealFastRamKb { get; set; }

		public string? RealFastBase { get; set; }

		public int RtgVramMb { get; set; }

		public bool? RtcEnabled { get; set; }
		public CopperScreenStartupDiagnostics? StartupDiagnostics { get; set; }

		public int? FloppyDriveCount { get; set; }
        public string[]? FloppyDriveTypes { get; set; }
	}

	private sealed class CpuFile
	{
		public string? Backend { get; set; }
		public bool? FastestPossible { get; set; }
	}

	private sealed class AudioFile
	{
		public FloppyDriveSoundFile? FloppyDriveSounds { get; set; }
	}

	private sealed class FloppyDriveSoundFile
	{
		public bool Enabled { get; set; }

		public string? Mode { get; set; }

		public string? SoundPack { get; set; }

		public float? Volume { get; set; }
	}

	private sealed class KickstartFile
	{
		public string? Source { get; set; }

		public string? Version { get; set; }

		public string? Path { get; set; }

		public string? MemoryAllocator { get; set; }
	}

	private sealed class MediaFile
	{
		public MediaDriveFile[]? Drives { get; set; }
	}

	private sealed class MediaDriveFile
	{
		public int? Index { get; set; }

		public string? DiskPath { get; set; }

		public bool? WriteProtected { get; set; }
	}

	private sealed class HardDriveFile
	{
		public int? Unit { get; set; }

		public string? Path { get; set; }

		public bool ReadOnly { get; set; } = true;

		public int? SizeMb { get; set; }
        public bool? SparseStorage { get; set; }

		public string? Mode { get; set; }

		public HardDrivePartitionFile? Partition { get; set; }
	}

	private sealed class HardDrivePartitionFile
	{
		public string? DeviceName { get; set; }

		public uint? TableSize { get; set; }

		public uint? SizeBlockLongs { get; set; }

		public uint? SectorOrigin { get; set; }

		public uint? Surfaces { get; set; }

		public uint? SectorsPerBlock { get; set; }

		public uint? BlocksPerTrack { get; set; }

		public uint? ReservedBlocks { get; set; }

		public uint? PreAllocBlocks { get; set; }

		public uint? Interleave { get; set; }

		public uint? LowCylinder { get; set; }

		public uint? HighCylinder { get; set; }

		public uint? NumBuffers { get; set; }

		public uint? BufferMemoryType { get; set; }

		public string? MaxTransfer { get; set; }

		public string? Mask { get; set; }

		public int? BootPriority { get; set; }

		public string? DosType { get; set; }
	}

	private sealed class InputFile
	{
		public int? MousePort { get; set; }

		public JoystickKeysFile? JoystickKeys { get; set; }

		public InputPortsFile? Ports { get; set; }

		public ControllerProfileFile[]? ControllerProfiles { get; set; }
	}

	private sealed class PresentationFile
	{
		public string? LacedMode { get; set; }

		public string? PixelAspectMode { get; set; }
	}

	private sealed class InputPortsFile
	{
		public InputPortFile? Port1 { get; set; }

		public InputPortFile? Port2 { get; set; }
	}

	private sealed class InputPortFile
	{
		public string? ProfileId { get; set; }
	}

	private sealed class ControllerProfileFile
	{
		public string? Id { get; set; }

		public string? DisplayName { get; set; }

		public string? Kind { get; set; }

		public string[]? GamepadBindings { get; set; }

		public JoystickKeysFile? JoystickKeys { get; set; }
	}

	private sealed class JoystickKeysFile
	{
		public string[]? Up { get; set; }

		public string[]? Down { get; set; }

		public string[]? Left { get; set; }

		public string[]? Right { get; set; }

		public string[]? Fire { get; set; }

		public string[]? SecondFire { get; set; }
		public string[]? Green { get; set; }
		public string[]? Yellow { get; set; }
		public string[]? Play { get; set; }
		public string[]? Reverse { get; set; }
		public string[]? Forward { get; set; }
	}
}
