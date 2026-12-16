using Copper68k;
using Xunit;

namespace CopperMod.Amiga.Lightweight.Tests;

public sealed class LightweightNtscFloppyTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FloppyBoardsUseNtscOscillatorAndAlternateLineLengths(bool aga)
    {
        using var machine = new LightweightA500Machine(new()
        {
            CpuModel = aga ? M68kCpuModel.M68EC020 : M68kCpuModel.M68000,
            AgnusModel = aga ? LightweightAgnusModel.Mos8374Alice : LightweightAgnusModel.Mos8372A,
            DeniseModel = aga ? LightweightDeniseModel.Lisa4203 : LightweightDeniseModel.Mos8362,
            ChipRamBytes = aga ? 2097152 : 1048576, SlowRamBytes = 0, NtscFloppy = true, FramebufferHeight = 263
        });
        Assert.Null(machine.Cd32Region);
        Assert.Equal(1, machine.FloppyDriveCount);
        Assert.Equal(7_159_090, machine.MotherboardClockHz);
        machine.LoadKickstart(new byte[512 * 1024]);
        machine.Reset();
        const long field = 131 * (227 + 228) * LightweightClock.CpuCyclesPerColorClock;
        for (int i = 1; i <= 3; i++)
        {
            machine.AdvanceHardwareTo(i * field - 1);
            Assert.Equal(i - 1, machine.CompletedFrames);
            machine.AdvanceHardwareTo(i * field);
            Assert.Equal(i, machine.CompletedFrames);
        }
    }

    [Fact]
    public void StateKeepsNtscTimingAndRejectsAnOtherwiseIdenticalPalBoard()
    {
        var config = new LightweightA500Configuration
        {
            AgnusModel = LightweightAgnusModel.Mos8372A, NtscFloppy = true, FramebufferHeight = 263
        };
        using var machine = new LightweightA500Machine(config);
        using var state = new MemoryStream();
        machine.AdvanceHardwareTo(5000);
        machine.SaveState(state);
        state.Position = 0;
        using var restored = machine.CreateStateCandidate(state);
        restored.AdvanceHardwareTo(119664);
        Assert.Equal(1, restored.CompletedFrames);
        using var pal = new LightweightA500Machine(config with { NtscFloppy = false, FramebufferHeight = 313 });
        state.Position = 0;
        Assert.Throws<InvalidDataException>(() => pal.CreateStateCandidate(state));
    }

    [Fact]
    public void RejectsPalOnlyChipAndCd32Override()
    {
        Assert.Throws<ArgumentException>(() => new LightweightA500Machine(new() { NtscFloppy = true }));
        Assert.Throws<ArgumentException>(() => new LightweightA500Machine(
            LightweightA500Configuration.CreateCd32() with { NtscFloppy = true }));
    }
}
