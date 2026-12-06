using Copper68k;
using Xunit;

namespace CopperMod.Amiga.Lightweight.Tests;

public sealed class LightweightAgaFmodeTests
{
    // Normalized samples from the PAL A1200 comparison with WinUAE 6.1 beta 26.
    // COLOR03 is black, so the first red word excludes bits set by BPL1DAT's
    // retained bus word. The Copper never replaces that word with its operand.
    [Theory]
    [InlineData(false, 0, false, 0x253C0000A53C0000UL)]
    [InlineData(false, 1, false, 0x253CA53CA53CA53CUL)]
    [InlineData(false, 2, false, 0x0000A53CA53CA53CUL)]
    [InlineData(false, 3, false, 0x0000A53CA53CA53CUL)]
    [InlineData(false, 3, true, 0x0000A53CA53CA53CUL)]
    [InlineData(true, 0, false, 0xA53C0000A53C0000UL)]
    [InlineData(true, 1, false, 0xA53CA53CA53CA53CUL)]
    [InlineData(true, 2, false, 0x8280A53CA53CA53CUL)]
    [InlineData(true, 3, false, 0x8280A53CA53CA53CUL)]
    [InlineData(true, 3, true, 0x8280A53CA53CA000UL)]
    public void CopperManualDataAndFmodeChangesProduceReferencePixels(
        bool sprite, int loadMode, bool changeDuringShift, ulong expected)
    {
        using var machine = Create();

        const uint list = 0x20000;
        const int line = 56;
        var next = list;
        void Move(ushort register, ushort value)
        {
            machine.WriteChipWordDma(next, register);
            machine.WriteChipWordDma(next + 2, value);
            next += 4;
        }
        void Wait(int horizontal) => Move((ushort)((line << 8) | horizontal | 1), 0xFFFE);

        Move(0x08E, 0x2C81);
        Move(0x090, 0x28C1);
        Move(0x100, 0x2200);
        Move(0x104, 0x24);
        Move(0x184, 0xF00);
        Move(0x1A2, 0x0F0);
        Wait(0x18);
        Move(0x140, 0x59);
        Move(0x142, 0);
        Move(0x1FC, (ushort)(loadMode | (loadMode << 2)));
        Move(0x1BC, 0x8421); // A Copper value distinct from the retained CPU word.
        Move((ushort)(sprite ? 0x144 : 0x112), 0xA53C);
        Move(0x1FC, 15);
        Wait(sprite ? 0x40 : 0x48);
        if (sprite) Move(0x112, 0);
        Move(0x110, 0);
        if (changeDuringShift)
        {
            Wait(sprite ? 0x60 : 0x66);
            Move(0x1FC, 0);
            Wait(sprite ? 0x68 : 0x6E);
            Move(0x1FC, 15);
        }
        Wait(0xAC);
        Move(0x142, 0);
        Move(0xFFFF, 0xFFFE);

        var cycle = machine.Cycle;
        machine.WriteWord(0xDFF080, (ushort)(list >> 16), ref cycle, M68kBusAccessKind.CpuDataWrite);
        machine.WriteWord(0xDFF082, (ushort)(list & 0xFFFF), ref cycle, M68kBusAccessKind.CpuDataWrite);
        machine.WriteWord(0xDFF096, 0x8280, ref cycle, M68kBusAccessKind.CpuDataWrite);
        machine.AdvanceHardwareTo(machine.NextFrameCycle);
        machine.AdvanceHardwareTo(machine.NextFrameCycle);

        var start = line * 1816 + (sprite ? 716 : 772);
        var ink = sprite ? 0x00FF00 : 0xFF0000;
        ulong sampled = 0;
        for (var bit = 0; bit < 64; bit++)
        {
            var actual = machine.Framebuffer.Span[start + bit * 4] & 0xFFFFFF;
            Assert.True(actual == ink || actual == 0, $"Unexpected RGB {actual:X6} at pixel {bit}");
            sampled = (sampled << 1) | (actual == ink ? 1UL : 0);
        }
        Assert.True(sampled == expected, $"Expected {expected:X16}, got {sampled:X16}");
        Assert.Null(machine.UnsupportedActiveFeature);
    }

    [Theory]
    [InlineData(0, 0xA53C000000000000UL)]
    [InlineData(1, 0xA53CA53C00000000UL)]
    [InlineData(2, 0x8421A53C00000000UL)]
    [InlineData(3, 0x8421A53CA53CA53CUL)]
    public void CpuBpl1datUsesTheSelectedLoadModeAndPreviousBusWord(ushort mode, ulong expected)
    {
        using var machine = Create();
        const int line = 56;
        var cycle = machine.Cycle;
        void Write(uint address, ushort value)
            => machine.WriteWord(0xDFF000 + address, value, ref cycle, M68kBusAccessKind.CpuDataWrite);

        Write(0x08E, 0x2C81);
        Write(0x090, 0x28C1);
        Write(0x100, 0x1200);
        Write(0x182, 0xF00);
        Write(0x1FC, mode);
        machine.AdvanceHardwareTo(line * 454L + 0x48 * 2);
        cycle = machine.Cycle;
        Write(0x1BC, 0x8421);
        Write(0x110, 0xA53C);
        machine.AdvanceHardwareTo(machine.NextFrameCycle);

        var row = machine.Framebuffer.Span.Slice(line * 1816, 1816);
        const int red = unchecked((int)0xFFFF0000);
        var start = row.IndexOf(red);
        Assert.InRange(start, 516, 900);
        ulong sampled = 0;
        for (var bit = 0; bit < 64; bit++)
            sampled = (sampled << 1) | (row[start + bit * 4] == red ? 1UL : 0);
        Assert.True(sampled == expected, $"Expected {expected:X16}, got {sampled:X16}");
    }

    private static LightweightA500Machine Create()
    {
        var machine = new LightweightA500Machine(new()
        {
            AgnusModel = LightweightAgnusModel.Mos8374Alice,
            DeniseModel = LightweightDeniseModel.Lisa4203,
            CpuModel = M68kCpuModel.M68EC020,
            ChipRamBytes = 2 * 1024 * 1024,
            SlowRamBytes = 0,
            FramebufferWidth = 1816
        });
        machine.Reset();
        return machine;
    }
}
