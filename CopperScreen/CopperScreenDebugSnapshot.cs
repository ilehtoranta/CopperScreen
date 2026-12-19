using System.Text;
using CopperMod.Amiga.Lightweight;

namespace CopperScreen;

// Own the paused copies. The UI never reads live hardware, buffers or trace rings.
internal sealed record CopperScreenDebugField(long Number, int Width, int Height, int PixelsPerClock,
    int[] Pixels, LightweightCopperExecution[] Copper, LightweightDmaTransfer[] Transfers)
{
    internal int ClocksPerLine => Width / PixelsPerClock;
}

internal sealed record CopperScreenDebugGraphics(int[] Palette, int Frequency, bool Recording,
    LightweightPaulaLevels[] Levels, CopperScreenDebugField? Field);

internal sealed record CopperScreenDebugStopContext(
    LightweightDebugStop? ExecutionStop, bool RegistersEdited, LightweightBeamPosition Beam,
    CopperScreenDebugStopAccess? Access, IReadOnlyList<string> Instructions);

internal sealed record CopperScreenDebugStopAccess(uint InstructionPc, uint Address, int Bytes, LightweightWatchKind Kind);

internal sealed class CopperScreenDebugSnapshot
{
	public CopperScreenDebugSnapshot(
		DateTimeOffset capturedAt,
		string reasonCode,
		string message,
		string profileName,
		string cpuBackendName,
		string diskName,
		string? diskPath,
		long frameNumber,
		CopperScreenDebugCpuSnapshot cpu,
		CopperScreenDriveState[] drives,
		string[] diagnostics,
		string[] disassembly,
		string[] stackWords)
	{
		CapturedAt = capturedAt;
		ReasonCode = reasonCode;
		Message = message;
		ProfileName = profileName;
		CpuBackendName = cpuBackendName;
		DiskName = diskName;
		DiskPath = diskPath;
		FrameNumber = frameNumber;
		Cpu = cpu;
		Drives = drives;
		Diagnostics = diagnostics;
		Disassembly = disassembly;
		StackWords = stackWords;
	}

	public DateTimeOffset CapturedAt { get; }

	public string ReasonCode { get; }

	public string Message { get; }

	public string ProfileName { get; }

	public string CpuBackendName { get; }

	public string DiskName { get; }

	public string? DiskPath { get; }

	public long FrameNumber { get; }

	public CopperScreenDebugCpuSnapshot Cpu { get; }

	public CopperScreenDriveState[] Drives { get; }

	public string[] Diagnostics { get; }

	public string[] Disassembly { get; }

	public string[] StackWords { get; }

    public uint[] InstructionAddresses { get; init; } = [];
    internal CopperScreenDebugStopContext? StopContext { get; init; }
    public CopperScreenDebugGraphics? Graphics { get; init; }
    public IReadOnlyDictionary<string, string> Inspector { get; init; } = new Dictionary<string, string>();

	public string ToReport()
	{
		var builder = new StringBuilder();
		builder.AppendLine("CopperScreen debugger snapshot");
		builder.AppendLine($"Captured: {CapturedAt:O}");
		builder.AppendLine($"Reason: {ReasonCode}");
		builder.AppendLine($"Message: {Message}");
		builder.AppendLine($"Profile: {ProfileName}");
		builder.AppendLine($"CPU backend: {CpuBackendName}");
		builder.AppendLine($"Disk: {DiskName}");
		if (!string.IsNullOrWhiteSpace(DiskPath))
		{
			builder.AppendLine($"Disk path: {DiskPath}");
		}

		builder.AppendLine($"Frame: {FrameNumber}");
		builder.AppendLine();
		builder.Append(Cpu.FormatRegisters());
		builder.AppendLine();
		builder.AppendLine("Drives:");
		for (var i = 0; i < Drives.Length; i++)
		{
			builder.AppendLine("  " + FormatDrive(Drives[i]));
		}

		if (Diagnostics.Length > 0)
		{
			builder.AppendLine();
			builder.AppendLine("Diagnostics:");
			for (var i = 0; i < Diagnostics.Length; i++)
			{
				builder.AppendLine("  " + Diagnostics[i]);
			}
		}

		builder.AppendLine();
		builder.AppendLine("Disassembly:");
		for (var i = 0; i < Disassembly.Length; i++)
		{
			builder.AppendLine("  " + Disassembly[i]);
		}

		builder.AppendLine();
		builder.AppendLine("Stack:");
		for (var i = 0; i < StackWords.Length; i++)
		{
			builder.AppendLine("  " + StackWords[i]);
		}

        foreach (var pane in Inspector)
        {
            builder.AppendLine();
            builder.AppendLine(pane.Key);
            builder.AppendLine(pane.Value);
        }
		return builder.ToString();
	}

	internal static string FormatDrive(CopperScreenDriveState drive)
	{
		if (!drive.Connected)
		{
			return $"DF{drive.Index}: not connected";
		}

		if (!drive.HasDisk)
		{
			return $"DF{drive.Index}: empty";
		}

		var flags = string.Concat(drive.ActiveDma ? 'D' : drive.MotorOn ? 'M' : '-', drive.Selected ? 'S' : '-', drive.WriteProtected ? 'P' : 'W');
		return $"DF{drive.Index}: cyl {drive.Cylinder:00}.{drive.Head} {flags} {drive.DiskName}";
	}
}

internal readonly record struct CopperScreenDebugCpuSnapshot(
	uint ProgramCounter,
	uint LastInstructionProgramCounter,
	ushort LastOpcode,
	ushort StatusRegister,
	uint UserStackPointer,
	uint SupervisorStackPointer,
	long Cycles,
	bool Halted,
	bool Stopped,
	uint[] DataRegisters,
	uint[] AddressRegisters,
	bool M68020StateEnabled = false,
	long NativeCycles = 0,
	uint VectorBaseRegister = 0,
	uint SourceFunctionCode = 0,
	uint DestinationFunctionCode = 0,
	uint CacheControlRegister = 0,
	uint CacheAddressRegister = 0,
	uint MasterStackPointer = 0,
	bool M68040StateEnabled = false,
	uint FpuControlRegister = 0,
	uint FpuStatusRegister = 0,
	uint FpuInstructionAddressRegister = 0,
	uint MmuTranslationControl = 0,
	uint MmuSupervisorRootPointer = 0,
	uint MmuUserRootPointer = 0,
	uint InstructionTransparentTranslation0 = 0,
	uint InstructionTransparentTranslation1 = 0,
	uint DataTransparentTranslation0 = 0,
	uint DataTransparentTranslation1 = 0,
	uint MmuStatus = 0,
	bool M68010StateEnabled = false)
{
	public string Flags
	{
		get
		{
			Span<char> flags = stackalloc char[5];
			flags[0] = (StatusRegister & M68kCpuState.Extend) != 0 ? 'X' : '-';
			flags[1] = (StatusRegister & M68kCpuState.Negative) != 0 ? 'N' : '-';
			flags[2] = (StatusRegister & M68kCpuState.Zero) != 0 ? 'Z' : '-';
			flags[3] = (StatusRegister & M68kCpuState.Overflow) != 0 ? 'V' : '-';
			flags[4] = (StatusRegister & M68kCpuState.Carry) != 0 ? 'C' : '-';
			return new string(flags);
		}
	}

	public string FormatRegisters()
	{
		var builder = new StringBuilder();
		builder.AppendLine($"PC={FormatAddress(ProgramCounter)}    LastPC={FormatAddress(LastInstructionProgramCounter)}");
		builder.AppendLine($"SR=${StatusRegister:X4} {Flags}   Opcode=${LastOpcode:X4}");
		builder.AppendLine($"USP={FormatAddress(UserStackPointer)}   SSP={FormatAddress(SupervisorStackPointer)}");
		builder.AppendLine($"Cycles={Cycles}   {(Halted ? "Halted" : Stopped ? "Stopped" : "Ready")}");
		builder.AppendLine();
		for (var i = 0; i < 8; i++)
			builder.AppendLine($"D{i}=${DataRegisters[i]:X8}    A{i}=${AddressRegisters[i]:X8}");

		if (M68010StateEnabled || M68020StateEnabled)
		{
			builder.AppendLine();
			builder.AppendLine($"VBR={FormatAddress(VectorBaseRegister)}   SFC={SourceFunctionCode}   DFC={DestinationFunctionCode}");
		}
		if (M68020StateEnabled)
		{
			builder.AppendLine($"MSP={FormatAddress(MasterStackPointer)}   Native cycles={NativeCycles}");
			builder.AppendLine($"CACR=${CacheControlRegister:X8}  CAAR=${CacheAddressRegister:X8}");
		}
		if (M68040StateEnabled)
		{
			builder.AppendLine();
			builder.AppendLine($"FPCR=${FpuControlRegister:X8}  FPSR=${FpuStatusRegister:X8}");
			builder.AppendLine($"FPIAR={FormatAddress(FpuInstructionAddressRegister)} TC=${MmuTranslationControl:X8}");
			builder.AppendLine($"SRP=${MmuSupervisorRootPointer:X8}   URP=${MmuUserRootPointer:X8}");
			builder.AppendLine($"MMUSR=${MmuStatus:X8}");
			builder.AppendLine($"ITT0=${InstructionTransparentTranslation0:X8}  ITT1=${InstructionTransparentTranslation1:X8}");
			builder.AppendLine($"DTT0=${DataTransparentTranslation0:X8}  DTT1=${DataTransparentTranslation1:X8}");
		}

		return builder.ToString();
	}

	private static string FormatAddress(uint address)
		=> $"${address:X8}";
}
