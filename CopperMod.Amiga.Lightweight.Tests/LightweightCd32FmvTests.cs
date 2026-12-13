using System.Buffers.Binary;
using Copper68k;
using Xunit;

namespace CopperMod.Amiga.Lightweight.Tests;

public sealed class LightweightCd32FmvTests
{
    private const int Hz = 7093790;

    private static byte[] Expansion(int revision = 30)
    {
        // Only a synthetic Autoconfig header. No guest ROM code or media.
        var image = new byte[262144];
        byte[] fields = [0xD5, 0x6A, 0xC0, 0, 2, 2, 0, 40, 0, (byte)revision, 0, 128];
        for (int i = 0; i < fields.Length; i++)
        {
            int encoded = fields[i] ^ (i == 0 ? 0 : 255);
            image[i * 4] = (byte)(encoded & 0xF0);
            image[i * 4 + 2] = (byte)(encoded << 4);
        }
        return image;
    }

    private static LightweightCd32Fmv Board(Action<LightweightCd32FmvAccess>? observe = null)
    {
        var board = new LightweightCd32Fmv(Expansion(), Hz, observe);
        board.Configure(0x200000);
        board.Write(0x70020, 2, 1, 0);
        Command(board, 0, 0x0105, 3); // the PAL driver selects 50Hz
        return board;
    }

    private static void Command(LightweightCd32Fmv board, long cycle, params ushort[] words)
    {
        board.Write(0x70088, 2, 0, cycle);
        foreach (var word in words) board.Write(0x7008C, 2, word, cycle);
        board.Write(0x70056, 2, 1, cycle);
    }

    private static uint Host(LightweightCd32Fmv board, int register, long cycle = 0)
    {
        board.Write(0x70088, 2, (ushort)register, cycle);
        return board.Read(0x7008C, 2, cycle);
    }

    [Fact]
    public void FittingRequiresConsoleValidHeaderAndAddressSpace()
    {
        var console = LightweightA500Configuration.CreateCd32();
        Assert.Throws<ArgumentException>(() => new LightweightA500Machine(new() { Cd32FmvRom = Expansion() }));
        Assert.Throws<ArgumentException>(() => new LightweightA500Machine(console with { Cd32FmvRom = new byte[262144] }));
        Assert.Throws<ArgumentException>(() => new LightweightA500Machine(console with { Cd32FmvRom = new byte[127] }));
        Assert.Throws<ArgumentException>(() => new LightweightA500Machine(console with { Cd32FmvRom = Expansion(), FastRamBytes = 8388608 }));
        using var machine = new LightweightA500Machine(console);
        Assert.Null(machine.InspectCd32()!.Fmv);
        Assert.Null(machine.Cd32FmvBase);
    }

    [Fact]
    public void CpuStrobesRamRomAndAutoIncrementPortsIncludingLongAndUnaligned()
    {
        using var m = new LightweightA500Machine(LightweightA500Configuration.CreateCd32() with
            { Cd32FmvRom = Expansion(), FastRamBytes = 524288 });
        long c = m.Cycle;
        void Base(byte value)
        {
            m.WriteByte(0xE8004A, 0, ref c, M68kBusAccessKind.CpuDataWrite);
            m.WriteByte(0xE80048, value, ref c, M68kBusAccessKind.CpuDataWrite);
        }
        Base(0x20);
        Assert.Equal(0x200000u, m.Cd32FmvBase);
        Base(0x30);
        Assert.Equal(0x300000u, m.FastRamBase);
        m.WriteWord(0x200000, 0xF00D, ref c, M68kBusAccessKind.CpuDataWrite);
        Assert.Equal(0xD000, m.ReadWord(0x200000, ref c, M68kBusAccessKind.CpuDataRead));
        Assert.True(m.TryTransferCd32FastPort(0x280001, 4, ref c, true, out _, 0x1234ABCD));
        Assert.True(m.TryTransferCd32FastPort(0x280001, 4, ref c, false, out var value));
        Assert.Equal(0x1234ABCDu, value);
        // Start the microapplication and issue PLAY before the two data strobes.
        m.WriteWord(0x270020, 1, ref c, M68kBusAccessKind.CpuDataWrite);
        m.WriteWord(0x270088, 0, ref c, M68kBusAccessKind.CpuDataWrite);
        m.WriteWord(0x27008C, 0x000D, ref c, M68kBusAccessKind.CpuDataWrite);
        m.WriteWord(0x270056, 1, ref c, M68kBusAccessKind.CpuDataWrite);
        Assert.True(m.TryTransferCd32FastPort(0x260000, 4, ref c, true, out _, 0x00112233));
        Assert.Equal(4, m.InspectCd32()!.Fmv!.Bytes);
        m.WriteWord(0x270088, 7, ref c, M68kBusAccessKind.CpuDataWrite);
        m.WriteWord(0x27008C, 0x1234, ref c, M68kBusAccessKind.CpuDataWrite);
        Assert.Equal(8, m.ReadWord(0x270088, ref c, M68kBusAccessKind.CpuDataRead));
        m.Reset();
        Assert.Null(m.Cd32FmvBase);
        Assert.Equal(0, m.InspectCd32()!.Fmv!.Bytes);
    }

    [Fact]
    public void FirmwareWritesAdvanceOneInstructionPerPairEvenAcrossRestore()
    {
        // CL450 §§8.4.1-3. IMEM is 512 x 32, TMEM is 128 x 16.
        var b = new LightweightCd32Fmv(Expansion(), Hz, null);
        b.Write(0x7003E, 2, 0xFFFF, 0);
        Assert.Equal(0x3FEu, b.Read(0x7003E, 2, 0));
        b.Write(0x70042, 2, 0x1234, 1);
        Assert.Equal(0x3FEu, b.Read(0x7003E, 2, 2));
        b = Clone(b);
        b.Read(0x70042, 2, 3); // no read strobe on the write port
        b.Write(0x70042, 2, 0x5678, 4);
        Assert.Equal(0u, b.Read(0x7003E, 2, 4));
        b.Write(0x70042, 2, 0xABCD, 5);
        Assert.Equal(0u, b.Read(0x7003E, 2, 5));
        b.Write(0x70042, 2, 0xEF01, 6);
        Assert.Equal(2u, b.Read(0x7003E, 2, 6));
        b.Write(0x70038, 2, 0xFFFF, 7);
        b.Write(0x70046, 2, 0x1234, 8);
        Assert.Equal(0u, b.Read(0x70038, 2, 9));
        b.Write(0x70046, 2, 0x5678, 10);
        b.Write(0x70038, 2, 0x7F, 11);
        Assert.Equal(0x1234u, b.Read(0x70046, 2, 12, strobe: false));
        Assert.Equal(0x1234u, b.Read(0x70046, 2, 13));
        Assert.Equal(0x5678u, b.Read(0x70046, 2, 14));
    }

    [Fact]
    public void SoftwareResetHoldsCpuUntilClearedAndRestoresVector()
    {
        var b = Board();
        b.Write(0x70098, 2, 0xF234, 10);
        b.Write(0x7009C, 2, 0, 10);
        Assert.Equal(0x234u, b.Read(0x7009C, 2, 11));
        b.Write(0x70080, 2, 0x43, 12);
        Assert.Equal(0x40u, b.Read(0x70080, 2, 13) & 0x40);
        Assert.Equal(0xFu, b.Read(0x7009C, 2, 14));
        b.Write(0x70020, 2, 1, 15);
        Assert.Equal(0u, b.Read(0x70020, 2, 15));
        b.Write(0x70080, 2, 0x20, 16);
        b.Write(0x70022, 2, 0xFFFF, 17);
        b.Write(0x70026, 2, 0xFFFF, 18);
        b.Write(0x700AC, 2, 0xFFFF, 19);
        Assert.Equal(0x3FFu, b.Read(0x70022, 2, 20));
        Assert.Equal(0x12u, b.Read(0x70026, 2, 20));
        Assert.Equal(0xFFFu, b.Read(0x700AC, 2, 20));
        Command(b, 21, 0x000D);
        Assert.Equal(1u, b.Read(0x70056, 2, 22));
        b.Write(0x70020, 2, 1, 23);
        Assert.Equal(0u, b.Read(0x70056, 2, 24));
        Assert.Equal(0x22u, b.Read(0x70080, 2, 24));
        Assert.Equal("Stopped", b.Inspect(24).State);
    }

    [Fact]
    public void MacroResetClearsAllMailboxesButRetainsCounterAndVideoRegisters()
    {
        // CL450 table 10-1 distinguishes Reset() from a new firmware download.
        var b = Board();
        b.Write(0x700EC, 2, 14, 0);
        Assert.Equal(1u, b.Read(0x700EE, 2, 0));
        b.Write(0x700EC, 2, 18, 0);
        Assert.Equal(60u, b.Read(0x700EE, 2, 0));
        b.Write(0x700EE, 2, 73, 1);
        Command(b, 2, 0x8312, 0, 0, 5);
        Command(b, 3, 0x000D);
        b.Write(0x70080, 2, 0x20, 4);
        b.Write(0x70088, 2, 5, 5);
        for (int i = 5; i < 16; i++) b.Write(0x7008C, 2, (ushort)i, i + 1);
        b.Write(0x70090, 2, 0xC001, 17);
        long now = b.Inspect(Hz).Scr;
        Assert.True(now > 5);
        Command(b, Hz, 0x8000);
        Assert.Equal(now, b.Inspect(Hz).Scr);
        for (int i = 0; i < 16; i++) Assert.Equal(0u, Host(b, i, Hz));
        Assert.Equal(0x81u, b.Read(0x70090, 2, Hz));
        Assert.Equal(0x22u, b.Read(0x70080, 2, Hz));
        Assert.Equal(73u, b.Read(0x700EE, 2, Hz));
        Assert.False(b.InterruptAsserted);
    }

    [Fact]
    public void CmemReportsEmptyQuartersAndCFLevelBeforeTheDecoderStarts()
    {
        // CL450 tables 4-3, 8-5 and 8-6. CFLEVEL is cartridge status bit 11.
        var b = new LightweightCd32Fmv(Expansion(), Hz, null);
        b.Write(0x70080, 2, 0x20, 0); // swap data, CRE disabled
        b.Write(0x70084, 2, 0xFFE0, 0);
        Assert.Equal(0x1E0u, b.Read(0x70084, 2, 0));
        Assert.Equal(0u, b.Read(0x40000, 2, 0) & 0x800);
        b.Write(0x60000, 1, 0xDE, 0); // data strobes must be word-wide
        b.Write(0x70002, 2, 0xDEAD, 0); // internal read port
        Assert.Equal(0u, b.Read(0x70082, 2, 0));
        for (int used = 0; used <= 16; used++)
        {
            if (used > 0) b.Write(0x60040, 2, (ushort)(0x1000 | used), used);
            Assert.Equal((uint)(used << 8 | (used & 15) << 4), b.Read(0x70082, 2, used));
            uint expected = used switch { 0 => 0x1E0, <= 4 => 0x1C0, <= 8 => 0x180, <= 12 => 0x100, _ => 0 };
            foreach (ushort select in new ushort[] { 0, 2, 4, 8, 16, 0x1F })
            {
                b.Write(0x70084, 2, select, used);
                Assert.Equal(expected | select, b.Read(0x70084, 2, used));
                Assert.Equal((expected & (select << 4)) != 0, (b.Read(0x40000, 2, used) & 0x800) != 0);
            }
            if (used == 8) b = Clone(b);
        }
        b.Write(0x60000, 2, 0xFFFF, 20);
        Assert.Equal(0x1000u, b.Read(0x70082, 2, 21));
        Assert.Equal(0x0110u, b.Read(0x70002, 2, 22));
        Assert.Equal(0x0110u, b.Read(0x70002, 2, 23));
        Assert.Equal(0u, b.Read(0x90000, 2, 23));
        b.Write(0x70080, 2, 1, 24);
        b.Write(0x60000, 2, 0x1234, 25);
        Assert.Equal(0u, b.Read(0x70082, 2, 26));
        Assert.Equal(0x1FFu, b.Read(0x70084, 2, 27));
    }

    [Fact]
    public void CmemBackpressureDoesNotOverwriteUnconsumedPictures()
    {
        var b = Board();
        Command(b, 0, 0x000D);
        b.Write(0x70084, 2, 4, 0);
        b.Write(0x70080, 2, 0x20, 0);
        for (int i = 0; i < 6; i++) b.Write(0x60000, 2, (ushort)(i + 1), i);
        Assert.Equal(0x660u, b.Read(0x70082, 2, 6));
        Assert.Equal(0u, b.Read(0x90000, 2, 7));
        Assert.Equal(0u, b.Read(0x70080, 2, 7) & 4);
        b = Clone(b);
        b.Write(0x70080, 2, 0x22, 8);
        Assert.Equal(0x100u, b.Read(0x90000, 2, 100));
        Assert.Equal(0x200u, b.Read(0x90002, 2, 100));
        b.Write(0x70080, 2, 2, 100);
        for (int i = 6; i < 32768 + 5; i++) b.Write(0x60000, 2, (ushort)(i + 1), 100 + i);
        Assert.Equal(0x100u, b.Read(0x90000, 2, 33000));
        Assert.Equal(0x8000u, b.Read(0x9FFFE, 2, 33000));
        Assert.Equal(0x550u, b.Read(0x70082, 2, 33000));
        Assert.Equal(0x8001u, b.Read(0x70002, 2, 33001));
        Assert.Equal(6u, b.Read(0x70080, 2, 33001));
        Assert.Equal(0u, b.Read(0x40000, 2, 33001) & 0x800);
        Command(b, 33002, 0x8102, 0);
        Assert.Equal(0u, b.Read(0x70082, 2, 33003));
        Assert.Equal(2u, b.Read(0x70080, 2, 33003));
        Assert.Equal(0x800u, b.Read(0x40000, 2, 33003) & 0x800);
    }

    [Theory]
    [InlineData(10)]
    [InlineData(12)]
    [InlineData(14)]
    public void CmemIncompletePacketReportsOnlyUndeliveredWords(int bytes)
    {
        var accesses = new List<LightweightCd32FmvAccess>();
        var b = Board(accesses.Add);
        Command(b, 0, 0x000D);
        Command(b, 0, 0x0408, (ushort)(bytes + 2), 0, 0, 0);
        Feed(b, GrayPictures()[..bytes]);
        Advance(b, Hz / 2);
        var gap = Assert.Single(accesses, x => x.Kind == "STARVE");
        Assert.Equal(2, gap.Extra - gap.Value);
        Assert.DoesNotContain(accesses, x => x.Kind == "END");
    }

    [Fact]
    public void ClockWrapPauseThresholdAndTwoStageInterruptAcknowledgement()
    {
        var b = Board();
        Command(b, 0, 0x0104, 0x400);
        Command(b, 0, 0x0103, 0x2000);
        Command(b, 0, 0x0408, 8, 0, 0, 0);
        Command(b, 0, 0x8312, 7, 0x7FFF, 0x7FFF);
        Command(b, 0, 0x000D);
        b.Write(0x60000, 2, 0, 0);
        b.Step(b.NextCycle);
        Assert.True(b.InterruptAsserted);
        Assert.Equal(0x4800u, b.Read(0x40000, 2, 5000));
        Assert.Equal(0x400u, Host(b, 10));
        b.Write(0x70090, 2, 0x81, 5000);
        Assert.False(b.InterruptAsserted);
        b.Step(b.NextCycle);
        Assert.False(b.InterruptAsserted);
        b.Write(0x70088, 2, 10, 8000);
        b.Write(0x7008C, 2, 0, 8000);
        b.Step(b.NextCycle);
        Assert.True(b.InterruptAsserted);
        // Complete the initial transfer so the PAUSE below is not stalled
        // in a decoder underflow. The first 0000 word is already in RAM.
        var stream = GrayPictures(pictures: 32);
        Command(b, 11000, 0x0408, (ushort)(stream.Length - 8), 0, 0, 0);
        Feed(b, stream[2..], 11000);
        Advance(b, Hz);
        // U202 is a 40 MHz oscillator. CL450 §13.3.1 fixes Div at 444.
        Assert.Equal(40_000_000L / 444 - 1, b.Inspect(Hz).Scr);
        Command(b, Hz, 0x000E);
        Assert.Equal(b.Inspect(Hz).Scr, b.Inspect(Hz * 2).Scr);
        Command(b, Hz * 2, 0x8312, 0x8000, 0, 0);
        Assert.Equal(90_089u, ((Host(b, 1) & 7) << 30) | (Host(b, 2) << 15) | Host(b, 3));
        Command(b, Hz * 2, 0x8000);
        Assert.False(b.InterruptAsserted);
    }

    [Fact]
    public void ReadyNeedsAPacketAndNoMoreThanSixOutstandingBytes()
    {
        // CL450 manual §§11.6.1 and 12.3, RDY. Buffer level alone cannot
        // signal readiness to an elementary-stream host without NewPacket.
        var b = Board();
        Command(b, 0, 0x0104, 0x0400);
        Command(b, 0, 0x000D);
        b.Step(b.NextCycle);
        Assert.Equal(0u, Host(b, 10));
        Command(b, 5000, 0x0408, 10, 0, 0, 0);
        Command(b, 5000, 0x0408, 4, 0, 0, 0);
        for (int i = 0; i < 3; i++) b.Write(0x60000, 2, 0, 5000);
        b.Step(b.NextCycle);
        Assert.Equal(0u, Host(b, 10));
        b.Write(0x60000, 2, 0, 8000);
        b.Step(b.NextCycle);
        Assert.Equal(0x0400u, Host(b, 10));
        b.Write(0x70090, 2, 0x81, 11000);
        b.Write(0x70088, 2, 10, 11000);
        b.Write(0x7008C, 2, 0, 11000);
        Command(b, 11000, 0x8102, 0);
        b.Step(b.NextCycle);
        Assert.Equal(0u, Host(b, 10));
    }

    [Fact]
    public void IdleAcceptsCommandsButDoesNotReceiveBitstreamData()
    {
        var b = Board();
        Command(b, 0, 0x0408, 8, 0x8000, 0, 0);
        b.Write(0x60000, 2, 0xAABC, 1);
        Command(b, 2, 0x8001);
        Assert.Equal(0u, Host(b, 11, 3));
        Command(b, 4, 0x000D);
        b.Write(0x60000, 2, 0xAABC, 5);
        Command(b, 6, 0x8001);
        Assert.Equal(2u, Host(b, 11, 7));
    }

    [Fact]
    public void UnderflowStallsOrdinaryCommandsWhileUrgentCommandsRemainServiceable()
    {
        var b = Board();
        Command(b, 0, 0x0104, 0x100);
        Command(b, 0, 0x000D);
        var video = GrayPictures();
        Feed(b, video[..12]);
        Advance(b, 4000);
        Assert.Equal(0x100u, Host(b, 10, 4000));
        Acknowledge(b, 4100);
        Command(b, 4200, 0x0104, 0);
        Command(b, 4300, 0x000E);
        Command(b, 4400, 0x8312, 0, 0, 4321);
        Assert.Equal(4321L, b.Inspect(4400).Scr);
        Assert.Equal("Playing", b.Inspect(4400).State);
        b = Clone(b);
        Advance(b, 8000);
        Assert.Equal(0x100u, Host(b, 10, 8000));
        Acknowledge(b, 8100);
        Feed(b, video[12..], 8200);
        Advance(b, 12000);
        Assert.Equal(1, b.Inspect(12000).Picture);
        Assert.Equal("Paused", b.Inspect(12000).State);
        Assert.Equal(0u, Host(b, 10, 12000));
    }

    [Fact]
    public void FirstPauseStillDecodesTheInitialPlaySetupReference()
    {
        var b = Board();
        Command(b, 0, 0x0104, 0x40);
        Command(b, 0, 0x000E);
        Feed(b, GrayPictures());
        b = Clone(b);
        Advance(b, 4000);
        Assert.Equal("Paused", b.Inspect(4000).State);
        Assert.Equal(0x40u, Host(b, 10, 4000));
        Assert.Equal(0u, b.Read(0x80032, 2, 4000));
        Assert.Equal(0, b.Inspect(4000).Picture); // reference waits for reordering
        Command(b, 5000, 0x000B);
        Advance(b, 9000);
        Assert.Equal(1u, b.Read(0x80032, 2, 9000));
        Assert.Equal(1, b.Inspect(9000).Picture);
    }

    [Fact]
    public void TwoQueuedStepsDecodeInOrderAcrossASnapshotAndDoNotLosePacketTimestamps()
    {
        var events = new List<LightweightCd32FmvAccess>();
        var b = Board(events.Add);
        var stream = GrayPictures();
        Command(b, 0, 0x000B);
        Command(b, 1, 0x000B);
        Command(b, 2, 0x0408, (ushort)stream.Length, 0x8000, 0, 125);
        Feed(b, stream, 3);
        Advance(b, 4000);
        Assert.Equal(new long[] { 125 }, events.Where(e => e.Kind == "PIC").Select(e => e.Extra));
        Assert.Equal("Single", b.Inspect(4000).State);
        b = Clone(b);
        Advance(b, 9000);
        Assert.Equal("Paused", b.Inspect(9000).State);
        Assert.Equal(2, b.Inspect(9000).Picture);
        Assert.Equal(2u, b.Read(0x80032, 2, 9000));
    }

    [Fact]
    public void CommandFifoRetains126UnconsumedPacketsAndFlushReclaimsAllOfThem()
    {
        var b = Board();
        Command(b, 0, 0x0104, 1);
        for (int pass = 0; pass < 3; pass++)
        {
            for (int i = 0; i < 126; i++) Command(b, pass, 0x0408, 2, 0, 0, 0);
            b = Clone(b);
            Assert.Equal(0u, Host(b, 10, pass));
            Command(b, pass, 0x0408, 2, 0, 0, 0);
            Assert.Equal(1u, Host(b, 10, pass));
            Acknowledge(b, pass);
            Command(b, pass, 0x8102, 0);
        }
    }

    [Fact]
    public void WrappedPacketReaderDoesNotBlockControlCommandsOrStealLaterTimestamps()
    {
        var events = new List<LightweightCd32FmvAccess>();
        var b = Board(events.Add);
        for (int i = 0; i < 120; i++) Command(b, 0, 0x0103, 4096);
        var stream = GrayPictures();
        Command(b, 1, 0x000B);
        for (int i = 0; i < 24; i++)
            Command(b, 2, 0x0408, 2, 0x8000, 0, (ushort)i);
        Command(b, 3, 0x000B);
        Command(b, 4, 0x0408, (ushort)(stream.Length - 48), 0x8000, 0, 24);
        Feed(b, stream, 5);
        Advance(b, 9000);
        var second = 16 + stream.AsSpan(16).IndexOf(new byte[] { 0, 0, 1, 0 });
        Assert.Equal(new long[] { 6, second / 2 }, events.Where(e => e.Kind == "PIC").Select(e => e.Extra));
        Assert.Equal("Paused", b.Inspect(9000).State);
    }

    [Fact]
    public void ResetAbortsQueuedCommandsAndOddPacketSizesAreRejected()
    {
        var b = Board();
        Command(b, 0, 0x0104, 1);
        Command(b, 0, 0x0408, 7, 0, 0, 0);
        Assert.Equal(1u, Host(b, 10));
        Command(b, 0, 0x000D);
        Command(b, 0, 0x000E);
        Command(b, 1, 0x8000);
        Assert.Equal(0u, Host(b, 10));
        Command(b, 2, 0x000D);
        Feed(b, GrayPictures(), 3);
        Advance(b, Hz / 4);
        Assert.Equal("Playing", b.Inspect(Hz / 4).State);
        Assert.True(b.Inspect(Hz / 4).Picture >= 5);
    }

    [Fact]
    public void EmptyDecoderRepeatedlySignalsUnderflowWithoutInventingASequenceEnd()
    {
        var b = Board();
        Command(b, 0, 0x0104, 0x0130);
        Command(b, 0, 0x000D);
        b.Step(b.NextCycle);
        Assert.Equal(0x100u, Host(b, 10));
        b.Write(0x70090, 2, 0x81, 4000);
        b.Write(0x70088, 2, 10, 4000);
        b.Write(0x7008C, 2, 0, 4000);
        b.Step(b.NextCycle);
        Assert.Equal(0x100u, Host(b, 10));
    }

    [Fact]
    public void SplitSystemPacketsDeliverSilentMp2AndClearStatusOnlyOnGuestRead()
    {
        var b = Board();
        b.Write(0x50002, 2, 1, 0);
        b.Write(0x50004, 2, 0x10, 0);
        b.Write(0x5000A, 2, 0x42, 0);
        var bytes = new List<byte>();
        for (int frame = 0; frame < 8; frame++)
        {
            // 224 kbit/s Layer II stereo, 44.1 kHz, no allocated subbands.
            byte[] data = new byte[731];
            data[0] = 0xFF; data[1] = 0xFD; data[2] = 0xB0;
            bytes.AddRange([0, 0, 1, 0xC0, 0x02, 0xE0, 0x21, 0, 1, 0, 3]);
            bytes.AddRange(data);
        }
        for (int i = 0; i < bytes.Count; i += 2)
            b.Write(0x50000, 2, (ushort)((bytes[i] << 8) | bytes[i + 1]), i);
        Assert.Equal(8u, b.Read(0x50024, 2, 6000));
        Assert.True(b.InterruptAsserted);
        Assert.Equal(1u, b.Read(0x50018, 2, 6000));
        Assert.Equal(0x3Du, b.Read(0x5000A, 2, 6000, false));
        Assert.Equal(0x3Du, b.Read(0x5000A, 2, 6000));
        Assert.Equal(0u, b.Read(0x5000A, 2, 6000));
        Assert.False(b.InterruptAsserted);
        for (int i = 0; i < 8; i++) b.Step(b.NextCycle);
        Assert.Equal(0u, b.Read(0x50024, 2, Hz));
        Assert.Equal(long.MaxValue, b.NextCycle);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void StartGatesSynthesisWithoutClearingTheChannelBuffer(bool wide)
    {
        var b = Board();
        b.Write(0x50004, 2, (ushort)(wide ? 0x18 : 8), 0);
        // Audio-only data, eight 224 kbit/s frames at 48 kHz.
        byte[] data = new byte[672 * 8];
        for (int i = 0; i < data.Length; i += 672)
        {
            data[i] = 0xFF; data[i + 1] = 0xFD; data[i + 2] = 0xB4;
        }
        for (int i = 0; i < data.Length; i += wide ? 2 : 1)
            b.Write(0x50000, 2, wide ? BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(i)) :
                (ushort)(0xA500 | data[i]), i);
        Assert.Equal(8u, b.Read(0x50024, 2, Hz)); // Pre-parser runs before START.
        Assert.Equal(long.MaxValue, b.NextCycle);
        b.Write(0x50002, 2, 1, Hz);
        var due = b.NextCycle;
        Assert.Equal(Hz + 1152L * Hz / 48000, due);
        b.Write(0x50003, 1, 0, Hz + 7000);
        Assert.Equal(long.MaxValue, b.NextCycle);
        Assert.Equal(8u, b.Read(0x50024, 2, 2 * Hz));
        b.Write(0x50002, 2, 1, 2 * Hz + 7000);
        Assert.Equal(due + Hz, b.NextCycle);
        b.Step(b.NextCycle);
        Assert.Equal(7u, b.Read(0x50024, 2, 3 * Hz));
        b.Write(0x50002, 2, 4, due + Hz + 1);
        Assert.Equal(0u, b.Read(0x50024, 2, 3 * Hz));
        Assert.Equal(long.MaxValue, b.NextCycle);
        b.Write(0x50002, 2, 2, 3 * Hz);
        Assert.Equal(0u, b.Read(0x50002, 2, 3 * Hz + 1)); // SOFT_RST clears itself.
        Assert.Equal(0x80u, b.Read(0x50006, 2, 3 * Hz + 1));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void LayerOneCrcAncillaryBytesAndReadPointerAreIndependentOfStart(bool valid)
    {
        var b = Board();
        b.Write(0x50004, 2, 0x18, 0);
        b.Write(0x5000A, 2, 4, 0); // CRC interrupt only
        // MPEG-1 Layer I, 32 kbit/s mono at 48 kHz, protection enabled,
        // zero allocation. Remainder of 0x14C0 and the 128 allocation bits
        // with generator 0x18005 and initial 0xFFFF is 0x103D.
        byte[] data = new byte[32];
        data[0] = 0xFF; data[1] = 0xFE; data[2] = 0x14; data[3] = 0xC0;
        data[4] = 0x10; data[5] = valid ? (byte)0x3D : (byte)0x3C;
        for (int i = 0; i < 10; i++) data[i + 22] = (byte)(0xA0 + i);
        for (int i = 0; i < data.Length; i += 2)
            b.Write(0x50000, 2, BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(i)), i);
        Assert.Equal(1u, b.Read(0x50024, 2, 100));
        Assert.Equal(0xE1u, b.Read(0x50012, 2, 100));
        Assert.Equal(0x4Cu, b.Read(0x50014, 2, 100));
        Assert.Equal(!valid, b.InterruptAsserted);
        Assert.Equal(valid ? 0u : 2u, b.Read(0x5000A, 2, 100) & 2);
        Assert.False(b.InterruptAsserted);
        Assert.Equal(0xA0u, b.Read(0x50008, 2, 100) & 0xA0);
        Assert.Equal(0xA0u, b.Read(0x50022, 2, 100, false));
        for (uint i = 0; i < 10; i++) Assert.Equal(0xA0u + i, b.Read(0x50022, 2, 100));
        Assert.Equal(0u, b.Read(0x50008, 2, 100) & 0xA0);
        b.Write(0x50002, 2, 1, 200);
        Assert.Equal(200L + Hz * 384L / 48000, b.NextCycle);
        b.Step(b.NextCycle);
        Assert.Equal(0u, b.Read(0x50024, 2, Hz));
    }

    private static void SendLayerOne(LightweightCd32Fmv b, long cycle = 0)
    {
        // Unprotected 48 kHz mono, 32 bytes including 12 ancillary bytes.
        b.Write(0x50000, 2, 0xFFFF, cycle);
        b.Write(0x50000, 2, 0x14C0, cycle);
        for (int i = 0; i < 14; i++) b.Write(0x50000, 2, 0, cycle);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void EitherStatusReadReleasesAudioIrqWithoutLosingTheOtherRegister(bool fifoFirst)
    {
        var b = Board();
        b.Write(0x50004, 2, 0x18, 0);
        b.Write(0x50008, 2, 0x20, 0); // FIFO half full
        b.Write(0x5000A, 2, 0x08, 0); // FRAME DETECT IN
        SendLayerOne(b);
        uint first = fifoFirst ? 0x50008u : 0x5000Au;
        uint other = fifoFirst ? 0x5000Au : 0x50008u;
        var view = b.Inspect(1);
        Assert.True(view.AudioIrq);
        Assert.Equal(0xA0, view.AudioStatus1);
        Assert.Equal(4, view.AudioStatus2);
        Assert.Equal(384, view.SamplesPerFrame);
        Assert.Equal(view, b.Inspect(1));
        uint wanted = fifoFirst ? 0xA0u : 4;
        Assert.Equal(wanted, b.Read(first, 2, 1, false));
        Assert.True(b.InterruptAsserted);
        Assert.Equal(wanted, b.Read(first, 2, 2));
        Assert.False(b.InterruptAsserted);
        Assert.Equal(0x4000u, b.Read(0x40000, 2, 3) & 0x4000);
        Assert.Equal(fifoFirst ? 4u : 0xA0u, b.Read(other, 2, 4));
        Assert.False(b.InterruptAsserted);
        SendLayerOne(b, 5);
        Assert.True(b.InterruptAsserted);
    }

    [Theory]
    [InlineData(0x80)] // empty to valid
    [InlineData(0x20)] // half full
    [InlineData(0x40)] // first overflow
    public void AncillaryIrqOnlyFiresOnTheSelectedEdge(ushort mask)
    {
        var b = Board();
        b.Write(0x50004, 2, 0x18, 0);
        b.Write(0x50008, 2, mask, 0);
        SendLayerOne(b);
        Assert.Equal(mask != 0x40, b.InterruptAsserted);
        Assert.Equal(0xA0u, b.Read(0x50008, 2, 1));
        SendLayerOne(b, 2);
        Assert.Equal(mask == 0x40, b.InterruptAsserted);
        Assert.Equal(0xE0u, b.Read(0x50008, 2, 3));
        Assert.False(b.InterruptAsserted);
        Assert.Equal(0xE0u, b.Read(0x50008, 2, 4));
        SendLayerOne(b, 5);
        Assert.False(b.InterruptAsserted);
        // Draining this many bytes arms just the chosen threshold.
        int drain = mask == 0x80 ? 16 : mask == 0x20 ? 9 : 1;
        for (int i = 0; i < drain; ++i) _ = b.Read(0x50022, 2, 6);
        Assert.Equal(0u, b.Read(0x50008, 2, 7) & mask);
        SendLayerOne(b, 8);
        Assert.True(b.InterruptAsserted);
    }

    [Theory]
    [InlineData(0xFFFB, 0x9000)] // MPEG-1 Layer III
    [InlineData(0xFFF9, 0x9000)] // reserved layer
    [InlineData(0xFFFD, 0x1000)] // Layer II stereo 32 kbit/s
    [InlineData(0xFFFD, 0xB0C0)] // Layer II mono 224 kbit/s
    [InlineData(0xFFFD, 0xBC00)] // reserved sample rate
    public void IllegalHeaderSignalsSyntaxAndAllowsTheFollowingFrame(ushort high, ushort low)
    {
        var b = Board();
        b.Write(0x50004, 2, 0x18, 0);
        b.Write(0x5000A, 2, 0x80, 0);
        b.Write(0x50000, 2, high, 1);
        b.Write(0x50000, 2, low, 2);
        Assert.True(b.InterruptAsserted);
        Assert.Equal(0x40u, b.Read(0x5000A, 2, 3));
        Assert.Equal(0u, b.Read(0x50024, 2, 3));
        SendLayerOne(b, 4);
        Assert.Equal(1u, b.Read(0x50024, 2, 5));
        Assert.Equal(4u, b.Read(0x5000A, 2, 5));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ChannelOccupancyNeverExposesReservedBitsAndOverrunRaisesBufferError(bool layerOne)
    {
        var b = Board();
        b.Write(0x50004, 2, 0x18, 0);
        b.Write(0x50008, 2, 8, 0);
        int slots = layerOne ? 128 : 64;
        for (int i = 0; i <= slots; i++)
        {
            if (layerOne) SendLayerOne(b, i);
            else
            {
                b.Write(0x50000, 2, 0xFFFD, i);
                b.Write(0x50000, 2, 0xB400, i);
                for (int word = 2; word < 336; word++) b.Write(0x50000, 2, 0, i);
            }
            Assert.Equal((uint)Math.Min(i + 1, slots - 1), b.Read(0x50024, 2, i));
        }
        Assert.True(b.InterruptAsserted);
        Assert.Equal(8u, b.Read(0x50008, 2, slots + 1) & 8);
        Assert.False(b.InterruptAsserted);
        Assert.Equal(0u, b.Read(0x50008, 2, slots + 2) & 8);
    }

    [Theory]
    [InlineData(2, 4, 0, 44100)] // driver uses 48 bit clocks per sample
    [InlineData(0, 6, 0, 44100)] // 32
    [InlineData(1, 3, 0, 44100)] // 64
    [InlineData(2, 5, 0x8333, 0)] // fractional correction for ~32 kHz
    [InlineData(2, 3, 0xACCD, 0)] // ~48 kHz
    public void AudioTimerDrivesSynthesisWithFractionalCarry(ushort mode, ushort count, ushort offset, int exact)
    {
        var b = Board();
        b.Write(0x50004, 2, (ushort)(0x18 | mode), 0);
        b.Write(0x5000C, 2, (ushort)(count | 0xF0), 0);
        b.Write(0x5000E, 2, (ushort)(offset >> 8), 0);
        b.Write(0x50010, 2, (byte)offset, 0);
        Assert.Equal(count, b.Read(0x5000C, 2, 0));
        for (int i = 0; i < 80; i++) SendLayerOne(b, 0);
        b.Write(0x50002, 2, 1, 127);
        int ratio = mode switch { 0 => 32, 1 => 64, _ => 48 };
        decimal ticks = (decimal)Hz * 384 * 2 * ratio * (count + offset / 65536m) / 16934400;
        for (int i = 1; i <= 80; i++)
        {
            if (i == 9 || i == 79) b = Clone(b);
            Assert.Equal(127 + (long)(i * ticks), b.NextCycle);
            if (exact != 0) Assert.Equal(127 + i * 384L * Hz / exact, b.NextCycle);
            b.Step(b.NextCycle);
        }
        Assert.Equal(long.MaxValue, b.NextCycle);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ChangingTheDividerRetimesOnlyUnplayedAudioAndSurvivesPause(bool paused)
    {
        var b = Board();
        b.Write(0x50004, 2, 0x1A, 0);
        b.Write(0x5000C, 2, 4, 0);
        for (int i = 0; i < 3; i++) SendLayerOne(b);
        b.Write(0x50002, 2, 1, 0);
        long first = 384L * Hz / 44100;
        Assert.Equal(first, b.NextCycle);
        long split = first / 3;
        if (paused) b.Write(0x50002, 2, 0, split);
        b.Write(0x5000C, 2, 8, split + (paused ? 300 : 0));
        b = Clone(b);
        if (paused)
        {
            Assert.Equal(long.MaxValue, b.NextCycle);
            b.Write(0x50002, 2, 1, split + Hz);
        }
        for (int i = 1; i <= 3; i++)
        {
            long expected = (paused ? Hz : 0) + 2 * i * 384L * Hz / 44100 - split;
            Assert.Equal(expected, b.NextCycle);
            b.Step(expected);
        }
        Assert.Equal(long.MaxValue, b.NextCycle);
    }

    private static byte[] LayerOneTone(bool corrupt = false)
    {
        // Mono 32 kbit/s at 48 kHz. Only the lowest subband is allocated
        // (two bits per sample). Scale and 12 quantized values are zero.
        byte[] frame = new byte[32];
        frame[0] = 0xff;
        frame[1] = corrupt ? (byte)0xfe : (byte)0xff;
        frame[2] = 0x14;
        frame[3] = 0xc0;
        frame[corrupt ? 6 : 4] = 0x10;
        return frame;
    }

    private static void AudioWords(LightweightCd32Fmv b, ReadOnlySpan<byte> data, long cycle = 0)
    {
        for (int i = 0; i < data.Length; i += 2)
            b.Write(0x50000, 2, BinaryPrimitives.ReadUInt16BigEndian(data[i..]), cycle);
    }

    private static short[] DrainLayerOne(LightweightCd32Fmv b)
    {
        long end = b.NextCycle;
        b.Step(end);
        short[] output = new short[768];
        b.MixAudio(output, end);
        return output;
    }

    [Fact]
    public void SkippingBufferedDataDoesNotSynthesizeTheSkippedSamples()
    {
        var b = Board();
        b.Write(0x50004, 2, 0x18, 0);
        AudioWords(b, LayerOneTone());
        SendLayerOne(b);
        var all = Clone(b);
        all.Write(0x50002, 2, 1, 0);
        Assert.Contains(DrainLayerOne(all), sample => sample != 0);
        Assert.Contains(DrainLayerOne(all), sample => sample != 0); // filter tail
        b.Write(0x50028, 2, 1, 0);
        b.Write(0x50002, 2, 1, 0);
        Assert.DoesNotContain(DrainLayerOne(b), sample => sample != 0);
    }

    [Fact]
    public void ReviewReplaysSelectedDataThroughTheCurrentFilterHistory()
    {
        var b = Board();
        b.Write(0x50004, 2, 0x18, 0);
        AudioWords(b, LayerOneTone());
        var natural = Clone(b);
        AudioWords(natural, LayerOneTone());
        SendLayerOne(b);
        b.Write(0x50002, 2, 1, 0);
        natural.Write(0x50002, 2, 1, 0);
        b.Write(0x50028, 2, 0, 1000); // play slot zero again
        b = Clone(b);
        Assert.Equal(DrainLayerOne(natural), DrainLayerOne(b));
        Assert.Equal(DrainLayerOne(natural), DrainLayerOne(b));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void CrcResponseUsesPlaybackMuteSettingEvenForPrefetchedData(bool mute)
    {
        var b = Board();
        b.Write(0x50004, 2, (ushort)(mute ? 0x18 : 0x58), 0);
        AudioWords(b, LayerOneTone(corrupt: true));
        Assert.Equal(2u, b.Read(0x5000A, 2, 0) & 2);
        b.Write(0x50004, 2, (ushort)(mute ? 0x58 : 0x18), 0);
        b.Write(0x50002, 2, 1, 0);
        Assert.Equal(!mute, DrainLayerOne(b).Any(sample => sample != 0));
    }

    [Fact]
    public void SwitchingStreamsDoesNotJoinTwoPartialAudioFrames()
    {
        var b = Board();
        b.Write(0x50004, 2, 0x10, 0);
        b.Write(0x50006, 2, 0, 0);
        byte[] first = [0,0,1,0xc0,0,33,15,.. LayerOneTone()];
        AudioWords(b, first.AsSpan(0, 12));
        b.Write(0x50006, 2, 1, 1);
        byte[] complete = [0,0,1,0xc1,0,33,15,0xff,0xff,0x14,0xc0,.. new byte[28]];
        AudioWords(b, [.. first.AsSpan(12),.. complete], 2);
        Assert.Equal(1u, b.Read(0x50024, 2, 2));
        b.Write(0x50002, 2, 1, 3);
        Assert.DoesNotContain(DrainLayerOne(b), sample => sample != 0);
    }

    private static void AudioBytes(LightweightCd32Fmv b, ReadOnlySpan<byte> data)
    {
        foreach (byte value in data) b.Write(0x50000, 2, value, 0);
    }

    private static byte[] Packet(ReadOnlySpan<byte> payload, byte pts)
        => [0, 0, 1, 0xC0, 0, (byte)(payload.Length + 5), 0x21, 0, 1, 0, (byte)(pts * 2 + 1), .. payload];

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(31)]
    public void PtsAppliesToFirstSyncStartingInPacketEvenAcrossPartialHeaders(int split)
    {
        var b = Board();
        byte[] frame = LayerOneTone();
        AudioBytes(b, Packet(frame, 1));
        AudioBytes(b, Packet(frame, 2));
        AudioBytes(b, Packet(frame.AsSpan(0, split), 3));
        b = Clone(b);
        AudioBytes(b, Packet(frame.AsSpan(split), 4));
        Assert.Equal(3u, b.Read(0x50018, 2, 0));
        Assert.Equal(3u, b.Read(0x50024, 2, 0));
        AudioBytes(b, [0,0,1,0xc0,0,33,15,.. frame]);
        Assert.Equal(4u, b.Read(0x50018, 2, 0));
        Assert.Equal(4u, b.Read(0x50024, 2, 0));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void InvalidSystemHeaderDoesNotEatThePrefixOfTheNextAudioPacket(int kind)
    {
        var b = Board();
        byte[] bad = kind switch
        {
            0 => [0,0,1,0xc0,0,1,0x21], // announced PTS cannot fit
            1 => [0,0,1,0xc0,0,1,0xff], // no terminator
            2 => [0,0,1,0xc0,0,2,0x40,0], // STD but no terminator
            3 => [0,0,1,0xc0,0,5,0x21,0,0,0,1], // PTS marker
            4 => [0,0,1,0xc0,0,10,0x31,0,1,0,1,0x11,0,1,0,0], // DTS marker
            _ => [0,0,1,0xc0,0,10,0x31,0,1,0,1,0x21,0,1,0,1] // DTS prefix
        };
        AudioBytes(b, bad);
        Assert.Equal(0x40u, b.Read(0x5000A, 2, 0));
        AudioBytes(b, Packet(LayerOneTone(), 10));
        Assert.Equal(1u, b.Read(0x50024, 2, 0));
        Assert.Equal(4u, b.Read(0x5000A, 2, 0));
    }

    [Fact]
    public void FalseFrameSyncBeforeValidAudioIsNotCountedAsSynchronization()
    {
        var b = Board();
        b.Write(0x50004, 2, 8, 0);
        AudioBytes(b, LayerOneTone());
        AudioBytes(b, LayerOneTone());
        Assert.Equal(4u, b.Read(0x5000A, 2, 0));
        AudioBytes(b, [0xff, 0xfd, 0xff, 0xff, .. LayerOneTone().AsSpan(2)]);
        Assert.Equal(3u, b.Read(0x50024, 2, 0));
        Assert.Equal(0x44u, b.Read(0x5000A, 2, 0));
        AudioBytes(b, LayerOneTone());
        Assert.Equal(4u, b.Read(0x5000A, 2, 0));
        AudioBytes(b, LayerOneTone());
        Assert.Equal(0x14u, b.Read(0x5000A, 2, 0));
    }

    [Fact]
    public void CueAndReviewCountersWrapAtTheLayerOneCapacity()
    {
        var b = Board();
        b.Write(0x50004, 2, 0x18, 0);
        b.Write(0x50026, 2, 127, 0);
        b.Write(0x50028, 2, 127, 0);
        Assert.Equal(127u, b.Read(0x50026, 2, 0));
        Assert.Equal(127u, b.Read(0x50028, 2, 0));
        b.Write(0x50000, 2, 0xFFFF, 0);
        b.Write(0x50000, 2, 0x14C0, 0);
        for (int i = 0; i < 14; i++) b.Write(0x50000, 2, 0, 0);
        Assert.Equal(0u, b.Read(0x50026, 2, 100));
        b.Write(0x50002, 2, 1, 100);
        Assert.Equal(0u, b.Read(0x50028, 2, 100));
        b.Write(0x50002, 2, 0x80, 500);
        Assert.Equal(0u, b.Read(0x50008, 2, 500) & 0xE0);
    }

    private static byte[] GrayPictures(bool reorder = false, bool alternate = false, int pictures = 12, int width = 16,
        bool predict = false, bool group = false, bool quantizer = false, int rate = 3, int height = 16)
    {
        // ISO 11172-2. Normally one 16x16 macroblock, zero DC
        // differences and EOB in each of the six blocks.
        var output = new List<byte>();
        int count = 0, accumulator = 0;
        void Bits(int value, int bits)
        {
            for (int bit = bits - 1; bit >= 0; bit--)
            {
                accumulator = (accumulator << 1) | ((value >> bit) & 1);
                if (++count == 8) { output.Add((byte)accumulator); count = accumulator = 0; }
            }
        }
        void Code(int marker)
        {
            if (count != 0) Bits(0, 8 - count);
            output.AddRange([0, 0, 1, (byte)marker]);
        }
        Code(0xB3);
        Bits(width, 12); Bits(height, 12); Bits(1, 4); Bits(rate, 4);
        Bits(2880, 18); Bits(1, 1); Bits(20, 10); Bits(0, 1);
        Bits(quantizer ? 1 : 0, 1);
        if (quantizer) for (int i = 1; i <= 64; i++) Bits(i, 8);
        Bits(0, 1);
        if (group)
        {
            Code(0xB8);
            Bits(1, 1); Bits(2, 5); Bits(34, 6); Bits(1, 1); // drop, hours, minutes, marker
            Bits(56, 6); Bits(12, 6); Bits(2, 2); // seconds, pictures, closed, unbroken
        }
        for (int n = 0; n < pictures; n++)
        {
            bool bidirectional = reorder && n is 2 or 3;
            int temporal = reorder ? n switch { 1 => 3, 2 => 1, 3 => 2, _ => n } : n;
            Code(0); Bits(temporal, 10); Bits(bidirectional ? 3 : 1, 3); Bits(65535, 16);
            if (bidirectional) { Bits(1, 4); Bits(1, 4); }
            Bits(0, 1);
            for (int row = 1; row <= (height + 15) / 16; row++)
            {
                Code(row); Bits(4, 5); Bits(0, 1);
                for (int column = 0; column < width; column += 16)
                {
                    Bits(1, 1);
                    if (predict && bidirectional)
                    {
                        Bits(0b10, 2); // forward + backward, no residuals
                        Bits(0b1111, 4); // two zero displacement vectors
                        continue;
                    }
                    Bits(bidirectional ? 3 : 1, bidirectional ? 5 : 1); // Intra macroblock in either picture type.
                    for (int j = 0; j < 6; j++)
                    {
                        if (alternate && j == 0 && (n & 1) != 0)
                        {
                            Bits(0b1110, 4); Bits(predict ? 17 : 16, 5); // positive luminance DC difference
                        }
                        else if (j < 4) Bits(4, 3);
                        else Bits(0, 2);
                        Bits(2, 2);
                    }
                }
            }
        }
        Code(0xB7);
        if ((output.Count & 1) != 0) output.Add(0);
        return output.ToArray();
    }

    private static void Feed(LightweightCd32Fmv board, byte[] stream, long cycle = 0)
    {
        for (int i = 0; i < stream.Length; i += 2)
            board.Write(0x60000, 2, BinaryPrimitives.ReadUInt16BigEndian(stream.AsSpan(i)), cycle + i);
    }

    private static void Advance(LightweightCd32Fmv board, long through)
    {
        while (board.NextCycle <= through) board.Step(board.NextCycle);
    }

    [Theory]
    [InlineData(3, 1, 50)] // 23.976 on PAL
    [InlineData(3, 2, 50)] // 24 on PAL
    [InlineData(3, 3, 50)]
    [InlineData(3, 4, 60)] // 29.97 on PAL
    [InlineData(4, 2, 48)]
    [InlineData(4, 3, 48)] // 25 on NTSC
    [InlineData(4, 4, 60)]
    public void NominalFormatControlsFieldRepetitionWithoutChangingPacketTime(ushort format, int rate, int pictures)
    {
        var events = new List<LightweightCd32FmvAccess>();
        var b = Board(events.Add);
        var stream = GrayPictures(pictures: 64, rate: rate);
        Command(b, 0, 0x0105, format);
        Command(b, 0, 0x000D);
        Command(b, 0, 0x0408, (ushort)stream.Length, 0x8000, 0, 0);
        Feed(b, stream);
        Advance(b, Hz * 2);
        Assert.Equal(pictures, b.Inspect(Hz * 2).Picture);
        long step = rate switch { 1 => 3753, 2 => 3750, 3 => 3600, _ => 3003 };
        Assert.Equal(step, events.Where(e => e.Kind == "PIC").Skip(1).First().Extra);
    }

    [Theory]
    [InlineData(3, 4, 2)] // 29.97 Hz stream, PAL display
    [InlineData(4, 3, 4)] // 25 Hz stream, NTSC display
    [InlineData(4, 1, 8)] // 23.976 Hz stream, NTSC display
    public void SlowMotionCountsTwoFieldsPerStepRegardlessOfCodedRate(ushort format, int rate, ushort speed)
    {
        var b = Board();
        var stream = GrayPictures(pictures: 24, rate: rate);
        Command(b, 0, 0x0105, format);
        Command(b, 0, 0x8312, 0, 0, 0);
        Command(b, 0, 0x0109, speed);
        Command(b, 0, 0x0408, (ushort)stream.Length, 0x8001, 0, 0); // ignore late/early PTS
        Feed(b, stream);
        for (int field = 1; field <= 48; field++)
        {
            long cycle = (long)Hz * field / (format == 3 ? 50 : 60);
            Advance(b, cycle);
            b.Composite([], 0, 0, cycle);
            Assert.Equal(1 + (field - 1) / (speed * 2), b.Inspect(cycle).Picture);
            if (field == 3) b = Clone(b);
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(9)]
    [InlineData(0x10)]
    public void UnsupportedSlowMotionSpeedLeavesThePlayerIdle(ushort speed)
    {
        var b = Board();
        Command(b, 0, 0x0104, 1);
        Command(b, 0, 0x0109, speed);
        Assert.Equal(1u, Host(b, 10));
        Assert.Equal("Stopped", b.Inspect(0).State);
    }

    [Theory]
    [InlineData(3, 25, 288, 192)]
    [InlineData(4, 21, 240, 160)]
    public void WidePicturesRespectTheCartridgeMacroblockBudget(ushort format, int top, int rows, int height)
    {
        var b = Board();
        b.Write(0x40000, 2, 0x4000, 0);
        Command(b, 0, 0x0105, format);
        Command(b, 0, 0x000B);
        // 33 macroblocks per row. The chip has room for 396 or 330.
        Feed(b, GrayPictures(pictures: 2, width: 528, height: 288));
        Advance(b, 7000);
        Assert.Equal(1, b.Inspect(7000).Picture);
        var screen = new int[454 * 313];
        b.Composite(screen, 454, 313, 7100);
        Array.Clear(screen);
        b.Composite(screen, 454, 313, 7200);
        int start = top + (rows - height) / 2;
        for (int y = top; y < top + rows; y++)
            Assert.Equal(y >= start && y < start + height ? 0x828282 : 0, screen[y * 454 + 276] & 0xFFFFFF);
    }

    [Theory]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    public void UnsupportedPictureRateReportsAnErrorWithoutChangingTheUsableSequence(int rate)
    {
        var b = Board();
        Command(b, 0, 0x0104, 1);
        Command(b, 0, 0x000D);
        Feed(b, GrayPictures(rate: rate));
        Advance(b, 5000);
        Assert.Equal(1u, Host(b, 10, 5000));
        Assert.Equal(0, b.Inspect(5000).Picture);
        Assert.Equal(4u, b.Read(0x80028, 2, 5000));
    }

    [Theory]
    [InlineData(0, 3046, 1)] // first comparison is 46 SCR ticks after Play
    [InlineData(0, 3047, 0)]
    [InlineData(0, 8000, 0)]
    [InlineData(10000, 0, 1)] // Never skip an I-picture.
    [InlineData((1L << 33) - 1000, 1000, 1)]
    [InlineData((1L << 33) - 1000, 4000, 0)]
    public void ExplicitClockHonorsTheThreeThousandTickWindowAcrossWrap(long clock, int pts, int first)
    {
        var b = Board();
        var stream = GrayPictures();
        Command(b, 0, 0x8312, (ushort)(clock >> 30), (ushort)((clock >> 15) & 32767), (ushort)(clock & 32767));
        Command(b, 0, 0x000D);
        Command(b, 0, 0x0408, (ushort)stream.Length, 0x8000, 0, (ushort)pts);
        Feed(b, stream);
        Advance(b, 6000);
        Assert.Equal(first, b.Inspect(6000).Picture);
        Advance(b, Hz / 10);
        Assert.InRange(b.Inspect(Hz / 10).Picture, 1, 3);
    }

    [Theory]
    [InlineData(0, 1, 1)]
    [InlineData(8000, 3, 4)]
    public void OnlyLateBFramesAreDroppedAndReorderingRetainsReferencePts(int scr, int shown, int decoded)
    {
        var events = new List<LightweightCd32FmvAccess>();
        var b = Board(events.Add);
        var stream = GrayPictures(true);
        var code = new byte[] { 0, 0, 1, 0 };
        var first = stream.AsSpan().IndexOf(code);
        var second = (first + 4 + stream.AsSpan(first + 4).IndexOf(code)) & ~1;
        Command(b, 0, 0x8312, 0, 0, (ushort)scr);
        Command(b, 0, 0x000D);
        Command(b, 0, 0x0408, (ushort)second, 0x8000, 0, 0);
        // Packet 2 contains the start codes for I3, B1 and B2. PTS belongs to I3.
        // B1 and B2 derive their times from the preceding I0.
        Command(b, 0, 0x0408, (ushort)(stream.Length - second), 0x8000, 0, 10800);
        Feed(b, stream);
        Advance(b, Hz * 6 / 100);
        Assert.Equal(2, b.Inspect(Hz * 6 / 100).Picture);
        Assert.Equal(new long[] { 0, shown * 3600 }, events.Where(e => e.Kind == "PIC").Select(e => e.Extra));
        Assert.Equal(shown - 1, events.Count(e => e.Kind == "DROP"));
        // TIME_CODE and TEMPORAL_REFERENCE describe the last decoded header.
        // To display I3 after dropping both Bs the decoder has already read I4.
        Assert.Equal((uint)decoded, b.Read(0x80032, 2, Hz * 6 / 100));
    }

    [Fact]
    public void BidirectionalMacroblocksAverageBothReferencesAndRoundUp()
    {
        var stream = GrayPictures(reorder: true, alternate: true, pictures: 4, predict: true);
        var decoder = new PLMpegSharp.VideoDecoder(PLMpegSharp.DataBuffer.CreateWithMemory(stream));
        // Stream order I0 I3 B1 B2. Both B pictures use the two I pictures.
        foreach (var expected in new byte[] { 128, 137, 137, 145 })
        {
            var frame = decoder.Decode();
            Assert.NotNull(frame);
            Assert.All(frame.Y.Data, sample => Assert.Equal(expected, sample));
        }
    }

    [Fact]
    public void LowScrReadLatchesUpperWordsAndInspectionDoesNotChangeThem()
    {
        var b = Board();
        Command(b, 0, 0x8312, 3, 0x7FFF, 0x7FFF);
        Command(b, 0, 0x000D);
        Assert.Equal(0x7FFFu, b.Read(0x70092, 2, 0));
        Assert.Equal(0u, b.Read(0x70092, 2, 79, strobe: false));
        // Reading the low word for inspection did not relatch the two high words.
        Assert.Equal(0x7FFFu, b.Read(0x70094, 2, 100));
        Assert.Equal((uint)(0x1000 | 444 << 3 | 3), b.Read(0x70096, 2, 100));
        Assert.Equal(0u, b.Read(0x70092, 2, 100));
        Assert.Equal(0u, b.Read(0x70094, 2, 200));
        Assert.Equal((uint)(0x1000 | 444 << 3 | 4), b.Read(0x70096, 2, 200));
    }

    [Fact]
    public void StoppedMicroapplicationAllowsDirectTimerWriteOnTheLowWord()
    {
        var b = Board();
        b.Write(0x70020, 2, 0, 0);
        b.Write(0x70096, 2, 0x1000 | 400 << 3 | 5, 0);
        b.Write(0x70094, 2, 123, 0);
        Assert.Equal(0L, b.Inspect(0).Scr);
        b.Write(0x70092, 2, 77, 0);
        long origin = (5L << 30) | (123L << 15) | 77;
        Assert.Equal(origin, b.Inspect(0).Scr);
        Assert.Equal(origin + 100000, b.Inspect(Hz).Scr);
    }

    private static LightweightCd32Fmv Clone(LightweightCd32Fmv board)
    {
        using var buffer = new MemoryStream();
        LightweightStatePort.Write(buffer, board.Transfer);
        var other = Board();
        buffer.Position = 0;
        LightweightStatePort.Read(buffer, other.Transfer);
        return other;
    }

    [Fact]
    public void StillDecodesTwoDistinctFieldsAndRestoresAtEachBoundary()
    {
        var b = Board();
        b.Write(0x40000, 2, 0x4000, 0);
        Command(b, 0, 0x030F, 0);
        Command(b, 0, 0x8312, 0, 0, 1720);
        Command(b, 0, 0x000C);
        Command(b, 0, 0x0408, 320, 0x8001, 0, 0);
        Feed(b, GrayPictures(alternate: true));
        Advance(b, 4000);
        Assert.Equal(1, b.Inspect(4000).Picture);
        Assert.Equal("Still", b.Inspect(4000).State);
        var image = new int[454 * 313];
        const int center = 169 * 454 + 276;
        b.Composite(image, 454, 313, 4500);
        Assert.Equal(unchecked((int)0xFF000000), image[center]);
        b = Clone(b);
        Advance(b, 9000);
        Assert.Equal(2, b.Inspect(9000).Picture);
        Assert.Equal("Paused", b.Inspect(9000).State);
        Assert.Equal(0L, b.Inspect(9000).Scr);
        Assert.Equal(long.MaxValue, b.NextCycle);
        b = Clone(b);
        b.Composite(image, 454, 313, 10000);
        Assert.Equal(unchecked((int)0xFF000000), image[center]);
        for (int i = 0; i < 4; i++)
        {
            if (i == 1) b = Clone(b);
            Array.Clear(image);
            b.Composite(image, 454, 313, 15000 + i * 5000, lowerField: (i & 1) != 0);
            // The initial PLAY reference consumed I0. STILL owns I1 and I2.
            Assert.Equal((i & 1) == 0 ? 0x959595 : 0x828282, image[center] & 0xFFFFFF);
        }
        // A subsequent ordinary picture replaces both fields.
        Command(b, 35000, 0x000B);
        Advance(b, 40000);
        Assert.Equal(3, b.Inspect(40000).Picture);
        b.Composite(image, 454, 313, 41000);
        Array.Clear(image);
        b.Composite(image, 454, 313, 42000, lowerField: true);
        Assert.Equal(0x959595, image[center] & 0xFFFFFF);
    }

    [Fact]
    public void ScanStopsOnTheFirstIFrameWithoutConsumingTheNextReference()
    {
        var b = Board();
        Command(b, 0, 0x0104, 0x800);
        int[] temporal = [3, 4, 5]; // PLAY-SETUP consumes I0. The second scan passes B1 and B2.
        for (int i = 0; i < temporal.Length; i++)
        {
            int tick = 10000 * i + 1000;
            Command(b, tick, 0x000A);
            if (i == 0) Feed(b, GrayPictures(reorder: true));
            Advance(b, tick + 6000);
            Assert.Equal("Paused", b.Inspect(tick + 6000).State);
            Assert.Equal(i + 1, b.Inspect(tick + 6000).Picture);
            Assert.Equal((uint)temporal[i], b.Read(0x80032, 2, tick + 6000));
            Assert.Equal(0x800u, Host(b, 10, tick + 6000));
            b.Write(0x70090, 2, 0x81, tick + 6000);
            b.Write(0x70088, 2, 10, tick + 6000);
            b.Write(0x7008C, 2, 0, tick + 6000);
        }
    }

    [Fact]
    public void VideoCommandsDriveIndirectRegistersAndReadbackSurvivesAHalt()
    {
        // CL450 tables 8-8 and 10-2. Leave the host off the indirect
        // registers while the microapplication owns the selector.
        var b = Board();
        Command(b, 1, 0x0111, 0);
        Command(b, 2, 0x0407, 85, 18, 0x80, 0xA080);
        Command(b, 3, 0x0406, 0, 0, 320, 100);
        b.Composite([], 0, 0, 4);
        b.Write(0x70020, 2, 0, 5);
        b = Clone(b);
        uint Register(int selector)
        {
            b.Write(0x700EC, 2, (ushort)(selector << 1), 6);
            return b.Read(0x700EE, 2, 6);
        }
        Assert.Equal(0xA8C6u, Register(0));
        Assert.Equal(0x4967u, Register(1));
        Assert.Equal(0u, Register(7));
        Assert.Equal(39u, Register(8) >> 4);
        Assert.Equal(85u, Register(9));
        Assert.Equal(0x80u, Register(10));
        Assert.Equal(0xA080u, Register(11));
        b.Write(0x700EE, 2, 0x3344, 7);
        b.Write(0x700EC, 2, 20, 8);
        b.Write(0x700EE, 2, 0xFF22, 8);
        b.Write(0x700EC, 2, 14, 9);
        b.Write(0x700EE, 2, 0xFFFF, 9);
        b.Write(0x40000, 2, 0x4000, 10);
        var image = new int[908 * 313];
        b.Composite(image, 908, 313, 11);
        Assert.Equal(0x223344, image[25 * 908 + 200] & 0xFFFFFF);
    }

    [Theory]
    [InlineData(4, 3, 313, 25, 288)]
    [InlineData(3, 4, 263, 21, 240)]
    public void GenlockedBorderCoversTheNativeRasterBeforeFirstSequence(
        ushort initial, ushort format, int lines, int top, int height)
    {
        // The driver can set a border before telling the decoder the
        // display standard. The Amiga already supplies the sync edges.
        var b = Board();
        b.Write(0x40000, 2, 0x4000, 0);
        Command(b, 0, 0x0105, initial);
        Command(b, 1, 0x0407, 0, 0, 0x11, 0x1111);
        Command(b, 2, 0x0105, format);
        var image = new int[908 * lines];
        b.Composite([], 0, 0, 3);
        b.Composite(image, 908, lines, 4);
        for (int line = 0; line < lines; line++)
        {
            bool enabled = line >= top && line < top + height;
            Assert.Equal(enabled ? 0x111111 : 0, image[line * 908 + 200] & 0xFFFFFF);
            Assert.Equal(enabled ? 0x111111 : 0, image[line * 908 + 903] & 0xFFFFFF);
            Assert.Equal(0, image[line * 908 + 199]);
        }
    }

    [Fact]
    public void SetVideoFormatWaitsForANewAutoSizedWindowOrSequence()
    {
        var b = Board();
        b.Write(0x40000, 2, 0x4000, 0);
        Command(b, 0, 0x000B);
        Feed(b, GrayPictures());
        Advance(b, 4000);
        var image = new int[908 * 313];
        const int palCenter = 169 * 908 + 552, ntscCenter = 141 * 908 + 552;
        b.Composite(image, 908, 313, 4500);
        Command(b, 4600, 0x0105, 4);
        b.Composite(image, 908, 313, 4700);
        Array.Clear(image);
        b.Composite(image, 908, 313, 4800);
        Assert.Equal(0x828282, image[palCenter] & 0xFFFFFF);
        Assert.Equal(0, image[ntscCenter] & 0xFFFFFF);
        Command(b, 4900, 0x0406, 0, 0, 0, 0);
        b = Clone(b);
        b.Composite(image, 908, 313, 5000);
        Array.Clear(image);
        b.Composite(image, 908, 313, 5500);
        Assert.Equal(0, image[palCenter] & 0xFFFFFF);
        Assert.Equal(0x828282, image[ntscCenter] & 0xFFFFFF);
    }

    [Fact]
    public void DisplayControlsLatchTogetherAtVsyncAndOriginUsesSyncEdges()
    {
        var b = Board();
        b.Write(0x40000, 2, 0x4000, 0);
        Command(b, 0, 0x030F, 0);
        Command(b, 0, 0x000B);
        Feed(b, GrayPictures());
        Advance(b, 4000);
        var image = new int[908 * 313];
        const int center = 169 * 908 + 552;
        const int corner = 25 * 908 + 200;
        b.Composite(image, 908, 313, 4500);
        Command(b, 5000, 0x0407, 60, 18, 0x22, 0x3344);
        Command(b, 5100, 0x0406, 3, 2, 10, 4);
        b = Clone(b);
        b.Composite(image, 908, 313, 5500);
        Assert.Equal(0x828282, image[center] & 0xFFFFFF);
        Assert.Equal(0, image[corner] & 0xFFFFFF);
        Command(b, 5600, 0x030F, 1);
        Array.Clear(image);
        b.Composite(image, 908, 313, 6000);
        Assert.Equal(0x223344, image[center] & 0xFFFFFF);
        Assert.Equal(0x828282, image[corner] & 0xFFFFFF);
        Assert.Equal(0x828282, image[corner + 3 * 908 + 9] & 0xFFFFFF);
        Assert.Equal(0x223344, image[corner + 10] & 0xFFFFFF);
        Assert.Equal(0x223344, image[corner + 4 * 908] & 0xFFFFFF);
        Array.Clear(image);
        b.Composite(image, 908, 313, 6500);
        Assert.Equal(0x223344, image[corner] & 0xFFFFFF);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(0x0400, 1)] // palette key on color 1
    [InlineData(0x1800, 6)] // BP2 is set in color 2 and color 3
    [InlineData(0x1C00, 7)] // ZDCTEN OR ZDBPEN
    [InlineData(0x7800, 8)] // BP8
    public void GenlockCombinesPaletteAndBitplaneOnLisa(int controls, int expected)
    {
        int[] codes = [1, 2, 3, 128];
        foreach (bool fitted in new[] { false, true })
        {
            var console = LightweightA500Configuration.CreateCd32();
            using var m = LightweightAgaCompositionTests.Create(codes, control: 0x0211,
                configuration: fitted ? console with { Cd32FmvRom = Expansion() } : console);
            void Write(ushort register, ushort value)
            {
                m.WriteCustomRegisterFromCopper(register, value, m.Cycle);
                m.AdvanceHardwareTo(m.Cycle + 4);
            }
            // Same RGB at four different source addresses. The compositor must
            // use the actual Lisa key from each sample, even with repeated RGB.
            Write(0x182, 0x8FA0);
            Write(0x184, 0x0FA0);
            Write(0x186, 0x0FA0);
            Write(0x106, 0x8C00);
            Write(0x180, 0x0FA0);
            Write(0x104, (ushort)controls);
            m.ExecuteFrame();
            var pixels = m.Framebuffer.ToArray();
            int first = 44 * 1816 + 516;
            for (int i = 0; i < codes.Length; i++)
            {
                int color = pixels[first + 4 * i];
                Assert.Equal(0xFFAA00, color & 0xFFFFFF);
                Assert.Equal(fitted && (expected & 1 << i) != 0 ? 0 : 255, (int)((uint)color >> 24));
            }
            var b = Board();
            b.Write(0x40000, 2, 0x4000, 0);
            Command(b, 0, 0x0407, 0, 0, 0x22, 0x3344);
            b.Composite([], 0, 0, 1);
            b.Composite(pixels, 1816, 313, 2);
            for (int i = 0; i < codes.Length; i++)
                Assert.Equal(fitted && (expected & 1 << i) != 0 ? 0x223344 : 0xFFAA00, pixels[first + 4 * i] & 0xFFFFFF);
        }
    }

    [Fact]
    public void NativeKeyerRetainsGraphicsAndPromotesDecodedPictureAtVsync()
    {
        var b = Board();
        b.Write(0x40000, 2, 0x4000, 0);
        Command(b, 0, 0x030F, 0);
        Command(b, 0, 0x000D);
        var stream = GrayPictures();
        for (int i = 0; i < stream.Length; i += 2)
            b.Write(0x60000, 2, BinaryPrimitives.ReadUInt16BigEndian(stream.AsSpan(i)), i);
        b.Step(b.NextCycle);
        Assert.Equal(1, b.Inspect(4000).Picture);
        Assert.Equal(16u, b.Read(0x80024, 2, 4000));
        Assert.Equal(16u, b.Read(0x80026, 2, 4000));
        var image = new int[454 * 313];
        int center = 169 * 454 + 276;
        b.Composite(image, 454, 313, 5000);
        Assert.Equal(unchecked((int)0xFF000000), image[center]);
        image[center + 1] = unchecked((int)0xFFFF2244);
        b.Composite(image, 454, 313, 6000);
        Assert.Equal(unchecked((int)0xFF828282), image[center]);
        Assert.Equal(unchecked((int)0xFFFF2244), image[center + 1]);
        Command(b, 7000, 0x000E);
        Assert.Equal(long.MaxValue, b.NextCycle);
        Command(b, 8000, 0x000B);
        b.Step(b.NextCycle);
        Assert.Equal(2, b.Inspect(12500).Picture);
        Assert.Equal("Paused", b.Inspect(12500).State);
        Command(b, 13000, 0x8102, 0);
        Assert.Equal(0, b.Inspect(13000).Bytes);
    }

    private static void Acknowledge(LightweightCd32Fmv b, long cycle)
    {
        b.Write(0x70090, 2, 0x81, cycle);
        b.Write(0x70088, 2, 10, cycle);
        b.Write(0x7008C, 2, 0, cycle);
    }

    [Fact]
    public void SuccessiveShortSequencesSignalEndAtDecodeThenAtVsyncAndTakeNewGeometry()
    {
        var b = Board();
        Command(b, 0, 0x0104, 0x30);
        Command(b, 0, 0x030f, 0);
        Command(b, 0, 0x000d);
        b.Write(0x80022, 2, 4, 0); // retain the final parameters after each END-D
        var first = GrayPictures(pictures: 1);
        var second = GrayPictures(pictures: 1, width: 8);
        Feed(b, [.. first, .. second]);
        var pixels = new int[454 * 313];
        Advance(b, 130000);
        Assert.Equal(1, b.Inspect(130000).Picture);
        Assert.Equal(16u, b.Read(0x80024, 2, 130000));
        Assert.Equal(0x20u, Host(b, 10, 130000));
        Acknowledge(b, 130000);
        b.Composite(pixels, 454, 313, 142000);
        Assert.Equal(0x10u, Host(b, 10, 142000));
        Acknowledge(b, 142000);

        // Both sequences are already in the DRAM ring. Resume between them.
        using var buffer = new MemoryStream();
        LightweightStatePort.Write(buffer, b.Transfer);
        var other = Board();
        buffer.Position = 0;
        LightweightStatePort.Read(buffer, other.Transfer);
        foreach (var board in new[] { b, other })
        {
            Advance(board, 400000);
            Assert.Equal(2, board.Inspect(400000).Picture);
            Assert.Equal(8u, board.Read(0x80024, 2, 400000));
            Assert.Equal(0x20u, Host(board, 10, 400000));
            Acknowledge(board, 400000);
            board.Composite(pixels, 454, 313, 426000);
            Assert.Equal(0x10u, Host(board, 10, 426000));
        }
    }

    [Theory]
    [InlineData(true, 12)]
    [InlineData(false, 8)]
    public void GroupAndSequenceIndicationsFollowHeadersOnlyOnTheirFirstIntraPicture(bool group, uint flags)
    {
        var b = Board();
        Command(b, 0, 0x0104, 12);
        Command(b, 0, 0x000B);
        Feed(b, GrayPictures(group: group, quantizer: true));
        Advance(b, 5000);
        Assert.Equal(0u, Host(b, 10, 5000)); // wait for first display
        Assert.Equal(3u, b.Read(0x80028, 2, 5000)); // ISO rate code, not frames per second
        Assert.Equal(1u, b.Read(0x8002A, 2, 5000));
        Assert.Equal(3u, b.Read(0x80050, 2, 5000)); // position 2 in zigzag, row 1 col 0 in DRAM
        Assert.Equal(group ? 0x8A2u : 0u, b.Read(0x8002E, 2, 5000));
        Assert.Equal(group ? 0xE0Cu : 0u, b.Read(0x80030, 2, 5000));
        Assert.Equal(group ? 0u : 1u, b.Read(0x80022, 2, 5000));
        b = Clone(b);
        b.Composite([], 0, 0, 6000);
        Assert.Equal(flags, Host(b, 10, 6000));
        Acknowledge(b, 6100);
        Command(b, 7000, 0x000B);
        Advance(b, 12000);
        b.Composite([], 0, 0, 13000);
        Assert.Equal(0u, Host(b, 10, 13000));
    }

    [Fact]
    public void RepeatedSequenceHeadersCanChangeQuantizersWithoutLosingAReference()
    {
        var b = Board();
        Command(b, 0, 0x0104, 0x0200);
        Command(b, 0, 0x000A);
        var first = GrayPictures(pictures: 2); // first reference plus the requested scan
        int end = first.AsSpan().IndexOf(new byte[] { 0, 0, 1, 0xB7 });
        var combined = first[..end].Concat(GrayPictures(quantizer: true, group: true)).ToList();
        if ((combined.Count & 1) != 0) combined.Add(0);
        Feed(b, combined.ToArray());
        Advance(b, 5000);
        Assert.Equal(0x200u, Host(b, 10, 5000));
        Assert.Equal(0u, b.Read(0x8002A, 2, 5000));
        Acknowledge(b, 5100);
        b = Clone(b);
        Command(b, 6000, 0x000A);
        Advance(b, 11000);
        Assert.Equal(0x200u, Host(b, 10, 11000));
        Assert.Equal(1u, b.Read(0x8002A, 2, 11000));
    }

    [Theory]
    [InlineData(0x80020u)]
    [InlineData(0x8002Cu)]
    public void HeaderSemaphoresBlockConsumptionAndWriteProtectionPreservesTheHostSequence(uint semaphore)
    {
        var b = Board();
        b.Write(0x80020, 2, 0x4242, 0);
        b.Write(0x80022, 2, 7, 0); // NewSeq, SeqWP, SeqNoDef
        b.Write(0x80024, 2, 8, 0);
        b.Write(0x80026, 2, 16, 0);
        b.Write(0x80028, 2, 4, 0);
        b.Write(0x80020, 2, 0, 0);
        Command(b, 0, 0x000A);
        b.Write(semaphore, 2, 0x4242, 10);
        Feed(b, GrayPictures(group: true, quantizer: true));
        Advance(b, 12000);
        Assert.Equal(0, b.Inspect(12000).Picture);
        Assert.Equal(0x4242u, b.Read(semaphore, 2, 12000));
        b = Clone(b);
        b.Write(semaphore, 2, 0, 12100);
        Advance(b, 20000);
        Assert.Equal(1, b.Inspect(20000).Picture);
        Assert.Equal(6u, b.Read(0x80022, 2, 20000));
        Assert.Equal(8u, b.Read(0x80024, 2, 20000));
        Assert.Equal(4u, b.Read(0x80028, 2, 20000));
        Assert.Equal(0u, b.Read(0x8002A, 2, 20000));
    }

    [Theory]
    [InlineData(0, false, 1)]
    [InlineData(1, false, 0)]
    [InlineData(1, true, 1)]
    [InlineData(2, true, 0)]
    [InlineData(3, false, 1)]
    public void FlushSelectsWhereHeaderlessPlaybackMayResume(ushort filter, bool group, int pictures)
    {
        var b = Board();
        Command(b, 0, 0x000A);
        Feed(b, GrayPictures());
        Advance(b, 5000);
        Command(b, 6000, 0x8102, filter);
        Command(b, 6100, 0x000A);
        // Test an in-progress stream. A sequence_end_code would restore
        // defaults in the two cases where no picture matched the filter.
        var stream = GrayPictures(group: group);
        int end = stream.AsSpan().IndexOf(new byte[] { 0, 0, 1, 0xB7 });
        Feed(b, stream[12..(end & ~1)]);
        Advance(b, 15000);
        Assert.Equal(pictures, b.Inspect(15000).Picture);
        Assert.Equal(16u, b.Read(0x80024, 2, 15000));
        Command(b, 16000, 0x8102, 4);
        Assert.Equal(352u, b.Read(0x80024, 2, 16000));
        Assert.Equal(240u, b.Read(0x80026, 2, 16000));
        Assert.Equal(4u, b.Read(0x80028, 2, 16000));
    }

    [Fact]
    public void EndRestoresSequenceDefaultsAndResetReleasesVariables()
    {
        var b = Board();
        Command(b, 0, 0x000D);
        Feed(b, GrayPictures(pictures: 2, width: 8));
        Advance(b, 12000);
        Assert.Equal(8u, b.Read(0x80024, 2, 12000));
        Advance(b, 320000);
        Assert.Equal(352u, b.Read(0x80024, 2, 320000));
        Assert.Equal(1u, b.Read(0x80022, 2, 320000));
        Command(b, 321000, 0x8000);
        Assert.Equal(0u, b.Read(0x80022, 2, 321000));
        Assert.Equal(0u, b.Read(0x80020, 2, 321000));
        Assert.Equal(0u, b.Read(0x8002C, 2, 321000));
    }

    [Fact]
    public void MissingEndCodeReportsStarvationWithoutEndInterrupts()
    {
        var b = Board();
        Command(b, 0, 0x0104, 0x130);
        Command(b, 0, 0x000d);
        var stream = GrayPictures();
        stream.AsSpan(stream.AsSpan().LastIndexOf(new byte[] { 0, 0, 1, 0xb7 })).Clear();
        Feed(b, stream);
        Advance(b, Hz);
        Assert.Equal(12, b.Inspect(Hz).Picture);
        Assert.Equal(0x100u, Host(b, 10, Hz));
    }

    [Fact]
    public void AnAnnouncedPacketCanStarveAtEveryWordAndResumeAcrossAState()
    {
        var stream = GrayPictures(reorder: true, alternate: true, pictures: 4, predict: true, group: true);
        for (int split = 2; split < stream.Length; split += 2)
        {
            var b = Board();
            Command(b, 0, 0x0104, 0x0101);
            Command(b, 0, 0x000D);
            Command(b, 0, 0x0408, (ushort)stream.Length, 0x8000, 0, 0);
            Feed(b, stream[..split]);
            Advance(b, Hz / 2);
            Assert.Equal(0x100u, Host(b, 10, Hz / 2));
            if (split % 10 == 0) b = Clone(b);
            Acknowledge(b, Hz / 2 + 1);
            for (int i = split; i < stream.Length; i += 2)
                b.Write(0x60000, 2, BinaryPrimitives.ReadUInt16BigEndian(stream.AsSpan(i)), Hz / 2 + i);
            Advance(b, Hz);
            Assert.True(b.Inspect(Hz).Picture == 4, $"Lost a picture after byte {split}");
            Assert.Equal(0u, Host(b, 10, Hz) & 1);
        }
    }

    [Theory]
    [InlineData(2)]  // start code split between port writes
    [InlineData(8)]  // sequence header
    [InlineData(14)] // first picture start code
    [InlineData(20)] // picture header
    [InlineData(24)] // first slice start
    [InlineData(26)] // part way through the macroblock
    [InlineData(44)] // next picture
    public void UnderflowDoesNotConsumeAnIncompletePictureOrDiscardItsPredictionChain(int split)
    {
        var b = Board();
        var stream = GrayPictures(alternate: true, pictures: 4);
        Command(b, 0, 0x0104, 0x0101);
        Command(b, 0, 0x000D);
        Feed(b, stream[..split]);
        Advance(b, Hz / 2);
        Assert.Equal(0x100u, Host(b, 10, Hz / 2));
        if (split <= 26) Assert.Equal(0, b.Inspect(Hz / 2).Picture);
        b = Clone(b);
        for (int i = split; i < stream.Length; i += 2)
            b.Write(0x60000, 2, BinaryPrimitives.ReadUInt16BigEndian(stream.AsSpan(i)), Hz / 2 + i);
        Advance(b, Hz);
        Assert.Equal(4, b.Inspect(Hz).Picture);
        Assert.Equal(0u, Host(b, 10, Hz) & 1);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DataErrorStopsSynthesizingTimestampsUntilTheNextValidPacket(bool restart)
    {
        var events = new List<LightweightCd32FmvAccess>();
        var b = Board(events.Add);
        var stream = GrayPictures(reorder: true, pictures: 6);
        byte[] code = [0, 0, 1, 0];
        int i3 = 16 + stream.AsSpan(16).IndexOf(code);
        int b1 = i3 + 4 + stream.AsSpan(i3 + 4).IndexOf(code);
        stream = [.. stream.AsSpan(0, b1), 0, 0, 1, 0xB4, .. stream.AsSpan(b1)];
        int b2 = b1 + 8 + stream.AsSpan(b1 + 8).IndexOf(code);
        Command(b, 0, 0x000D);
        Command(b, 0, 0x0408, (ushort)(i3 & ~1), 0x8000, 0, 50);
        // I3 is decoded, but still waiting for display when the data error occurs.
        Command(b, 0, 0x0408, (ushort)((b2 & ~1) - (i3 & ~1)), 0x8000, 0, 30000);
        Command(b, 0, 0x0408, (ushort)(stream.Length - (b2 & ~1)), (ushort)(restart ? 0x8000 : 0), 0, 7250);
        Feed(b, stream);
        Advance(b, Hz / 2);
        Assert.Single(events, e => e.Kind == "BAD");
        long[] pts = restart ? [50, -1, 7250, 10850, 14450, 18050] : [50, -1, -1, -1, -1, -1];
        Assert.Equal(pts, events.Where(e => e.Kind == "PIC").Select(e => e.Extra));
    }

    [Theory]
    [InlineData(0, 3)] // bad I3, suppress B1 and B2 until I4
    [InlineData(1, 5)] // bad B1, keep B2
    [InlineData(2, 6)] // explicit sequence_error_code between I3 and B1
    [InlineData(3, 6)] // bad GOP header before B1
    [InlineData(4, 3)] // bad P3, suppress B1 and B2 until I4
    [InlineData(5, 6)] // reserved picture type, skip only that header
    public void DecoderResynchronizesWithinTheSequenceAndRetainsGoodReferences(int fault, int expected)
    {
        var b = Board();
        Command(b, 0, 0x0104, 1);
        Command(b, 0, 0x000D);
        var stream = GrayPictures(reorder: true, predict: true, alternate: true, pictures: 6);
        byte[] code = [0, 0, 1, 0];
        int second = 16 + stream.AsSpan(16).IndexOf(code);
        int third = second + 4 + stream.AsSpan(second + 4).IndexOf(code);
        if (fault is 0 or 1 or 4)
        {
            int target = fault == 1 ? third : second;
            if (fault == 4) stream[second + 5] = (byte)((stream[second + 5] & 0xC7) | 0x10);
            int slice = target + 4 + stream.AsSpan(target + 4).IndexOf(new byte[] { 0, 0, 1, 1 });
            stream[slice + 3] = 2; // second macroblock row in a 16-line stream
        }
        else
        {
            byte[] damage = fault switch
            {
                2 => [0, 0, 1, 0xB4],
                3 => [0, 0, 1, 0xB8, 0xFF, 0xF7, 0xFA, 0xFF],
                _ => [0, 0, 1, 0, 0, 0x38, 0xFF, 0xFF]
            };
            stream = [.. stream.AsSpan(0, third), .. damage, .. stream.AsSpan(third)];
        }
        Feed(b, stream);
        Advance(b, Hz / 20);
        Assert.Equal(1u, Host(b, 10, Hz / 20));
        Acknowledge(b, Hz / 20 + 1);
        b = Clone(b);
        Advance(b, Hz / 2);
        Assert.Equal(expected, b.Inspect(Hz / 2).Picture);
        Assert.Equal(0u, Host(b, 10, Hz / 2));
        Assert.Equal(0, b.Inspect(Hz / 2).Bytes);
    }

    [Fact]
    public void ACorruptSequenceCannotFlushTheNextOneInTheSamePacket()
    {
        var b = Board();
        Command(b, 0, 0x0104, 0x0001);
        Command(b, 0, 0x000D);
        var broken = GrayPictures(pictures: 1);
        broken[7] &= 0xf0;
        var good = GrayPictures(pictures: 3);
        Feed(b, [.. broken, .. good]);
        Advance(b, Hz / 2);
        Assert.Equal(1u, Host(b, 10, Hz / 2));
        Assert.Equal(3, b.Inspect(Hz / 2).Picture);
    }

    [Fact]
    public void DamagedShortHeaderRaisesErrorAndAValidSequenceCanFollow()
    {
        var b = Board();
        Command(b, 0, 0x0104, 1);
        Command(b, 0, 0x000d);
        var invalid = GrayPictures(pictures: 1);
        invalid[7] &= 0xf0; // forbidden frame rate code
        Feed(b, invalid);
        Advance(b, 20000);
        Assert.Equal(1u, Host(b, 10, 20000));
        Acknowledge(b, 20000);
        var good = GrayPictures(pictures: 1);
        for (int i = 0; i < good.Length; i += 2)
            b.Write(0x60000, 2, BinaryPrimitives.ReadUInt16BigEndian(good.AsSpan(i)), 20000 + i);
        Advance(b, 80000);
        Assert.Equal(1, b.Inspect(80000).Picture);
        Assert.Equal(0u, Host(b, 10, 80000));
    }

    [Fact]
    public void DecoderSnapshotsPreservePartialFifoPredictionAndPendingOutput()
    {
        var a = Board();
        var stream = GrayPictures();
        Command(a, 0, 0x000D);
        for (int i = 0; i < stream.Length - 6; i += 2)
            a.Write(0x60000, 2, BinaryPrimitives.ReadUInt16BigEndian(stream.AsSpan(i)), i);
        a.Step(a.NextCycle);
        using var buffer = new MemoryStream();
        LightweightStatePort.Write(buffer, a.Transfer);
        var b = Board();
        buffer.Position = 0;
        LightweightStatePort.Read(buffer, b.Transfer);
        foreach (var board in new[] { a, b })
        {
            for (int i = stream.Length - 6; i < stream.Length; i += 2)
                board.Write(0x60000, 2, BinaryPrimitives.ReadUInt16BigEndian(stream.AsSpan(i)), 5000 + i);
            var pixels = new int[454 * 313];
            for (int vsync = 1; vsync <= 27; vsync++)
            {
                while (board.NextCycle <= vsync * 142000) board.Step(board.NextCycle);
                board.Composite(pixels, 454, 313, vsync * 142000);
                Array.Clear(pixels);
            }
            Assert.Equal(12, board.Inspect(Hz).Picture);
        }
        using var left = new MemoryStream();
        using var right = new MemoryStream();
        LightweightStatePort.Write(left, a.Transfer);
        LightweightStatePort.Write(right, b.Transfer);
        Assert.Equal(left.ToArray(), right.ToArray());
        var other = new LightweightCd32Fmv(Expansion(31), Hz, null);
        left.Position = 0;
        Assert.Throws<InvalidDataException>(() => LightweightStatePort.Read(left, other.Transfer));
    }

    [Fact]
    public void DebuggerSeesCartridgeBanksWithoutIncrementingMemoryPorts()
    {
        var accesses = new List<LightweightCd32FmvAccess>();
        using var m = new LightweightA500Machine(LightweightA500Configuration.CreateCd32() with
            { Cd32FmvRom = Expansion(), Cd32FmvObserver = accesses.Add });
        var c = m.Cycle;
        const M68kBusAccessKind write = M68kBusAccessKind.CpuDataWrite;
        m.WriteByte(0xe8004a, 0, ref c, write);
        m.WriteByte(0xe80048, 0x20, ref c, write);
        m.WriteWord(0x280004, 0x4e71, ref c, write);
        // CPU_tmem is a readable, auto-incrementing diagnostic port (CL450 §8.4.3).
        m.WriteWord(0x270038, 3, ref c, write);
        m.WriteWord(0x270046, 0x4321, ref c, write);
        m.WriteWord(0x270038, 3, ref c, write);
        m.Cpu.Cycles = m.Cycle;
        accesses.Clear();
        LightweightDebuggerTests.AssertInspectorReads(m, (0x200000, 0xd000), (0x280004, 0x4e71),
            (0x270046, 0x4321), (0x270038, 3));
        using var debug = m.OpenDebugger();
        Assert.NotNull(debug.Disassemble(0x280004));
        Assert.Null(debug.Disassemble(0x270046));
        Assert.Empty(accesses);
        Assert.Equal(0x4321, m.ReadWord(0x270046, ref c, M68kBusAccessKind.CpuDataRead));
        Assert.Equal(4, m.ReadWord(0x270038, ref c, M68kBusAccessKind.CpuDataRead));
    }
}
