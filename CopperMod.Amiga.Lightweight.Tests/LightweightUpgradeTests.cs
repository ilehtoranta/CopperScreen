using System.Buffers.Binary;
using Copper68k;
using Xunit;

namespace CopperMod.Amiga.Lightweight.Tests;

public sealed class LightweightUpgradeTests
{
    private const M68kBusAccessKind Read = M68kBusAccessKind.CpuDataRead, Write = M68kBusAccessKind.CpuDataWrite;
    private static LightweightA500Configuration Configuration(M68kCpuModel cpu, bool aga, int fast = 16 * 1048576, bool jit = false)
        => new() { CpuModel = cpu, CpuExecutionMode = jit ? M68kExecutionMode.Jit : M68kExecutionMode.Interpreter,
            AgnusModel = aga ? LightweightAgnusModel.Mos8374Alice : LightweightAgnusModel.Mos8371,
            DeniseModel = aga ? LightweightDeniseModel.Lisa4203 : LightweightDeniseModel.Mos8362,
            ChipRamBytes = aga ? 2097152 : 524288, SlowRamBytes = aga ? 0 : 524288, FastRamBytes = fast };

    [Theory]
    [InlineData(M68kCpuModel.M68020, false)] [InlineData(M68kCpuModel.M68030, false)] [InlineData(M68kCpuModel.M68040, false)]
    [InlineData(M68kCpuModel.M68020, true)] [InlineData(M68kCpuModel.M68030, true)] [InlineData(M68kCpuModel.M68040, true)]
    public void Full32BitCpuConfiguresHighRamWithoutMotherboardAliases(M68kCpuModel cpu, bool aga)
    {
        using var m = new LightweightA500Machine(Configuration(cpu, aga));
        var bus = new LightweightAcceleratorBus(m, cpu); long cycle = 0;
        var originalChipWord = m.ReadChipWordDma(0);
        Assert.Equal(0xA0, bus.ReadByte(0xFF000000, ref cycle, Read));
        Assert.Equal(0xA0, bus.ReadByte(0xE80000, ref cycle, Read));
        Assert.Equal(0xCF, bus.ReadByte(0xFF000008, ref cycle, Read));
        bus.WriteLong(0x40000000, 0x12345678, ref cycle, Write);
        Assert.Equal(uint.MaxValue, bus.ReadLong(0x40000000, ref cycle, Read));
        bus.WriteWord(0xFF000044, 0x4000, ref cycle, Write);
        Assert.Equal(0x40000000u, m.FastRamBase);
        var end = 0x40000000u + (uint)m.FastRam.Length;
        bus.WriteLong(0x40000001, 0x12345678, ref cycle, Write);
        bus.WriteLong(end - 4, 0xABCDEF12, ref cycle, Write);
        Assert.Equal(0x12345678u, bus.ReadLong(0x40000001, ref cycle, Read));
        Assert.Equal(0xABCDEF12u, bus.ReadLong(end - 4, ref cycle, Read));
        Assert.Equal(0xEF12FFFFu, bus.ReadLong(end - 2, ref cycle, Read));
        Assert.Equal(originalChipWord, m.ReadChipWordDma(0));
        Assert.True(m.TryPeekInstructionWord(0x40000002, out var word)); Assert.Equal(0x3456, word);
        var before = cycle; bus.ReadLong(0x40FFFFFE, ref cycle, Read); Assert.Equal(cycle, m.Cycle);
        Assert.True(cycle > before);
        m.Reset(); Assert.Null(m.FastRamBase);
        bus.WriteByte(0xE80046, 0, ref cycle, Write); bus.WriteByte(0xE80044, 0x40, ref cycle, Write);
        bus.WriteByte(0xE8004A, 0, ref cycle, Write); bus.WriteByte(0xE80048, 0, ref cycle, Write);
        Assert.Equal(0x40000000u, m.FastRamBase);
        Assert.Equal(0xABCDEF12u, bus.ReadLong(end - 4, ref cycle, Read));
        m.ResetExternalDevices(m.Cycle); Assert.Null(m.FastRamBase);
    }

    [Theory]
    [InlineData(false, 0x40000)]
    [InlineData(true, 0x80000)]
    public void KickstartMirrorsAndOverlayAgreeForDataAndInstructionReads(bool aga, int romBytes)
    {
        using var m = new LightweightA500Machine(Configuration(M68kCpuModel.M68040, aga, fast: 0, jit: true));
        var rom = new byte[romBytes];
        uint entry = aga ? 0xA80100u : 0xE00100u;
        BinaryPrimitives.WriteUInt32BigEndian(rom.AsSpan(4), entry);
        BinaryPrimitives.WriteUInt32BigEndian(rom.AsSpan(0x400), 0x11223344);
        m.LoadKickstart(rom);
        Assert.Equal(entry, m.Cpu.ProgramCounter);
        long cycle = 0;
        void CheckRom(uint address, uint expected)
        {
            Assert.Equal(expected, m.ReadLong(address, ref cycle, Read));
            Assert.True(m.IsJitCodeAddress(address, 4, readOnly: true));
            Assert.Equal((ushort)(expected >> 16), m.ReadJitCodeWord(address));
        }
        m.WriteChipWordDma(0x400, 0xAABB);
        m.WriteLong(0x400, 0x55667788, ref cycle, Write);
        CheckRom(0x400, 0x11223344);
        CheckRom(0x180400, 0x11223344);
        Assert.Equal(0xAABB, m.ReadChipWordDma(0x400));
        CheckRom(0xF80400, 0x11223344);
        CheckRom(0xE00400, 0x11223344);
        if (aga)
        {
            CheckRom(0xA80400, 0x11223344);
            CheckRom(0xB00400, 0x11223344);
            var extension = new byte[0x80000];
            BinaryPrimitives.WriteUInt32BigEndian(extension.AsSpan(0x400), 0x98765432);
            m.LoadExtensionRom(extension);
            CheckRom(0xE00400, 0x98765432);
            CheckRom(0xB00400, 0x98765432);
        }
        else CheckRom(0xFC0400, 0x11223344);
        m.WriteByte(0xBFE001, 0, ref cycle, Write);
        Assert.False(m.IsJitCodeAddress(0x400, 4, readOnly: true));
        Assert.Equal(0xAABB, m.ReadWord(0x400, ref cycle, Read));
    }

    [Theory]
    [InlineData(M68kCpuModel.M68020, 1)]
    [InlineData(M68kCpuModel.M68030, 1)]
    [InlineData(M68kCpuModel.M68040, 1)]
    [InlineData(M68kCpuModel.M68040, 4)]
    [InlineData(M68kCpuModel.M68060, 1)]
    public void PublicBusAccessKeepsHighAddressesDistinctFromChipRam(M68kCpuModel cpu, int multiplier)
    {
        using var machine = new LightweightA500Machine(Configuration(cpu, aga: true, jit: multiplier > 1)
            with { CpuClockMultiplier = multiplier });
        long cycle = 20;
        machine.WriteWord(0xFF000044, 0x4000, ref cycle, Write);
        Assert.Equal(0x40000000u, machine.FastRamBase);
        const uint high = 0x40002000, low = 0x2000;
        machine.WriteLong(low, 0x11223344, ref cycle, Write);
        machine.WriteLong(high + 1, 0x55667788, ref cycle, Write);
        machine.WriteByte(high, 0xAA, ref cycle, Write);
        machine.WriteWord(high + 1, 0xBBCC, ref cycle, Write);
        Assert.Equal(0xAABBCC77u, machine.ReadLong(high, ref cycle, Read));
        Assert.Equal(0xBBCC, machine.ReadWord(high + 1, ref cycle, Read));
        Assert.Equal(0x88, machine.ReadByte(high + 4, ref cycle, Read));
        Assert.Equal(0xAABBCC77u, BinaryPrimitives.ReadUInt32BigEndian(machine.FastRam.Span[0x2000..]));
        Assert.Equal(0x11223344u, machine.ReadLong(low, ref cycle, Read));
        machine.WriteLong(0x50002000, uint.MaxValue, ref cycle, Write);
        Assert.Equal(uint.MaxValue, machine.ReadLong(0x50002000, ref cycle, Read));
        Assert.Equal(0x1122, machine.ReadChipWordDma(low));
        Assert.Equal(cycle, machine.Cycle);
    }

    [Theory]
    [InlineData(M68kCpuModel.M68000)] [InlineData(M68kCpuModel.M68010)] [InlineData(M68kCpuModel.M68EC020)]
    public void NarrowAddressCpuCannotFitHighRam(M68kCpuModel cpu)
        => Assert.Throws<ArgumentOutOfRangeException>(() => new LightweightA500Machine(Configuration(cpu, false)));

    [Fact]
    public void Aga68040JitDirectBusKeepsZorro3RamSeparateFromTimedMemory()
    {
        using var machine = new LightweightA500Machine(Configuration(M68kCpuModel.M68040, aga: true, jit: true));
        var kickstart = new byte[512 * 1024];
        BinaryPrimitives.WriteUInt16BigEndian(kickstart, 0x2345);
        machine.LoadKickstart(kickstart);
        IM68kBus bus = new LightweightAccelerated040Bus(machine);
        var direct = (IM68kJitFastMemoryBus)bus;
        const uint fast = 0x40000000;
        const uint rom = 0xF80000;
        long cycle = machine.Cycle;

        Assert.False(direct.TryGetJitZeroWaitReadMemory(fast, 4, out _, out _, out _));
        machine.WriteWord(0xFF000044, 0x4000, ref cycle, Write);
        Assert.Equal(fast, machine.FastRamBase);
        var before = cycle;
        bus.WriteLong(fast, 0x12345678, ref cycle, Write);
        Assert.Equal(0x12345678u, bus.ReadLong(fast, ref cycle, Read));
        Assert.Equal(before, cycle);
        Assert.Equal(before, machine.Cycle);

        Assert.False(direct.TryGetJitZeroWaitReadMemory(fast + 0x00FFFFFE, 4, out _, out _, out _));
        Assert.False(direct.TryGetJitZeroWaitReadMemory(rom, 4, out _, out _, out _));
        Assert.False(direct.TryGetJitZeroWaitReadMemory(0x1000, 4, out _, out _, out _));
        Assert.Equal(0x2345, bus.ReadWord(rom, ref cycle, Read));
        Assert.True(cycle > before);
        Assert.Equal(cycle, machine.Cycle);
    }

    [Theory]
    [InlineData(false)] [InlineData(true)]
    public void HighRamInstructionsExecuteAndJitInvalidatesModifiedCode(bool aga)
    {
        using var m = new LightweightA500Machine(Configuration(M68kCpuModel.M68040, aga, jit: true));
        var bus = new LightweightAcceleratorBus(m, M68kCpuModel.M68040); long cycle = 0;
        bus.WriteWord(0xFF000044, 0x4000, ref cycle, Write);
        bus.WriteLong(0x40000100, 0x70015280, ref cycle, Write); // MOVEQ #1,D0; ADDQ #1,D0
        bus.WriteWord(0x40000104, 0x60FC, ref cycle, Write);
        m.Cpu.ProgramCounter = 0x40000100; m.Cpu.CacheControlRegister = 0x8000;
        m.ExecuteFrame(); Assert.True(m.Cpu.D[0] > 1); Assert.True(m.JitStatistics!.Value.CompiledInstructions > 0);
        var generation = m.GetJitCodePageGeneration(0x40000100);
        bus.WriteWord(0x40000102, 0x5480, ref cycle, Write); // ADDQ #2,D0
        Assert.NotEqual(generation, m.GetJitCodePageGeneration(0x40000100));
        Assert.Equal(0x5480, m.ReadJitCodeWord(0x40000102));
        m.ExecuteFrame(); Assert.Null(m.UnsupportedActiveFeature);
        Assert.Equal(m.Cpu.Cycles, m.Cycle);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Adaptive040ClockIncreasesGuestWorkWithoutChangingRasterOrPcm(bool aga)
    {
        var config = Configuration(M68kCpuModel.M68040, aga, fast: 0, jit: true) with { CpuClockMultiplier = 8 };
        using var fixedClock = new LightweightA500Machine(config);
        using var adaptive = new LightweightA500Machine(config);
        var rom = new byte[512 * 1024];
        BinaryPrimitives.WriteUInt32BigEndian(rom.AsSpan(4), 0xF80100u);
        BinaryPrimitives.WriteUInt32BigEndian(rom.AsSpan(0x100), 0x528060FC); // ADDQ.L #1,D0; BRA.S back
        fixedClock.LoadKickstart(rom);
        adaptive.LoadKickstart(rom);

        foreach (var ratio in new[] { 8, 23, 3 })
        {
            var cpuAtChange = adaptive.Cpu.Cycles;
            var boardAtChange = adaptive.Cycle;
            var mappedAtChange = adaptive.ToBoardCycle(cpuAtChange);
            var fixedInstructions = fixedClock.Cpu.D[0];
            var adaptiveInstructions = adaptive.Cpu.D[0];
            adaptive.SetAcceleratedCpuClockMultiplier(ratio);
            Assert.Equal(cpuAtChange, adaptive.Cpu.Cycles);
            Assert.Equal(boardAtChange, adaptive.Cycle);
            Assert.Equal(mappedAtChange, adaptive.ToBoardCycle(cpuAtChange));
            Assert.Equal(ratio, adaptive.ToCpuCycle(boardAtChange + 1) - adaptive.ToCpuCycle(boardAtChange));

            fixedClock.ExecuteFrame();
            adaptive.ExecuteFrame();
            Assert.Equal(fixedClock.CompletedFrames, adaptive.CompletedFrames);
            Assert.Equal(fixedClock.NextFrameCycle, adaptive.NextFrameCycle);
            Assert.True(fixedClock.AudioSamples.Span.SequenceEqual(adaptive.AudioSamples.Span));
            var fixedWork = fixedClock.Cpu.D[0] - fixedInstructions;
            var adaptiveWork = adaptive.Cpu.D[0] - adaptiveInstructions;
            Assert.InRange((double)adaptiveWork / fixedWork, ratio / 8.0 - 0.01, ratio / 8.0 + 0.01);
        }

        adaptive.Reset();
        Assert.Equal(0, adaptive.ToCpuCycle(0));
        Assert.Equal(8, adaptive.ToCpuCycle(1));
        Assert.Equal(0, adaptive.Cycle);
    }

    [Fact]
    public void Adaptive040ClockRetainsSubcyclePhaseAndTimedBusAccesses()
    {
        var config = Configuration(M68kCpuModel.M68040, false, fast: 0, jit: true) with { CpuClockMultiplier = 8 };
        using var fixedClock = new LightweightA500Machine(config);
        using var adaptive = new LightweightA500Machine(config);
        fixedClock.AdvanceHardwareTo(200);
        adaptive.AdvanceHardwareTo(200);
        adaptive.Cpu.Cycles = adaptive.ToCpuCycle(200) + 6;
        adaptive.SetAcceleratedCpuClockMultiplier(13);
        Assert.Equal(9, adaptive.Cpu.Cycles - adaptive.ToCpuCycle(200));
        adaptive.SetAcceleratedCpuClockMultiplier(3);
        Assert.Equal(2, adaptive.Cpu.Cycles - adaptive.ToCpuCycle(200));
        Assert.Equal(201, adaptive.ToBoardCycle(adaptive.Cpu.Cycles + 1));

        var fixedCycle = fixedClock.ToCpuCycle(200);
        var adaptiveCycle = adaptive.Cpu.Cycles;
        IM68kBus fixedBus = new LightweightAccelerated040Bus(fixedClock);
        IM68kBus adaptiveBus = new LightweightAccelerated040Bus(adaptive);
        Assert.Equal(fixedBus.ReadWord(0xDFF006, ref fixedCycle, Read), adaptiveBus.ReadWord(0xDFF006, ref adaptiveCycle, Read));
        Assert.True(adaptive.Cycle > 200);
        Assert.Equal(fixedClock.Cycle, adaptive.Cycle);
        Assert.Equal(fixedClock.ToBoardCycle(fixedCycle), adaptive.ToBoardCycle(adaptiveCycle));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Adaptive040FallbackBudgetLowersClockWithinTheSameField(bool aga)
    {
        var config = Configuration(M68kCpuModel.M68040, aga, fast: 0, jit: true) with { CpuClockMultiplier = 8 };
        using var adaptive = new LightweightA500Machine(config);
        using var slow = new LightweightA500Machine(config with { CpuClockMultiplier = 2 });
        var rom = new byte[512 * 1024];
        BinaryPrimitives.WriteUInt32BigEndian(rom.AsSpan(4), 0xF80100u);
        // Enable transparent instruction translation to keep the loop in the
        // interpreter. ADDQ.L #1,D0; BRA.S back records the executed work.
        Convert.FromHexString("223C0000A0004E7B1004528060FC").CopyTo(rom, 0x100);
        foreach (var machine in new[] { adaptive, slow })
            machine.LoadKickstart(rom);

        slow.ExecuteFrame();
        Assert.True(adaptive.ExecuteFrameWithFallbackBudget(hostDeadline: 1, backoffMultiplier: 2));
        Assert.Equal(1, adaptive.CompletedFrames);
        Assert.Equal(slow.NextFrameCycle, adaptive.NextFrameCycle);
        Assert.Equal(2, adaptive.ToCpuCycle(adaptive.Cycle + 1) - adaptive.ToCpuCycle(adaptive.Cycle));
        Assert.InRange(adaptive.Cpu.D[0], 1u, slow.Cpu.D[0] - 1);
        Assert.True(slow.Framebuffer.Span.SequenceEqual(adaptive.Framebuffer.Span));
        Assert.True(slow.AudioSamples.Span.SequenceEqual(adaptive.AudioSamples.Span));

        adaptive.SetAcceleratedCpuClockMultiplier(8);
        adaptive.ExecuteFrame();
        Assert.Equal(2, adaptive.CompletedFrames);
        Assert.Equal(8, adaptive.ToCpuCycle(adaptive.Cycle + 1) - adaptive.ToCpuCycle(adaptive.Cycle));

        // A later field can need pacing even with the ratio already at 2×.
        adaptive.SetAcceleratedCpuClockMultiplier(2);
        var before = adaptive.Cpu.D[0];
        Assert.True(adaptive.ExecuteFrameWithFallbackBudget(hostDeadline: 1, backoffMultiplier: 2));
        Assert.Equal(3, adaptive.CompletedFrames);
        Assert.InRange(adaptive.Cpu.D[0] - before, 1u, slow.Cpu.D[0] - 1);
    }

    [Theory]
    [InlineData(false)] [InlineData(true)]
    public void StorageRequestsBuffersAndGuestGatewaysRetainFull32BitAddresses(bool aga)
    {
        var path = Path.Combine(Path.GetTempPath(), $"copperscreen-upgrade-{Guid.NewGuid():N}.hdf");
        try
        {
            CopperDisk.AmigaHardfile.CreateBlank(path, 32768);
            using var m = new LightweightA500Machine(Configuration(M68kCpuModel.M68040, aga, jit: true) with { Hardfiles = [new(0, path)] });
            var cpuBus = new LightweightAcceleratorBus(m, M68kCpuModel.M68040); long cycle = 0;
            cpuBus.WriteWord(0xFF000044, 0x4000, ref cycle, Write);
            var bus = m.HardfileBus!;
            const uint unit = 0x40001000, request = 0x40001100, buffer = 0x40002000;
            var data = Enumerable.Range(0, 512).Select(i => (byte)(i * 13)).ToArray();
            bus.CopperHdf.Hardfiles[0].Write(512, data);
            bus.WriteLong(unit, 0); bus.WriteLong(request + 24, unit);
            bus.WriteWord(request + 28, 2); bus.WriteLong(request + 36, 512);
            bus.WriteLong(request + 40, buffer); bus.WriteLong(request + 44, 512);
            _ = m.ReadJitCodeWord(buffer);
            var generation = m.GetJitCodePageGeneration(buffer);
            Assert.True(bus.CopperHdf.TryExecuteIoRequest(bus, request));
            Assert.Equal(0, bus.ReadByte(request + 31)); Assert.Equal(512u, bus.ReadLong(request + 32));
            Assert.Equal(data, m.FastRam.Span.Slice((int)(buffer - m.FastRamBase!.Value), 512).ToArray());
            Assert.NotEqual(generation, m.GetJitCodePageGeneration(buffer));
            bus.WriteWord(request + 28, 3); bus.WriteLong(request + 44, 1024);
            Assert.True(bus.CopperHdf.TryExecuteIoRequest(bus, request));
            Assert.Equal(data, bus.CopperHdf.Hardfiles[0].ReadBytes(1024, 512));

            const uint gateway = 0x40004000, program = 0x40003000;
            bus.RegisterHostGateway(gateway, state => state.D[1] = 0x76543210);
            bus.WriteWord(gateway + 6, 0x4E75); // RTS after the registered callback
            bus.WriteWord(program, 0x4EB9); bus.WriteLong(program + 2, gateway);
            bus.WriteWord(program + 6, 0x4E72); bus.WriteWord(program + 8, 0x2700);
            m.Cpu.ProgramCounter = program;
            m.ExecuteFrame();
            Assert.True(m.Cpu.Stopped); Assert.Equal(0x76543210u, m.Cpu.D[1]);
            Assert.Equal(m.Cpu.Cycles, m.Cycle);
        }
        finally { File.Delete(path); }
    }

    [Theory]
    [InlineData(16)] [InlineData(32)] [InlineData(64)] [InlineData(128)] [InlineData(256)] [InlineData(512)] [InlineData(1024)]
    public void ExtendedSizeTableCoversEveryImplementedBank(int mib)
    {
        var identity = new LightweightFastRam(mib * 1048576).Identity;
        Assert.Equal(AutoconfigBusKind.ZorroIII, identity.BusKind);
        Assert.Equal((byte)(0xA0 | System.Numerics.BitOperations.Log2((uint)mib) - 4), identity.Type);
        Assert.Equal(0x30, identity.Flags);
    }
}
