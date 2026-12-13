namespace CopperMod.Amiga.Lightweight;

/// <summary>A stopped-owner view. Reading it never pops a response byte or acknowledges an IRQ.</summary>
public sealed record LightweightCd32View(uint Requests, uint Mask, uint Control, uint Data, uint Rings,
    byte Tx, byte TxEnd, byte Rx, byte RxEnd, int Received, int Reply, byte Command, byte Response, int Lba,
    ushort Blocks, int Slot, int Position, int AudioLba, bool Audio, bool Paused, LightweightFmvView? Fmv)
{
    public int Tracks { get; init; }
    public int Sectors { get; init; }
    public int SectorRate { get; init; }
    public bool Led { get; init; }
    public bool MediaChange { get; init; }
    public long NextDriveCycle { get; init; }
    public LightweightCd32PadView Pad0 { get; init; }
    public LightweightCd32PadView Pad1 { get; init; }
    public LightweightCd32EepromView Eeprom { get; init; }

    public override string ToString() =>
        $"Akiko IRQ {Requests:X8}/{Mask:X8} flags {Control:X8} data {Data:X6} rings {Rings:X6} " +
        $"TX {Tx:X2}/{TxEnd:X2} RX {Rx:X2}/{RxEnd:X2} cmd {Command:X2}+{Received} reply {Response:X2}+{Reply} " +
        $"LBA {Lba} PBX {Blocks:X4} slot {Slot}+{Position} CDDA {(Audio ? Paused ? "pause" : "play" : "idle")} {AudioLba}" +
        (Fmv is null ? "" : $"  {Fmv}");
}

public readonly record struct LightweightCd32PadView(LightweightCd32Buttons? Buttons, bool Serial, byte Latched,
    int Bit, bool ClockHigh);

public readonly record struct LightweightCd32EepromView(string Phase, int Address, int PendingBytes,
    long ReadyCycle, byte Pins, byte Direction);

public sealed record LightweightFmvView(uint Address, ushort Control, string State, long Scr, int Picture,
    int Bytes, int Channels, ushort Irq)
{
    public bool Running { get; init; }
    public bool Ntsc { get; init; }
    public bool Blanked { get; init; }
    public int Width { get; init; }
    public int Height { get; init; }
    public long NextPts { get; init; }
    public int FifoWords { get; init; }
    public int FifoCapacity { get; init; }
    public int Commands { get; init; }
    public int CommandSlots { get; init; }
    public ushort Mask { get; init; }
    public ushort Pending { get; init; }
    public bool VideoIrq { get; init; }
    public bool AudioIrq { get; init; }
    public ushort AudioStatus1 { get; init; }
    public ushort AudioStatus2 { get; init; }
    public int AudioRate { get; init; }
    public int AudioCapacity { get; init; }
    public int SamplesPerFrame { get; init; }

    public override string ToString() => $"FMV {Address:X6} control {Control:X4} {State} clock {Scr} " +
        $"picture {Picture} video bytes {Bytes} audio frames {Channels} IRQ {Irq:X4}";
}

public sealed partial class LightweightA500Machine
{
    public LightweightCd32View? InspectCd32()
    {
        ThrowIfDisposed();
        return _akiko?.Cd.Inspect(_fmv?.Inspect(Cycle), _akiko.Eeprom.Inspect(),
            _cd32Pads!.Inspect(0), _cd32Pads.Inspect(1));
    }
}

internal sealed partial class LightweightCd32Pads
{
    internal LightweightCd32PadView Inspect(int port)
    {
        ref readonly var pad = ref _ports[port];
        return new(pad.Buttons, pad.Serial, pad.Latched, pad.Bit, pad.ClockHigh);
    }
}

internal sealed partial class LightweightCd32Eeprom
{
    internal LightweightCd32EepromView Inspect() => new(_phase.ToString(), _address,
        System.Numerics.BitOperations.PopCount((uint)_pendingBytes), NextCycle, ReadPins(), ReadDirection());
}

internal sealed partial class LightweightAkikoCd
{
    internal LightweightCd32View Inspect(LightweightFmvView? fmv, LightweightCd32EepromView eeprom,
        LightweightCd32PadView pad0, LightweightCd32PadView pad1) => new(_requests, _mask, _control,
        _dataBase, _ringsBase, _tx, _txEnd, _rx, _rxEnd, _received, _responseLength - _responseIndex,
        _command[0], _response[0], _lba, _blocks, _dataSlot, _dataOffset, _audioLba, _playing, _paused, fmv)
    {
        Tracks = _image is null ? 0 : _image.Tracks.Length,
        Sectors = _image?.SectorCount ?? 0, SectorRate = _sectorCycle == Never ? 0 : _sectorRate,
        Led = _led, MediaChange = _mediaChange, NextDriveCycle = NextCycle,
        Pad0 = pad0, Pad1 = pad1, Eeprom = eeprom
    };
}

internal sealed partial class LightweightCd32Fmv
{
    internal LightweightFmvView Inspect(long cycle) => new(ConfiguredBase, _control, _play.ToString(), Scr(cycle),
        _pictures, VideoBytes, _audio[18], _hmem[10])
    {
        Running = (_cl[0x20] & 1) != 0, Ntsc = _activeFormat == 4, Blanked = _activeBlank,
        Width = _width, Height = _height, NextPts = _nextPts, FifoWords = _cmemCount, FifoCapacity = _cmem.Length,
        Commands = (int)(_commandWrite - Math.Min(_commandRead, _packetRead)), CommandSlots = CommandCapacity,
        Mask = _interruptMask, Pending = _pending, VideoIrq = VideoIrq, AudioIrq = _audioIrq,
        AudioStatus1 = ReadAudio(4, strobe: false), AudioStatus2 = ReadAudio(5, strobe: false),
        AudioRate = _activeRate, AudioCapacity = AudioSlots, SamplesPerFrame = AudioSamples
    };
}
