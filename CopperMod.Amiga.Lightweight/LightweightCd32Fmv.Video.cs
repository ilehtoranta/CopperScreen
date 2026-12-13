namespace CopperMod.Amiga.Lightweight;

// CL450 host protocol and macro-command interface. Register offsets and
// handshakes follow C-Cube CL450 User's Manual, chapters 8 and 10-14.
internal sealed partial class LightweightCd32Fmv
{
    private const int VideoCapacity = 65536;
    private const ushort Error = 1, PictureV = 2, GroupV = 4, SequenceV = 8, EndV = 16,
        EndD = 32, PictureD = 64, Underflow = 256, SequenceD = 512, Ready = 1024, ScanDone = 2048;
    // U202 on the Commodore module. The CL450 microapplication selects GCLK
    // and a fixed divisor of 444 (CL450 §§8.3.4, 13.3.1). PTS still uses 90 kHz.
    private const uint Gclk = 40_000_000;
    private const ushort TimerControl = 0x1000 | 444 << 3;
    private const long PtsMask = (1L << 33) - 1;
    private readonly ushort[] _cl = new ushort[256], _hmem = new ushort[16], _vid = new ushort[32],
        _imem = new ushort[512 * 2], _tmem = new ushort[128];
    private bool _imemLow;
    private readonly ushort[] _window = new ushort[4], _border = new ushort[4];
    private ushort _interruptMask, _pending, _threshold, _videoFormat, _colorMode;
    private bool _blank, _scrInitialized;
    private enum Playback : byte { Stopped, Playing, Paused, Single, Slow, Scan, Still }
    private Playback _play;
    private long _nextVideo = long.MaxValue, _scr, _scrCycle;
    private int _slow, _slowFields;

    private void ResetVideo(long cycle)
    {
        Array.Clear(_cl);
        Array.Clear(_vid);
        Array.Clear(_imem);
        Array.Clear(_tmem);
        _imemLow = false;
        _cl[0x9C] = 0xF;
        // The power-up threshold is unspecified (table 10-6). Start
        // with CFLEVEL high, as for the cartridge's idle status.
        _cl[0x84] = 4;
        ResetPlayer(cycle, initialize: true);
        _cl[0x80] = 0;
    }

    private void ResetPlayer(long cycle, bool initialize = false)
    {
        // CL450 table 10-1. Reset() clears the mailboxes and FIFO, but
        // does not restart the SCR or overwrite indirect video registers.
        Array.Clear(_hmem);
        _cl[0x56] = 0;
        _cl[0x80] = (ushort)((_cl[0x80] & 0x20) | 2);
        _cl[0x90] = 0x81;
        _scr = initialize ? 0 : Scr(cycle);
        _scrCycle = cycle;
        if (initialize)
        {
            _cl[0x96] = TimerControl;
            _cl[0x94] = 0;
            _scrInitialized = false;
            Array.Clear(_window);
            Array.Clear(_border);
            _blank = false;
            _videoFormat = 4;
            _colorMode = 1;
        }
        _nextVideo = long.MaxValue;
        _play = _playSetup = Playback.Stopped;
        _commandRead = _commandWrite = 0;
        _waitingForPicture = false;
        _ram.AsSpan(0x20, 0x20).Clear();
        _width = _height = 0;
        if (initialize) LatchDisplay(newSequence: true);
        else
        {
            _displayDirty = false;
            _layoutFormat = 0;
        }
        _slow = 1;
        _threshold = 4096;
        _interruptMask = _pending = 0;
        FlushVideo();
        _screen = _lowerScreen = [];
    }

    private void StartMicroapplication(long cycle)
    {
        ResetPlayer(cycle, initialize: true);
        _vid[0] = 0xA8C6;
        _vid[1] = 0x4967;
        Dram(0xA0, 0x0200);
        Dram(0xA1, 2);
        Dram(0xA2, _cl[0x22]);
    }

    private static long Timestamp(ushort high, ushort middle, ushort low)
        => ((long)(high & 7) << 30) | ((long)(middle & 0x7FFF) << 15) | (uint)(low & 0x7FFF);
    private long Scr(long cycle)
    {
        int divisor = (_cl[0x96] >> 3) & 511;
        if (cycle <= _scrCycle || divisor == 0 || (_cl[0x96] & 0x1000) == 0 ||
            ((_cl[0x20] & 1) != 0 && _play is not (Playback.Playing or Playback.Slow))) return _scr;
        ulong period = (ulong)divisor * (uint)_clock;
        // Bound the products even for a long-running session with no host update.
        ulong elapsed = (ulong)(cycle - _scrCycle);
        ulong ticks = elapsed / period * Gclk + elapsed % period * Gclk / period;
        return (_scr + (long)ticks) & PtsMask;
    }

    private void LoadScr(long cycle, long value)
    {
        _scrInitialized = true;
        _scr = value;
        _scrCycle = cycle;
    }

    private ushort ReadVideo(int reg, bool strobe, long cycle)
    {
        switch (reg)
        {
            case 0x42: // CPU_imem and HOST_intvecw are write-only
            case 0x98: return 0;
            case 0x46:
                var result = _tmem[_cl[0x38]];
                if (strobe) _cl[0x38] = (ushort)((_cl[0x38] + 1) & 127);
                return result;
            case 0x02: return _cmemCount == 0 ? (ushort)0 : _cmem[_cmemRead];
            case 0x82: return (ushort)(_cmemCount << 8 | CmemWrite << 4 | _cmemRead);
            case 0x84: return (ushort)(CmemEmpty | _cl[reg]);
            case 0x8C: return _hmem[_cl[0x88]];
            case 0x92:
                long stamp = Scr(cycle);
                if (strobe)
                {
                    _cl[0x94] = (ushort)((stamp >> 15) & 0x7FFF);
                    _cl[0x96] = (ushort)((_cl[0x96] & 0x1FF8) | (int)(stamp >> 30));
                }
                return (ushort)(stamp & 0x7FFF);
            case 0xEE: return _vid[_cl[0xEC] >> 1];
            default: return _cl[reg];
        }
    }

    private void WriteVideo(int reg, ushort value, long cycle)
    {
        if (reg != 0x80 && (_cl[0x80] & 0x40) != 0) return; // Rst held
        switch (reg)
        {
            case 0x20:
                if ((value & 1) != 0 && (_cl[reg] & 1) == 0) StartMicroapplication(cycle);
                if ((value & 1) == 0 && _cl[reg] != 0)
                {
                    _scr = Scr(cycle);
                    _scrCycle = cycle;
                }
                _cl[reg] = (ushort)(value & 1);
                if (_cl[reg] == 0) _nextVideo = long.MaxValue;
                break;
            case 0x22: _cl[reg] = (ushort)(value & 0x3FF); break;
            case 0x26: _cl[reg] = (ushort)(value & 0x12); break;
            case 0x38: _cl[reg] = (ushort)(value & 127); break;
            case 0x3E:
                _cl[reg] = (ushort)(value & 0x3FE);
                _imemLow = false;
                break;
            case 0x42:
                // CPU_iaddr[9:1] addresses whole 32-bit instructions.
                _imem[_cl[0x3E] + (_imemLow ? 1 : 0)] = value;
                if (_imemLow) _cl[0x3E] = (ushort)((_cl[0x3E] + 2) & 0x3FE);
                _imemLow = !_imemLow;
                break;
            case 0x46:
                _tmem[_cl[0x38]] = value;
                _cl[0x38] = (ushort)((_cl[0x38] + 1) & 127);
                break;
            case 0x54: _cl[reg] = (ushort)(value & 2); break;
            case 0x56:
                _cl[reg] = (ushort)(value & 1);
                if ((_cl[reg] & _cl[0x20]) != 0)
                {
                    Command(cycle);
                    _cl[reg] = 0;
                }
                break;
            case 0x80:
                if ((value & 0x40) != 0 && (_cl[reg] & 0x40) == 0) ResetVideo(cycle);
                _cl[reg] = (ushort)(value & 0x63);
                if ((value & 0x41) != 0) ClearCmem();
                else DrainCmem(cycle);
                break;
            case 0x02:
            case 0x82: break;
            case 0x84: _cl[reg] = (ushort)(value & 31); break;
            case 0x90: _cl[reg] = (ushort)((value & 0xC080) | 1); break;
            case 0x88: _cl[reg] = (ushort)(value & 15); break;
            case 0x8C:
                _hmem[_cl[0x88]] = value;
                _cl[0x88] = (ushort)((_cl[0x88] + 1) & 15);
                break;
            case 0x96:
                if ((_cl[0x20] & 1) == 0)
                {
                    _scr = Scr(cycle);
                    _scrCycle = cycle;
                    _cl[reg] = (ushort)(value & 0x1FFF);
                }
                break;
            case 0x94:
                if ((_cl[0x20] & 1) == 0) _cl[reg] = (ushort)(value & 0x7FFF);
                break;
            case 0x92:
                if ((_cl[0x20] & 1) == 0) LoadScr(cycle, Timestamp(_cl[0x96], _cl[0x94], value));
                break;
            case 0x98: _cl[0x9C] = (ushort)(value & 0x7FF); break;
            case 0x9C: break;
            case 0xAC: _cl[reg] = (ushort)(value & 0xFFF); break;
            case 0xEC: _cl[reg] = (ushort)(value & 0x3E); break;
            case 0xEE:
                int id = _cl[0xEC] >> 1;
                _vid[id] = id switch
                {
                    7 => (ushort)(value & 1),
                    8 => (ushort)((value & 0x7F0) | 15),
                    9 => (ushort)(value & 1023),
                    10 or 12 => (byte)value,
                    _ => value
                };
                break;
            default: _cl[reg] = value; break;
        }
    }

    private void Post(ushort flags, long cycle)
    {
        _pending |= (ushort)(flags & _interruptMask);
        if (_pending == 0 || _hmem[10] != 0) return;
        _hmem[10] = _pending;
        _pending = 0;
        _cl[0x90] &= 0xFF7F;
        Observe(cycle, "IRQ", 10, _hmem[10], BufferedVideo);
    }

    private void ExecuteCommand(Span<ushort> a, long cycle)
    {
        switch (a[0])
        {
            case 0x8000: ResetPlayer(cycle); break;
            case 0x8001: UpdateFullness(); break;
            case 0x8102:
                FlushVideo();
                _resumeFilter = a[1] & 3;
                if ((a[1] & 4) != 0) DefaultSequence();
                if (_playSetup == Playback.Stopped)
                {
                    _waitingForPicture = false;
                    RunCommands(cycle);
                }
                break;
            case 0x8312:
                if ((a[1] & 0x8000) == 0)
                {
                    LoadScr(cycle, Timestamp(a[1], a[2], a[3]));
                }
                else
                {
                    long stamp = Scr(cycle);
                    a[1] = (ushort)(0x8000 | (stamp >> 30));
                    a[2] = (ushort)((stamp >> 15) & 0x7FFF);
                    a[3] = (ushort)(stamp & 0x7FFF);
                }
                break;
            case 0x0103: _threshold = a[1]; break;
            case 0x0104: _interruptMask = (ushort)(a[1] & 0x0F7F); break;
            case 0x0105:
                if (a[1] is 3 or 4) _videoFormat = a[1];
                else Post(Error, cycle);
                break;
            case 0x0406:
                for (int i = 0; i < 4; i++) _window[i] = (ushort)(a[i + 1] & 0x7FFF);
                _layoutFormat = _videoFormat;
                _displayDirty = true;
                break;
            case 0x0407:
                _border[0] = (ushort)(a[1] & 0x03FF);
                _border[1] = (ushort)(a[2] & 0x7FFF);
                _border[2] = (byte)a[3];
                _border[3] = a[4];
                _layoutFormat = _videoFormat;
                _displayDirty = true;
                break;
            case 0x0109:
                if (a[1] is < 2 or > 8) { Post(Error, cycle); break; }
                _slow = a[1];
                SetPlay(Playback.Slow, cycle);
                break;
            case 0x000A: SetPlay(Playback.Scan, cycle); break;
            case 0x000B: SetPlay(Playback.Single, cycle); break;
            case 0x000C: SetPlay(Playback.Still, cycle); break;
            case 0x000D: SetPlay(Playback.Playing, cycle); break;
            case 0x000E: SetPlay(Playback.Paused, cycle); break;
            case 0x030F: _blank = (a[1] & 1) != 0; _displayDirty = true; break;
            case 0x0111: _colorMode = (ushort)(a[1] & 1); _displayDirty = true; break;
            default: Post(Error, cycle); break;
        }
    }

    private void SetPlay(Playback play, long cycle)
    {
        if (_play == Playback.Stopped)
        {
            // §11.2.2. The initial reference always decodes in PLAY,
            // even when the host's first request is PAUSE or SCAN.
            _playSetup = play;
            play = Playback.Playing;
            DefaultSequence();
        }
        _waitingForPicture = play != Playback.Paused;
        if (play != _play)
        {
            _scr = Scr(cycle);
            _scrCycle = cycle;
            _pictureDue = cycle;
            _slowFields = 0;
            if (play is Playback.Scan or Playback.Still) _heldPicture = null;
            if (_play == Playback.Still) _stillUpper = [];
            _play = play;
        }
        _nextVideo = play == Playback.Paused ? long.MaxValue : cycle + 8 * 454;
    }

    private void UpdateFullness() => _hmem[11] = (ushort)Math.Min(VideoBytes, ushort.MaxValue);

    private void VideoStep(long cycle)
    {
        _nextVideo = cycle + 8 * 454;
        if (cycle >= _pictureDue)
        {
            if (_heldPicture == null && !_drained) _waitingForPicture = true;
            if (_cmemCount != 0 && (ReceivedBytes >= _packetOffset || InputStalled(cycle)))
                DrainCmem(cycle, endOfTransfer: true);
            DecodePicture(cycle);
            if (_cmemCount != 0) DrainCmem(cycle);
            if (!_waitingForPicture) RunCommands(cycle);
        }
        UpdateFullness();
        // CL450 manual §§11.6, 12.3. RDY is a level, interlocked with
        // NewPacket until the last three words of the announced transfers.
        // UND is independent of NewPacket and of the free-space threshold.
        ushort flags = 0;
        if (_packetOffset != 0 && ReceivedBytes >= _packetOffset - 6 && VideoCapacity - BufferedVideo >= _threshold)
            flags |= Ready;
        if (cycle >= _pictureDue && (_videoIn == 0 || _drained ||
            (_needsBytes && _loaded == _videoIn))) flags |= Underflow;
        Post(flags, cycle);
    }

    private void TransferVideo(LightweightStatePort p)
    {
        p.Block(_cl); p.Block(_hmem); p.Block(_vid); p.Block(_imem); p.Block(_tmem);
        _imemLow = p.Value(_imemLow);
        TransferCmem(p);
        p.Block(_window); p.Block(_border);
        TransferDisplay(p);
        _interruptMask = p.Value(_interruptMask);
        _pending = p.Value(_pending);
        _threshold = p.Value(_threshold);
        _videoFormat = p.Value(_videoFormat);
        _colorMode = p.Value(_colorMode);
        _blank = p.Value(_blank);
        _play = p.Value(_play);
        _nextVideo = p.Value(_nextVideo);
        _scr = p.Value(_scr);
        _scrInitialized = p.Value(_scrInitialized);
        LightweightStatePort.Check(_scr is >= 0 and <= PtsMask);
        _scrCycle = p.Value(_scrCycle);
        _slow = p.Count(_slow, 8);
        _slowFields = p.Count(_slowFields, 16);
        LightweightStatePort.Check(_slow > 0 && (_slowFields == 0 || _play == Playback.Slow));
        LightweightStatePort.Check(_cl[0x88] < 16 && (_cl[0xEC] & ~0x3E) == 0 && (_cl[0x3E] & ~0x3FE) == 0 &&
            _cl[0x38] < _tmem.Length && Enum.IsDefined(_play));
        TransferBitstream(p);
    }
}
