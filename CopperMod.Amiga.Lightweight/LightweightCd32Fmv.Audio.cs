using PLMpegSharp;
using PLMpegSharp.Container;
using System.Buffers.Binary;

namespace CopperMod.Amiga.Lightweight;

// L64111 Layer I/II elementary / MPEG-1 system stream input. The packet
// assembler and synthesis filter persist across arbitrarily split bus writes.
internal sealed partial class LightweightCd32Fmv
{
    // A channel slot holds either one Layer II or two Layer I frames.
    private bool _layerOne;
    private int AudioSamples => _layerOne ? 384 : Samples.AudioSamplesPerFrame;
    private int AudioSlots => _layerOne ? 128 : 64;
    private int _nextRead = -1;
    private readonly byte[] _channel = new byte[128 * 1024], _previousAudioFrame = new byte[2048];
    private readonly short[] _frameLengths = new short[128]; // Negative for a CRC error.
    private int _previousLength, _activeRate;
    private int SlotBytes => _layerOne ? 1024 : 2048;
    private readonly byte[] _ancillary = new byte[16];
    private int _ancillaryCount, _ancillaryHead;
    private const int MixRate = LightweightPaulaAudio.OutputSampleRate;
    private readonly ushort[] _audio = new ushort[32];
    private readonly byte[] _pes = new byte[40], _audioFrame = new byte[2048];
    private readonly short[] _pcm = new short[Samples.AudioSamplesPerFrame * 2], _mix = new short[2048];
    private readonly int[] _rates = new int[128];
    private DataBuffer? _audioBits;
    private AudioDecoder? _audioDecoder;
    private long _nextAudio = long.MaxValue, _audioStart, _sampleThrough, _primeAudio = long.MaxValue;
    private long _audioStoppedAt = -1, _audioRemaining;
    private long _audioPhase, _audioPosition;
    private int _audioIn, _pesCount, _skip, _payload, _headerCount, _audioFrameCount, _audioFrameLength, _frameCount;
    private ushort _status1, _status2;
    private long _pendingAudioPts = -1, _headerAudioPts = -1;
    private int _syncFrames;
    // L64111 §4.4. The interrupt output is a shared latch. Either status
    // strobe acknowledges the line, but only the register read is consumed.
    private bool _audioIrq;

    private void ChannelEvent(ushort bits)
    {
        if ((bits & _audio[4] & ~_status1) != 0) _audioIrq = true;
        _status1 |= bits;
    }

    private void AudioEvent(ushort bits)
    {
        // NEW FRAME OUT and LAST FRAME share a read bit but have separate
        // mask bits. Keep the two events distinct until the CPU reads them.
        int mask = (bits << 1) | (bits >> 7);
        if ((mask & _audio[5]) != 0) _audioIrq = true;
        _status2 |= bits;
    }

    private void ResetAudio()
    {
        Array.Clear(_audio);
        _audio[3] = 0x80;
        _layerOne = false;
        _ancillaryCount = _ancillaryHead = 0;
        _status1 = _status2 = 0;
        _audioIrq = false;
        ResetChannels();
    }

    private void ResetChannels()
    {
        _primeAudio = _nextAudio = long.MaxValue;
        _audioIn = _pesCount = _payload = _skip = _headerCount = _audioFrameCount = _audioFrameLength = _frameCount = 0;
        _audio[18] = _audio[19] = _audio[20] = 0;
        _nextRead = -1;
        _previousLength = _activeRate = 0;
        Array.Clear(_frameLengths);
        Array.Clear(_rates);
        _audioPhase = _audioPosition = 0;
        _audioStoppedAt = -1;
        _audioRemaining = 0;
        _pendingAudioPts = _headerAudioPts = -1;
        _syncFrames = 0;
        _audioBits = null;
        _audioDecoder = null;
    }

    private ushort ReadAudio(int reg, bool strobe)
    {
        var result = reg switch
        {
            4 => _status1,
            18 => (ushort)Math.Min((int)_audio[18], AudioSlots - 1),
            17 => (ushort)(_ancillaryCount > 0 ? _ancillary[_ancillaryHead] : 0),
            20 when _nextRead >= 0 => (ushort)_nextRead,
            5 => (ushort)((_status2 & 0x7F) | (_status2 >> 7)),
            // The read address points past the frame already transferred
            // from channel RAM into the synthesis stage.
            20 when _nextAudio != long.MaxValue || _audioStoppedAt >= 0 => (ushort)((_audio[20] + 1) & (AudioSlots - 1)),
            _ => _audio[reg]
        };
        if (strobe && reg == 17 && _ancillaryCount > 0)
        {
            _ancillaryHead = (_ancillaryHead + 1) & 15;
            _ancillaryCount--;
            _status1 &= 0xBF;
            if (_ancillaryCount < 8) _status1 &= 0xDF;
            if (_ancillaryCount == 0) _status1 &= 0x7F;
        }
        if (strobe && reg is 4 or 5) _audioIrq = false;
        if (strobe && reg == 4) _status1 &= 0xE0; // FIFO conditions remain visible.
        if (strobe && reg == 5) _status2 = 0;
        return result;
    }

    private void WriteAudio(int reg, ushort value, long cycle)
    {
        bool timer = reg is 2 or 6 or 7 or 8;
        if (reg == 1 || timer) RenderAudio(cycle);
        if (timer && (_nextAudio != long.MaxValue || _audioStoppedAt >= 0))
        {
            long oldPeriod = SampleTicks();
            _audio[reg] = (ushort)(value & (reg == 6 ? 15 : 255));
            long newPeriod = SampleTicks();
            if (newPeriod != oldPeriod) RetuneAudio(cycle, oldPeriod, newPeriod);
            return;
        }
        if (reg == 1)
        {
            // L64111 §4.3. START controls the decoder. Only BUF_RST or a
            // device reset empties the channel buffer. In particular, a
            // stopped decoder may still receive data from the pre-parser.
            if ((value & 2) != 0) { ResetAudio(); return; }
            if ((value & 0x80) != 0)
            {
                _ancillaryCount = _ancillaryHead = 0;
                _status1 &= 8;
            }
            if ((value & 4) != 0) ResetChannels();
            if ((value & 1) == 0)
            {
                _primeAudio = long.MaxValue;
                if (_nextAudio != long.MaxValue)
                {
                    _audioRemaining = _nextAudio - cycle;
                    _audioStoppedAt = cycle;
                    _nextAudio = long.MaxValue;
                }
            }
            else if ((_audio[1] & 1) == 0 && _audio[18] != 0)
            {
                if (_audioStoppedAt == -1) StartAudio(cycle);
                else
                {
                    _audioStart += cycle - _audioStoppedAt;
                    _sampleThrough = cycle * MixRate / _clock;
                    _nextAudio = cycle + _audioRemaining;
                    _audioStoppedAt = -1;
                    _audioRemaining = 0;
                }
            }
        }
        if (reg == 3 && (_audio[2] & 8) == 0 &&
            ((_audio[3] ^ value) & 0x9F) != 0 && (_audio[3] & value & 0x80) == 0)
        {
            // Complete the current packet in the old stream without
            // appending it to the next stream's first access unit.
            _skip += _payload;
            _payload = _syncFrames = _audioFrameCount = _audioFrameLength = 0;
            _pendingAudioPts = _headerAudioPts = -1;
        }
        if (reg is >= 9 and <= 18) return;
        if (reg is 19 or 20)
        {
            int mask = _audio[9] == 0 ? 127 : AudioSlots - 1;
            if (reg == 20 && (_nextAudio != long.MaxValue || _audioStoppedAt >= 0))
                _nextRead = value & mask;
            else _audio[reg] = (ushort)(value & mask);
            return;
        }
        _audio[reg] = (ushort)(value & (reg == 6 ? 15 : 255));
    }

    private void AcceptAudio(ushort value, long cycle)
    {
        if ((_audio[1] & 0x44) != 0) return;
        if ((_audioIn & 4095) == 0) Observe(cycle, "AUDIO", 0, (uint)_audioIn, _audio[18]);
        if ((_audio[2] & 0x10) != 0)
        {
            _audioIn++;
            AudioByte((byte)(value >> 8), cycle);
        }
        _audioIn++;
        AudioByte((byte)value, cycle);
    }

    private void AudioByte(byte value, long cycle)
    {
        if ((_audio[2] & 8) != 0) { FrameByte(value, cycle); return; }
        if (_skip != 0) { _skip--; return; }
        if (_payload != 0)
        {
            _payload--;
            FrameByte(value, cycle);
            return;
        }

        // Match a packet prefix without consuming repeated zero stuffing.
        if (_pesCount < 2)
        {
            _pesCount = value == 0 ? _pesCount + 1 : 0;
            return;
        }
        if (_pesCount == 2)
        {
            _pesCount = value == 1 ? 3 : value == 0 ? 2 : 0;
            return;
        }
        _pes[_pesCount++] = value;
        if (_pesCount == 4)
        {
            if (value == 0xBA) { _pesCount = 0; _skip = 8; }
            else if (value <= 0xB9) _pesCount = 0;
            return;
        }
        if (_pesCount < 6) return;
        int packet = BinaryPrimitives.ReadUInt16BigEndian(_pes.AsSpan(4));
        int stream = _pes[3] - 0xC0;
        if ((uint)stream > 31 || ((_audio[3] & 0x80) == 0 && stream != (_audio[3] & 31)) || packet == 0)
        {
            _skip = packet;
            _pesCount = 0;
            return;
        }

        int start = 6;
        while (start < _pesCount && _pes[start] == 0xFF) start++;
        if (start < _pesCount && (_pes[start] & 0xC0) == 0x40) start += 2;
        int limit = packet + 6;
        // Never consume a byte from the next packet to finish an invalid
        // optional STD field, stuffing run or timestamp.
        if (start >= limit || start > 24)
        {
            RejectPacket(limit);
            return;
        }
        if (start >= _pesCount) return;
        int code = _pes[start] >> 4;
        int end = start + (code == 2 ? 5 : code == 3 ? 10 : 1);
        if (end > limit || (code is not (2 or 3) && _pes[start] != 15))
        {
            RejectPacket(limit);
            return;
        }
        if (end > _pesCount) return;
        if ((code is 2 or 3 && !Markers(start)) ||
            (code == 3 && ((_pes[start + 5] >> 4) != 1 || !Markers(start + 5))))
        {
            RejectPacket(limit);
            return;
        }

        bool Markers(int p) => (_pes[p] & _pes[p + 2] & _pes[p + 4] & 1) != 0;

        if (++_headerCount == 3) AudioEvent(8);
        if (code is 2 or 3)
        {
            long pts = Timestamp((ushort)(_pes[start] >> 1),
                (ushort)(BinaryPrimitives.ReadUInt16BigEndian(_pes.AsSpan(start + 1)) >> 1),
                (ushort)(BinaryPrimitives.ReadUInt16BigEndian(_pes.AsSpan(start + 3)) >> 1));
            // A PES time stamp describes the first access unit STARTING in
            // this packet. A preceding partial frame can span this header.
            if (_headerCount >= 3) _pendingAudioPts = pts;
            Observe(cycle, "PTS", 0x50018, (uint)_frameCount, pts);
        }
        _payload = packet + 6 - end;
        _pesCount = 0;
    }

    private void RejectPacket(int limit)
    {
        AudioEvent(0x40);
        _skip = Math.Max(0, limit - _pesCount);
        _pesCount = _headerCount = _syncFrames = _audioFrameCount = _audioFrameLength = 0;
        _pendingAudioPts = _headerAudioPts = -1;
    }

    private void RejectAudioHeader()
    {
        _syncFrames = 0;
        // A real sync word can straddle the invalid candidate. Retain the
        // longest suffix that could start a valid header.
        int next = 1;
        while (next < _audioFrameCount && (_audioFrame[next] != 0xFF ||
            (next + 1 < _audioFrameCount && (_audioFrame[next + 1] & 0xFC) != 0xFC))) next++;
        _audioFrameCount -= next;
        _audioFrame.AsSpan(next, _audioFrameCount).CopyTo(_audioFrame);
        _audioFrameLength = 0;
        if (_pendingAudioPts < 0) _pendingAudioPts = _headerAudioPts;
        _headerAudioPts = _audioFrameCount == 0 ? -1 : _pendingAudioPts;
        if (_audioFrameCount != 0) _pendingAudioPts = -1;
    }

    private void FrameByte(byte value, long cycle)
    {
        if (_audioFrameCount == 0)
        {
            if (value != 0xFF) { _syncFrames = 0; return; }
            _headerAudioPts = _pendingAudioPts;
            _pendingAudioPts = -1;
        }
        _audioFrame[_audioFrameCount++] = value;
        if (_audioFrameCount == 2 && (value & 0xFC) != 0xFC)
        {
            if ((value & 0xF0) == 0xF0) AudioEvent(0x40);
            RejectAudioHeader();
            return;
        }
        if (_audioFrameCount == 4)
        {
            ReadOnlySpan<int> kbps = [0,32,48,56,64,80,96,112,128,160,192,224,256,320,384,0];
            ReadOnlySpan<int> hz = [44100,48000,32000,0];
            bool layerOne = (_audioFrame[1] & 2) != 0;
            int rate = hz[(_audioFrame[2] >> 2) & 3], index = _audioFrame[2] >> 4;
            int bitRate = layerOne && index != 15 ? 32 * index : kbps[index];
            // ISO 11172-3 table 3-B.2 and L64111 §4.6. Layer II mode
            // constrains the valid bit-rate indices. The same index may
            // still be legal for a Layer I frame.
            bool mono = (_audioFrame[3] >> 6) == 3;
            if (rate == 0 || bitRate == 0 || (!layerOne && (mono ? index > 10 : index is 1 or 2 or 3 or 5)))
            {
                RejectAudioHeader();
                AudioEvent(0x40);
                return;
            }
            int padding = (_audioFrame[2] >> 1) & 1;
            _audioFrameLength = layerOne ? 4 * (bitRate * 12000 / rate + padding) : bitRate * 144000 / rate + padding;
            if (_layerOne != layerOne)
            {
                if (_audio[18] != 0) { AudioEvent(0x40); RejectAudioHeader(); return; }
                _previousLength = 0;
                Array.Clear(_frameLengths);
                Array.Clear(_rates);
                _layerOne = layerOne;
            }
            _audio[19] &= (ushort)(AudioSlots - 1);
            _audio[20] &= (ushort)(AudioSlots - 1);
            uint header = BinaryPrimitives.ReadUInt32BigEndian(_audioFrame);
            _audio[9] = (byte)(header >> 12);
            _audio[10] = (byte)(header >> 4);
            _audio[11] = (byte)(header << 4);
            if (_headerAudioPts >= 0)
            {
                for (int i = 0; i < 5; i++) _audio[12 + i] = (byte)(_headerAudioPts >> (8 * i));
                _headerAudioPts = -1;
                AudioEvent(0x20);
            }
            AudioEvent(4);
            _frameCount++;
            if (_syncFrames < 3 && ++_syncFrames == 3) AudioEvent(0x10);
        }
        if (_audioFrameCount != _audioFrameLength) return;
        _audioFrameCount = 0;
        if (_audio[18] == AudioSlots) { ChannelEvent(8); return; }
        _audioBits ??= DataBuffer.CreateWithCapacity(2048);
        _audioDecoder ??= new(_audioBits);
        _audioBits.ReplaceFrame(_audioFrame.AsSpan(0, _audioFrameLength));
        try
        {
            if (!_audioDecoder.Preparse()) { AudioEvent(0x40); return; }
            int slot = _audio[19];
            bool error = (_audioFrame[1] & 1) == 0 && !CheckAudioCrc(_audioDecoder.ProtectedEnd);
            if (error) AudioEvent(2);
            _audioFrame.AsSpan(0, _audioFrameLength).CopyTo(_channel.AsSpan(slot * SlotBytes));
            _frameLengths[slot] = (short)(error ? -_audioFrameLength : _audioFrameLength);
            CollectAncillary(_audioDecoder.AncillaryStart);
            _rates[slot] = _audioDecoder.Samplerate;
            _audio[19] = (ushort)((slot + 1) & (AudioSlots - 1));
            // Establish frame sync before starting synthesis. During initial
            // prefetch the channels may arrive in separate CD bursts.
            _audio[18]++;
            if ((_audio[1] & 1) == 0) return;
            if (_audio[18] == 1) _primeAudio = cycle + _clock / 5;
            if (_nextAudio == long.MaxValue && _audio[18] >= 6) StartAudio(cycle);
        }
        catch (Exception ex) when (ex is InvalidDataException or IndexOutOfRangeException or ArgumentOutOfRangeException)
        {
            AudioEvent(0x40);
        }
    }

    // L64111 §2.3. Reconstruct in playback order. Unheard frames in
    // channel RAM must never enter the synthesis filter. A read-counter
    // update while playing applies only after the current frame.
    private void SynthesizeAudio(int slot)
    {
        int length = _frameLengths[slot];
        var pcm = _pcm.AsSpan(0, AudioSamples * 2);
        ReadOnlySpan<byte> encoded = _channel.AsSpan(slot * SlotBytes, Math.Abs(length));
        if (length < 0 && (_audio[2] & 0xC0) != 0)
        {
            if ((_audio[2] >> 6) != 2 || _previousLength == 0)
            {
                pcm.Clear();
                return;
            }
            encoded = _previousAudioFrame.AsSpan(0, _previousLength);
        }
        try
        {
            _audioBits!.ReplaceFrame(encoded);
            var samples = _audioDecoder!.Decode();
            if (samples is null || _audioDecoder.SampleCount != AudioSamples)
                throw new InvalidDataException("Invalid audio channel frame.");
            for (int i = 0; i < AudioSamples; i++)
            {
                pcm[i * 2] = Quantize(samples.Left[i]);
                pcm[i * 2 + 1] = Quantize(samples.Right[i]);
            }
            if (length > 0)
            {
                encoded.CopyTo(_previousAudioFrame);
                _previousLength = length;
            }
        }
        catch (Exception ex) when (ex is InvalidDataException or IndexOutOfRangeException or ArgumentOutOfRangeException)
        {
            AudioEvent(0x40);
            pcm.Clear();
            _audioDecoder!.Rewind();
        }
    }

    private bool CheckAudioCrc(int protectedEnd)
    {
        // ISO 11172-3 §2.4.3. Protect the last 16 header bits, allocation
        // and (for Layer II) scale factor selection. Skip the CRC word.
        int crc = 0xFFFF;
        for (int i = 16; i < protectedEnd; i++)
        {
            if (i is >= 32 and < 48) continue;
            int bit = (_audioFrame[i >> 3] >> (7 - (i & 7))) & 1;
            crc = ((crc << 1) ^ ((bit ^ (crc >> 15)) != 0 ? 0x8005 : 0)) & 65535;
        }
        return crc == BinaryPrimitives.ReadUInt16BigEndian(_audioFrame.AsSpan(4));
    }

    private void CollectAncillary(int bit)
    {
        if ((_audio[1] & 128) != 0) return;
        for (; bit + 8 <= _audioFrameLength * 8; bit += 8)
        {
            if (_ancillaryCount == 16) { ChannelEvent(0x40); return; }
            int value = _audioFrame[bit >> 3] << (bit & 7);
            if ((bit & 7) != 0) value |= _audioFrame[(bit >> 3) + 1] >> (8 - (bit & 7));
            _ancillary[(_ancillaryHead + _ancillaryCount) & 15] = (byte)value;
            if (++_ancillaryCount == 1) ChannelEvent(0x80);
            if (_ancillaryCount == 8) ChannelEvent(0x20);
        }
    }

    private static short Quantize(float value) => (short)Math.Clamp((int)MathF.Round(value * 32768), -32768, 32767);

    // U302 on the CD32 module is 16.9344 MHz. L64111 §4.3 gives the PCM
    // mode ratios. Equations 6.1 and 6.3 divide SYSCLK by two, the ratio
    // and a 4.16 counter. A common time unit makes every counter value and
    // all three input rates integral, including when the guest retunes.
    private const long AudioTicks = 16_934_400L * 65536 * 5 / 32;

    private long SampleTicks()
    {
        if (_audio[6] == 0) return AudioTicks / _activeRate;
        int clocks = (_audio[2] & 3) switch { 1 => 64, 2 => 48, _ => 32 };
        int divider = (_audio[6] << 16) | (_audio[7] << 8) | _audio[8];
        return divider * (clocks / 16 * 5);
    }

    private void RetuneAudio(long cycle, long oldPeriod, long newPeriod)
    {
        bool paused = _audioStoppedAt >= 0;
        long at = paused ? _audioStoppedAt : cycle;
        long elapsed = (at - _audioStart) * MixRate;
        _audioPosition += elapsed / oldPeriod * AudioTicks + elapsed % oldPeriod * AudioTicks / oldPeriod;
        _audioStart = at;
        long left = (paused ? _audioRemaining : _nextAudio - at) * AudioTicks + _audioPhase;
        long adjusted = left / oldPeriod * newPeriod + left % oldPeriod * newPeriod / oldPeriod;
        _audioPhase = adjusted % AudioTicks;
        if (paused) _audioRemaining = adjusted / AudioTicks;
        else _nextAudio = at + adjusted / AudioTicks;
    }

    private void StartAudio(long cycle)
    {
        _primeAudio = long.MaxValue;
        AudioEvent((ushort)(_audio[18] == 1 ? 0x81 : 1));
        int rate = _rates[_audio[20]];
        if (rate == 0)
        {
            // Software may redirect the read counter to an unwritten slot.
            AudioEvent(0x40);
            _audio[18] = 0;
            _nextAudio = long.MaxValue;
            return;
        }
        _activeRate = rate;
        SynthesizeAudio(_audio[20]);
        long period = AudioSamples * SampleTicks() * _clock + _audioPhase;
        _audioPosition = 0;
        _audioStart = cycle;
        _sampleThrough = cycle * MixRate / _clock;
        _nextAudio = cycle + period / AudioTicks;
        _audioPhase = period % AudioTicks;
    }

    private void AudioStep(long cycle)
    {
        if (_primeAudio != long.MaxValue)
        {
            StartAudio(_primeAudio);
            return;
        }
        var boundary = _nextAudio;
        RenderAudio(boundary);
        _audio[20] = (ushort)(_nextRead >= 0 ? _nextRead : (_audio[20] + 1) & (AudioSlots - 1));
        _nextRead = -1;
        if (--_audio[18] == 0)
        {
            _nextAudio = long.MaxValue;
        }
        else StartAudio(boundary);
    }

    private void RenderAudio(long cycle)
    {
        if (_nextAudio == long.MaxValue) return;
        long to = cycle * MixRate / _clock;
        if ((_audio[2] & 0x20) != 0 || (_control & 0x200) != 0) { _sampleThrough = to; return; }
        long span = (long)_clock * MixRate;
        long ticks = SampleTicks();
        long rate = AudioTicks / ticks;
        long remainder = AudioTicks % ticks;
        while (_sampleThrough < to)
        {
            int target = (int)(++_sampleThrough & 1023) * 2;
            long elapsed = _sampleThrough * _clock - _audioStart * MixRate;
            long time = _audioPosition + elapsed * rate;
            if (remainder != 0) time += elapsed * remainder / ticks;
            long position = Math.Clamp(time - span, 0, (AudioSamples - 1) * span);
            int i = 2 * (int)(position / span);
            int j = Math.Min(i + 2, AudioSamples * 2 - 2);
            long fraction = position % span;
            _mix[target] = (short)(_pcm[i] + (_pcm[j] - _pcm[i]) * fraction / span);
            _mix[target + 1] = (short)(_pcm[i + 1] + (_pcm[j + 1] - _pcm[i + 1]) * fraction / span);
        }
    }

    internal void MixAudio(Span<short> samples, long cycle)
    {
        RenderAudio(cycle);
        long end = cycle * MixRate / _clock;
        long fieldSample = end - samples.Length / 2;
        for (int i = 0; i < samples.Length; i += 2)
        {
            int pos = (int)(++fieldSample & 1023) * 2;
            samples[i] = (short)Math.Clamp(samples[i] + _mix[pos], short.MinValue, short.MaxValue);
            samples[i + 1] = (short)Math.Clamp(samples[i + 1] + _mix[pos + 1], short.MinValue, short.MaxValue);
            _mix[pos] = _mix[pos + 1] = 0;
        }
    }

    private void TransferAudio(LightweightStatePort p)
    {
        p.Block(_audio); p.Block(_audioFrame); p.Block(_pes); p.Block(_pcm); p.Block(_rates); p.Block(_mix);
        _layerOne = p.Value(_layerOne);
        _nextRead = p.Value(_nextRead);
        p.Block(_channel); p.Block(_frameLengths); p.Block(_previousAudioFrame);
        _previousLength = p.Count(_previousLength, SlotBytes);
        _activeRate = p.Value(_activeRate);
        p.Block(_ancillary);
        _ancillaryCount = p.Count(_ancillaryCount, 16);
        _ancillaryHead = p.Count(_ancillaryHead, 15);
        _nextAudio = p.Value(_nextAudio);
        _primeAudio = p.Value(_primeAudio);
        _pendingAudioPts = p.Value(_pendingAudioPts);
        _headerAudioPts = p.Value(_headerAudioPts);
        _syncFrames = p.Count(_syncFrames, 3);
        LightweightStatePort.Check(_pendingAudioPts is >= -1 and <= PtsMask &&
            _headerAudioPts is >= -1 and <= PtsMask);
        _audioStart = p.Value(_audioStart);
        _audioStoppedAt = p.Value(_audioStoppedAt);
        _audioRemaining = p.Value(_audioRemaining);
        _sampleThrough = p.Value(_sampleThrough);
        _audioPhase = p.Value(_audioPhase);
        _audioPosition = p.Value(_audioPosition);
        LightweightStatePort.Check(_audio[6] <= 15 && _audio[7] <= 255 && _audio[8] <= 255 &&
            _audioPhase is >= 0 and < AudioTicks && _audioPosition >= 0 &&
            _audioPosition <= (long)AudioSamples * _clock * MixRate);
        _audioIrq = p.Value(_audioIrq);
        _status1 = p.Value(_status1);
        _status2 = p.Value(_status2);
        LightweightStatePort.Check((_status1 & ~0xE8) == 0 && _status2 <= 255 &&
            ((_status1 & 0x80) != 0) == (_ancillaryCount > 0) &&
            ((_status1 & 0x20) != 0) == (_ancillaryCount >= 8) &&
            ((_status1 & 0x40) == 0 || _ancillaryCount == 16));
        _audioIn = p.Value(_audioIn);
        _pesCount = p.Count(_pesCount, _pes.Length - 1);
        _skip = p.Count(_skip, 65535);
        _payload = p.Count(_payload, 65535);
        _headerCount = p.Value(_headerCount);
        _audioFrameCount = p.Count(_audioFrameCount, _audioFrame.Length - 1);
        _audioFrameLength = p.Count(_audioFrameLength, _audioFrame.Length);
        _frameCount = p.Value(_frameCount);
        LightweightStatePort.Check((_audioFrameCount < 4 || _audioFrameCount < _audioFrameLength) &&
            _audioFrameLength <= SlotBytes && (_skip == 0 || _payload == 0));
        int limit = _audio[9] == 0 && _audio[18] == 0 ? 128 : AudioSlots;
        LightweightStatePort.Check(_audio[18] <= AudioSlots && _audio[19] < limit && _audio[20] < limit &&
            _nextRead >= -1 && _nextRead < AudioSlots &&
            _rates.All(rate => rate is 0 or 32000 or 44100 or 48000));
        for (int i = 0; i < _frameLengths.Length; i++)
        {
            int length = Math.Abs((int)_frameLengths[i]);
            LightweightStatePort.Check(length == 0 ? _rates[i] == 0 :
                i < AudioSlots && length >= 6 && length <= SlotBytes && _rates[i] != 0);
        }
        LightweightStatePort.Check((_nextAudio == long.MaxValue && _audioStoppedAt == -1) ||
            _activeRate is 32000 or 44100 or 48000);
        LightweightStatePort.Check(_audioStoppedAt >= -1 && _audioRemaining >= 0 &&
            (_audioStoppedAt < 0 || (_audio[18] > 0 && _nextAudio == long.MaxValue)) &&
            (_audio[18] != 0 || (_nextAudio == long.MaxValue && _primeAudio == long.MaxValue)));
        bool fitted = p.Value(_audioDecoder is not null);
        LightweightStatePort.Check(fitted || (_audio[18] == 0 && _frameLengths.All(length => length == 0)));
        if (fitted)
        {
            _audioBits ??= DataBuffer.CreateWithCapacity(2048);
            _audioDecoder ??= new(_audioBits);
            _audioDecoder.Transfer(p);
        }
    }
}
