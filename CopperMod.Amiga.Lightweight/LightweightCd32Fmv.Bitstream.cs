using PLMpegSharp;
using PLMpegSharp.Container;

namespace CopperMod.Amiga.Lightweight;

internal sealed partial class LightweightCd32Fmv
{
    // Bitstream resides in the cartridge DRAM. Keep absolute stream positions
    // across ring wraps so packet PTS stays associated with decode-order input.
    private long _videoIn, _videoOut, _loaded, _packetOffset, _pictureDue, _lastWord;
    private DataBuffer? _bits;
    private VideoDecoder? _decoder;
    private Frame? _heldPicture;
    private long _nextPts = -1, _ptsRemainder;
    private int _width, _height, _pictures;
    private int[] _screen = [], _pendingScreen = [];
    private int _pendingWidth, _pendingHeight;
    private int[] _stillUpper = [], _pendingLower = [], _lowerScreen = [];
    private int _stillWidth;
    private bool _end, _drained, _present, _starved;
    private int _resumeFilter;
    private uint _prefix;
    private long _presentationRemainder;
    private int BufferedVideo => (int)(_videoIn - _videoOut);

    private void FlushVideo()
    {
        ClearCmem();
        _videoIn = _videoOut = _loaded = _packetOffset = _pictureDue = _lastWord = 0;
        _packetRead = _commandWrite;
        _packetStart = 0;
        _bits = null;
        _decoder = null;
        _heldPicture = null;
        _stillUpper = _pendingLower = [];
        _nextPts = -1;
        _ptsRemainder = 0;
        _end = _drained = _present = _needsBytes = _starved = false;
        _resumeFilter = 0;
        _displayFlags = 0;
        _prefix = uint.MaxValue;
        _pictures = _slowFields = 0;
        _presentationRemainder = 0;
        UpdateFullness();
    }

    private void LoadSequence()
    {
        _bits ??= DataBuffer.CreateWithCapacity(VideoCapacity + 16, _loaded);
        _decoder ??= new(_bits) { TakeTimestamp = TakeTimestamp, Cartridge = this, ResumeFilter = _resumeFilter };
        // A single packet can contain the final reference of one sequence
        // and a new header with a different size or quantizer. Stop exactly
        // after 00 00 01 B7, even if it straddles the DRAM wrap or a word.
        while (!_end && _loaded < _videoIn)
        {
            int index = (int)(_loaded & 0xFFFF);
            int bytes = (int)Math.Min(VideoCapacity - index, _videoIn - _loaded);
            var input = _ram.AsSpan(0x10000 + index, bytes);
            for (int i = 0; i < bytes; i++)
            {
                _prefix = (_prefix << 8) | input[i];
                if (_prefix != 0x1B7) continue;
                bytes = i + 1;
                _end = true;
                break;
            }
            _bits.Write(input[..bytes]);
            _loaded += bytes;
        }
    }

    private bool InputStalled(long cycle) => cycle - _lastWord > _clock / 5;

    private void DecodePicture(long cycle)
    {
        if (_drained || _starved || _videoIn == 0) return;
        if (_heldPicture is { } held)
        {
            SchedulePicture(held, cycle);
            CompleteSequence(cycle);
            return;
        }
        if (HeadersLocked) return;
        if (_decoder == null && _loaded == _videoIn)
        {
            _drained = true;
            _waitingForPicture = false;
            return;
        }
        bool stalled = InputStalled(cycle);
        if (_loaded == _videoIn && !stalled && _needsBytes) return;
        LoadSequence();
        bool drain = _end || stalled;
        if (_pictures == 0 && (_audio[1] & 1) != 0 && _nextAudio == long.MaxValue &&
            _play == Playback.Playing && cycle - _scrCycle < _clock / 4 && !drain) return;
        if (_end) _bits!.SignalEnd();

        Frame? picture;
        try
        {
            bool releaseLast = stalled && !_end && _videoIn >= _packetOffset;
            if (_playSetup != Playback.Stopped)
            {
                _decoder!.Decode(setup: true, stalled: releaseLast);
                if (_decoder.SequenceDecoded) Post(SequenceD, cycle);
                if (_decoder.PictureDecoded)
                {
                    Post(PictureD, cycle);
                    var requested = _playSetup;
                    _playSetup = Playback.Stopped;
                    SetPlay(requested, cycle);
                    if (requested == Playback.Paused)
                    {
                        _videoOut = _loaded - (long)_bits!.Remaining;
                        _needsBytes = false;
                        return;
                    }
                }
            }
            picture = null;
            if (_playSetup == Playback.Stopped)
            {
                picture = _decoder!.Decode(_play is Playback.Scan or Playback.Still, releaseLast);
                if (_decoder.SequenceDecoded) Post(SequenceD, cycle);
                if (_decoder.PictureDecoded) Post(PictureD, cycle);
                if (_decoder.PictureDecoded || picture != null) _waitingForPicture = false;
            }
        }
        catch (InvalidDataException)
        {
            // §13.2. A data error, like a flush, cancels the last supplied
            // PTS even if its reference has not been presented yet.
            _decoder!.ClearReferenceTimestamp();
            _nextPts = -1;
            _ptsRemainder = 0;
            // §15.2.1–2. Resume at the next usable start code, including
            // when it is still in this same packet and sequence.
            Observe(cycle, "BAD", 0, (uint)_pictures, BufferedVideo);
            _videoOut = _loaded - (long)_bits!.Remaining;
            _needsBytes = false;
            if (_playSetup == Playback.Stopped) _waitingForPicture = false;
            Post(Error, cycle);
            return;
        }
        catch (Exception ex) when (ex is IndexOutOfRangeException or ArgumentOutOfRangeException or KeyNotFoundException)
        {
            Observe(cycle, "BAD", 0, (uint)_pictures, BufferedVideo);
            _nextPts = -1;
            _ptsRemainder = 0;
            // LoadSequence stops after B7. Discard only the damaged access
            // units, leaving later sequences and their packet times in DRAM.
            DiscardSequence();
            Post(Error, cycle);
            return;
        }
        _videoOut = _loaded - (long)_bits!.Remaining;
        _needsBytes = picture is null;
        if (picture is null)
        {
            if (_end)
            {
                // An unfinished header is an error. Reaching B7 while
                // scanning for a successor to a rejected picture is not
                // another error for that same picture.
                if (!_decoder!.BetweenPictures && _resumeFilter is not (1 or 2)) Post(Error, cycle);
                FinishSequence(cycle, display: false);
            }
            else if (stalled && BufferedVideo <= VideoCapacity - 16)
            {
                // Short of input. The next data word resumes this same stream.
                // Neither a timeout nor a packet boundary is an MPEG end code.
                _starved = true;
                if (_decoder!.BetweenPictures && _videoIn >= _packetOffset)
                    Observe(cycle, "DRAIN", 0, (uint)_pictures, _videoIn);
                else Observe(cycle, "STARVE", 0, (uint)_videoIn, _packetOffset);
            }
            else if (BufferedVideo > VideoCapacity - 16)
            {
                FlushVideo();
                Post(Error, cycle);
            }
            return;
        }

        SchedulePicture(picture, cycle);
        CompleteSequence(cycle);
    }

    private void CompleteSequence(long cycle)
    {
        if (_end && _heldPicture == null && _decoder!.Drained)
            FinishSequence(cycle, display: _present);
    }

    private void FinishSequence(long cycle, bool display)
    {
        // END-D is a decoder event. END-V travels with the final picture to
        // the next VSYNC. Later sequences remain queued in cartridge RAM.
        Observe(cycle, "END", 0, (uint)_pictures, _loaded);
        DefaultSequence();
        _resumeFilter = 0;
        Post(EndD, cycle);
        if (display) _displayFlags |= EndV;
        DiscardSequence();
    }

    private void DiscardSequence()
    {
        _bits = null;
        _decoder = null;
        _videoOut = _loaded;
        _end = _needsBytes = false;
        if (_playSetup == Playback.Stopped) _waitingForPicture = false;
        _prefix = uint.MaxValue;
    }

    private void SchedulePicture(Frame picture, long cycle)
    {
        _heldPicture = null;
        int fps1001 = (int)Math.Round(_decoder!.Framerate * 1001);
        long pts = picture.PresentationTimestamp >= 0 ? picture.PresentationTimestamp : _nextPts;
        // CL450 manual §13.2–3. The clock is sampled in presentation order,
        // so no extra reference-frame decode offset is needed here. Compute
        // the signed distance on the 33-bit clock, including across wrap.
        long delta = _scrInitialized && _play == Playback.Playing && pts >= 0
            ? ((pts - Scr(cycle) + (1L << 32)) & PtsMask) - (1L << 32) : 0;
        if (delta <= 3000 && pts >= 0)
        {
            long ticks = 90000L * 1001 + (picture.PresentationTimestamp >= 0 ? 0 : _ptsRemainder);
            _ptsRemainder = ticks % fps1001;
            _nextPts = (pts + ticks / fps1001) & PtsMask;
        }
        if (delta < -3000 && picture.Coding == VideoPictureType.B)
        {
            // B-pictures are never prediction references. Advance immediately.
            Observe(cycle, "DROP", (uint)picture.Coding, (uint)_pictures, delta);
            return;
        }

        if (_play == Playback.Slow)
        {
            // CL450 table 11-9. Slow motion always counts VSYNC edges,
            // independent of source timestamps and frame rate conversion.
            _slowFields = _slow * 2;
            _pictureDue = long.MaxValue;
        }
        else
        {
            long period = (long)_clock * 1001 + _presentationRemainder;
            // CL450 §15.1 table 15-1. Cadence conversion treats 24 and
            // 25 Hz as the same source group. A/V synchronization above still
            // uses the actual coded rate, independently of field repetition.
            int cadence = (_videoFormat, fps1001) switch
            {
                (3, 24000 or 24024) => 25025,
                (4, 25025) => 24000,
                _ => fps1001
            };
            _presentationRemainder = period % cadence;
            long duration = period / cadence;
            _pictureDue = (_pictureDue == 0 || _pictureDue < cycle - duration ? cycle : _pictureDue) + duration;
        }
        if (delta > 3000)
        {
            _heldPicture = picture;
            Observe(cycle, "HOLD", (uint)picture.Coding, (uint)_pictures, delta);
            return;
        }

        _pictures++;
        Observe(cycle, "PIC", (uint)picture.Coding, (uint)_pictures, pts);
        if (_stillUpper.Length == 0) _displayFlags = PictureV;
        if (picture.BeginsGroup) _displayFlags |= GroupV;
        if (picture.BeginsSequence) _displayFlags |= SequenceV;
        // A high-resolution still is two independent I-pictures. Keep the
        // previous display intact until both fields are ready (§11, fig. 11-5).
        if (_play == Playback.Still && _stillUpper.Length == 0)
        {
            ConvertPicture(picture, ref _stillUpper);
            _stillWidth = picture.Width;
            _waitingForPicture = true;
            _pictureDue = cycle;
            return;
        }
        bool still = _play == Playback.Still;
        if (still)
        {
            if (picture.Width != _stillWidth || picture.Width * picture.Height != _stillUpper.Length)
            {
                SetPlay(Playback.Paused, cycle);
                Post(Error, cycle);
                return;
            }
            _pendingScreen = _stillUpper;
            _stillUpper = [];
            ConvertPicture(picture, ref _pendingLower);
            _scr = 0;
            _scrCycle = cycle;
            _scrInitialized = false;
        }
        else
        {
            ConvertPicture(picture, ref _pendingScreen);
            _pendingLower = [];
        }
        _pendingWidth = picture.Width;
        _pendingHeight = picture.Height;
        _present = true;
        if (_play is Playback.Scan or Playback.Single or Playback.Still)
        {
            if (_play == Playback.Scan) Post(ScanDone, cycle);
            SetPlay(Playback.Paused, cycle);
        }
    }

    private bool _needsBytes;
    private ushort _displayFlags;

    private void TransferBitstream(LightweightStatePort p)
    {
        _videoIn = p.Value(_videoIn);
        _videoOut = p.Value(_videoOut);
        _loaded = p.Value(_loaded);
        _packetOffset = p.Value(_packetOffset);
        _pictureDue = p.Value(_pictureDue);
        _lastWord = p.Value(_lastWord);
        _width = p.Count(_width, 768);
        _height = p.Count(_height, 576);
        _pictures = p.Value(_pictures);
        _presentationRemainder = p.Value(_presentationRemainder);
        _nextPts = p.Value(_nextPts);
        _ptsRemainder = p.Value(_ptsRemainder);
        LightweightStatePort.Check(_nextPts is >= -1 and <= PtsMask && _ptsRemainder is >= 0 and <= 120120);
        _end = p.Value(_end);
        _drained = p.Value(_drained);
        _starved = p.Value(_starved);
        _resumeFilter = p.Count(_resumeFilter, 3);
        _present = p.Value(_present);
        _prefix = p.Value(_prefix);
        _needsBytes = p.Value(_needsBytes);
        _displayFlags = p.Value(_displayFlags);
        _screen = p.Buffer(_screen, 768 * 576);
        _lowerScreen = p.Buffer(_lowerScreen, 768 * 576);
        LightweightStatePort.Check(_lowerScreen.Length == 0 || _lowerScreen.Length == _screen.Length);
        _stillUpper = p.Buffer(_stillUpper, 768 * 576);
        if (_stillUpper.Length > 0)
        {
            _stillWidth = p.Count(_stillWidth, 768);
            LightweightStatePort.Check(_play == Playback.Still && _stillWidth > 0 &&
                _stillUpper.Length % _stillWidth == 0 && _stillUpper.Length / _stillWidth <= 576);
        }
        if (_present)
        {
            _pendingWidth = p.Count(_pendingWidth, 768);
            _pendingHeight = p.Count(_pendingHeight, 576);
            _pendingScreen = p.Buffer(_pendingScreen, 768 * 576);
            _pendingLower = p.Buffer(_pendingLower, 768 * 576);
            LightweightStatePort.Check(_pendingScreen.Length == _pendingWidth * _pendingHeight &&
                (_pendingLower.Length == 0 || _pendingLower.Length == _pendingScreen.Length));
        }
        LightweightStatePort.Check(_screen.Length == _width * _height && _videoIn >= _loaded &&
            _loaded >= _videoOut && _videoOut >= 0 && _videoIn - _videoOut <= VideoCapacity && (_videoIn & 1) == 0);
        TransferCommands(p);
        if (p.Value(_decoder is not null))
        {
            _bits ??= DataBuffer.CreateWithCapacity(VideoCapacity + 16);
            _decoder ??= new(_bits) { TakeTimestamp = TakeTimestamp, Cartridge = this, ResumeFilter = _resumeFilter };
            _decoder.Transfer(p, ref _heldPicture);
        }
    }
}
