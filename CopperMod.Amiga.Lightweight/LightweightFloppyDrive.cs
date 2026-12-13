using System.Buffers.Binary;
using CopperDisk;

namespace CopperMod.Amiga.Lightweight;

/// <summary>Owned floppy tracks, control pins and independent spindle.</summary>
internal sealed partial class LightweightFloppyDrive
{
    internal LightweightFloppyDrive(int index = 0,
        LightweightFloppyDriveType type = LightweightFloppyDriveType.DoubleDensity,
        LightweightFloppyTiming timing = default)
    {
        if (timing.SpindlePhaseCcks is < 0 || timing.MotorReadyDelayCycles is < 0)
            throw new ArgumentOutOfRangeException(nameof(timing), "Floppy phase and READY delay must be nonnegative.");
        _selectMask = 8 << index;
        _highDensityDrive = type == LightweightFloppyDriveType.HighDensity;
        _timing = timing;
    }
    private readonly bool _highDensityDrive;
    private bool _highDensityMedia;
    private int _idBit = -1;
    private int RevolutionCcks => LightweightPaulaAudio.PalCpuFrequency / (_highDensityMedia ? 5 : 10);
    private readonly int _selectMask;
    private int _bitRateDenominator = 10 * LightweightDiskSerial.TrackBits;
    private int _bitWholeCcks = LightweightPaulaAudio.PalCpuFrequency / (10 * LightweightDiskSerial.TrackBits);
    private int _bitRemainder = LightweightPaulaAudio.PalCpuFrequency % (10 * LightweightDiskSerial.TrackBits);
    private int _fraction;
    private int _parkedRevolutionCcks;
    private readonly LightweightFloppyTiming _timing;
    private uint _readyStarts;
    internal const int StandardAdfBytes = 80 * 2 * 11 * 512;
    internal const int HighDensityAdfBytes = StandardAdfBytes * 2;
    // The drive can seek past the last cylinder recorded in a standard ADF.
    private const int LastMechanicalCylinder = 83;
    // The opt-in model uses the reference's 512-line spread around the stock midpoint.
    private const int MinimumSpinUpLines = 18 * 312;
    internal const long MotorSpinUpCycles = (MinimumSpinUpLines + 256L) * LightweightClock.CpuCyclesPerLine;
    // WinUAE-compatible internal DD READY output propagation on motor-off.
    private const int MotorOffReadyHoldCycles = 30 * LightweightClock.CpuCyclesPerColorClock;
    private long _motorOffReadyUntil;
    private byte[]? _image;
    private byte[][]? _tracks;
    private int[]? _trackLengths;
    private byte[]?[]? _unstableMasks;
    private byte[]? _currentTrack, _currentUnstableMask;
    private int[]?[]? _cellDeadlines;
    private int[]? _currentDeadlines;
    private int _trackBits = LightweightDiskSerial.TrackBits;
    private uint _mediaSeed, _revolutionSeed;
    private long _revolutionStartCycle;
    private uint _revolution;
    private bool _writeProtected = true;
    private byte _controlPins = 0xFF;
    private readonly bool[] _dirtyTracks = new bool[(LastMechanicalCylinder + 1) * 2];
    private long _lastWriteCycle = long.MinValue;
    private int _writePosition, _writeTrack = -1;

    internal bool Mounted => _tracks is not null;
    internal LightweightFloppyFormat Format { get; private set; }
    internal bool CanWrite => LightweightFloppyImage.IsWritableFormat(Format);
    internal bool UsesPreservedReceiver => _trackLengths is not null;
    internal bool WriteProtected
    {
        get => Mounted && !CanWrite || _writeProtected;
        set
        {
            if (!value && Mounted && !CanWrite)
                throw new InvalidOperationException($"{Format} media is permanently read-only.");
            _writeProtected = value;
        }
    }
    internal bool IsDirty { get; private set; }
    internal ReadOnlySpan<byte> Image => _image;
    internal ReadOnlySpan<byte> Track => _currentTrack;
    internal int TrackBitLength => _trackBits;
    internal uint Revolution => _revolution;
    internal int Cylinder { get; private set; }
    internal int Head => (_controlPins & 4) == 0 ? 1 : 0;
    internal bool Selected => (_controlPins & _selectMask) == 0;
    internal bool MotorOn { get; private set; }
    internal bool DiskChanged { get; private set; } = true;
    internal long ReadyCycle { get; private set; } = long.MaxValue;
    internal long NextBitCycle { get; private set; } = long.MaxValue;
    internal int BitPosition { get; private set; }

    internal void Mount(ReadOnlySpan<byte> image)
    {
        if (image.Length != StandardAdfBytes && image.Length != HighDensityAdfBytes)
            throw new ArgumentException("ADF images must contain 880 KiB DD or 1760 KiB HD sectors.", nameof(image));
        if (image.Length == HighDensityAdfBytes && !_highDensityDrive)
            throw new ArgumentException("HD media requires an HD drive.", nameof(image));
        // Media conversion belongs at the host boundary. A seek must never
        // allocate or invoke a lazy track decoder during emulated execution.
        var ownedImage = image.ToArray();
        var media = AmigaDiskLoader.FromAdfBytes(ownedImage);
        var tracks = new byte[160][];
        for (var track = 0; track < tracks.Length; track++)
            tracks[track] = AmigaDosTrackEncoder.EncodeTrack(media, track / 2, track & 1);
        _highDensityMedia = image.Length == HighDensityAdfBytes;
        _image = ownedImage;
        _preservedBase = null;
        _tracks = tracks;
        Format = LightweightFloppyFormat.Adf;
        _trackLengths = null;
        _unstableMasks = null;
        _cellDeadlines = null;
        SelectTrack(0, preservePhase: false);
        Array.Clear(_dirtyTracks);
        IsDirty = false;
        _writeTrack = -1;
        _motorOffReadyUntil = 0;
        DiskChanged = true;
    }

    internal void MountIpf(ReadOnlySpan<byte> image)
    {
        MountIpf(LightweightIpfImage.Prepare(image));
    }

    internal void MountIpf(LightweightIpfImage image)
        => MountPreserved(image, LightweightFloppyFormat.Ipf);

    internal void MountReadOnly(ReadOnlySpan<byte> image, LightweightFloppyFormat format)
    {
        Mount(image);
        Format = format;
    }

    internal void MountPreserved(LightweightIpfImage image, LightweightFloppyFormat format)
    {
        ArgumentNullException.ThrowIfNull(image);
        var tracks = format == LightweightFloppyFormat.ExtendedAdf
            ? Array.ConvertAll(image.Tracks, track => (byte[])track.Clone())
            : image.Tracks;
        var lengths = image.Lengths;
        var masks = image.WeakMasks;
        var seed = image.Seed;
        _highDensityMedia = false;
        _revolutionSeed = _mediaSeed = seed ^ (uint)_selectMask;
        _image = null;
        _preservedBase = image;
        _tracks = tracks;
        _trackLengths = lengths;
        _unstableMasks = masks;
        _cellDeadlines = image.CellDeadlines;
        Format = format;
        SelectTrack(0, preservePhase: false);
        Array.Clear(_dirtyTracks);
        IsDirty = false;
        _writeTrack = -1;
        _motorOffReadyUntil = 0;
        DiskChanged = true;
    }

    internal void Eject()
    {
        _highDensityMedia = false;
        _image = null;
        _preservedBase = null;
        _tracks = null;
        _trackLengths = null;
        _unstableMasks = null;
        _cellDeadlines = null;
        _currentDeadlines = null;
        _currentTrack = _currentUnstableMask = null;
        Format = LightweightFloppyFormat.None;
        IsDirty = false;
        _writeTrack = -1;
        _motorOffReadyUntil = 0;
        DiskChanged = true;
    }

    internal void ResetControl(long? warmCycle = null)
    {
        if (warmCycle is { } cycle && Mounted)
        {
            if (NextBitCycle != long.MaxValue)
                _parkedRevolutionCcks = ElapsedRevolutionCcks(cycle);
        }
        else
        {
            _readyStarts = 0;
            _revolution = 0;
            _revolutionSeed = _mediaSeed;
        }

        _controlPins = 0xFF;
        _idBit = -1;
        SelectTrack(0, preservePhase: false);
        if (!warmCycle.HasValue || !Mounted)
            _parkedRevolutionCcks = GetInitialSpindlePhase();
        MotorOn = false;
        _motorOffReadyUntil = 0;
        ReadyCycle = long.MaxValue;
        NextBitCycle = long.MaxValue;
        _parkedRevolutionCcks = Math.Min(_parkedRevolutionCcks, TrackRevolutionCcks - 1);
        BitPosition = GetBitPositionAtRevolutionPhase(_parkedRevolutionCcks);
        _fraction = 0;
        _writeTrack = -1;
        // The motor turns off. The media, cylinder and disk-change latch persist.
    }

    internal void WriteControlPins(byte pins, long cycle)
    {
        var previous = _controlPins;
        var previousTrack = Cylinder * 2 + Head;
        _controlPins = pins;
        // The active-low STEP pulse moves the head on its trailing edge.
        if ((previous & (_selectMask | 1)) == 0 && (pins & 1) != 0)
        {
            if (Mounted) DiskChanged = false;
            if ((pins & 2) != 0)
                Cylinder = Math.Max(0, Cylinder - 1);
            else if (Cylinder < LastMechanicalCylinder)
                Cylinder++;
        }

        if (Selected && (previous & _selectMask) != 0)
        {
            // MOTOR is latched on selection, not on every PRB write.
            var motor = (pins & 0x80) == 0;
            // A selected motor-on/off cycle resets the serial ID. The first
            // following select presents bit 31; later selects clock the ID.
            if (motor || MotorOn) _idBit = -1;
            else _idBit = (_idBit + 1) & 31;
            if (motor != MotorOn)
            {
                if (!motor && NextBitCycle != long.MaxValue)
                    _parkedRevolutionCcks = ElapsedRevolutionCcks(cycle);
                // Keep the ready input alone; disk bit delivery stops with the motor.
                _motorOffReadyUntil = !motor && _selectMask == 8 && !_highDensityDrive &&
                    Mounted && cycle >= ReadyCycle ? cycle + MotorOffReadyHoldCycles : 0;
                MotorOn = motor;
                ReadyCycle = motor && Mounted ? cycle + GetMotorReadyDelay() : long.MaxValue;
            }
        }

        if (previousTrack != Cylinder * 2 + Head) SelectTrack(cycle, preservePhase: true);
    }

    internal byte ReadInputPins(long cycle)
    {
        if (!Selected) return 0xFF;
        var pins = 0xFF;
        if (DiskChanged) pins &= ~0x04;
        if (Mounted && WriteProtected) pins &= ~0x08;
        if (Cylinder == 0) pins &= ~0x10;
        if (Mounted && (MotorOn ? cycle >= ReadyCycle : cycle < _motorOffReadyUntil)) pins &= ~0x20;
        // A capable drive reports HD only with HD media inserted. The
        // original internal DD drive has no serial-ID circuit.
        if (!MotorOn && (_highDensityDrive || _selectMask != 8))
        {
            var id = _highDensityMedia ? 0xAAAAAAAAu : 0u;
            if ((id & (1u << (31 - (_idBit & 31)))) == 0) pins &= ~0x20;
        }
        return (byte)pins;
    }

    internal bool UpdateRotation(long cycle, bool mediaChanged)
    {
        if (mediaChanged)
        {
            // A latched MOTOR request can precede insertion. READY follows
            // the startup of the newly mounted disk.
            ReadyCycle = MotorOn && Mounted ? cycle + GetMotorReadyDelay() : long.MaxValue;
            _parkedRevolutionCcks = GetInitialSpindlePhase();
            BitPosition = GetBitPositionAtRevolutionPhase(_parkedRevolutionCcks);
            _revolution = 0;
            _revolutionSeed = _mediaSeed;
        }

        if (!Mounted || !MotorOn)
        {
            NextBitCycle = long.MaxValue;
            return false;
        }
        if (NextBitCycle != long.MaxValue && !mediaChanged) return false;

        // Motor activation resumes the nominal bit stream from the parked
        // cell. The READY pin follows its own startup deadline.
        var elapsed = Math.Min(_parkedRevolutionCcks, TrackRevolutionCcks - 1);
        var resumeCycle = (cycle + 1) & ~1L;
        _revolutionStartCycle = resumeCycle - 2L * elapsed;
        ScheduleAtRevolutionPhase(elapsed);
        return true;
    }

    private int TrackRevolutionCcks => _currentDeadlines?[^1] ?? RevolutionCcks;

    private int GetInitialSpindlePhase()
    {
        if (!Mounted) return 0;
        if (_timing.SpindlePhaseCcks is { } position) return position % TrackRevolutionCcks;
        if (_timing.Seed is not { } seed) return 0;
        var sample = Mix(seed ^ (uint)_selectMask ^ 0xA511E9B3u);
        return (int)(((ulong)sample * (uint)TrackRevolutionCcks) >> 32);
    }

    private long GetMotorReadyDelay()
    {
        if (_timing.MotorReadyDelayCycles is { } delay) return delay;
        if (_timing.Seed is not { } seed) return MotorSpinUpCycles;
        var sample = Mix(unchecked(seed + 0x9E3779B9u * _readyStarts++) ^ (uint)_selectMask ^ 0x63D83595u);
        return (MinimumSpinUpLines + (long)(sample & 0x1FF)) * LightweightClock.CpuCyclesPerLine;
    }

    private int ElapsedRevolutionCcks(long cycle)
        => (int)Math.Clamp((cycle - _revolutionStartCycle) / 2, 0, TrackRevolutionCcks - 1);

    internal bool AdvanceRotation()
    {
        var index = ++BitPosition == _trackBits;
        if (index)
        {
            BitPosition = 0;
            _revolutionStartCycle = NextBitCycle;
            _revolutionSeed = Mix(_mediaSeed ^ ++_revolution);
        }
        ScheduleFollowingBit();
        return index;
    }

    private void ScheduleFollowingBit()
    {
        if (_currentDeadlines is { } times)
        {
            NextBitCycle = _revolutionStartCycle + 2L * times[BitPosition + 1];
            return;
        }
        var ccks = _bitWholeCcks;
        _fraction += _bitRemainder;
        if (_fraction >= _bitRateDenominator)
        {
            _fraction -= _bitRateDenominator;
            ccks++;
        }
        NextBitCycle += 2 * ccks;
    }

    private void SelectTrack(long cycle, bool preservePhase)
    {
        if (_tracks is null) return;
        var track = Cylinder * 2 + Head;
        var present = track < _tracks.Length;
        _currentTrack = present ? _tracks[track] : null;
        _currentUnstableMask = present ? _unstableMasks?[track] : null;
        var previousDeadlines = _currentDeadlines;
        _currentDeadlines = present ? _cellDeadlines?[track] : null;
        var bits = present ? _trackLengths?[track] ?? (_currentTrack!.Length * 8) : LightweightDiskSerial.TrackBits;
        if (_trackBits == bits && _bitRateDenominator == (_highDensityMedia ? 5 : 10) * bits &&
            ReferenceEquals(previousDeadlines, _currentDeadlines)) return;
        _trackBits = bits;
        _bitRateDenominator = (_highDensityMedia ? 5 : 10) * bits;
        _bitWholeCcks = LightweightPaulaAudio.PalCpuFrequency / _bitRateDenominator;
        _bitRemainder = LightweightPaulaAudio.PalCpuFrequency % _bitRateDenominator;
        if (preservePhase && MotorOn && NextBitCycle != long.MaxValue)
            ScheduleAtRevolutionPhase(ElapsedRevolutionCcks(cycle));
    }

    private int GetBitPositionAtRevolutionPhase(int elapsed)
    {
        if (_currentDeadlines is { } times)
        {
            var found = Array.BinarySearch(times, elapsed);
            return found >= 0 ? found : ~found - 1;
        }
        return (int)((long)elapsed * _trackBits / RevolutionCcks);
    }

    private void ScheduleAtRevolutionPhase(int elapsed)
    {
        BitPosition = GetBitPositionAtRevolutionPhase(elapsed);
        if (_currentDeadlines is not null)
        {
            ScheduleFollowingBit();
            return;
        }
        var ordinal = (long)BitPosition + 1;
        NextBitCycle = _revolutionStartCycle + 2 * ((ordinal * RevolutionCcks + _trackBits - 1) / _trackBits);
        _fraction = (int)((_bitRateDenominator - 1L + ordinal * _bitRemainder) % _bitRateDenominator);
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal int ReadBit()
    {
        var position = BitPosition;
        var mask = 0x80 >> (position & 7);
        if (_currentUnstableMask is { } unstable && (unstable[position >> 3] & mask) != 0)
            return (int)(Mix(_revolutionSeed ^ (uint)(Cylinder * 2 + Head) * 0x9E3779B9u ^ (uint)position) & 1);
        return _currentTrack is { } data && (data[position >> 3] & mask) != 0 ? 1 : 0;
    }

    private static uint Mix(uint value)
    {
        value ^= value >> 16;
        value = unchecked(value * 0x7FEB352Du);
        value ^= value >> 15;
        value = unchecked(value * 0x846CA68Bu);
        return value ^ (value >> 16);
    }

    // Digital splice: preserve consecutive emitted cells in the encoded
    // grid. Nominal 300/150 RPM and Paula's 7-CCK write clock differ by a few
    // cells/revolution; this model does not simulate analog splice drift.
    internal void WriteBit(int bit, long cycle, bool slow)
    {
        if (!Selected || WriteProtected || _tracks is null || !MotorOn || cycle < ReadyCycle) return;
        var track = Cylinder * 2 + Head;
        if (track >= _tracks.Length) return;
        var cells = slow ? 2 : 1;
        if (_writeTrack != track || cycle - _lastWriteCycle != cells * 14)
            _writePosition = BitPosition;
        var bytes = _tracks[track];
        for (var cell = 0; cell < cells; cell++)
        {
            var mask = 1 << (7 - (_writePosition & 7));
            ref var value = ref bytes[_writePosition >> 3];
            value = (byte)((value & ~mask) | (cell == cells - 1 && bit != 0 ? mask : 0));
            if (++_writePosition == _trackBits) _writePosition = 0;
        }
        _lastWriteCycle = cycle;
        _writeTrack = track;
        _dirtyTracks[track] = IsDirty = true;
    }

    internal byte[] ExportAdf(bool allowExtended = false)
    {
        if (allowExtended && Format == LightweightFloppyFormat.ExtendedAdf)
            return ExportExtendedAdf();
        if (Mounted && Format != LightweightFloppyFormat.Adf)
            throw new InvalidOperationException($"{Format} media cannot be exported as standard ADF.");
        if (_image is null || _tracks is null) throw new InvalidOperationException("No ADF is mounted.");
        var result = (byte[])_image.Clone();
        var sectors = _highDensityMedia ? 22 : 11;
        var bytesPerTrack = sectors * 512;
        for (var track = 0; track < _tracks.Length; track++)
        {
            if (!_dirtyTracks[track]) continue;
            var decoded = AmigaDosTrackDecoder.DecodeTrackBestEffort(
                AmigaEncodedTrack.FromBytes(_tracks[track]), track / 2, track & 1,
                result.AsSpan(track * bytesPerTrack, bytesPerTrack));
            if (decoded == sectors) continue;
            if (allowExtended && !_highDensityMedia) return ExportExtendedAdf();
            throw new InvalidOperationException($"Track {track / 2}.{track & 1} contains {decoded}/{sectors} valid AmigaDOS sectors; it cannot be saved as a standard ADF.");
        }
        return result;
    }

    private byte[] ExportExtendedAdf()
    {
        const int headerBytes = 12;
        const int trackHeaderBytes = 12;
        var tracks = _tracks!;
        var dataOffset = headerBytes + tracks.Length * trackHeaderBytes;
        var fileBytes = dataOffset;
        for (var i = 0; i < tracks.Length; i++)
            fileBytes += AlignedTrackBytes(TrackBits(i));

        var result = new byte[fileBytes];
        "UAE-1ADF"u8.CopyTo(result);
        BinaryPrimitives.WriteUInt16BigEndian(result.AsSpan(10), (ushort)tracks.Length);
        for (var i = 0; i < tracks.Length; i++)
        {
            var bits = TrackBits(i);
            var bytes = AlignedTrackBytes(bits);
            var header = result.AsSpan(headerBytes + i * trackHeaderBytes, trackHeaderBytes);
            BinaryPrimitives.WriteUInt16BigEndian(header[2..], 1); // Single-revolution raw MFM.
            BinaryPrimitives.WriteInt32BigEndian(header[4..], bytes);
            BinaryPrimitives.WriteInt32BigEndian(header[8..], bits);
            tracks[i].AsSpan(0, (bits + 7) / 8).CopyTo(result.AsSpan(dataOffset));
            dataOffset += bytes;
        }
        return result;

        int TrackBits(int track) => _trackLengths?[track] ?? tracks[track].Length * 8;
        static int AlignedTrackBytes(int bits) => ((bits + 15) / 16) * 2;
    }

    internal void MarkSaved() => IsDirty = false;
}
