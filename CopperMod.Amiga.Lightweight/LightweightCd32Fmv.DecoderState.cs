using CopperMod.Amiga.Lightweight;
using PLMpegSharp.Container;

namespace PLMpegSharp;

// Save at completed decode operations. The next MP2 frame starts with its
// own header and allocation table. Its polyphase history crosses the boundary.
internal partial class AudioDecoder
{
    internal void Transfer(LightweightStatePort p)
    {
        p.Block(_v[0]);
        p.Block(_v[1]);
        _vPos = p.Count(_vPos, 1023);
        _samplesDecoded = p.Value(_samplesDecoded);
        _time = p.Value(_time);
    }
}

internal partial class DataBuffer
{
    internal void Transfer(LightweightStatePort p)
    {
        int length = p.Count((int)Length, _bytes.Length);
        Length = (nuint)length;
        p.Transfer(_bytes.AsSpan(0, length));
        BitIndex = (nuint)p.Count((int)BitIndex, length * 8);
        _totalSize = (nuint)p.Count((int)_totalSize, length);
        BytesRemoved = p.Value(BytesRemoved);
        HasEnded = p.Value(HasEnded);
    }
}

internal partial class VideoDecoder
{
    internal void Transfer(LightweightStatePort p, ref Frame? held)
    {
        _buffer.Transfer(p);
        _filter = p.Count(_filter, 3);
        _firstInGroup = p.Value(_firstInGroup);
        _firstInSequence = p.Value(_firstInSequence);
        _hasSequenceHeader = p.Value(_hasSequenceHeader);
        _startCode = p.Value(_startCode);
        if (!_hasSequenceHeader) return;
        _width = p.Count(_width, 768);
        _height = p.Count(_height, 576);
        _framerate = p.Value(_framerate);
        LightweightStatePort.Check(_width > 0 && _height > 0 && _framerate is >= 1 and <= 120);
        _time = p.Value(_time);
        _framesDecoded = p.Value(_framesDecoded);
        _pictureType = p.Value(_pictureType);
        _hasReferenceFrame = p.Value(_hasReferenceFrame);
        _assumeNoBFrames = p.Value(_assumeNoBFrames);
        p.Block(_intraQuantMatrix);
        p.Block(_nonIntraQuantMatrix);
        p.Block(_blockData);
        p.Block(_dcPredictor);
        _motionForward.isSet = p.Value(_motionForward.isSet);
        _motionBackward.isSet = p.Value(_motionBackward.isSet);
        if (p.Loading)
        {
            _mbWidth = (_width + 15) / 16;
            _mbHeight = (_height + 15) / 16;
            _mbSize = _mbWidth * _mbHeight;
            _lumaWidth = _mbWidth * 16;
            _lumaHeight = _mbHeight * 16;
            _chromaWidth = _mbWidth * 8;
            _chromaHeight = _mbHeight * 8;
        }
        Picture(ref _frameCurrent);
        Picture(ref _frameForward);
        Picture(ref _frameBackward);
        // A picture repeated by the CL450 remains owned by the decoder.
        int slot = p.Count(held is null ? 0 : held == _frameCurrent ? 1 : held == _frameForward ? 2 : 3, 3);
        held = slot switch { 1 => _frameCurrent, 2 => _frameForward, 3 => _frameBackward, _ => null };

        void Picture(ref Frame? frame)
        {
            if (p.Loading) frame = InitFrame();
            var f = frame!;
            f.StreamOffset = p.Value(f.StreamOffset);
            f.PresentationTimestamp = p.Value(f.PresentationTimestamp);
            LightweightStatePort.Check(f.PresentationTimestamp is >= -1 and < (1L << 33));
            f.TemporalReference = p.Value(f.TemporalReference);
            f.Coding = p.Value(f.Coding);
            f.BeginsSequence = p.Value(f.BeginsSequence);
            f.BeginsGroup = p.Value(f.BeginsGroup);
            p.Block(f.Y.Data);
            p.Block(f.CB.Data);
            p.Block(f.CR.Data);
        }
    }
}
