using Copper68k;
using Xunit;

namespace CopperMod.Amiga.Lightweight.Tests;

public sealed class LightweightBorderDataTests
{
    [Theory]
    [InlineData(false, 0x1201)]
    [InlineData(false, 0x9201)]
    [InlineData(false, 0x1241)]
    [InlineData(true, 0x1201)]
    [InlineData(true, 0x9201)]
    [InlineData(true, 0x1241)]
    public void BorderBlankLastsUntilFirstPlaneOneLoadOnThisLine(bool aga, ushort control)
    {
        using var machine = new LightweightA500Machine(new()
        {
            AgnusModel = aga ? LightweightAgnusModel.Mos8374Alice : LightweightAgnusModel.Mos8375Pal2M,
            DeniseModel = aga ? LightweightDeniseModel.Lisa4203 : LightweightDeniseModel.Mos8373,
            CpuModel = aga ? M68kCpuModel.M68EC020 : M68kCpuModel.M68000,
            ChipRamBytes = 2 * 1024 * 1024,
            SlowRamBytes = 0,
            FramebufferWidth = 1816
        });
        machine.WriteChipWordDma(0x1000, 0x4E72);
        machine.WriteChipWordDma(0x1002, 0x2700);
        machine.Reset();
        void Write(ushort register, ushort value)
        {
            machine.WriteCustomRegisterFromCopper(register, value, machine.Cycle);
            machine.AdvanceHardwareTo(machine.Cycle + 4);
        }

        Write(0x08E, 0x2C81);
        Write(0x090, 0x2CC1);
        Write(0x100, control);
        Write(0x106, 0x0C20);
        Write(0x180, 0x0FFF);
        // No DMA. A write to BPL2DAT must not let COLOR00 through the
        // blanked border even though both window comparisons have fired.
        machine.AdvanceHardwareTo(44 * 454L + 150);
        Write(0x112, 0);
        machine.AdvanceHardwareTo(45 * 454L + 210);
        Write(0x110, 0);
        machine.ExecuteFrame();

        int Sample(int line, int x) => machine.Framebuffer.Span[line * 1816 + x] & 0x00FFFFFF;
        Assert.Equal(0, Sample(44, 1000));
        Assert.Equal(0, Sample(45, 716));
        Assert.Equal(0xFFFFFF, Sample(45, 1000));
        Assert.Equal(0, Sample(46, 1000));
    }
}
