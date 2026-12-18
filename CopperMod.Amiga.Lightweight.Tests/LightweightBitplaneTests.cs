using Copper68k;
using Xunit;

namespace CopperMod.Amiga.Lightweight.Tests;

public sealed class LightweightBitplaneTests
{
    private const int DisplayLine = 1;
    private const uint PlaneBase = 0x1000;

    [Theory]
    [InlineData(LightweightAgnusModel.Mos8371, 0x5555)]
    [InlineData(LightweightAgnusModel.Mos8372A, 0xAAAA)]
    public void SlowRamProbeStopsAtTheFirstBitplaneModuloMirror(LightweightAgnusModel agnus, ushort pattern)
    {
        using var machine = new LightweightA500Machine(new()
        {
            AgnusModel = agnus, ChipRamBytes = 512 * 1024, SlowRamBytes = 512 * 1024
        });
        long cycle = 100;
        // Two consecutive 1 KiB probe steps with the same register offset.
        machine.WriteWord(0xC7FF08, pattern, ref cycle, M68kBusAccessKind.CpuDataWrite);
        Assert.Equal(pattern, machine.ReadWord(0xC7FF08, ref cycle, M68kBusAccessKind.CpuDataRead));
        Assert.Equal(0, machine.GetBitplaneModulo(0));
        machine.WriteWord(0xC80308, pattern, ref cycle, M68kBusAccessKind.CpuDataWrite);
        Assert.Equal(pattern, machine.GetCustomRegister(LightweightRegisters.Bpl1mod));
        Assert.Equal(0xFFFF, machine.ReadWord(0xC80308, ref cycle, M68kBusAccessKind.CpuDataRead));
        Assert.Equal(pattern, machine.ReadWord(0xC7FF08, ref cycle, M68kBusAccessKind.CpuDataRead));
    }

    [Theory]
    [InlineData(0, -1)]
    [InlineData(1, -1)]
    [InlineData(0, 0)]
    [InlineData(1, 1)]
    public void ClassicModuloReadStrobesTheWholeBusWordOnOnlyTheSelectedRegister(int plane, int lane)
    {
        using var machine = new LightweightA500Machine();
        long cycle = 100;
        uint address = 0xDFF108u + 2u * (uint)plane;
        machine.WriteWord(address, 0x1234, ref cycle, M68kBusAccessKind.CpuDataWrite);
        machine.WriteWord(PlaneBase, 0x2468, ref cycle, M68kBusAccessKind.CpuDataWrite);
        Assert.Equal(0x1234, machine.GetBitplaneModulo(plane));
        if (lane < 0)
            Assert.Equal(0xFFFF, machine.ReadWord(address, ref cycle, M68kBusAccessKind.CpuDataRead));
        else
            Assert.Equal(0xFF, machine.ReadByte(address + (uint)lane, ref cycle, M68kBusAccessKind.CpuDataRead));
        Assert.Equal(0x2468, machine.GetBitplaneModulo(plane));
        Assert.Equal(0, machine.GetBitplaneModulo(plane ^ 1));
    }

    [Theory]
    [InlineData(0x3C, 0x13C)]
    [InlineData(0x2C, 0x12C)]
    [InlineData(0x80, 0x80)]
    [InlineData(0xF4, 0xF4)]
    public void OcsVerticalDmaStopUsesComplementOfBitSeven(int encodedStop, int stopLine)
    {
        // HRM DIWSTOP: V8 = !V7, independently of DIWSTRT.
        using var machine = new LightweightA500Machine();
        ConfigureLowRes(machine, planeCount: 1, ddfStop: 0x0040);
        long cycle = machine.Cycle;
        Write(machine, LightweightA500Machine.CustomBase + LightweightRegisters.Diwstrt, 0x2C81, ref cycle);
        Write(machine, LightweightA500Machine.CustomBase + LightweightRegisters.Diwstop,
            (ushort)((encodedStop << 8) | 0xC1), ref cycle);
        // Sample before the stop edge (within the PAL field even for stop 316).
        var lastLine = Math.Min(stopLine - 1, 310);
        machine.AdvanceHardwareTo((long)(lastLine + 1) * LightweightClock.CpuCyclesPerLine);
        Assert.Equal(PlaneBase + (uint)((lastLine - 44 + 1) * 4), machine.GetLiveBitplanePointer(0));
        if (stopLine < 313)
        {
            var pointer = machine.GetLiveBitplanePointer(0);
            machine.AdvanceHardwareTo((long)(stopLine + 1) * LightweightClock.CpuCyclesPerLine);
            Assert.Equal(pointer, machine.GetLiveBitplanePointer(0));
        }
    }

    [Fact]
    public void OcsVerticalDmaWindowChangesOnlyOnComparatorMatches()
    {
        using var machine = new LightweightA500Machine();
        ConfigureLowRes(machine, planeCount: 1, ddfStop: 0x0040);
        WriteWindow(0, LightweightRegisters.Diwstrt, 0x8081);
        WriteWindow(0, LightweightRegisters.Diwstop, 0x8CC1);

        WriteWindow(127, LightweightRegisters.Diwstrt, 0x7E81);
        AssertPointerAfterLine(127, PlaneBase);
        WriteWindow(128, LightweightRegisters.Diwstrt, 0x8081);
        AssertPointerAfterLine(128, PlaneBase + 4);
        WriteWindow(129, LightweightRegisters.Diwstrt, 0x8881);
        AssertPointerAfterLine(129, PlaneBase + 8);
        WriteWindow(130, LightweightRegisters.Diwstop, 0x82C1);
        AssertPointerAfterLine(130, PlaneBase + 8);
        WriteWindow(131, LightweightRegisters.Diwstop, 0x8CC1);
        AssertPointerAfterLine(131, PlaneBase + 8);

        void WriteWindow(int line, ushort register, ushort value)
        {
            var cycle = (long)line * LightweightClock.CpuCyclesPerLine + 64;
            machine.AdvanceHardwareTo(cycle);
            machine.WriteCustomRegisterFromCopper(register, value, cycle);
        }

        void AssertPointerAfterLine(int line, uint expected)
        {
            machine.AdvanceHardwareTo((long)(line + 1) * LightweightClock.CpuCyclesPerLine);
            Assert.Equal(expected, machine.GetLiveBitplanePointer(0));
        }
    }

    [Fact]
    public void DirectCurrentAndFollowingCckRefreshChecksMatchCanonicalSlotCalculation()
    {
        using var machine = new LightweightA500Machine();
        var colorClocksPerLine = LightweightClock.CpuCyclesPerLine /
            LightweightClock.CpuCyclesPerColorClock;

        for (var horizontal = 0; horizontal < colorClocksPerLine; horizontal++)
        {
            var inputCycle = (long)horizontal *
                LightweightClock.CpuCyclesPerColorClock;
            machine.AdvanceHardwareTo(inputCycle);
            var outputCycle = inputCycle + LightweightClock.CpuCyclesPerColorClock;
            var followingSlotAvailable =
                !LightweightBusArbiter.IsMandatoryRefreshSlot(outputCycle);

            Assert.Equal(
                followingSlotAvailable,
                machine.CanBitplaneOwnOutputSlot(outputCycle));
            Assert.Equal(
                followingSlotAvailable,
                machine.CanCopperOwnOutputSlot(outputCycle));
            Assert.Equal(
                followingSlotAvailable,
                machine.CanSpriteOwnOutputSlot(outputCycle));
            Assert.Equal(
                followingSlotAvailable,
                machine.CanBlitterAdvanceControl(inputCycle));
            Assert.Equal(
                LightweightBusArbiter.IsMandatoryRefreshSlot(inputCycle),
                machine.IsHigherPriorityOutputOwned(inputCycle));
        }
    }

    [Fact]
    public void LowResFetchesUseHrmPlaneOrderAndFollowingCckOutput()
    {
        using var machine = new LightweightA500Machine();
        ConfigureLowRes(machine, planeCount: 6, ddfStop: 0x0040);
        var lineStart = (long)DisplayLine * LightweightClock.CpuCyclesPerLine;
        var expected = new (int Horizontal, int Plane)[]
        {
            (0x3A, 3),
            (0x3B, 5),
            (0x3C, 1),
            (0x3E, 2),
            (0x3F, 4),
            (0x40, 0)
        };

        foreach (var (horizontal, plane) in expected)
        {
            var outputCycle = lineStart +
                ((long)horizontal * LightweightClock.CpuCyclesPerColorClock);
            machine.AdvanceHardwareTo(outputCycle);
            Assert.Equal(outputCycle, machine.BitplaneLastOutputCycle);
            Assert.Equal(plane, machine.BitplaneLastPlane);
            Assert.Equal(PlaneBase + (uint)(plane * 0x100), machine.BitplaneLastAddress);
            Assert.Equal((ushort)(0x8000 >> plane), machine.GetBitplaneDataLatch(plane));
        }
    }

    [Theory]
    [InlineData(LightweightAgnusModel.Mos8371, 0x30, 0xD2, 0xD8, 21)]
    [InlineData(LightweightAgnusModel.Mos8372A, 0x30, 0xD2, 0xE0, 22)]
    [InlineData(LightweightAgnusModel.Mos8375Pal2M, 0x30, 0xD2, 0xE0, 22)]
    [InlineData(LightweightAgnusModel.Mos8371, 0x3A, 0x40, 0x48, 2)]
    [InlineData(LightweightAgnusModel.Mos8372A, 0x3A, 0x40, 0x4A, 2)]
    public void LowResDdfComparatorsUseTheFittedAgnusMask(
        LightweightAgnusModel agnus, ushort start, ushort stop, int lastFetch, int words)
    {
        const short modulo = 0x76;
        using var machine = new LightweightA500Machine(new LightweightA500Configuration
        {
            AgnusModel = agnus,
            ChipRamBytes = agnus == LightweightAgnusModel.Mos8375Pal2M ? 1024 * 1024 : 512 * 1024,
            SlowRamBytes = 0
        });
        ConfigureLowRes(machine, planeCount: 1, ddfStop: stop, modulo1: modulo, ddfStart: start);

        var lineStart = (long)DisplayLine * LightweightClock.CpuCyclesPerLine;
        machine.AdvanceHardwareTo(lineStart + LightweightClock.CpuCyclesPerLine - 1);

        Assert.Equal(lineStart + lastFetch * LightweightClock.CpuCyclesPerColorClock,
            machine.BitplaneLastOutputCycle);
        Assert.Equal(PlaneBase + (uint)(words * 2 + modulo), machine.GetLiveBitplanePointer(0));
    }

    [Fact]
    public void OcsPlaneCountWriteLeavesTheAlreadySelectedDmaSlotUnchanged()
    {
        using var machine = new LightweightA500Machine();
        ConfigureLowRes(machine, planeCount: 2, ddfStop: 0x0050);
        var cycle = machine.Cycle;
        var thirdPlane = PlaneBase + 0x200;
        Write(machine, LightweightA500Machine.CustomBase + LightweightRegisters.BplPointerFirst + 10,
            (ushort)thirdPlane, ref cycle);
        var lineStart = (long)DisplayLine * LightweightClock.CpuCyclesPerLine;
        var writeCycle = lineStart + (0x3BL * LightweightClock.CpuCyclesPerColorClock);

        machine.AdvanceHardwareTo(writeCycle);
        machine.WriteCustomRegisterFromCopper(LightweightRegisters.Bplcon0, 0x3000, writeCycle);
        machine.AdvanceHardwareTo(lineStart + (0x3EL * LightweightClock.CpuCyclesPerColorClock));

        Assert.Equal(thirdPlane, machine.GetLiveBitplanePointer(2));

        var nextFetch = lineStart + (0x46L * LightweightClock.CpuCyclesPerColorClock);
        machine.AdvanceHardwareTo(nextFetch);
        Assert.Equal(nextFetch, machine.BitplaneLastOutputCycle);
        Assert.Equal(2, machine.BitplaneLastPlane);
        Assert.Equal(thirdPlane, machine.BitplaneLastAddress);
        Assert.Equal(thirdPlane + 2, machine.GetLiveBitplanePointer(2));
    }

    [Fact]
    public void AlicePlaneCountWriteBecomesVisibleBetweenAdjacentWideFetches()
    {
        using var machine = new LightweightA500Machine(new LightweightA500Configuration
        {
            AgnusModel = LightweightAgnusModel.Mos8374Alice,
            DeniseModel = LightweightDeniseModel.Lisa4203,
            CpuModel = M68kCpuModel.M68EC020,
            ChipRamBytes = 2 * 1024 * 1024,
            SlowRamBytes = 0
        });
        ConfigureLowRes(machine, planeCount: 1, ddfStop: 0x00C8, ddfStart: 0x0028);
        var cycle = machine.Cycle;
        var thirdPlane = PlaneBase + 0x200;
        var fifthPlane = PlaneBase + 0x400;
        Write(machine, LightweightA500Machine.CustomBase + LightweightRegisters.BplPointerFirst + 10,
            (ushort)thirdPlane, ref cycle);
        Write(machine, LightweightA500Machine.CustomBase + LightweightRegisters.BplPointerFirst + 18,
            (ushort)fifthPlane, ref cycle);
        Write(machine, LightweightA500Machine.CustomBase + LightweightRegisters.Fmode, 3, ref cycle);

        var lineStart = (long)DisplayLine * LightweightClock.CpuCyclesPerLine;
        var writeCycle = lineStart + 0xCBL * LightweightClock.CpuCyclesPerColorClock;
        machine.AdvanceHardwareTo(writeCycle);
        machine.WriteCustomRegisterFromCopper(LightweightRegisters.Bplcon0, 0x5000, writeCycle);

        machine.AdvanceHardwareTo(lineStart + 0xCEL * LightweightClock.CpuCyclesPerColorClock);
        Assert.Equal(thirdPlane, machine.GetLiveBitplanePointer(2));

        var fifthFetch = lineStart + 0xCFL * LightweightClock.CpuCyclesPerColorClock;
        machine.AdvanceHardwareTo(fifthFetch);
        Assert.Equal(fifthFetch, machine.BitplaneLastOutputCycle);
        Assert.Equal(4, machine.BitplaneLastPlane);
        Assert.Equal(fifthPlane, machine.BitplaneLastAddress);
        Assert.Equal(fifthPlane + 8, machine.GetLiveBitplanePointer(4));
    }

    [Fact]
    public void PointerWriteAfterInputCannotRetargetAcceptedOutput()
    {
        using var machine = new LightweightA500Machine();
        ConfigureLowRes(machine, planeCount: 4, ddfStop: 0x0040);
        var inputCycle = ((long)DisplayLine * LightweightClock.CpuCyclesPerLine) +
            (0x39L * LightweightClock.CpuCyclesPerColorClock);
        machine.AdvanceHardwareTo(inputCycle);
        Assert.Equal(PlaneBase + 0x300u, machine.GetLiveBitplanePointer(3));
        long cpuCycle = inputCycle;

        machine.WriteWord(
            LightweightA500Machine.CustomBase +
                LightweightRegisters.BplPointerFirst + (3u * 4u),
            0x0001,
            ref cpuCycle,
            M68kBusAccessKind.CpuDataWrite);

        Assert.Equal(inputCycle + 2, machine.BitplaneLastOutputCycle);
        Assert.Equal(PlaneBase + 0x300u, machine.BitplaneLastAddress);
        Assert.Equal((ushort)(0x8000 >> 3), machine.GetBitplaneDataLatch(3));
        Assert.Equal(PlaneBase + 0x302u, machine.GetLiveBitplanePointer(3));
    }

    [Fact]
    public void FinalFetchGroupAppliesModuloOncePerPlane()
    {
        using var machine = new LightweightA500Machine();
        ConfigureLowRes(machine, planeCount: 1, ddfStop: 0x0040, modulo1: 6);
        var completion = ((long)DisplayLine * LightweightClock.CpuCyclesPerLine) +
            (0x48L * LightweightClock.CpuCyclesPerColorClock);

        machine.AdvanceHardwareTo(completion);

        Assert.Equal(completion, machine.BitplaneLastOutputCycle);
        Assert.Equal(0, machine.BitplaneLastPlane);
        Assert.Equal(PlaneBase + 10u, machine.GetLiveBitplanePointer(0));
        Assert.False(machine.BitplaneRunActive);
    }

    [Theory]
    [InlineData(0x70, 0x48, 0x43, 3)]
    [InlineData(0x70, 0x48, 0x45, 21)]
    [InlineData(0x48, 0x70, 0x43, 8)]
    [InlineData(0x48, 0x70, 0x45, 3)]
    public void DdfStopWriteKeepsTheOldComparatorThroughTheWriteDelay(
        ushort initialStop, ushort newStop, int writeClock, uint wordsPerPlane)
    {
        using var machine = new LightweightA500Machine();
        ConfigureLowRes(machine, planeCount: 2, ddfStop: initialStop);
        var lineStart = (long)DisplayLine * LightweightClock.CpuCyclesPerLine;
        var writeCycle = lineStart + writeClock * LightweightClock.CpuCyclesPerColorClock;

        machine.AdvanceHardwareTo(writeCycle);
        machine.WriteCustomRegisterFromCopper(LightweightRegisters.Ddfstop, newStop, writeCycle);
        machine.AdvanceHardwareTo(lineStart + LightweightClock.CpuCyclesPerLine);

        Assert.Equal(PlaneBase + 2 * wordsPerPlane, machine.GetLiveBitplanePointer(0));
        Assert.Equal(PlaneBase + 0x100 + 2 * wordsPerPlane, machine.GetLiveBitplanePointer(1));
    }

    [Theory]
    [InlineData(0x50, 0x38, 0x33, 8)]
    [InlineData(0x50, 0x38, 0x35, 0)]
    [InlineData(0x50, 0x38, 0x37, 0)]
    [InlineData(0x38, 0x50, 0x35, 5)]
    [InlineData(0x38, 0x50, 0x37, 8)]
    [InlineData(0x38, 0x38, 0x33, 8)]
    [InlineData(0x38, 0x38, 0x35, 0)]
    [InlineData(0x38, 0x38, 0x37, 8)]
    public void DdfStartWriteSuppressesComparisonOneClockBeforePublication(
        ushort initialStart, ushort newStart, int writeClock, uint wordsPerPlane)
    {
        using var machine = new LightweightA500Machine();
        ConfigureLowRes(machine, planeCount: 2, ddfStop: 0x70, ddfStart: initialStart);
        var lineStart = (long)DisplayLine * LightweightClock.CpuCyclesPerLine;
        var writeCycle = lineStart + writeClock * LightweightClock.CpuCyclesPerColorClock;

        machine.AdvanceHardwareTo(writeCycle);
        machine.WriteCustomRegisterFromCopper(LightweightRegisters.Ddfstrt, newStart, writeCycle);
        machine.AdvanceHardwareTo(lineStart + LightweightClock.CpuCyclesPerLine);

        Assert.Equal(PlaneBase + 2 * wordsPerPlane, machine.GetLiveBitplanePointer(0));
        Assert.Equal(PlaneBase + 0x100 + 2 * wordsPerPlane, machine.GetLiveBitplanePointer(1));
    }

    [Fact]
    public void LateDdfStartPreservesFetchPhaseAcrossRasterlineWrap()
    {
        using var machine = new LightweightA500Machine();
        ConfigureLowRes(
            machine,
            planeCount: 6,
            ddfStop: 0x00FC,
            ddfStart: 0x00D4);
        var wrappedFinalOutput =
            ((long)(DisplayLine + 1) * LightweightClock.CpuCyclesPerLine) +
            LightweightClock.CpuCyclesPerColorClock;

        machine.AdvanceHardwareTo(wrappedFinalOutput);

        Assert.Equal(wrappedFinalOutput, machine.BitplaneLastOutputCycle);
        Assert.Equal(0, machine.BitplaneLastPlane);
        Assert.Equal(PlaneBase + 2, machine.BitplaneLastAddress);
        Assert.False(machine.BitplaneRunActive);
    }

    [Fact]
    public void ConsecutiveBitplaneOutputsDelayCpuUntilFirstFreeSlot()
    {
        using var machine = new LightweightA500Machine();
        ConfigureLowRes(machine, planeCount: 6, ddfStop: 0x0040);
        var firstOutput = ((long)DisplayLine * LightweightClock.CpuCyclesPerLine) +
            (0x3AL * LightweightClock.CpuCyclesPerColorClock);
        long cpuCycle = firstOutput;

        _ = machine.ReadWord(0x3000, ref cpuCycle, M68kBusAccessKind.CpuDataRead);

        Assert.Equal(
            ((long)DisplayLine * LightweightClock.CpuCyclesPerLine) +
                (0x3EL * LightweightClock.CpuCyclesPerColorClock),
            cpuCycle);
        Assert.Equal(2, machine.BitplaneLastPlane);
    }

    [Fact]
    public void BitplaneOutputWinsSharedSlotAndCopperRetriesLaterInput()
    {
        using var machine = new LightweightA500Machine();
        ConfigureLowRes(machine, planeCount: 6, ddfStop: 0x0040);
        StartWaitingCopper(machine);
        var lineStart = (long)DisplayLine * LightweightClock.CpuCyclesPerLine;

        machine.AdvanceHardwareTo(lineStart +
            (0x3BL * LightweightClock.CpuCyclesPerColorClock));

        Assert.Equal(
            lineStart + (0x3BL * LightweightClock.CpuCyclesPerColorClock),
            machine.BitplaneLastOutputCycle);
        Assert.NotEqual(machine.BitplaneLastOutputCycle, machine.CopperLastOutputCycle);

        machine.AdvanceHardwareTo(lineStart +
            (0x3DL * LightweightClock.CpuCyclesPerColorClock));

        Assert.Equal(lineStart + (0x3DL * 2), machine.CopperLastMoveCycle);
        Assert.Equal((ushort)0x0F00, machine.GetCustomRegister(0x180));
    }

    [Fact]
    public void EnablingTheFirstOcsPlaneAfterHardLimitReleaseFetchesOnTheSameLine()
    {
        using var machine = new LightweightA500Machine();
        ConfigureLowRes(machine, planeCount: 0, ddfStop: 0x0040);
        var cycle = machine.Cycle;
        Write(machine, LightweightA500Machine.CustomBase + LightweightRegisters.BplPointerFirst,
            (ushort)(PlaneBase >> 16), ref cycle);
        Write(machine, LightweightA500Machine.CustomBase + LightweightRegisters.BplPointerFirst + 2,
            (ushort)PlaneBase, ref cycle);
        var lineStart = (long)DisplayLine * LightweightClock.CpuCyclesPerLine;
        var enable = lineStart + (0x20L * LightweightClock.CpuCyclesPerColorClock);
        machine.AdvanceHardwareTo(enable);
        machine.WriteCustomRegisterFromCopper(LightweightRegisters.Bplcon0, 0x1200, enable);

        var output = lineStart + (0x40L * LightweightClock.CpuCyclesPerColorClock);
        machine.AdvanceHardwareTo(output);
        Assert.Equal(output, machine.BitplaneLastOutputCycle);
        Assert.Equal(0, machine.BitplaneLastPlane);
        Assert.Equal(PlaneBase, machine.BitplaneLastAddress);
    }

    [Fact]
    public void EcsBitplaneDmaEnabledBetweenHardStartAndDdfStartFetchesOnTheSameLine()
    {
        using var machine = new LightweightA500Machine(new LightweightA500Configuration
        {
            AgnusModel = LightweightAgnusModel.Mos8372A,
            DeniseModel = LightweightDeniseModel.Mos8373,
            SlowRamBytes = 0
        });
        ConfigureLowRes(machine, planeCount: 1, ddfStop: 0x0058, enableBitplaneDma: false);
        var cycle = machine.Cycle;
        Write(machine, LightweightA500Machine.CustomBase + LightweightRegisters.Bplcon0, 0x1240, ref cycle);

        var lineStart = (long)DisplayLine * LightweightClock.CpuCyclesPerLine;
        var enable = lineStart + 0x20 * LightweightClock.CpuCyclesPerColorClock;
        machine.AdvanceHardwareTo(enable);
        machine.WriteCustomRegisterFromCopper(LightweightRegisters.DmaconWrite, 0x8100, enable);

        var output = lineStart + 0x3A * LightweightClock.CpuCyclesPerColorClock;
        machine.AdvanceHardwareTo(output);
        Assert.Equal(output, machine.BitplaneLastOutputCycle);
        Assert.Equal(PlaneBase, machine.BitplaneLastAddress);
        Assert.Equal((ushort)0x8000, machine.GetBitplaneDataLatch(0));
    }

    [Theory]
    [InlineData(LightweightAgnusModel.Mos8371, false)]
    [InlineData(LightweightAgnusModel.Mos8372A, true)]
    public void MissingDdfStopRestartsAtHardWindowOnlyOnEcsAfterDmaAndVerticalEnable(
        LightweightAgnusModel agnus, bool restarts)
    {
        using var machine = new LightweightA500Machine(new LightweightA500Configuration
        {
            AgnusModel = agnus,
            DeniseModel = LightweightDeniseModel.Mos8362,
            SlowRamBytes = 0
        });
        ConfigureLowRes(machine, planeCount: 2, ddfStop: 0x00F0,
            enableBitplaneDma: false, ddfStart: 0x002C);
        var cycle = machine.Cycle;
        Write(machine, LightweightA500Machine.CustomBase + LightweightRegisters.Bplcon0, 0xA200, ref cycle);
        var lineStart = (long)DisplayLine * LightweightClock.CpuCyclesPerLine;
        var enable = lineStart + 0x10 * LightweightClock.CpuCyclesPerColorClock;
        machine.AdvanceHardwareTo(enable);
        Assert.Equal(PlaneBase, machine.GetLiveBitplanePointer(0));
        machine.WriteCustomRegisterFromCopper(LightweightRegisters.DmaconWrite, 0x8100, enable);
        machine.AdvanceHardwareTo(lineStart + 0x28 * LightweightClock.CpuCyclesPerColorClock);
        Assert.Equal(restarts, machine.GetLiveBitplanePointer(0) > PlaneBase);
    }

    [Fact]
    public void EcsSuperHiresMissingDdfStopSharesRefreshUntilDmaIsCleared()
    {
        using var machine = CreateEcsSuperHiresWithLiveStop();
        WriteAtBeam(machine, 1, 85, LightweightRegisters.Ddfstop, 0x0058);
        WriteAtBeam(machine, 1, 200, LightweightRegisters.Refptr, 0x3000);
        machine.WriteChipWordDma(0x3200, 0xA55A);
        machine.WriteChipWordDma(0x3600, 0x3CC3);

        var refresh = BeamCycle(2, 0);
        machine.AdvanceHardwareTo(refresh);
        Assert.True(machine.BitplaneRunActive);
        Assert.Equal(BeamCycle(1, 224), machine.BitplaneLastOutputCycle);

        // The horizontal strobe masks BPL1DAT. The remaining refresh slots
        // supply their own RAM address to the overlapping plane request.
        machine.AdvanceHardwareTo(BeamCycle(2, 2));
        Assert.Equal(BeamCycle(2, 2), machine.BitplaneLastOutputCycle);
        Assert.Equal(0x3200u, machine.BitplaneLastAddress);
        Assert.Equal((ushort)0xA55A, machine.GetBitplaneDataLatch(0));

        WriteAtBeam(machine, 2, 5, LightweightRegisters.DmaconWrite, 0x0100);
        machine.AdvanceHardwareTo(BeamCycle(2, 16));
        Assert.False(machine.BitplaneRunActive);
        Assert.Equal(BeamCycle(2, 6), machine.BitplaneLastOutputCycle);
        Assert.Equal((ushort)0x3CC3, machine.GetBitplaneDataLatch(0));
    }

    [Fact]
    public void EcsSuperHiresResumesDmaFromTheLastRefreshAddress()
    {
        using var machine = CreateEcsSuperHiresWithLiveStop();
        WriteAtBeam(machine, 1, 85, LightweightRegisters.Ddfstop, 0x0058);
        WriteAtBeam(machine, 1, 200, LightweightRegisters.Refptr, 0x3000);
        machine.WriteChipWordDma(0x3600, 0xA55A);
        machine.WriteChipWordDma(0x3602, 0x3CC3);

        machine.AdvanceHardwareTo(BeamCycle(2, 6));
        Assert.Equal(0x3600u, machine.GetLiveBitplanePointer(0));
        machine.AdvanceHardwareTo(BeamCycle(2, 8));
        Assert.Equal(0x3600u, machine.BitplaneLastAddress);
        Assert.Equal((ushort)0xA55A, machine.GetBitplaneDataLatch(0));
        machine.AdvanceHardwareTo(BeamCycle(2, 10));
        Assert.Equal(0x3602u, machine.BitplaneLastAddress);
        Assert.Equal((ushort)0x3CC3, machine.GetBitplaneDataLatch(0));
    }

    [Theory]
    [InlineData(223, 0xFF000000u)]
    [InlineData(226, 0xFFFFFFFFu)]
    public void EcsSuperHiresMaskedHorizontalStrobeCanLeaveTheNextDisplayWindowOpen(
        int clearClock, uint beforeDisplayStart)
    {
        using var machine = CreateEcsSuperHiresWithLiveStop();
        WriteAtBeam(machine, 1, 17, LightweightRegisters.Diwstrt, 0x2C81);
        WriteAtBeam(machine, 1, 21, LightweightRegisters.Diwstop, 0x2CC1);
        WriteAtBeam(machine, 1, 25, LightweightRegisters.Diwhigh, 0x2100);
        WriteAtBeam(machine, 1, 29, LightweightRegisters.ColorFirst + 10, 0x0FFF);
        for (var address = PlaneBase; address < PlaneBase + 32; address += 2)
            machine.WriteChipWordDma(address, 0xFFFF);
        WriteAtBeam(machine, 44, 85, LightweightRegisters.Ddfstop, 0x0058);
        WriteAtBeam(machine, 44, clearClock, LightweightRegisters.DmaconWrite, 0x0100);
        WriteAtBeam(machine, 46, 23, LightweightRegisters.BplPointerFirst, (ushort)(PlaneBase >> 16));
        WriteAtBeam(machine, 46, 25, LightweightRegisters.BplPointerFirst + 2, (ushort)PlaneBase);
        WriteAtBeam(machine, 46, 29, LightweightRegisters.DmaconWrite, 0x8100);
        machine.AdvanceHardwareTo(BeamCycle(313, 0));

        var row = machine.Framebuffer.Span.Slice(46 * machine.FramebufferWidth, machine.FramebufferWidth);
        Assert.Equal(beforeDisplayStart, (uint)row[120]);
        Assert.Equal(0xFFFFFFFFu, (uint)row[131]);
    }

    [Theory]
    [InlineData(1, 211, 4)]
    [InlineData(1, 213, 8)]
    [InlineData(1, 219, 4)]
    [InlineData(1, 221, 8)]
    [InlineData(1, 226, 8)]
    [InlineData(2, 1, 4)]
    [InlineData(2, 5, 8)]
    [InlineData(2, 9, 4)]
    [InlineData(2, 11, 8)]
    [InlineData(2, 17, 4)]
    [InlineData(2, 19, 8)]
    public void EcsSuperHiresRestartKeepsTheStopPhaseAtDmaClear(int clearLine, int clearClock, int words)
    {
        using var machine = CreateEcsSuperHiresWithLiveStop();
        WriteAtBeam(machine, 1, 85, LightweightRegisters.Ddfstop, 0x0058);
        WriteAtBeam(machine, clearLine, clearClock, LightweightRegisters.DmaconWrite, 0x0100);
        WriteAtBeam(machine, 3, 25, LightweightRegisters.BplPointerFirst + 2, (ushort)PlaneBase);
        WriteAtBeam(machine, 3, 29, LightweightRegisters.DmaconWrite, 0x8100);
        machine.AdvanceHardwareTo(BeamCycle(3, 128));

        Assert.Equal(BeamCycle(3, 56 + words * 2), machine.BitplaneLastOutputCycle);
        Assert.Equal(PlaneBase + (uint)(words * 2), machine.GetLiveBitplanePointer(0));
    }

    [Theory]
    [InlineData(83, 96, 20, 96, 20)]
    [InlineData(85, 72, 8, 224, 84)]
    public void EcsSuperHiresRestartConsumesTheInterruptedStopForOnlyOneRun(
        int writeClock, int secondLastClock, int secondWords, int thirdLastClock, int thirdWords)
    {
        using var machine = CreateEcsSuperHiresWithLiveStop();
        WriteAtBeam(machine, 1, writeClock, LightweightRegisters.Ddfstop, 0x0058);
        AssertRestart(3, secondLastClock, secondWords);
        AssertRestart(5, thirdLastClock, thirdWords);

        void AssertRestart(int line, int lastClock, int words)
        {
            WriteAtBeam(machine, line - 1, 5, LightweightRegisters.DmaconWrite, 0x0100);
            WriteAtBeam(machine, line, 17, LightweightRegisters.Ddfstop, 0x0060);
            WriteAtBeam(machine, line, 25, LightweightRegisters.BplPointerFirst + 2, (ushort)PlaneBase);
            WriteAtBeam(machine, line, 29, LightweightRegisters.DmaconWrite, 0x8100);
            WriteAtBeam(machine, line, writeClock, LightweightRegisters.Ddfstop, 0x0058);
            machine.AdvanceHardwareTo(BeamCycle(line, 226));

            Assert.Equal(BeamCycle(line, lastClock), machine.BitplaneLastOutputCycle);
            Assert.Equal(PlaneBase + (uint)(words * 2), machine.GetLiveBitplanePointer(0));
        }
    }

    private static LightweightA500Machine CreateEcsSuperHiresWithLiveStop()
    {
        var machine = new LightweightA500Machine(new LightweightA500Configuration
        {
            AgnusModel = LightweightAgnusModel.Mos8372A,
            DeniseModel = LightweightDeniseModel.Mos8373,
            SlowRamBytes = 0
        });
        ConfigureLowRes(machine, planeCount: 1, ddfStop: 0x0060);
        var cycle = machine.Cycle;
        Write(machine, LightweightA500Machine.CustomBase + LightweightRegisters.Diwstop, 0x0700, ref cycle);
        Write(machine, LightweightA500Machine.CustomBase + LightweightRegisters.Bplcon0, 0x1240, ref cycle);
        return machine;
    }

    private static long BeamCycle(int line, int clock)
        => line * (long)LightweightClock.CpuCyclesPerLine + clock * LightweightClock.CpuCyclesPerColorClock;

    private static void WriteAtBeam(LightweightA500Machine machine, int line, int clock, ushort register, ushort value)
    {
        var cycle = BeamCycle(line, clock);
        machine.AdvanceHardwareTo(cycle);
        machine.WriteCustomRegisterFromCopper(register, value, cycle);
    }

    [Fact]
    public void EnablingBitplanesAfterDdfStartWaitsForNextRasterline()
    {
        using var machine = new LightweightA500Machine();
        ConfigureLowRes(machine, planeCount: 1, ddfStop: 0x0040, enableBitplaneDma: false);
        var lineOneStart = (long)DisplayLine * LightweightClock.CpuCyclesPerLine;
        var enableCycle = lineOneStart + (0x40L * 2);
        machine.AdvanceHardwareTo(enableCycle);
        long cpuCycle = enableCycle;

        machine.WriteWord(
            LightweightA500Machine.CustomBase + LightweightRegisters.DmaconWrite,
            0x8100,
            ref cpuCycle,
            M68kBusAccessKind.CpuDataWrite);
        machine.AdvanceHardwareTo(lineOneStart + LightweightClock.CpuCyclesPerLine - 1);
        Assert.Equal(long.MinValue, machine.BitplaneLastOutputCycle);

        var nextLineFirstPlaneOutput = lineOneStart + LightweightClock.CpuCyclesPerLine +
            (0x40L * LightweightClock.CpuCyclesPerColorClock);
        machine.AdvanceHardwareTo(nextLineFirstPlaneOutput);

        Assert.Equal(nextLineFirstPlaneOutput, machine.BitplaneLastOutputCycle);
        Assert.Equal(0, machine.BitplaneLastPlane);
    }

    [Fact]
    public void SettingPlaneCountBeforeDdfStartFetchesOnTheCurrentRasterline()
    {
        using var machine = new LightweightA500Machine();
        ConfigureLowRes(machine, planeCount: 0, ddfStop: 0x0040);
        long cycle = machine.Cycle;
        Write(machine, LightweightA500Machine.CustomBase + LightweightRegisters.BplPointerFirst + 2,
            (ushort)PlaneBase, ref cycle);

        var lineStart = (long)DisplayLine * LightweightClock.CpuCyclesPerLine;
        cycle = lineStart + (0x28L * LightweightClock.CpuCyclesPerColorClock);
        Write(machine, LightweightA500Machine.CustomBase + LightweightRegisters.Bplcon0, 0x1000, ref cycle);

        var firstOutput = lineStart + (0x40L * LightweightClock.CpuCyclesPerColorClock);
        machine.AdvanceHardwareTo(firstOutput);
        Assert.Equal(firstOutput, machine.BitplaneLastOutputCycle);
        Assert.Equal(PlaneBase, machine.BitplaneLastAddress);
    }

    [Fact]
    public void OcsPlaneCountEnabledInTerminalGroupUsesTheRunningDdfPhase()
    {
        using var machine = new LightweightA500Machine();
        ConfigureLowRes(machine, planeCount: 0, ddfStop: 0x00D0, modulo1: -6, ddfStart: 0x0020);
        long cycle = machine.Cycle;
        Write(machine, LightweightA500Machine.CustomBase + LightweightRegisters.BplPointerFirst + 2,
            (ushort)PlaneBase, ref cycle);

        var lineStart = (long)DisplayLine * LightweightClock.CpuCyclesPerLine;
        var enable = lineStart + 0xD3 * LightweightClock.CpuCyclesPerColorClock;
        var output = lineStart + 0xD8 * LightweightClock.CpuCyclesPerColorClock;
        machine.AdvanceHardwareTo(lineStart + 0x40 * LightweightClock.CpuCyclesPerColorClock);
        Assert.Equal(lineStart + 0xD0 * LightweightClock.CpuCyclesPerColorClock, machine.BitplaneNextCycle);
        machine.AdvanceHardwareTo(enable);
        Assert.Equal(long.MinValue, machine.BitplaneLastOutputCycle);
        machine.WriteCustomRegisterFromCopper(LightweightRegisters.Bplcon0, 0x4000, enable);
        machine.AdvanceHardwareTo(output);

        Assert.Equal(output, machine.BitplaneLastOutputCycle);
        Assert.Equal(0, machine.BitplaneLastPlane);
        Assert.Equal(PlaneBase, machine.BitplaneLastAddress);
        Assert.Equal(PlaneBase - 4, machine.GetLiveBitplanePointer(0));
    }

    [Fact]
    public void InactiveBitplanesPublishTheNextDdfComparatorPhase()
    {
        using var machine = new LightweightA500Machine();
        ConfigureLowRes(machine, planeCount: 1, ddfStop: 0x0040);
        var lineStart = (long)DisplayLine * LightweightClock.CpuCyclesPerLine;
        machine.AdvanceHardwareTo(
            lineStart + (0x19L * LightweightClock.CpuCyclesPerColorClock));

        Assert.False(machine.BitplaneRunActive);
        Assert.Equal(
            lineStart + (0x38L * LightweightClock.CpuCyclesPerColorClock),
            machine.BitplaneNextCycle);
    }

    [Fact]
    public void DmaDisableRetainsAcceptedOutputAndAbortsFutureFetches()
    {
        using var machine = new LightweightA500Machine();
        ConfigureLowRes(machine, planeCount: 1, ddfStop: 0x00D0);
        var lineStart = (long)DisplayLine * LightweightClock.CpuCyclesPerLine;
        var inputCycle = lineStart + (0x3FL * 2);
        machine.AdvanceHardwareTo(inputCycle);
        Assert.Equal(inputCycle + 2, machine.BitplanePendingOutputCycle);
        long cpuCycle = inputCycle;

        machine.WriteWord(
            LightweightA500Machine.CustomBase + LightweightRegisters.DmaconWrite,
            0x0100,
            ref cpuCycle,
            M68kBusAccessKind.CpuDataWrite);

        Assert.Equal(inputCycle + 2, machine.BitplaneLastOutputCycle);
        Assert.Equal(PlaneBase + 2, machine.GetLiveBitplanePointer(0));
        Assert.False(machine.BitplaneRunActive);
        machine.AdvanceHardwareTo(lineStart + (0x80L * 2));
        Assert.Equal(inputCycle + 2, machine.BitplaneLastOutputCycle);
    }

    private static void ConfigureLowRes(
        LightweightA500Machine machine,
        int planeCount,
        ushort ddfStop,
        short modulo1 = 0,
        bool enableBitplaneDma = true,
        ushort ddfStart = 0x0038)
    {
        long cycle = machine.Cycle;
        for (var plane = 0; plane < planeCount; plane++)
        {
            var pointer = PlaneBase + (uint)(plane * 0x100);
            Write(machine, pointer, (ushort)(0x8000 >> plane), ref cycle);
            Write(machine,
                LightweightA500Machine.CustomBase +
                    LightweightRegisters.BplPointerFirst + (uint)(plane * 4),
                (ushort)(pointer >> 16),
                ref cycle);
            Write(machine,
                LightweightA500Machine.CustomBase +
                    LightweightRegisters.BplPointerFirst + (uint)(plane * 4) + 2,
                (ushort)pointer,
                ref cycle);
        }

        Write(machine, LightweightA500Machine.CustomBase + LightweightRegisters.Diwstrt, 0x0100, ref cycle);
        Write(machine, LightweightA500Machine.CustomBase + LightweightRegisters.Diwstop, 0x0300, ref cycle);
        Write(machine, LightweightA500Machine.CustomBase + LightweightRegisters.Ddfstrt, ddfStart, ref cycle);
        Write(machine, LightweightA500Machine.CustomBase + LightweightRegisters.Ddfstop, ddfStop, ref cycle);
        Write(machine, LightweightA500Machine.CustomBase + LightweightRegisters.Bpl1mod, unchecked((ushort)modulo1), ref cycle);
        Write(machine, LightweightA500Machine.CustomBase + LightweightRegisters.Bplcon0, (ushort)(planeCount << 12), ref cycle);
        Write(
            machine,
            LightweightA500Machine.CustomBase + LightweightRegisters.DmaconWrite,
            enableBitplaneDma ? (ushort)0x8300 : (ushort)0x8200,
            ref cycle);
        machine.Cpu.Cycles = Math.Max(machine.Cpu.Cycles, cycle);
    }

    private static void StartWaitingCopper(LightweightA500Machine machine)
    {
        const uint list = 0x2800;
        long cycle = machine.Cycle;
        Write(machine, list + 0, 0x0139, ref cycle);
        Write(machine, list + 2, 0xFFFE, ref cycle);
        Write(machine, list + 4, 0x0180, ref cycle);
        Write(machine, list + 6, 0x0F00, ref cycle);
        Write(machine, list + 8, 0xFFFF, ref cycle);
        Write(machine, list + 10, 0xFFFE, ref cycle);
        Write(machine, LightweightA500Machine.CustomBase + LightweightRegisters.Cop1lch, 0, ref cycle);
        Write(machine, LightweightA500Machine.CustomBase + LightweightRegisters.Cop1lcl, (ushort)list, ref cycle);
        Write(machine, LightweightA500Machine.CustomBase + LightweightRegisters.DmaconWrite, 0x8280, ref cycle);
        Write(machine, LightweightA500Machine.CustomBase + LightweightRegisters.Copjmp1, 0, ref cycle);
    }

    private static void Write(
        LightweightA500Machine machine,
        uint address,
        ushort value,
        ref long cycle)
        => machine.WriteWord(address, value, ref cycle, M68kBusAccessKind.CpuDataWrite);
}
