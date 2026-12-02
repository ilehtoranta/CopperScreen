// Copyright (C) 2026 Ilkka Lehtoranta. SPDX-License-Identifier: MIT
using Copper68k;

namespace CopperMod.Amiga.Lightweight;

public sealed partial class LightweightA500Machine
{
    public bool IsAga => _configuration.AgnusModel == LightweightAgnusModel.Mos8374Alice;
    private readonly LightweightA1200Io? _a1200Io;
    private uint _agaRefreshPointer;

    private void WriteAgaRefreshPointer(uint value)
    {
        // The write misses the refresh address latch during its setup CCK.
        if (IsFollowingCckMandatoryRefresh()) return;

        _agaRefreshPointer = ((value & 0x0003) << 18) |
            ((value & 0x0004) << 7) | ((value & 0x0008) << 17) |
            ((value & 0x0010) << 6) | (value & 0x01FE) | ((value & 0xFE00) << 2);
    }

    [System.Runtime.CompilerServices.MethodImpl(
        System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal bool TryGetAgaBitplaneRefreshAddress(out uint address, out bool dataStrobe)
    {
        address = 0;
        dataStrobe = false;
        if (!IsCurrentCckMandatoryRefresh()) return false;

        address = _agaRefreshPointer;
        // The horizontal sync strobe, or the long-line strobe in the
        // second slot, clears the bitplane register address on RGA.
        var horizontal = _clock.ColorClock;
        dataStrobe = horizontal >= 2 && (horizontal != 2 || !_clock.IsLongLine);
        return true;
    }

    // With no PCMCIA card fitted, configured Fast RAM owns any overlap with
    // the common-memory window. Attribute and I/O space begin above it.
    private bool IsA1200IoAddress(uint address)
        => _a1200Io!.ContainsAddress(address) &&
            (address >= LightweightA1200Io.PcmciaMemoryEndExclusive || _fastRam?.ContainsRange(address, 1) != true);

    // AGA Chip RAM, A1200 ROM and Akiko data accesses use a native long bus.
    // This bounded bridge retains the canonical motherboard clock and arbitration.
    internal bool HasAgaLongBus(uint address)
        => IsAga && (address < 0x1FFFFD ? !_overlayEnabled || _akiko is null :
            IsAkikoAddress(address) || _akiko is null &&
            (address is >= RomBase and <= 0xFFFFFC || TryGetRomRange(address, 4, out _, out _)));

    internal uint ReadAgaBusLanes(uint address, int size, ref long cycle)
    {
        GrantCpuWord(address, cycle, out var grant, out var complete);
        AdvanceHardwareTo(grant);
        uint value;
        if (IsAkikoAddress(address))
            value = ReadAkiko(address, size, grant);
        else if (size == 2)
            value = ReadWordRaw(address);
        else
        {
            value = ReadLongRaw(address & ~3u);
            if (size == 3)
                value = (address & 1) == 0 ? value >> 8 : value & 0x00FFFFFF;
        }
        if (address < ChipRamCpuDecodeSize && !_overlayEnabled) _chipBusLatch = value;
        AdvanceHardwareTo(complete);
        cycle = complete;
        return value;
    }

    internal void WriteAgaBusLanes(uint address, uint value, int size, ref long cycle)
    {
        GrantCpuWord(address, cycle, out var grant, out var complete);
        AdvanceHardwareTo(grant);
        if (IsAkikoAddress(address)) WriteAkiko(address, size, value, grant);
        else if (size == 2)
            WriteWordRaw(address, (ushort)value, grant);
        else if (size == 4)
        {
            WriteWordRaw(address, (ushort)(value >> 16), grant);
            WriteWordRaw(address + 2, (ushort)value, grant);
        }
        else if ((address & 1) == 0)
        {
            WriteWordRaw(address, (ushort)(value >> 8), grant);
            WriteByteRaw(address + 2, (byte)value, grant);
        }
        else
        {
            WriteByteRaw(address, (byte)(value >> 16), grant);
            WriteWordRaw(address + 1, (ushort)value, grant);
        }
        if (address < ChipRamCpuDecodeSize && !_overlayEnabled) _chipBusLatch = value;
        AdvanceHardwareTo(complete);
        cycle = complete;
    }

    internal void OnBitplaneWideOutput(int plane, ulong value, int bits, long cycle)
        => _video.AcceptAgaBitplane(plane, value, bits, cycle);

    internal ulong ReadAgaBitplane(uint address, int mode)
    {
        if (mode == 0) return ReadChipWordBus(address);
        var aligned = address & ~3u;
        uint Long(uint a) => ((uint)ReadChipWordBus(a) << 16) | ReadChipWordBus(a + 2);
        if (mode != 3)
        {
            var value = Long(aligned);
            if ((address & 2) != 0) { value &= 0xFFFF; return value | value << 16; }
            if (mode == 2) { value &= 0xFFFF0000; return value | value >> 16; }
            return value;
        }
        var first = address & ~7u;
        if ((address & 4) != 0) first += 4;
        var second = (address & ~7u) + 4;
        var a = Long(first); var b = Long(second);
        if ((address & 2) != 0) { a = (a & 0xFFFF) * 0x10001u; b = (b & 0xFFFF) * 0x10001u; }
        return ((ulong)a << 32) | b;
    }
}
