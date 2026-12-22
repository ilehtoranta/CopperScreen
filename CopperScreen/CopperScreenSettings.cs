/*
 * Copyright (C) 2026 Ilkka Lehtoranta
 * SPDX-License-Identifier: MIT
 */

using System.Text.Json;
using CopperMod.Amiga.Lightweight;
using System.Text.Json.Serialization;

namespace CopperScreen;

internal sealed record CopperScreenMediaDriveSettings(int Index, string? DiskPath, bool? WriteProtected);

internal sealed class CopperScreenSettingsDraft
{
	private const int Kilobyte = 1024;

	// Session choice, independent of hardware profiles. Legacy must be selected explicitly.
	public CopperScreenEngine Engine { get; set; } = CopperScreenEngine.Lightweight;

	public string Id { get; set; } = CopperScreenProfile.DefaultProfileId;

	public string DisplayName { get; set; } = "Amiga 500 + Kickstart 1.3";

	public string Description { get; set; } = string.Empty;

	// Selection provenance only; never serialized into a personal profile.
	public string? SourcePath { get; set; }

	// Preserve profile fields that are not editable in the current Settings UI.
	public AmigaChipset Chipset { get; set; } = AmigaChipset.OcsPal;
	public KickstartVersion RomVersion { get; set; } = KickstartVersion.Kickstart13;

	internal bool ExternalMini => KickstartSource == CopperScreenKickstartSource.KickstartRom && RomVersion == KickstartVersion.CopperStartMini;
	internal bool ExternalFull => KickstartSource == CopperScreenKickstartSource.KickstartRom && RomVersion == KickstartVersion.CopperStartFull;

	public int ChipRamKb { get; set; } = CopperScreenDefaults.A500BootChipRamSize / Kilobyte;

	public int PseudoFastRamKb { get; set; } = CopperScreenDefaults.A500BootPseudoFastRamSize / Kilobyte;

	public string PseudoFastBase { get; set; } = "$C00000";

	public int RealFastRamKb { get; set; }

	public string RealFastBase { get; set; } = "$200000";

	public int RtgVramMb { get; set; }

	public bool RtcEnabled { get; set; }
	public CopperScreenStartupDiagnostics StartupDiagnostics { get; set; } = CopperScreenStartupDiagnostics.Default;

	public int FloppyDriveCount { get; set; } = 1;
    public LightweightFloppyDriveType[] FloppyDriveTypes { get; } = new LightweightFloppyDriveType[4];

	public M68kBackendKind CpuBackend { get; set; } = M68kBackendKind.AccurateM68000;
	public bool CpuFastestPossible { get; set; }

	public CopperScreenKickstartSource KickstartSource { get; set; } = CopperScreenKickstartSource.Kickstart13Rom;

	public string? KickstartRomPath { get; set; }
	internal bool WhdLoadFull { get; set; }

	public FloppyDriveAudioOptions FloppyDriveAudio { get; set; } = FloppyDriveAudioOptions.Default;

	public CopperScreenInputOptions Input { get; set; } = CopperScreenInputOptions.Default;

	public CopperScreenPresentationOptions PresentationOptions { get; set; } = CopperScreenPresentationOptions.Default;

	public string?[] DriveDiskPaths { get; } = new string?[4];

	public bool?[] DriveWriteProtected { get; } = new bool?[4];

    public List<CopperScreenHardfileSettings> HardDrives { get; } = new List<CopperScreenHardfileSettings>();
    public List<CopperMod.Amiga.Lightweight.LightweightHostDirectoryConfiguration> HostDirectories { get; } = [];

	public bool RequiresRestart { get; private set; }

	public static CopperScreenSettingsDraft FromStartupOptions(CopperScreenStartupOptions options)
	{
		var draft = FromProfile(options.Profile);
		draft.Engine = options.Engine;
		draft.WhdLoadFull = options.WhdLoadFull;
		draft.KickstartRomPath = options.KickstartRomPath;
		draft.CpuBackend = options.CpuBackendOverride ?? options.Profile.CpuBackend;
		draft.CpuFastestPossible &= draft.CpuBackend == M68kBackendKind.JitM68040;
		draft.FloppyDriveAudio = options.FloppyDriveAudio;
		draft.Input = options.Input;
		for (var i = 0; i < draft.DriveDiskPaths.Length; i++)
		{
			draft.DriveDiskPaths[i] = i < options.DriveDiskPaths.Length ? options.DriveDiskPaths[i] : null;
			draft.DriveWriteProtected[i] = i < options.DriveWriteProtected.Length ? options.DriveWriteProtected[i] : null;
		}

        draft.HardDrives.Clear(); draft.HardDrives.AddRange(options.HardDrives);
        draft.HostDirectories.Clear(); draft.HostDirectories.AddRange(options.HostDirectories);

		draft.RequiresRestart = false;
		return draft;
	}

	public static CopperScreenSettingsDraft FromProfile(CopperScreenProfile profile)
	{
		var draft = new CopperScreenSettingsDraft
		{
			Id = profile.Id,
			DisplayName = profile.DisplayName,
			Description = profile.Description,
			SourcePath = profile.ConfigPath,
			Chipset = profile.Chipset,
			RomVersion = profile.KickstartVersion,
			ChipRamKb = profile.ChipRamSize / Kilobyte,
			PseudoFastRamKb = profile.ExpansionRamSize / Kilobyte,
			PseudoFastBase = FormatAddress(profile.ExpansionRamBase),
			RealFastRamKb = profile.RealFastRamSize / Kilobyte,
			RealFastBase = FormatAddress(profile.RealFastRamBase),
			RtgVramMb = checked((int)(profile.RtgVramSize / (1024 * 1024))),
			RtcEnabled = profile.RtcEnabled,
			StartupDiagnostics = profile.StartupDiagnostics,
			FloppyDriveCount = profile.FloppyDriveCount,
			CpuBackend = profile.CpuBackend,
			CpuFastestPossible = profile.CpuFastestPossible,
			KickstartSource = profile.KickstartSource,
			KickstartRomPath = profile.KickstartRomPath,
			FloppyDriveAudio = profile.FloppyDriveAudio,
			Input = profile.Input,
			PresentationOptions = profile.PresentationOptions
		};
        for (var i = 0; i < draft.FloppyDriveTypes.Length; i++) draft.FloppyDriveTypes[i] = profile.FloppyDriveTypes[i];
		foreach (var drive in profile.MediaDrives)
		{
			if ((uint)drive.Index < (uint)draft.DriveDiskPaths.Length)
			{
				draft.DriveDiskPaths[drive.Index] = drive.DiskPath;
				draft.DriveWriteProtected[drive.Index] = drive.WriteProtected;
			}
		}

        draft.HardDrives.AddRange(profile.HardDrives);
        draft.HostDirectories.AddRange(profile.HostDirectories);

		return draft;
	}

	public void MarkRequiresRestart()
	{
		RequiresRestart = true;
	}

	public void ClearRestartRequired()
	{
		RequiresRestart = false;
	}

	public CopperScreenSettingsDraft Clone()
	{
		var copy = FromProfile(ToProfile());
		copy.Engine = Engine;
		copy.WhdLoadFull = WhdLoadFull;
		copy.RequiresRestart = RequiresRestart;
		return copy;
	}

	public bool NeedsRestartComparedWith(CopperScreenSettingsDraft active)
		=> Engine != active.Engine || Chipset != active.Chipset || RomVersion != active.RomVersion || WhdLoadFull != active.WhdLoadFull ||
			KickstartSource != active.KickstartSource || !string.Equals(KickstartRomPath, active.KickstartRomPath, StringComparison.Ordinal) ||
			CpuBackend != active.CpuBackend || CpuFastestPossible != active.CpuFastestPossible ||
			ChipRamKb != active.ChipRamKb || PseudoFastRamKb != active.PseudoFastRamKb ||
			PseudoFastBase != active.PseudoFastBase || RealFastRamKb != active.RealFastRamKb || RealFastBase != active.RealFastBase ||
			RtgVramMb != active.RtgVramMb || RtcEnabled != active.RtcEnabled || StartupDiagnostics.Effective != active.StartupDiagnostics.Effective ||
			FloppyDriveCount != active.FloppyDriveCount || !FloppyDriveTypes.SequenceEqual(active.FloppyDriveTypes) ||
            FloppyDriveAudio != active.FloppyDriveAudio || !HardDrives.SequenceEqual(active.HardDrives) || !HostDirectories.SequenceEqual(active.HostDirectories);

	public CopperScreenStartupOptions ToStartupOptions(string baseDirectory)
	{
		var profile = ToProfile();
		return CopperScreenStartupOptions.FromSettings(
			profile,
			DriveDiskPaths,
			DriveWriteProtected,
			KickstartRomPath,
			null,
			FloppyDriveAudio,
			Input,
			baseDirectory, engine: Engine, whdLoadFull: WhdLoadFull);
	}

    public string RestartChangeSummary(CopperScreenSettingsDraft active)
    {
        var changes = new List<string>();
        if (Engine != active.Engine) changes.Add("engine");
        if (Chipset != active.Chipset) changes.Add("chipset");
        if (CpuBackend != active.CpuBackend) changes.Add("CPU");
        if (CpuFastestPossible != active.CpuFastestPossible) changes.Add("CPU speed");
        if (ChipRamKb != active.ChipRamKb || PseudoFastRamKb != active.PseudoFastRamKb || PseudoFastBase != active.PseudoFastBase || RealFastRamKb != active.RealFastRamKb || RealFastBase != active.RealFastBase) changes.Add("RAM");
        if (RomVersion != active.RomVersion || KickstartSource != active.KickstartSource || KickstartRomPath != active.KickstartRomPath) changes.Add("ROM");
        if (RtgVramMb != active.RtgVramMb) changes.Add("RTG");
        if (RtcEnabled != active.RtcEnabled) changes.Add("RTC");
        if (StartupDiagnostics.Effective != active.StartupDiagnostics.Effective) changes.Add("startup diagnostics");
        if (FloppyDriveCount != active.FloppyDriveCount || !FloppyDriveTypes.SequenceEqual(active.FloppyDriveTypes)) changes.Add("floppy hardware");
        if (FloppyDriveAudio != active.FloppyDriveAudio) changes.Add("floppy sounds");
        if (!HardDrives.SequenceEqual(active.HardDrives)) changes.Add("hard disks");
        if (!HostDirectories.SequenceEqual(active.HostDirectories)) changes.Add("shared folders");
        return string.Join(", ", changes);
    }

	public CopperScreenProfile ToProfile(string? configPath = null)
	{
		var realFastRamSize = checked(RealFastRamKb * Kilobyte);
		var realFastRamBase = string.IsNullOrWhiteSpace(RealFastBase) && realFastRamSize > 0
			? CopperScreenDefaults.GetDefaultFastRamBase(realFastRamSize)
			: ParseAddress(RealFastBase, CopperScreenDefaults.A500RealFastRamBase);
		return CopperScreenProfile.Create(
			Id,
			DisplayName,
			Description,
			checked(ChipRamKb * Kilobyte),
			checked(PseudoFastRamKb * Kilobyte),
			ParseAddress(PseudoFastBase, CopperScreenDefaults.A500BootPseudoFastRamBase),
			realFastRamSize,
			realFastRamBase,
			RtcEnabled,
			FloppyDriveCount,
			CpuBackend,
			FloppyDriveAudio,
			KickstartSource,
			CreateMediaDrives(),
			HardDrives.ToArray(),
			Input,
			configPath ?? SourcePath,
			PresentationOptions,
			KickstartRomPath,
			rtgVramSize: checked((long)RtgVramMb * 1024 * 1024),
			chipset: Chipset,
            kickstartVersion: RomVersion, hostDirectories: HostDirectories.ToArray(), floppyDriveTypes: FloppyDriveTypes,
            startupDiagnostics: StartupDiagnostics, cpuFastestPossible: CpuFastestPossible);
	}

	public IReadOnlyList<CopperScreenMediaDriveSettings> CreateMediaDrives()
	{
		var drives = new List<CopperScreenMediaDriveSettings>();
		for (var i = 0; i < DriveDiskPaths.Length; i++)
		{
			if (!string.IsNullOrWhiteSpace(DriveDiskPaths[i]) || DriveWriteProtected[i].HasValue)
			{
				drives.Add(new CopperScreenMediaDriveSettings(i, DriveDiskPaths[i], DriveWriteProtected[i]));
			}
		}

		return drives;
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
			return Convert.ToUInt32(trimmed[1..], 16);
		}

		if (trimmed.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
		{
			return Convert.ToUInt32(trimmed[2..], 16);
		}

		return Convert.ToUInt32(trimmed, 10);
	}

	internal static string FormatAddress(uint address)
		=> "$" + address.ToString("X6", System.Globalization.CultureInfo.InvariantCulture);
}

internal static partial class CopperScreenProfileStore
{
	private static readonly JsonSerializerOptions WriteJsonOptions = new()
	{
		DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
		WriteIndented = true
	};

	private sealed class ProfileFile
	{
		public string Id { get; set; } = string.Empty;

		public string DisplayName { get; set; } = string.Empty;

		public string? Description { get; set; }

		public MachineFile Machine { get; set; } = new();

		public CpuFile? Cpu { get; set; }

		public AudioFile? Audio { get; set; }

		public KickstartFile Kickstart { get; set; } = new();

		public MediaFile? Media { get; set; }

        public HardDriveFile[]? HardDrives { get; set; }
        [JsonPropertyName("hostDirectories")]
        public CopperMod.Amiga.Lightweight.LightweightHostDirectoryConfiguration[]? HostDirectories { get; set; }

		public InputFile? Input { get; set; }

		public PresentationFile? Presentation { get; set; }

		public static ProfileFile FromDraft(CopperScreenSettingsDraft draft)
		{
			return new ProfileFile
			{
				Id = CopperScreenProfile.NormalizeProfileId(draft.Id),
				DisplayName = draft.DisplayName.Trim(),
				Description = string.IsNullOrWhiteSpace(draft.Description) ? null : draft.Description.Trim(),
				Machine = new MachineFile
				{
					Model = draft.Chipset.A600 ? draft.HardDrives.Count == 0 ? "A600" : "A600HD" :
						draft.Chipset is { DmaChip: DmaChipModel.Agnus8372A, VideoStandard: VideoStandard.Ntsc } ? "A500NTSC" : "A500PAL",
					Agnus = draft.Chipset.DmaChip switch { DmaChipModel.Agnus8372A => "8372a", DmaChipModel.Agnus8375Pal2M => "8375-318069-10", DmaChipModel.EcsAgnus => "ecs", DmaChipModel.AgaAlice => "aga", _ => "8371" },
					Denise = draft.Chipset.DisplayChip switch { DisplayChipModel.EcsDenise => "ecs", DisplayChipModel.AgaLisa => "aga", _ => "ocs" },
					VideoStandard = draft.Chipset.VideoStandard.ToString(),
					ChipRamKb = draft.ChipRamKb,
					PseudoFastRamKb = draft.PseudoFastRamKb,
					PseudoFastBase = draft.PseudoFastBase,
					RealFastRamKb = draft.RealFastRamKb == 0 ? null : draft.RealFastRamKb,
					RealFastBase = draft.RealFastRamKb == 0 ? null : draft.RealFastBase,
					RtgVramMb = draft.RtgVramMb == 0 ? null : draft.RtgVramMb,
					RtcEnabled = draft.RtcEnabled,
					StartupDiagnostics = draft.StartupDiagnostics == CopperScreenStartupDiagnostics.Default ? null : draft.StartupDiagnostics,
					FloppyDriveCount = draft.FloppyDriveCount,
                    FloppyDriveTypes = draft.FloppyDriveTypes.Select(type => type == LightweightFloppyDriveType.HighDensity ? "HD" : "DD").ToArray()
				},
				Cpu = draft.CpuBackend == M68kBackendKind.AccurateM68000 ? null : new CpuFile
				{
					Backend = draft.CpuBackend.ToString(),
					FastestPossible = draft.CpuBackend == M68kBackendKind.JitM68040 && draft.CpuFastestPossible ? true : null
				},
				Audio = draft.FloppyDriveAudio == FloppyDriveAudioOptions.Default
					? null
					: new AudioFile
					{
						FloppyDriveSounds = new FloppyDriveSoundFile
						{
							Enabled = draft.FloppyDriveAudio.Enabled,
							Mode = draft.FloppyDriveAudio.Mode.ToString(),
							SoundPack = draft.FloppyDriveAudio.SoundPack,
							Volume = draft.FloppyDriveAudio.Volume
						}
					},
				Kickstart = new KickstartFile
				{
					Source = draft.KickstartSource.ToString(),
					Version = draft.RomVersion switch
					{
						KickstartVersion.Kickstart20 => "2.04",
						KickstartVersion.Kickstart30 => "3.0",
						KickstartVersion.Kickstart31 => "3.1",
						KickstartVersion.CopperStartMini => "CopperStart Mini",
						KickstartVersion.CopperStartFull => "CopperStart Full",
						_ => "1.3"
					},
					Path = string.IsNullOrWhiteSpace(draft.KickstartRomPath) ? null : draft.KickstartRomPath.Trim()
				},
				Media = draft.CreateMediaDrives().Count == 0
					? null
					: new MediaFile
					{
						Drives = draft.CreateMediaDrives()
							.Select(drive => new MediaDriveFile
							{
								Index = drive.Index,
								DiskPath = drive.DiskPath,
								WriteProtected = drive.WriteProtected
							})
							.ToArray()
					},
				HardDrives = draft.HardDrives.Count == 0
					? null
					: draft.HardDrives
						.Select(drive => new HardDriveFile
						{
							Unit = drive.Unit,
							Path = drive.Path,
							ReadOnly = drive.ReadOnly,
                            SparseStorage = drive.SparseStorage,
							SizeMb = drive.CreateSizeBytes == 0 ? null : checked((int)(drive.CreateSizeBytes / (1024 * 1024))),
							Mode = drive.Mode == AmigaHardfileMountMode.Auto ? null : FormatHardfileMountMode(drive.Mode),
							Partition = HardDrivePartitionFile.FromMetadata(drive.Partition)
						})
						.ToArray(),
                HostDirectories = draft.HostDirectories.Count == 0 ? null : draft.HostDirectories.ToArray(),
                Input = IsDefaultInput(draft.Input)
					? null
					: new InputFile
					{
						Ports = new InputPortsFile
						{
							Port1 = new InputPortFile { ProfileId = draft.Input.Port1ProfileId },
							Port2 = new InputPortFile { ProfileId = draft.Input.Port2ProfileId }
						},
						ControllerProfiles = draft.Input.ControllerProfiles
							.Where(profile => profile.Kind != CopperScreenControllerKind.None)
							.Select(profile => new ControllerProfileFile
							{
								Id = profile.Id,
								DisplayName = profile.DisplayName,
								Kind = profile.Kind.ToString(),
								GamepadBindings = profile.Kind == CopperScreenControllerKind.Gamepad ? profile.Gamepad.Bindings : null,
								JoystickKeys = profile.Kind == CopperScreenControllerKind.KeyboardJoystick
									? new JoystickKeysFile
									{
										Up = profile.JoystickKeys.Up,
										Down = profile.JoystickKeys.Down,
										Left = profile.JoystickKeys.Left,
										Right = profile.JoystickKeys.Right,
										Fire = profile.JoystickKeys.Fire,
										SecondFire = profile.JoystickKeys.SecondFire,
										Green = profile.JoystickKeys.Green,
										Yellow = profile.JoystickKeys.Yellow,
										Play = profile.JoystickKeys.Play,
										Reverse = profile.JoystickKeys.Reverse,
										Forward = profile.JoystickKeys.Forward
									}
									: null
							})
							.ToArray()
					},
				Presentation = new PresentationFile
				{
					LacedMode = draft.PresentationOptions.LacedMode.ToString(),
					PixelAspectMode = draft.PresentationOptions.PixelAspectMode.ToString()
				}
			};
		}

		private static bool IsDefaultInput(CopperScreenInputOptions input)
		{
			return string.Equals(input.Port1ProfileId, CopperScreenInputOptions.Default.Port1ProfileId, StringComparison.OrdinalIgnoreCase) &&
				string.Equals(input.Port2ProfileId, CopperScreenInputOptions.Default.Port2ProfileId, StringComparison.OrdinalIgnoreCase) &&
				input.ControllerProfiles.Count == CopperScreenInputOptions.Default.ControllerProfiles.Count &&
				input.ControllerProfiles.All(profile => CopperScreenInputOptions.Default.ControllerProfiles.Any(defaultProfile =>
					string.Equals(defaultProfile.Id, profile.Id, StringComparison.OrdinalIgnoreCase) &&
					defaultProfile.Kind == profile.Kind &&
					SameKeys(defaultProfile.JoystickKeys, profile.JoystickKeys)));
		}

		private static bool SameKeys(CopperScreenJoystickKeyMap left, CopperScreenJoystickKeyMap right)
			=> Enumerable.Range(0, CopperScreenJoystickKeyMap.Actions.Length)
				.All(i => left.Binding(i).SequenceEqual(right.Binding(i), StringComparer.OrdinalIgnoreCase));

		private static string FormatHardfileMountMode(AmigaHardfileMountMode mode)
			=> mode switch
			{
				AmigaHardfileMountMode.RigidDiskBlock => "rdb",
				AmigaHardfileMountMode.Partition => "partition",
				_ => "auto"
			};
	}

	private sealed class MachineFile
	{
		public string Model { get; set; } = "A500PAL";
		public string? Agnus { get; set; }
		public string? Denise { get; set; }
		public string? VideoStandard { get; set; }

		public int ChipRamKb { get; set; }

		public int PseudoFastRamKb { get; set; }

		public string? PseudoFastBase { get; set; }

		public int? RealFastRamKb { get; set; }

		public string? RealFastBase { get; set; }

		public int? RtgVramMb { get; set; }

		public bool? RtcEnabled { get; set; }
		public CopperScreenStartupDiagnostics? StartupDiagnostics { get; set; }

		public int FloppyDriveCount { get; set; }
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
		public string Source { get; set; } = "CopperStart";

		public string? Version { get; set; } = "1.3";

		public string? Path { get; set; }

		public string? MemoryAllocator { get; set; }
	}

	private sealed class MediaFile
	{
		public MediaDriveFile[]? Drives { get; set; }
	}

	private sealed class MediaDriveFile
	{
		public int Index { get; set; }

		public string? DiskPath { get; set; }

		public bool? WriteProtected { get; set; }
	}

	private sealed class HardDriveFile
	{
		public int Unit { get; set; }

		public string Path { get; set; } = string.Empty;

		public bool ReadOnly { get; set; }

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

		public static HardDrivePartitionFile? FromMetadata(AmigaHardfilePartitionMetadata? metadata)
		{
			if (metadata == null)
			{
				return null;
			}

			return new HardDrivePartitionFile
			{
				DeviceName = metadata.DeviceName,
				TableSize = metadata.TableSize,
				SizeBlockLongs = metadata.SizeBlockLongs,
				SectorOrigin = metadata.SectorOrigin,
				Surfaces = metadata.Surfaces,
				SectorsPerBlock = metadata.SectorsPerBlock,
				BlocksPerTrack = metadata.BlocksPerTrack,
				ReservedBlocks = metadata.ReservedBlocks,
				PreAllocBlocks = metadata.PreAllocBlocks,
				Interleave = metadata.Interleave,
				LowCylinder = metadata.LowCylinder,
				HighCylinder = metadata.HighCylinder,
				NumBuffers = metadata.NumBuffers,
				BufferMemoryType = metadata.BufferMemoryType,
				MaxTransfer = FormatOptionalHex(metadata.MaxTransfer),
				Mask = FormatOptionalHex(metadata.Mask),
				BootPriority = metadata.BootPriority,
				DosType = FormatOptionalHex(metadata.DosType)
			};
		}

		private static string? FormatOptionalHex(uint? value)
			=> value.HasValue ? "$" + value.Value.ToString("X8", System.Globalization.CultureInfo.InvariantCulture) : null;
	}

	private sealed class InputFile
	{
		public InputPortsFile? Ports { get; set; }

		public ControllerProfileFile[]? ControllerProfiles { get; set; }
	}

	private sealed class PresentationFile
	{
		public string LacedMode { get; set; } = CopperScreenLacedPresentationMode.CrtPhosphor.ToString();

		public string PixelAspectMode { get; set; } = CopperScreenPixelAspectMode.Lcd.ToString();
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

internal sealed record CopperScreenProfileSummary(string Id, string DisplayName, string Path, string? UnavailableReason = null, bool IsBundled = false)
{
	public bool IsAvailable => UnavailableReason == null;
	public override string ToString()
		=> DisplayName + (IsAvailable ? string.Empty : " — Not yet available");
}
