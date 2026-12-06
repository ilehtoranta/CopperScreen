// Copyright (C) 2026 Ilkka Lehtoranta. SPDX-License-Identifier: MIT
namespace CopperMod.Amiga.Lightweight;

internal static class LightweightAgaData
{
    internal static ulong ExpandRegisterWord(ushort word, int mode, ushort busResidue)
        => mode switch
        {
            0 => ((ulong)word << 48) | ((ulong)word << 16),
            1 => word * 0x0001000100010001UL,
            _ => ((ulong)busResidue << 48) | word * 0x0000000100010001UL
        };

    internal static ulong ExpandDma(ulong value, int bits)
        => bits switch
        {
            16 => (value << 48) | (value << 16),
            32 => (value << 32) | value,
            _ => value
        };

    internal static int FetchBits(int mode) => mode == 0 ? 16 : mode == 3 ? 64 : 32;
}
