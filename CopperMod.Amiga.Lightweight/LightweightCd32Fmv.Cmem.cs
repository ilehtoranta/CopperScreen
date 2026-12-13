using System.Buffers.Binary;

namespace CopperMod.Amiga.Lightweight;

internal sealed partial class LightweightCd32Fmv
{
    // CL450 §§4.5-7, 8.3.1, 9.1.2. The cartridge exposes programmed
    // word transfers. CFLEVEL describes the 16-word input FIFO alone,
    // independently of the macro application's DRAM threshold and RDY.
    private readonly ushort[] _cmem = new ushort[16];
    private int _cmemRead, _cmemCount;
    private int CmemWrite => (_cmemRead + _cmemCount) & 15;
    private long ReceivedBytes => _videoIn + 2 * _cmemCount;
    private int VideoBytes => BufferedVideo + 2 * _cmemCount;
    private int CmemEmpty => _cmemCount switch
    {
        0 => 0x1E0, <= 4 => 0x1C0, <= 8 => 0x180, <= 12 => 0x100, _ => 0
    };
    private bool CmemLevel => (CmemEmpty & (_cl[0x84] << 4)) != 0;

    private void ClearCmem()
    {
        _cmemRead = _cmemCount = 0;
        _cl[0x80] &= 0xFFFB;
        Array.Clear(_cmem);
    }

    private void AcceptVideo(ushort value, long cycle)
    {
        if ((_cl[0x80] & 0x41) != 0 || (_cl[0x20] != 0 && _play == Playback.Stopped)) return;
        if (_drained) FlushVideo();
        if (_cmemCount == 16) { Post(Error, cycle); return; }
        _cmem[CmemWrite] = (_cl[0x80] & 0x20) == 0 ? value : BinaryPrimitives.ReverseEndianness(value);
        _cmemCount++;
        _lastWord = cycle;
        DrainCmem(cycle);
    }

    private void DrainCmem(long cycle, bool endOfTransfer = false)
    {
        if ((_cl[0x80] & 2) == 0) return;
        if (_cmemCount >= 4) _cl[0x80] |= 4;
        // When input ends or stalls, service a partial final burst
        // at the decoder boundary. This models the residual data reaching
        // the VLC, without asserting a spurious four-word request.
        if ((_cl[0x80] & 4) == 0 && !endOfTransfer) return;
        // Resolve a granted DRAM burst at the port or decoder boundary.
        // Leave the request pending if the bitstream ring has no space.
        while (_cmemCount > 0 && BufferedVideo <= VideoCapacity - 2)
        {
            if ((_videoIn & 8191) == 0) Observe(cycle, "VIDEO", 0, (uint)_videoIn, BufferedVideo);
            int index = 0x10000 + (int)(_videoIn & 0xFFFF);
            BinaryPrimitives.WriteUInt16BigEndian(_ram.AsSpan(index), _cmem[_cmemRead]);
            _cmemRead = (_cmemRead + 1) & 15;
            _cmemCount--;
            _starved = false;
            _videoIn += 2;
        }
        if (_cmemCount <= 1) _cl[0x80] &= 0xFFFB;
    }

    private void TransferCmem(LightweightStatePort p)
    {
        p.Block(_cmem);
        _cmemRead = p.Count(_cmemRead, 15);
        _cmemCount = p.Count(_cmemCount, 16);
        LightweightStatePort.Check((_cl[0x80] & ~0x67) == 0 && _cl[0x84] < 32 &&
            ((_cl[0x80] & 0x41) == 0 || _cmemCount == 0) &&
            ((_cl[0x80] & 4) == 0 || ((_cl[0x80] & 2) != 0 && _cmemCount > 1)));
    }
}
