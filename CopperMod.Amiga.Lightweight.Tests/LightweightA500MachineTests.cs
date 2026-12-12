using System.Buffers.Binary;
using CopperMod.Amiga.Lightweight;
using Copper68k;
using Xunit;

namespace CopperMod.Amiga.Lightweight.Tests;

public sealed class LightweightA500MachineTests
{
    [Fact]
    public void ResetLoadsBothRomVectorsVerbatim()
    {
        using var machine = new LightweightA500Machine();
        var rom = new byte[0x80000];
        BinaryPrimitives.WriteUInt32BigEndian(rom, 0x80000); // Empty descending stack.
        BinaryPrimitives.WriteUInt32BigEndian(rom.AsSpan(4), 0xC00100); // Fitted Slow RAM.
        machine.LoadKickstart(rom);
        Assert.Equal(0x80000u, machine.Cpu.A[7]);
        Assert.Equal(0xC00100u, machine.Cpu.ProgramCounter);
    }

    [Theory]
    [InlineData(M68kCpuModel.M68EC020)]
    [InlineData(M68kCpuModel.M68040)]
    public void BootstrapSignatureSelectsExtensionForResetVectors(M68kCpuModel cpu)
    {
        using var machine = new LightweightA500Machine(new() {
            AgnusModel = LightweightAgnusModel.Mos8374Alice, DeniseModel = LightweightDeniseModel.Lisa4203,
            ChipRamBytes = 2097152, SlowRamBytes = 0, CpuModel = cpu });
        var main = new byte[0x80000];
        var extension = new byte[0x80000];
        BinaryPrimitives.WriteUInt32BigEndian(main.AsSpan(4), 0xF80100);
        BinaryPrimitives.WriteUInt32BigEndian(extension, 0x11144EF9);
        BinaryPrimitives.WriteUInt32BigEndian(extension.AsSpan(4), 0xE00200);
        machine.LoadKickstart(main);
        machine.LoadExtensionRom(extension);
        machine.Reset();
        Assert.Equal(0xE00200u, machine.Cpu.ProgramCounter);
        Assert.Equal(0x11144EF9u, machine.Cpu.A[7]);
        long cycle = 0;
        Assert.Equal(0xE00200u, machine.ReadLong(4, ref cycle, M68kBusAccessKind.CpuDataRead));
        extension[1] = 0x11;
        machine.LoadExtensionRom(extension);
        machine.Reset();
        Assert.Equal(0xF80100u, machine.Cpu.ProgramCounter);
    }

    [Theory]
    [InlineData(M68kCpuModel.M68000, false, 0x0181, 0x0181)]
    [InlineData(M68kCpuModel.M68EC020, true, 0x0181, 0x0000)]
    [InlineData(M68kCpuModel.M68040, false, 0x0100, 0x0181)]
    [InlineData(M68kCpuModel.M68060, true, 0x0100, 0x0181)]
    public void CustomByteWriteDrivesInterruptEnableLanes(M68kCpuModel cpu, bool aga, int even, int odd)
    {
        var configuration = aga ? new LightweightA500Configuration
        {
            CpuModel = cpu, AgnusModel = LightweightAgnusModel.Mos8374Alice, DeniseModel = LightweightDeniseModel.Lisa4203,
            ChipRamBytes = 2097152, SlowRamBytes = 0
        } : new LightweightA500Configuration { CpuModel = cpu };
        using var machine = new LightweightA500Machine(configuration);
        long cycle = 20;
        const M68kBusAccessKind write = M68kBusAccessKind.CpuDataWrite;
        const M68kBusAccessKind read = M68kBusAccessKind.CpuDataRead;
        machine.WriteWord(0xDFF09A, 0x7FFF, ref cycle, write);
        machine.WriteByte(0xDFF09A, 0x81, ref cycle, write);
        Assert.Equal(even, machine.ReadWord(0xDFF01C, ref cycle, read));
        machine.WriteWord(0xDFF09A, 0x7FFF, ref cycle, write);
        machine.WriteWord(0xDFF09A, 0x8081, ref cycle, write);
        machine.WriteByte(0xDFF09B, 0x81, ref cycle, write);
        Assert.Equal(odd, machine.ReadWord(0xDFF01C, ref cycle, read));
    }

    [Fact]
    public void GaryCustomMirrorsShareRegisterStateAndArbitration()
    {
        using var machine = new LightweightA500Machine();
        const M68kBusAccessKind write = M68kBusAccessKind.CpuDataWrite;
        const M68kBusAccessKind read = M68kBusAccessKind.CpuDataRead;
        long cycle = 20;
        machine.WriteWord(0xDFF09A, 0x7FFF, ref cycle, write);
        var before = cycle;
        machine.WriteByte(0xDFF29A, 0x81, ref cycle, write);
        Assert.Equal(before + 2, cycle);
        Assert.Equal(0x0181, machine.ReadWord(0xDFF01C, ref cycle, read));
        Assert.Equal(0x0181, machine.ReadWord(0xDE021C, ref cycle, read));
        machine.WriteWord(0xC8029A, 0x0080, ref cycle, write);
        Assert.Equal(0x0101, machine.ReadWord(0xDFFE1C, ref cycle, read));
        machine.WriteWord(0xC0029A, 0x7FFF, ref cycle, write); // fitted slow RAM
        Assert.Equal(0x7FFF, machine.ReadWord(0xC0029A, ref cycle, read));
        Assert.Equal(0x0101, machine.ReadWord(0xDFF01C, ref cycle, read));
    }

    [Fact]
    public void GaryDualCiaWordStrobesBothLanesOnOnePeripheralEdge()
    {
        using var machine = new LightweightA500Machine();
        const M68kBusAccessKind write = M68kBusAccessKind.CpuDataWrite;
        const M68kBusAccessKind read = M68kBusAccessKind.CpuDataRead;
        long cycle = 0;
        machine.WriteByte(0xBFD200, 0x12, ref cycle, write);
        machine.WriteByte(0xBFE201, 0x34, ref cycle, write);
        Assert.Equal(0x1234, machine.ReadWord(0xBFC200, ref cycle, read));
        Assert.Equal(26, cycle);
        machine.WriteWord(0xBFC200, 0x5678, ref cycle, write);
        Assert.Equal(36, cycle);
        Assert.Equal(0x56, machine.ReadByte(0xBFD200, ref cycle, read));
        Assert.Equal(0x78, machine.ReadByte(0xBFE201, ref cycle, read));
        machine.WriteByte(0xBFC201, 0x9A, ref cycle, write);
        Assert.Equal(0x9A9A, machine.ReadWord(0xA002FE, ref cycle, read));
    }

    [Fact]
    public void ResetStartsAtDeterministic68000Loop()
    {
        using var machine = new LightweightA500Machine();

        Assert.Equal(0x1000u, machine.Cpu.ProgramCounter);
        Assert.Equal(MachineConstants.StackPointer, machine.Cpu.A[7]);
        Assert.Equal(0x2700, machine.Cpu.StatusRegister);
    }

    [Fact]
    public void FrameAdvancesOnePalFrameAndKeepsOutputBuffersStable()
    {
        using var machine = new LightweightA500Machine();
        var framebuffer = machine.Framebuffer;

        machine.ExecuteFrame();

        Assert.True(machine.Cycle >= 454L * 313);
        Assert.Equal(1, machine.CompletedFrames);
        Assert.Equal(0, machine.BeamLine);
        Assert.Equal(framebuffer.Length, machine.Framebuffer.Length);
        Assert.Equal(2 * (454L * 313 * 48_000 / 7_093_790), machine.AudioSamples.Length);
    }

    [Fact]
    public void StoppedCpuFastForwardsHardwareToFrameBoundary()
    {
        using var machine = new LightweightA500Machine();
        long cycle = 0;
        machine.WriteWord(0x1000, 0x4E72, ref cycle, Copper68k.M68kBusAccessKind.CpuDataWrite);
        machine.WriteWord(0x1002, 0x2700, ref cycle, Copper68k.M68kBusAccessKind.CpuDataWrite);
        machine.Reset();

        machine.ExecuteFrame();

        Assert.True(machine.Cpu.Stopped);
        Assert.Equal(454L * 313, machine.Cycle);
        Assert.Equal(machine.Cycle, machine.Cpu.Cycles);
        Assert.Equal(1, machine.CompletedFrames);
    }

    [Fact]
    public void Copper68kCanBatchAVisibleBusLoopWithoutAWindowAdapter()
    {
        var bus = new BareLoopBus();
        using var cpu = M68kCoreFactory.Default.Create(M68kCpuModel.M68000, bus);
        var boundary = new CountingBatchBoundary();
        cpu.Reset(0x1000, 0x7FFFC);

        var executed = ((IM68kBatchCore)cpu).ExecuteInstructions(
            1_000,
            20_000,
            boundary);

        Assert.Equal(1_000, executed);
        Assert.True(boundary.BatchCallbacks > 0);
        Assert.True(boundary.LargestBatch > 1);
        Assert.Equal(0x1000u, cpu.State.ProgramCounter);
    }

    [Fact]
    public void VisibleBusBatchMatchesScalarCpuStateAndFetchPhases()
    {
        var scalarBus = new BareLoopBus();
        var batchBus = new BareLoopBus();
        using var scalar = M68kCoreFactory.Default.Create(M68kCpuModel.M68000, scalarBus);
        using var batched = M68kCoreFactory.Default.Create(M68kCpuModel.M68000, batchBus);
        scalar.Reset(0x1000, 0x7FFFC);
        batched.Reset(0x1000, 0x7FFFC);

        for (var instruction = 0; instruction < 1_000; instruction++)
        {
            scalar.ExecuteInstruction();
        }

        var boundary = new CountingBatchBoundary();
        var executed = ((IM68kBatchCore)batched).ExecuteInstructions(
            1_000,
            20_000,
            boundary);

        Assert.Equal(1_000, executed);
        Assert.True(boundary.LargestBatch > 1);
        Assert.Equal(scalar.State.ProgramCounter, batched.State.ProgramCounter);
        Assert.Equal(scalar.State.StatusRegister, batched.State.StatusRegister);
        Assert.Equal(scalar.State.Cycles, batched.State.Cycles);
        Assert.Equal(scalar.State.LastOpcode, batched.State.LastOpcode);
        Assert.Equal(scalar.State.LastInstructionProgramCounter, batched.State.LastInstructionProgramCounter);
        Assert.Equal(scalar.State.D, batched.State.D);
        Assert.Equal(scalar.State.A, batched.State.A);
        Assert.Equal(
            ((IM68000PrefetchDiagnostics)scalar).CapturePrefetchDiagnosticState(),
            ((IM68000PrefetchDiagnostics)batched).CapturePrefetchDiagnosticState());
        Assert.Equal(scalarBus.Reads, batchBus.Reads);
    }

    [Fact]
    public void ConservativeLoopBatchMatchesScalarAcrossFrameBoundaries()
    {
        using var scalar = new LightweightA500Machine(
            configuration: null,
            enableConservativeCpuLoopBatch: false);
        using var batched = new LightweightA500Machine(
            configuration: null,
            enableConservativeCpuLoopBatch: true);

        for (var frame = 0; frame < 32; frame++)
        {
            scalar.ExecuteFrame();
            batched.ExecuteFrame();
        }

        Assert.Equal(scalar.Cycle, batched.Cycle);
        Assert.Equal(scalar.CompletedFrames, batched.CompletedFrames);
        Assert.Equal(scalar.BeamLine, batched.BeamLine);
        Assert.Equal(scalar.BeamColorClock, batched.BeamColorClock);
        Assert.Equal(scalar.Cpu.ProgramCounter, batched.Cpu.ProgramCounter);
        Assert.Equal(scalar.Cpu.StatusRegister, batched.Cpu.StatusRegister);
        Assert.Equal(scalar.Cpu.Cycles, batched.Cpu.Cycles);
        Assert.Equal(scalar.Cpu.LastOpcode, batched.Cpu.LastOpcode);
        Assert.Equal(scalar.Cpu.LastInstructionProgramCounter, batched.Cpu.LastInstructionProgramCounter);
        Assert.Equal(scalar.Cpu.D, batched.Cpu.D);
        Assert.Equal(scalar.Cpu.A, batched.Cpu.A);
        Assert.True(scalar.ChipRam.Span.SequenceEqual(batched.ChipRam.Span));
    }

    [Fact]
    public void ChipRamWordAccessUsesCanonicalSlotClock()
    {
        using var machine = new LightweightA500Machine();
        long cycle = 1;

        machine.WriteWord(0x20, 0x1234, ref cycle, Copper68k.M68kBusAccessKind.CpuDataWrite);
        var value = machine.ReadWord(0x20, ref cycle, Copper68k.M68kBusAccessKind.CpuDataRead);

        Assert.Equal((ushort)0x1234, value);
        Assert.Equal(8, cycle);
    }

    [Fact]
    public void MandatoryRefreshSlotsRepeatAtEveryRasterlineStart()
    {
        Assert.True(LightweightBusArbiter.IsMandatoryRefreshSlot(0));
        Assert.False(LightweightBusArbiter.IsMandatoryRefreshSlot(2));
        Assert.True(LightweightBusArbiter.IsMandatoryRefreshSlot(4));
        Assert.True(LightweightBusArbiter.IsMandatoryRefreshSlot(8));
        Assert.True(LightweightBusArbiter.IsMandatoryRefreshSlot(12));
        Assert.False(LightweightBusArbiter.IsMandatoryRefreshSlot(14));
        Assert.True(LightweightBusArbiter.IsMandatoryRefreshSlot(
            LightweightClock.CpuCyclesPerLine));
    }

    [Fact]
    public void CpuWordAtLineStartWaitsForRefreshAndCompletesOneSlotLater()
    {
        using var machine = new LightweightA500Machine();
        long cycle = LightweightClock.CpuCyclesPerLine;

        machine.WriteWord(0x20, 0xA55A, ref cycle, M68kBusAccessKind.CpuDataWrite);

        Assert.Equal(LightweightClock.CpuCyclesPerLine + 4, cycle);
    }

    [Fact]
    public void A500SlowRamUsesTheSameRefreshContendedAgnusBus()
    {
        using var machine = new LightweightA500Machine();
        long cycle = LightweightClock.CpuCyclesPerLine;

        machine.WriteWord(0x00C00000, 0x5AA5, ref cycle, M68kBusAccessKind.CpuDataWrite);

        Assert.Equal(LightweightClock.CpuCyclesPerLine + 4, cycle);
    }

    [Fact]
    public void CpuLongwordRetainsSeparatedPhysicalWordPhases()
    {
        using var machine = new LightweightA500Machine();
        long cycle = 0;

        machine.WriteLong(0x20, 0x12345678, ref cycle, M68kBusAccessKind.CpuDataWrite);

        Assert.Equal(8, cycle);
        cycle = 14;
        var value = machine.ReadLong(0x20, ref cycle, M68kBusAccessKind.CpuDataRead);
        Assert.Equal(0x12345678u, value);
        Assert.Equal(20, cycle);
    }

    [Theory]
    [InlineData(0x00BFFFFEu, false)]
    [InlineData(0x00BFFFFEu, true)]
    [InlineData(0x00DFFFFEu, false)]
    [InlineData(0x00DFFFFEu, true)]
    [InlineData(0x009FFFFEu, false)]
    [InlineData(0x009FFFFEu, true)]
    [InlineData(0x00BFEFFEu, false)]
    [InlineData(0x00BFEFFEu, true)]
    [InlineData(0x00FFFFFEu, false)]
    [InlineData(0x00FFFFFEu, true)]
    public void MixedBusLongwordMatchesTwoWordPhases(uint address, bool write)
    {
        using var scalar = new LightweightA500Machine();
        using var combined = new LightweightA500Machine();
        const long start = 20;
        const uint value = 0xA55A1234;
        var kind = write ? M68kBusAccessKind.CpuDataWrite : M68kBusAccessKind.CpuDataRead;
        uint secondAddress = (address + 2) & 0x00FF_FFFF;
        long wordCycle = start, longCycle = start;
        ushort high = TransferWord(scalar, address, (ushort)(value >> 16), ref wordCycle);
        var firstTiming = ((IM68000BusCycleTiming)scalar).GetM68000BusAccessTiming(
            address, M68kOperandSize.Word, kind, write, start, wordCycle);
        wordCycle = firstTiming.NextBusCycle;
        ushort low = TransferWord(scalar, secondAddress, (ushort)(value & 0xFFFF), ref wordCycle);
        var lastTiming = ((IM68000BusCycleTiming)scalar).GetM68000BusAccessTiming(
            secondAddress, M68kOperandSize.Word, kind, write, firstTiming.NextBusCycle, wordCycle);

        if (write)
            combined.WriteLong(address, value, ref longCycle, kind);
        else
            Assert.Equal(((uint)high << 16) | low, combined.ReadLong(address, ref longCycle, kind));

        var longTiming = ((IM68000BusCycleTiming)combined).GetM68000BusAccessTiming(
            address, M68kOperandSize.Long, kind, write, start, longCycle);
        Assert.Equal(wordCycle, longCycle);
        Assert.Equal(scalar.Cycle, combined.Cycle);
        Assert.Equal(lastTiming, longTiming);

        ushort TransferWord(LightweightA500Machine machine, uint location, ushort data, ref long cycle)
        {
            if (!write) return machine.ReadWord(location, ref cycle, kind);
            machine.WriteWord(location, data, ref cycle, kind);
            return 0;
        }
    }

    [Fact]
    public void CpuLongwordKeepsItsSecondPhaseAcrossLineAndFieldBoundaries()
    {
        using var machine = new LightweightA500Machine();
        long lineCycle = LightweightClock.CpuCyclesPerLine - 4;
        machine.WriteLong(0x20, 0xAABBCCDD, ref lineCycle, M68kBusAccessKind.CpuDataWrite);
        Assert.Equal(LightweightClock.CpuCyclesPerLine + 4, lineCycle);
        Assert.Equal(2, machine.BeamColorClock);

        long fieldCycle = LightweightClock.PalLongFieldCycles - 4;
        machine.WriteLong(0x24, 0x11223344, ref fieldCycle, M68kBusAccessKind.CpuDataWrite);

        Assert.Equal(LightweightClock.PalLongFieldCycles + 4, fieldCycle);
        Assert.Equal(1, machine.CompletedFrames);
        Assert.Equal(0x0020, machine.Intreq & 0x0020);
        Assert.Equal(0x11223344u,
            ((uint)machine.ChipRam.Span[0x24] << 24) |
            ((uint)machine.ChipRam.Span[0x25] << 16) |
            ((uint)machine.ChipRam.Span[0x26] << 8) |
            machine.ChipRam.Span[0x27]);
    }

    [Fact]
    public void RomWordDoesNotAcquireAnAgnusSlotWait()
    {
        using var machine = new LightweightA500Machine();
        var rom = new byte[0x40000];
        WriteLong(rom, 0, 0x0007FFF0);
        WriteLong(rom, 4, 0x00FC0100);
        rom[0x100] = 0x12;
        rom[0x101] = 0x34;
        machine.LoadKickstart(rom);
        long cycle = 17;

        var value = machine.ReadWord(0x00FC0100, ref cycle, M68kBusAccessKind.CpuInstructionFetch);

        Assert.Equal((ushort)0x1234, value);
        Assert.Equal(17, cycle);
        Assert.Equal(17, machine.Cycle);
    }

    [Theory]
    [InlineData(0x40000)]
    [InlineData(0x80000)]
    public void FixedExtensionRomMapsWithoutReplacingKickstartOrResetOverlay(int extensionBytes)
    {
        using var machine = new LightweightA500Machine();
        var kickstart = new byte[0x80000];
        WriteLong(kickstart, 0, 0x0007FFF0);
        WriteLong(kickstart, 4, 0x00F80100);
        kickstart[0x100] = 0x12; kickstart[0x101] = 0x34;
        machine.LoadKickstart(kickstart);
        var extension = new byte[extensionBytes];
        extension[0x100] = 0x56; extension[0x101] = 0x78;
        if (extensionBytes == 0x80000) { extension[0x60000] = 0x9A; extension[0x60001] = 0xBC; }
        machine.LoadExtensionRom(extension);
        long cycle = 17;

        Assert.Equal((ushort)0x5678, machine.ReadWord(0x00E00100, ref cycle, M68kBusAccessKind.CpuInstructionFetch));
        Assert.Equal((ushort)(extensionBytes == 0x80000 ? 0x9ABC : 0xFFFF),
            machine.ReadWord(0x00E60000, ref cycle, M68kBusAccessKind.CpuInstructionFetch));
        Assert.Equal((ushort)0x1234, machine.ReadWord(0x00F80100, ref cycle, M68kBusAccessKind.CpuInstructionFetch));
        Assert.Equal((ushort)0x0007, machine.ReadWord(0, ref cycle, M68kBusAccessKind.CpuDataRead));
        Assert.Equal(17, cycle);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, false)]
    [InlineData(2, false)]
    [InlineData(0, true)]
    [InlineData(1, true)]
    [InlineData(2, true)]
    public void NonContendedTransferStillAdvancesDevicesAcrossAField(int size, bool write)
    {
        using var machine = new LightweightA500Machine();
        long cycle = LightweightClock.PalLongFieldCycles + 5;
        const uint address = 0x00FC0100;
        if (write)
        {
            if (size == 0) machine.WriteByte(address, 0x12, ref cycle, M68kBusAccessKind.CpuDataWrite);
            else if (size == 1) machine.WriteWord(address, 0x1234, ref cycle, M68kBusAccessKind.CpuDataWrite);
            else machine.WriteLong(address, 0x12345678, ref cycle, M68kBusAccessKind.CpuDataWrite);
        }
        else
        {
            if (size == 0) Assert.Equal(0xFF, machine.ReadByte(address, ref cycle, M68kBusAccessKind.CpuDataRead));
            else if (size == 1) Assert.Equal(0xFFFF, machine.ReadWord(address, ref cycle, M68kBusAccessKind.CpuDataRead));
            else Assert.Equal(0xFFFFFFFFu, machine.ReadLong(address, ref cycle, M68kBusAccessKind.CpuDataRead));
        }

        Assert.Equal(LightweightClock.PalLongFieldCycles + 5, cycle);
        Assert.Equal(cycle, machine.Cycle);
        Assert.Equal(1, machine.CompletedFrames);
        Assert.Equal(0x0020, machine.Intreq & 0x0020);
        // A stale request cannot move the owner clock back or acquire an Agnus slot.
        cycle = 17;
        machine.ReadWord(address, ref cycle, M68kBusAccessKind.CpuDataRead);
        Assert.Equal(machine.Cycle, cycle);
        Assert.Equal(LightweightClock.PalLongFieldCycles + 5, cycle);
    }

    [Theory]
    [InlineData(LightweightAgnusModel.Mos8371, 512, 512)]
    [InlineData(LightweightAgnusModel.Mos8372A, 512, 512)]
    [InlineData(LightweightAgnusModel.Mos8372A, 1024, 0)]
    public void PalA500RomBootStartsShortUntilVposwSelectsLong(
        LightweightAgnusModel agnus, int chipRamKiB, int slowRamKiB)
    {
        using var machine = new LightweightA500Machine(new LightweightA500Configuration
        {
            AgnusModel = agnus,
            ChipRamBytes = chipRamKiB * 1024,
            SlowRamBytes = slowRamKiB * 1024
        });
        Assert.True(machine.IsLongField);
        var rom = new byte[0x40000];
        BinaryPrimitives.WriteUInt32BigEndian(rom, 0x00080000);
        BinaryPrimitives.WriteUInt32BigEndian(rom.AsSpan(4), 0x00FC0008);
        BinaryPrimitives.WriteUInt16BigEndian(rom.AsSpan(8), 0x60FE);
        machine.LoadKickstart(rom);

        Assert.False(machine.IsLongField);
        Assert.Equal(LightweightClock.PalShortFieldCycles, machine.NextFrameCycle);
        machine.AdvanceHardwareTo(LightweightClock.PalShortFieldCycles);
        Assert.False(machine.IsLongField);
        Assert.Equal(1, machine.CompletedFrames);

        var cycle = machine.Cycle;
        machine.WriteWord(LightweightA500Machine.CustomBase + LightweightRegisters.Vposw,
            0x8000, ref cycle, M68kBusAccessKind.CpuDataWrite);
        Assert.True(machine.IsLongField);
        Assert.Equal(LightweightClock.PalShortFieldCycles + LightweightClock.PalLongFieldCycles,
            machine.NextFrameCycle);

        machine.Reset();
        Assert.False(machine.IsLongField);
        Assert.Equal(LightweightClock.PalShortFieldCycles, machine.NextFrameCycle);
    }

    [Fact]
    public void VposwSelectsA312LineShortFieldWithoutInventedAlternation()
    {
        using var machine = new LightweightA500Machine();
        Assert.True(machine.IsLongField);
        long cycle = 16;

        machine.WriteWord(
            LightweightA500Machine.CustomBase + LightweightRegisters.Vposw,
            0,
            ref cycle,
            M68kBusAccessKind.CpuDataWrite);
        machine.AdvanceHardwareTo(LightweightClock.PalShortFieldCycles);

        Assert.False(machine.IsLongField);
        Assert.Equal(LightweightClock.PalShortFieldLines, machine.LinesThisField);
        Assert.Equal(1, machine.CompletedFrames);
        Assert.Equal(0, machine.BeamLine);
        Assert.Equal(LightweightClock.PalShortFieldCycles, machine.Cycle);
    }

    [Fact]
    public void LateVposwShortFieldSelectionCannotMoveFrameBoundaryBackwards()
    {
        using var machine = new LightweightA500Machine();
        var lateCycle = (454L * 312) + 20;
        machine.AdvanceHardwareTo(lateCycle);
        machine.Cpu.Cycles = lateCycle;

        machine.WriteWord(
            LightweightA500Machine.CustomBase + LightweightRegisters.Vposw,
            0,
            ref lateCycle,
            M68kBusAccessKind.CpuDataWrite);

        Assert.False(machine.IsLongField);
        Assert.Equal(454L * 313, machine.NextFrameCycle);

        machine.Cpu.Cycles = lateCycle;
        machine.Cpu.Stopped = true;
        machine.ExecuteFrame();

        Assert.Equal(454L * 313, machine.Cycle);
        Assert.Equal(1, machine.CompletedFrames);
        Assert.Equal(454L * (313 + 312), machine.NextFrameCycle);
    }

    [Fact]
    public void BeamRegistersExposeLofVerticalBitAndGrantedHorizontalPhase()
    {
        using var machine = new LightweightA500Machine();
        var beamCycle = 300L * LightweightClock.CpuCyclesPerLine + 40;
        machine.AdvanceHardwareTo(beamCycle);
        long cycle = beamCycle;

        var vposr = machine.ReadWord(
            LightweightA500Machine.CustomBase + LightweightRegisters.Vposr,
            ref cycle,
            M68kBusAccessKind.CpuDataRead);
        var vhposr = machine.ReadWord(
            LightweightA500Machine.CustomBase + LightweightRegisters.Vhposr,
            ref cycle,
            M68kBusAccessKind.CpuDataRead);

        Assert.Equal(0x8001, vposr);
        Assert.Equal(300 & 0xFF, vhposr >> 8);
        // VHPOSR exposes the external counter four CCKs ahead of the internal
        // granted slot coordinate. The second read grants at h21.
        Assert.Equal(25, vhposr & 0xFF);
    }

    [Fact]
    public void VerticalBlankLatchesOneColorClockAfterFrameStart()
    {
        using var machine = new LightweightA500Machine();
        long cycle = 16;
        machine.WriteWord(
            LightweightA500Machine.CustomBase + LightweightRegisters.IntenaWrite,
            0xC020,
            ref cycle,
            M68kBusAccessKind.CpuDataWrite);

        machine.AdvanceHardwareTo(LightweightClock.PalLongFieldCycles + 1);
        Assert.Equal(0, machine.Intreq & 0x0020);
        Assert.Equal(0, machine.InterruptPinLevel);

        machine.AdvanceHardwareTo(LightweightClock.PalLongFieldCycles + 2);
        Assert.Equal(0x0020, machine.Intreq & 0x0020);
        Assert.Equal(3, machine.InterruptPinLevel);
        Assert.Equal(
            LightweightClock.PalLongFieldCycles + 2,
            machine.InterruptPinChangeCycle);
    }

    [Fact]
    public void SoftwareInterruptSetAndClearUseOneColorClockVisibilityDelay()
    {
        using var machine = new LightweightA500Machine();
        long cycle = 16;
        machine.WriteWord(
            LightweightA500Machine.CustomBase + LightweightRegisters.IntenaWrite,
            0xC020,
            ref cycle,
            M68kBusAccessKind.CpuDataWrite);
        machine.WriteWord(
            LightweightA500Machine.CustomBase + LightweightRegisters.IntreqWrite,
            0x8020,
            ref cycle,
            M68kBusAccessKind.CpuDataWrite);

        Assert.Equal(3, machine.InterruptPinLevel);
        var assertedCycle = machine.InterruptPinChangeCycle;
        machine.WriteWord(
            LightweightA500Machine.CustomBase + LightweightRegisters.IntreqWrite,
            0x0020,
            ref cycle,
            M68kBusAccessKind.CpuDataWrite);

        Assert.Equal(0, machine.InterruptPinLevel);
        Assert.Equal(assertedCycle + 2, machine.InterruptPinChangeCycle);
    }

    [Fact]
    public void VerticalBlankWakesStopped68000ThroughLevel3Autovector()
    {
        using var machine = new LightweightA500Machine();
        long setupCycle = 0;
        machine.WriteWord(0x1000, 0x4E72, ref setupCycle, M68kBusAccessKind.CpuDataWrite);
        machine.WriteWord(0x1002, 0x2000, ref setupCycle, M68kBusAccessKind.CpuDataWrite);
        machine.WriteLong(0x006C, 0x00001100, ref setupCycle, M68kBusAccessKind.CpuDataWrite);
        machine.WriteWord(0x1100, 0x4E71, ref setupCycle, M68kBusAccessKind.CpuDataWrite);
        machine.WriteWord(0x1102, 0x60FC, ref setupCycle, M68kBusAccessKind.CpuDataWrite);
        machine.Reset();

        long cycle = machine.Cpu.Cycles;
        machine.WriteWord(
            LightweightA500Machine.CustomBase + LightweightRegisters.IntenaWrite,
            0xC020,
            ref cycle,
            M68kBusAccessKind.CpuDataWrite);
        machine.Cpu.Cycles = cycle;

        machine.ExecuteFrame();
        Assert.True(machine.Cpu.Stopped);

        machine.ExecuteFrame();

        Assert.False(machine.Cpu.Stopped);
        Assert.Equal(3, (machine.Cpu.StatusRegister >> 8) & 7);
        Assert.True(machine.Cpu.A[7] < MachineConstants.StackPointer);
        Assert.InRange(machine.Cpu.ProgramCounter, 0x1100u, 0x1104u);
    }

    [Fact]
    public void Running68000AcceptsVisibleInterruptAtAnInstructionBoundary()
    {
        using var machine = new LightweightA500Machine();
        long setupCycle = 0;
        machine.WriteLong(0x006C, 0x00001100, ref setupCycle, M68kBusAccessKind.CpuDataWrite);
        machine.WriteWord(0x1100, 0x4E71, ref setupCycle, M68kBusAccessKind.CpuDataWrite);
        machine.WriteWord(0x1102, 0x60FC, ref setupCycle, M68kBusAccessKind.CpuDataWrite);
        machine.Reset();
        machine.Cpu.StatusRegister = 0x2000;
        long cycle = machine.Cpu.Cycles;
        machine.WriteWord(
            LightweightA500Machine.CustomBase + LightweightRegisters.IntenaWrite,
            0xC020,
            ref cycle,
            M68kBusAccessKind.CpuDataWrite);
        machine.WriteWord(
            LightweightA500Machine.CustomBase + LightweightRegisters.IntreqWrite,
            0x8020,
            ref cycle,
            M68kBusAccessKind.CpuDataWrite);
        machine.Cpu.Cycles = cycle;

        machine.ExecuteFrame();

        Assert.Equal(3, (machine.Cpu.StatusRegister >> 8) & 7);
        Assert.True(machine.Cpu.A[7] < MachineConstants.StackPointer);
        Assert.InRange(machine.Cpu.ProgramCounter, 0x1100u, 0x1104u);
    }

    [Fact]
    public void UnsupportedFeaturesAreReportedWithoutLegacyDelegation()
    {
        using var machine = new LightweightA500Machine();

        Assert.Contains("AGA CPU/Copper page-mode sprite bus residue and A2024 external scan-converter", LightweightA500Machine.UnsupportedFeatures);
        Assert.False(machine.IsAdfMounted);
    }

    [Fact]
    public void Native256KiBKickstartMapsAtUpperRomWindowAndOverlayVectors()
    {
        using var machine = new LightweightA500Machine();
        var rom = new byte[0x40000];
        WriteLong(rom, 0, 0x0007FFF0);
        WriteLong(rom, 4, 0x00FC0100);

        machine.LoadKickstart(rom);

        Assert.Equal(0x00FC0100u, machine.Cpu.ProgramCounter);
        Assert.Equal(0x0007FFF0u, machine.Cpu.A[7]);
    }

    [Fact]
    public void DmaconUsesHardwareSetClearSemantics()
    {
        using var machine = new LightweightA500Machine();
        long cycle = 0;

        machine.WriteWord(LightweightA500Machine.CustomBase + 0x096, 0x8201, ref cycle, Copper68k.M68kBusAccessKind.CpuDataWrite);
        Assert.Equal((ushort)0x2201, machine.ReadWord(LightweightA500Machine.CustomBase + 0x002, ref cycle, Copper68k.M68kBusAccessKind.CpuDataRead));

        machine.WriteWord(LightweightA500Machine.CustomBase + 0x096, 0x0001, ref cycle, Copper68k.M68kBusAccessKind.CpuDataWrite);
        Assert.Equal((ushort)0x2200, machine.ReadWord(LightweightA500Machine.CustomBase + 0x002, ref cycle, Copper68k.M68kBusAccessKind.CpuDataRead));
    }

    [Fact]
    public void SetClearRegistersDoNotStoreWriteOnlyOrReservedBits()
    {
        var registers = new LightweightRegisters();

        registers.Write(LightweightRegisters.DmaconWrite, 0xFFFF);
        registers.Write(LightweightRegisters.IntenaWrite, 0xFFFF);
        registers.Write(LightweightRegisters.IntreqWrite, 0xFFFF);

        Assert.Equal(0x07FF, registers.Dmacon);
        Assert.Equal(0x7FFF, registers.Intena);
        Assert.Equal(0x7FFF, registers.Intreq);
    }

    [Fact]
    public void CiaAOverlayControlHandsLowMemoryBackToChipRam()
    {
        using var machine = new LightweightA500Machine();
        var rom = new byte[0x40000];
        WriteLong(rom, 0, 0x0007FFF0);
        WriteLong(rom, 4, 0x00FC0100);
        machine.LoadKickstart(rom);
        Assert.True(machine.RomOverlayEnabled);

        long cycle = 0;
        machine.WriteByte(LightweightA500Machine.CiaABase + 0x201, 0x01, ref cycle, Copper68k.M68kBusAccessKind.CpuDataWrite);
        machine.WriteByte(LightweightA500Machine.CiaABase + 1, 0, ref cycle, Copper68k.M68kBusAccessKind.CpuDataWrite);

        Assert.False(machine.RomOverlayEnabled);
    }

    [Fact]
    public void CiaAResetStateKeepsBootOverlayUntilFirstPortWrite()
    {
        using var machine = new LightweightA500Machine();
        var rom = new byte[0x40000];
        WriteLong(rom, 0, 0x0007FFF0);
        WriteLong(rom, 4, 0x00FC0100);
        machine.LoadKickstart(rom);
        long cycle = 0;

        Assert.Equal(
            0xFC,
            machine.ReadByte(
                LightweightA500Machine.CiaABase + 1,
                ref cycle,
                M68kBusAccessKind.CpuDataRead));
        Assert.Equal(
            0x03,
            machine.ReadByte(
                LightweightA500Machine.CiaABase + 0x201,
                ref cycle,
                M68kBusAccessKind.CpuDataRead));
        Assert.True(machine.RomOverlayEnabled);

        machine.WriteByte(
            LightweightA500Machine.CiaABase + 1,
            0,
            ref cycle,
            M68kBusAccessKind.CpuDataWrite);
        Assert.False(machine.RomOverlayEnabled);
    }

    [Fact]
    public void CiaCpuAccessesStrobeOnThePeripheralGridBeforeTheBusCycleEnds()
    {
        using var machine = new LightweightA500Machine();
        long cycle = 0;

        machine.WriteByte(
            LightweightA500Machine.CiaBBase,
            0x5A,
            ref cycle,
            M68kBusAccessKind.CpuDataWrite);
        Assert.Equal(6, cycle);
        var timing = (IM68000BusCycleTiming)machine;
        var writeTiming = timing.GetM68000BusAccessTiming(LightweightA500Machine.CiaBBase,
            M68kOperandSize.Byte, M68kBusAccessKind.CpuDataWrite, true, 0, cycle);
        Assert.Equal(new M68000BusAccessTiming(12, 12), writeTiming);
        var value = machine.ReadByte(
            LightweightA500Machine.CiaBBase,
            ref cycle,
            M68kBusAccessKind.CpuDataRead);

        // DDRB is still input, so external pull-ups are observed rather than
        // the written latch.
        Assert.Equal(0xFF, value);
        Assert.Equal(16, cycle);
        var readTiming = timing.GetM68000BusAccessTiming(LightweightA500Machine.CiaBBase,
            M68kOperandSize.Byte, M68kBusAccessKind.CpuDataRead, false, 12, cycle);
        Assert.Equal(new M68000BusAccessTiming(22, 22), readTiming);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CiaInterruptReadAtPeripheralEdgeObservesThenClearsUnderflow(bool wordAccess)
    {
        using var machine = new LightweightA500Machine();
        long cycle = 0;
        machine.WriteByte(0x00BFD400, 3, ref cycle, M68kBusAccessKind.CpuDataWrite);
        machine.WriteByte(0x00BFD500, 0, ref cycle, M68kBusAccessKind.CpuDataWrite);
        machine.WriteByte(0x00BFDD00, 0x81, ref cycle, M68kBusAccessKind.CpuDataWrite);
        machine.WriteByte(0x00BFDE00, 0x11, ref cycle, M68kBusAccessKind.CpuDataWrite);
        Assert.Equal(106, machine.NextCiaInterruptCycle);

        cycle = 99;
        var value = wordAccess
            ? machine.ReadWord(0x00BFDD00, ref cycle, M68kBusAccessKind.CpuDataRead)
            : machine.ReadByte(0x00BFDD00, ref cycle, M68kBusAccessKind.CpuDataRead);

        Assert.Equal(wordAccess ? 0x81FF : 0x81, value);
        Assert.Equal(106, cycle);
        Assert.Equal(cycle, machine.Cycle);
        Assert.Equal(0, machine.CiaBPendingInterrupts);
        Assert.Equal(0, machine.Intreq & 0x2000);
        machine.AdvanceHardwareTo(108);
        Assert.Equal(0x2000, machine.Intreq & 0x2000);
    }

    [Theory]
    [InlineData(22, 32)]
    [InlineData(23, 42)]
    public void Ec020OnGaryKeepsTheClassicCiaPhaseAndCompletesTheDataCycle(long cycle, long completion)
    {
        using var machine = new LightweightA500Machine(new LightweightA500Configuration
        {
            CpuModel = Copper68k.M68kCpuModel.M68EC020
        });
        var bus = new LightweightAcceleratorBus(machine, machine.CpuModel);
        bus.WriteWord(0xBFC300, 0x1234, ref cycle, Copper68k.M68kBusAccessKind.CpuDataWrite);
        Assert.Equal(completion, cycle);
        Assert.Equal(0x1234, bus.ReadWord(0xBFC300, ref cycle, Copper68k.M68kBusAccessKind.CpuDataRead));
        Assert.Equal(completion + 10, cycle);
        Assert.Equal(cycle, machine.Cycle);
    }

    [Fact]
    public void WritesToAnUnconnectedCiaByteLaneDoNotReachTheChip()
    {
        using var machine = new LightweightA500Machine();
        long cycle = 0;
        machine.WriteByte(
            LightweightA500Machine.CiaABase,
            1,
            ref cycle,
            M68kBusAccessKind.CpuDataWrite);
        Assert.Equal(0, cycle);

        machine.WriteByte(
            LightweightA500Machine.CiaBBase + 1,
            1,
            ref cycle,
            M68kBusAccessKind.CpuDataWrite);
        Assert.Equal(0, cycle);

        var pra = machine.ReadByte(
            LightweightA500Machine.CiaABase + 1,
            ref cycle,
            M68kBusAccessKind.CpuDataRead);
        Assert.Equal(0xFC, pra);
        Assert.Equal(6, cycle);
    }

    [Theory]
    [InlineData(0x01, 60)]
    [InlineData(0x11, 70)]
    [InlineData(0x19, 70)]
    public void CiaBTimerAPublishesIcrBeforePaulaLatchesItsRequest(byte control, int publicationDelay)
    {
        using var machine = new LightweightA500Machine();
        long cycle = 0;
        machine.WriteWord(
            LightweightA500Machine.CustomBase + LightweightRegisters.IntenaWrite,
            0xE000,
            ref cycle,
            M68kBusAccessKind.CpuDataWrite);
        machine.WriteByte(0x00BFD400, 0x03, ref cycle, M68kBusAccessKind.CpuDataWrite);
        machine.WriteByte(0x00BFD500, 0x00, ref cycle, M68kBusAccessKind.CpuDataWrite);
        machine.WriteByte(0x00BFDD00, 0x81, ref cycle, M68kBusAccessKind.CpuDataWrite);
        machine.WriteByte(0x00BFDE00, control, ref cycle, M68kBusAccessKind.CpuDataWrite);

        Assert.Equal(46, cycle);
        var publication = cycle + publicationDelay;
        Assert.Equal(publication, machine.NextCiaInterruptCycle);
        machine.AdvanceHardwareTo(publication - 1);
        Assert.Equal(0, machine.CiaBPendingInterrupts);
        Assert.Equal(0, machine.Intreq & 0x2000);

        machine.AdvanceHardwareTo(publication);
        Assert.Equal(0, machine.Intreq & 0x2000);
        Assert.Equal(LightweightCia.TimerAInterrupt, machine.CiaBPendingInterrupts);
        Assert.Equal(0, machine.InterruptPinLevel);

        machine.AdvanceHardwareTo(publication + 1);
        Assert.Equal(0, machine.InterruptPinLevel);
        machine.AdvanceHardwareTo(publication + 2);
        Assert.Equal(0x2000, machine.Intreq & 0x2000);
        Assert.Equal(6, machine.InterruptPinLevel);
        Assert.Equal(publication + 2, machine.InterruptPinChangeCycle);
    }

    [Fact]
    public void CiaTimerBCanCountTimerAUnderflowsWithoutAnEventQueue()
    {
        var cia = new LightweightCia();
        cia.Reset();
        cia.WriteRegister(0x04, 1, 0, out _);
        cia.WriteRegister(0x05, 0, 0, out _);
        cia.WriteRegister(0x06, 2, 0, out _);
        cia.WriteRegister(0x07, 0, 0, out _);
        cia.WriteRegister(0x0D, 0x82, 0, out _);
        cia.WriteRegister(0x0E, 0x11, 0, out _);
        cia.WriteRegister(0x0F, 0x51, 0, out _);

        Assert.Equal(60, cia.GetNextActiveInterruptCycle());
        Assert.Equal(long.MaxValue, cia.AdvanceTo(59));
        Assert.Equal(60, cia.AdvanceTo(60));
        Assert.Equal(
            LightweightCia.TimerBInterrupt,
            cia.PendingInterrupts & LightweightCia.TimerBInterrupt);

        var icr = cia.ReadRegister(0x0D, 0xFF, 60, out _);
        Assert.Equal(0x83, icr);
        Assert.Equal(0, cia.PendingInterrupts);
    }

    [Fact]
    public void CiaTimerBRetainsItsPhaseWhenSwitchingFromTimerAToCpuTicks()
    {
        var cia = new LightweightCia();
        cia.Reset();
        cia.WriteRegister(0x04, 1, 0, out _);
        cia.WriteRegister(0x05, 0, 0, out _);
        cia.WriteRegister(0x06, 5, 0, out _);
        cia.WriteRegister(0x07, 0, 0, out _);
        cia.WriteRegister(0x0D, 0x82, 0, out _);
        cia.WriteRegister(0x0E, 0x11, 0, out _);
        cia.WriteRegister(0x0F, 0x51, 0, out _);

        cia.WriteRegister(0x0F, 0x01, 60, out _);

        Assert.Equal(3, cia.TimerBCounter);
        Assert.Equal(100, cia.GetNextActiveInterruptCycle());
    }

    [Fact]
    public void CiaOneShotTimerStopsAfterItsFirstUnderflow()
    {
        var cia = new LightweightCia();
        cia.Reset();
        cia.WriteRegister(0x04, 2, 0, out _);
        cia.WriteRegister(0x05, 0, 0, out _);
        cia.WriteRegister(0x0D, 0x81, 0, out _);
        cia.WriteRegister(0x0E, 0x19, 0, out _);

        Assert.Equal(60, cia.GetNextActiveInterruptCycle());
        Assert.Equal(60, cia.AdvanceTo(100));
        Assert.Equal(0, cia.ReadRegister(0x0E, 0xFF, 100, out _) & 1);
        Assert.Equal(long.MaxValue, cia.GetNextActiveInterruptCycle());
    }

    private static void WriteLong(Span<byte> bytes, int offset, uint value)
    {
        bytes[offset] = (byte)(value >> 24);
        bytes[offset + 1] = (byte)(value >> 16);
        bytes[offset + 2] = (byte)(value >> 8);
        bytes[offset + 3] = (byte)value;
    }

    private static class MachineConstants
    {
        internal const uint StackPointer = 512u * 1024u - 4;
    }

    private sealed class BareLoopBus : IM68kBus
    {
        internal List<(uint Address, long Cycle, M68kBusAccessKind Kind)> Reads { get; } = [];

        public byte ReadByte(uint address, ref long cycle, M68kBusAccessKind accessKind)
        {
            var word = ReadWord(address & ~1u, ref cycle, accessKind);
            return (address & 1) == 0 ? (byte)(word >> 8) : (byte)word;
        }

        public ushort ReadWord(uint address, ref long cycle, M68kBusAccessKind accessKind)
        {
            Reads.Add((address, cycle, accessKind));
            return address switch
            {
                0x1000 => 0x4E71,
                0x1002 => 0x60FC,
                _ => 0
            };
        }

        public uint ReadLong(uint address, ref long cycle, M68kBusAccessKind accessKind)
            => ((uint)ReadWord(address, ref cycle, accessKind) << 16) |
                ReadWord(address + 2, ref cycle, accessKind);

        public void WriteByte(uint address, byte value, ref long cycle, M68kBusAccessKind accessKind)
        {
        }

        public void WriteWord(uint address, ushort value, ref long cycle, M68kBusAccessKind accessKind)
        {
        }

        public void WriteLong(uint address, uint value, ref long cycle, M68kBusAccessKind accessKind)
        {
        }

        public void ResetExternalDevices(long cycle)
        {
        }
    }

    private sealed class CountingBatchBoundary :
        IM68kInstructionBoundary,
        IM68kConservativeBusAccessBatchBoundary
    {
        internal int BatchCallbacks { get; private set; }
        internal int LargestBatch { get; private set; }

        public bool BeforeInstruction() => true;

        public void AfterInstruction(long previousCycle, long currentCycle)
        {
        }

        public bool TryBeginBusAccessTraceBatch(
            M68kCpuState state,
            long targetCycle,
            out long batchTargetCycle)
        {
            batchTargetCycle = targetCycle;
            return true;
        }

        public void AfterBusAccessTraceBatch(
            long previousCycle,
            long currentCycle,
            int instructionCount)
        {
            BatchCallbacks++;
            LargestBatch = Math.Max(LargestBatch, instructionCount);
        }
    }
}
