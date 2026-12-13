using System.Buffers.Binary;
using System.IO.Compression;
using Copper68k;
using Xunit;

namespace CopperMod.Amiga.Lightweight.Tests;

public sealed class LightweightCd32Tests
{
    private const M68kBusAccessKind Read = M68kBusAccessKind.CpuDataRead;
    private const M68kBusAccessKind Write = M68kBusAccessKind.CpuDataWrite;

    [Theory]
    [InlineData(LightweightCd32Region.Pal, 7_093_790, 142102)]
    [InlineData(LightweightCd32Region.Ntsc, 7_159_090, 119664)]
    public void RegionFitsTheBoardOscillatorAndCadence(LightweightCd32Region region, int frequency, long fieldCycles)
    {
        using var machine = new LightweightA500Machine(LightweightA500Configuration.CreateCd32(region));
        Assert.Equal(region, machine.Cd32Region);
        Assert.Equal(M68kCpuModel.M68EC020, machine.CpuModel);
        Assert.Equal(2 * 1024 * 1024, machine.ChipRam.Length);
        Assert.Equal(0, machine.FloppyDriveCount);
        Assert.False(machine.IsAdfMounted);
        Assert.Equal(frequency, machine.MotherboardClockHz);
        machine.AdvanceHardwareTo(fieldCycles - 1);
        Assert.Equal(0, machine.CompletedFrames);
        machine.AdvanceHardwareTo(fieldCycles);
        Assert.Equal(1, machine.CompletedFrames);
        Assert.Equal(fieldCycles * 48_000 / frequency * 2, machine.AudioSamples.Length);

        var cycle = machine.Cycle;
        machine.WriteWord(0xDFF1DC, 0x0020, ref cycle, Write);
        Assert.Equal(frequency, machine.MotherboardClockHz);
    }

    [Fact]
    public void NtscRomResetKeepsTheLongLineOnTheSameRasterAcrossFields()
    {
        using var machine = new LightweightA500Machine(
            LightweightA500Configuration.CreateCd32(LightweightCd32Region.Ntsc));
        var kickstart = new byte[512 * 1024];
        BinaryPrimitives.WriteUInt32BigEndian(kickstart, 0x001FF000);
        BinaryPrimitives.WriteUInt32BigEndian(kickstart.AsSpan(4), 0x00F80008);
        machine.LoadCd32RomBanks(kickstart, new byte[kickstart.Length]);

        const int twoLineCycles = (227 + 228) * LightweightClock.CpuCyclesPerColorClock;
        const int shortFieldCycles = 131 * twoLineCycles;
        machine.AdvanceHardwareTo(shortFieldCycles - LightweightClock.CpuCyclesPerColorClock);
        Assert.Equal(0, machine.CompletedFrames);
        Assert.Equal(261, machine.BeamLine);
        Assert.Equal(227, machine.BeamColorClock);

        machine.AdvanceHardwareTo(shortFieldCycles);
        Assert.Equal(1, machine.CompletedFrames);
        Assert.Equal(0, machine.BeamLine);
        Assert.Equal(227, machine.ColorClocksPerLine);
        machine.AdvanceHardwareTo(shortFieldCycles + 12 * twoLineCycles);
        Assert.Equal(24, machine.BeamLine);
        Assert.Equal(227, machine.ColorClocksPerLine);
        machine.AdvanceHardwareTo(machine.Cycle + 227 * LightweightClock.CpuCyclesPerColorClock);
        Assert.Equal(25, machine.BeamLine);
        Assert.Equal(228, machine.ColorClocksPerLine);
    }

    [Theory]
    [InlineData(0x400000u)]
    [InlineData(0xF00000u)]
    public void UnmappedFastPortUsesOneTransferPerAlignedLongword(uint address)
    {
        using var machine = Create();
        var bus = new LightweightAcceleratorBus(machine, machine.CpuModel);
        long cycle = 20;
        Assert.Equal(0xFFFF, bus.ReadWord(address, ref cycle, Read));
        Assert.Equal(22, cycle);
        bus.WriteLong(address, 0, ref cycle, Write);
        Assert.Equal(24, cycle);
        Assert.Equal(uint.MaxValue, bus.ReadLong(address + 1, ref cycle, Read));
        Assert.Equal(27, cycle);
        Assert.Equal(cycle, machine.Cycle);
    }

    [Fact]
    public void RomTransfersRoundOncePerOperandAndRespectThePortWidth()
    {
        using var machine = Create();
        var reset = new byte[512 * 1024];
        var extension = new byte[reset.Length];
        BinaryPrimitives.WriteUInt32BigEndian(reset, 0x001FF000);
        BinaryPrimitives.WriteUInt32BigEndian(reset.AsSpan(4), 0x00F80100);
        BinaryPrimitives.WriteUInt32BigEndian(reset.AsSpan(0x100), 0x12345678);
        BinaryPrimitives.WriteUInt32BigEndian(extension.AsSpan(0x100), 0x89ABCDEF);
        BinaryPrimitives.WriteUInt16BigEndian(reset.AsSpan(reset.Length - 2), 0xFACE);
        machine.LoadCd32RomBanks(reset, extension);
        var bus = new LightweightAcceleratorBus(machine, M68kCpuModel.M68EC020);
        long cycle = 20;
        Assert.Equal(0x12345678u, bus.ReadLong(0xF80100, ref cycle, M68kBusAccessKind.CpuInstructionFetch));
        Assert.Equal(23, cycle);
        Assert.Equal(0x89ABCDEFu, bus.ReadLong(0xE00100, ref cycle, Read));
        Assert.Equal(26, cycle);
        Assert.Equal(0xABCD, bus.ReadWord(0xE00101, ref cycle, Read));
        Assert.Equal(29, cycle);
        Assert.Equal(0x34567800u, bus.ReadLong(0xF80101, ref cycle, Read));
        Assert.Equal(34, cycle);
        Assert.Equal(0x34, bus.ReadByte(0xF80101, ref cycle, Read));
        Assert.Equal(36, cycle);
        bus.WriteLong(0xF80100, 0, ref cycle, Write);
        Assert.Equal(39, cycle);
        Assert.Equal(0x1234, bus.ReadWord(0xF80100, ref cycle, Read));
        Assert.Equal(41, cycle);
        Assert.Equal(0x12345678u, bus.ReadLong(0xA80100, ref cycle, Read));
        Assert.Equal(0x89ABCDEFu, bus.ReadLong(0xB00100, ref cycle, Read));
        Assert.Equal(0x12345678u, bus.ReadLong(0x000100, ref cycle, Read));
        Assert.Equal(47, cycle);
        Assert.Equal(0xFACE001Fu, bus.ReadLong(0xFFFFFE, ref cycle, Read));
        Assert.Equal(51, cycle);
        Assert.Equal(0x00FACE00u, bus.ReadLong(0xFFFFFD, ref cycle, Read));
        Assert.Equal(56, cycle);
        Assert.Equal(0xCE001FF0u, bus.ReadLong(0xFFFFFF, ref cycle, Read));
        Assert.Equal(60, cycle);
        Assert.Equal(cycle, machine.Cycle);
        bus.WriteByte(0xBFE001, 2, ref cycle, Write);
        Assert.False(machine.RomOverlayEnabled);
        bus.WriteLong(0x000100, 0xCAFEBABE, ref cycle, Write);
        Assert.Equal(0xCAFEBABEu, bus.ReadLong(0x000100, ref cycle, Read));
    }

    [Fact]
    public void BootstrapBanksMirrorAndFirstCiaAWriteReleasesTheOverlay()
    {
        using var machine = Create();
        var kickstart = new byte[512 * 1024];
        var extension = new byte[kickstart.Length];
        BinaryPrimitives.WriteUInt32BigEndian(kickstart, 0x0007FFF0);
        BinaryPrimitives.WriteUInt32BigEndian(kickstart.AsSpan(4), 0x00F80100);
        kickstart[0x100] = 0x12;
        extension[0x100] = 0x34;
        Assert.Throws<ArgumentException>(() => machine.LoadCd32Rom(kickstart, extension));
        machine.LoadCd32RomBanks(kickstart, extension);

        long cycle = 0;
        Assert.Equal(0x00F80100u, machine.Cpu.ProgramCounter);
        Assert.Equal(0x1200, machine.ReadWord(0x080100, ref cycle, Read));
        Assert.Equal(0x1200, machine.ReadWord(0xA80100, ref cycle, Read));
        Assert.Equal(0x3400, machine.ReadWord(0xB00100, ref cycle, Read));
        Assert.Equal(0x3400, machine.ReadWord(0xE00100, ref cycle, Read));
        machine.WriteByte(0xBFE401, 0xFF, ref cycle, Write);
        Assert.False(machine.RomOverlayEnabled);
        machine.WriteByte(0xBFE001, 0xFF, ref cycle, Write);
        Assert.False(machine.RomOverlayEnabled);
        machine.WriteWord(0x080100, 0xABCD, ref cycle, Write);
        Assert.Equal(0xABCD, machine.ReadWord(0x080100, ref cycle, Read));
    }

    [Fact]
    public void CopperStartFullBanksLoadByLayoutAndResetVectors()
    {
        using var machine = Create();
        var reset = new byte[512 * 1024];
        var extension = new byte[reset.Length];
        BinaryPrimitives.WriteUInt32BigEndian(reset, 0x00080000);
        BinaryPrimitives.WriteUInt32BigEndian(reset.AsSpan(4), 0x00F80100);
        BinaryPrimitives.WriteUInt16BigEndian(reset.AsSpan(12), 99);
        BinaryPrimitives.WriteUInt16BigEndian(reset.AsSpan(0x100), 0x4E71);
        "CSEE"u8.CopyTo(extension);
        BinaryPrimitives.WriteUInt32BigEndian(extension.AsSpan(4), 0x00E00100);
        BinaryPrimitives.WriteUInt32BigEndian(extension.AsSpan(8), 0x00E00200);
        BinaryPrimitives.WriteUInt32BigEndian(extension.AsSpan(12), 0x00E00010);
        "CD32"u8.CopyTo(extension.AsSpan(16));
        BinaryPrimitives.WriteUInt32BigEndian(extension.AsSpan(20), 0x00E00300);
        BinaryPrimitives.WriteUInt32BigEndian(extension.AsSpan(24), 0x00E00400);
        BinaryPrimitives.WriteUInt32BigEndian(extension.AsSpan(28), 0x00E00500);
        BinaryPrimitives.WriteUInt16BigEndian(extension.AsSpan(0x100), 0x4E75);

        machine.LoadCd32Rom(reset, extension);
        AssertMappedBanks();
        machine.LoadCd32Rom([.. extension, .. reset]);
        AssertMappedBanks();
        reset[13]++;
        machine.LoadCd32Rom([.. reset, .. extension]);
        AssertMappedBanks();

        extension[16] = 0;
        Assert.Throws<ArgumentException>(() => machine.LoadCd32Rom(reset, extension));
        AssertMappedBanks();
        extension[16] = (byte)'C';
        BinaryPrimitives.WriteUInt32BigEndian(extension.AsSpan(24), 0x00E0001C);
        Assert.Throws<ArgumentException>(() => machine.LoadCd32Rom(reset, extension));
        AssertMappedBanks();
        BinaryPrimitives.WriteUInt32BigEndian(extension.AsSpan(24), 0x00E00400);
        BinaryPrimitives.WriteUInt32BigEndian(extension.AsSpan(8), 0x00F80100);
        Assert.Throws<ArgumentException>(() => machine.LoadCd32Rom(reset, extension));
        AssertMappedBanks();
        BinaryPrimitives.WriteUInt32BigEndian(extension.AsSpan(8), 0x00E00200);
        BinaryPrimitives.WriteUInt32BigEndian(reset.AsSpan(4), 0x00E00100);
        Assert.Throws<ArgumentException>(() => machine.LoadCd32Rom([.. extension, .. reset]));
        AssertMappedBanks();

        void AssertMappedBanks()
        {
            long cycle = machine.Cycle;
            Assert.Equal(0x00F80100u, machine.Cpu.ProgramCounter);
            Assert.Equal(0x4E71, machine.ReadWord(0x080100, ref cycle, Read));
            Assert.Equal(0x4E75, machine.ReadWord(0xE00100, ref cycle, Read));
        }
    }

    [Fact]
    public void AkikoTodSelectsItsLineDividerIndependentlyOfTheDisplayField()
    {
        using var machine = Create();
        long cycle = 0;
        machine.WriteLong(0xB80024, 0x00800000, ref cycle, Write);
        machine.WriteByte(0xBFE801, 0, ref cycle, Write);
        machine.AdvanceHardwareTo(262 * 454);
        cycle = machine.Cycle;
        Assert.Equal(1, machine.ReadByte(0xBFE801, ref cycle, Read));
        Assert.Equal(0, machine.CompletedFrames);
        machine.AdvanceHardwareTo(263 * 454);
        cycle = machine.Cycle;
        Assert.Equal(2, machine.ReadByte(0xBFE801, ref cycle, Read));
        Assert.Equal(0, machine.CompletedFrames);
    }

    [Theory]
    [InlineData(0xBF0200u, 0xBFD200u, 0x56005600u)]
    [InlineData(0xBFF200u, 0xBFE200u, 0x00780078u)]
    [InlineData(0xBED200u, 0xBFD200u, 0x56005600u)]
    public void CiaMirrorsSelectTheSameDataDirectionRegister(uint mirror, uint canonical, uint expected)
    {
        using var m = Create();
        long cycle = 0;
        m.WriteLong(mirror, 0x12345678, ref cycle, Write);
        Assert.Equal(expected, m.ReadLong(canonical, ref cycle, Read));
        Assert.Equal(expected, m.ReadLong(mirror, ref cycle, Read));
    }

    [Theory]
    [InlineData(LightweightCd32Region.Pal, 24, 30)]
    [InlineData(LightweightCd32Region.Ntsc, 25, 40)]
    [InlineData(null, 24, 30)] // A1200
    [InlineData(null, 25, 40)]
    public void Ec020CiaSelectSamplesPhaseFourAndReleasesSixClocksAfterStrobe(
        LightweightCd32Region? region, long cycle, long strobe)
    {
        var profile = LightweightA500Configuration.CreateCd32(region ?? LightweightCd32Region.Pal)
            with { Cd32Region = region, FloppyDriveCount = region.HasValue ? 0 : 1 };
        using var machine = new LightweightA500Machine(profile);
        var bus = new LightweightAcceleratorBus(machine, machine.CpuModel);
        bus.WriteByte(0xBFE101, 0x55, ref cycle, Write);
        Assert.Equal(strobe + 6, cycle);
        Assert.Equal(cycle, machine.Cycle);

        // The parallel port PC pulse starts three E-clocks after the actual
        // register write, so this also distinguishes the strobe from release.
        machine.AdvanceHardwareTo(strobe + 29);
        Assert.True(machine.ParallelStrobeHigh);
        machine.AdvanceHardwareTo(strobe + 30);
        Assert.False(machine.ParallelStrobeHigh);
        machine.AdvanceHardwareTo(strobe + 40);
        Assert.True(machine.ParallelStrobeHigh);
    }

    [Theory]
    [InlineData(0xBFE301u)]
    [InlineData(0xBFD300u)]
    [InlineData(0xBFF301u)]
    [InlineData(0xBEC300u)]
    public void Ec020CiaByteTransfersHoldTheBusEvenOnTheUnusedLane(uint address)
    {
        using var machine = Create();
        var bus = new LightweightAcceleratorBus(machine, machine.CpuModel);
        long cycle = 24;
        bus.WriteByte(address, 0x5A, ref cycle, Write);
        Assert.Equal(36, cycle);
        for (var i = 1; i <= 6; i++)
        {
            Assert.Equal(0x5A, bus.ReadByte(address, ref cycle, Read));
            Assert.Equal(36 + 20 * i, cycle);
        }
        Assert.Equal(0, bus.ReadByte(address ^ 1, ref cycle, Read));
        Assert.Equal(176, cycle);
        bus.WriteByte(address ^ 1, 0xA5, ref cycle, Write);
        Assert.Equal(196, cycle);
        Assert.Equal(0xA5, bus.ReadByte(address, ref cycle, Read));
        Assert.Equal(216, cycle);
        Assert.Equal(cycle, machine.Cycle);
    }

    [Theory]
    [InlineData(0xBFE300u, 0x0034, 0x00780078u)]
    [InlineData(0xBFE301u, 0x1200, 0x56005600u)]
    [InlineData(0xBFD300u, 0x1200, 0x56005600u)]
    [InlineData(0xBFD301u, 0x0034, 0x00780078u)]
    public void Ec020CiaEachWordUsesOneStrobeIncludingOddAddresses(
        uint address, ushort word, uint repeatedWord)
    {
        using var machine = Create();
        var bus = new LightweightAcceleratorBus(machine, machine.CpuModel);
        long cycle = 24;
        bus.WriteWord(address, 0x1234, ref cycle, Write);
        Assert.Equal(36, cycle);
        Assert.Equal(word, bus.ReadWord(address, ref cycle, Read));
        Assert.Equal(56, cycle);
        machine.WriteLong(address, 0x12345678, ref cycle, Write);
        Assert.Equal(96, cycle);
        Assert.Equal(repeatedWord, bus.ReadLong(address, ref cycle, Read));
        Assert.Equal(136, cycle);
        Assert.Equal(cycle, machine.Cycle);
    }

    [Fact]
    public void OutputDeadlineInsideAnExtendedRasterlineAdvancesToItsBoundary()
    {
        using var machine = new LightweightA500Machine(
            LightweightA500Configuration.CreateCd32(LightweightCd32Region.Ntsc));
        machine.WriteCustomRegisterFromCopper(0x1C0, 227, machine.Cycle);
        machine.WriteCustomRegisterFromCopper(0x1C8, 399, machine.Cycle);
        machine.WriteCustomRegisterFromCopper(0x1DC, 0x0080, machine.Cycle);
        machine.AdvanceHardwareTo(LightweightA500Machine.MaximumOutputIntervalCycles);
        Assert.Equal(0, machine.CompletedFrames);
        var nextLine = 328L * 456;
        Assert.Equal(nextLine, machine.NextFrameCycle);
        machine.AdvanceHardwareTo(nextLine);
        Assert.Equal(1, machine.CompletedFrames);
    }

    [Fact]
    public void AkikoConvertsBigEndianPixelLanesAndAdvancesOncePerReadStrobe()
    {
        using var machine = Create();
        var bus = new LightweightAcceleratorBus(machine, M68kCpuModel.M68EC020);
        long cycle = 0;
        Assert.Equal(0xC0CACAFEu, bus.ReadLong(0xB80000, ref cycle, Read));
        bus.WriteLong(0xB80038, 0x01020408, ref cycle, Write);
        bus.WriteLong(0xB80038, 0x10204080, ref cycle, Write);
        for (var i = 0; i < 6; i++)
            bus.WriteLong(0xB80038, 0, ref cycle, Write);
        Assert.Equal(0x80, bus.ReadByte(0xB80038, ref cycle, Read));
        Assert.Equal(0x4000, bus.ReadWord(0xB80038, ref cycle, Read));
        for (var plane = 2; plane < 8; plane++)
            Assert.Equal(0x80000000u >> plane, bus.ReadLong(0xB80038, ref cycle, Read));
        Assert.Equal(0x80000000u, bus.ReadLong(0xB80038, ref cycle, Read));

        using var a500 = new LightweightA500Machine();
        cycle = 0;
        // Gary selects both CIAs here. A1 does not participate in their register decode.
        var portB = a500.ReadByte(0xBFD000, ref cycle, Read);
        var portA = a500.ReadByte(0xBFE001, ref cycle, Read);
        Assert.Equal((uint)((portB << 8) | portA) * 0x10001u, a500.ReadLong(0xB80000, ref cycle, Read));
    }

    [Theory]
    [InlineData(0x2000u, 4)]
    [InlineData(0x2001u, 8)]
    [InlineData(0x2002u, 8)]
    [InlineData(0x2003u, 8)]
    public void DirectAndGuestChipLongwordsUseTheSameBusCycles(uint address, int clocks)
    {
        using var direct = Create();
        using var guest = Create();
        var bus = new LightweightAcceleratorBus(guest, M68kCpuModel.M68EC020);
        long directCycle = 20, guestCycle = 20;
        direct.WriteLong(address, 0x12345678, ref directCycle, Write);
        bus.WriteLong(address, 0x12345678, ref guestCycle, Write);
        Assert.Equal(20 + clocks, directCycle);
        Assert.Equal(guestCycle, directCycle);
        Assert.Equal(0x12345678u, direct.ReadLong(address, ref directCycle, Read));
        Assert.Equal(0x12345678u, bus.ReadLong(address, ref guestCycle, Read));
        Assert.Equal(20 + 2 * clocks, directCycle);
        Assert.Equal(guestCycle, directCycle);
    }

    [Theory]
    [InlineData(0x2010, false)] // MOVE.L (A0),D0
    [InlineData(0x2080, true)]  // MOVE.L D0,(A0)
    public void GuestLongwordWrapKeepsThreeChipRamLanesInOneTransfer(ushort opcode, bool write)
    {
        using var machine = Create();
        long cycle = 20;
        machine.WriteLong(0, write ? 0xaabbcc44u : 0x11223344u, ref cycle, Write);
        machine.WriteWord(0x2000, opcode, ref cycle, Write);
        machine.WriteWord(0x2002, 0x4e71, ref cycle, Write);

        var bus = new RecordingWrappingBus(machine);
        using var cpu = M68kCoreFactory.Default.CreateA1200Ec020(bus);
        cpu.Reset(0x2000, 0x8000);
        cpu.State.A[0] = 0x00ffffff;
        cpu.State.D[0] = write ? 0xff112233u : 0u;
        cpu.ExecuteInstruction();

        Assert.Equal((0x00ffffffu, 4, write ? Write : Read), Assert.Single(bus.DataAccesses));
        Assert.Equal(8L, bus.LongwordClocks);
        Assert.Equal(0xff112233u, cpu.State.D[0]);
        Assert.Equal(0x11223344u, BinaryPrimitives.ReadUInt32BigEndian(machine.ChipRam.Span));
    }

    private sealed class RecordingWrappingBus(LightweightA500Machine machine)
        : IM68EC020WrappingBus
    {
        private readonly LightweightAcceleratorBus _bus = new(machine, M68kCpuModel.M68EC020);
        public bool WrapsM68EC020Operands => _bus.WrapsM68EC020Operands;
        public List<(uint Address, int Size, M68kBusAccessKind Kind)> DataAccesses { get; } = [];
        public long LongwordClocks { get; private set; }

        private void Record(uint address, int size, M68kBusAccessKind kind)
        {
            if (kind is Read or Write) DataAccesses.Add((address, size, kind));
        }

        public byte ReadByte(uint address, ref long cycle, M68kBusAccessKind kind)
        {
            Record(address, 1, kind);
            return _bus.ReadByte(address, ref cycle, kind);
        }

        public ushort ReadWord(uint address, ref long cycle, M68kBusAccessKind kind)
        {
            Record(address, 2, kind);
            return _bus.ReadWord(address, ref cycle, kind);
        }

        public uint ReadLong(uint address, ref long cycle, M68kBusAccessKind kind)
        {
            Record(address, 4, kind);
            var start = Math.Max(cycle, machine.Cycle);
            var value = _bus.ReadLong(address, ref cycle, kind);
            if (kind == Read) LongwordClocks = cycle - start;
            return value;
        }

        public void WriteByte(uint address, byte value, ref long cycle, M68kBusAccessKind kind)
        {
            Record(address, 1, kind);
            _bus.WriteByte(address, value, ref cycle, kind);
        }

        public void WriteWord(uint address, ushort value, ref long cycle, M68kBusAccessKind kind)
        {
            Record(address, 2, kind);
            _bus.WriteWord(address, value, ref cycle, kind);
        }

        public void WriteLong(uint address, uint value, ref long cycle, M68kBusAccessKind kind)
        {
            Record(address, 4, kind);
            var start = Math.Max(cycle, machine.Cycle);
            _bus.WriteLong(address, value, ref cycle, kind);
            LongwordClocks = cycle - start;
        }

        public void ResetExternalDevices(long cycle) => _bus.ResetExternalDevices(cycle);
    }

    [Theory]
    [InlineData(0x37, 4, 0x00FFFFFFu)]
    [InlineData(0x39, 4, 0xFFFFFF00u)]
    [InlineData(0x39, 2, 0xFFFFu)]
    [InlineData(0x3B, 2, 0xFF00u)]
    public void OddAkikoReadAdvancesOnceForTheSelectedPixelLanes(int offset, int size, uint expected)
    {
        using var machine = Create();
        long cycle = 20;
        for (var i = 0; i < 8; i++)
            machine.WriteLong(0xB80038, 0x01030103, ref cycle, Write);
        var address = 0xB80000u + (uint)offset;
        var actual = size == 2 ? machine.ReadWord(address, ref cycle, Read) : machine.ReadLong(address, ref cycle, Read);
        Assert.Equal(expected, actual);
        Assert.Equal(0x55555555u, machine.ReadLong(0xB80038, ref cycle, Read));
    }

    [Theory]
    // One Chip RAM slot with address phase (4), then one empty FAST32 port (2).
    [InlineData(0x001FFFFDu, 0x1FFFFC, 0xFF112233u, 0x112233FFu, 6)]
    [InlineData(0x001FFFFFu, 0x1FFFFC, 0xFFFFFF11u, 0x11FFFFFFu, 6)]
    [InlineData(0x00FFFFFFu, 0, 0x223344FFu, 0xFF223344u, 8)]
    public void Ec020LongAccessDecodesEachSideOfChipRamBoundary(uint address, int inspectAt, uint expected, uint readback, int cycles)
    {
        using var machine = Create();
        var bus = new LightweightAcceleratorBus(machine, M68kCpuModel.M68EC020);
        long cycle = 16;
        bus.WriteLong((uint)inspectAt, uint.MaxValue, ref cycle, Write);
        var before = cycle;
        bus.WriteLong(address, 0x11223344, ref cycle, Write);
        Assert.Equal(cycles, cycle - before);
        Assert.Equal(expected, BinaryPrimitives.ReadUInt32BigEndian(machine.ChipRam.Span[inspectAt..]));
        before = cycle;
        Assert.Equal(readback, bus.ReadLong(address, ref cycle, Read));
        Assert.Equal(cycles, cycle - before);
    }

    [Theory]
    [InlineData(0x37, 0x00010204u, 0x80000000u)]
    [InlineData(0x39, 0x01020400u, 0x40000000u)]
    public void Ec020OddLongWritesThreePixelLanesInOneStrobe(int offset, uint pixels, uint firstPlane)
    {
        using var machine = Create();
        var rom = new byte[512 * 1024];
        BinaryPrimitives.WriteUInt32BigEndian(rom, 0x0007FFF0);
        BinaryPrimitives.WriteUInt32BigEndian(rom.AsSpan(4), 0x00F80100);
        ushort[] program =
        [
            0x23FC, (ushort)(pixels >> 16), (ushort)pixels, 0x00B8, (ushort)offset, // MOVE.L #pixels,Akiko
            0x2039, 0x00B8, 0x0038, // Read successive planes into D0-D2.
            0x2239, 0x00B8, 0x0038,
            0x2439, 0x00B8, 0x0038,
            0x4E72, 0x2700
        ];
        for (var i = 0; i < program.Length; i++)
            BinaryPrimitives.WriteUInt16BigEndian(rom.AsSpan(0x100 + i * 2), program[i]);
        machine.LoadCd32RomBanks(rom, new byte[rom.Length]);
        machine.ExecuteFrame();
        Assert.True(machine.Cpu.Stopped);
        for (var plane = 0; plane < 3; plane++)
            Assert.Equal(firstPlane >> plane, machine.Cpu.D[plane]);
    }

    [Theory]
    [InlineData(LightweightCd32Region.Pal)]
    [InlineData(LightweightCd32Region.Ntsc)]
    public void Ec020BootCodeCanIdentifyAkikoAndPollACommand(LightweightCd32Region region)
    {
        using var machine = new LightweightA500Machine(LightweightA500Configuration.CreateCd32(region));
        var kickstart = new byte[512 * 1024];
        BinaryPrimitives.WriteUInt32BigEndian(kickstart, 0x0007FFF0);
        BinaryPrimitives.WriteUInt32BigEndian(kickstart.AsSpan(4), 0x00F80100);
        ushort[] program =
        [
            0x13FC, 0x00FF, 0x00BF, 0xE401, // Release boot overlay with a CIA-A write.
            0x2039, 0x00B8, 0x0000,         // Read Akiko ID into D0.
            0x23C0, 0x0000, 0x2000,         // Copy D0 to chip RAM.
            0x13FC, 0x0007, 0x00B8, 0x0028, // Drive information command.
            0x13FC, 0x00F8, 0x00B8, 0x0028, // Checksum.
            0x0839, 0x0005, 0x00B8, 0x0004, // Test receive-ready flag.
            0x67F6,                         // Keep polling while the command is pending.
            0x1239, 0x00B8, 0x0028,         // Read the response tag into D1.
            0x4E72, 0x2700
        ];
        for (var i = 0; i < program.Length; i++)
            BinaryPrimitives.WriteUInt16BigEndian(kickstart.AsSpan(0x100 + i * 2), program[i]);
        machine.LoadCd32RomBanks(kickstart, new byte[512 * 1024]);
        machine.ExecuteFrame();
        Assert.True(machine.Cpu.Stopped);
        Assert.False(machine.RomOverlayEnabled);
        Assert.Equal(0xC0CACAFEu, BinaryPrimitives.ReadUInt32BigEndian(machine.ChipRam.Span[0x2000..]));
        Assert.Equal(7u, machine.Cpu.D[1]);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void Cd32PadReadsTwoButtonsOrSevenSerialBitsOnEitherPort(int port)
    {
        using var machine = Create();
        long cycle = 0;
        var fire = (byte)(0x40 << port);
        var returnBit = 0x0400 << (4 * port);
        machine.SetCd32PadButtons(port, LightweightCd32Buttons.Red | LightweightCd32Buttons.Blue | LightweightCd32Buttons.Play);
        Assert.Equal(0, machine.ReadByte(0xBFE001, ref cycle, Read) & fire);
        Assert.Equal(0, machine.ReadWord(0xDFF016, ref cycle, Read) & returnBit);

        machine.WriteWord(0xDFF034, (ushort)(0x0200 << (4 * port)), ref cycle, Write);
        machine.WriteByte(0xBFE201, (byte)(fire | 3), ref cycle, Write);
        var expectedHigh = new[] { false, false, true, true, true, true, false, true, false };
        foreach (var high in expectedHigh)
        {
            Assert.Equal(high, (machine.ReadWord(0xDFF016, ref cycle, Read) & returnBit) != 0);
            machine.WriteByte(0xBFE001, fire, ref cycle, Write);
            machine.WriteByte(0xBFE001, 0, ref cycle, Write);
        }
        machine.WriteWord(0xDFF034, 0, ref cycle, Write);
        machine.WriteWord(0xDFF034, (ushort)(0x0200 << (4 * port)), ref cycle, Write);
        machine.SetCd32PadButtons(port, LightweightCd32Buttons.None);
        var console = machine.InspectCd32()!;
        var pad = port == 0 ? console.Pad0 : console.Pad1;
        Assert.Equal(LightweightCd32Buttons.None, pad.Buttons);
        Assert.True(pad.Serial);
        Assert.Equal(0x61, pad.Latched);
        Assert.Equal(8, pad.Bit);
        // A release during serial shifting takes effect on the next parallel load.
        Assert.Equal(0, machine.ReadWord(0xDFF016, ref cycle, Read) & returnBit);
        machine.WriteWord(0xDFF034, 0, ref cycle, Write);
        machine.WriteWord(0xDFF034, (ushort)(0x0200 << (4 * port)), ref cycle, Write);
        Assert.NotEqual(0, machine.ReadWord(0xDFF016, ref cycle, Read) & returnBit);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EepromAcknowledgesWhenOneLongWriteLowersClockAndReleasesData(bool threeLanes)
    {
        using var machine = Create();
        long cycle = 0;
        const uint pins = 0xB80030;
        void Drive(uint value)
        {
            if (threeLanes) machine.WriteLong(pins - 1, value >> 8, ref cycle, Write);
            else machine.WriteLong(pins, value, ref cycle, Write);
        }

        Drive(0xC000C000);
        Drive(0x8000C000); // START
        for (var bit = 7; bit >= 0; bit--)
        {
            var data = (uint)((0xA0 >> bit) & 1) << 30;
            Drive(data | 0xC000);
            Drive(data | 0x8000C000);
        }

        Drive(0x00008000); // Falling SCL and SDA direction change on the same strobe.
        Drive(0x80008000);
        Assert.Equal(0x80, machine.ReadByte(pins, ref cycle, Read) & 0xC0);
    }

    [Fact]
    public void EepromBanksWrapPageWritesAndFinishOnTheBoardClock()
    {
        using var machine = Create();
        long cycle = 0;
        const uint pins = 0xB80030;
        const uint direction = 0xB80032;
        void Drive(int value) => machine.WriteByte(pins, (byte)value, ref cycle, Write);
        void SetDirection(int value) => machine.WriteByte(direction, (byte)value, ref cycle, Write);
        void Start() { SetDirection(0xC0); Drive(0xC0); Drive(0x80); Drive(0); }
        void Stop() { SetDirection(0xC0); Drive(0); Drive(0x80); Drive(0xC0); }
        bool Send(int value)
        {
            for (var shift = 7; shift >= 0; shift--)
            {
                var data = ((value >> shift) & 1) << 6;
                Drive(data); Drive(data | 0x80); Drive(data);
            }
            SetDirection(0x80);
            Drive(0xC0);
            var ack = (machine.ReadByte(pins, ref cycle, Read) & 0x40) == 0;
            Drive(0x40);
            SetDirection(0xC0);
            return ack;
        }
        int Receive(bool ack)
        {
            SetDirection(0x80);
            var result = 0;
            for (var bit = 0; bit < 8; bit++)
            {
                Drive(0x80);
                result = (result << 1) | ((machine.ReadByte(pins, ref cycle, Read) >> 6) & 1);
                Drive(0);
            }
            if (ack) SetDirection(0xC0);
            Drive(0x80);
            Drive(0);
            return result;
        }

        Start();
        Assert.True(Send(0xA6));
        Assert.True(Send(0xFF));
        Assert.True(Send(0xAB));
        Assert.True(Send(0xCD));
        var beforeStop = machine.GetCd32NvramForSave(out var changed);
        Assert.False(changed);
        Assert.Equal(0, beforeStop.Span[0x3FF]);
        Stop();
        var completed = cycle + machine.MotherboardClockHz / 200;
        using var writing = Fork(machine);
        long now = writing.Cycle;
        var pending = writing.InspectCd32()!.Eeprom;
        Assert.Equal(2, pending.PendingBytes);
        Assert.InRange(pending.ReadyCycle, now + 1, completed);
        var persisted = writing.GetCd32NvramForSave(out changed);
        Assert.True(changed);
        Assert.Equal(0xAB, persisted.Span[0x3FF]);
        Assert.Equal(0xCD, persisted.Span[0x3F0]);
        Assert.Equal(now, writing.Cycle);
        Assert.Equal(0, writing.Cd32Nvram.Span[0x3FF]);
        Assert.False(writing.IsCd32NvramDirty);
        writing.AdvanceHardwareTo(completed);
        Assert.Equal(0, writing.InspectCd32()!.Eeprom.PendingBytes);
        Assert.True(writing.IsCd32NvramDirty);
        Assert.Equal(0xAB, writing.Cd32Nvram.Span[0x3FF]);
        Assert.Equal(0xCD, writing.Cd32Nvram.Span[0x3F0]);
        Assert.False(machine.IsCd32NvramDirty);
        Start();
        Assert.False(Send(0xA6));
        Stop();
        machine.AdvanceHardwareTo(completed);
        cycle = machine.Cycle;
        Assert.True(machine.IsCd32NvramDirty);
        Assert.Equal(0xAB, machine.Cd32Nvram.Span[0x3FF]);
        Assert.Equal(0xCD, machine.Cd32Nvram.Span[0x3F0]);
        Assert.Equal(0, machine.Cd32Nvram.Span[0x0FF]);
        Start();
        Assert.True(Send(0xA6));
        Assert.True(Send(0xFF));
        Start();
        Assert.True(Send(0xA7));
        Assert.Equal(0xAB, Receive(ack: true));
        Assert.Equal(0, Receive(ack: false));
        Stop();
        machine.Reset();
        Assert.Equal(0xCD, machine.Cd32Nvram.Span[0x3F0]);
        machine.MarkCd32NvramSaved();
        Assert.False(machine.IsCd32NvramDirty);
    }

    [Theory]
    [InlineData(0x10000u, 0)]
    [InlineData(0x9FFC00u, 8 * 1024 * 1024)]
    public void CommandAndResponseDmaRetireAtTheRingComparators(uint rings, int fastRamBytes)
    {
        using var machine = Create(fastRamBytes);
        long cycle = machine.Cycle;
        machine.WriteWord(rings + 0x200, 0x00FF, ref cycle, Write); // Checksum-only status command.
        var cd = new AkikoRegisters(machine);
        cd.Long(0x14, rings);
        cd.Long(0x08, 0x18000000);
        cd.Long(0x24, 0x60000000);
        const int lineCycles = LightweightClock.CpuCyclesPerLine;
        cd.Advance(machine.LineStartCycle + lineCycles + lineCycles / 2 - machine.Cycle);
        cd.Byte(0x1D, 2);
        cd.Byte(0x1F, 2);
        long firstTransmitLine = machine.LineStartCycle + 3 * lineCycles;
        cd.Advance(firstTransmitLine - machine.Cycle - 8);
        Assert.Equal(0, cd.Byte(0x19));
        Assert.Equal(0, cd.Byte(0x1A));
        cd.Advance(firstTransmitLine + 64 - machine.Cycle);
        Assert.Equal(1, cd.Byte(0x19));
        Assert.Equal(0, cd.Byte(0x1A));
        cd.Advance(lineCycles);
        Assert.Equal(2, cd.Byte(0x19));
        Assert.Equal(2, cd.Byte(0x1A));
        cycle = machine.Cycle;
        Assert.Equal(0x00FF, machine.ReadWord(rings, ref cycle, Read));
        if (fastRamBytes != 0) Assert.Equal(0, machine.ReadChipWordDma(rings));
        Assert.Equal(0x18000000u, cd.Long(0x04) & 0x18000000);
        Assert.Equal(8, cd.PaulaInterruptRequests & 8);

        cd.Byte(0x1D, 2);
        Assert.Equal(0x10000000u, cd.Long(0x04) & 0x18000000);
        cd.Byte(0x1F, 2);
        Assert.Equal(0u, cd.Long(0x04) & 0x18000000);
    }

    [Theory]
    [InlineData(0x00, 0x08, 0x50, 500, 150, 240, 260)]
    [InlineData(0x00, 0x08, 0x50, 500, 75, 240, 270)]
    [InlineData(0x00, 0x15, 0x25, 1000, 150, 300, 435)]
    [InlineData(0x02, 0x15, 0x25, 10000, 150, 560, 590)]
    public void DataSeekPaysHeadTravelBeforeSectorDma(byte minute, byte second, byte frame,
        int sector, int speed, int earliestMs, int latestMs)
    {
        var path = Path.Combine(Path.GetTempPath(), $"copper-seek-{Guid.NewGuid():N}.iso");
        try
        {
            using (var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write))
            {
                file.SetLength((sector + 2L) * 2048);
                file.Position = sector * 2048L;
                file.WriteByte(0x73);
            }
            using var machine = Create();
            machine.MountCd32Image(path);
            var cd = new AkikoRegisters(machine);
            cd.Advance(454);
            _ = cd.ReadPacket(3);
            cd.Long(0x10, 0x20000);
            cd.Long(0x24, 0x1C000000);
            cd.Word(0x20, 1);
            cd.SendPacket([0x34, minute, second, frame, 0, 0, 0, 0x80, (byte)(speed == 150 ? 0x40 : 0), 0, 0, 0]);
            Assert.Equal(new byte[] { 0x34, 2, 0xC9 }, cd.ReadPacket(3));

            // A successful command reply precedes the first actual transfer.
            cd.Advance(earliestMs * (long)machine.MotherboardClockHz / 1000 - machine.Cycle);
            Assert.Equal(1, cd.Word(0x20));
            Assert.Equal(0u, cd.Long(0x04) & 0x04000000);
            cd.Advance(latestMs * (long)machine.MotherboardClockHz / 1000 - machine.Cycle);
            Assert.Equal(0, cd.Word(0x20));
            Assert.Equal(0x04000000u, cd.Long(0x04) & 0x04000000);
            Assert.Equal(0x7300, machine.ReadChipWordDma(0x20010));
        }
        finally { File.Delete(path); }
    }

    [Theory]
    [InlineData(0u, 0)]
    [InlineData(0x200000u, 8 * 1024 * 1024)]
    public void IsoReadDeliversEachCdBlockInPriorityOrderAndReportsMediaChanges(uint ramBase, int fastRamBytes)
    {
        var path = Path.Combine(Path.GetTempPath(), $"copper-cd32-{Guid.NewGuid():N}.iso");
        var image = new byte[20 * 2048];
        image[0] = 0xA5;
        image[2048] = 0x5A;
        File.WriteAllBytes(path, image);
        try
        {
            using var machine = Create(fastRamBytes);
            machine.WriteChipWordDma(0x2F010, 0);
            machine.WriteChipWordDma(0x20010, 0);
            machine.MountCd32Image(path);
            var cd = new AkikoRegisters(machine);
            cd.Advance(454);
            Assert.Equal(new byte[] { 0x0A, 1, 0xF4 }, cd.ReadPacket(3));
            Assert.Throws<ArgumentException>(() => machine.MountCd32Image(Path.ChangeExtension(path, ".nrg")));
            Assert.True(machine.IsCd32DiscMounted);

            cd.Long(0x10, ramBase + 0x20000);
            cd.Long(0x14, ramBase + 0x10000);
            cd.Long(0x24, 0x9C000000);
            cd.Word(0x20, 0x8001);
            cd.SendPacket([0x34, 0, 0x02, 0, 0, 0x02, 2, 0x80, 0, 0, 0, 0]);
            Assert.Equal(new byte[] { 0x34, 2, 0xC9 }, cd.ReadPacket(3));

            // The first sector opportunity is spent on the seek.
            long firstSectorCycle = 2L * machine.MotherboardClockHz / 75;
            cd.Advance(firstSectorCycle - machine.Cycle - 8);
            Assert.Equal(0x8001, cd.Word(0x20));
            Assert.Equal(0, DmaWord(0x2F010));
            cd.Advance(10_000);
            Assert.Equal(0x0001, cd.Word(0x20));
            Assert.Equal(0x0002, DmaWord(0x2F00C));
            Assert.Equal(0x0001, DmaWord(0x2F00E));
            Assert.Equal(0xA500, DmaWord(0x2F010));
            Assert.Equal(0xFFFF, DmaWord(0x10160));
            Assert.Equal(0x84000000u, cd.Long(0x04) & 0x84000000);
            Assert.Equal(0, DmaWord(0x20010));
            cd.Advance(100_000);
            Assert.Equal(0, cd.Word(0x20));
            Assert.Equal(0x0001, DmaWord(0x20002));
            Assert.Equal(0x5A00, DmaWord(0x20010));
            if (fastRamBytes != 0) Assert.Equal(0, machine.ReadChipWordDma(0x20010));

            ushort DmaWord(int offset) => BinaryPrimitives.ReadUInt16BigEndian(
                (fastRamBytes == 0 ? machine.ChipRam : machine.FastRam).Span[offset..]);

            machine.EjectCd32Disc();
            cd.Advance(454);
            Assert.False(machine.IsCd32DiscMounted);
            Assert.Equal(new byte[] { 0x0A, 0, 0xF5 }, cd.ReadPacket(3));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void LeadOutCompletesTheOutstandingBlockWithAnErrorAndNoDma()
    {
        const uint pbx = 0x04000000, error = 0x02000000;
        const uint transfer = 0x1C000000, sectorRead = 0x04000000;
        var path = Path.Combine(Path.GetTempPath(), $"copper-leadout-{Guid.NewGuid():N}.iso");
        var data = new byte[4096];
        data[2048] = 0xA5;
        File.WriteAllBytes(path, data);
        try
        {
            using var machine = Create();
            machine.MountCd32Image(path);
            var cd = new AkikoRegisters(machine);
            cd.Advance(454);
            Assert.Equal(new byte[] { 0x0A, 1, 0xF4 }, cd.ReadPacket(3));
            machine.WriteChipWordDma(0x20010, 0xBEEF);
            cd.Long(0x10, 0x20000);
            // cd.device enables PBX, then checks the error latch inside that ISR.
            cd.Long(0x08, pbx);
            cd.Long(0x24, transfer);
            cd.Word(0x20, 3);
            cd.SendPacket([0x34, 0, 0x02, 1, 0, 0x02, 2, 0x80, 0, 0, 0, 0]);
            Assert.Equal(new byte[] { 0x34, 2, 0xC9 }, cd.ReadPacket(3));

            cd.Advance(2L * machine.MotherboardClockHz / 75 + 10_000 - machine.Cycle);
            Assert.Equal(0xA500, machine.ReadChipWordDma(0x21010));
            Assert.Equal(1, cd.Word(0x20));
            Assert.Equal(pbx, cd.Long(0x04) & (pbx | error));
            cd.Word(0x20, 0);
            Assert.Equal(0u, cd.Long(0x04) & (pbx | error));

            cd.Advance(100_000);
            Assert.Equal(pbx | error, cd.Long(0x04) & (pbx | error));
            Assert.Equal(8, cd.PaulaInterruptRequests & 8);
            Assert.Equal(1, cd.Word(0x20));
            Assert.Equal(0xBEEF, machine.ReadChipWordDma(0x20010));
            cd.Word(0x20, 0);
            cd.Advance(100_000);
            Assert.Equal(error, cd.Long(0x04) & (pbx | error));
            cd.Long(0x24, transfer & ~sectorRead);
            cd.Long(0x24, transfer);
            Assert.Equal(0u, cd.Long(0x04) & (pbx | error));
            cd.SendPacket([0x44, 0, 0x02, 1, 0, 0x02, 2, 0x80, 0, 0, 0, 0]);
            Assert.Equal(new byte[] { 0x44, 2, 0xB9 }, cd.ReadPacket(3));
            cd.Advance(205_000);
            Assert.Equal(pbx, cd.Long(0x04) & (pbx | error));
            Assert.Equal(0xA500, machine.ReadChipWordDma(0x20010));
        }
        finally { File.Delete(path); }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AkikoLongControlWriteChangesSubcodeEnableBeforeTheFirstSubcodeStrobe(bool initiallyEnabled)
    {
        const uint requests = 0x04, dataBase = 0x10, ringsBase = 0x14, blockSlots = 0x20, control = 0x24;
        const uint blockDone = 0x04000000, subcode = 0x80000000;
        const uint dataFlags = 0x1C000000;
        const int firstDataByte = 0x20010, subcodeTrailer = 0x10160;

        var path = Path.Combine(Path.GetTempPath(), $"copper-cd32-subcode-{Guid.NewGuid():N}.iso");
        var image = new byte[20 * 2048];
        image[0] = 0xA5;
        File.WriteAllBytes(path, image);
        try
        {
            using var machine = Create();
            machine.WriteChipWordDma(subcodeTrailer, 0);
            machine.MountCd32Image(path);
            var cd = new AkikoRegisters(machine);
            cd.Advance(LightweightClock.CpuCyclesPerLine);
            Assert.Equal(new byte[] { 0x0A, 1, 0xF4 }, cd.ReadPacket(3));

            cd.Long(dataBase, 0x20000);
            cd.Long(ringsBase, 0x10000);
            cd.Long(control, dataFlags | (initiallyEnabled ? subcode : 0));
            cd.Long(blockSlots, 0x00010000);
            cd.SendPacket([0x34, 0, 0x02, 0, 0, 0x02, 2, 0x80, 0, 0, 0, 0]);
            Assert.Equal(new byte[] { 0x34, 2, 0xC9 }, cd.ReadPacket(3));

            var firstSectorCycle = 2L * machine.MotherboardClockHz / 75;
            cd.Advance(firstSectorCycle + 128 - machine.Cycle);
            Assert.Equal(0xA5, machine.ChipRam.Span[firstDataByte]);
            Assert.Equal(0x00010000u, cd.Long(blockSlots));
            Assert.Equal(0u, cd.Long(requests) & (blockDone | subcode));

            cd.Long(control, dataFlags | (initiallyEnabled ? 0 : subcode));
            cd.Advance(10_000);

            Assert.Equal(0u, cd.Long(blockSlots));
            Assert.Equal(blockDone | (initiallyEnabled ? 0 : subcode), cd.Long(requests) & (blockDone | subcode));
            Assert.Equal(initiallyEnabled ? 0 : 0xFFFF,
                BinaryPrimitives.ReadUInt16BigEndian(machine.ChipRam.Span[subcodeTrailer..]));
            Assert.Equal(initiallyEnabled ? 0xC2 : 100, cd.Byte(0x18));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void CueTracksReadFromSeparateFilesWithRecordedAndSilentPregaps()
    {
        const int raw = LightweightCd32DiscImage.RawSectorBytes;
        const int waveTail = 4 * 17;
        var directory = Directory.CreateTempSubdirectory("copper-cue-");
        var cue = Path.Combine(directory.FullName, "mixed.cue");
        var iso = Path.Combine(directory.FullName, "disc data.iso");
        var wav = Path.Combine(directory.FullName, "audio.wav");
        var bin = Path.Combine(directory.FullName, "audio.bin");
        try
        {
            var data = new byte[2 * 2048];
            data[2048] = 0x67;
            File.WriteAllBytes(iso, data);
            using (var writer = new BinaryWriter(File.Create(wav)))
            {
                writer.Write("RIFF"u8);
                writer.Write(36 + 12 + 2 * raw + waveTail);
                writer.Write("WAVEJUNK"u8);
                writer.Write(3);
                writer.Write(0);
                writer.Write("fmt "u8);
                writer.Write(16);
                writer.Write((short)1);
                writer.Write((short)2);
                writer.Write(44100);
                writer.Write(176400);
                writer.Write((short)4);
                writer.Write((short)16);
                writer.Write("data"u8);
                writer.Write(2 * raw + waveTail);
                writer.Write(Enumerable.Repeat((byte)0x38, raw).ToArray());
                writer.Write(Enumerable.Repeat((byte)0x49, raw).ToArray());
                writer.Write(Enumerable.Repeat((byte)0x5A, waveTail).ToArray());
            }
            var binary = new byte[3 * raw];
            binary[0] = 0x72;
            binary[raw] = 0x83;
            binary[2 * raw] = 0x94;
            File.WriteAllBytes(bin, binary);
            File.WriteAllText(cue, """
                FILE "disc data.iso" BINARY
                  TRACK 01 MODE1/2048
                    INDEX 01 00:00:00
                FILE "audio.wav" WAVE
                  TRACK 02 AUDIO
                    PREGAP 00:00:02
                    INDEX 01 00:00:00
                FILE "audio.bin" BINARY
                  TRACK 03 AUDIO
                    INDEX 00 00:00:00
                    INDEX 01 00:00:01
                """);

            using var disc = LightweightCd32DiscImage.Open(cue);
            Assert.Equal(9, disc.SectorCount);
            Assert.Equal(new LightweightCd32DiscImage.Track(1, 0, 0, false), disc.GetTrack(1));
            Assert.Equal(new LightweightCd32DiscImage.Track(2, 4, 2, true), disc.GetTrack(2));
            Assert.Equal(new LightweightCd32DiscImage.Track(3, 7, 6, true), disc.GetTrack(6));

            var sector = new byte[raw];
            ReadSector(1);
            Assert.Equal(new byte[] { 0, 2, 1, 1, 0x67 }, sector[12..17]);
            ReadSector(5);
            Assert.All(sector, value => Assert.Equal(0x49, value));
            ReadSector(2);
            Assert.All(sector, value => Assert.Equal(0, value));
            ReadSector(3);
            Assert.All(sector, value => Assert.Equal(0, value));
            ReadSector(4);
            Assert.All(sector, value => Assert.Equal(0x38, value));
            ReadSector(6);
            Assert.Equal(0x72, sector[0]);
            ReadSector(7);
            Assert.Equal(0x83, sector[0]);
            ReadSector(8);
            Assert.Equal(0x94, sector[0]);
            Assert.False(disc.Request(9));

            void ReadSector(int lba)
            {
                Assert.True(disc.Request(lba));
                Assert.True(disc.CopyRequestedSector(sector));
            }
        }
        finally
        {
            File.Delete(cue);
            File.Delete(iso);
            File.Delete(wav);
            File.Delete(bin);
            directory.Delete();
        }
    }

    [Fact]
    public void ZipPrefersTheCueAndReadsItsCompanionsWithoutOpeningLooseFiles()
    {
        var path = Path.Combine(Path.GetTempPath(), $"copper-cd32-{Guid.NewGuid():N}.zip");
        try
        {
            using (var zip = ZipFile.Open(path, ZipArchiveMode.Create))
            {
                using (var cue = new StreamWriter(zip.CreateEntry("game/boot.cue").Open()))
                    cue.Write("""
                        FILE "media\DATA.ISO" BINARY
                          TRACK 01 MODE1/2048
                            INDEX 01 00:00:00
                        FILE "../music/track.bin" BINARY
                          TRACK 02 AUDIO
                            PREGAP 00:00:01
                            INDEX 01 00:00:00
                        """);
                var data = new byte[2 * 2048];
                data[2048] = 0xA5;
                using (var entry = zip.CreateEntry("game/media/data.iso").Open()) entry.Write(data);
                var audio = new byte[LightweightCd32DiscImage.RawSectorBytes];
                audio[0] = 0x5A;
                using (var entry = zip.CreateEntry("music/track.bin").Open()) entry.Write(audio);
            }

            Assert.Equal(["game/boot.cue"], LightweightA500Machine.ListCd32ArchiveDiscs(path));
            using var disc = LightweightCd32DiscImage.Open(path);
            using var iso = LightweightCd32DiscImage.Open(path + "#/game/media/data.iso");
            File.Delete(path);
            Assert.Equal(2, iso.SectorCount);
            Assert.Equal(4, disc.SectorCount);
            Assert.Equal(new LightweightCd32DiscImage.Track(2, 3, 2, true), disc.GetTrack(3));
            var buffer = new byte[LightweightCd32DiscImage.RawSectorBytes];
            Assert.True(disc.Request(3));
            Assert.True(disc.CopyRequestedSector(buffer));
            Assert.Equal(0x5A, buffer[0]);
            Assert.True(disc.Request(1));
            Assert.True(disc.CopyRequestedSector(buffer));
            Assert.Equal(0xA5, buffer[16]);
        }
        finally { File.Delete(path); }
    }

    private sealed class StreamingZipOutput : MemoryStream
    {
        public override bool CanSeek => false;
    }

    [Theory]
    [InlineData(CompressionLevel.NoCompression)]
    [InlineData(CompressionLevel.Optimal)]
    public void StreamedDiscZipAcceptsChecksumsFromTheDataDescriptor(CompressionLevel compression)
    {
        var path = Path.Combine(Path.GetTempPath(), $"copper-stream-{Guid.NewGuid():N}.zip");
        try
        {
            using var output = new StreamingZipOutput();
            using (var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
            {
                using var data = zip.CreateEntry("boot.iso", compression).Open();
                data.Write(new byte[2048]);
            }
            var bytes = output.ToArray();
            Assert.Equal(8, bytes[6] & 8);
            Assert.True(bytes.AsSpan(14, 12).SequenceEqual(new byte[12]));
            File.WriteAllBytes(path, bytes);
            using var disc = LightweightCd32DiscImage.Open(path);
            Assert.Equal(1, disc.SectorCount);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void ZstandardZipStartsFromTheSheetAndChecksBothEntries()
    {
        // Independent, synthetic method-93 fixture. boot.cue describes one
        // Mode 1 sector in map.iso, 0xBC followed by 2,047 zero bytes.
        var archive = Convert.FromBase64String(
            "UEsDBD8AAABdAAAAIQAIpDP2RgAAAD0AAAAIAAAAYm9vdC5jdWUotS/9ID3pAQBGSUxFICJtYXAuaXNvIiBCSU5BUlkKIFRSQUNL" +
            "IDAxIE1PREUxLzIwNDgKIElOREVYIDAxIDAwOjAwOjAwUEsDBD8AAABdAAAAIQBlRsiOEwAAAAAIAAAHAAAAbWFwLmlzbyi1L/1g" +
            "AAdNAAAQvAABAPv/AAtQSwECPwA/AAAAXQAAACEACKQz9kYAAAA9AAAACAAAAAAAAAAAAAAAAAAAAAAAYm9vdC5jdWVQSwECPwA/" +
            "AAAAXQAAACEAZUbIjhMAAAAACAAABwAAAAAAAAAAAAAAAABsAAAAbWFwLmlzb1BLBQYAAAAAAgACAGsAAACkAAAAAAA=");
        var path = Path.Combine(Path.GetTempPath(), $"copper-zstd-{Guid.NewGuid():N}.zip");
        try
        {
            File.WriteAllBytes(path, archive);
            Assert.Equal(["boot.cue"], LightweightA500Machine.ListCd32ArchiveDiscs(path));
            LightweightCd32DiscImage.CheckReferences(path);
            using (var disc = LightweightCd32DiscImage.Open(path + "#/boot.cue"))
            {
                var sector = new byte[LightweightCd32DiscImage.RawSectorBytes];
                Assert.True(disc.Request(0));
                Assert.True(disc.CopyRequestedSector(sector));
                Assert.Equal(0xBC, sector[16]);
                Assert.False(sector.AsSpan(17, 2047).ContainsAnyExcept((byte)0));
            }
            // Preflight must read only the small sheet. A damaged data
            // checksum must fail on mount before the guest can see it.
            var directory = "PK\u0001\u0002"u8;
            archive[archive.AsSpan().LastIndexOf(directory) + 16] ^= 1;
            File.WriteAllBytes(path, archive);
            LightweightCd32DiscImage.CheckReferences(path);
            Assert.Contains("map.iso", Assert.Throws<InvalidDataException>(() => LightweightCd32DiscImage.Open(path)).Message);
            archive[archive.AsSpan().IndexOf(directory) + 16] ^= 1;
            File.WriteAllBytes(path, archive);
            Assert.Contains("boot.cue", Assert.Throws<InvalidDataException>(() => LightweightCd32DiscImage.CheckReferences(path)).Message);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void ZipWithMultipleDiscsRequiresSelectionAndRejectsReferencesOutsideTheArchive()
    {
        var path = Path.Combine(Path.GetTempPath(), $"copper-cd32-{Guid.NewGuid():N}.zip");
        try
        {
            using (var zip = ZipFile.Open(path, ZipArchiveMode.Create))
            {
                foreach (var name in new[] { "first.cue", "second.cue" })
                {
                    using var cue = new StreamWriter(zip.CreateEntry(name).Open());
                    cue.Write("""
                        FILE "../disc.iso" BINARY
                          TRACK 01 MODE1/2048
                            INDEX 01 00:00:00
                        """);
                }
            }
            Assert.Equal(["first.cue", "second.cue"], LightweightA500Machine.ListCd32ArchiveDiscs(path));
            Assert.Contains("Select one", Assert.Throws<InvalidDataException>(() => LightweightCd32DiscImage.Open(path)).Message);
            Assert.Contains("leaves the archive", Assert.Throws<InvalidDataException>(() =>
                LightweightCd32DiscImage.Open(path + "#/first.cue")).Message);
        }
        finally { File.Delete(path); }
    }

    [Theory]
    [InlineData(417, 0x90, 10)] // 44.1 kHz rounds the last 468 frames up to one CD sector.
    [InlineData(384, 0x94, 9)]  // 48 kHz converts 640 source frames per CD sector.
    public void CueMp3SectorsUseDecodedDurationAndSupportRandomReads(int mpegFrameBytes, byte rateHeader, int audioSectors)
    {
        var directory = Directory.CreateTempSubdirectory("copper-mp3-cue-");
        var iso = Path.Combine(directory.FullName, "disc.iso");
        var mp3 = Path.Combine(directory.FullName, "audio.mp3");
        var cue = Path.Combine(directory.FullName, "disc.cue");
        try
        {
            File.WriteAllBytes(iso, new byte[2048]);
            // MPEG-1 Layer III stereo, five silent frames with 1152 samples each.
            var encoded = new byte[5 * mpegFrameBytes];
            for (var offset = 0; offset < encoded.Length; offset += mpegFrameBytes)
            {
                encoded[offset] = 0xFF;
                encoded[offset + 1] = 0xFB;
                encoded[offset + 2] = rateHeader;
            }
            File.WriteAllBytes(mp3, encoded);
            File.WriteAllText(cue, """
                FILE "disc.iso" BINARY
                  TRACK 01 MODE1/2048
                    INDEX 01 00:00:00
                FILE "audio.MP3" MP3
                  TRACK 02 AUDIO
                    PREGAP 00:00:02
                    INDEX 01 00:00:00
                """);

            using var disc = LightweightCd32DiscImage.Open(cue);
            const int start = 3;
            Assert.Equal(start + audioSectors, disc.SectorCount);
            Assert.Equal(new LightweightCd32DiscImage.Track(2, start, 1, true), disc.GetTrack(start));
            var sector = new byte[LightweightCd32DiscImage.RawSectorBytes];
            foreach (var lba in new[] { start + audioSectors - 1, start + 3, start + 4, start, 1 })
            {
                Array.Fill(sector, (byte)0xFF);
                Assert.True(disc.Request(lba));
                Assert.True(disc.CopyRequestedSector(sector));
                Assert.All(sector, value => Assert.Equal(0, value));
            }
            Assert.False(disc.Request(start + audioSectors));
        }
        finally
        {
            File.Delete(cue);
            File.Delete(iso);
            File.Delete(mp3);
            directory.Delete();
        }
    }

    [Theory]
    [InlineData(0x10, 104)] // 32 kbit/s, 44.1 kHz
    [InlineData(0x14, 96)]  // 32 kbit/s, 48 kHz
    public void SeekingIntoMp3ReconstructsTheContinuousSamplesIncludingTheBitReservoir(byte rate, int bytes)
    {
        var directory = Directory.CreateTempSubdirectory("copper-mp3-seek-");
        var cue = Path.Combine(directory.FullName, "disc.cue");
        var track = Path.Combine(directory.FullName, "music.mp3");
        try
        {
            // Mono MPEG-1 Layer III. Each granule contains one nonzero
            // coefficient. Its three entropy bits are stored up to four frames
            // earlier, exercising more history than a single frame of preroll.
            var encoded = new byte[bytes * 40];
            for (var frame = 0; frame < 40; frame++)
            {
                var bit = frame * bytes * 8;
                void Put(int value, int width)
                {
                    for (var b = width - 1; b >= 0; b--, bit++)
                        encoded[bit >> 3] |= (byte)(((value >> b) & 1) << (7 - (bit & 7)));
                }
                Put(0xFFFB, 16);
                Put(rate, 8);
                Put(0xC0, 8);
                var back = Math.Min(4, frame);
                Put(back * (bytes - 21 - 1), 9); // Reservoir excludes the header and side information.
                Put(0, 9); // private and scale factor selection
                for (var granule = 0; granule < 2; granule++)
                {
                    Put(3, 12);
                    Put(1, 9);
                    Put(206 + (frame + granule) % 4, 8);
                    Put(0, 5);
                    Put(1, 5);
                    Put(0, 20);
                }
                bit -= back * (bytes - 1) * 8;
                Put(2 + (frame % 3 == 1 ? 1 : 0), 3);
                Put(2 + (frame % 5 == 3 ? 1 : 0), 3);
            }
            File.WriteAllBytes(track, encoded);
            File.WriteAllText(cue, """
                FILE "music.mp3" MP3
                  TRACK 01 AUDIO
                    INDEX 01 00:00:00
                """);
            static byte[] ReadSector(LightweightCd32DiscImage image, int lba)
            {
                var data = new byte[LightweightCd32DiscImage.RawSectorBytes];
                Assert.True(image.Request(lba));
                Assert.True(image.CopyRequestedSector(data));
                return data;
            }

            using var continuous = LightweightCd32DiscImage.Open(cue);
            var expected = Enumerable.Range(0, continuous.SectorCount).Select(i => ReadSector(continuous, i)).ToArray();
            Assert.Contains(expected[38], value => value != 0);
            using var reopened = continuous.Reopen();
            foreach (var lba in new[] { 38, 39, 40, 4, 42, 0, expected.Length - 1, 8, 9 })
                Assert.Equal(expected[lba], ReadSector(reopened, lba));
        }
        finally
        {
            File.Delete(cue);
            File.Delete(track);
            directory.Delete();
        }
    }

    [Fact]
    public void CueAudioPlaysAndPausesInTheMachinePcmStream()
    {
        var stem = Path.Combine(Path.GetTempPath(), $"copper disc {Guid.NewGuid():N}");
        var bin = stem + ".bin";
        var cue = stem + ".cue";
        var image = new byte[20 * 2352];
        for (var lba = 0; lba < 4; lba++)
        {
            image.AsSpan(lba * 2352 + 1, 10).Fill(0xFF);
            image[lba * 2352 + 15] = 1;
        }
        for (var sample = 4 * 2352; sample < image.Length; sample += 4)
        {
            BinaryPrimitives.WriteInt16LittleEndian(image.AsSpan(sample), 1200);
            BinaryPrimitives.WriteInt16LittleEndian(image.AsSpan(sample + 2), -2200);
        }
        File.WriteAllBytes(bin, image);
        File.WriteAllText(cue, $"""
            FILE "{Path.GetFileName(bin)}" BINARY
              TRACK 01 MODE1/2352
                INDEX 01 00:00:00
              TRACK 02 AUDIO
                INDEX 01 00:00:04
            """);
        try
        {
            using var machine = Create();
            machine.MountCd32Image(cue);
            var cd = new AkikoRegisters(machine);
            cd.Advance(454);
            Assert.Equal(new byte[] { 0x0A, 1, 0xF4 }, cd.ReadPacket(3));
            cd.SendPacket([4, 0, 0x02, 0x04, 0, 0x02, 0x20, 0, 0, 0, 0, 0]);
            Assert.Equal(new byte[] { 4, 0x42, 0xB9 }, cd.ReadPacket(3));
            machine.ExecuteFrame();
            Assert.Equal(1200, machine.AudioSamples.Span[^2]);
            Assert.Equal(-2200, machine.AudioSamples.Span[^1]);
            cd.Advance(0);
            Assert.Equal(new byte[] { 4, 0x0B, 0xF0 }, cd.ReadPacket(3));

            cd.SendPacket([0x12]);
            Assert.Equal(new byte[] { 0x12, 9, 0xE4 }, cd.ReadPacket(3));
            machine.ExecuteFrame();
            Assert.Equal(0, machine.AudioSamples.Span[^2]);
            Assert.Equal(0, machine.AudioSamples.Span[^1]);
            machine.ExecuteFrame();
            Assert.All(machine.AudioSamples.ToArray(), sample => Assert.Equal(0, sample));

            cd.Advance(0);
            cd.SendPacket([0x23]);
            Assert.Equal(new byte[] { 0x23, 9, 0xD3 }, cd.ReadPacket(3));
            machine.ExecuteFrame();
            Assert.Equal(1200, machine.AudioSamples.Span[^2]);
            Assert.Equal(-2200, machine.AudioSamples.Span[^1]);
        }
        finally
        {
            File.Delete(cue);
            File.Delete(bin);
        }
    }

    [Theory]
    [InlineData(0xB90000u)]
    [InlineData(0xB9FE00u)]
    [InlineData(0xCFFE00u)]
    public void CustomMirrorsStrobeBothWordsOfAnInterruptRegisterAccess(uint mirror)
    {
        using var machine = Create();
        long cycle = 20;
        machine.WriteLong(0xDFF09A, 0x7FFF7FFF, ref cycle, Write);
        machine.WriteLong(mirror + 0x9A, 0x81018002, ref cycle, Write);
        Assert.Equal(0x01010002u, machine.ReadLong(0xDFF01C, ref cycle, Read));
        Assert.Equal(0x01010002u, machine.ReadLong(mirror + 0x1C, ref cycle, Read));
        machine.WriteLong(mirror + 0x9A, 0x00010002, ref cycle, Write);
        Assert.Equal(0x01000000u, machine.ReadLong(0xDFF01C, ref cycle, Read));
    }

    [Fact]
    public void C2pMirrorsReadTheCurrentPlaneAndOnlyThePrimaryPortAdvancesIt()
    {
        using var machine = Create();
        var cd = new AkikoRegisters(machine);
        for (var i = 0; i < 8; i++) cd.Long(0x38, 0x01030103);
        Assert.Equal(uint.MaxValue, cd.Long(0x78));
        Assert.Equal(0xFFFF, cd.Word(0x7FFA));
        Assert.Equal(uint.MaxValue, cd.Long(0x38));
        Assert.Equal(0x55555555u, cd.Long(0x78));
        Assert.Equal(0x55, cd.Byte(0x3B));
        Assert.Equal(0u, cd.Long(0x78));
    }

    [Fact]
    public void PowerOnWithEmptyTrayReportsAnOpenDoorBeforeFirstInsertion()
    {
        using var machine = Create();
        var cd = new AkikoRegisters(machine);
        cd.SendPacket([0x17]);
        var info = cd.ReadPacket(21);
        Assert.Equal(0x17, info[0]);
        Assert.Equal(0, info[1] & 1);
        Assert.Equal(255, info.Sum(b => b) & 255);
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".iso");
        try
        {
            File.WriteAllBytes(path, new byte[2048 * 32]);
            machine.MountCd32Image(path);
            cd.Advance(2000);
            Assert.Equal(new byte[] { 0x0A, 1, 0xF4 }, cd.ReadPacket(3));
            cd.SendPacket([0x27]);
            Assert.Equal(1, cd.ReadPacket(21)[1] & 1);
            machine.EjectCd32Disc();
            cd.Advance(2000);
            Assert.Equal(new byte[] { 0x0A, 0, 0xF5 }, cd.ReadPacket(3));
            cd.SendPacket([0x37]);
            Assert.Equal(0, cd.ReadPacket(21)[1] & 1);
        }
        finally { machine.EjectCd32Disc(); File.Delete(path); }
    }

    [Fact]
    public void PioReadDuringReceiveDmaAcknowledgesTheInterruptAndKeepsThePacket()
    {
        using var machine = Create();
        var cd = new AkikoRegisters(machine);
        cd.SendPacket([0x10]);
        const uint driveRx = 0x20000000;
        cd.Long(0x24, 0x20000000); // RX index equals its comparator, so no DMA byte can retire.
        Assert.Equal(driveRx, cd.Long(0x04) & driveRx);
        Assert.Equal(0u, cd.Long(0x28));
        Assert.Equal(0u, cd.Long(0x04) & driveRx);
        cd.Long(0x24, 0);
        Assert.Equal(new byte[] { 0x10, 0xEF }, cd.ReadPacket(2));
    }

    [Theory]
    [InlineData(0x31, 2)]
    [InlineData(0x48, 4)]
    [InlineData(0x59, 1)]
    public void DriveWaitsForTheCompletePacketIncludingTheChecksum(int tag, int payloadBytes)
    {
        using var machine = Create();
        var cd = new AkikoRegisters(machine);
        cd.Byte(0x28, (byte)tag);
        for (int i = 1; i < payloadBytes; i++) cd.Byte(0x28, 0);
        cd.Advance(454);
        Assert.Equal(0u, cd.Long(4) & 0x20000000u);
        cd.Byte(0x28, (byte)(255 - tag));
        cd.Advance(454);
        Assert.Equal(0x20000000u, cd.Long(4) & 0x20000000u);
        var packet = cd.ReadPacket(3);
        Assert.Equal(tag == 0x31 ? 0x31 : (tag & 240) | 5, packet[0]);
        Assert.Equal(255, packet.Sum(x => x) & 255);
        cd.SendPacket([0x60]);
        Assert.Equal(new byte[] { 0x60, 0x9F }, cd.ReadPacket(2));
    }

    private static LightweightA500Machine Fork(LightweightA500Machine machine)
    {
        using var buffer = new MemoryStream();
        machine.SaveState(buffer);
        buffer.Position = 0;
        return machine.CreateStateCandidate(buffer);
    }

    [Fact]
    public void RestoreMidShiftAndMidCommandPreservesTheLatchedButtonsAndRingPosition()
    {
        using var machine = Create();
        long cycle = machine.Cycle;
        machine.SetCd32PadButtons(1, LightweightCd32Buttons.Red | LightweightCd32Buttons.Green | LightweightCd32Buttons.Play);
        machine.WriteWord(0xDFF034, 0x2000, ref cycle, Write);
        machine.WriteByte(0xBFE201, 0x83, ref cycle, Write);
        machine.WriteByte(0xBFE001, 0x80, ref cycle, Write);
        machine.WriteByte(0xBFE001, 0, ref cycle, Write);
        machine.SetCd32PadButtons(1, LightweightCd32Buttons.None);
        const uint rings = 0x10000;
        machine.WriteWord(rings + 0x200, 0x00FF, ref cycle, Write);
        var cd = new AkikoRegisters(machine);
        cd.Long(0x14, rings);
        cd.Long(0x08, 0x18000000);
        cd.Long(0x24, 0x60000000);
        cd.Byte(0x1D, 2);
        cd.Byte(0x1F, 2);
        cd.Advance(machine.LineStartCycle + 3 * LightweightClock.CpuCyclesPerLine + 64 - machine.Cycle);
        Assert.Equal(1, cd.Byte(0x19));
        Assert.Equal(0, cd.Byte(0x1A));
        using var resumed = Fork(machine);
        foreach (var m in new[] { machine, resumed })
        {
            var now = m.Cycle;
            // Blue already shifted. Red, yellow, green, forward, reverse, play and the two ID levels.
            foreach (var high in new[] { false, true, false, true, true, false, true, false })
            {
                Assert.Equal(high, (m.ReadWord(0xDFF016, ref now, Read) & 0x4000) != 0);
                m.WriteByte(0xBFE001, 0x80, ref now, Write);
                m.WriteByte(0xBFE001, 0, ref now, Write);
            }
            var restored = new AkikoRegisters(m);
            restored.Advance(LightweightClock.CpuCyclesPerLine);
            Assert.Equal(2, restored.Byte(0x19));
            Assert.Equal(2, restored.Byte(0x1A));
            Assert.Equal(0x18000000u, restored.Long(0x04) & 0x18000000);
            Assert.Equal(0x00FF, m.ReadChipWordDma(rings));
        }
        Assert.Equal(machine.Cycle, resumed.Cycle);
    }

    [Fact]
    public void RestoredCdAudioRetainsSectorAndResamplerPhase()
    {
        var stem = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var bin = stem + ".bin";
        var cue = stem + ".cue";
        var samples = new byte[30 * 2352];
        for (var i = 0; i < samples.Length; i += 2)
            BinaryPrimitives.WriteInt16LittleEndian(samples.AsSpan(i), (short)(i * 13 - 1200));
        File.WriteAllBytes(bin, samples);
        File.WriteAllText(cue, $"""
            FILE "{Path.GetFileName(bin)}" BINARY
              TRACK 01 AUDIO
                INDEX 01 00:00:00
            """);
        try
        {
            using var machine = Create();
            machine.MountCd32Image(cue);
            var cd = new AkikoRegisters(machine);
            cd.Advance(454);
            Assert.Equal(new byte[] { 0x0A, 1, 0xF4 }, cd.ReadPacket(3));
            cd.SendPacket([4, 0, 0x02, 0, 0, 0x02, 0x30, 0, 0, 0, 0, 0]);
            Assert.Equal(new byte[] { 4, 0x42, 0xB9 }, cd.ReadPacket(3));
            machine.ExecuteFrame();
            using var resumed = Fork(machine);
            for (var i = 0; i < 10; i++)
            {
                machine.ExecuteFrame();
                resumed.ExecuteFrame();
                Assert.Contains(machine.AudioSamples.ToArray(), sample => sample > 10000);
                Assert.True(machine.AudioSamples.Span.SequenceEqual(resumed.AudioSamples.Span));
            }
        }
        finally
        {
            File.Delete(bin);
            File.Delete(cue);
        }
    }

    private sealed class AkikoRegisters(LightweightA500Machine machine)
    {
        private long _cycle = machine.Cycle;
        internal ushort PaulaInterruptRequests => machine.ReadWord(0xDFF01E, ref _cycle, Read);
        internal void Advance(long cycles)
        {
            _cycle = machine.Cycle + cycles;
            machine.AdvanceHardwareTo(_cycle);
        }
        internal byte Byte(uint offset) => machine.ReadByte(0xB80000 + offset, ref _cycle, Read);
        internal void Byte(uint offset, byte value) => machine.WriteByte(0xB80000 + offset, value, ref _cycle, Write);
        internal ushort Word(uint offset) => machine.ReadWord(0xB80000 + offset, ref _cycle, Read);
        internal void Word(uint offset, ushort value) => machine.WriteWord(0xB80000 + offset, value, ref _cycle, Write);
        internal uint Long(uint offset) => machine.ReadLong(0xB80000 + offset, ref _cycle, Read);
        internal void Long(uint offset, uint value) => machine.WriteLong(0xB80000 + offset, value, ref _cycle, Write);
        internal byte[] ReadPacket(int length)
        {
            var bytes = new byte[length];
            for (var i = 0; i < length; i++) bytes[i] = Byte(0x28);
            return bytes;
        }
        internal void SendPacket(ReadOnlySpan<byte> packet)
        {
            byte checksum = 0xFF;
            foreach (var data in packet)
            {
                Byte(0x28, data);
                checksum = unchecked((byte)(checksum - data));
            }
            Byte(0x28, checksum);
            Advance(454);
        }
    }

    private static LightweightA500Machine Create(int fastRamBytes = 0)
    {
        var machine = new LightweightA500Machine(LightweightA500Configuration.CreateCd32() with { FastRamBytes = fastRamBytes });
        if (fastRamBytes != 0)
        {
            long cycle = 0;
            machine.WriteByte(0xE8004A, 0, ref cycle, Write);
            machine.WriteByte(0xE80048, 0x20, ref cycle, Write);
            Assert.Equal(0x200000u, machine.FastRamBase);
        }
        return machine;
    }
}
