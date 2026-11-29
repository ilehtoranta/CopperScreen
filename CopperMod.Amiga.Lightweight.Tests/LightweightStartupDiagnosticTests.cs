using System.Buffers.Binary;
using Copper68k;
using Xunit;

namespace CopperMod.Amiga.Lightweight.Tests;

public sealed class LightweightStartupDiagnosticTests
{
    [Fact]
    public void SeededRamIsStableAcrossAllInstalledBanksAndLeavesResetVectorsInRom()
    {
        using var first = CreateMachine();
        using var second = CreateMachine();
        using var otherSeed = CreateMachine();
        first.PrepareStartupDiagnostic(StartupRamPattern.Seeded, 42, 0);
        second.PrepareStartupDiagnostic(StartupRamPattern.Seeded, 42, 0);
        otherSeed.PrepareStartupDiagnostic(StartupRamPattern.Seeded, 43, 0);

        Assert.Equal(0x3805EA2Cu, BinaryPrimitives.ReadUInt32BigEndian(first.ChipRam.Span));
        Assert.Equal(0xAEB16D26u, BinaryPrimitives.ReadUInt32BigEndian(first.FastRam.Span));
        Assert.True(first.ChipRam.Span.SequenceEqual(second.ChipRam.Span));
        Assert.True(first.FastRam.Span.SequenceEqual(second.FastRam.Span));
        Assert.False(first.ChipRam.Span.SequenceEqual(otherSeed.ChipRam.Span));
        Assert.Equal(0xFC0100u, first.Cpu.ProgramCounter);
        first.ExecuteFrame();
        Assert.True(first.Cpu.Stopped);
        var cycle = first.Cycle;
        Assert.Equal(0x4621E190u, first.ReadLong(0xC00000, ref cycle, M68kBusAccessKind.CpuDataRead));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FirstGuestInstructionSeesTheShiftedBeamPhase(bool aga)
    {
        using var control = CreateMachine(aga);
        using var delayed = CreateMachine(aga);
        delayed.PrepareStartupDiagnostic(StartupRamPattern.Default, 0, 913);

        Assert.Equal(913, delayed.Cycle);
        Assert.Equal(2, delayed.BeamLine);
        Assert.Equal(0, delayed.CompletedFrames);
        Assert.Equal(control.Cpu.ProgramCounter, delayed.Cpu.ProgramCounter);
        control.ExecuteFrame();
        delayed.ExecuteFrame();
        Assert.True(control.Cpu.Stopped);
        Assert.True(delayed.Cpu.Stopped);
        Assert.Equal(0u, control.Cpu.D[0] & 0xFF00);
        Assert.Equal(0x0200u, delayed.Cpu.D[0] & 0xFF00);
        Assert.Equal(1, delayed.CompletedFrames);
    }

    private static LightweightA500Machine CreateMachine(bool aga = false)
    {
        var machine = new LightweightA500Machine(aga ? new()
        {
            AgnusModel = LightweightAgnusModel.Mos8374Alice,
            DeniseModel = LightweightDeniseModel.Lisa4203,
            CpuModel = M68kCpuModel.M68EC020,
            ChipRamBytes = 2 * 1024 * 1024,
            SlowRamBytes = 0,
            FramebufferWidth = 1816
        } : new() { FastRamBytes = 512 * 1024 });
        var rom = new byte[256 * 1024];
        BinaryPrimitives.WriteUInt32BigEndian(rom, 0x0007FFF0);
        BinaryPrimitives.WriteUInt32BigEndian(rom.AsSpan(4), 0x00FC0100);
        // MOVE.W $DFF006,D0 followed by STOP #$2700.
        Convert.FromHexString("303900DFF0064E722700").CopyTo(rom, 0x100);
        machine.LoadKickstart(rom);
        return machine;
    }
}
