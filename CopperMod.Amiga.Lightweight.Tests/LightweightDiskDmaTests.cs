using Copper68k;
using Xunit;

namespace CopperMod.Amiga.Lightweight.Tests;

public sealed class LightweightDiskDmaTests
{
    private const long NextLine = LightweightClock.CpuCyclesPerLine;
    private const long LastAddress = 22;
    private const long LastOutput = 24;

    [Fact]
    public void FirstEnableOnlyArmsAndDisableCancelsWithoutInterrupt()
    {
        using var m = new LightweightA500Machine();
        Write(m, 0x024, 0x8001);
        Assert.False(m.DiskDmaActive);
        Write(m, 0x024, 0x8002); // The second value, not equality, starts DMA.
        Assert.True(m.DiskDmaActive);
        Assert.Equal(2, m.DiskDmaRemaining);
        Write(m, 0x024, 0x4000);
        Assert.False(m.DiskDmaActive);
        Assert.Equal(0, m.Intreq & 2);
        Assert.Equal(long.MaxValue, m.DiskDmaNextCycle);
    }

    [Theory]
    [InlineData(0x8000)]
    [InlineData(0x80FF)]
    public void ZeroLengthSecondStrobeCompletesWithoutMemoryTransfer(int first)
    {
        using var m = new LightweightA500Machine();
        m.WriteChipWordDma(0x1000, 0);
        Write(m, 0x022, 0x1000);
        Write(m, 0x024, (ushort)first);
        Assert.Equal(0, m.Intreq & 2);
        Write(m, 0x024, 0x8000);
        Assert.Equal(2, m.Intreq & 2);
        Assert.False(m.DiskDmaActive);
        Assert.Equal(0x1000u, m.GetDiskPointer());
        Assert.Equal(0, m.ReadChipWordDma(0x1000));
    }

    [Fact]
    public void ArmingAnUnsynchronizedReadKeepsTheReceiversPartialWord()
    {
        using var m = new LightweightA500Machine();
        m.UseInjectedDiskInput();
        m.WriteChipWordDma(0x1000, 0);
        Write(m, 0x022, 0x1000);
        Write(m, 0x096, 0x8210);
        for (var bit = 0; bit < 12; bit++)
            m.ReceiveDiskBit(0, false, m.Cycle);

        Write(m, 0x024, 0x8002);
        Write(m, 0x024, 0x8002);
        for (var bit = 0; bit < 3; bit++)
            m.ReceiveDiskBit(0, false, m.Cycle);
        Assert.Equal(long.MaxValue, m.DiskDmaNextCycle);

        m.ReceiveDiskBit(0xCAFE, false, m.Cycle);
        m.AdvanceHardwareTo(LastOutput);

        Assert.Equal(0xCAFE, m.ReadChipWordDma(0x1000));
        Assert.Equal(0x1002u, m.GetDiskPointer());
        Assert.Equal(1, m.DiskDmaRemaining);
    }

    [Fact]
    public void ThreeWordFifoUsesSeparateAddressAndRamPhases()
    {
        using var m = Armed(3);
        FeedWord(m, 0x1234);
        FeedWord(m, 0x5678);
        FeedWord(m, 0x9ABC);
        for (var i = 0; i < 3; i++)
        {
            var input = 14 + 4 * i;
            m.AdvanceHardwareTo(input);
            Assert.Equal((uint)(0x1002 + 2 * i), m.GetDiskPointer());
            Assert.Equal(0, m.ReadChipWordDma((uint)(0x1000 + 2 * i)));
            Assert.False(m.CanCopperOwnOutputSlot(input + 2));
            Assert.False(m.CanBitplaneOwnOutputSlot(input + 2));
            Assert.False(m.CanSpriteOwnOutputSlot(input + 2));
            Assert.False(m.CanBlitterAdvanceControl(input));
            Assert.Equal(3 - i, m.DiskDmaRemaining);
            Assert.Equal(0, m.Intreq & 2);
            m.AdvanceHardwareTo(input + 2);
            Assert.True(m.IsHigherPriorityOutputOwned(input + 2));
        }
        Assert.Equal(0x1234, m.ReadChipWordDma(0x1000));
        Assert.Equal(0x5678, m.ReadChipWordDma(0x1002));
        Assert.Equal(0x9ABC, m.ReadChipWordDma(0x1004));
        Assert.Equal(0, m.DiskDmaRemaining);
        Assert.Equal(2, m.Intreq & 2);
        Assert.False(m.DiskDmaActive);
        Assert.Null(m.UnsupportedActiveFeature);
    }

    [Theory]
    [InlineData(1, 22)]
    [InlineData(2, 18)]
    public void OcsReadRequestsTheLastSlotsForWordsQueuedAtTheLineSample(int queued, long firstAddress)
    {
        using var m = Armed(4);
        FeedWord(m, 0x1234);
        if (queued == 2) FeedWord(m, 0x5678);
        m.AdvanceHardwareTo(firstAddress - 2);
        Assert.Equal(0x1000u, m.GetDiskPointer());
        m.AdvanceHardwareTo(firstAddress);
        Assert.Equal(0x1002u, m.GetDiskPointer());
        Assert.Equal(0, m.ReadChipWordDma(0x1000));
        m.AdvanceHardwareTo(LastOutput);
        Assert.Equal((uint)(0x1000 + 2 * queued), m.GetDiskPointer());
        Assert.Equal(0x1234, m.ReadChipWordDma(0x1000));
        if (queued == 2) Assert.Equal(0x5678, m.ReadChipWordDma(0x1002));
    }

    [Fact]
    public void OcsWordReceivedAfterTheLineSampleWaitsForTheNextLine()
    {
        using var m = Armed(3);
        FeedWord(m, 0x1234);
        m.AdvanceHardwareTo(4); // H2 follows Paula's H1 request sample.
        FeedWord(m, 0x5678);
        m.AdvanceHardwareTo(LastOutput);
        Assert.Equal(0x1002u, m.GetDiskPointer());
        Assert.Equal(0x1234, m.ReadChipWordDma(0x1000));
        Assert.Equal(0, m.ReadChipWordDma(0x1002));
        m.AdvanceHardwareTo(NextLine + LastOutput);
        Assert.Equal(0x1004u, m.GetDiskPointer());
        Assert.Equal(0x5678, m.ReadChipWordDma(0x1002));
    }

    [Fact]
    public void CpuCannotUseCompletedDiskOutputCck()
    {
        using var m = Armed(2);
        FeedWord(m, 0xCAFE);
        long cycle = LastOutput;
        Assert.Equal(0xCAFE, m.ReadWord(0x1000, ref cycle, M68kBusAccessKind.CpuDataRead));
        Assert.Equal(28, cycle); // Disk OUT24; CPU accepts26, completes28.
    }

    [Fact]
    public void AcceptedWordSurvivesCancelAndPointerWriteButDoesNotCompleteNewTransfer()
    {
        using var m = Armed(2);
        FeedWord(m, 0xCAFE);
        m.AdvanceHardwareTo(LastAddress);
        Write(m, 0x024, 0x4000);
        Write(m, 0x022, 0x2000);
        Write(m, 0x024, 0x8002);
        Write(m, 0x024, 0x8002);
        FeedWord(m, 0xBEEF);
        FeedWord(m, 0xABCD);
        m.AdvanceHardwareTo(LastOutput);
        Assert.Equal(0xCAFE, m.ReadChipWordDma(0x1000));
        Assert.Equal(0, m.ReadChipWordDma(0x2000));
        Assert.Equal(2, m.DiskDmaRemaining);
        Assert.Equal(0, m.Intreq & 2);
        m.AdvanceHardwareTo(NextLine + 20);
        Assert.Equal(0xBEEF, m.ReadChipWordDma(0x2000));
        Assert.Equal(0, m.Intreq & 2);
        m.AdvanceHardwareTo(NextLine + LastOutput);
        Assert.Equal(0xABCD, m.ReadChipWordDma(0x2002));
        Assert.Equal(2, m.Intreq & 2);
    }

    [Fact]
    public void CancelBeforeAddressAcceptanceDropsQueuedWord()
    {
        using var m = Armed(2);
        FeedWord(m, 0xFFFF);
        m.AdvanceHardwareTo(12);
        Write(m, 0x024, 0x4000);
        m.AdvanceHardwareTo(500);
        Assert.Equal(0, m.ReadChipWordDma(0x1000));
        Assert.Equal(0x1000u, m.GetDiskPointer());
        Assert.Equal(0, m.Intreq & 2);
    }

    [Theory]
    [InlineData(0x0010)]
    [InlineData(0x0200)]
    public void DmaDisablePausesQueuedWordButNotAcceptedWord(int mask)
    {
        using var m = Armed(2);
        FeedWord(m, 0xBEEF);
        Write(m, 0x096, (ushort)mask);
        m.AdvanceHardwareTo(LastOutput);
        Assert.Equal(0, m.ReadChipWordDma(0x1000));
        Write(m, 0x096, (ushort)(0x8000 | mask));
        m.AdvanceHardwareTo(NextLine + LastAddress);
        Write(m, 0x096, (ushort)mask);
        m.AdvanceHardwareTo(NextLine + LastOutput);
        Assert.Equal(0xBEEF, m.ReadChipWordDma(0x1000));
        Assert.Equal(0, m.Intreq & 2);
        Assert.Equal(1, m.DiskDmaRemaining);
        Write(m, 0x096, (ushort)(0x8000 | mask));
        FeedWord(m, 0xABCD);
        Assert.Equal(2, m.Intreq & 2);
        Assert.Equal(0x1002u, m.GetDiskPointer());
    }

    [Theory]
    [InlineData(0, LastOutput, true)]
    [InlineData(20, LastOutput, false)]
    [InlineData(22, LastOutput, false)]
    [InlineData(26, 26, false)]
    public void OcsLastReadWordMustBeInTheSampledRequest(long cycle, long drainCycle, bool preserved)
    {
        using var m = Armed(2);
        m.WriteChipWordDma(0x1002, 0xA55A);
        FeedWord(m, 0xCAFE);
        m.AdvanceHardwareTo(cycle);
        FeedWord(m, 0xBEEF);
        Assert.Equal(cycle == drainCycle ? 2 : 0, m.Intreq & 2);
        m.AdvanceHardwareTo(drainCycle);
        Assert.Equal(0xCAFE, m.ReadChipWordDma(0x1000));
        Assert.Equal(preserved ? 0xBEEF : 0xA55A, m.ReadChipWordDma(0x1002));
        Assert.Equal(preserved ? 0x1004u : 0x1002u, m.GetDiskPointer());
        Assert.Equal(0, m.DiskDmaRemaining);
        Assert.Equal(2, m.Intreq & 2);
        Assert.False(m.DiskDmaActive);
    }

    [Fact]
    public void WordsyncDiscardsFirstMatchAndStoresFollowingAlignedSync()
    {
        using var m = Armed(2, sync: true);
        FeedWord(m, 0x1111);
        Assert.Equal(long.MaxValue, m.DiskDmaNextCycle);
        m.ReceiveDiskBit(0x4489, true, m.Cycle);
        FeedWord(m, 0x4489, equal: true);
        FeedWord(m, 0xABCD);
        m.AdvanceHardwareTo(LastOutput);
        Assert.Equal(0x4489, m.ReadChipWordDma(0x1000));
        Assert.Equal(0xABCD, m.ReadChipWordDma(0x1002));
    }

    [Fact]
    public void UnalignedSubsequentMatchRestartsWordBoundary()
    {
        using var m = Armed(2, sync: true);
        m.ReceiveDiskBit(0x4489, true, m.Cycle);
        for (var i = 0; i < 7; i++) m.ReceiveDiskBit(0, false, m.Cycle);
        m.ReceiveDiskBit(0x4489, true, m.Cycle);
        for (var i = 0; i < 15; i++) m.ReceiveDiskBit(0x1234, false, m.Cycle);
        Assert.Equal(long.MaxValue, m.DiskDmaNextCycle);
        m.ReceiveDiskBit(0x1234, false, m.Cycle);
        Write(m, 0x096, 0x8210); // Refresh the canonical deadline after test injection.
        m.AdvanceHardwareTo(LastOutput);
        Assert.Equal(0x1234, m.ReadChipWordDma(0x1000));
    }

    [Theory]
    [InlineData(14, 456, 476)]
    [InlineData(22, 456, 476)]
    [InlineData(142100, 142104, 142124)] // Queued word crosses the PAL long-field boundary.
    public void NewlyReadyWordWaitsForAFutureAddressPhase(long ready, long sample, long input)
    {
        using var m = Armed(2);
        m.AdvanceHardwareTo(ready);
        FeedWord(m, 0xABCD);
        Assert.Equal(sample, m.DiskDmaNextCycle);
        m.AdvanceHardwareTo(sample);
        Assert.Equal(0x1000u, m.GetDiskPointer());
        Assert.Equal(input, m.DiskDmaNextCycle);
        m.AdvanceHardwareTo(input);
        Assert.Equal(0, m.ReadChipWordDma(0x1000));
        m.AdvanceHardwareTo(input + 2);
        Assert.Equal(0xABCD, m.ReadChipWordDma(0x1000));
    }

    [Fact]
    public void PointerWrapsWithinChipRamAndResetRevokesPendingHardware()
    {
        using var m = Armed(3);
        Write(m, 0x020, 0xFFFF);
        Write(m, 0x022, 0xFFFF);
        FeedWord(m, 0xA55A);
        m.AdvanceHardwareTo(LastAddress);
        Assert.Equal(0u, m.GetDiskPointer());
        m.AdvanceHardwareTo(LastOutput);
        Assert.Equal(0xA55A, m.ReadChipWordDma(0x7FFFE));
        FeedWord(m, 0xFACE);
        m.AdvanceHardwareTo(NextLine + LastAddress);
        m.ResetExternalDevices(m.Cycle);
        m.AdvanceHardwareTo(NextLine + LastOutput);
        Assert.Equal(0, m.ReadChipWordDma(0));
        Assert.False(m.DiskDmaActive);
        Assert.Equal(0, m.Intreq & 2);
    }

    [Theory]
    [InlineData(32, 32, 0)] // Final serial word arrives while the preceding transfer is still pending.
    [InlineData(32, 31, 120)] // The preceding word reaches RAM before the final word finishes.
    [InlineData(32, 32, 250)] // The preceding word arrives just after the line's request sample.
    [InlineData(6334, 6333, 0)]
    public void ActualAdfSerialInputTransfersFollowingWordAndCompletesWithoutAllocation(
        int words, int storedWords, int motorStartDelay)
    {
        using var m = Armed(words, sync: true);
        var image = new byte[LightweightFloppyDrive.StandardAdfBytes];
        for (var i = 0; i < image.Length; i++) image[i] = (byte)(i * 17 + i / 512);
        var expectedDrive = new LightweightFloppyDrive();
        expectedDrive.Mount(image);
        m.MountAdf(image);
        Write(m, 0x09E, 0x8100);
        m.AdvanceHardwareTo(m.Cycle + motorStartDelay);
        var cycle = m.Cycle;
        m.WriteByte(0xBFD100, 0x77, ref cycle, M68kBusAccessKind.CpuDataWrite);
        m.WriteByte(0xBFD300, 0xFF, ref cycle, M68kBusAccessKind.CpuDataWrite);
        var first = m.DiskSerialNextCycle;
        m.AdvanceHardwareTo(first - 2);
        var allocated = GC.GetAllocatedBytesForCurrentThread();
        var lastCell = DiskFormatFixture.FirstSyncCell + 16L * words;
        m.AdvanceHardwareTo(DiskFormatFixture.DoubleDensityCellCycle(first, lastCell) + 454);
        allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
        Assert.Equal(0, allocated);
        Assert.Equal(0x4489, m.ReadChipWordDma(0x1000)); // Second sync in sector header.
        for (var word = 0; word < storedWords; word++)
        {
            var offset = (DiskFormatFixture.DoubleDensityGapBytes + 6 + word * 2) % expectedDrive.Track.Length;
            var expected = (expectedDrive.Track[offset] << 8) | expectedDrive.Track[offset + 1];
            Assert.Equal(expected, m.ReadChipWordDma((uint)(0x1000 + word * 2)));
        }
        Assert.Equal((uint)(0x1000 + 2 * storedWords), m.GetDiskPointer());
        Assert.Equal(0, m.DiskDmaRemaining);
        Assert.Equal(2, m.Intreq & 2);
        Assert.Null(m.UnsupportedActiveFeature);
    }

    [Fact]
    public void EmptyFifoReadCompletionWakesStoppedCpuThroughLevelOneAutovector()
    {
        using var m = new LightweightA500Machine();
        m.WriteChipWordDma(0x1000, 0x4E72);
        m.WriteChipWordDma(0x1002, 0x2000);
        m.WriteChipWordDma(0x0064, 0);
        m.WriteChipWordDma(0x0066, 0x1100);
        m.WriteChipWordDma(0x1100, 0x4E71);
        m.WriteChipWordDma(0x1102, 0x60FC);
        m.Reset();
        m.ExecuteFrame();
        Assert.True(m.Cpu.Stopped);
        Write(m, 0x022, 0x2000);
        Write(m, 0x096, 0x8210);
        Write(m, 0x09A, 0xC002);
        Write(m, 0x024, 0x8001);
        Write(m, 0x024, 0x8001);
        FeedWord(m, 0xA55A);
        m.ExecuteFrame();
        Assert.False(m.Cpu.Stopped);
        Assert.Equal(1, (m.Cpu.StatusRegister >> 8) & 7);
        Assert.InRange(m.Cpu.ProgramCounter, 0x1100u, 0x1104u);
        Assert.Equal(0, m.ReadChipWordDma(0x2000));
    }

    [Fact]
    public void CpuAndCopperShareSecondStrobeState()
    {
        using var m = new LightweightA500Machine();
        var cycle = m.Cycle;
        m.WriteWord(0xDFF024, 0x80FF, ref cycle, M68kBusAccessKind.CpuDataWrite);
        Assert.Equal(0, m.Intreq & 2);
        Write(m, 0x024, 0x8000);
        Assert.Equal(2, m.Intreq & 2);
    }

    [Fact]
    public void ResumingIdleReadWithTwoQueuedWordsPreservesThreeGrantsAndFinishes()
    {
        using var m = new LightweightA500Machine();
        for (uint address = 0x1000; address <= 0x100A; address += 2)
            m.WriteChipWordDma(address, 0xA55A);
        Write(m, 0x09E, 0x8100); // FAST, no selected drive
        Write(m, 0x022, 0x1000);
        Write(m, 0x096, 0x8210);
        Write(m, 0x024, 0x8005);
        Write(m, 0x024, 0x8005);

        // Pause with two complete words and miss the next H1 request sample.
        m.AdvanceHardwareTo(NextLine);
        Write(m, 0x096, 0x0010);
        m.AdvanceHardwareTo(NextLine + LastOutput);
        Write(m, 0x096, 0x8010);
        m.AdvanceHardwareTo(2 * NextLine);
        Assert.Null(m.UnsupportedActiveFeature);
        Assert.Equal(0x1000u, m.GetDiskPointer());
        Assert.Equal(5, m.DiskDmaRemaining);

        for (var i = 0; i < 3; i++)
        {
            var address = (uint)(0x1000 + i * 2);
            m.AdvanceHardwareTo(2 * NextLine + 14 + i * 4);
            Assert.Equal(0xA55A, m.ReadChipWordDma(address));
            m.AdvanceHardwareTo(2 * NextLine + 16 + i * 4);
            Assert.Equal(0, m.ReadChipWordDma(address));
        }
        Assert.Equal(2, m.DiskDmaRemaining);
        Assert.Equal(0, m.Intreq & 2);
        m.AdvanceHardwareTo(3 * NextLine + LastOutput);
        Assert.Equal(0, m.ReadChipWordDma(0x1006));
        Assert.Equal(0, m.ReadChipWordDma(0x1008));
        Assert.Equal(0xA55A, m.ReadChipWordDma(0x100A));
        Assert.Equal(0x100Au, m.GetDiskPointer());
        Assert.Equal(2, m.Intreq & 2);
        Assert.False(m.DiskDmaActive);
        Assert.Null(m.UnsupportedActiveFeature);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    public void NonIdleFifoOverflowIsNotSilentlyAccepted(ushort incoming)
    {
        using var m = Armed(8);
        for (var i = 0; i < 3; i++) FeedWord(m, (ushort)i);
        FeedWord(m, incoming);
        Assert.Contains("FIFO overrun", m.UnsupportedActiveFeature!);
    }

    [Fact]
    public void ActiveReprogrammingIsNotSilentlyAccepted()
    {
        using var reprogrammed = Armed(8);
        Write(reprogrammed, 0x024, 0x8002);
        Assert.Contains("active DSKLEN", reprogrammed.UnsupportedActiveFeature!);
    }

    internal static long AdvanceToDiskReadAddress(LightweightA500Machine machine)
    {
        var pointer = machine.GetDiskPointer();
        var limit = machine.Cycle + NextLine + LastOutput;
        while (machine.GetDiskPointer() == pointer)
        {
            var next = machine.DiskDmaNextCycle;
            Assert.InRange(next, machine.Cycle, limit);
            machine.AdvanceHardwareTo(Math.Max(next, machine.Cycle + 1));
        }
        return machine.Cycle;
    }

    private static LightweightA500Machine Armed(int count, bool sync = false)
    {
        var m = new LightweightA500Machine();
        m.UseInjectedDiskInput();
        m.WriteChipWordDma(0, 0);
        for (uint address = 0x1000; address < 0x1040; address += 2)
            m.WriteChipWordDma(address, 0);
        Write(m, 0x022, 0x1000);
        Write(m, 0x096, 0x8210);
        if (sync) Write(m, 0x09E, 0x8400);
        Write(m, 0x024, (ushort)(0x8000 | count));
        Write(m, 0x024, (ushort)(0x8000 | count));
        return m;
    }

    // Inject receiver output to isolate the FIFO/clock contract. Real bit-rate
    // and ADF execution are checked separately above and in DiskSerialTests.
    private static void FeedWord(LightweightA500Machine m, ushort word, bool equal = false)
    {
        for (var i = 0; i < 16; i++) m.ReceiveDiskBit(word, equal && i == 15, m.Cycle);
        Write(m, 0x096, 0x8210);
    }

    private static void Write(LightweightA500Machine m, ushort offset, ushort value)
        => m.WriteCustomRegisterFromCopper(offset, value, m.Cycle);
}
