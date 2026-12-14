using System.Buffers.Binary;
using Copper68k;
using Xunit;

namespace CopperMod.Amiga.Lightweight.Tests;

public sealed class LightweightCopperTests
{
    private const uint ListAddress = 0x2000;

    [Fact]
    public void ClassicCopconReadSamplesOnlyTheImmediatelyPrecedingDmaWord()
    {
        using var machine = new LightweightA500Machine();
        var cycle = StartCopper(machine, (0x0180, 0xA53C), (0xFFFF, 0xFFFE));
        var deadline = cycle + 64;
        while (machine.CopperLastMoveCycle < cycle && machine.Cycle < deadline)
            machine.AdvanceHardwareTo(machine.Cycle + 2);
        Assert.InRange(machine.CopperLastMoveCycle, cycle, deadline);

        const uint address = LightweightA500Machine.CustomBase + LightweightRegisters.Copcon;
        cycle = machine.CopperLastOutputCycle + LightweightBusArbiter.SlotCycles;
        Assert.Equal(0xA53C, machine.ReadWord(address, ref cycle, M68kBusAccessKind.CpuDataRead));

        machine.AdvanceHardwareTo(cycle + 64);
        cycle = machine.Cycle;
        Assert.Equal(0xFFFF, machine.ReadWord(address, ref cycle, M68kBusAccessKind.CpuDataRead));
    }

    [Theory]
    [InlineData(LightweightAgnusModel.Mos8371, LightweightDeniseModel.Mos8362)]
    [InlineData(LightweightAgnusModel.Mos8372A, LightweightDeniseModel.Mos8373)]
    public void CpuBsetOnIdleCopconEnablesCopperBlitterMoves(
        LightweightAgnusModel agnus, LightweightDeniseModel denise)
    {
        using var machine = new LightweightA500Machine(new()
        {
            AgnusModel = agnus, DeniseModel = denise
        });
        var rom = new byte[256 * 1024];
        BinaryPrimitives.WriteUInt32BigEndian(rom, 0x0007FFF0);
        BinaryPrimitives.WriteUInt32BigEndian(rom.AsSpan(4), 0x00FC0100);
        // BSET #0,$DFF02E; STOP #$2700. The idle read yields $FF, and
        // the duplicated byte write therefore also sets CDANG (bit 1).
        Convert.FromHexString("08F9000000DFF02E4E722700").CopyTo(rom, 0x100);
        machine.LoadKickstart(rom);
        machine.ExecuteFrame();

        machine.WriteChipWordDma(ListAddress, LightweightRegisters.Bltcon0);
        machine.WriteChipWordDma(ListAddress + 2, 0x01F0);
        machine.WriteChipWordDma(ListAddress + 4, 0xFFFF);
        machine.WriteChipWordDma(ListAddress + 6, 0xFFFE);
        WriteControl(machine, LightweightRegisters.Cop1lcl, (ushort)ListAddress);
        WriteControl(machine, LightweightRegisters.DmaconWrite, 0x8280);
        WriteControl(machine, LightweightRegisters.Copjmp1, 0);
        machine.AdvanceHardwareTo(machine.Cycle + 100);
        Assert.Equal(0x01F0, machine.GetCustomRegister(LightweightRegisters.Bltcon0));
    }

    [Theory]
    [InlineData(0x0273, 0xFFFE, 2)]
    [InlineData(0x8373, 0x80FE, 128)]
    public void AcceleratedCpuCanSpanCopperWaitOnlyBeforeTheMaskedVerticalMatch(
        ushort firstWord, ushort secondWord, int matchLine)
    {
        using var machine = new LightweightA500Machine(new LightweightA500Configuration
        {
            CpuModel = M68kCpuModel.M68040,
            CpuExecutionMode = M68kExecutionMode.Jit,
            CpuClockMultiplier = 2
        });
        StartCopper(machine, (firstWord, secondWord), (0x0180, 0x0F00), (0xFFFF, 0xFFFE));
        const int lineCycles = LightweightClock.CpuCyclesPerLine;
        var lineStart = (long)matchLine * lineCycles;

        machine.AdvanceHardwareTo(lineStart - lineCycles + 32);
        Assert.True(machine.CopperWaiting);
        Assert.Equal(machine.Cycle + LightweightClock.CpuCyclesPerColorClock, machine.CopperNextCycle);
        Assert.Equal(lineStart, machine.ClampAcceleratedJitToDeviceEdge(lineStart + lineCycles));
        Assert.Equal(0, machine.GetCustomRegister(0x0180));

        machine.AdvanceHardwareTo(lineStart + 32);
        Assert.True(machine.CopperWaiting);
        Assert.Equal(machine.CopperNextCycle, machine.ClampAcceleratedJitToDeviceEdge(lineStart + lineCycles));
        Assert.Equal(0, machine.GetCustomRegister(0x0180));
        machine.AdvanceHardwareTo(lineStart + lineCycles);
        Assert.Equal(0x0F00, machine.GetCustomRegister(0x0180));
    }

    [Fact]
    public void ActiveAliceFieldRestartReadsOldProgramCounterBeforeFetchingCop1lc()
    {
        using var machine = new LightweightA500Machine(new()
        {
            AgnusModel = LightweightAgnusModel.Mos8374Alice,
            DeniseModel = LightweightDeniseModel.Lisa4203,
            CpuModel = M68kCpuModel.M68EC020,
            ChipRamBytes = 2097152,
            SlowRamBytes = 0
        });
        var cycle = StartCopper(machine, (0xFFFF, 0xFFFE));
        machine.AdvanceHardwareTo(cycle + 64);
        machine.WriteChipWordDma(ListAddress + 4, 0xA55A);
        machine.WriteChipWordDma(0x3000, 0x0180);
        machine.WriteChipWordDma(0x3002, 0x0555);
        WriteControl(machine, LightweightRegisters.Cop1lcl, 0x3000);

        // WinUAE's H is the grant position. The guest sees H+1 in VHPOSR,
        // which is sampled on the grant and completes one color clock later.
        // Establish H0 from the guest bus before checking either Copper read.
        const int cck = LightweightClock.CpuCyclesPerColorClock;
        var probeCycle = (long)LightweightClock.PalLongFieldCycles - 32;
        var beam = machine.ReadWord(LightweightA500Machine.CustomBase + LightweightRegisters.Vhposr,
            ref probeCycle, M68kBusAccessKind.CpuDataRead);
        Assert.Equal(0x38, beam >> 8);
        var field = probeCycle + (machine.ColorClocksPerLine - (beam & 0xFF)) * cck;
        machine.AdvanceHardwareTo(field);
        Assert.Equal(ListAddress + 4, machine.CopperProgramCounter);
        machine.AdvanceHardwareTo(field + 4 * LightweightClock.CpuCyclesPerColorClock);
        Assert.Equal((ushort)0xA55A, machine.CopperLastBusWord);
        Assert.Equal(field + 4 * LightweightClock.CpuCyclesPerColorClock, machine.CopperLastOutputCycle);
        Assert.Equal(0x3000u, machine.CopperProgramCounter);
        machine.AdvanceHardwareTo(field + 6 * LightweightClock.CpuCyclesPerColorClock);
        Assert.Equal((ushort)0x0180, machine.CopperLastBusWord);
        Assert.Equal(field + 6 * LightweightClock.CpuCyclesPerColorClock, machine.CopperLastOutputCycle);
        machine.AdvanceHardwareTo(field + 32);
        Assert.Equal((ushort)0x0555, machine.GetCustomRegister(0x0180));
    }

    [Fact]
    public void ActiveOcsFrameRestartReservesTheFirstOddSlotBeforeFetchingTheNewList()
    {
        using var machine = new LightweightA500Machine();
        var cycle = StartCopper(machine, (0x0180, 0x00F0), (0xFFFF, 0xFFFE));
        machine.AdvanceHardwareTo(cycle + 64);
        machine.WriteChipWordDma(ListAddress + 8, 0xA55A);
        machine.WriteChipWordDma(0x3000, 0x0180);
        machine.WriteChipWordDma(0x3002, 0x0F00);
        machine.WriteChipWordDma(0x3004, 0xFFFF);
        machine.WriteChipWordDma(0x3006, 0xFFFE);
        WriteControl(machine, LightweightRegisters.Cop1lcl, 0x3000);

        var field = LightweightClock.PalLongFieldCycles;
        machine.AdvanceHardwareTo(field);
        Assert.Equal(ListAddress + 8, machine.CopperProgramCounter);
        Assert.Equal(field + 2, machine.CopperPendingOutputCycle);
        machine.AdvanceHardwareTo(field + 2);
        Assert.Equal(field + 2, machine.CopperLastOutputCycle);
        Assert.Equal(0x3000u, machine.CopperProgramCounter);

        long cpuCycle = field + 2;
        machine.ReadWord(0x4000, ref cpuCycle, M68kBusAccessKind.CpuDataRead);
        Assert.Equal(field + 18, cpuCycle);
        Assert.Equal(field + 12, machine.CopperLastInstructionFirstInputCycle);
        Assert.Equal((ushort)0x0F00, machine.GetCustomRegister(0x0180));
    }

    // vAmigaTS Agnus/Copper/lc (0489f55), lc1/lc2/lc3 and A500 hardware
    // photographs: a VSYNC restart held by disabled DMA follows later COP1LC
    // writes until Copper can execute. lc4 distinguishes a later ordinary pause.
    [Theory]
    [InlineData(1, false)]
    [InlineData(2, false)]
    [InlineData(1, true)]
    [InlineData(2, true)]
    public void FrameRestartWhileDmaDisabledUsesLatestList(int disabledFrames, bool masterOff)
    {
        using var machine = new LightweightA500Machine();
        var cycle = StartCopper(machine, (0x0180, 0x0F00), (0xFFFF, 0xFFFE));
        machine.AdvanceHardwareTo(cycle + 64);
        WriteControl(machine, LightweightRegisters.DmaconWrite, masterOff ? (ushort)0x0200 : (ushort)0x0080);
        machine.AdvanceHardwareTo(disabledFrames * (long)LightweightClock.PalLongFieldCycles + 128);
        machine.WriteChipWordDma(0x3000, 0x0180);
        machine.WriteChipWordDma(0x3002, 0x00F0);
        machine.WriteChipWordDma(0x3004, 0xFFFF);
        machine.WriteChipWordDma(0x3006, 0xFFFE);
        WriteControl(machine, LightweightRegisters.Cop1lcl, 0x4000);
        WriteControl(machine, LightweightRegisters.Cop1lcl, 0x3000);
        Assert.Equal((ushort)0x0F00, machine.GetCustomRegister(0x180));
        WriteControl(machine, LightweightRegisters.DmaconWrite, 0x8280);
        machine.AdvanceHardwareTo(machine.Cycle + 80);
        Assert.Equal((ushort)0x00F0, machine.GetCustomRegister(0x180));
        Assert.Equal(0x3008u, machine.CopperProgramCounter);
    }

    [Fact]
    public void OrdinaryDmaPauseAfterExecutionDoesNotReloadChangedList()
    {
        using var machine = new LightweightA500Machine();
        var cycle = StartCopper(machine, (0x0180, 0x0F00), (0xFFFF, 0xFFFE));
        machine.AdvanceHardwareTo(cycle + 64);
        WriteControl(machine, LightweightRegisters.DmaconWrite, 0x0080);
        machine.WriteChipWordDma(0x3000, 0x0180);
        machine.WriteChipWordDma(0x3002, 0x00F0);
        machine.WriteChipWordDma(0x3004, 0xFFFF);
        machine.WriteChipWordDma(0x3006, 0xFFFE);
        WriteControl(machine, LightweightRegisters.Cop1lcl, 0x3000);
        WriteControl(machine, LightweightRegisters.DmaconWrite, 0x8080);
        machine.AdvanceHardwareTo(machine.Cycle + 80);
        Assert.Equal((ushort)0x0F00, machine.GetCustomRegister(0x180));
        Assert.Equal(ListAddress + 8, machine.CopperProgramCounter);
    }

    [Fact]
    public void OcsFieldRestartOwnsFirstSlotBeforeFetchingTheListAgain()
    {
        using var machine = new LightweightA500Machine();
        var cycle = StartCopper(machine, (0x0180, 0x0F00), (0xFFFF, 0xFFFE));
        machine.AdvanceHardwareTo(cycle + 64);
        machine.WriteChipWordDma(ListAddress + 2, 0x000F);

        var field = (long)LightweightClock.PalLongFieldCycles;
        machine.AdvanceHardwareTo(field + 2);
        Assert.Equal(field + 2, machine.CopperLastOutputCycle);
        Assert.True(machine.IsCpuOutputOwned(field + 2));
        Assert.Equal((ushort)0x0F00, machine.GetCustomRegister(0x180));

        machine.AdvanceHardwareTo(field + 10);
        Assert.Equal(field + 10, machine.CopperLastMoveCycle);
        Assert.Equal((ushort)0x000F, machine.GetCustomRegister(0x180));
    }

    private static void WriteControl(LightweightA500Machine machine, ushort register, ushort value)
    {
        var cycle = machine.Cycle;
        machine.WriteWord(LightweightA500Machine.CustomBase + register, value,
            ref cycle, M68kBusAccessKind.CpuDataWrite);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TerminalWaitRetainsBusStateAndReactivatesOnFrameOrJump(bool jump)
    {
        using var machine = new LightweightA500Machine();
        var cycle = StartCopper(machine, (0x0180, 0x0F00), (0xFFFF, 0xFFFE), (0x0180, 0x00F0));
        machine.AdvanceHardwareTo(cycle + 64);
        Assert.True(machine.CopperWaiting);
        Assert.Equal(ListAddress + 8, machine.CopperProgramCounter);
        Assert.Equal(long.MaxValue, machine.CopperNextCycle);
        Assert.Equal((ushort)0x0F00, machine.GetCustomRegister(0x180));
        machine.WriteChipWordDma(ListAddress + 2, 0x000F);
        if (jump)
        {
            cycle = machine.Cycle;
            machine.WriteWord(LightweightA500Machine.CustomBase + LightweightRegisters.Copjmp1,
                0, ref cycle, M68kBusAccessKind.CpuDataWrite);
            machine.AdvanceHardwareTo(cycle + 32);
        }
        else
        {
            machine.AdvanceHardwareTo(LightweightClock.PalLongFieldCycles + 32);
        }
        Assert.Equal((ushort)0x000F, machine.GetCustomRegister(0x180));
        Assert.Equal(ListAddress + 8, machine.CopperProgramCounter);
        Assert.Equal(long.MaxValue, machine.CopperNextCycle);
    }

    [Fact]
    public void CopperSpriteWriteRetainsDmaInputDueOnTheSameCycle()
    {
        using var machine = new LightweightA500Machine();
        var cycle = StartCopper(machine,
            ((ushort)(LightweightRegisters.SpriteDataFirst + 8), 0x8000),
            (0xFFFF, 0xFFFE));
        machine.AdvanceHardwareTo(cycle + 4);
        machine.OnSpriteDmaDataAOutput(0, 0x8000, cycle + 4);

        machine.AdvanceHardwareTo(cycle + 6);
        Assert.True(machine.IsManualSpriteArmed(0));
        Assert.Equal((ushort)0x8000, machine.GetCustomRegister(LightweightRegisters.SpriteDataFirst));
        Assert.False(machine.IsManualSpriteArmed(1));
        Assert.Equal(cycle + 8, machine.SpriteNextCycle);

        machine.AdvanceHardwareTo(cycle + 8);
        Assert.True(machine.IsManualSpriteArmed(1));
    }

    [Fact]
    public void MoveCommitsAtRetainedSecondWordOutputPhase()
    {
        using var machine = new LightweightA500Machine();
        var cycle = StartCopper(
            machine,
            (0x0180, 0x0F00),
            (0xFFFF, 0xFFFE));
        var firstInput = machine.CopperLastInstructionFirstInputCycle;

        Assert.Equal(cycle, firstInput);
        Assert.Equal(firstInput + 2, machine.CopperPendingOutputCycle);

        machine.AdvanceHardwareTo(firstInput + 5);
        Assert.Equal((ushort)0, machine.GetCustomRegister(0x180));

        machine.AdvanceHardwareTo(firstInput + 6);

        Assert.Equal(firstInput + 6, machine.CopperLastMoveCycle);
        Assert.Equal((ushort)0x0F00, machine.GetCustomRegister(0x180));
        Assert.Equal(ListAddress + 4, machine.CopperProgramCounter);
    }

    [Fact]
    public void AcceptedCopperOutputSlotDelaysCpuWithoutBlockingConcurrentInput()
    {
        using var machine = new LightweightA500Machine();
        _ = StartCopper(
            machine,
            (0x0180, 0x0123),
            (0xFFFF, 0xFFFE));
        var outputCycle = machine.CopperPendingOutputCycle;
        var cpuCycle = outputCycle;

        _ = machine.ReadWord(
            0x3000,
            ref cpuCycle,
            M68kBusAccessKind.CpuDataRead);

        Assert.Equal(outputCycle + 4, cpuCycle);
        Assert.Equal(outputCycle + 4, machine.CopperLastOutputCycle);
        Assert.Equal(outputCycle + 2, machine.CopperLastAcceptedInputCycle);
        Assert.Equal((ushort)0x0123, machine.GetCustomRegister(0x180));
    }

    [Fact]
    public void WaitUsesTwoControlInputsThenContinuesAfterLiveBeamMatch()
    {
        using var machine = new LightweightA500Machine();
        _ = StartCopper(
            machine,
            (0x0101, 0xFFFE),
            (0x0180, 0x00F0),
            (0xFFFF, 0xFFFE));
        var lineOne = LightweightClock.CpuCyclesPerLine;

        machine.AdvanceHardwareTo(lineOne + 9);
        Assert.Equal((ushort)0, machine.GetCustomRegister(0x180));

        machine.AdvanceHardwareTo(lineOne + 10);

        Assert.Equal((ushort)0x00F0, machine.GetCustomRegister(0x180));
        Assert.Equal(lineOne + 10, machine.CopperLastMoveCycle);
    }

    [Fact]
    public void CopperMoveToCopjmp2ReservesBothOldListReads()
    {
        using var machine = new LightweightA500Machine();
        const uint target = 0x50000;
        machine.WriteChipWordDma(target, 0x0180);
        machine.WriteChipWordDma(target + 2, 0x001F);
        machine.WriteChipWordDma(target + 4, 0xFFFF);
        machine.WriteChipWordDma(target + 6, 0xFFFE);
        long cycle = machine.Cycle;
        machine.WriteLong(0xDFF084, target, ref cycle, M68kBusAccessKind.CpuDataWrite);
        _ = StartCopper(machine, (0x0101, 0xFFFE), (0x008A, 0),
            (0x0180, 0x0F00), (0xFFFF, 0xFFFE));
        var strobe = LightweightClock.CpuCyclesPerLine + 10L;
        machine.AdvanceHardwareTo(strobe);
        Assert.Equal(strobe, machine.CopperLastOutputCycle);

        var cpuCycle = strobe + 4;
        _ = machine.ReadWord(0x3000, ref cpuCycle, M68kBusAccessKind.CpuDataRead);
        Assert.Equal(strobe + 8, cpuCycle);
        Assert.Equal(strobe + 8, machine.CopperLastOutputCycle);
        Assert.Equal((ushort)0, machine.GetCustomRegister(0x180));

        machine.AdvanceHardwareTo(strobe + 12);
        Assert.Equal(strobe + 12, machine.CopperLastOutputCycle);
        Assert.Equal((ushort)0, machine.GetCustomRegister(0x180));
        machine.AdvanceHardwareTo(strobe + 16);
        Assert.Equal((ushort)0x001F, machine.GetCustomRegister(0x180));
    }

    [Theory]
    [InlineData(0, 0x43)]
    [InlineData(4, 0x43)]
    [InlineData(5, 0x45)]
    [InlineData(6, 0x49)]
    public void WaitWakeupYieldsToBitplaneDmaBeforeFetchingTheFollowingMove(int planes, int outputCck)
    {
        // HRM chapter 2: WAIT needs a memory cycle to wake up. At DDF=$38,
        // BPL5 owns output $3F for five/six planes. The WAIT $3C41 cannot
        // wake on its matching input $3E; its first free wake input is $40.
        // With six planes the MOVE uses outputs $45/$49 instead of $41/$45;
        // with five, BPL6's free slot permits the first word at output $43.
        using var machine = new LightweightA500Machine();
        long cycle = machine.Cycle;
        foreach (var (offset, value) in new (ushort, ushort)[]
        {
            (0x08E, 0x2C90), (0x090, 0xF4B0), (0x092, 0x0038), (0x094, 0x00D0),
            (0x100, (ushort)(planes << 12)), (0x096, 0x8300)
        })
            machine.WriteWord(LightweightA500Machine.CustomBase + offset, value,
                ref cycle, M68kBusAccessKind.CpuDataWrite);
        _ = StartCopper(machine, (0x3C41, 0xFFFE), (0x0180, 0x0678), (0xFFFF, 0xFFFE));
        var expectedCycle = 60L * LightweightClock.CpuCyclesPerLine + outputCck * 2;

        machine.AdvanceHardwareTo(expectedCycle - 1);
        Assert.Equal((ushort)0, machine.GetCustomRegister(0x180));
        machine.AdvanceHardwareTo(expectedCycle);
        Assert.Equal((ushort)0x0678, machine.GetCustomRegister(0x180));
        Assert.Equal(expectedCycle, machine.CopperLastMoveCycle);
    }

    [Fact]
    public void TerminalBitplaneDmaDefersCopperPaletteOutputUntilLineWrap()
    {
        using var machine = new LightweightA500Machine();
        WriteControl(machine, LightweightRegisters.Diwstrt, 0x2471);
        WriteControl(machine, LightweightRegisters.Diwstop, 0x34E1);
        WriteControl(machine, LightweightRegisters.Ddfstrt, 0x0030);
        WriteControl(machine, LightweightRegisters.Ddfstop, 0x00D8);
        WriteControl(machine, LightweightRegisters.Bplcon0, 0x5200);
        WriteControl(machine, LightweightRegisters.DmaconWrite, 0x8100);
        _ = StartCopper(machine,
            (0x2501, 0xFFFE), (0x000F, 0x80FE), (0x0180, 0x0312),
            (0x0079, 0x80FE), (0x0180, 0x0313), (0x00D1, 0x80FE),
            (0x000F, 0x80FE), (0x0180, 0x0312), (0xFFFF, 0xFFFE));

        var lineStart = 37L * LightweightClock.CpuCyclesPerLine;
        using var inspector = machine.OpenDebugger();
        inspector.RecordTrace(1024);
        var paletteOutput = lineStart + 226L * LightweightClock.CpuCyclesPerColorClock;
        machine.AdvanceHardwareTo(paletteOutput - 1);
        Assert.Equal((ushort)0x0313, machine.GetCustomRegister(0x180));
        machine.AdvanceHardwareTo(paletteOutput);
        Assert.Equal((ushort)0x0312, machine.GetCustomRegister(0x180));
        Assert.Equal(paletteOutput, machine.CopperLastMoveCycle);
        var output = inspector.RecentCopper().Last(e => e.WroteRegister);
        Assert.Equal(paletteOutput, output.Beam.Cycle);
        Assert.Equal(37, output.Beam.Line);
        Assert.Equal(226, output.Beam.ColorClock);
        Assert.Equal(0x180, output.Instruction.First);
        Assert.Equal(0x0312, output.Instruction.Second);
        Assert.Equal(inspector.ReadCopperList(ListAddress)[7], output.Instruction);
        Assert.Contains(inspector.RecentTransfers(), t => t.Owner == LightweightDmaOwner.Bitplane);
        Assert.Contains(inspector.RecentTransfers(), t => t.Owner == LightweightDmaOwner.Copper && t.Beam == output.Beam);
    }

    [Fact]
    public void SatisfiedSkipSuppressesMoveButDoesNotSkipFollowingWait()
    {
        using var machine = new LightweightA500Machine();
        _ = StartCopper(
            machine,
            (0x0001, 0xFFFF),
            (0x0180, 0x0F00),
            (0x0001, 0xFFFE),
            (0x0180, 0x00F0),
            (0xFFFF, 0xFFFE));

        machine.AdvanceHardwareTo(160);

        Assert.Equal((ushort)0x00F0, machine.GetCustomRegister(0x180));
        Assert.True(machine.CopperWaiting);
    }

    [Theory]
    [InlineData(0x0001, 0xFFFF, 0x0000)]
    [InlineData(0x6101, 0xFFFF, 0x0F00)]
    [InlineData(0x0001, 0xFFFE, 0x0F00)]
    public void CopperFollowupAtHorizontalWrapReservesDummyReadWithoutConsumingInstruction(
        ushort firstWord, ushort secondWord, ushort expectedColor)
    {
        using var machine = new LightweightA500Machine();
        _ = StartCopper(machine, (0x60D9, 0xFFFE), (firstWord, secondWord),
            (0x0180, 0x0F00), (0x0182, 0x000F), (0xFFFF, 0xFFFE));
        var lineStart = 96L * LightweightClock.CpuCyclesPerLine;
        var slot = LightweightClock.CpuCyclesPerColorClock;
        var wrap = lineStart + 225L * slot;

        machine.AdvanceHardwareTo(wrap - slot);
        Assert.Equal(ListAddress + 8, machine.CopperProgramCounter);
        Assert.Equal(wrap, machine.CopperPendingOutputCycle);
        machine.AdvanceHardwareTo(wrap);
        Assert.Equal(wrap, machine.CopperLastOutputCycle);
        Assert.Equal(ListAddress + 10, machine.CopperProgramCounter);
        machine.AdvanceHardwareTo(wrap + slot);
        Assert.Equal(wrap + slot, machine.CopperLastOutputCycle);

        machine.AdvanceHardwareTo(wrap + 7L * slot);
        Assert.Equal(expectedColor, machine.GetCustomRegister(0x0180));
        Assert.Equal((ushort)0x000F, machine.GetCustomRegister(0x0182));
    }

    // vAmigaTS Agnus/Copper/Skip/copskip4: SKIP suppresses the write, but
    // an illegal MOVE still stops Copper. Exercise the fitted COPCON limits
    // and ignored high address bits as well as the original $003E probe.
    [Theory]
    [InlineData(0, 0x003E, 0, false)]
    [InlineData(1, 0x003E, 0, false)]
    [InlineData(2, 0x003E, 0, false)]
    [InlineData(0, 0xF00A, 0, false)]
    [InlineData(1, 0xF00A, 0, false)]
    [InlineData(2, 0xF00A, 0, false)]
    [InlineData(0, 0x003E, 2, false)]
    [InlineData(1, 0x003E, 2, true)]
    [InlineData(2, 0x003E, 2, true)]
    [InlineData(0, 0x0040, 2, true)]
    [InlineData(1, 0x0040, 2, true)]
    [InlineData(2, 0x0040, 2, true)]
    public void SatisfiedSkipStillChecksMoveProtection(int model, int instruction, int danger, bool permitted)
    {
        using var machine = new LightweightA500Machine(new()
        {
            AgnusModel = model == 2 ? LightweightAgnusModel.Mos8374Alice : model == 1 ? LightweightAgnusModel.Mos8375Pal2M : LightweightAgnusModel.Mos8371,
            DeniseModel = model == 2 ? LightweightDeniseModel.Lisa4203 : model == 1 ? LightweightDeniseModel.Mos8373 : LightweightDeniseModel.Mos8362,
            CpuModel = model == 2 ? M68kCpuModel.M68EC020 : M68kCpuModel.M68000,
            ChipRamBytes = model == 2 ? 2097152 : model == 1 ? 1048576 : 524288,
            SlowRamBytes = 0
        });
        WriteControl(machine, LightweightRegisters.Copcon, (ushort)danger);
        var cycle = StartCopper(machine,
            (0x0180, 0x0111),
            (0x0001, 0xFFFF),
            ((ushort)instruction, 0xBEEF),
            (0x0100, 0x0200),
            (0x0180, 0x0222),
            (0xFFFF, 0xFFFE));
        machine.AdvanceHardwareTo(cycle + 256);
        Assert.Equal(permitted ? 0x0222 : 0x0111, machine.GetCustomRegister(0x180));
        Assert.Equal(permitted ? 0x0200 : 0, machine.GetCustomRegister(0x100));
        Assert.NotEqual(0xBEEF, machine.GetCustomRegister((ushort)(instruction & 0x1FE)));
        Assert.Equal(ListAddress + (permitted ? 24u : 12u), machine.CopperProgramCounter);
        Assert.Equal(long.MaxValue, machine.CopperNextCycle);
        Assert.Null(machine.UnsupportedActiveFeature);

        // An explicit jump recovers from protection and clears the SKIP latch.
        machine.WriteChipWordDma(ListAddress, 0x0180);
        machine.WriteChipWordDma(ListAddress + 2, 0x0333);
        machine.WriteChipWordDma(ListAddress + 4, 0xFFFF);
        machine.WriteChipWordDma(ListAddress + 6, 0xFFFE);
        WriteControl(machine, LightweightRegisters.Copjmp1, 0);
        machine.AdvanceHardwareTo(machine.Cycle + 64);
        Assert.Equal(0x0333, machine.GetCustomRegister(0x180));
    }

    [Theory]
    [InlineData(false, 0u)]
    [InlineData(true, 0u)]
    [InlineData(true, 0x200u)]
    public void JumpInvalidatesDecodeButRetainsAlreadyAcceptedRamOutput(bool readStrobe, uint mirror)
    {
        using var machine = new LightweightA500Machine();
        long cycle = machine.Cycle;
        machine.WriteWord(
            LightweightA500Machine.CustomBase + LightweightRegisters.Cop2lch,
            0,
            ref cycle,
            M68kBusAccessKind.CpuDataWrite);
        machine.WriteWord(
            LightweightA500Machine.CustomBase + LightweightRegisters.Cop2lcl,
            0x3000,
            ref cycle,
            M68kBusAccessKind.CpuDataWrite);
        _ = StartCopper(
            machine,
            (0x0180, 0x0F00),
            (0xFFFF, 0xFFFE));
        var retainedOutput = machine.CopperPendingOutputCycle;
        cycle = machine.Cycle;
        if (readStrobe)
            _ = machine.ReadWord(LightweightA500Machine.CustomBase + mirror + LightweightRegisters.Copjmp2,
                ref cycle, M68kBusAccessKind.CpuDataRead);
        else machine.WriteWord(
            LightweightA500Machine.CustomBase + LightweightRegisters.Copjmp2,
            0,
            ref cycle,
            M68kBusAccessKind.CpuDataWrite);

        Assert.Equal(retainedOutput, machine.CopperLastOutputCycle);
        Assert.Equal(0x3000u, machine.CopperProgramCounter & 0x7FFEu);
        Assert.Equal((ushort)0, machine.GetCustomRegister(0x180));
    }

    // OCS PAL: HRM chapter 2, "Copper Loops and Branches and Comparison
    // Enable": VP7 cannot be masked; IR2 bit 15 is BFD, not a compare enable.
    [Theory]
    [InlineData(0xCC01, 0xFF00, 204)]
    [InlineData(0xCC01, 0x7F00, 204)]
    [InlineData(0x8001, 0x8000, 128)]
    [InlineData(0x8001, 0x0000, 128)]
    public void WaitAlwaysComparesVerticalHighBit(int first, int second, int targetLine)
    {
        using var machine = new LightweightA500Machine();
        _ = StartCopper(machine,
            ((ushort)first, (ushort)second),
            (0x0180, 0x00F0),
            (0xFFFF, 0xFFFE));
        var targetCycle = (long)targetLine * LightweightClock.CpuCyclesPerLine;

        machine.AdvanceHardwareTo(targetCycle - 2);
        Assert.Equal((ushort)0, machine.GetCustomRegister(0x180));

        machine.AdvanceHardwareTo(targetCycle + 40);
        Assert.Equal((ushort)0x00F0, machine.GetCustomRegister(0x180));
        Assert.InRange(machine.CopperLastMoveCycle, targetCycle, targetCycle + 40);
    }

    [Theory]
    [InlineData(76, 0xFF01, false)]
    [InlineData(76, 0x7F01, false)]
    [InlineData(204, 0xFF01, true)]
    [InlineData(204, 0x7F01, true)]
    public void SkipAlwaysComparesVerticalHighBit(int line, int second, bool skips)
    {
        using var machine = new LightweightA500Machine();
        machine.AdvanceHardwareTo((long)line * LightweightClock.CpuCyclesPerLine);
        var cycle = StartCopper(machine,
            (0xCC01, (ushort)second),
            (0x0180, 0x00F0),
            (0xFFFF, 0xFFFE));

        machine.AdvanceHardwareTo(cycle + 160);

        Assert.Equal((ushort)(skips ? 0 : 0x00F0), machine.GetCustomRegister(0x180));
    }

    [Theory]
    [InlineData(0x8F00)]
    [InlineData(0x0F00)]
    public void ObservedVerticalHighBitMakesLowerMaskedTargetAlreadySatisfied(int second)
    {
        using var machine = new LightweightA500Machine();
        machine.AdvanceHardwareTo(128L * LightweightClock.CpuCyclesPerLine);
        var cycle = StartCopper(machine,
            (0x0F01, (ushort)second),
            (0x0180, 0x00F0),
            (0xFFFF, 0xFFFE));

        machine.AdvanceHardwareTo(cycle + 160);

        Assert.Equal((ushort)0x00F0, machine.GetCustomRegister(0x180));
        Assert.Equal(128, machine.BeamLine);
    }

    private static long StartCopper(
        LightweightA500Machine machine,
        params (ushort First, ushort Second)[] instructions)
    {
        long cycle = machine.Cycle;
        for (var index = 0; index < instructions.Length; index++)
        {
            machine.WriteWord(
                ListAddress + (uint)(index * 4),
                instructions[index].First,
                ref cycle,
                M68kBusAccessKind.CpuDataWrite);
            machine.WriteWord(
                ListAddress + (uint)(index * 4) + 2,
                instructions[index].Second,
                ref cycle,
                M68kBusAccessKind.CpuDataWrite);
        }

        machine.WriteWord(
            LightweightA500Machine.CustomBase + LightweightRegisters.Cop1lch,
            (ushort)(ListAddress >> 16),
            ref cycle,
            M68kBusAccessKind.CpuDataWrite);
        machine.WriteWord(
            LightweightA500Machine.CustomBase + LightweightRegisters.Cop1lcl,
            (ushort)ListAddress,
            ref cycle,
            M68kBusAccessKind.CpuDataWrite);
        machine.WriteWord(
            LightweightA500Machine.CustomBase + LightweightRegisters.DmaconWrite,
            0x8280,
            ref cycle,
            M68kBusAccessKind.CpuDataWrite);
        machine.WriteWord(
            LightweightA500Machine.CustomBase + LightweightRegisters.Copjmp1,
            0,
            ref cycle,
            M68kBusAccessKind.CpuDataWrite);
        // Anchor the following instruction and contention assertions to IR1's
        // accepted input. The restart itself has its own phase tests.
        var deadline = cycle + 64;
        while (machine.CopperLastInstructionFirstInputCycle < cycle && machine.Cycle < deadline)
            machine.AdvanceHardwareTo(machine.Cycle + 2);
        Assert.InRange(machine.CopperLastInstructionFirstInputCycle, cycle, deadline);
        return machine.Cycle;
    }
}
