using Copper68k;
using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace CopperMod.Amiga.Lightweight;

/// <summary>
/// Independent A500 PAL execution boundary with OCS Denise and explicit Agnus.
/// </summary>
/// <remarks>
/// This engine owns memory, the canonical clock and reusable output buffers.
/// Device phases are explicit extension points; unsupported hardware is
/// reported instead of being delegated to the legacy scheduler.
/// </remarks>
public sealed partial class LightweightA500Machine : IM68kBus, IM68000BusCycleTiming, IDisposable
{
    private const int BatchProbeScalarInstructionBudget = 4;
    private const byte CiaAPortAResetLatch = 0xFC;
    private const byte CiaAPortAResetDataDirection = 0x03;
    public const uint CustomBase = 0x00DFF000;
    public const uint CiaABase = 0x00BFE000;
    public const uint CiaBBase = 0x00BFD000;
    public const uint RomBase = 0x00F80000;

    // A500 / 8371, default JP2: CPU A23 selects the expansion bank.
    // Gary decodes the low 2 MiB; A19/A20 alias the fitted 512 KiB.
    private const uint ChipRamCpuDecodeSize = 0x00200000;
    private readonly uint _chipRamCpuAddressMask;
    private readonly uint _chipRamDmaAddressMask;
    private readonly bool _dmaCanAddressSlowRam;

    private readonly LightweightA500Configuration _configuration;
    private readonly ushort _beamChipIdentification;
    private readonly int _cpuClockShift;
    private readonly byte[] _chipRam;
    private readonly byte[] _slowRam;
    private readonly byte[] _rom = new byte[512 * 1024];
    private const uint ExtensionRomBase = 0x00E0_0000;
    private readonly byte[] _extensionRom = new byte[512 * 1024];
    private bool _extensionRomLoaded;
    private bool _overlayUsesExtension;
    private int _extensionRomImageLength;
    private readonly LightweightClock _clock;
    private readonly LightweightBusArbiter _busArbiter = new();
    private readonly LightweightRegisters _registers;
    private readonly LightweightRealTimeClock? _rtc;
    private uint _chipBusLatch;
    private readonly LightweightCopper _copper;
    private readonly LightweightBitplanes _bitplanes;
    private readonly LightweightBlitter _blitter;
    private readonly LightweightSpriteDma _spriteDma;
    private readonly LightweightSprites _sprites;
    private readonly LightweightPaulaAudio _paula;
    private readonly LightweightPaulaSerial _serial = new();
    private readonly LightweightCia _ciaA = new();
    private readonly LightweightCia _ciaB;
    private readonly LightweightFloppyDrive[] _floppies;
    private long _nextDiskCycle = long.MaxValue;
    private long _nextSerialCycle = long.MaxValue;
    private int _selectedReaders;
    private LightweightDiskSerial _diskSerial = new();
    private LightweightDiskDma _diskDma = new();
    private LightweightKeyboard _keyboard;
    private byte _ciaBPortPins = 0xFF;
    private byte _parallelInputPins = 0xFF;
    private LightweightControllers _controllers;
    private readonly LightweightPotentiometers _pots = new();
    private bool _lightPenLatched;
    private ushort _lightPenVpos, _lightPenVhpos;
    private readonly LightweightVideo _video;
    private readonly M68kCoreFactory _cpuFactory = M68kCoreFactory.Default;
    private readonly LightweightAcceleratorBus? _acceleratorBus;
    private IM68kCore _cpu;
    private Func<long, int, bool>? _isNextCpuBusTransferAt;
    private IM68kBatchCore _batchCpu;
    private readonly LightweightCpuBoundary _cpuBoundary;
    private readonly bool _enableConservativeCpuLoopBatch;
    private LightweightInputState _input;
    private int _romImageOffset;
    private int _romImageLength;
    private bool _romLoaded;
    private bool _overlayEnabled;
    private long _completedFrames;
    // 329 lines fit in the fixed 1,024-stereo-sample buffer. The margin lets
    // brief resync holds finish one real field without splitting its output.
    internal const long MaximumOutputIntervalCycles = 329L * LightweightClock.CpuCyclesPerLine;
    private long _nextOutputCycle = MaximumOutputIntervalCycles;
    private bool _unsynchronizedField;
    private long _nextDeviceCycle = long.MaxValue;
    private long _nextVerticalBlankLatchCycle = long.MaxValue;
    private long _nextCiaInterruptCycle = long.MaxValue;
    private long _ciaATimedRequestCycle = long.MaxValue;
    private long _ciaBTimedRequestCycle = long.MaxValue;
    private long _nextInterruptPinEvaluationCycle = long.MaxValue;
    private long _blitterInterruptLatchCycle = long.MaxValue;
    private readonly long[] _interruptRequestVisibilityCycles = new long[15];
    private long _interruptEnableVisibilityCycle = long.MaxValue;
    private ushort _cpuVisibleIntena;
    private ushort _cpuVisibleIntreq;
    private int _interruptPinLevel;
    private long _interruptPinChangeCycle = long.MinValue;
    private long _ec020PendingInterruptBoundary = long.MinValue;
    private string? _unsupportedActiveFeature;
    private bool _disposed;

    public LightweightA500Machine(LightweightA500Configuration? configuration = null)
        : this(configuration, enableConservativeCpuLoopBatch: true)
    {
    }

    internal LightweightA500Machine(
        LightweightA500Configuration? configuration,
        bool enableConservativeCpuLoopBatch)
        : this(configuration, enableConservativeCpuLoopBatch, null)
    {
    }

    private LightweightA500Machine(
        LightweightA500Configuration? configuration,
        bool enableConservativeCpuLoopBatch,
        LightweightHdfBus? previousHardfiles,
        LightweightRealTimeClock? previousRtc = null, CopperDisk.AmigaHardfile? previousIde = null)
    {
        _configuration = configuration ?? new LightweightA500Configuration();
        ValidateCd32Configuration(_configuration);
        if (_configuration.NtscFloppy && (_configuration.Cd32Region.HasValue ||
            _configuration.AgnusModel is not (LightweightAgnusModel.Mos8372A or LightweightAgnusModel.Mos8374Alice)))
            throw new ArgumentException("NTSC floppy timing requires a non-CD32 8372A or Alice board.", nameof(configuration));
        _ciaB = new(compareTodRollover: !IsAga);
        _beamChipIdentification = IsEcsAgnus
            ? (ushort)((IsAga ? 0x2300 : 0x2000) | (_configuration.IsNtsc ? 0x1000 : 0))
            : (ushort)0;
        MotherboardClockHz = _configuration.IsNtsc
            ? LightweightPaulaAudio.NtscCpuFrequency : LightweightPaulaAudio.PalCpuFrequency;
        _paula = new(MotherboardClockHz);
        if (Cd32Region.HasValue)
        {
            _akiko = new(MotherboardClockHz);
            _cd32Pads = new();
            if (!_configuration.Cd32FmvRom.IsEmpty)
                _fmv = new(_configuration.Cd32FmvRom.Span, MotherboardClockHz, _configuration.Cd32FmvObserver);
        }
        _hasClockedStorage = _akiko is not null || _configuration.IdeMaster is not null || _configuration.HardfileTimings.Count != 0;
        _rtc = _configuration.RtcEnabled
            ? previousRtc?.CreateRestartClock(_configuration.RtcNowProvider) ?? new(_configuration.RtcNowProvider)
            : null;
        _clock = new(_configuration.AgnusModel != LightweightAgnusModel.Mos8371 ||
            _configuration.DeniseModel != LightweightDeniseModel.Mos8362, IsAga, _fmv is not null);
        if (_configuration.CpuModel is not (M68kCpuModel.M68000 or M68kCpuModel.M68010 or M68kCpuModel.M68EC020 or M68kCpuModel.M68020 or M68kCpuModel.M68030 or M68kCpuModel.M68040 or M68kCpuModel.M68060))
            throw new ArgumentException("Lightweight supports 68000/68010 and experimental 68EC020/68020/68030/68040/68060 OCS accelerators.", nameof(configuration));
        if (_configuration.CpuExecutionMode is not (M68kExecutionMode.Interpreter or M68kExecutionMode.Jit) ||
            _configuration.CpuExecutionMode == M68kExecutionMode.Jit && _configuration.CpuModel != M68kCpuModel.M68040)
            throw new ArgumentException("JIT execution requires the 68040 CPU model.", nameof(configuration));
        ValidateCpuClockMultiplier(_configuration.CpuClockMultiplier, _configuration.CpuModel, _configuration.CpuExecutionMode);
        _cpuClockShift = System.Numerics.BitOperations.TrailingZeroCount((uint)_configuration.CpuClockMultiplier);
        if (!Cd32Region.HasValue && _configuration.FloppyDriveCount is < 1 or > 4)
            throw new ArgumentOutOfRangeException(nameof(configuration), "Connect between one and four floppy drives.");
        _floppies = new LightweightFloppyDrive[_configuration.FloppyDriveCount];
        if (_configuration.FloppyDriveTypes.Count > _floppies.Length ||
            _configuration.FloppyDriveTypes.Any(type => !Enum.IsDefined(type)))
            throw new ArgumentException("Specify valid types for connected floppy drives only.", nameof(configuration));
        if (_configuration.FloppyTimings.Count > _floppies.Length)
            throw new ArgumentException("Specify timing for connected floppy drives only.", nameof(configuration));
        for (var i = 0; i < _floppies.Length; i++)
            _floppies[i] = new(i, i < _configuration.FloppyDriveTypes.Count ?
                _configuration.FloppyDriveTypes[i] : LightweightFloppyDriveType.DoubleDensity,
                i < _configuration.FloppyTimings.Count ? _configuration.FloppyTimings[i] : default);
        LightweightAgnus.ValidateMemory(_configuration.AgnusModel, _configuration.ChipRamBytes, _configuration.SlowRamBytes);
        if (!Enum.IsDefined(_configuration.DeniseModel)) throw new ArgumentOutOfRangeException(nameof(configuration), "Select 8362 or 8373 Denise.");
        if ((_configuration.AgnusModel == LightweightAgnusModel.Mos8374Alice) != (_configuration.DeniseModel == LightweightDeniseModel.Lisa4203))
            throw new ArgumentException("Alice and Lisa require the complete A1200 configuration.", nameof(configuration));
        if (IsAga && _configuration.CpuModel is M68kCpuModel.M68000 or M68kCpuModel.M68010)
            throw new ArgumentException("A1200 requires 68EC020 or a 68020/030/040/060 upgrade.", nameof(configuration));
        if (_configuration.A600 && (_configuration.CpuModel != M68kCpuModel.M68000 ||
            _configuration.AgnusModel != LightweightAgnusModel.Mos8375Pal2M ||
            _configuration.DeniseModel != LightweightDeniseModel.Mos8373 || _configuration.Cd32Region.HasValue))
            throw new ArgumentException("The A600 requires a 68000, PAL 8375 Agnus and 8373 Denise.", nameof(configuration));
        _a1200Io = IsAga || _configuration.A600 ? new(cd32: Cd32Region.HasValue) : null;
        if (_configuration.IdeMaster is not null && _a1200Io is null)
            throw new ArgumentException("Native Gayle IDE requires an A600 or A1200 motherboard.", nameof(configuration));
        _registers = new(IsEcsAgnus ? 0x001F_FFFEu : 0x0007_FFFEu);
        _copper = new(_registers.DmaAddressMask);
        _bitplanes = new(_registers.DmaAddressMask, IsEcsAgnus, IsAga);
        _blitter = new(_registers.DmaAddressMask, IsAga);
        _spriteDma = new(_registers.DmaAddressMask, IsEcsAgnus);
        _sprites = new(IsAga, _configuration.DeniseModel == LightweightDeniseModel.Mos8373);
        // ECS pointer storage is separate from the physical DRAM decoder.
        // With 512 KiB Chip, JP2 still selects CPU A23 for
        // the second bank; DMA A19 can address a fitted slow-RAM bank directly.
        _chipRamDmaAddressMask = _configuration.AgnusModel switch
        {
            LightweightAgnusModel.Mos8371 => 0x0007_FFFE,
            LightweightAgnusModel.Mos8372A => 0x000F_FFFE,
            _ => 0x001F_FFFE
        };
        _chipRamCpuAddressMask = _configuration.ChipRamBytes == 524288
            ? 0x0007_FFFFu : _chipRamDmaAddressMask | 1u;
        _dmaCanAddressSlowRam = IsEcsAgnus && _configuration.ChipRamBytes == 524288 && _configuration.SlowRamBytes == 524288;
        if (!LightweightFastRam.IsSupportedSize(_configuration.FastRamBytes) ||
            _configuration.FastRamBytes > LightweightA500Configuration.MaximumFastRamBytes(_configuration.CpuModel))
            throw new ArgumentOutOfRangeException(nameof(configuration), "Fast RAM supports standard sizes up to 8 MiB for 24-bit CPUs, or 1 GiB for full 32-bit CPUs.");
        if (_configuration.AudioSampleRate != 48_000 || _configuration.AudioChannels != 2)
            throw new ArgumentException("The lightweight A500 output supports 48 kHz stereo PCM.", nameof(configuration));

        _chipRam = new byte[_configuration.ChipRamBytes];
        if (IsAga && !_configuration.ClearChipRamOnPowerUp) InitializeAgaChipRam(_chipRam);
        _slowRam = new byte[_configuration.SlowRamBytes];
        if (_configuration.FastRamBytes != 0) _fastRam = new(_configuration.FastRamBytes);
        _video = new LightweightVideo(_configuration);
        if (_configuration.CpuExecutionMode == M68kExecutionMode.Jit)
        {
            var pages = 65536 + (_configuration.FastRamBytes > 8388608 ? _configuration.FastRamBytes / 256 : 0);
            _jitPageGenerations = new uint[pages]; _jitObservedPages = new bool[pages];
        }
        _acceleratorBus = _configuration.CpuModel switch
        {
            M68kCpuModel.M68000 or M68kCpuModel.M68010 => null,
            M68kCpuModel.M68040 when _cpuClockShift != 0 ||
                (IsAga && _configuration.CpuExecutionMode == M68kExecutionMode.Jit &&
                 _fastRam?.Identity.BusKind == AutoconfigBusKind.ZorroIII) => new LightweightAccelerated040Bus(this),
            _ => new LightweightAcceleratorBus(this, _configuration.CpuModel)
        };
        IM68kBus cpuBus = (IM68kBus?)_acceleratorBus ?? this;
        _cpu = CreateCpu(cpuBus);
        _batchCpu = (IM68kBatchCore)_cpu;
        BindCpuTiming();
        _cpuBoundary = (_configuration.CpuModel, _configuration.CpuExecutionMode) switch
        {
            (M68kCpuModel.M68040, M68kExecutionMode.Jit) => new Lightweight040JitCpuBoundary(this),
            (_, M68kExecutionMode.Jit) => new LightweightJitCpuBoundary(this),
            _ => new LightweightCpuBoundary(this)
        };
        _enableConservativeCpuLoopBatch = enableConservativeCpuLoopBatch;
        try
        {
            if (_configuration.IdeMaster is { } ide) _a1200Io!.Attach(ide, _configuration.StorageObserver, previousIde);
            if (_configuration.Hardfiles.Count != 0 || _configuration.HostDirectories.Count != 0)
                _hdf = new(this, _configuration.Hardfiles, previousHardfiles, _configuration.HostDirectories);
            if (_fastRam is not null || _hdf is not null || _fmv is not null)
            {
                var boards = new List<IAutoconfigBoard>(2);
                if (_fmv is not null) boards.Add(_fmv);
                if (_fastRam is not null) boards.Add(_fastRam);
                if (_hdf?.CopperHdf.IsPresent == true) boards.Add(_hdf.CopperHdf);
                if (_hdf?.HostFs is { } hostFs) boards.Add(hostFs);
                _autoconfig = new(boards);
            }
            InstallResetLoop();
            Reset();
        }
        catch { try { _hdf?.Dispose(); _a1200Io?.Dispose(); } finally { _cpu.Dispose(); } throw; }
    }

    private IM68kCore CreateCpu(IM68kBus cpuBus)
    {
        var cpuOptions = new M68kCoreOptions
        {
            ExecutionMode = _configuration.CpuExecutionMode,
            // A worker finishing a trace at a different guest instruction
            // would make even uninterrupted 68040 runs diverge.
            SynchronousJit = _configuration.CpuExecutionMode == M68kExecutionMode.Jit,
            DisableM68060FpuOnReset = _configuration.DisableM68060FpuOnReset
        };
        if (_cpuClockShift != 0)
            EnableUncachedFastRamTraces(cpuOptions);
        return IsAga && _configuration.CpuModel == M68kCpuModel.M68EC020
            ? _cpuFactory.CreateA1200Ec020(cpuBus)
            : _cpuFactory.Create(_configuration.CpuModel, cpuBus, cpuOptions);
    }

    private void BindCpuTiming()
    {
        if (_cpu is IM68000PipelineStateTransfer)
        {
            // The published CPU pin predates this timing query. Bind the optional
            // interface member once, before any CIA access.
            _isNextCpuBusTransferAt = typeof(IM68000PipelineStateTransfer)
                .GetMethod("IsNextBusTransferAt")?.CreateDelegate<Func<long, int, bool>>(_cpu);
        }
        if (UsesAcceleratedCpuClock && !IsEcsAgnus && !IsAga)
            _timedCpuBatchBoundary = GetTimedCpuBatchBoundaryRequest(_cpu);
    }

    public M68kCpuState Cpu => _cpu.State;
    public bool IsA600 => _configuration.A600;
    public M68kCpuModel CpuModel => _configuration.CpuModel;
    public LightweightAgnusModel AgnusModel => _configuration.AgnusModel;
    public LightweightDeniseModel DeniseModel => _configuration.DeniseModel;
    public bool RtcEnabled => _rtc is not null;
    internal bool IsEcsDenise => DeniseModel != LightweightDeniseModel.Mos8362;
    internal bool IsEcsAgnus => _configuration.AgnusModel != LightweightAgnusModel.Mos8371;
    internal uint DmaAddressMask => _registers.DmaAddressMask;
    public long Cycle => _clock.Cycle;
    public long CompletedFrames => _completedFrames;
    public int BeamLine => _clock.Line;
    public int BeamColorClock => _clock.ColorClock;
    private int BeamFieldFlags => _beamChipIdentification | (_clock.IsLongField ? 0x8000 : 0);
    private int BeamLongLineFlag => _clock.IsLongLine ? 0x0080 : 0;
    /// <summary>False while ERSY is waiting for an absent external HSYNC.
    /// The current profile has no external genlock source.</summary>
    public bool BeamSyncRunning => !_clock.SyncStopped;
    internal long BeamCycleOffset => _clock.BeamCycleOffset;
    public ReadOnlyMemory<int> Framebuffer => _video.Framebuffer;
    public int FramebufferWidth => _video.FramebufferWidth;
    public int FramebufferHeight => _video.FramebufferHeight;
    internal int ColorClocksPerLine => _clock.ColorClocksPerLine;
    internal int PreviousLineColorClocks => _clock.PreviousLineColorClocks;
    internal bool PreviousRasterLineWasLong => _clock.PreviousLineWasLong;
    internal bool IsLongRasterLine => _clock.IsLongLine;
    internal int MaximumLineColorClocks => _clock.AlternatingLines ? 228 : ColorClocksPerLine;
    internal int LineCycles => _clock.ColorClocksPerLine * 2;
    internal long LineStartCycle => _clock.LineStartCycle;
    internal int FieldLines => _clock.LinesThisField;
    internal bool DiwHighValid { get; private set; }
    internal LightweightDisplayWindow DmaDisplayWindow => LightweightDisplayWindow.Decode(
        _registers.Read(LightweightRegisters.Diwstrt), _registers.Read(LightweightRegisters.Diwstop),
        _registers.Read(LightweightRegisters.Diwhigh), IsEcsAgnus && DiwHighValid);
    public double VideoVBlankHz => (double)MotherboardClockHz / Math.Min(MaximumOutputIntervalCycles,
        (_clock.AlternatingLines ? 455.0 : _clock.ColorClocksPerLine * 2.0) * _clock.LinesThisField);
    /// <summary>Completed field PCM, interleaved left/right; valid until the next ExecuteFrame.
    /// The sample count follows the board clock and can vary between fields.</summary>
    public ReadOnlyMemory<short> AudioSamples => _paula.Audio;
    internal bool AudioProducesPcm => true;
    public ReadOnlyMemory<byte> ChipRam => _chipRam;
    public LightweightInputState Input => _input;
    /// <summary>Paula TXD logic level, including UARTBRK. Read on the execution owner.</summary>
    public bool SerialTransmitHigh => _serial.TransmitHigh;
    /// <summary>Apply an external RXD level at the current emulated cycle.</summary>
    public void SetSerialReceivePin(bool high)
    {
        _serial.SetReceivePin(high, _clock.Cycle);
        _nextSerialCycle = _serial.NextCycle;
        RefreshCiaInterruptCycle();
    }
    public int FloppyDriveCount => _floppies.Length;
    public bool IsAdfMounted => _floppies.Length != 0 && IsDriveMounted(0);
    public bool IsDriveMounted(int drive) => GetDrive(drive).Mounted;
    /// <summary>Read-only host metadata; sample on the hardware owner thread.</summary>
    public LightweightDriveState DriveState => _floppies.Length == 0 ? default : GetDriveState(0);
    public LightweightDriveState GetDriveState(int drive)
    {
        var floppy = GetDrive(drive);
        return new(floppy.Cylinder, floppy.Head, floppy.MotorOn, floppy.Selected,
            floppy.Selected && _diskDma.Active);
    }
    private LightweightFloppyDrive GetDrive(int drive)
        => (uint)drive < (uint)_floppies.Length ? _floppies[drive] :
            throw new ArgumentOutOfRangeException(nameof(drive), "Floppy drive is not connected.");
    public bool InterlaceEnabled => (_video.EffectiveBplcon0 & 4) != 0;
    public bool ProgrammableBeamEnabled => IsEcsAgnus && (_registers.Read(LightweightRegisters.Beamcon0) & 0x80) != 0;
    public bool AudioFilterControlEnabled =>
        ((_ciaA.ReadPortLatch(0) | ~_ciaA.ReadDataDirection(0)) & 2) == 0;
    internal long DiskSerialNextCycle => _nextDiskCycle;
    internal int DiskBitPosition => _floppies[0].BitPosition;
    internal int GetDiskBitPosition(int drive) => GetDrive(drive).BitPosition;
    internal long GetDiskNextCycle(int drive) => GetDrive(drive).NextBitCycle;
    internal ushort DiskInputShift => _diskSerial.Shift;
    internal bool DiskDmaActive => _diskDma.Active;
    internal bool DiskReadLineIdle => _diskSerial.IsIdle;
    internal bool DiskDmaWriting => _diskDma.Writing;
    internal int DiskDmaRemaining => _diskDma.Remaining;
    internal long DiskDmaNextCycle => _diskDma.NextCycle;
    public bool RomOverlayEnabled => _overlayEnabled;
    public string? UnsupportedActiveFeature =>
        _unsupportedActiveFeature ?? _video.UnsupportedActiveFeature;
    internal int LinesThisField => _clock.LinesThisField;
    public bool IsLongField => _clock.IsLongField;
    internal long NextFrameCycle
    {
        get
        {
            var output = _nextOutputCycle;
            if (output <= Cycle)
            {
                // Bounded output retires on a rasterline boundary. If a
                // nonstandard field reaches the limit mid-line, let that line
                // finish before attempting to publish it.
                output = _clock.SyncStopped ? (Cycle & ~1L) + LightweightClock.CpuCyclesPerColorClock :
                    _clock.NextLineCycle;
            }
            return Math.Min(_clock.NextFrameCycle, output);
        }
    }
    internal long NextDeviceCycle => _nextDeviceCycle;
    internal ushort Dmacon => _registers.Dmacon;
    internal ushort Adkcon => _registers.Adkcon;
    internal ushort Intena => _registers.Intena;
    internal ushort Intreq => _registers.Intreq;
    internal int InterruptPinLevel => _interruptPinLevel;
    internal long InterruptPinChangeCycle => _interruptPinChangeCycle;
    internal byte CiaAInterruptMask => _ciaA.InterruptMask;
    internal byte CiaAPendingInterrupts => _ciaA.PendingInterrupts;
    internal byte CiaBInterruptMask => _ciaB.InterruptMask;
    internal byte CiaBPendingInterrupts => _ciaB.PendingInterrupts;
    internal uint CiaATod => _ciaA.TodCounter;
    internal uint CiaBTod => _ciaB.TodCounter;
    private long _ciaATodPulseCycle = long.MaxValue;
    private long _ciaBTodPulseCycle = long.MaxValue;
    private bool UsesPhasedPalTod => !IsAga && _clock.UsesFixedPalSync;
    internal long KeyboardNextCycle => _keyboard.NextCycle;
    internal bool KeyboardWaitingForHandshake => _keyboard.WaitingForHandshake;
    internal long NextCiaInterruptCycle => _nextCiaInterruptCycle;
    internal long CopperNextCycle => _copper.NextCycle;
    internal long CopperPendingOutputCycle => _copper.PendingOutputCycle;
    internal long CopperLastOutputCycle => _copper.LastOutputCycle;
    internal ushort CopperLastBusWord => _copper.LastBusWord;
    internal long CopperLastAcceptedInputCycle => _copper.LastAcceptedInputCycle;
    internal long CopperLastInstructionFirstInputCycle => _copper.LastInstructionFirstInputCycle;
    internal long CopperLastMoveCycle => _copper.LastMoveCycle;
    internal uint CopperProgramCounter => _copper.ProgramCounter;
    internal bool CopperWaiting => _copper.IsWaiting;
    internal long BitplaneNextCycle => _bitplanes.NextCycle;
    internal long BitplanePendingOutputCycle => _bitplanes.PendingOutputCycle;
    internal long BitplaneLastInputCycle => _bitplanes.LastInputCycle;
    internal long BitplaneLastOutputCycle => _bitplanes.LastOutputCycle;
    internal int BitplaneLastPlane => _bitplanes.LastPlane;
    internal uint BitplaneLastAddress => _bitplanes.LastAddress;
    internal bool BitplaneRunActive => _bitplanes.RunActive;
    internal long VideoNextCycle => _video.NextCycle;
    internal bool VideoActive => _video.Active;
    internal bool BlitterBusy => _blitter.Active;
    internal bool BlitterStatusBusy => _blitter.Busy;
    internal bool BlitterZero => _blitter.Zero;
    internal bool BlitterActive => _blitter.Active;
    internal bool BlitterSupportsDescendingFill => true;
    internal bool BlitterSupportsLineMode => true;
    internal bool BlitterEffectiveNasty => _blitter.EffectiveNasty;
    internal long BlitterNextCycle => _blitter.NextCycle;
    internal long BlitterPendingOutputCycle => _blitter.PendingOutputCycle;
    internal long BlitterLastAcceptedInputCycle => _blitter.LastAcceptedInputCycle;
    internal long BlitterLastOutputCycle => _blitter.LastBusOutputCycle;
    internal long BlitterLastCompletionCycle => _blitter.LastCompletionCycle;
    internal long BlitterLastTerminationCycle => _blitter.LastTerminationCycle;
    internal long SpriteNextCycle => _sprites.NextCycle;
    internal long SpriteLastRegisterInputCycle => _sprites.LastRegisterInputCycle;
    internal long SpriteDmaNextCycle => _spriteDma.NextCycle;
    internal long SpriteDmaPendingOutputCycle => _spriteDma.PendingOutputCycle;
    internal uint SpriteDmaPendingAddress => _spriteDma.PendingAddress;
    internal long SpriteDmaLastInputCycle => _spriteDma.LastInputCycle;
    internal long SpriteDmaLastOutputCycle => _spriteDma.LastOutputCycle;
    internal int SpriteDmaLastChannel => _spriteDma.LastChannel;
    internal int SpriteDmaLastWord => _spriteDma.LastWord;
    internal uint SpriteDmaLastAddress => _spriteDma.LastAddress;
    internal long PaulaNextCycle => _paula.NextCycle;

    public static IReadOnlyList<string> UnsupportedFeatures { get; } = new[]
    {
        "AGA CPU/Copper page-mode sprite bus residue and A2024 external scan-converter",
        "floppy formats beyond CopperDisk DD ADF/ADZ/DMS/IPF/SCP; live flux/multirevolution playback and preserved-track writes",
        "physical IDE/SCSI controllers",
        "save states",
        "AGA combined HAM/dual playfield, nonstandard HAM plane counts and dual-playfield priorities",
        "hires output with a 454-pixel framebuffer (select 908 for native OCS output)",
        "keyboard MCU scan/debounce and physical reset-pulse duration; CIA sub-E-clock pipeline quirks",
        "physical paddle RC tolerances, controller adapters and mouse quadrature phase",
        "physical TOD pulse/debounce phases and comparator-write glitches (bounded raster-TOD model only)",
        "nonstandard spindle speed, silicon-exact analog disk recovery/precompensation and flux-preserving write splices",
        "external genlock and chip-test beam-counter repositioning beyond VPOSW LOF",
        "undocumented 227-CCK wrap-dummy bus data"
    };

    public void Reset()
    {
        ThrowIfDisposed();
        _autoconfig?.ResetConfiguration();
        _hdf?.Reset();
        // The 8371, 8372A and NTSC boards start ROM boots with LOF clear.
        // The 262-line NTSC field keeps the 227/228 CCK alternation aligned
        // across the field boundary.
        var startsWithShortField = _romLoaded &&
            (LightweightAgnus.PalRomStartsWithShortField(AgnusModel) || _configuration.IsNtsc);
        _clock.Reset(longField: !startsWithShortField);
        _debugger?.OnColdReset();
        _adaptiveCpuClockMultiplier = 0;
        _adaptiveCpuCycleOffset = 0;
        _chipBusLatch = 0;
        _registers.Reset();
        _refreshPointer = IsAga ? 0x001F_FFFEu : 0;
        _a1200Io?.Reset();
        _akiko?.Reset(0, cold: true);
        _cd32Pads?.Reset(cold: true);
        _cd32TodLines = 1;
        _ciaATodPulseCycle = _ciaBTodPulseCycle = long.MaxValue;
        _rtc?.ResetControlRegisters();
        ResetEcsRegisters();
        _copper.Reset();
        _bitplanes.Reset();
        _blitter.Reset();
        _spriteDma.Reset(_clock.FrameStartCycle);
        _sprites.Reset();
        _serial.Reset();
        _nextSerialCycle = long.MaxValue;
        _paula.Reset();
        _ciaA.Reset(CiaAPortAResetLatch, CiaAPortAResetDataDirection);
        _ciaB.Reset();
        // ROM-free diagnostics start synchronized; native cold boot includes
        // the keyboard's slow synchronization and FD/held-key/FE stream.
        _keyboard.Reset(coldStart: _romLoaded);
        _ciaBPortPins = 0xFF;
        _parallelInputPins = 0xFF;
        _controllers = default;
        _pots.Reset();
        _lightPenLatched = false;
        _input = default;
        foreach (var drive in _floppies) drive.ResetControl();
        _diskSerial.Reset();
        _diskDma.Reset();
        RefreshDiskSchedule();
        _video.Reset();
        _overlayEnabled = _romLoaded;
        InvalidateCpuMemoryMap();
        _completedFrames = 0;
        _nextOutputCycle = MaximumOutputIntervalCycles;
        _unsynchronizedField = false;
        _nextDeviceCycle = long.MaxValue;
        _nextStorageCycle = long.MaxValue;
        _nextVerticalBlankLatchCycle = long.MaxValue;
        _nextCiaInterruptCycle = _ciaATimedRequestCycle = _ciaBTimedRequestCycle = long.MaxValue;
        _nextInterruptPinEvaluationCycle = long.MaxValue;
        _blitterInterruptLatchCycle = long.MaxValue;
        Array.Fill(_interruptRequestVisibilityCycles, long.MaxValue);
        _interruptEnableVisibilityCycle = long.MaxValue;
        _cpuVisibleIntena = 0;
        _cpuVisibleIntreq = 0;
        _interruptPinLevel = 0;
        _interruptPinChangeCycle = long.MinValue;
        _ec020PendingInterruptBoundary = long.MinValue;
        _unsupportedActiveFeature = null;
        var stackPointer = ReadLongRaw(0);
        var programCounter = ReadLongRaw(4);
        if (!_romLoaded)
        {
            if (stackPointer == 0 || stackPointer >= _chipRam.Length)
                stackPointer = (uint)(_chipRam.Length - 4);
            var programCounterInChipRam = programCounter < _chipRam.Length;
            var programCounterInRom = TryGetRomRange(programCounter, 2, out _, out _);
            if (programCounter == 0 || (!programCounterInChipRam && !programCounterInRom))
                programCounter = 0x1000;
        }
        _cpu.Reset(programCounter, stackPointer);
        _input = default;
        RefreshCiaInterruptCycle();
        _bitplanes.OnFrameStart(_clock.FrameStartCycle, this);
        RefreshNextDeviceCycle();
        if (_akiko is not null) RefreshStorageSchedule(Cycle);
    }

    public void ExecuteFrame() => ExecuteFrameCore(null, 0);

    internal bool ExecuteFrameWithFallbackBudget(long hostDeadline, int backoffMultiplier)
    {
        if (_cpuBoundary is not Lightweight040JitCpuBoundary boundary || !UsesAcceleratedCpuClock)
            throw new InvalidOperationException("A host fallback budget requires an accelerated 68040 JIT.");

        boundary.SetHostFallbackDeadline(hostDeadline);
        try
        {
            return ExecuteFrameCore(boundary, backoffMultiplier);
        }
        finally
        {
            boundary.SetHostFallbackDeadline(0);
        }
    }

    private bool ExecuteFrameCore(Lightweight040JitCpuBoundary? adaptiveBoundary, int backoffMultiplier)
    {
        ThrowIfDisposed();
        var targetCompletedFrames = _completedFrames + 1;
        var backedOff = false;
        while (_completedFrames < targetCompletedFrames)
        {
            var frameBoundary = NextFrameCycle;
            if (_cpu.State.Halted)
            {
                AdvanceHardwareTo(frameBoundary);
                SynchronizeCpuToBoardCycle(frameBoundary);
                continue;
            }

            if (_cpu.State.Stopped)
            {
                // The A500 chipset modeled here can assert at most IPL6. A
                // STOPped 68000 masking level 6 or 7 therefore cannot wake
                // before the caller's frame boundary. Devices still execute
                // every physical phase inside AdvanceHardwareTo; this only
                // removes one host ExecuteFrame iteration per active CCK.
                var interruptMask = (_cpu.State.StatusRegister >> 8) & 0x07;
                var wakeCycle = interruptMask >= 6
                    ? frameBoundary
                    : ClampCpuBatchTarget(frameBoundary);
                AdvanceHardwareTo(wakeCycle);
                SynchronizeCpuToBoardCycle(wakeCycle);
                _ = DispatchPendingCpuInterrupt();
                continue;
            }

            if (DispatchPendingCpuInterrupt())
            {
                continue;
            }

            if (!_enableConservativeCpuLoopBatch ||
                (_configuration.CpuExecutionMode != M68kExecutionMode.Jit && !IsConservativeCpuLoopCandidate()))
            {
                ExecuteScalarFallbackQuantum(frameBoundary);
                continue;
            }

            if (_cpuBoundary is Lightweight040JitCpuBoundary m68040Boundary)
                m68040Boundary.BeginFrameProbe(targetCompletedFrames);
            else
                _cpuBoundary.BeginBatchProbe(BatchProbeScalarInstructionBudget);
            var executed = _batchCpu.ExecuteInstructions(
                int.MaxValue,
                ToCpuCycle(frameBoundary),
                _cpuBoundary);
            if (adaptiveBoundary is { HostFallbackBudgetExpired: true })
            {
                // The CPU returned at an instruction boundary with hardware
                // synchronized. Rebase before computing the next CPU deadline.
                SetAcceleratedCpuClockMultiplier(backoffMultiplier);
                adaptiveBoundary.PaceFallbackForRemainingField();
                backedOff = true;
                continue;
            }
            if (executed == 0 && _completedFrames < targetCompletedFrames && !_cpu.State.Stopped && !_cpu.State.Halted)
            {
                ExecuteScalarFallbackQuantum(frameBoundary);
            }
        }
        return backedOff;
    }

    private bool IsConservativeCpuLoopCandidate()
    {
        const ushort nop = 0x4E71;
        const ushort branchBackOneWord = 0x60FC;
        var programCounter = NormalizeCpuAddress(_cpu.State.ProgramCounter);
        if (!TryPeekInstructionWord(programCounter, out var opcode))
        {
            return false;
        }

        if (opcode == nop)
        {
            return TryPeekInstructionWord(
                unchecked(programCounter + 2),
                out var branch) &&
                branch == branchBackOneWord;
        }

        return opcode == branchBackOneWord &&
            programCounter >= 2 &&
            TryPeekInstructionWord(programCounter - 2, out var previous) &&
            previous == nop;
    }

    internal bool TryPeekInstructionWord(uint address, out ushort value)
    {
        if (address > 0xFFFFFF)
        {
            if (_fastRam?.ContainsRange(address, 2) == true)
            { value = (ushort)((ReadExpansionByte(address) << 8) | ReadExpansionByte(address + 1)); return true; }
            value = 0; return false;
        }
        address &= 0x00FF_FFFFu;
        var readable =
            address + 1 < ChipRamCpuDecodeSize ||
            address >= 0x00C00000 &&
                address + 1 < 0x00C00000 + _slowRam.Length ||
            _fastRam?.ContainsRange(address, 2) == true ||
            TryGetRomRange(address, 2, out _, out _);
        if (!readable)
        {
            value = 0;
            return false;
        }

        value = ReadWordRaw(address);
        return true;
    }

    private void ExecuteScalarFallbackQuantum(long targetCycle)
    {
        var cpu = _cpu;
        var state = cpu.State;
        var targetCpuCycle = ToCpuCycle(targetCycle);
        while (state.Cycles < targetCpuCycle)
        {
            if (DispatchPendingCpuInterrupt())
            {
                continue;
            }

            if (state.Halted || state.Stopped)
            {
                return;
            }

            var previousCycle = state.Cycles;
            cpu.ExecuteInstruction();
            // Cached EC020 instructions can retire while the board is still in
            // the same cycle. The instruction boundary still advances.
            if (state.Cycles <= previousCycle &&
                (state.Cycles < previousCycle || _configuration.CpuModel != M68kCpuModel.M68EC020 ||
                 state.ProgramCounter == state.LastInstructionProgramCounter))
            {
                throw new InvalidOperationException(
                    "The CPU core did not advance the lightweight clock.");
            }

            AdvanceHardwareTo(ToBoardCycle(state.Cycles));
        }
    }

    public void SubmitInput(LightweightInputState input)
    {
        ThrowIfDisposed();
        if (input.KeyCode != 0 && (input.KeyCode & 0xFF00) != 0x0100)
            throw new ArgumentOutOfRangeException(nameof(input), "KeyCode must be zero (no key) or 0x100 | raw key byte.");
        if ((input.MouseButtons & ~7) != 0 || (input.JoystickPort0 & 0x40) != 0 ||
            (input.JoystickPort1 & 0xC0) != 0)
            throw new ArgumentOutOfRangeException(nameof(input), "Unsupported controller flags.");
        if (input.KeyCode != 0) SubmitKey((byte)input.KeyCode);
        _pots.Advance(Cycle, ReadControllerPotPins(_registers.Read(0x034)));
        _input = input;
        _controllers.Submit(input);
    }

    /// <summary>Attach an ideal paddle pair. Values are capacitor charge times
    /// measured in horizontal scan periods; call on the machine owner thread.</summary>
    public void SetPaddlePosition(int port, byte x, byte y)
    {
        if ((uint)port > 1) throw new ArgumentOutOfRangeException(nameof(port));
        _pots.SetPosition(port, x, y, Cycle, ReadControllerPotPins(_registers.Read(0x034)));
    }

    /// <summary>Pulse the light-pen beam trigger at the current canonical cycle.</summary>
    public void TriggerLightPen()
    {
        if ((_video.EffectiveBplcon0 & 8) == 0 || _lightPenLatched || _clock.Line < 25) return;
        _lightPenVpos = (ushort)(BeamFieldFlags | ((_clock.Line >> 8) & (IsEcsAgnus ? 7 : 1)));
        _lightPenVhpos = (ushort)(((_clock.Line & 255) << 8) | ((_clock.ColorClock + 4) % _clock.ColorClocksPerLine));
        _lightPenLatched = true;
    }

    /// <summary>Queue a raw Amiga key transition (bit 7 means release).
    /// Call on the hardware owner thread at the desired machine-cycle boundary.
    /// Host key mapping/repeat/caps-lock translation is outside the engine.</summary>
    public void SubmitKey(byte rawKey)
    {
        ThrowIfDisposed();
        if (!_keyboard.Enqueue(rawKey, _clock.Cycle))
            throw new InvalidOperationException("Keyboard type-ahead buffer is full (10 queued keycodes).");
        RefreshCiaInterruptCycle();
    }

    /// <summary>Set a physical Amiga key (0..0x77) on the owner thread between
    /// execution calls. Includes repeat suppression, Caps Lock and A500 reset.</summary>
    public void SetKeyState(byte key, bool down)
    {
        ThrowIfDisposed();
        if (key >= 0x78) throw new ArgumentOutOfRangeException(nameof(key));
        var wasReset = _keyboard.ResetChord;
        _keyboard.SetKeyState(key, down, Cycle);
        if (!wasReset && _keyboard.ResetChord)
        {
            // Dedicated A500 reset, not the A2000 warning protocol. The host
            // transition is already at a CPU instruction boundary.
            var cycle = Cycle;
            ResetExternalDevices(cycle);
            _cpu.Reset(ReadLongRaw(4), ReadLongRaw(0));
            SynchronizeCpuToBoardCycle(cycle);
        }
        RefreshCiaInterruptCycle();
    }

    public bool KeyboardCapsLockOn => _keyboard.CapsLockOn;

    /// <summary>External CIA-B SP/CNT levels at the current owner-thread cycle.
    /// CIA-A is wired to the emulated keyboard.</summary>
    public void SetCiaBSerialPins(bool spHigh, bool cntHigh)
    {
        ThrowIfDisposed();
        HandleCiaInterrupt(false, _ciaB.SetSerialPins(spHigh, cntHigh, Cycle));
        UpdateFloppyControlPins(Cycle);
        RefreshCiaInterruptCycle();
    }

    public bool CiaBSerialDataHigh => _ciaB.SerialDataPinHigh;
    public bool CiaBSerialClockHigh => _ciaB.SerialClockPinHigh;

    /// <summary>External parallel data levels; input DDR bits sample these.</summary>
    public void SetParallelDataPins(byte pins)
    {
        ThrowIfDisposed();
        _parallelInputPins = pins;
    }

    /// <summary>External parallel-port acknowledge (/FLAG on CIA-A).</summary>
    public void SetParallelAcknowledgePin(bool high)
    {
        ThrowIfDisposed();
        HandleCiaInterrupt(true, _ciaA.SetFlagPin(high, Cycle));
        RefreshCiaInterruptCycle();
    }

    public bool ParallelStrobeHigh => _ciaA.PcHigh(Cycle);
    public byte ParallelOutputPins => _ciaA.ReadPort(1, _parallelInputPins, Cycle);
    /// <summary>Optional guest parallel-port marker with the CPU and bus cycle at the write.</summary>
    public event Action<byte, long, long>? ParallelDataWritten;

    public void LoadKickstart(ReadOnlySpan<byte> image, uint baseAddress = RomBase)
    {
        ThrowIfDisposed();
        if (_akiko is not null) throw new InvalidOperationException("Use LoadCd32Rom for this motherboard.");
        if (image.Length is not (0x40000 or 0x80000))
            throw new ArgumentException("The A500 engine accepts 256 KiB or 512 KiB Kickstart images.", nameof(image));

        // A standard 256 KiB part ignores A18 in the 512 KiB ROM bank.
        var mappedBase = image.Length == 0x40000 && baseAddress == RomBase ? RomBase + 0x40000u : baseAddress;
        if (mappedBase < RomBase || mappedBase >= RomBase + (uint)_rom.Length || image.Length > _rom.Length - (mappedBase - RomBase))
            throw new ArgumentOutOfRangeException(nameof(baseAddress));
        _rom.AsSpan().Clear();
        _romImageOffset = (int)(mappedBase - RomBase);
        _romImageLength = image.Length;
        image.CopyTo(_rom.AsSpan(_romImageOffset, image.Length));
        if (_romImageOffset == 0x40000 && image.Length == 0x40000)
        {
            image.CopyTo(_rom);
            _romImageOffset = 0;
            _romImageLength = _rom.Length;
        }
        _romLoaded = true;
        _extensionRomLoaded = false;
        _overlayUsesExtension = false;
        _extensionRomImageLength = 0;
        Reset();
    }

    /// <summary>Map an optional 256 KiB or 512 KiB extension beside Kickstart.</summary>
    public void LoadExtensionRom(ReadOnlySpan<byte> image)
    {
        ThrowIfDisposed();
        if (_akiko is not null) throw new InvalidOperationException("Use LoadCd32Rom for this motherboard.");
        if (image.Length is not (0x40000 or 0x80000))
            throw new ArgumentException("The extension ROM must be 256 KiB or 512 KiB.", nameof(image));
        image.CopyTo(_extensionRom);
        _extensionRomImageLength = image.Length;
        _extensionRomLoaded = true;
        _overlayUsesExtension = BinaryPrimitives.ReadUInt16BigEndian(image) == 0x1114;
        InvalidateCpuMemoryMap();
    }

    public void MountAdf(ReadOnlySpan<byte> image) => MountAdf(0, image);

    /// <summary>Changes the write-protect tab of a connected drive. Defaults to protected.</summary>
    public void SetDriveWriteProtected(int drive, bool writeProtected)
        => GetDrive(drive).WriteProtected = writeProtected;

    public bool IsDriveWriteProtected(int drive) => GetDrive(drive).WriteProtected;
    public bool IsDriveDirty(int drive) => GetDrive(drive).IsDirty;
    public LightweightFloppyFormat GetDriveFormat(int drive) => GetDrive(drive).Format;
    public bool CanWriteDrive(int drive) => GetDrive(drive).CanWrite;

    /// <summary>Decode and mount preserved read-only IPF media on the owner thread.</summary>
    public void MountIpf(int drive, ReadOnlySpan<byte> image) => MountIpf(drive, LightweightIpfImage.Prepare(image));

    /// <summary>Mount previously prepared, permanently read-only IPF tracks.</summary>
    public void MountIpf(int drive, LightweightIpfImage image)
    {
        ThrowIfDisposed();
        var floppy = GetDrive(drive);
        floppy.MountIpf(image);
        _diskSerial.OnDriveChanged(floppy, Cycle, mediaChanged: true);
        RefreshDiskSchedule();
        RefreshNextDeviceCycle();
    }

    public void MountIpf(ReadOnlySpan<byte> image) => MountIpf(0, image);

    /// <summary>Attach prepared ADF, ADZ, DMS, extended ADF, IPF or SCP media.
    /// Standard and modern extended ADF are writable. Preparation/validation precedes replacement.</summary>
    public void MountDisk(int drive, LightweightFloppyImage image)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(image);
        var floppy = GetDrive(drive);
        if (image.Tracks is { } tracks) floppy.MountPreserved(tracks, image.Format);
        else if (image.CanWrite) floppy.Mount(image.Sectors!);
        else floppy.MountReadOnly(image.Sectors!, image.Format);
        _diskSerial.OnDriveChanged(floppy, Cycle, mediaChanged: true);
        RefreshDiskSchedule();
        RefreshNextDeviceCycle();
    }

    public void MountDisk(int drive, ReadOnlySpan<byte> image, string name)
        => MountDisk(drive, LightweightFloppyImage.Prepare(image, name));

    /// <summary>Copies current standard sectors. Rejects incomplete/custom tracks.
    /// Call on the machine owner thread; export does not change the mounted medium.</summary>
    public byte[] ExportAdf(int drive = 0) => GetDrive(drive).ExportAdf();

    /// <summary>Copies standard ADF sectors or, for custom DD tracks, a modern UAE-1ADF image.
    /// Call on the machine owner thread before replacing or ejecting the disk.</summary>
    public byte[] ExportFloppyImage(int drive = 0) => GetDrive(drive).ExportAdf(allowExtended: true);

    /// <summary>Acknowledge a successfully persisted export on the owner thread.</summary>
    public void MarkAdfSaved(int drive) => GetDrive(drive).MarkSaved();

    public void MountAdf(int drive, ReadOnlySpan<byte> image)
    {
        ThrowIfDisposed();
        var floppy = GetDrive(drive);
        floppy.Mount(image);
        _diskSerial.OnDriveChanged(floppy, Cycle, mediaChanged: true);
        RefreshDiskSchedule();
        RefreshNextDeviceCycle();
    }

    public void EjectAdf() => EjectAdf(0);

    public void EjectAdf(int drive)
    {
        ThrowIfDisposed();
        var floppy = GetDrive(drive);
        floppy.Eject();
        _diskSerial.OnDriveChanged(floppy, Cycle, mediaChanged: true);
        RefreshDiskSchedule();
        RefreshNextDeviceCycle();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try { _hdf?.Dispose(); _a1200Io?.Dispose(); _akiko?.Dispose(); }
        finally { _cpu.Dispose(); }
    }

    // Agnus owns a single CCK for the transfer, but the 68000 bus cycle
    // occupies four CPU clocks. Keep data readiness separate from the next
    // address phase so adjacent CPU accesses cannot consume adjacent CCKs.
    int IM68000BusCycleTiming.M68000BusCycleStartDelay => LightweightBusArbiter.SlotCycles;

    bool IM68000BusCycleTiming.RequiresExactM68000PipelineFallback => true;

    M68000BusAccessTiming IM68000BusCycleTiming.GetM68000BusAccessTiming(
        uint address, M68kOperandSize size, M68kBusAccessKind accessKind,
        bool isWrite, long requestedCycle, long completedCycle)
    {
        var lastAddress = size == M68kOperandSize.Long ? unchecked(address + 2) : address;
        if (UsesAgnusBus(lastAddress))
            return new(completedCycle, completedCycle + LightweightBusArbiter.SlotCycles);

        var cia = DecodeCiaSelect(lastAddress);
        if (cia != CiaSelect.None && (size != M68kOperandSize.Byte || (cia & CiaByteLane(lastAddress)) != 0))
        {
            // CIA register effects occur at the strobe. The 68000 holds the
            // peripheral bus through the rest of the E-clock transfer.
            var peripheralEnd = completedCycle + CiaBusTailCycles;
            return new(peripheralEnd, peripheralEnd);
        }

        // Two non-contended word phases share the completion stamp. Otherwise
        // the first phase has already elapsed when the last word completes.
        var clocks = size == M68kOperandSize.Long && !UsesAgnusBus(address) &&
            DecodeCiaSelect(address) == CiaSelect.None ? 8 : 4;
        return new(completedCycle, Math.Max(requestedCycle, completedCycle) + clocks);
    }

    public byte ReadByte(uint address, ref long cycle, M68kBusAccessKind accessKind)
    {
        if (address > 0x00FF_FFFF && _acceleratorBus is { } bus)
            return bus.ReadByte(address, ref cycle, accessKind);
        var chipTransfer = GrantCpuWord(address, cycle, out var grantedCycle, out var completedCycle, byteAccess: true);
        var value = ReadByteAt(address, grantedCycle, chipTransfer);
        AdvanceHardwareTo(completedCycle);
        cycle = completedCycle;
        return value;
    }

    public ushort ReadWord(uint address, ref long cycle, M68kBusAccessKind accessKind)
    {
        if (((address & 1) != 0 || address > 0x00FF_FFFF) && _acceleratorBus is { } bus)
            return bus.ReadWord(address, ref cycle, accessKind);
        var chipTransfer = GrantCpuWord(address, cycle, out var grantedCycle, out var completedCycle);
        var value = ReadWordAt(address, grantedCycle);
        if (chipTransfer) _chipBusLatch = value;
        AdvanceHardwareTo(completedCycle);
        cycle = completedCycle;
        return value;
    }

    public uint ReadLong(uint address, ref long cycle, M68kBusAccessKind accessKind)
    {
        // Public machine access uses motherboard cycles, including on a clock-multiplied 040.
        if (_acceleratorBus is { } bus)
            return bus.ReadLong(address, ref cycle, accessKind);
        var firstChipTransfer = GrantCpuWord(address, cycle, out var firstWordCycle, out var firstCompletedCycle);
        var high = ReadWordAt(address, firstWordCycle);
        if (firstChipTransfer && !IsAga) _chipBusLatch = high;
        AdvanceHardwareTo(firstCompletedCycle);
        var secondAddress = unchecked(address + 2) & 0x00FF_FFFF;
        var secondRequestCycle = GetLongwordSecondRequestCycle(address, secondAddress, firstWordCycle, firstCompletedCycle);
        var secondChipTransfer = GrantCpuWord(secondAddress, secondRequestCycle, out var secondWordCycle, out var completedCycle);
        var low = ReadWordAt(secondAddress, secondWordCycle);
        if (secondChipTransfer && !IsAga) _chipBusLatch = low;
        AdvanceHardwareTo(completedCycle);
        cycle = completedCycle;
        return ((uint)high << 16) | low;
    }

    public void WriteByte(uint address, byte value, ref long cycle, M68kBusAccessKind accessKind)
    {
        if (address > 0x00FF_FFFF && _acceleratorBus is { } bus)
        {
            bus.WriteByte(address, value, ref cycle, accessKind);
            return;
        }
        var chipTransfer = GrantCpuWord(address, cycle, out var grantedCycle, out var completedCycle, byteAccess: true);
        WriteByteRaw(address, value, grantedCycle);
        if (chipTransfer) _chipBusLatch = value;
        AdvanceHardwareTo(completedCycle);
        cycle = completedCycle;
    }

    public void WriteWord(uint address, ushort value, ref long cycle, M68kBusAccessKind accessKind)
    {
        if (((address & 1) != 0 || address > 0x00FF_FFFF) && _acceleratorBus is { } bus)
        {
            bus.WriteWord(address, value, ref cycle, accessKind);
            return;
        }
        var chipTransfer = GrantCpuWord(address, cycle, out var grantedCycle, out var completedCycle);
        WriteWordRaw(address, value, grantedCycle);
        if (chipTransfer) _chipBusLatch = value;
        AdvanceHardwareTo(completedCycle);
        cycle = completedCycle;
    }

    public void WriteLong(uint address, uint value, ref long cycle, M68kBusAccessKind accessKind)
    {
        if (_acceleratorBus is { } bus)
        {
            bus.WriteLong(address, value, ref cycle, accessKind);
            return;
        }
        var firstChipTransfer = GrantCpuWord(address, cycle, out var firstWordCycle, out var firstCompletedCycle);
        WriteWordRaw(address, (ushort)(value >> 16), firstWordCycle);
        if (firstChipTransfer && !IsAga) _chipBusLatch = value >> 16;
        AdvanceHardwareTo(firstCompletedCycle);
        var secondAddress = unchecked(address + 2) & 0x00FF_FFFF;
        var secondRequestCycle = GetLongwordSecondRequestCycle(address, secondAddress, firstWordCycle, firstCompletedCycle);
        var secondChipTransfer = GrantCpuWord(secondAddress, secondRequestCycle, out var secondWordCycle, out var completedCycle);
        WriteWordRaw(secondAddress, (ushort)value, secondWordCycle);
        if (secondChipTransfer && !IsAga) _chipBusLatch = (ushort)value;
        AdvanceHardwareTo(completedCycle);
        cycle = completedCycle;
    }

    private long GetLongwordSecondRequestCycle(uint firstAddress, uint secondAddress, long firstGrant, long firstCompletion)
    {
        const int wordClocks = 2 * LightweightBusArbiter.SlotCycles;
        if (UsesAgnusBus(firstAddress)) return firstGrant + wordClocks;
        if (DecodeCiaSelect(firstAddress) != CiaSelect.None) return firstCompletion + CiaBusTailCycles;
        if (UsesAgnusBus(secondAddress) || DecodeCiaSelect(secondAddress) != CiaSelect.None)
            return firstCompletion + wordClocks;
        return firstCompletion;
    }

    public void ResetExternalDevices(long cycle)
    {
        AdvanceHardwareTo(cycle);
        _clock.SetExternalSync(false, this);
        _autoconfig?.ResetConfiguration();
        _hdf?.Reset();
        _registers.Reset();
        _a1200Io?.Reset();
        _akiko?.Reset(cycle, cold: false);
        _cd32Pads?.Reset(cold: false);
        _cd32TodLines = 1;
        _rtc?.ResetControlRegisters();
        if (_akiko is null) RefreshStorageSchedule(cycle);
        ResetEcsRegisters();
        _copper.Reset();
        _bitplanes.Reset();
        _blitter.Reset();
        _spriteDma.Reset(_clock.FrameStartCycle);
        _sprites.Reset();
        _serial.Reset();
        _nextSerialCycle = long.MaxValue;
        _paula.ResetHardware(_clock.Cycle);
        _pots.Reset();
        _lightPenLatched = false;
        _ciaA.Reset(CiaAPortAResetLatch, CiaAPortAResetDataDirection, preserveInputPins: true);
        _ciaB.Reset(preserveInputPins: true);
        foreach (var drive in _floppies) drive.ResetControl(cycle);
        _ciaBPortPins = 0xFF;
        _diskSerial.Reset();
        _diskDma.Reset();
        RefreshDiskSchedule();
        _video.Reset();
        _overlayEnabled = _romLoaded;
        _nextVerticalBlankLatchCycle = long.MaxValue;
        InvalidateCpuMemoryMap();
        _nextDeviceCycle = long.MaxValue;
        _nextCiaInterruptCycle = _ciaATimedRequestCycle = _ciaBTimedRequestCycle = long.MaxValue;
        _ciaATodPulseCycle = _ciaBTodPulseCycle = long.MaxValue;
        _nextInterruptPinEvaluationCycle = long.MaxValue;
        _blitterInterruptLatchCycle = long.MaxValue;
        Array.Fill(_interruptRequestVisibilityCycles, long.MaxValue);
        _interruptEnableVisibilityCycle = long.MaxValue;
        _cpuVisibleIntena = 0;
        _cpuVisibleIntreq = 0;
        _interruptPinLevel = 0;
        _interruptPinChangeCycle = long.MinValue;
        _ec020PendingInterruptBoundary = long.MinValue;
        _unsupportedActiveFeature = null;
        // RESET resets the CIA, not the independently powered keyboard.
        SetKeyboardPins(_keyboard.DataHigh, _keyboard.ClockHigh, cycle);
        _keyboard.HostDataChanged(_ciaA.SerialSpHigh, cycle);
        RephaseBeamDma(cycle);
        if (_akiko is not null) RefreshStorageSchedule(cycle);
    }

    // Return at the data strobe on the owner clock. Agnus arbitration already
    // advances it; CIA and non-contended transfers advance here before any effect.
    // Keep address classification and arbitration shared by all CPU callbacks.
    [System.Runtime.CompilerServices.MethodImpl(
        System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private bool GrantCpuWord(
        uint address,
        long requestedCycle,
        out long grantedCycle,
        out long completedCycle,
        bool byteAccess = false)
    {
        var start = Math.Max(requestedCycle, _clock.Cycle);
        if (_a1200Io?.HasDrive == true && LightweightA1200Io.IsTimedIdeAddress(address))
        {
            _a1200Io.Grant(start, out grantedCycle, out completedCycle);
            AdvanceHardwareTo(grantedCycle);
            return false;
        }
        // Agnus regions cannot overlap either CIA byte lane. Classify the
        // common RAM/custom path before decoding the peripheral fallback.
        if (UsesAgnusBus(address))
        {
            grantedCycle = LightweightBusArbiter.AlignToSlot(start);
            _blitter.BeginCpuRequest(grantedCycle);
            try
            {
                grantedCycle = _clock.AdvanceToCpuGrant(grantedCycle, this);
            }
            finally
            {
                _blitter.EndCpuRequest();
            }
            completedCycle = grantedCycle + LightweightBusArbiter.SlotCycles;
            return true;
        }

        var cia = DecodeCiaSelect(address);
        if (cia != CiaSelect.None && CpuModel == M68kCpuModel.M68EC020)
        {
            // Select starts the E-clock handshake even on an unused byte lane.
            // The A1200 and CD32 use the later phase (WinUAE's N2 profile).
            var syncPhase = IsAga ? AgaCiaBusSyncPhase : CiaBusSyncPhase;
            var preStrobe = IsAga ? AgaCiaBusPreStrobeCycles : CiaBusPreStrobeCycles;
            var wait = syncPhase - start % LightweightCia.CpuCyclesPerTick;
            if (wait < 0) wait += LightweightCia.CpuCyclesPerTick;
            grantedCycle = start + wait + preStrobe;
            completedCycle = grantedCycle + CiaBusTailCycles;
            AdvanceHardwareTo(grantedCycle);
            return false;
        }
        if (byteAccess) cia &= CiaByteLane(address);
        if (cia != CiaSelect.None)
        {
            var synchronousCpu = CpuModel is M68kCpuModel.M68000 or M68kCpuModel.M68010;
            var syncPhase = CiaBusSyncPhase;
            // The next bus address is visible one CCK before its transfer
            // timestamp. The previous data is ready one CCK before a following
            // Chip-bus transfer or two CCKs before one following uncontended RAM or ROM.
            if (synchronousCpu && _isNextCpuBusTransferAt is { } isNextTransfer &&
                (isNextTransfer(requestedCycle, LightweightBusArbiter.SlotCycles) ||
                 isNextTransfer(requestedCycle, 2 * LightweightBusArbiter.SlotCycles)))
            {
                syncPhase += LightweightBusArbiter.SlotCycles;
            }

            var ciaCycle = Math.Max(0, synchronousCpu ? start - syncPhase : start + 1);
            var remainder = ciaCycle % LightweightCia.CpuCyclesPerTick;
            grantedCycle = remainder == 0
                ? ciaCycle
                : ciaCycle + LightweightCia.CpuCyclesPerTick - remainder;
            if (synchronousCpu) grantedCycle += CiaBusSyncPhase + CiaBusPreStrobeCycles;
        }
        else
        {
            grantedCycle = start;
        }
        completedCycle = grantedCycle;
        AdvanceHardwareTo(grantedCycle);
        return false;
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void UpdateCpuRequestCandidate(long cycle)
        => _blitter.UpdateCpuRequestCandidate(cycle);

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal bool IsCpuOutputOwned(long cycle)
    {
#if LIGHTWEIGHT_DIAGNOSTICS
        if (_blitter.OwnsPendingOutputSlot(cycle))
            throw new InvalidOperationException("CPU ownership queried before blitter output retired.");
#endif
        // CPU grants are tested after advancement has retired this CCK's DMA.
        // A newly accepted transfer can only own a following output CCK.
        return IsHigherPriorityOutputOwned(cycle) || _blitter.LastBusOutputCycle == cycle;
    }

    private bool UsesAgnusBus(uint address)
    {
        address &= 0x00FF_FFFFu;
        if (_overlayEnabled && address < ChipRamCpuDecodeSize)
            return false;
        return address < ChipRamCpuDecodeSize ||
            address >= 0x00C00000 && address < 0x00C00000 + _slowRam.Length ||
            IsCustomAddress(address) ||
            _rtc is not null && LightweightRealTimeClock.ContainsAddress(address);
    }

    private bool IsCustomAddress(uint address)
    {
        address &= 0x00FF_FFFF;
        if (address is >= 0xDF0000 and < 0xE00000) return true;
        if (address is >= 0xB90000 and < 0xBA0000 or >= 0xC00000 and < 0xD00000 && _akiko is not null)
            return true;
        // On the A500, fitted slow RAM takes precedence over the Gary custom mirrors.
        // Both A600 and A1200 use Gayle. In particular DE109A is a
        // motherboard address, not the INTENA mirror tested by scsi.device.
        return address is >= 0xC00000 and < 0xDF0000 && _a1200Io is null &&
            (address < 0xD80000 && address - 0xC00000 >= _slowRam.Length || address >= 0xDE0000);
    }

    internal void AdvanceHardwareToCpuCycle()
        => AdvanceHardwareTo(_cpu.State.Cycles);

    internal void AdvanceHardwareTo(long cycle)
    {
        if (cycle > _clock.Cycle)
            _clock.AdvanceTo(cycle, this);
    }

    // Acceptance asks about the following CCK on the monotonic owner clock.
    // Only retained pending bus transfers can own that future output slot.
    [System.Runtime.CompilerServices.MethodImpl(
        System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal bool CanCopperOwnOutputSlot(long outputCycle, bool normalInputPhase = false)
    {
        System.Diagnostics.Debug.Assert(
            outputCycle == _clock.Cycle + LightweightClock.CpuCyclesPerColorClock);
        // Normal Copper inputs are even H below 224, or H225: their outputs
        // are odd H, or H226. Neither can be an even H0..H6 refresh slot.
        // General ownership queries retain the full refresh check.
        System.Diagnostics.Debug.Assert(!normalInputPhase || !IsFollowingCckMandatoryRefresh());
        return (normalInputPhase || !IsFollowingCckMandatoryRefresh()) &&
            _diskDma.PendingOutputCycle != outputCycle &&
            !_paula.OwnsPendingOutputSlot(outputCycle) &&
            !_bitplanes.OwnsPendingOutputSlot(outputCycle) &&
            !_spriteDma.OwnsPendingOutputSlot(outputCycle);
    }

    [System.Runtime.CompilerServices.MethodImpl(
        System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal bool CanBitplaneOwnOutputSlot(long outputCycle, bool sharesRefresh = false)
    {
        System.Diagnostics.Debug.Assert(
            outputCycle == _clock.Cycle + LightweightClock.CpuCyclesPerColorClock);
        return (sharesRefresh || !IsFollowingCckMandatoryRefresh()) &&
            _diskDma.PendingOutputCycle != outputCycle && !_paula.OwnsPendingOutputSlot(outputCycle);
    }

    [System.Runtime.CompilerServices.MethodImpl(
        System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal bool CanSpriteOwnOutputSlot(long outputCycle)
    {
        System.Diagnostics.Debug.Assert(
            outputCycle == _clock.Cycle + LightweightClock.CpuCyclesPerColorClock);
        return !IsFollowingCckMandatoryRefresh() &&
            _diskDma.PendingOutputCycle != outputCycle &&
            !_paula.OwnsPendingOutputSlot(outputCycle) &&
            !_bitplanes.OwnsPendingOutputSlot(outputCycle) &&
            (IsEcsAgnus || !_bitplanes.BlocksOcsSpriteAddress(outputCycle, _clock.ColorClock + 1)) &&
            !_copper.OwnsPendingOutputSlot(outputCycle) &&
            !_blitter.OwnsPendingOutputSlot(outputCycle);
    }

    [System.Runtime.CompilerServices.MethodImpl(
        System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal bool CanBlitterAdvanceControl(long inputCycle)
    {
        System.Diagnostics.Debug.Assert(inputCycle == _clock.Cycle);
        var outputCycle = inputCycle + LightweightClock.CpuCyclesPerColorClock;
        return !IsFollowingCckMandatoryRefresh() &&
            _diskDma.PendingOutputCycle != outputCycle &&
            !_paula.OwnsPendingOutputSlot(outputCycle) &&
            !_bitplanes.OwnsPendingOutputSlot(outputCycle) &&
            !_spriteDma.OwnsPendingOutputSlot(outputCycle) &&
            !_copper.OwnsPendingOutputSlot(outputCycle);
    }

    internal void ResolveAreaBlitterSpriteCollision(long cycle, short modulo, bool descending)
        => _spriteDma.ResolveAreaBlitterCollision(cycle, modulo, descending);

    internal bool HasUnallocatedSpriteSelection(long cycle)
        => _spriteDma.HasUnallocatedSelection(cycle);

    [System.Runtime.CompilerServices.MethodImpl(
        System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal bool IsHigherPriorityOutputOwned(long outputCycle)
    {
        System.Diagnostics.Debug.Assert(outputCycle == _clock.Cycle);
#if LIGHTWEIGHT_DIAGNOSTICS
        if (_diskDma.PendingOutputCycle == outputCycle ||
            _paula.OwnsPendingOutputSlot(outputCycle) ||
            _bitplanes.OwnsPendingOutputSlot(outputCycle) ||
            _spriteDma.OwnsPendingOutputSlot(outputCycle) ||
            _copper.OwnsPendingOutputSlot(outputCycle))
            throw new InvalidOperationException("Current-slot ownership queried before higher-priority outputs retired.");
#endif
        // Both callers follow higher-priority output retirement: the CPU wait
        // loop after clock advancement, and blitter fairness after DMA steps.
        return IsCurrentCckMandatoryRefresh() ||
            _diskDma.LastOutputCycle == outputCycle ||
            _paula.LastOutputCycle == outputCycle ||
            _bitplanes.LastOutputCycle == outputCycle ||
            _spriteDma.LastOutputCycle == outputCycle ||
            _copper.LastOutputCycle == outputCycle;
    }

    [System.Runtime.CompilerServices.MethodImpl(
        System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private bool IsCurrentCckMandatoryRefresh()
    {
        var horizontal = _clock.ColorClock;
        return horizontal <= LightweightBusArbiter.LastRefreshHorizontal &&
            !_clock.SyncStopped &&
            ((horizontal - LightweightBusArbiter.FirstRefreshHorizontal) & 1) == 0;
    }

    [System.Runtime.CompilerServices.MethodImpl(
        System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private bool IsFollowingCckMandatoryRefresh()
    {
        var horizontal = _clock.ColorClock + 1;
        if (horizontal >= _clock.ColorClocksPerLine)
        {
            horizontal = 0;
        }

        return horizontal <= LightweightBusArbiter.LastRefreshHorizontal &&
            ((horizontal - LightweightBusArbiter.FirstRefreshHorizontal) & 1) == 0;
    }

    private const uint EcsRefreshAddressStep = 0x200;
    private const uint EcsRefreshAddressMask = 0x000F_FFFEu;

    private void WriteEcsRefreshPointer(uint value)
    {
        if (IsFollowingCckMandatoryRefresh()) return;

        // Keep the address of the line's first refresh slot. Each elapsed
        // slot has already advanced the hardware row counter.
        var elapsedSlots = Math.Min(4, (_clock.ColorClock >> 1) + 1);
        var address = (value & 0xFFFE) | ((value & 0x000F) << 16);
        _refreshPointer = unchecked(address - (uint)elapsedSlots * EcsRefreshAddressStep) & EcsRefreshAddressMask;
    }

    internal bool TryGetFollowingEcsRefreshAddress(out uint address, out bool dataStrobe)
    {
        address = 0;
        dataStrobe = false;
        var horizontal = _clock.ColorClock + 1;
        if (horizontal >= _clock.ColorClocksPerLine)
        {
            address = EcsRefreshPointerAfterLine(horizontal);
            return true;
        }
        if (horizontal > LightweightBusArbiter.LastRefreshHorizontal || (horizontal & 1) != 0)
            return false;

        address = (_refreshPointer + (uint)(horizontal >> 1) * EcsRefreshAddressStep) & EcsRefreshAddressMask;
        dataStrobe = horizontal >= 2 && (horizontal != 2 || !_clock.IsLongLine);
        return true;
    }

    private uint EcsRefreshPointerAfterLine(int lineClocks)
    {
        var slots = Math.Min(4, (lineClocks + 1) >> 1);
        return (_refreshPointer + (uint)slots * EcsRefreshAddressStep) & EcsRefreshAddressMask;
    }

    [System.Runtime.CompilerServices.MethodImpl(
        System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal ushort ReadChipWordDma(uint address)
    {
        address &= _chipRamDmaAddressMask;
        if (address >= _chipRam.Length)
            return _dmaCanAddressSlowRam
                ? BinaryPrimitives.ReadUInt16BigEndian(_slowRam.AsSpan((int)address - 524288, 2))
                : (ushort)0xFFFF;
        // Validated banks and even addresses keep both bytes in the array.
        // Unfitted 8375 banks are undriven; this does not alter the bus phase.
        ref var data = ref MemoryMarshal.GetArrayDataReference(_chipRam);
        var value = Unsafe.ReadUnaligned<ushort>(ref Unsafe.Add(ref data, (nint)address));
        return BitConverter.IsLittleEndian ? BinaryPrimitives.ReverseEndianness(value) : value;
    }

    // DMA output phases drive the chipset latch. The devices already keep
    // their completion cycles for arbitration; consult those only on readback.
    // Untimed memory helpers remain side-effect-free for diagnostics/host setup.
    [System.Runtime.CompilerServices.MethodImpl(
        System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal ushort ReadChipWordBus(uint address)
    {
        var value = ReadChipWordDma(address);
        _chipBusLatch = value;
        return value;
    }

    [System.Runtime.CompilerServices.MethodImpl(
        System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void WriteChipWordBus(uint address, ushort value)
    {
        WriteChipWordDma(address, value);
        _chipBusLatch = value;
    }

    [System.Runtime.CompilerServices.MethodImpl(
        System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void WriteChipWordDma(uint address, ushort value)
    {
        address &= _chipRamDmaAddressMask;
        if (address >= _chipRam.Length)
        {
            if (_dmaCanAddressSlowRam)
            {
                BinaryPrimitives.WriteUInt16BigEndian(_slowRam.AsSpan((int)address - 524288, 2), value);
                NotifyJitRamWrite(0xC00000u + address - 524288, 2);
            }
            return;
        }
        ref var data = ref MemoryMarshal.GetArrayDataReference(_chipRam);
        Unsafe.WriteUnaligned(ref Unsafe.Add(ref data, (nint)address),
            BitConverter.IsLittleEndian ? BinaryPrimitives.ReverseEndianness(value) : value);
        NotifyJitRamWrite(address, 2);
    }

    internal uint GetCopperListPointer(bool secondList)
        => _registers.GetCopperListPointer(secondList);

    internal uint GetBitplanePointer(int plane)
        => _registers.GetBitplanePointer(plane);

    internal uint GetSpritePointer(int sprite)
        => _registers.GetSpritePointer(sprite);

    internal short GetBitplaneModulo(int plane)
        => unchecked((short)_registers.Read(
            (plane & 1) == 0 ? LightweightRegisters.Bpl1mod : LightweightRegisters.Bpl2mod));

    internal short GetScanDoubleModulo(int line)
        => unchecked((short)_registers.Read(
            (((_registers.Read(LightweightRegisters.Diwstrt) >> 8) ^ line) & 1) == 0
                ? LightweightRegisters.Bpl1mod : LightweightRegisters.Bpl2mod));

    internal void SetBitplanePointerFromDma(int plane, uint pointer)
        => _registers.SetBitplanePointerFromDma(plane, pointer);

    internal void SetSpritePointerFromDma(int sprite, uint pointer)
        => _registers.SetSpritePointerFromDma(sprite, pointer);

    internal void SetSpriteRegisterFromDma(
        int sprite,
        int registerOffset,
        ushort value)
        => _registers.SetSpriteRegisterFromDma(
            sprite,
            registerOffset,
            value);

    internal uint GetLiveSpritePointer(int sprite)
        => _spriteDma.GetPointer(sprite);

    internal ushort GetSpriteDmaPos(int sprite)
        => _spriteDma.GetPos(sprite);

    internal ushort GetSpriteDmaCtl(int sprite)
        => _spriteDma.GetCtl(sprite);

    internal ushort GetSpriteDmaDataA(int sprite)
        => _spriteDma.GetDataA(sprite);

    internal ushort GetSpriteDmaDataB(int sprite)
        => _spriteDma.GetDataB(sprite);

    internal bool IsSpriteDmaActive(int sprite)
        => _spriteDma.IsActive(sprite);

    internal ushort BitplaneEffectiveBplcon0 => _bitplanes.EffectiveBplcon0;

    internal void OnBitplaneDataOutput(int plane, ushort value, long cycle)
        => _video.AcceptStandardBitplaneWord(plane, value, cycle);

    internal void OnEcsHorizontalStrobeMasked()
        => _video.MaskEcsHorizontalStrobe();

    internal void OnSpriteDmaControlWordOutput(
        int sprite,
        bool pos,
        ushort value,
        long cycle)
        => _sprites.OnDmaControlWord(sprite, pos, value, cycle);

    internal void OnSpriteDmaDataAOutput(
        int sprite,
        ushort value,
        long cycle)
        => _sprites.OnDmaDataA(sprite, value, cycle);

    internal void OnSpriteDmaDataBOutput(
        int sprite,
        ushort value,
        long cycle)
        => _sprites.OnDmaDataB(sprite, value, cycle);

    [System.Runtime.CompilerServices.MethodImpl(
        System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal int ComposeSpriteColorIndex(
        int line,
        int x,
        int playfieldColorIndex,
        int playfieldPlacement, int collisionCode = -1)
        => _sprites.ComposeColorIndex(
            line,
            x,
            playfieldColorIndex,
            playfieldPlacement, collisionCode);

    [System.Runtime.CompilerServices.MethodImpl(
        System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void ComposeSpriteColorIndexes(
        int line,
        int x,
        int firstPlayfieldColorIndex,
        int secondPlayfieldColorIndex,
        int playfieldPlacement,
        out int first,
        out int second)
        => _sprites.ComposeColorIndexes(
            line,
            x,
            firstPlayfieldColorIndex,
            secondPlayfieldColorIndex,
            playfieldPlacement,
            out first,
            out second);

    [System.Runtime.CompilerServices.MethodImpl(
        System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal bool TryAdvanceTransparentHiresSpriteCck(int line, int x)
        => _sprites.TryAdvanceTransparentHiresCck(line, x);

    internal void ComposeHiresSpriteColorIndexes(int line, int x, int firstPlayfield,
        int secondPlayfield, int placement, out int first, out int second)
        => _sprites.ComposeHiresColorIndexes(line, x, firstPlayfield, secondPlayfield,
            placement, out first, out second);

    internal void SetSpriteSuperHires(bool enabled) => _sprites.SetSuperHires(enabled);

    internal int ComposeEcsSuperHiresSprites(int line, int x, int first, int second, int third, int fourth,
        int placement, bool sampleCollisions, bool showSprites, out int visiblePixels, out int clearedPlayfield)
        => _sprites.ComposeEcsSuperHires(line, x, first, second, third, fourth, placement,
            sampleCollisions, showSprites, out visiblePixels, out clearedPlayfield);

    /// <summary>Digital genlock blank input, sampled by ECS Denise when enabled.</summary>
    public void SetExternalBlank(bool blank) => _video.SetExternalBlank(blank);

    private void ResetEcsRegisters()
    {
        DiwHighValid = false;
        if (!IsEcsAgnus) return;
        if (IsAga) { _registers.Write(LightweightRegisters.Bplcon3, 0x0C00); _registers.Write(LightweightRegisters.Bplcon4, 0x0011); }
        var pal = !_configuration.IsNtsc;
        _registers.Write(LightweightRegisters.Beamcon0, pal ? (ushort)0x20 : (ushort)0);
        _registers.Write(LightweightRegisters.Htotal, 226);
        _registers.Write(LightweightRegisters.Vtotal, pal ? (ushort)312 : (ushort)262);
        _registers.Write(LightweightRegisters.Hbstrt, 0);
        _registers.Write(LightweightRegisters.Hbstop, 49);
        _registers.Write(LightweightRegisters.Vbstrt, pal ? (ushort)311 : (ushort)261);
        _registers.Write(LightweightRegisters.Vbstop, pal ? (ushort)26 : (ushort)21);
        _clock.ConfigureEcs(this);
    }

    internal bool IsManualSpriteArmed(int sprite)
        => _sprites.IsManualArmed(sprite);

    internal void ComposeDualHiresSpriteColorIndexes(int line, int x, int firstPlacement,
        int secondPlacement, int firstCode, int secondCode, out int first, out int second)
        => _sprites.ComposeDualHiresColorIndexes(line, x, firstPlacement, secondPlacement, firstCode, secondCode,
            out first, out second);

    internal int ComposeAgaSpritePixel(int line, int x, int placement, int code)
        => _sprites.ComposeAgaPixel(line, x, placement, code);

    internal void BeginAgaSpriteRasterLine(int line)
        => _sprites.BeginAgaRasterLine(line, PreviousLineColorClocks * 8);

    internal void ConfigureAgaSprites(ushort bplcon0, ushort bplcon3, ushort bplcon4, ushort fmode)
        => _sprites.ConfigureAga(bplcon0, bplcon3, bplcon4, fmode);

    internal void OnSpriteWideOutput(int sprite, bool dataA, ulong value, int bits, long cycle)
        => _sprites.OnAgaDmaData(sprite, dataA, value, bits, cycle);

    internal void SetAgaCollisionControl(ushort value) => _sprites.SetAgaCollisionControl(value);

    internal void SetCollisionControl(ushort value) => _sprites.SetCollisionControl(value);
    internal void SetCollisionMode(bool dual, bool planesEnabled)
        => _sprites.SetCollisionMode(dual, planesEnabled, _clock.Line);

    internal uint GetLiveBitplanePointer(int plane)
        => _bitplanes.GetPointer(plane);

    internal ushort GetBitplaneDataLatch(int plane)
        => _bitplanes.GetDataLatch(plane);

    internal ushort GetCustomRegister(ushort offset)
    {
        offset &= 0x01FE;
        if (offset == LightweightRegisters.Clxdat) return _sprites.PeekCollisionData;
        if (offset == LightweightRegisters.Serdatr) return _serial.ReadData(_registers.Intreq);
        return offset == LightweightRegisters.Dmaconr
            ? (ushort)(_registers.Dmacon | _blitter.ReadStatusBits(Cycle))
            : _registers.Read(offset);
    }

    internal LightweightPaulaChannelSnapshot GetPaulaChannelSnapshot(int channel)
        => _paula.GetChannelSnapshot(channel);

    internal uint GetBlitterPointer(ushort highOffset)
        => _registers.GetBlitterPointer(highOffset);

    internal void SetBlitterPointerFromDma(ushort highOffset, uint pointer)
        => _registers.SetBlitterPointerFromDma(highOffset, pointer);

    internal void SetBlitterDataFromDma(ushort offset, ushort value)
        => _registers.SetBlitterDataFromDma(offset, value);

    internal void ReportUnsupportedFeature(string feature)
        => _unsupportedActiveFeature ??= feature;

    internal uint GetDiskPointer() => _registers.GetDiskPointer();

    internal void SetDiskPointerFromDma(uint pointer)
        => _registers.SetDiskPointerFromDma(pointer);

    internal void SetDiskDataFromDma(ushort data)
        => _registers.SetDiskDataFromDma(data);

    internal void SetDiskLengthFromDma(int remaining)
        => _registers.SetDiskLengthFromDma(remaining);

    [System.Runtime.CompilerServices.MethodImpl(
        System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void ReceiveDiskTransferBit(ushort shift, bool equal, bool wordComplete, long cycle)
        => _diskDma.ReceiveBit(shift, equal, wordComplete, cycle, this);

#if LIGHTWEIGHT_DIAGNOSTICS
    internal void UseInjectedDiskInput()
    {
        _diskSerial.UseInjectedInput();
        RefreshDiskSchedule();
    }

    internal void ReceiveDiskBit(ushort shift, bool equal, long cycle)
        => _diskSerial.InjectReceivedBit(shift, equal, cycle, this);
#endif

    internal void WriteDiskBit(int bit, long cycle, bool slow)
    {
        foreach (var drive in _floppies) drive.WriteBit(bit, cycle, slow);
    }

    internal void WriteCustomRegisterFromCopper(
        ushort offset,
        ushort value,
        long cycle)
        => WriteCustomRegister(offset, value, cycle, fromCopper: true);

    internal long ClampCpuBatchTarget(long targetCycle)
    {
        var boundary = Math.Min(targetCycle, NextFrameCycle);
        boundary = Math.Min(boundary, _nextDeviceCycle);
        return Math.Max(ToBoardCycle(_cpu.State.Cycles), boundary);
    }

    // Rendering's inlined scalar out-locals are assigned before use. Keep this
    // scope free of stackalloc or other uninitialized local storage.
    [SkipLocalsInit]
    internal void TickDevices<TPath>(long cycle)
        where TPath : struct, ILightweightExecutionPath
    {
        System.Diagnostics.Debug.Assert(cycle >= _nextDeviceCycle);

        if (cycle >= _nextCiaInterruptCycle)
        {
            AdvanceCiasTo(cycle);
        }

        // Keep the receiver of each deadline check for the matching step.
        // Earlier devices may reschedule later ones within this same CCK.
        var video = _video;
        if (cycle == video.NextCycle)
        {
            video.Step<TPath>(cycle, this);
        }

        // A value driven on the previous CCK reaches Denise now. Retire it
        // after this cycle's pixels and before DMA or Copper can drive the
        // next value into the single pending input latch.
        var sprites = _sprites;
        if (cycle == sprites.NextCycle)
        {
            sprites.Step(cycle, this);
        }

        if (cycle == _nextDiskCycle) TickDiskSerial(cycle);

        if (cycle == _diskDma.NextCycle)
        {
            _diskDma.Step(cycle, this);
        }

        // Fixed audio address phases publish ownership before lower-priority
        // DMA can accept the same output CCK.
        var paula = _paula;
        if (cycle == paula.NextCycle)
        {
            paula.Step(cycle, this);
        }

        var bitplanes = _bitplanes;
        if (cycle == bitplanes.NextCycle)
        {
            bitplanes.Step<TPath>(cycle, this);
        }

        var spriteDma = _spriteDma;
        if (cycle == spriteDma.NextCycle)
        {
            spriteDma.Step<TPath>(cycle, this);
        }

        var copper = _copper;
        if (cycle == copper.NextCycle)
        {
            copper.Step<TPath>(cycle, this);
        }

        var blitter = _blitter;
        if (cycle == blitter.NextCycle)
        {
            blitter.Step(cycle, this);
        }

        if (TPath.Trace)
        {
            if (_diskDma.LastOutputCycle == cycle) TraceDma(LightweightDmaOwner.Disk);
            if (_paula.LastOutputCycle == cycle) TraceDma(LightweightDmaOwner.Audio);
            if (_spriteDma.LastOutputCycle == cycle) TraceDma(LightweightDmaOwner.Sprite);
            if (_blitter.LastBusOutputCycle == cycle) TraceDma(LightweightDmaOwner.Blitter);
        }

        if (cycle >= _nextVerticalBlankLatchCycle)
        {
            _nextVerticalBlankLatchCycle = long.MaxValue;
            LatchHardwareInterrupt(0x0020, cycle, cpuVisibilityDelay: 0);
        }
        if (cycle == _nextStorageCycle) TickStorage(cycle);

        if (cycle >= _nextInterruptPinEvaluationCycle)
        {
            ApplyPendingInterruptVisibility(cycle);
        }

        RefreshNextDeviceCycle(afterDeviceTick: true);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void TickDiskSerial(long cycle)
    {
        if (_diskSerial.NextRecoveredCycle(this) == cycle) _diskSerial.AdvanceReceiver(cycle, this);
        if (_selectedReaders > 1 && !_diskDma.Writing)
            _diskSerial.StepSharedReadLine(cycle, _floppies, this);
        else
            foreach (var drive in _floppies)
                if (cycle == drive.NextBitCycle)
                    _diskSerial.Step(cycle, drive, this, receive: !_diskDma.Writing);
        RefreshDiskSchedule();
    }

    [System.Runtime.CompilerServices.MethodImpl(
        System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void OnLineCompleted(long cycle)
    {
        if (!IsEcsAgnus) _bitplanes.CompareOcsVerticalWindow(_clock.Line, _clock.LinesThisField);
        else if (!IsAga)
            _refreshPointer = EcsRefreshPointerAfterLine(_clock.PreviousLineColorClocks);
        if (_clock.Line == 25) _lightPenLatched = false;
        if (UsesPhasedPalTod)
        {
            if (_ciaB.TodRunning) SchedulePalTodPulse(ciaA: false, cycle);
            if (_clock.Line == 5 && _ciaA.TodRunning) SchedulePalTodPulse(ciaA: true, cycle);
        }
        else if (_ciaB.TodRunning)
            HandleCiaInterrupt(ciaA: false, _ciaB.PulseTod(cycle));
        if (_akiko is not null)
        {
            PulseCd32Tod(cycle);
            if (_akiko.Cd.OnLineCompleted(cycle)) RefreshStorageSchedule(cycle);
        }
    }

    internal void OnFrameCompleted(long cycle)
    {
        if ((_video.EffectiveBplcon0 & 8) != 0 && !_lightPenLatched)
        {
            _lightPenVpos = (ushort)(BeamFieldFlags | ((_clock.LinesThisField >> 8) & 1));
            _lightPenVhpos = (ushort)(((_clock.LinesThisField & 255) << 8) | 4);
            _lightPenLatched = true;
        }
        if (_akiko is null && !UsesPhasedPalTod) HandleCiaInterrupt(ciaA: true, _ciaA.PulseTod(cycle));
        var completedFieldLines = _clock.LinesThisField;
        CompleteAudioFrame(cycle);
        if (_unsynchronizedField)
            _video.DiscardUnsynchronizedField(cycle, this);
        else
        {
            _video.CompleteFrame(cycle, completedFieldLines, this);
            if (_akiko is not null && _fmv is not null)
            {
                bool lowerField = (_video.EffectiveBplcon0 & 4) != 0
                    ? !_clock.IsLongField : (_completedFrames & 1) != 0;
                _video.CompositeFmv(_fmv, cycle, lowerField);
                if (_fmv.InterruptAsserted) RefreshStorageSchedule(cycle);
            }
        }
        _unsynchronizedField = false;
        _completedFrames++;
        _nextOutputCycle = cycle + MaximumOutputIntervalCycles;
        if ((_video.EffectiveBplcon0 & 0x0004) != 0)
        {
            _clock.SelectLongField(!_clock.IsLongField);
            if (IsEcsAgnus) _clock.ConfigureEcs(this);
        }
        if (!IsEcsAgnus) _bitplanes.CompareOcsVerticalWindow(0, _clock.LinesThisField);
        _bitplanes.OnFrameStart(cycle, this);
        _spriteDma.OnFrameStart(cycle, this);
        _copper.OnFrameStart(cycle, this);
        // The OCS raster strobe is issued at h0; the captured A500 path
        // latches VERTB and presents IPL3 one color clock later.
        _nextVerticalBlankLatchCycle = cycle + LightweightClock.CpuCyclesPerColorClock;
        RefreshCiaInterruptCycle();
    }

    internal void CompleteOutputIfDue(long cycle)
    {
        if (cycle < _nextOutputCycle) return;
        // Bounded host output without inventing TOD, VERTB, LOF or DMA reloads.
        CompleteAudioFrame(cycle);
        _completedFrames++;
        _nextOutputCycle = cycle + MaximumOutputIntervalCycles;
    }

    internal void OnBeamSyncChanged(long cycle)
    {
        if (_clock.SyncStopped) _unsynchronizedField = true;
        else
        {
            // Align bounded PCM output to the resumed raster line.
            var lineStart = _clock.LineStartCycle;
            _nextOutputCycle = lineStart + ((_nextOutputCycle - lineStart) /
                LightweightClock.CpuCyclesPerLine) * LightweightClock.CpuCyclesPerLine;
            CompleteOutputIfDue(cycle);
        }
        RephaseBeamDma(cycle);
    }

    private void RephaseBeamDma(long cycle)
    {
        _diskDma.OnBeamSyncChanged(cycle, this);
        _paula.OnBeamSyncChanged(cycle, this);
        _spriteDma.OnBeamSyncChanged(cycle, this);
        _bitplanes.OnBeamSyncChanged(cycle, this);
        _copper.OnBeamSyncChanged(cycle, this);
        _blitter.OnBeamSyncChanged(cycle, this);
        RefreshCiaInterruptCycle();
    }

    internal void OnRasterTimingChanged(long cycle)
    {
        _paula.OnBeamSyncChanged(cycle, this);
        _spriteDma.OnBeamSyncChanged(cycle, this);
        _diskDma.OnBeamSyncChanged(cycle, this);
        _bitplanes.OnRegisterWrite(LightweightRegisters.Htotal, 0, cycle, this);
        RefreshCiaInterruptCycle();
        RefreshNextDeviceCycle();
    }

    internal bool DispatchPendingCpuInterrupt()
    {
        var interruptMask = (_cpu.State.StatusRegister >> 8) & 0x07;
        // IPL sampling continues while a request is masked or inactive. Skipping
        // those samples leaves the previous request latched in the CPU and can
        // recognize a later assertion before its own setup window has elapsed.
        var recognition = _cpu as IM68000InterruptRecognition;
        if (recognition != null &&
            !recognition.HasRecognizedInterrupt(
                _interruptPinLevel,
                _interruptPinChangeCycle,
                interruptMask))
        {
            return false;
        }

        if (_interruptPinLevel <= 0 || _interruptPinLevel <= interruptMask)
        {
            if (_ec020PendingInterruptBoundary != long.MinValue)
                _ec020PendingInterruptBoundary = long.MinValue;
            return false;
        }

        if (IsAga && _configuration.CpuModel == M68kCpuModel.M68EC020 && !_cpu.State.Stopped)
        {
            // At 14 MHz, allow the two IPL synchronizer samples to settle
            // before this boundary. Exception entry follows the next instruction.
            if (_clock.Cycle - _interruptPinChangeCycle < LightweightClock.CpuCyclesPerColorClock)
                return false;

            if (_ec020PendingInterruptBoundary == long.MinValue)
                _ec020PendingInterruptBoundary = _cpu.State.Cycles;
            if (_ec020PendingInterruptBoundary == _cpu.State.Cycles)
                return false;
        }

        _ec020PendingInterruptBoundary = long.MinValue;
        _cpu.RequestInterrupt(
            _interruptPinLevel,
            (uint)((24 + _interruptPinLevel) * 4));
        // Interrupt entry can retire internal cycles after its last bus access.
        // Complete that tail on the same clock before testing a frame boundary.
        AdvanceHardwareTo(ToBoardCycle(_cpu.State.Cycles));
        return true;
    }

    private void LatchHardwareInterrupt(
        ushort bits,
        long cycle,
        int cpuVisibilityDelay)
    {
        _registers.SetHardwareInterruptRequest(bits);
        if (cpuVisibilityDelay == 0)
        {
            _cpuVisibleIntreq |= (ushort)(bits & 0x3FFF);
            UpdateInterruptPin(cycle);
            return;
        }

        ScheduleInterruptRequestVisibility(bits, cycle + cpuVisibilityDelay);
    }

    internal void ScheduleBlitterInterrupt(long cycle)
    {
        if (IsAga)
        {
            LatchHardwareInterrupt(0x0040, cycle, cpuVisibilityDelay: 0);
            return;
        }

        // Agnus completion precedes Paula's INTREQ latch and CPU IPL by four CCK.
        // Settle a previous request due at this CCK before accepting a new one.
        if (_blitterInterruptLatchCycle == cycle)
            ApplyPendingInterruptVisibility(cycle);
        System.Diagnostics.Debug.Assert(_blitterInterruptLatchCycle == long.MaxValue);
        var latchCycle = cycle + 4 * LightweightClock.CpuCyclesPerColorClock;
        _blitterInterruptLatchCycle = latchCycle;
        _nextInterruptPinEvaluationCycle = Math.Min(_nextInterruptPinEvaluationCycle, latchCycle);
        _nextDeviceCycle = Math.Min(_nextDeviceCycle, latchCycle);
    }

    // Provisional digital-input visibility: register latch at the receiving
    // CCK, CPU IPL through the existing Paula 4-CCK path. Disk-specific
    // physical propagation still requires a hardware-backed timing oracle.
    internal void LatchDiskSync(long cycle)
        => LatchHardwareInterrupt(0x1000, cycle, cpuVisibilityDelay: 8);

    // H6b2 completion visibility is provisional; see its timing defect register.
    internal void LatchDiskBlock(long cycle)
        => LatchHardwareInterrupt(0x0002, cycle, cpuVisibilityDelay: 0);

    internal void LatchDiskIndex(long cycle)
        => HandleCiaInterrupt(ciaA: false, _ciaB.LatchFlag(cycle));

    internal void LatchAudioInterrupt(int channel, long cycle)
        => LatchHardwareInterrupt(
            LightweightPaulaAudio.GetInterruptBit(channel),
            cycle,
            cpuVisibilityDelay: 4 * LightweightClock.CpuCyclesPerColorClock);

    internal void LatchSerialInterrupt(ushort bits, long cycle)
        => LatchHardwareInterrupt(bits, cycle, cpuVisibilityDelay: 8);

    private void ScheduleInterruptRequestVisibility(ushort bits, long cycle)
    {
        cycle = Math.Max(_clock.Cycle, cycle);
        bits &= 0x7FFF;
        if (bits == 0)
            return;
        for (var bit = 0; bit < _interruptRequestVisibilityCycles.Length; bit++)
        {
            if ((bits & (1 << bit)) != 0)
            {
                _interruptRequestVisibilityCycles[bit] = Math.Min(
                    _interruptRequestVisibilityCycles[bit],
                    cycle);
            }
        }

        _nextInterruptPinEvaluationCycle = Math.Min(
            _nextInterruptPinEvaluationCycle,
            cycle);
        _nextDeviceCycle = Math.Min(_nextDeviceCycle, cycle);
    }

    private void ScheduleInterruptEnableVisibility(long cycle)
    {
        _interruptEnableVisibilityCycle = Math.Max(_clock.Cycle, cycle);
        _nextInterruptPinEvaluationCycle = Math.Min(
            _nextInterruptPinEvaluationCycle,
            _interruptEnableVisibilityCycle);
        _nextDeviceCycle = Math.Min(
            _nextDeviceCycle,
            _interruptEnableVisibilityCycle);
    }

    private void ApplyPendingInterruptVisibility(long cycle)
    {
        if (_interruptEnableVisibilityCycle <= cycle)
        {
            _cpuVisibleIntena = _registers.Intena;
            _interruptEnableVisibilityCycle = long.MaxValue;
        }

        for (var bit = 0; bit < _interruptRequestVisibilityCycles.Length; bit++)
        {
            if (_interruptRequestVisibilityCycles[bit] > cycle)
                continue;
            var mask = (ushort)(1 << bit);
            if ((_registers.Intreq & mask) != 0)
                _cpuVisibleIntreq |= mask;
            else
                _cpuVisibleIntreq &= (ushort)~mask;
            _interruptRequestVisibilityCycles[bit] = long.MaxValue;
        }

        if (_blitterInterruptLatchCycle <= cycle)
        {
            _blitterInterruptLatchCycle = long.MaxValue;
            _registers.SetHardwareInterruptRequest(0x0040);
            _cpuVisibleIntreq |= 0x0040;
        }

        _nextInterruptPinEvaluationCycle = Math.Min(_interruptEnableVisibilityCycle, _blitterInterruptLatchCycle);
        for (var bit = 0; bit < _interruptRequestVisibilityCycles.Length; bit++)
        {
            _nextInterruptPinEvaluationCycle = Math.Min(
                _nextInterruptPinEvaluationCycle,
                _interruptRequestVisibilityCycles[bit]);
        }

        UpdateInterruptPin(cycle);
    }

    private void RefreshNextDeviceCycle(bool afterDeviceTick = false)
    {
        var next = _video.NextCycle;
        if (!afterDeviceTick || next == long.MaxValue)
        {
            if (_bitplanes.NextCycle < next) next = _bitplanes.NextCycle;
            if (_spriteDma.NextCycle < next) next = _spriteDma.NextCycle;
            if (_copper.NextCycle < next) next = _copper.NextCycle;
            if (_blitter.NextCycle < next) next = _blitter.NextCycle;
            if (_sprites.NextCycle < next) next = _sprites.NextCycle;
            if (_paula.NextCycle < next) next = _paula.NextCycle;
            if (_nextDiskCycle < next) next = _nextDiskCycle;
            if (_diskDma.NextCycle < next) next = _diskDma.NextCycle;
        }
        else
        {
            System.Diagnostics.Debug.Assert(_bitplanes.NextCycle >= next);
            System.Diagnostics.Debug.Assert(_spriteDma.NextCycle >= next);
            System.Diagnostics.Debug.Assert(_copper.NextCycle >= next);
            System.Diagnostics.Debug.Assert(_blitter.NextCycle >= next);
            System.Diagnostics.Debug.Assert(_sprites.NextCycle >= next);
            System.Diagnostics.Debug.Assert(_paula.NextCycle >= next);
            System.Diagnostics.Debug.Assert(_nextDiskCycle >= next);
            System.Diagnostics.Debug.Assert(_diskDma.NextCycle >= next);
        }

        if (_nextVerticalBlankLatchCycle < next)
            next = _nextVerticalBlankLatchCycle;
        if (_nextCiaInterruptCycle < next)
            next = _nextCiaInterruptCycle;
        if (_nextInterruptPinEvaluationCycle < next)
            next = _nextInterruptPinEvaluationCycle;
        if (_nextStorageCycle < next) next = _nextStorageCycle;
        _nextDeviceCycle = next;
    }

    private void UpdateInterruptPin(long cycle)
    {
        var level = LightweightRegisters.GetHighestEnabledInterruptLevel(
            _cpuVisibleIntena,
            _cpuVisibleIntreq);
        if (level == _interruptPinLevel)
            return;
        _interruptPinLevel = level;
        _interruptPinChangeCycle = cycle;
    }

    // Keep the uncommon undriven read out of ordinary custom-register dispatch.
    // LastOutputCycle denotes a completed physical word, including an accepted
    // transfer whose consumer was subsequently canceled. Blitter idle phases
    // do not update LastBusOutputCycle. All six histories are cleared on reset.
    [System.Runtime.CompilerServices.MethodImpl(
        System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private bool PreviousSlotHadDmaOutput()
    {
        var lastCycle = Math.Max(_diskDma.LastOutputCycle, _paula.LastOutputCycle);
        lastCycle = Math.Max(lastCycle, _bitplanes.LastOutputCycle);
        lastCycle = Math.Max(lastCycle, _spriteDma.LastOutputCycle);
        lastCycle = Math.Max(lastCycle, _copper.LastOutputCycle);
        lastCycle = Math.Max(lastCycle, _blitter.LastBusOutputCycle);
        if (_akiko is not null) lastCycle = Math.Max(lastCycle, _akiko.Cd.LastOutputCycle);
        return _clock.Cycle == lastCycle + LightweightBusArbiter.SlotCycles;
    }

    private ushort ReadUndrivenCustomBus()
        => PreviousSlotHadDmaOutput() ? ReadPreviousDmaWord() : (ushort)0xFFFF;

    private ushort ReadPreviousDmaWord()
        => IsAga && _copper.LastOutputCycle == _clock.Cycle - LightweightBusArbiter.SlotCycles
            ? _copper.LastBusWord : (ushort)_chipBusLatch;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool TryReadSlowRamWord(uint address, out ushort value)
    {
        // Both bytes must be fitted. With no bank the upper bound is -1.
        var offset = unchecked(address - 0x00C00000u);
        if (offset < _slowRam.Length - 1)
        {
            value = BinaryPrimitives.ReadUInt16BigEndian(_slowRam.AsSpan((int)offset, 2));
            return true;
        }

        value = 0;
        return false;
    }

    private ushort ReadWordRaw(uint address)
    {
        address &= 0x00FF_FFFFu;
        if (_overlayEnabled && address < ChipRamCpuDecodeSize)
            return ReadMappedRomWord(address);
        if (address + 1 < ChipRamCpuDecodeSize)
        {
            var chipAddress = address & _chipRamCpuAddressMask;
            return chipAddress < _chipRam.Length
                ? BinaryPrimitives.ReadUInt16BigEndian(_chipRam.AsSpan((int)chipAddress, 2))
                : (ushort)0xFFFF;
        }
        if (TryReadSlowRamWord(address, out var word)) return word;
        if (IsCustomAddress(address))
        {
            var offset = (ushort)(address & 0x1FE);
            return offset switch
            {
                >= LightweightRegisters.ColorFirst and <= LightweightRegisters.ColorLast when IsAga
                    => _video.ReadAgaColor((offset - LightweightRegisters.ColorFirst) >> 1),
                LightweightRegisters.Vposr when ReadLatchedLightPen => (ushort)(_lightPenVpos | BeamLongLineFlag),
                LightweightRegisters.Vhposr when ReadLatchedLightPen => _lightPenVhpos,
                LightweightRegisters.Vposr => (ushort)(BeamFieldFlags | BeamLongLineFlag |
                    ((ReadBeamVerticalPosition() >> 8) & (IsEcsAgnus ? 7 : 1))),
                LightweightRegisters.Vhposr => (ushort)(((ReadBeamVerticalPosition() & 0xFF) << 8) |
                    (_clock.SyncStopped ? 0 : (_clock.ColorClock + LightweightClock.BeamReadbackLeadColorClocks) % _clock.ColorClocksPerLine)),
                // BLTDDAT does not drive the classic CPU bus. This also applies
                // to Gary mirrors such as $C00000 when slow RAM is absent.
                0x000 when !IsAga => ReadUndrivenCustomBus(),
                // Classic COPCON is write-only. A read-modify-write uses
                // the bus word, not the stored Copper danger-enable bit.
                LightweightRegisters.Copcon when !IsAga => ReadUndrivenCustomBus(),
                LightweightRegisters.Dmaconr =>
                    (ushort)(_registers.Dmacon | _blitter.ReadStatusBits(Cycle)),
                LightweightRegisters.Dskbytr => ReadDiskByteStatus(Cycle),
                LightweightRegisters.Clxdat => _sprites.PeekCollisionData,
                LightweightRegisters.Serdatr => _serial.ReadData(_registers.Intreq),
                // 8362 has no DENISEID. Model the undriven CPU read, never the
                // storage at this offset: preceding-CCK DMA data, else pull-ups.
                // Electrical decay / coincident edges remain unverified; see
                // docs/engine/TOWER_ASSAULT_INVESTIGATION.md.
                // Lisa's upper byte identifies the motherboard configuration; PAL A1200 uses 00.
                0x07C when IsAga => 0x00F8,
                0x07C when IsEcsDenise => 0xFFFC,
                LightweightRegisters.Hhposr when IsEcsAgnus => (ushort)_clock.ColorClock,
                0x07C => ReadUndrivenCustomBus(),
                0x00A => _controllers.ReadJoy0(_cd32Pads?.IsConnected(0) == true),
                0x00C => _controllers.ReadJoy1(_configuration.RoboCop3DongleEnabled),
                0x012 or 0x014 => _pots.ReadCounters((offset - 0x012) / 2, Cycle, ReadControllerPotPins(_registers.Read(0x034))),
                0x016 => _pots.ReadPins(Cycle, ReadControllerPotPins(_registers.Read(0x034)), _registers.Read(0x034)),
                _ => _registers.Read(offset)
            };
        }
        if (address >= KickstartAlias && TryGetRomRange(address, 2, out var rom, out var romOffset))
            return BinaryPrimitives.ReadUInt16BigEndian(rom.AsSpan(romOffset, 2));
        if (_fastRam is { } ram && ram.ContainsRange(address, 2))
            return BinaryPrimitives.ReadUInt16BigEndian(ram.Memory.AsSpan((int)(address - ram.ConfiguredBase), 2));
        if (IsAkikoAddress(address)) return (ushort)_akiko!.Read(address, 2, Cycle, strobe: false);
        if (_a1200Io is not null && IsA1200IoAddress(address)) return _a1200Io.ReadWord(address, Cycle, false);
        if (_rtc is not null && LightweightRealTimeClock.ContainsAddress(address))
        {
            _rtc.TryReadByte(address, out var high);
            _rtc.TryReadByte(address + 1, out var low);
            return (ushort)((high << 8) | low);
        }
        if (_autoconfig is not null) return (ushort)((ReadExpansionByte(address) << 8) | ReadExpansionByte(address + 1));
        return 0xFFFF;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private ushort ReadWordAt(uint address, long cycle)
    {
        // Fitted slow RAM replaces the Gary custom mirrors on the A500.
        // Leave storage and Gayle mappings on their normal strobe path.
        if (!_hasClockedStorage && _a1200Io is null && TryReadSlowRamWord(address, out var word))
            return word;
        return ReadMappedWordAt(address, cycle);
    }

    private ushort ReadMappedWordAt(uint address, long cycle)
    {
        if (IsAkikoAddress(address)) return (ushort)ReadAkiko(address, 2, cycle);
        if (_hasClockedStorage && address >= 0x200000)
        {
            if (_hdf?.CopperHdf.TryReadCompletionWord(address, out var completion) == true)
            { RefreshStorageSchedule(cycle); return completion; }
            if (_fmv?.ContainsBoardAddress(address) == true)
            {
                var response = _fmv.Read(address - _fmv.ConfiguredBase, 2, cycle);
                RefreshStorageSchedule(cycle);
                return (ushort)response;
            }
        }
        if (_a1200Io is not null && IsA1200IoAddress(address))
        { var value = _a1200Io.ReadWord(address, cycle); if (_a1200Io.HasDrive) { _configuration.StorageObserver?.AtaAccess(address, 2, false, value, cycle); RefreshStorageSchedule(cycle); } return value; }
        if ((address & 0x1FE) == LightweightRegisters.Clxdat && IsCustomAddress(address))
            return _sprites.ReadCollisionData();
        if (IsClassicAgnusReadStrobe(address))
            return StrobeClassicAgnusRegister(address, cycle);
        if (IsAgaPointerRead(address))
            return StrobeAgaPointerRead(address, cycle);
        StrobeCopperRead(address, cycle);
        var cia = DecodeCiaSelect(address);
        if (cia != CiaSelect.None)
        {
            var register = CiaRegister(address);
            var unused = _akiko is not null ? 0 : 0xFF;
            var high = (cia & CiaSelect.B) != 0 ? ReadCiaRegister(false, register, cycle) : unused;
            var low = (cia & CiaSelect.A) != 0 ? ReadCiaRegister(true, register, cycle) : unused;
            return (ushort)((high << 8) | low);
        }

        return ReadWordRaw(address);
    }

    private int ReadBeamVerticalPosition()
    {
        // The free-running OCS readback advances V at reported H2. The
        // hardware timeline still retires the line at its internal boundary.
        if (_clock.ColorClock + 2 < _clock.ColorClocksPerLine || IsEcsAgnus)
            return _clock.Line;

        var nextLine = _clock.Line + 1;
        return nextLine == _clock.LinesThisField ? 0 : nextLine;
    }

    private byte ReadByteAt(uint address, long cycle, bool chipTransfer)
    {
        if (IsAkikoAddress(address)) return (byte)ReadAkiko(address, 1, cycle);
        if (_hasClockedStorage && address >= 0x200000)
        {
            if (_hdf?.CopperHdf.TryReadCompletionByte(address, out var completion) == true)
            { RefreshStorageSchedule(cycle); return completion; }
            if (_fmv?.ContainsBoardAddress(address) == true)
            {
                var response = _fmv.Read(address - _fmv.ConfiguredBase, 1, cycle);
                RefreshStorageSchedule(cycle);
                return (byte)response;
            }
        }
        if (_rtc is not null && _rtc.TryReadByte(address, out var rtcValue)) return rtcValue;
        if (_a1200Io is not null && IsA1200IoAddress(address))
        { var value = _a1200Io.ReadByte(address, true, cycle); if (_a1200Io.HasDrive) { _configuration.StorageObserver?.AtaAccess(address, 1, false, value, cycle); RefreshStorageSchedule(cycle); } return value; }
        ushort word;
        if ((address & 0x1FE) == LightweightRegisters.Clxdat && IsCustomAddress(address))
            word = _sprites.ReadCollisionData();
        else if (IsClassicAgnusReadStrobe(address))
            word = StrobeClassicAgnusRegister(address, cycle);
        else if (IsAgaPointerRead(address))
            word = StrobeAgaPointerRead(address, cycle);
        else
        {
            StrobeCopperRead(address, cycle);
            var cia = DecodeCiaSelect(address);
            var lane = cia & CiaByteLane(address);
            if (lane != CiaSelect.None)
                return ReadCiaRegister(lane == CiaSelect.A, CiaRegister(address), cycle);
            if (cia != CiaSelect.None && _akiko is not null) return 0;
            word = ReadWordRaw(address & ~1u);
        }

        var data = (address & 1) == 0 ? word >> 8 : word;
        if (chipTransfer) _chipBusLatch = IsAga ? (byte)data : (uint)data;
        return (byte)data;
    }

    private bool IsClassicAgnusReadStrobe(uint address)
        => (address & 0x1FE) is LightweightRegisters.Bltcon1 or
            >= LightweightRegisters.Bltcmod and <= LightweightRegisters.Bltdmod or
            LightweightRegisters.Bpl1mod or LightweightRegisters.Bpl2mod &&
            !IsAga && IsCustomAddress(address);

    private ushort StrobeClassicAgnusRegister(uint address, long cycle)
    {
        // Agnus strobes the whole word for either byte lane. CPU readback
        // follows the separate undriven-bus rule.
        var busWord = (ushort)_chipBusLatch;
        var readback = ReadUndrivenCustomBus();
        WriteCpuCustomRegister((ushort)(address & 0x1FE), busWord, cycle);
        return readback;
    }

    [System.Runtime.CompilerServices.MethodImpl(
        System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private void StrobeCopperRead(uint address, long cycle)
    {
        // COPJMP1/2 are address strobes on reads as well as writes. Peeks bypass this path.
        if ((address & 0x1FC) != LightweightRegisters.Copjmp1 || !IsCustomAddress(address))
            return;
        _copper.OnRegisterWrite((ushort)(LightweightRegisters.Copjmp1 + (address & 2)), cycle, this);
        RefreshNextDeviceCycle();
    }

    private bool IsAgaPointerRead(uint address)
    {
        if (!IsAga) return false;
        var offset = address & 0x1FE;
        return (offset is >= LightweightRegisters.Cop1lch and <= LightweightRegisters.Cop2lcl ||
                (offset & 0x1E0) is LightweightRegisters.BplPointerFirst or LightweightRegisters.SpritePointerFirst) &&
            IsCustomAddress(address);
    }

    private ushort StrobeAgaPointerRead(uint address, long cycle)
    {
        // Lisa drives zero into the selected pointer half on a CPU read.
        var busWord = PreviousSlotHadDmaOutput() ? ReadPreviousDmaWord() :
            (address & 2) != 0 ? (ushort)_chipBusLatch : (ushort)(_chipBusLatch >> 16);
        WriteCustomRegister((ushort)(address & 0x1FE), 0, cycle);
        return busWord;
    }

    private const uint KickstartAlias = 0xA80000, ExtensionAlias = 0xB00000;

    // Resolve one contiguous run in a physical ROM bank. A transfer across a
    // bank boundary falls back to the individual bus strobes.
    private bool TryGetRomRange(uint address, int bytes, out byte[] memory, out int offset)
    {
        memory = _rom;
        offset = 0;
        if (bytes <= 0) return false;
        uint bankOffset;
        bool extension;
        if (_overlayEnabled && address < ChipRamCpuDecodeSize)
        {
            bankOffset = address & 0x7FFFF;
            extension = _overlayUsesExtension;
            if (!extension) bankOffset += (uint)_romImageOffset;
        }
        else if (address is >= RomBase and < 0x1000000)
        {
            bankOffset = address - RomBase;
            extension = false;
        }
        else if (address is >= ExtensionRomBase and < ExtensionRomBase + 0x80000)
        {
            bankOffset = address - ExtensionRomBase;
            extension = _extensionRomLoaded;
        }
        else if (IsAga && address is >= KickstartAlias and < ExtensionAlias + 0x80000)
        {
            bankOffset = address & 0x7FFFF;
            extension = address >= ExtensionAlias && _extensionRomLoaded;
        }
        else return false;

        offset = (int)bankOffset;
        if (extension)
        {
            memory = _extensionRom;
            return (long)offset + bytes <= _extensionRomImageLength;
        }
        return _romLoaded && offset >= _romImageOffset &&
            (long)offset + bytes <= _romImageOffset + _romImageLength;
    }

    private ushort ReadMappedRomWord(uint address)
        => TryGetRomRange(address, 2, out var memory, out var offset)
            ? BinaryPrimitives.ReadUInt16BigEndian(memory.AsSpan(offset, 2)) : (ushort)0xFFFF;

    private void WriteByteRaw(uint address, byte value, long cycle)
    {
        var cia = DecodeCiaSelect(address);
        if (cia != CiaSelect.None)
        {
            // EC020 byte writes drive the selected CIA on either lane. Gary's
            // dual select also presents the same byte to both chips.
            if (CpuModel == M68kCpuModel.M68EC020 || cia == CiaSelect.Both || (cia & CiaByteLane(address)) != 0)
                WriteSelectedCias(cia, address, value, value, cycle);
            return;
        }

        address &= 0x00FF_FFFFu;
        if (IsAkikoAddress(address))
        {
            WriteAkiko(address, 1, value, cycle);
            return;
        }
        if (_rtc is not null && _rtc.TryWriteByte(address, value)) return;
        if (_a1200Io is not null && IsA1200IoAddress(address))
        { _a1200Io.WriteByte(address, value, cycle); if (_a1200Io.HasDrive) { _configuration.StorageObserver?.AtaAccess(address, 1, true, value, cycle); RefreshStorageSchedule(cycle); } return; }
        if (address >= 0x200000)
        {
            if (_fmv?.ContainsBoardAddress(address) == true)
            {
                _fmv.Write(address - _fmv.ConfiguredBase, 1, value, cycle);
                RefreshStorageSchedule(cycle);
                return;
            }
            if (TryWriteExpansionByte(address, value)) return;
        }
        var aligned = address & ~1u;
        if (IsCustomAddress(aligned))
        {
            // The custom chips latch a whole word even for a CPU byte write.
            var lanes = (ushort)(value * 0x0101);
            if (_configuration.CpuModel is M68kCpuModel.M68040 or M68kCpuModel.M68060)
            {
                if ((address & 1) == 0) lanes = (ushort)(value << 8);
            }
            else if (IsAga && (address & 1) != 0)
                lanes = value;
            WriteCpuCustomRegister((ushort)(aligned & 0x1FE), lanes, cycle);
            return;
        }
        var word = ReadWordRaw(aligned);
        word = (address & 1) == 0
            ? (ushort)((word & 0x00FF) | (value << 8))
            : (ushort)((word & 0xFF00) | value);
        WriteWordRaw(aligned, word, cycle);
    }

    private void WriteWordRaw(uint address, ushort value, long cycle = 0)
    {
        address &= 0x00FF_FFFFu;
        var cia = DecodeCiaSelect(address);
        if (cia != CiaSelect.None)
        {
            WriteSelectedCias(cia, address, (byte)(value >> 8), (byte)value, cycle);
            return;
        }
        if (_overlayEnabled && address < ChipRamCpuDecodeSize)
            return;
        if (address + 1 < ChipRamCpuDecodeSize)
        {
            address &= _chipRamCpuAddressMask;
            if (address >= _chipRam.Length) return;
            _chipRam[address] = (byte)(value >> 8);
            _chipRam[address + 1] = (byte)value;
            NotifyJitRamWrite(address, 2);
            return;
        }
        if (address >= 0x00C00000 && address + 1 < 0x00C00000 + _slowRam.Length)
        {
            var offset = (int)(address - 0x00C00000);
            _slowRam[offset] = (byte)(value >> 8);
            _slowRam[offset + 1] = (byte)value;
            NotifyJitRamWrite(address, 2);
            return;
        }
        if (IsCustomAddress(address))
        {
            WriteCpuCustomRegister((ushort)(address & 0x1FE), value, cycle);
            return;
        }
        if (_fastRam is { } ram && ram.ContainsRange(address, 2))
        {
            BinaryPrimitives.WriteUInt16BigEndian(ram.Memory.AsSpan((int)(address - ram.ConfiguredBase), 2), value);
            NotifyJitRamWrite(address, 2);
            return;
        }
        if (IsAkikoAddress(address))
        {
            WriteAkiko(address, 2, value, cycle);
            return;
        }
        if (_a1200Io is not null && IsA1200IoAddress(address))
        { _a1200Io.WriteWord(address, value, cycle); if (_a1200Io.HasDrive) { _configuration.StorageObserver?.AtaAccess(address, 2, true, value, cycle); RefreshStorageSchedule(cycle); } return; }
        if (_rtc is not null && LightweightRealTimeClock.ContainsAddress(address))
        {
            _rtc.TryWriteByte(address, (byte)(value >> 8));
            _rtc.TryWriteByte(address + 1, (byte)value);
            return;
        }
        if (_autoconfig is not null)
        {
            if (_fmv?.ContainsBoardAddress(address) == true)
            {
                _fmv.Write(address - _fmv.ConfiguredBase, 2, value, cycle);
                RefreshStorageSchedule(cycle);
                return;
            }
            if (_autoconfig.CurrentBoard?.Identity.BusKind == AutoconfigBusKind.ZorroIII && TryWriteExpansionWord(address, value)) return;
            TryWriteExpansionByte(address, (byte)(value >> 8));
            TryWriteExpansionByte(address + 1, (byte)value);
        }
    }

    private void WriteCpuCustomRegister(ushort offset, ushort value, long cycle)
    {
        if (offset == LightweightRegisters.Dskbytr)
        {
            ReadDiskByteStatus(cycle);
            return;
        }
        WriteCustomRegister(offset, value, cycle);
    }

    private ushort ReadDiskByteStatus(long cycle)
    {
        _diskSerial.AdvanceIdle(cycle, this);
        return _diskSerial.ReadByteStatus(_registers, _diskDma.Active);
    }

    private void WriteCustomRegister(ushort offset, ushort value, long cycle, bool fromCopper = false)
    {
        offset &= 0x01FE;
        if (offset == LightweightRegisters.Clxdat)
        {
            _sprites.ReadCollisionData();
            return;
        }
        if (offset == LightweightRegisters.Serdatr) return;
        if (offset == LightweightRegisters.Refptr && IsEcsAgnus)
        {
            if (IsAga) WriteAgaRefreshPointer(value);
            else WriteEcsRefreshPointer(value);
        }
        if (IsEcsAgnus && offset == LightweightRegisters.Bltcon0l)
        {
            _registers.Write(LightweightRegisters.Bltcon0,
                (ushort)((_registers.Read(LightweightRegisters.Bltcon0) & 0xFF00) | (value & 0xFF)));
            _blitter.WriteAreaControl0(value, lowOnly: true, cycle);
        }
        else if (offset == LightweightRegisters.Bltcon0)
        {
            _blitter.WriteAreaControl0(value, lowOnly: false, cycle);
        }
        else if (offset == LightweightRegisters.Bltcon1)
        {
            _blitter.WriteAreaControl1(value, cycle);
        }
        if (offset is LightweightRegisters.Diwstrt or LightweightRegisters.Diwstop) DiwHighValid = false;
        if (offset == LightweightRegisters.Diwhigh)
        {
            if (!IsEcsAgnus && !IsEcsDenise) return;
            value &= IsEcsAgnus ? (ushort)0x2F2F : (ushort)0x2727;
            DiwHighValid = true;
        }
        if (offset == LightweightRegisters.Bplcon3)
        {
            if (!IsEcsDenise) return;
            value &= IsAga ? (ushort)0xFEF7 : (ushort)0x0037;
        }
        if (offset is >= LightweightRegisters.Htotal and <= LightweightRegisters.Hcenter)
        {
            if (!IsEcsAgnus || offset == LightweightRegisters.Hhposr) return;
            value &= offset switch
            {
                LightweightRegisters.Beamcon0 => (ushort)0x7FFF,
                LightweightRegisters.Vtotal or LightweightRegisters.Vsstop or LightweightRegisters.Vbstrt or
                    LightweightRegisters.Vbstop or LightweightRegisters.Vsstrt => (ushort)0x07FF,
                _ => (ushort)0x01FF
            };
        }
        if (offset is LightweightRegisters.Bplcon4 or LightweightRegisters.Fmode or LightweightRegisters.Clxcon2)
        {
            if (!IsAga) return;
            if (offset == LightweightRegisters.Fmode) value &= 0xC00F;
            if (offset == LightweightRegisters.Clxcon2) value &= 0x00C3;
        }
        if (offset == 0x036) _controllers.WriteJoytest(value);
        if (offset == 0x034)
        {
            _pots.WriteControl(value, cycle, ReadControllerPotPins(_registers.Read(0x034)));
            _cd32Pads?.WritePotgo(value);
        }
        if (offset == LightweightRegisters.Vposw)
        {
            var wasLong = _clock.IsLongLine;
            _clock.SelectLongField((value & 0x8000) != 0);
            if (IsEcsAgnus) _clock.ConfigureEcs(this, clearLongLine: true);
            _registers.Write(offset, value);
            if (wasLong) OnRasterTimingChanged(cycle);
            else RefreshCiaInterruptCycle();
            return;
        }

        if (offset is LightweightRegisters.AdkconWrite or LightweightRegisters.Dsklen or LightweightRegisters.Dsksync)
            _diskSerial.AdvanceIdle(cycle, this);
        if (offset == LightweightRegisters.AdkconWrite)
            _diskSerial.AdvanceReceiver(cycle, this);
        var previousDmacon = offset == LightweightRegisters.DmaconWrite
            ? _registers.Dmacon
            : (ushort)0;
        var previousIntreq = offset == LightweightRegisters.IntreqWrite
            ? _registers.Intreq
            : (ushort)0;
        if (offset is >= LightweightRegisters.Bltcmod and <= LightweightRegisters.Bltdmod)
            _blitter.WriteAreaModulo(offset, value, cycle, fromCopper, this);
        _registers.Write(offset, value);

        if (IsAga && offset == LightweightRegisters.Clxcon)
            _registers.Write(LightweightRegisters.Clxcon2, 0);

        if (IsEcsAgnus && offset is LightweightRegisters.Beamcon0 or LightweightRegisters.Htotal or LightweightRegisters.Vtotal)
        {
            _clock.ConfigureEcs(this);
            OnRasterTimingChanged(cycle);
        }
        if (IsEcsAgnus && offset == LightweightRegisters.Hhposw)
        {
            _clock.ApplyHorizontalPosition(value);
            _copper.OnBeamSyncChanged(cycle, this);
            _blitter.OnBeamSyncChanged(cycle, this);
            OnRasterTimingChanged(cycle);
        }
        if (offset == LightweightRegisters.Diwhigh)
        {
            _bitplanes.OnRegisterWrite(offset, value, cycle, this);
            _video.OnRegisterWrite(offset, value, cycle);
        }
        if (offset is LightweightRegisters.Bplcon3 or LightweightRegisters.Bplcon4 or LightweightRegisters.Fmode or LightweightRegisters.Clxcon2)
            _video.OnRegisterWrite(offset, value, cycle);
        if (offset == LightweightRegisters.Fmode)
        {
            _bitplanes.OnRegisterWrite(offset, value, cycle, this);
            _spriteDma.OnRegisterWrite(offset, cycle, this);
        }
        if (offset is LightweightRegisters.Diwhigh or LightweightRegisters.Bplcon3 or
            LightweightRegisters.Bplcon4 or LightweightRegisters.Fmode or LightweightRegisters.Clxcon2)
        {
            RefreshNextDeviceCycle();
            return;
        }

        var refreshDeviceCycle = true;
        if (offset >= LightweightRegisters.ColorFirst &&
            offset <= LightweightRegisters.ColorLast)
        {
            _video.OnRegisterWrite(offset, value, cycle);
            // A palette write only activates/advances video. Every other
            // device deadline is unchanged; the aggregate can only decrease.
            // TickDevices recomputes it after any in-flight Copper MOVE.
            if (_video.NextCycle < _nextDeviceCycle) _nextDeviceCycle = _video.NextCycle;
            return;
        }
        else if (offset is LightweightRegisters.Copjmp1 or
            LightweightRegisters.Copjmp2)
        {
            _copper.OnRegisterWrite(offset, cycle, this, fromCopper);
        }
        else if (offset >= LightweightRegisters.SpritePosFirst &&
            offset <= LightweightRegisters.SpriteRegisterLast)
        {
            if ((offset & 7) <= 2)
            {
                _spriteDma.OnRegisterWrite(offset, cycle, this);
            }
            var accepted = IsAga
                ? _sprites.OnAgaRegisterWrite(offset, value, cycle,
                    (_registers.Read(LightweightRegisters.Fmode) >> 2) & 3, (ushort)_chipBusLatch)
                : _sprites.OnRegisterWrite(offset, value, cycle);
            if (accepted)
            {
                _video.ActivateForSprite(cycle);
            }
        }
        else if (offset >= LightweightRegisters.SpritePointerFirst &&
            offset <= LightweightRegisters.SpritePointerLast)
        {
            _spriteDma.OnRegisterWrite(offset, cycle, this);
        }
        else if (offset >= LightweightRegisters.BplPointerFirst &&
            offset <= LightweightRegisters.BplPointerLast)
        {
            _bitplanes.OnRegisterWrite(offset, value, cycle, this);
        }
        else if (offset >= LightweightRegisters.BpldatFirst &&
            offset <= (IsAga ? LightweightRegisters.AgaBpldatLast : LightweightRegisters.BpldatLast))
        {
            if (IsAga)
                _video.AcceptAgaBitplaneRegister((offset - LightweightRegisters.BpldatFirst) >> 1,
                    value, _registers.Read(LightweightRegisters.Fmode) & 3, (ushort)_chipBusLatch, cycle);
            else
                _video.OnRegisterWrite(offset, value, cycle);
        }
        else if (offset >= LightweightRegisters.Aud0lch &&
            offset <= LightweightRegisters.Aud3dat)
        {
            _paula.OnRegisterWrite(offset, value, cycle, this);
        }
        else
        {
            switch (offset)
            {
                case LightweightRegisters.Serdat:
                    _serial.WriteData(value, cycle);
                    _nextSerialCycle = _serial.NextCycle;
                    RefreshCiaInterruptCycle();
                    break;
                case LightweightRegisters.Serper:
                    _serial.WritePeriod(value);
                    break;
                case LightweightRegisters.Dsklen:
                    _diskDma.WriteLength(value, cycle, this);
                    RefreshDiskSchedule();
                    break;
                case LightweightRegisters.DmaconWrite:
                    _diskDma.OnDmaconChanged(cycle, this);
                    _bitplanes.OnRegisterWrite(offset, value, cycle, this);
                    _video.OnRegisterWrite(offset, value, cycle);
                    _copper.OnDmaconChanged(
                        previousDmacon,
                        _registers.Dmacon,
                        cycle,
                        this);
                    _blitter.OnDmaconChanged(
                        previousDmacon,
                        _registers.Dmacon,
                        cycle,
                        this,
                        fromCopper);
                    _spriteDma.OnDmaconChanged(
                        previousDmacon,
                        _registers.Dmacon,
                        cycle, this);
                    _paula.OnDmaconChanged(
                        previousDmacon,
                        _registers.Dmacon,
                        cycle,
                        this);
                    break;
                case LightweightRegisters.AdkconWrite:
                    _paula.OnAdkconChanged(_registers.Adkcon, cycle);
                    _serial.WriteBreak((_registers.Adkcon & 0x0800) != 0);
                    // WORDSYNC is sampled on received input. This write does
                    // not change the latched start gate or buffered DMA state.
                    RefreshDiskSchedule();
                    break;
                case LightweightRegisters.Dsksync:
                    _diskSerial.CompareSync(cycle, this);
                    break;
                case LightweightRegisters.Bplcon0:
                    _clock.SetExternalSync((value & 2) != 0, this);
                    RefreshCiaInterruptCycle();
                    _bitplanes.OnRegisterWrite(offset, value, cycle, this);
                    _video.OnRegisterWrite(offset, value, cycle);
                    break;
                case LightweightRegisters.Bplcon1:
                case LightweightRegisters.Bplcon2:
                case LightweightRegisters.Clxcon:
                    _video.OnRegisterWrite(offset, value, cycle);
                    break;
                case LightweightRegisters.Diwstrt:
                case LightweightRegisters.Diwstop:
                    _bitplanes.OnRegisterWrite(offset, value, cycle, this);
                    _video.OnRegisterWrite(offset, value, cycle);
                    break;
                case LightweightRegisters.Ddfstrt:
                case LightweightRegisters.Ddfstop:
                    _bitplanes.OnRegisterWrite(offset, value, cycle, this);
                    break;
                case LightweightRegisters.Bltadat:
                case LightweightRegisters.Bltbdat:
                case LightweightRegisters.Bltcdat:
                    _blitter.WriteSourceData(offset, value, this);
                    break;
                case LightweightRegisters.Bltapth:
                case LightweightRegisters.Bltapth + 2:
                case LightweightRegisters.Bltbpth:
                case LightweightRegisters.Bltbpth + 2:
                case LightweightRegisters.Bltcpth:
                case LightweightRegisters.Bltcpth + 2:
                case LightweightRegisters.Bltdpth:
                case LightweightRegisters.Bltdpth + 2:
                case LightweightRegisters.Bltsizv:
                case LightweightRegisters.Bltsizh:
                case LightweightRegisters.Bltsize:
                    _blitter.OnRegisterWrite(offset, value, cycle, this, fromCopper);
                    break;
                case LightweightRegisters.IntenaWrite:
                    ScheduleInterruptEnableVisibility(
                        cycle + LightweightClock.CpuCyclesPerColorClock);
                    refreshDeviceCycle = false;
                    break;
                case LightweightRegisters.IntreqWrite:
                    _serial.AcknowledgeReceive(value);
                    // A CIA may fire again between the handler's ICR read
                    // and its Paula acknowledgement. A still-asserted /IRQ
                    // must survive that clear; there need not be another edge.
                    if ((value & 0x8000) == 0 && (value & 0x2008) != 0)
                    {
                        ushort held = 0;
                        if (_ciaA.InterruptAsserted) held |= 0x0008;
                        if (StorageInterruptAsserted) held |= 0x0008;
                        if (_ciaB.InterruptAsserted) held |= 0x2000;
                        _registers.SetHardwareInterruptRequest((ushort)(held & value));
                    }
                    ScheduleInterruptRequestVisibility(
                        (ushort)(previousIntreq ^ _registers.Intreq),
                        cycle + LightweightClock.CpuCyclesPerColorClock);
                    refreshDeviceCycle = false;
                    break;
                default:
                    refreshDeviceCycle = false;
                    break;
            }
        }

        if (refreshDeviceCycle)
        {
            RefreshNextDeviceCycle();
        }
    }

    private byte ReadCiaPins(bool ciaA, int register, long cycle)
    {
        var pins = (byte)0xFF;
        if (ciaA && register == 1) pins = _parallelInputPins;
        if (ciaA && register == 0)
            foreach (var drive in _floppies) pins &= drive.ReadInputPins(cycle);
        if (ciaA && register == 0)
        {
            pins &= _controllers.ReadFirePins(_cd32Pads?.IsConnected(0) == true);
            if (_cd32Pads is not null) pins = _cd32Pads.FirePins(pins);
        }
        return pins;
    }

    private byte ReadCiaRegister(bool ciaA, int register, long cycle)
    {
        var cia = ciaA ? _ciaA : _ciaB;
        var value = cia.ReadRegister(register, ReadCiaPins(ciaA, register, cycle), cycle, out var interruptCycle);
        HandleCiaInterrupt(ciaA, interruptCycle);
        RefreshCiaInterruptCycle();
        return value;
    }

    private void WriteCiaRegister(bool ciaA, int register, byte value, long cycle)
    {
        var cia = ciaA ? _ciaA : _ciaB;
        var startsTod = register == 8 && !cia.TodRunning;
        cia.WriteRegister(register, value, cycle, out var interruptCycle);
        if (startsTod && cia.TodRunning && UsesPhasedPalTod && (!ciaA || _clock.Line == 5))
            SchedulePalTodPulse(ciaA, _clock.LineStartCycle);
        if (ciaA && register == 1)
            ParallelDataWritten?.Invoke(value, ToBoardCycle(_cpu.State.Cycles), cycle);
        HandleCiaInterrupt(ciaA, interruptCycle);
        if (ciaA && register is 0x0C or 0x0E)
        {
            _keyboard.HostDataChanged(_ciaA.SerialSpHigh, cycle);
        }
        if (ciaA)
        {
            if (register == 0 && _configuration.RoboCop3DongleEnabled)
                _controllers.WriteDongleFire(value, cia.ReadDataDirection(0));
            if (IsAga)
            {
                // On Alice motherboards the first CIA-A write releases OVL until reset.
                if (_overlayEnabled) SetOverlay(false);
                if (_cd32Pads is not null && register is 0x00 or 0x02)
                    _cd32Pads.WriteCiaPort(cia.ReadPortLatch(0), cia.ReadDataDirection(0));
            }
            else if (register is 0x00 or 0x02)
                UpdateOverlayFromCiaA();
        }
        if (!ciaA) UpdateFloppyControlPins(cycle);
        RefreshCiaInterruptCycle();
    }

    private void UpdateFloppyControlPins(long cycle)
    {
        var pins = _ciaB.ReadPort(1, 0xFF, cycle);
        if (pins == _ciaBPortPins) return;
        _ciaBPortPins = pins;
        for (var i = 0; i < _floppies.Length; i++)
        {
            var drive = _floppies[i];
            drive.WriteControlPins(pins, cycle);
            _diskSerial.OnDriveChanged(drive, cycle);
        }
        RefreshDiskSchedule();
    }

    private void RefreshDiskSchedule()
    {
        _nextDiskCycle = long.MaxValue;
        _selectedReaders = 0;
        var preserved = false;
        foreach (var drive in _floppies)
        {
            if (drive.NextBitCycle < _nextDiskCycle) _nextDiskCycle = drive.NextBitCycle;
            if (drive.Selected && drive.MotorOn && drive.Mounted)
            {
                _selectedReaders++;
                preserved |= drive.UsesPreservedReceiver;
            }
        }
        var idle = _selectedReaders == 0 && !_diskDma.Writing;
        var recover = (preserved || _selectedReaders > 1) && !_diskDma.Writing;
        _diskSerial.ConfigureReceiver(Cycle, idle || recover, idle, this);
        _nextDiskCycle = Math.Min(_nextDiskCycle, _diskSerial.NextRecoveredCycle(this));
    }

    private void AdvanceCiasTo(long cycle)
    {
        if (cycle == _nextSerialCycle)
        {
            _serial.Step(cycle, this);
            _nextSerialCycle = _serial.NextCycle;
        }
        AdvanceTimedCia(_ciaA, 0x0008, cycle, ref _ciaATimedRequestCycle);
        AdvanceTimedCia(_ciaB, 0x2000, cycle, ref _ciaBTimedRequestCycle);
        HandleCiaInterrupt(ciaA: true, _ciaA.RetireTodAlarm(cycle));
        HandleCiaInterrupt(ciaA: false, _ciaB.RetireTodAlarm(cycle));
        if (_ciaATodPulseCycle <= cycle)
        {
            _ciaA.PulseTod(_ciaATodPulseCycle, PalTodAlarmDelayCycles);
            _ciaATodPulseCycle = long.MaxValue;
        }
        if (_ciaBTodPulseCycle <= cycle)
        {
            _ciaB.PulseTod(_ciaBTodPulseCycle, PalTodAlarmDelayCycles);
            _ciaBTodPulseCycle = long.MaxValue;
        }
        _keyboard.HostDataChanged(_ciaA.SerialSpHigh, cycle);
        UpdateFloppyControlPins(cycle);
        if (cycle == _keyboard.NextCycle) _keyboard.Step(cycle, _ciaA, this);
        RefreshCiaInterruptCycle();
    }

    private void AdvanceTimedCia(LightweightCia cia, ushort request, long cycle, ref long requestCycle)
    {
        if (requestCycle <= cycle)
        {
            LatchHardwareInterrupt(request, requestCycle, cpuVisibilityDelay: 0);
            requestCycle = long.MaxValue;
        }

        var interruptCycle = cia.AdvanceTo(cycle);
        if (interruptCycle != long.MaxValue)
        {
            // The asynchronous CIA /IRQ reaches Paula on the next CCK.
            requestCycle = Math.Min(requestCycle, interruptCycle + LightweightClock.CpuCyclesPerColorClock);
            if (requestCycle <= cycle)
            {
                LatchHardwareInterrupt(request, cycle, cpuVisibilityDelay: 0);
                requestCycle = long.MaxValue;
            }
        }
    }

    internal void SetKeyboardPins(bool dataHigh, bool clockHigh, long cycle)
    {
        HandleCiaInterrupt(ciaA: true, _ciaA.SetSerialPins(dataHigh, clockHigh, cycle));
    }

    private void HandleCiaInterrupt(bool ciaA, long interruptCycle)
    {
        if (interruptCycle == long.MaxValue)
            return;
        LatchHardwareInterrupt(
            ciaA ? (ushort)0x0008 : (ushort)0x2000,
            interruptCycle,
            cpuVisibilityDelay: 8);
    }

    private const int PalTodAlarmDelayCycles = 4 * LightweightCia.CpuCyclesPerTick;

    private void SchedulePalTodPulse(bool ciaA, long lineStart)
    {
        // The fixed PAL sync outputs rise within the line. In a long field
        // VSYNC ends half a line later than in a short field. The CIA samples
        // the input on its E-clock cadence before the counter becomes visible.
        var syncEnd = ciaA ? (_clock.IsLongField ? 132 : 18) : 35;
        var edge = lineStart + syncEnd * LightweightClock.CpuCyclesPerColorClock;
        const int qualificationPeriod = 4 * LightweightCia.CpuCyclesPerTick;
        const int propagationCycles = 8 * LightweightCia.CpuCyclesPerTick;
        var pulse = edge - edge % qualificationPeriod + qualificationPeriod + propagationCycles;
        if (pulse <= Cycle) return;

        if (ciaA) _ciaATodPulseCycle = pulse;
        else _ciaBTodPulseCycle = pulse;
        _nextCiaInterruptCycle = Math.Min(_nextCiaInterruptCycle, pulse);
        _nextDeviceCycle = Math.Min(_nextDeviceCycle, pulse);
    }

    private void RefreshCiaInterruptCycle()
    {
        _nextCiaInterruptCycle = Math.Min(
            _ciaA.GetNextActiveInterruptCycle(),
            _ciaB.GetNextActiveInterruptCycle());
        _nextCiaInterruptCycle = Math.Min(_nextCiaInterruptCycle,
            Math.Min(_ciaATimedRequestCycle, _ciaBTimedRequestCycle));
        if (UsesPhasedPalTod)
        {
            _nextCiaInterruptCycle = Math.Min(_nextCiaInterruptCycle,
                Math.Min(_ciaATodPulseCycle, _ciaBTodPulseCycle));
        }
        else
        {
            _ciaATodPulseCycle = _ciaBTodPulseCycle = long.MaxValue;
            if (_akiko is null)
                _nextCiaInterruptCycle = Math.Min(_nextCiaInterruptCycle,
                    _ciaA.GetNextTodInterruptCycle(_clock.NextFrameCycle, 0));
            else if (_ciaA.TodRunning)
                _nextCiaInterruptCycle = Math.Min(_nextCiaInterruptCycle, _clock.NextLineCycle);
            var lineAlarm = _ciaB.GetNextTodInterruptCycle(_clock.NextLineCycle, LineCycles);
            // NTSC alternates 227/228 CCK lines and restarts the parity each field.
            // Revisit an enabled future alarm at the next real line boundary rather
            // than extrapolating the current line period across that change.
            if (_clock.AlternatingLines && lineAlarm != long.MaxValue) lineAlarm = _clock.NextLineCycle;
            _nextCiaInterruptCycle = Math.Min(_nextCiaInterruptCycle, lineAlarm);
        }
        _nextCiaInterruptCycle = Math.Min(_nextCiaInterruptCycle, _keyboard.NextCycle);
        // UART shares this infrequent interface deadline; idle serial hardware
        // adds no extra check to every display/device tick.
        _nextCiaInterruptCycle = Math.Min(_nextCiaInterruptCycle, _nextSerialCycle);
        RefreshNextDeviceCycle();
    }

    private void UpdateOverlayFromCiaA()
    {
        var latch = _ciaA.ReadPortLatch(0);
        var direction = _ciaA.ReadDataDirection(0);
        var outputPins = (byte)((latch & direction) | (0xFF & ~direction));
        SetOverlay(_romLoaded && (outputPins & 1) != 0);
    }

    private void SetOverlay(bool enabled)
    {
        if (_overlayEnabled != enabled) { _overlayEnabled = enabled; InvalidateCpuMemoryMap(); }
    }

    private const int CiaBusSyncPhase = 2;
    private const int CiaBusPreStrobeCycles = 4;
    private const int AgaCiaBusSyncPhase = 4;
    private const int AgaCiaBusPreStrobeCycles = 6;
    private const int CiaBusTailCycles = 6;

    [Flags]
    private enum CiaSelect : byte { None = 0, A = 1, B = 2, Both = A | B }

    internal bool IsEc020CiaAddress(uint address) =>
        (address & 0xFFE00000) == 0xA00000 && CpuModel == M68kCpuModel.M68EC020 &&
        DecodeCiaSelect(address) != CiaSelect.None;

    private CiaSelect DecodeCiaSelect(uint address)
    {
        if ((address & 0xE00000) != 0xA00000) return CiaSelect.None;
        if (_akiko is not null)
        {
            if ((address & 0xFE0000) != 0xBE0000) return CiaSelect.None;
            return (address & 0x2000) == 0 ? CiaSelect.B : CiaSelect.A;
        }
        if (IsAga && (address & 0xFFF000) is not (0xBFD000 or 0xBFE000)) return CiaSelect.None;
        // Gary's active-low A12/A13 selects are independent of the register index.
        return (CiaSelect)((~address >> 12) & 3);
    }

    private static CiaSelect CiaByteLane(uint address) => (address & 1) == 0 ? CiaSelect.B : CiaSelect.A;
    private static int CiaRegister(uint address) => (int)((address >> 8) & 15);

    private void WriteSelectedCias(CiaSelect cia, uint address, byte high, byte low, long cycle)
    {
        var register = CiaRegister(address);
        if ((cia & CiaSelect.B) != 0) WriteCiaRegister(false, register, high, cycle);
        if ((cia & CiaSelect.A) != 0) WriteCiaRegister(true, register, low, cycle);
    }

    private uint ReadLongRaw(uint address)
        => ((uint)ReadWordRaw(address) << 16) | ReadWordRaw(address + 2);

    private static void InitializeAgaChipRam(Span<byte> ram)
    {
        // The AGA startup pattern alternates eight-byte stripes and
        // reverses their polarity at each 2 KiB boundary.
        const int rowSize = 2048;
        const int stripeSize = 8;
        for (var rowStart = 0; rowStart < ram.Length; rowStart += rowSize)
        {
            var firstStripe = rowStart + ((rowStart & rowSize) == 0 ? 0 : stripeSize);
            for (var offset = firstStripe; offset < rowStart + rowSize; offset += 2 * stripeSize)
            {
                ram.Slice(offset, stripeSize).Fill(byte.MaxValue);
            }
        }
    }

    private void InstallResetLoop()
    {
        _chipRam[0x1000] = 0x4E;
        _chipRam[0x1001] = 0x71;
        _chipRam[0x1002] = 0x60;
        _chipRam[0x1003] = 0xFC;
        WriteLongRaw(0, (uint)(_chipRam.Length - 4));
        WriteLongRaw(4, 0x1000);
    }

    private void WriteLongRaw(uint address, uint value)
    {
        WriteWordRaw(address, (ushort)(value >> 16));
        WriteWordRaw(address + 2, (ushort)value);
    }

    private void ThrowIfDisposed()
    {
        if (_disposed) throw new ObjectDisposedException(nameof(LightweightA500Machine));
    }
}

/// <summary>Applied once at submission on the hardware owner thread. Joystick
/// bits: up=1, down=2, left=4, right=8, fire=16, second fire=32; port 0 bit 7
/// selects a joystick instead of the default mouse. Mouse buttons: left=1,
/// right=2, middle=4. Deltas are relative counts. KeyCode is 0 for no event or
/// 0x100 | raw key byte (bit 7 release), so raw key zero remains representable.</summary>
public readonly record struct LightweightInputState(
    byte JoystickPort0,
    byte JoystickPort1,
    byte MouseButtons,
    short MouseDeltaX,
    short MouseDeltaY,
    ushort KeyCode);

public readonly record struct LightweightDriveState(
    int Cylinder, int Head, bool MotorOn, bool Selected, bool ActiveDma);
