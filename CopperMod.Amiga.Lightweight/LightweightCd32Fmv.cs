using System.Buffers.Binary;
using System.Security.Cryptography;

namespace CopperMod.Amiga.Lightweight;

public readonly record struct LightweightCd32FmvAccess(long Cycle, string Kind, uint Port, uint Value, long Extra = 0);

// Commodore FMV expansion. The ROM supplies the Autoconfig header, DiagArea,
// guest player, device driver and CL450 firmware. There is no host CD reader
// here. As on the cartridge, both input ports are driven by the guest.
internal sealed partial class LightweightCd32Fmv : AutoconfigBoard
{
    private readonly byte[] _rom, _digest;
    private readonly byte[] _ram = new byte[512 * 1024];
    private readonly int _clock;
    private readonly Action<LightweightCd32FmvAccess>? _observer;
    private ushort _control;

    internal LightweightCd32Fmv(ReadOnlySpan<byte> rom, int clock, Action<LightweightCd32FmvAccess>? observer)
        : base(DecodeHeader(rom))
    {
        _rom = rom.ToArray();
        _digest = SHA256.HashData(rom);
        _clock = clock;
        _observer = observer;
        ResetConfiguration();
    }

    private static AutoconfigIdentity DecodeHeader(ReadOnlySpan<byte> rom)
    {
        if (rom.Length != 256 * 1024)
            throw new ArgumentException("Expected a decrypted 256 KiB CD32 FMV cartridge ROM.", nameof(rom));
        static byte Id(ReadOnlySpan<byte> data, int index) =>
            (byte)(((data[index] & 0xF0) | (data[index + 2] >> 4)) ^ (index == 0 ? 0 : 0xFF));
        if (Id(rom, 0) != 0xD5 || Id(rom, 4) != 0x6A || Id(rom, 8) != 0xC0 ||
            Id(rom, 16) != 2 || Id(rom, 20) != 2 || Id(rom, 40) != 0 || Id(rom, 44) != 0x80)
            throw new ArgumentException("This is not a Commodore CD32 FMV expansion ROM.", nameof(rom));
        uint serial = ((uint)Id(rom, 24) << 24) | ((uint)Id(rom, 28) << 16) |
            ((uint)Id(rom, 32) << 8) | Id(rom, 36);
        return new(AutoconfigBusKind.ZorroII, 0xD5, 0x6A, 0xC0, 0x0202, serial, 0x80, 0x100000);
    }

    public override bool ContainsBoardAddress(uint address) => IsConfigured && address - ConfiguredBase < 0x100000;

    public override byte ReadBoardByte(uint address) => ContainsBoardAddress(address)
        ? (byte)Read(address - ConfiguredBase, 1, 0, strobe: false) : (byte)0xFF;

    public override bool TryWriteBoardByte(uint address, byte value)
    {
        if (!ContainsBoardAddress(address)) return false;
        Write(address - ConfiguredBase, 1, value, 0);
        return true;
    }

    protected override void OnConfigurationRemoved()
    {
        Array.Clear(_ram);
        Array.Clear(_mix);
        _control = 0;
        ResetVideo(0);
        ResetAudio();
    }

    private bool VideoIrq => (_cl[0x90] & 0x80) == 0;
    internal bool InterruptAsserted => IsConfigured && (VideoIrq || _audioIrq);
    internal long NextCycle => Math.Min(_nextVideo, Math.Min(_primeAudio, _nextAudio));

    internal void Step(long cycle)
    {
        if (_nextVideo <= cycle) VideoStep(cycle);
        if (_nextAudio <= cycle || _primeAudio <= cycle) AudioStep(cycle);
    }

    private void Observe(long cycle, string kind, uint port, uint value, long extra = 0)
        => _observer?.Invoke(new(cycle, kind, port, value, extra));

    internal uint Read(uint offset, int lanes, long cycle, bool strobe = true)
    {
        if (offset >= 0x100000) return 0xFFFF;
        if (offset < 0x40000 || offset >= 0x80000)
        {
            var bytes = offset < 0x40000 ? _rom : _ram;
            int index = (int)(offset & (bytes.Length - 1));
            return lanes == 1 ? bytes[index] : BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(index));
        }
        ushort value = (offset >> 16) switch
        {
            4 when (offset & 0xFFFE) == 0 => (ushort)((VideoIrq ? 0 : 0x8000) | (_audioIrq ? 0 : 0x4000) |
                (CmemLevel ? 0x0800 : 0)),
            5 => ReadAudio((int)(offset >> 1) & 31, strobe),
            7 => ReadVideo((int)offset & 254, strobe, cycle),
            _ => 0
        };
        if (strobe) Observe(cycle, "R", offset, value);
        return lanes == 2 ? value : (byte)((offset & 1) != 0 ? value : value >> 8);
    }

    internal void Write(uint offset, int lanes, ushort value, long cycle)
    {
        if (offset < 0x40000 || offset >= 0x100000) return;
        if (offset >= 0x80000)
        {
            int index = (int)offset - 0x80000;
            if (lanes == 1) _ram[index] = (byte)value;
            else BinaryPrimitives.WriteUInt16BigEndian(_ram.AsSpan(index), value);
            return;
        }
        if (lanes == 1) value = (byte)value;
        if ((offset >> 16) == 6)
        {
            if (lanes == 2) AcceptVideo(value, cycle);
            return;
        }
        if ((offset & 0xF003E) == 0x50000)
        {
            AcceptAudio(value, cycle);
            return;
        }
        Observe(cycle, "W", offset, value);
        switch (offset >> 16)
        {
            case 4 when (offset & 0xFFFE) == 0:
                RenderAudio(cycle);
                _control = value;
                break;
            case 5: WriteAudio((int)(offset >> 1) & 31, value, cycle); break;
            case 7: WriteVideo((int)offset & 254, value, cycle); break;
        }
    }

    internal void Transfer(LightweightStatePort p)
    {
        p.Identity(_digest, "CD32 FMV cartridge ROM");
        TransferBoard(p);
        p.Block(_ram);
        _control = p.Value(_control);
        TransferVideo(p);
        TransferAudio(p);
    }
}
