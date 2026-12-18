using Xunit;

namespace CopperMod.Amiga.Lightweight.Tests;

public sealed class LightweightPaulaDmaTests
{
    [Theory]
    [InlineData(false, 454, 0, 454)]
    [InlineData(false, 454, 2, 908)]
    [InlineData(false, 454, 18, 908)] // Cubic Dream
    [InlineData(true, 454, 0, 454)]
    [InlineData(true, 454, 2, 910)]
    [InlineData(true, 454, 18, 910)] // Alien 3
    [InlineData(true, 910, 0, 910)]
    [InlineData(true, 910, 2, 1364)]
    public void AliceSamplesAllStartupRequestsAtLineStart(
        bool ntsc, int lineStart, int enableOffset, int transferLineStart)
    {
        using var m = CreateAlice();
        for (var channel = 0; channel < 4; channel++) Configure(m, channel);
        if (ntsc) Write(m, 0x1DC, 0, 0);
        Write(m, 0x096, 0x820F, lineStart + enableOffset);

        m.AdvanceHardwareTo(transferLineStart + 24);
        Assert.Equal(0, m.Intreq & 0x0780);
        for (var channel = 0; channel < 4; channel++)
        {
            var output = transferLineStart + 28 + channel * 4;
            m.AdvanceHardwareTo(output);
            Assert.True(m.IsHigherPriorityOutputOwned(output));
            Assert.Equal(0x1000u, m.GetPaulaChannelSnapshot(channel).CurrentAddress);
            m.AdvanceHardwareTo(output + 2);
            Assert.Equal(((1 << (channel + 1)) - 1) << 7, m.Intreq & 0x0780);
        }
    }

    private static LightweightA500Machine CreateAlice() => new(new()
    {
        CpuModel = Copper68k.M68kCpuModel.M68EC020,
        AgnusModel = LightweightAgnusModel.Mos8374Alice,
        DeniseModel = LightweightDeniseModel.Lisa4203,
        ChipRamBytes = 2097152, SlowRamBytes = 0
    });

    [Fact]
    public void AliceRunningAudioStillUsesTheAvailableChannelSlot()
    {
        using var m = CreateAlice();
        Configure(m, length: 4, period: 220);
        m.WriteChipWordDma(0x1004, 0x1262);
        Write(m, 0x096, 0x8201, 0);
        // The third word is requested at CCK 1 of line 3.
        m.AdvanceHardwareTo(3 * 454 + 28);
        Assert.Equal((ushort)0x1262, m.GetPaulaChannelSnapshot(0).PendingData);
    }

    [Fact]
    public void EcsStartupStillAcceptsAnEnableBeforeTheChannelSlot()
    {
        using var m = new LightweightA500Machine(new() { AgnusModel = LightweightAgnusModel.Mos8372A });
        Configure(m);
        Write(m, 0x096, 0x8201, 18);
        m.AdvanceHardwareTo(30);
        Assert.Equal(0x80, m.Intreq & 0x80);
    }

    [Theory]
    [InlineData(0, 2, 0)]
    [InlineData(1, 2, 0)]
    [InlineData(2, 2, 0)]
    [InlineData(3, 2, 0)]
    [InlineData(0, 6, 1)]
    [InlineData(1, 6, 1)]
    [InlineData(2, 6, 1)]
    [InlineData(3, 6, 1)]
    public void AudioDmaUsesTheSharedEarlyLineRequestForEveryChannel(
        int channel, int enableCycle, int linesUntilTransfer)
    {
        using var m = new LightweightA500Machine();
        Configure(m, channel);
        var firstOutput = 28 + channel * 4;
        var expectedOutput = firstOutput + linesUntilTransfer * LightweightClock.CpuCyclesPerLine;
        Write(m, 0x096, (ushort)(0x8200 | 1 << channel), enableCycle);
        m.AdvanceHardwareTo(expectedOutput - 2);
        Assert.Equal(expectedOutput, m.GetPaulaChannelSnapshot(channel).DmaOutputCycle);
        m.AdvanceHardwareTo(expectedOutput);
        Assert.Equal(0x1000u, m.GetPaulaChannelSnapshot(channel).CurrentAddress);
        Assert.True(m.IsHigherPriorityOutputOwned(expectedOutput));
    }

    [Theory]
    [InlineData(330, 4)]
    [InlineData(331, 5)]
    [InlineData(332, 5)]
    public void RunningAudioUsesTheSameEarlyLineCutoff(ushort period, int thirdWordLine)
    {
        const int channel = 3;
        const int output = 40;
        const int lineCycles = LightweightClock.CpuCyclesPerLine;
        using var m = new LightweightA500Machine();
        Configure(m, channel, length: 4, period: period);
        m.WriteChipWordDma(0x1004, 0x1262);
        Write(m, 0x096, 0x8208, 0);

        var requestCycle = lineCycles + output + 2 + period * 4;
        var outputCycle = thirdWordLine * lineCycles + output;
        m.AdvanceHardwareTo(requestCycle);
        Assert.Equal(outputCycle - 2, m.GetPaulaChannelSnapshot(channel).DmaInputCycle);
        m.AdvanceHardwareTo(outputCycle);
        Assert.Equal((ushort)0x1262, m.GetPaulaChannelSnapshot(channel).PendingData);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void StartupDiscardsOldPointerWordThenPlaysFromTheLocationRegister(int channel)
    {
        using var m = new LightweightA500Machine();
        Configure(m, channel, length: 4, period: 350);
        m.WriteChipWordDma(0, 0xDEAD);
        m.WriteChipWordDma(0x1000, 0x1230);
        m.WriteChipWordDma(0x1002, 0x1231);
        var outputCycle = 28 + channel * 4;

        Write(m, 0x096, (ushort)(0x8200 | 1 << channel), 0);
        m.AdvanceHardwareTo(outputCycle);

        var discarded = m.GetPaulaChannelSnapshot(channel);
        Assert.Equal(0u, discarded.PendingAddress);
        Assert.Equal((ushort)0xDEAD, discarded.PendingData);
        Assert.Equal(0x1000u, discarded.CurrentAddress);

        m.AdvanceHardwareTo(outputCycle + LightweightClock.CpuCyclesPerLine + 2);
        var first = m.GetPaulaChannelSnapshot(channel);
        Assert.Equal(0x1000u, first.PendingAddress);
        Assert.Equal((ushort)0x1230, first.OutputLatch);
        Assert.Equal(3, first.RemainingWords);

        m.AdvanceHardwareTo(outputCycle + 2 * LightweightClock.CpuCyclesPerLine + 2);
        var second = m.GetPaulaChannelSnapshot(channel);
        Assert.Equal(0x1002u, second.PendingAddress);
        Assert.Equal((ushort)0x1231, second.HoldingLatch);
    }

    [Theory]
    [InlineData(0, 600)]
    [InlineData(1, 600)]
    [InlineData(2, 900)]
    [InlineData(3, 900)]
    public void CpuWordQueuedAfterDmaOffContinuesAtWordBoundary(int channel, int disableCycle)
    {
        using var m = new LightweightA500Machine();
        Configure(m, channel, period: 200);
        m.WriteChipWordDma(0x1000, 0x1122);
        var irq = (ushort)(0x80 << channel);
        Write(m, 0x096, (ushort)(0x8200 | 1 << channel), 0);
        Write(m, 0x096, (ushort)(1 << channel), disableCycle);
        Write(m, 0x09C, irq, disableCycle + 2);
        Write(m, (ushort)(0x0AA + channel * 16), 0x5566, disableCycle + 4);
        var boundary = 1284 + channel * 4;
        m.AdvanceHardwareTo(boundary - 2);
        Assert.Equal(0, m.Intreq & irq);
        Assert.Equal((ushort)0x1122, m.GetPaulaChannelSnapshot(channel).OutputLatch);
        m.AdvanceHardwareTo(boundary);
        Assert.Equal(irq, m.Intreq & irq);
        Assert.Equal((ushort)0x5566, m.GetPaulaChannelSnapshot(channel).OutputLatch);
        Assert.Equal((sbyte)0x55, m.GetPaulaChannelSnapshot(channel).CurrentSample);
        Assert.False(m.GetPaulaChannelSnapshot(channel).DmaEnabled);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void FixedSlotRetainsAddressThenDataBeforePaulaLoad(int channel)
    {
        using var m = new LightweightA500Machine();
        Configure(m, channel);
        var slot = 28 + channel * 4;
        m.WriteChipWordDma(0, 0x1122);
        Write(m, 0x096, (ushort)(0x8200 | 1 << channel), 0);
        m.AdvanceHardwareTo(slot - 2);
        var accepted = m.GetPaulaChannelSnapshot(channel);
        Assert.Equal(0u, accepted.PendingAddress);
        Assert.Equal(slot, accepted.DmaOutputCycle);
        Assert.Equal(3, accepted.RemainingWords);
        Assert.False(m.CanCopperOwnOutputSlot(slot));
        Assert.False(m.CanBlitterAdvanceControl(slot - 2));
        // A future location update must not redirect an accepted address.
        Write(m, (ushort)(0x0A2 + channel * 16), 0x2000, slot - 1);
        m.WriteChipWordDma(0, 0x3344);
        m.AdvanceHardwareTo(slot);
        var output = m.GetPaulaChannelSnapshot(channel);
        Assert.Equal(0x2000u, output.CurrentAddress);
        Assert.Equal(3, output.RemainingWords);
        Assert.Equal((ushort)0x3344, output.PendingData);
        Assert.True(m.IsHigherPriorityOutputOwned(slot));
        Assert.Equal(0, m.Intreq & (0x80 << channel));
        m.WriteChipWordDma(0, 0x5566);
        m.AdvanceHardwareTo(slot + 2);
        Assert.Equal(LightweightPaulaAudioState.DmaStartupData,
            m.GetPaulaChannelSnapshot(channel).State);
        Assert.Equal((ushort)0x3344, m.GetPaulaChannelSnapshot(channel).PendingData);
        Assert.NotEqual(0, m.Intreq & (0x80 << channel));
        Assert.Equal((sbyte)0, m.GetPaulaChannelSnapshot(channel).CurrentSample);
    }

    [Fact]
    public void StartupDiscardsFirstWordAndRequestsOnlyOneWordPerLine()
    {
        using var m = new LightweightA500Machine();
        Configure(m, period: 4);
        m.WriteChipWordDma(0, 0x7777);
        m.WriteChipWordDma(0x1000, 0x1182);
        Write(m, 0x096, 0x8201, 0);
        m.AdvanceHardwareTo(483);
        Assert.Equal((sbyte)0, m.GetPaulaChannelSnapshot(0).CurrentSample);
        m.AdvanceHardwareTo(484);
        var high = m.GetPaulaChannelSnapshot(0);
        Assert.Equal((ushort)0x1182, high.OutputLatch);
        Assert.Equal((sbyte)0x11, high.CurrentSample);
        Assert.Equal(934, high.DmaInputCycle);
        m.AdvanceHardwareTo(492);
        Assert.Equal(unchecked((sbyte)0x82), m.GetPaulaChannelSnapshot(0).CurrentSample);
        m.AdvanceHardwareTo(900);
        Assert.Equal(unchecked((sbyte)0x82), m.GetPaulaChannelSnapshot(0).CurrentSample);
        Assert.Equal(0x1002u, m.GetPaulaChannelSnapshot(0).CurrentAddress);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void WordRequestAfterDmalSampleLeavesCurrentAudioSlotFree(int channel)
    {
        using var m = new LightweightA500Machine();
        Configure(m, channel, period: 222);
        Write(m, 0x096, (ushort)(0x8200 | 1 << channel), 0);

        // The second played word starts after the line's DMAL sample, but
        // before this channel's fixed address phase.
        m.AdvanceHardwareTo(1372 + channel * 4);
        var audioSlot = 1390L + channel * 4;
        var cpuCycle = audioSlot;
        _ = m.ReadWord(0x2000, ref cpuCycle, Copper68k.M68kBusAccessKind.CpuDataRead);
        Assert.Equal(audioSlot + 2, cpuCycle);

        // The same CPU access loses the slot when the sampled request is due.
        audioSlot += LightweightClock.CpuCyclesPerLine;
        cpuCycle = audioSlot;
        _ = m.ReadWord(0x2000, ref cpuCycle, Copper68k.M68kBusAccessKind.CpuDataRead);
        Assert.Equal(audioSlot + 4, cpuCycle);
    }

    [Fact]
    public void OcsOrdinaryRequestOnDmalSampleCycleOwnsCurrentAudioSlot()
    {
        using var m = new LightweightA500Machine();
        Configure(m, length: 4, period: 220);
        Write(m, 0x096, 0x8201, 0);

        // The byte counter reaches the word boundary on the DMAL sample CCK.
        m.AdvanceHardwareTo(1364);
        var cpuCycle = 1390L;
        _ = m.ReadWord(0x2000, ref cpuCycle, Copper68k.M68kBusAccessKind.CpuDataRead);
        Assert.Equal(1394, cpuCycle);
    }

    [Theory]
    [InlineData(0, 1, 219, 3, false)]
    [InlineData(0, 1, 220, 3, true)]
    [InlineData(1, 1, 219, 3, true)]
    [InlineData(2, 1, 218, 3, true)]
    [InlineData(3, 1, 217, 3, true)]
    [InlineData(0, 3, 220, 3, true)]
    [InlineData(1, 1, 332, 4, false)]
    public void OcsLoopRestartNeedsOneColorClockBeforeDmalSample(
        int channel, ushort length, ushort period, int requestLine, bool usesNextLine)
    {
        const int lineCycles = LightweightClock.CpuCyclesPerLine;
        using var m = new LightweightA500Machine();
        Configure(m, channel, length, period);
        Write(m, 0x096, (ushort)(0x8200 | 1 << channel), 0);

        // Cover a restart at the sample and on either of the preceding two color clocks.
        var currentSlot = requestLine * lineCycles + 28L + channel * 4;
        var cpuCycle = currentSlot;
        _ = m.ReadWord(0x2000, ref cpuCycle, Copper68k.M68kBusAccessKind.CpuDataRead);
        Assert.Equal(currentSlot + (usesNextLine ? 2 : 4), cpuCycle);

        var nextSlot = currentSlot + lineCycles;
        cpuCycle = nextSlot;
        _ = m.ReadWord(0x2000, ref cpuCycle, Copper68k.M68kBusAccessKind.CpuDataRead);
        Assert.Equal(nextSlot + (usesNextLine ? 4 : 2), cpuCycle);
    }

    [Fact]
    public void LengthOneReloadArmsInterruptAtGrantAndSurvivesIdle()
    {
        using var m = new LightweightA500Machine();
        Configure(m, length: 1, period: 200);
        m.WriteChipWordDma(0x1000, 0x1182);
        Write(m, 0x096, 0x8201, 0);
        m.AdvanceHardwareTo(935);
        Assert.False(m.GetPaulaChannelSnapshot(0).DelayedInterruptPending);
        m.AdvanceHardwareTo(936);
        Assert.True(m.GetPaulaChannelSnapshot(0).DelayedInterruptPending);
        Write(m, 0x096, 1, 940);
        m.AdvanceHardwareTo(1284);
        Assert.Equal(LightweightPaulaAudioState.Idle, m.GetPaulaChannelSnapshot(0).State);
        Assert.True(m.GetPaulaChannelSnapshot(0).DelayedInterruptPending);
        Write(m, 0x09C, 0x0080, 1286);
        Write(m, 0x096, 0x8001, 1288);
        Assert.False(m.GetPaulaChannelSnapshot(0).DelayedInterruptPending);
        Assert.NotEqual(0, m.Intreq & 0x80);
    }

    [Fact]
    public void LastWordReadReloadsLocationAndLengthForTheNextRequest()
    {
        using var m = new LightweightA500Machine();
        Configure(m, length: 1, period: 200);
        m.WriteChipWordDma(0x1000, 0x1122);
        m.WriteChipWordDma(0x2000, 0x3344);
        Write(m, 0x096, 0x8201, 0);
        Write(m, 0x0A2, 0x2000, 600);
        Write(m, 0x0A4, 2, 600);
        m.AdvanceHardwareTo(936);
        var last = m.GetPaulaChannelSnapshot(0);
        Assert.Equal(0x1000u, last.PendingAddress);
        Assert.Equal((ushort)0x1122, last.PendingData);
        Assert.Equal(0x2000u, last.CurrentAddress);
        Assert.Equal(2, last.RemainingWords);
        m.AdvanceHardwareTo(1284);
        Assert.Equal((ushort)0x1122, m.GetPaulaChannelSnapshot(0).OutputLatch);
        m.AdvanceHardwareTo(1390);
        var reloaded = m.GetPaulaChannelSnapshot(0);
        Assert.Equal(0x2000u, reloaded.PendingAddress);
        Assert.Equal((ushort)0x3344, reloaded.PendingData);
        Assert.Equal(0x2002u, reloaded.CurrentAddress);
        Assert.Equal(1, reloaded.RemainingWords);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(0x0200)]
    public void DmaOffBeforeInputCancelsButAcceptedReadStillCompletes(ushort disable)
    {
        using var m = new LightweightA500Machine();
        Configure(m);
        Write(m, 0x096, 0x8201, 0);
        Write(m, 0x096, disable, 24);
        m.AdvanceHardwareTo(30);
        Assert.Equal(0u, m.GetPaulaChannelSnapshot(0).CurrentAddress);
        Write(m, 0x096, (ushort)(0x8000 | disable), 32);
        m.AdvanceHardwareTo(480);
        Write(m, 0x096, disable, 481);
        m.AdvanceHardwareTo(484);
        Assert.Equal(0x1000u, m.GetPaulaChannelSnapshot(0).CurrentAddress);
        Assert.NotEqual(0, m.Intreq & 0x80);
        Assert.Equal(long.MaxValue, m.GetPaulaChannelSnapshot(0).DmaInputCycle);
    }

    [Theory]
    [InlineData(0x8203, 0x0002, true)]
    [InlineData(0x8202, 0x0002, false)]
    [InlineData(0x8203, 0x0200, false)]
    [InlineData(0x8203, 0x8002, true)]
    public void OcsPendingAudioRequestUsesSharedDmaEnable(
        ushort enable, ushort disable, bool grantExpected)
    {
        const int channel = 1;
        const int outputSlot = 32;
        const int lineCycles = LightweightClock.CpuCyclesPerLine;
        using var m = new LightweightA500Machine();
        Configure(m, channel, length: 4, period: 269);
        m.WriteChipWordDma(0x1000, 0x1122);
        m.WriteChipWordDma(0x1002, 0x3344);
        Write(m, 0x096, enable, 0);
        Write(m, 0x096, disable, lineCycles + 134);

        var outputCycle = 2 * lineCycles + outputSlot;
        m.AdvanceHardwareTo(outputCycle);
        var state = m.GetPaulaChannelSnapshot(channel);
        Assert.Equal(grantExpected, m.IsHigherPriorityOutputOwned(outputCycle));
        Assert.Equal(grantExpected ? 0x1002u : 0x1000u, state.PendingAddress);
        Assert.Equal(grantExpected ? (ushort)0x3344 : (ushort)0x1122, state.PendingData);
        Assert.Equal((ushort)0x1122, state.OutputLatch);
    }

    [Theory]
    [InlineData(0x8203, false)]
    [InlineData(0x8203, true)]
    [InlineData(0x8202, false)]
    public void OcsPendingStartupDiscardUsesSharedDmaEnable(ushort enables, bool irqPending)
    {
        const int channel = 1;
        const ushort irq = 0x0100;
        const int outputCycle = 32;
        using var m = new LightweightA500Machine();
        Configure(m, channel);
        m.WriteChipWordDma(0, 0x6122);
        Write(m, 0x096, enables, 0);
        Write(m, 0x096, 2, 12);
        if (irqPending) Write(m, 0x09C, 0x8000 | irq, 16);

        m.AdvanceHardwareTo(outputCycle);
        var grantExpected = (enables & 1) != 0;
        Assert.Equal(grantExpected, m.IsHigherPriorityOutputOwned(outputCycle));
        m.AdvanceHardwareTo(outputCycle + 2);
        var state = m.GetPaulaChannelSnapshot(channel);
        Assert.Equal(grantExpected ? 0x1000u : 0u, state.CurrentAddress);
        Assert.Equal(grantExpected ? (ushort)0x6122 : (ushort)0, state.HoldingLatch);
        Assert.Equal(grantExpected || irqPending ? irq : 0, m.Intreq & irq);
        Assert.False(state.HasOutputWord);
        Assert.False(state.HoldingLatchWritten);
    }

    [Theory]
    [InlineData(0x0002, true)]
    [InlineData(0x0002, false)]
    [InlineData(0x0200, false)]
    public void OcsFirstSampleArrivingAfterDmaOffUsesTheManualIrqGate(
        ushort disable, bool clearIrq)
    {
        const int channel = 1;
        const ushort irq = 0x0100;
        const int outputCycle = LightweightClock.CpuCyclesPerLine + 32;
        using var m = new LightweightA500Machine();
        Configure(m, channel, length: 4, period: 50_000);
        m.WriteChipWordDma(0, 0x6122);
        m.WriteChipWordDma(0x1000, 0x1122);
        Write(m, 0x096, 0x8203, 0);
        Write(m, 0x096, disable, 160);
        if (clearIrq) Write(m, 0x09C, irq, 162);

        m.AdvanceHardwareTo(outputCycle);
        var grantExpected = disable == 2;
        Assert.Equal(grantExpected, m.IsHigherPriorityOutputOwned(outputCycle));
        m.AdvanceHardwareTo(outputCycle + 2);
        var state = m.GetPaulaChannelSnapshot(channel);
        var manualPlayback = grantExpected && clearIrq;
        Assert.Equal(grantExpected ? 0x1002u : 0x1000u, state.CurrentAddress);
        Assert.Equal(grantExpected ? (ushort)0x1122 : (ushort)0x6122, state.HoldingLatch);
        Assert.Equal(irq, m.Intreq & irq);
        Assert.Equal(manualPlayback, state.ManualPlayback);
        Assert.Equal(manualPlayback ? (sbyte)0x11 : (sbyte)0, state.CurrentSample);
        Assert.False(state.HoldingLatchWritten);
    }

    [Fact]
    public void BriefTogglePreservesHighLowAndPrefetchedWord()
    {
        using var m = new LightweightA500Machine();
        Configure(m, period: 200);
        m.WriteChipWordDma(0x1000, 0x1122);
        m.WriteChipWordDma(0x1002, 0x3344);
        Write(m, 0x096, 0x8201, 0);
        Write(m, 0x096, 1, 600);
        Write(m, 0x096, 0x8001, 602);
        Assert.Equal(884, m.GetPaulaChannelSnapshot(0).NextSampleCycle);
        m.AdvanceHardwareTo(884);
        Assert.Equal((sbyte)0x22, m.GetPaulaChannelSnapshot(0).CurrentSample);
        m.AdvanceHardwareTo(1284);
        Assert.Equal((sbyte)0x33, m.GetPaulaChannelSnapshot(0).CurrentSample);
        Assert.Equal((ushort)0x3344, m.GetPaulaChannelSnapshot(0).OutputLatch);
    }

    [Fact]
    public void LateEnableWaitsForNextLineAndPendingRequestCrossesField()
    {
        using var m = new LightweightA500Machine();
        Configure(m);
        Write(m, 0x096, 0x8201, LightweightClock.PalLongFieldCycles - 2);
        m.AdvanceHardwareTo(LightweightClock.PalLongFieldCycles);
        Assert.Equal(LightweightClock.PalLongFieldCycles + 26,
            m.GetPaulaChannelSnapshot(0).DmaInputCycle);
        m.AdvanceHardwareTo(LightweightClock.PalLongFieldCycles + 30);
        Assert.Equal(0x1000u, m.GetPaulaChannelSnapshot(0).CurrentAddress);
        Assert.Equal(1, m.CompletedFrames);
    }

    [Fact]
    public void CpuChipAccessWaitsForAudioAndInterruptAppearsAfterLoadDelay()
    {
        using var m = new LightweightA500Machine();
        Configure(m);
        Write(m, 0x09A, 0xC080, 0);
        Write(m, 0x096, 0x8201, 0);
        long cpuCycle = 28;
        _ = m.ReadWord(0x2000, ref cpuCycle, Copper68k.M68kBusAccessKind.CpuDataRead);
        Assert.Equal(32, m.Cycle);
        m.AdvanceHardwareTo(37);
        Assert.Equal(0, m.InterruptPinLevel);
        m.AdvanceHardwareTo(38);
        Assert.Equal(4, m.InterruptPinLevel);
    }

    [Fact]
    public void ZeroLengthAndChipPointerWrapUseHardwareWidths()
    {
        using var m = new LightweightA500Machine();
        Configure(m, length: 0);
        Write(m, 0x0A0, 7, 0);
        Write(m, 0x0A2, 0xFFFE, 0);
        Write(m, 0x096, 0x8201, 0);
        m.AdvanceHardwareTo(LightweightClock.CpuCyclesPerLine + 28);
        Assert.Equal(0u, m.GetPaulaChannelSnapshot(0).CurrentAddress);
        Assert.Equal(65535, m.GetPaulaChannelSnapshot(0).RemainingWords);
    }

    private static void Configure(LightweightA500Machine m, int channel = 0,
        ushort length = 3, ushort period = 200)
    {
        var b = 0x0A0 + channel * 16;
        Write(m, (ushort)(b + 2), 0x1000, 0);
        Write(m, (ushort)(b + 4), length, 0);
        Write(m, (ushort)(b + 6), period, 0);
    }

    [Fact]
    public void CpuLongwordRetainsBothWordPhasesWithAllFourChannelsEnabled()
    {
        using var m = new LightweightA500Machine();
        for (var channel = 0; channel < 4; channel++) Configure(m, channel);
        m.WriteChipWordDma(0x2000, 0x1234);
        m.WriteChipWordDma(0x2002, 0x5678);
        Write(m, 0x096, 0x820F, 0);
        long cpuCycle = 28;
        var value = m.ReadLong(0x2000, ref cpuCycle, Copper68k.M68kBusAccessKind.CpuDataRead);
        Assert.Equal(0x12345678u, value);
        Assert.Equal(36, cpuCycle);
        m.AdvanceHardwareTo(42);
        for (var channel = 0; channel < 4; channel++)
            Assert.Equal(0x1000u, m.GetPaulaChannelSnapshot(channel).CurrentAddress);
    }

    [Fact]
    public void CpuDataWriteOverwritesQueuedDmaHoldingLatchOnly()
    {
        using var m = new LightweightA500Machine();
        Configure(m, period: 200);
        m.WriteChipWordDma(0x1000, 0x1122);
        m.WriteChipWordDma(0x1002, 0x3344);
        Write(m, 0x096, 0x8201, 0);
        m.AdvanceHardwareTo(938);
        Assert.Equal((ushort)0x3344, m.GetPaulaChannelSnapshot(0).HoldingLatch);
        Write(m, 0x0AA, 0x5566, 940);
        Assert.Equal((ushort)0x1122, m.GetPaulaChannelSnapshot(0).OutputLatch);
        m.AdvanceHardwareTo(1284);
        Assert.Equal((ushort)0x5566, m.GetPaulaChannelSnapshot(0).OutputLatch);
        Assert.Equal((sbyte)0x55, m.GetPaulaChannelSnapshot(0).CurrentSample);
    }

    [Fact]
    public void QueuedDataSurvivesFieldBoundaryWithoutRestartingPeriod()
    {
        using var m = new LightweightA500Machine();
        Configure(m, period: 200);
        m.WriteChipWordDma(0x1000, 0x1122);
        m.WriteChipWordDma(0x1002, 0x3344);
        var start = LightweightClock.PalLongFieldCycles - 2 * 454;
        Write(m, 0x096, 0x8201, start);
        m.AdvanceHardwareTo(start + 896);
        Assert.Equal((sbyte)0x22, m.GetPaulaChannelSnapshot(0).CurrentSample);
        m.AdvanceHardwareTo(LightweightClock.PalLongFieldCycles);
        Assert.Equal(start + 1284, m.GetPaulaChannelSnapshot(0).NextSampleCycle);
        m.AdvanceHardwareTo(start + 1284);
        Assert.Equal((sbyte)0x33, m.GetPaulaChannelSnapshot(0).CurrentSample);
    }

    [Fact]
    public void ResetCancelsAcceptedDmaAndDelayedInterrupt()
    {
        using var m = new LightweightA500Machine();
        Configure(m, length: 1);
        Write(m, 0x096, 0x8201, 0);
        m.AdvanceHardwareTo(936);
        Assert.True(m.GetPaulaChannelSnapshot(0).DelayedInterruptPending);
        m.Reset();
        var reset = m.GetPaulaChannelSnapshot(0);
        Assert.False(reset.DmaEnabled);
        Assert.False(reset.DelayedInterruptPending);
        Assert.Equal(long.MaxValue, reset.DmaLoadCycle);
        Assert.Equal(long.MaxValue, m.PaulaNextCycle);
        m.AdvanceHardwareTo(1000);
        Assert.Equal(0, m.Intreq & 0x0780);
    }

    [Fact]
    public void DelayedReloadIrqIsConsumedAtHighByteBoundaryAfterClear()
    {
        using var m = new LightweightA500Machine();
        Configure(m, length: 1, period: 200);
        Write(m, 0x096, 0x8201, 0);
        m.AdvanceHardwareTo(936);
        Write(m, 0x09C, 0x0080, 940);
        m.AdvanceHardwareTo(1282);
        Assert.Equal(0, m.Intreq & 0x80);
        Assert.True(m.GetPaulaChannelSnapshot(0).DelayedInterruptPending);
        m.AdvanceHardwareTo(1284);
        Assert.NotEqual(0, m.Intreq & 0x80);
        Assert.False(m.GetPaulaChannelSnapshot(0).DelayedInterruptPending);
    }

    private static void Write(LightweightA500Machine m, ushort offset, ushort value, long cycle)
    {
        m.AdvanceHardwareTo(cycle);
        m.WriteCustomRegisterFromCopper(offset, value, cycle);
    }

    [Fact]
    public void AudioInterruptWakesStoppedCpuThroughLevelFourAutovector()
    {
        using var m = new LightweightA500Machine();
        m.WriteChipWordDma(0x1000, 0x4E72); // STOP #$2000
        m.WriteChipWordDma(0x1002, 0x2000);
        m.WriteChipWordDma(0x0070, 0);
        m.WriteChipWordDma(0x0072, 0x1100);
        m.WriteChipWordDma(0x1100, 0x4E71);
        m.WriteChipWordDma(0x1102, 0x60FC);
        m.Reset();
        Configure(m);
        Write(m, 0x09A, 0xC080, 0);
        Write(m, 0x096, 0x8201, 0);
        m.ExecuteFrame();
        Assert.False(m.Cpu.Stopped);
        Assert.Equal(4, (m.Cpu.StatusRegister >> 8) & 7);
        Assert.InRange(m.Cpu.ProgramCounter, 0x1100u, 0x1104u);
        Assert.True(m.GetPaulaChannelSnapshot(0).DmaEnabled);
    }
}
