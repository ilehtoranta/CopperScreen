using Copper68k;
using Xunit;

namespace CopperMod.Amiga.Lightweight.Tests;

public sealed class LightweightVideoTests
{
    private const int Width = 454;
    private const int Height = 313;

    [Fact]
    public void HostReceivesUncroppedReusablePalField()
    {
        using var machine = new LightweightA500Machine();

        Assert.Equal(Width * Height, machine.Framebuffer.Length);
        Assert.Empty(machine.AudioSamples.ToArray()); // No completed field yet.
    }

    [Fact]
    public void FixedBlankingRemainsBlackWhileColorZeroFillsVisibleBorder()
    {
        using var machine = CreateStoppedMachine();
        long cycle = machine.Cycle;
        Write(machine, LightweightA500Machine.CustomBase + 0x180, 0x0F00, ref cycle);

        machine.ExecuteFrame();
        var frame = machine.Framebuffer.Span;

        Assert.Equal(Black, Pixel(frame, 97, 30));
        Assert.Equal(Red, Pixel(frame, 98, 30));
        Assert.Equal(Black, Pixel(frame, 100, 25));
        Assert.Equal(Red, Pixel(frame, 100, 26));
        Assert.Equal(Red, Pixel(frame, 100, 310));
        Assert.Equal(Red, Pixel(frame, 100, 311));
        Assert.Equal(Black, Pixel(frame, 100, 312));
    }

    [Theory]
    [InlineData(454)]
    [InlineData(908)]
    public void OcsRightOverscanKeepsShiftingAcrossTheAgnusLineBoundary(int width)
    {
        using var machine = CreateStoppedMachine(width);
        const uint custom = LightweightA500Machine.CustomBase;
        var cycle = machine.Cycle;
        Write(machine, custom + 0x180, 0x000F, ref cycle);
        Write(machine, custom + 0x182, 0x0F00, ref cycle);
        Write(machine, custom + LightweightRegisters.Diwstrt, 0x2C81, ref cycle);
        Write(machine, custom + LightweightRegisters.Diwstop, 0x2CD1, ref cycle);
        Write(machine, custom + LightweightRegisters.Bplcon0, 0x1200, ref cycle);
        cycle = 44L * LightweightClock.CpuCyclesPerLine + 220L * LightweightClock.CpuCyclesPerColorClock;
        machine.AdvanceHardwareTo(cycle);
        machine.WriteCustomRegisterFromCopper(LightweightRegisters.BpldatFirst, 0xFFFF, cycle);
        machine.ExecuteFrame();

        var scale = width / Width;
        var frame = machine.Framebuffer.Span;
        var next = frame.Slice(45 * width, width);
        Assert.All(frame.Slice(45 * width - 2 * scale, 4 * scale).ToArray(), pixel => Assert.Equal(Red, pixel));
        Assert.All(next.Slice(14 * scale, scale).ToArray(), pixel => Assert.Equal(Blue, pixel));
        Assert.All(next.Slice(15 * scale, 83 * scale).ToArray(), pixel => Assert.Equal(Black, pixel));
        Assert.All(next.Slice(98 * scale, scale).ToArray(), pixel => Assert.Equal(Blue, pixel));
    }

    [Fact]
    public void LowResDmaWordLoadsAfterItsLatchPixelAndShiftsSixteenPixels()
    {
        using var machine = CreateStoppedMachine();
        ConfigureOnePlane(machine, diwStart: 0x2C81, firstWord: 0x8001);

        machine.ExecuteFrame();
        var frame = machine.Framebuffer.Span;

        Assert.Equal(Black, Pixel(frame, 128, 44));
        Assert.Equal(Red, Pixel(frame, 129, 44));
        Assert.Equal(Black, Pixel(frame, 130, 44));
        Assert.Equal(Black, Pixel(frame, 143, 44));
        Assert.Equal(Red, Pixel(frame, 144, 44));
        Assert.Equal(Black, Pixel(frame, 145, 44));
    }

    [Fact]
    public void OcsVerticalWindowRemainsOpenAfterCopperMovesItsStartToALaterLine()
    {
        using var machine = CreateStoppedMachine();
        ConfigureOnePlane(machine, diwStart: 0x2C81, firstWord: 0x8000);
        var cycle = machine.Cycle;
        Write(machine, 0x2004, 0x8000, ref cycle);
        machine.Cpu.Cycles = cycle;

        var moveCycle = 45L * LightweightClock.CpuCyclesPerLine +
            32L * LightweightClock.CpuCyclesPerColorClock;
        machine.AdvanceHardwareTo(moveCycle);
        machine.WriteCustomRegisterFromCopper(LightweightRegisters.Diwstrt, 0x3081, moveCycle);
        machine.ExecuteFrame();

        var frame = machine.Framebuffer.Span;
        Assert.Equal(Black, Pixel(frame, 129, 43));
        Assert.Equal(Red, Pixel(frame, 129, 44));
        Assert.Equal(Red, Pixel(frame, 129, 45));
    }

    [Fact]
    public void DisablingOcsBitplanesLetsTheLoadedWordFinishShifting()
    {
        using var machine = CreateStoppedMachine();
        ConfigureOnePlane(machine, diwStart: 0x2C81, firstWord: 0x8001);
        var disableCycle = 44L * LightweightClock.CpuCyclesPerLine +
            67L * LightweightClock.CpuCyclesPerColorClock;
        machine.AdvanceHardwareTo(disableCycle);
        machine.WriteCustomRegisterFromCopper(LightweightRegisters.Bplcon0, 0, disableCycle);

        machine.ExecuteFrame();
        var frame = machine.Framebuffer.Span;

        Assert.Equal(Red, Pixel(frame, 129, 44));
        Assert.Equal(Black, Pixel(frame, 143, 44));
        Assert.Equal(Red, Pixel(frame, 144, 44));
        Assert.Equal(Black, Pixel(frame, 145, 44));
    }

    [Fact]
    public void DiwClipsAlreadyShiftingBitplaneDataWithoutMovingIt()
    {
        using var machine = CreateStoppedMachine();
        ConfigureOnePlane(machine, diwStart: 0x2C90, firstWord: 0xFFFF, colorZero: 0x000F);

        machine.ExecuteFrame();
        var frame = machine.Framebuffer.Span;

        Assert.Equal(Blue, Pixel(frame, 143, 44));
        Assert.Equal(Red, Pixel(frame, 144, 44));
    }

    [Theory]
    [InlineData(100, false)]
    [InlineData(225, true)]
    public void OcsHorizontalWindowCarriesAcrossRastersUntilItsStopMatches(
        int stopWriteClock, bool stopAlreadyPassed)
    {
        using var machine = CreateStoppedMachine();
        const uint custom = LightweightA500Machine.CustomBase;
        long cycle = machine.Cycle;
        Write(machine, custom + 0x180, 0x000F, ref cycle);
        Write(machine, custom + 0x182, 0x0F00, ref cycle);
        Write(machine, custom + LightweightRegisters.Diwstrt, 0x2CA0, ref cycle);
        Write(machine, custom + LightweightRegisters.Diwstop, 0x2CC1, ref cycle);
        Write(machine, custom + LightweightRegisters.Bplcon0, 0x1000, ref cycle);

        WriteAt(44, 40, LightweightRegisters.Diwstop, 0x2CD1);
        WriteAt(44, 64, LightweightRegisters.BpldatFirst, 0xFFFF);
        WriteAt(44, 80, LightweightRegisters.BpldatFirst, 0xFFFF);
        WriteAt(45, 64, LightweightRegisters.BpldatFirst, 0xFFFF);
        WriteAt(45, stopWriteClock, LightweightRegisters.Diwstop, 0x2CC1);
        WriteAt(46, 64, LightweightRegisters.BpldatFirst, 0xFFFF);
        WriteAt(47, 64, LightweightRegisters.BpldatFirst, 0xFFFF);
        machine.ExecuteFrame();

        var frame = machine.Framebuffer.Span;
        Assert.Equal(Blue, Pixel(frame, 129, 44));
        Assert.Equal(Red, Pixel(frame, 161, 44));
        Assert.Equal(Red, Pixel(frame, 129, 45));
        Assert.Equal(stopAlreadyPassed ? Red : Blue, Pixel(frame, 129, 46));
        Assert.Equal(Blue, Pixel(frame, 129, 47));

        void WriteAt(int line, int clock, ushort register, ushort value)
        {
            long time = (long)line * LightweightClock.CpuCyclesPerLine +
                clock * LightweightClock.CpuCyclesPerColorClock;
            machine.AdvanceHardwareTo(time);
            Write(machine, custom + register, value, ref time);
        }
    }

    [Theory]
    [InlineData(0xC5, false)]
    [InlineData(0xC6, false)]
    [InlineData(0xC7, false)]
    [InlineData(0xC8, true)]
    public void OcsHorizontalWindowComparesBothTailCountsBeforeRollover(
        int stopLowByte, bool carries)
    {
        using var machine = CreateStoppedMachine();
        const uint custom = LightweightA500Machine.CustomBase;
        long cycle = machine.Cycle;
        Write(machine, custom + 0x180, 0x000F, ref cycle);
        Write(machine, custom + 0x182, 0x0F00, ref cycle);
        Write(machine, custom + LightweightRegisters.Diwstrt, 0x2CA0, ref cycle);
        Write(machine, custom + LightweightRegisters.Diwstop, (ushort)(0x2C00 | stopLowByte), ref cycle);
        Write(machine, custom + LightweightRegisters.Bplcon0, 0x1000, ref cycle);

        cycle = 44L * LightweightClock.CpuCyclesPerLine +
            64L * LightweightClock.CpuCyclesPerColorClock;
        machine.AdvanceHardwareTo(cycle);
        Write(machine, custom + LightweightRegisters.BpldatFirst, 0xFFFF, ref cycle);
        machine.ExecuteFrame();

        Assert.Equal(carries ? Red : Blue, Pixel(machine.Framebuffer.Span, 129, 44));
    }

    [Fact]
    public void CpuPaletteWriteChangesThePixelsOfItsPhysicalOutputCck()
    {
        using var machine = CreateStoppedMachine();
        long cycle = machine.Cycle;
        Write(machine, LightweightA500Machine.CustomBase + 0x180, 0x0F00, ref cycle);
        var writeCycle = (30L * LightweightClock.CpuCyclesPerLine) + (100L * 2);
        machine.AdvanceHardwareTo(writeCycle);
        cycle = writeCycle;

        Write(machine, LightweightA500Machine.CustomBase + 0x180, 0x00F0, ref cycle);
        machine.ExecuteFrame();
        var frame = machine.Framebuffer.Span;

        Assert.Equal(Red, Pixel(frame, 197, 30));
        Assert.Equal(Green, Pixel(frame, 198, 30));
        Assert.Equal(Green, Pixel(frame, 199, 30));
    }

    [Fact]
    public void ManualBpl1DatUsesTheSameFollowingInputAndReloadBoundary()
    {
        using var machine = CreateStoppedMachine();
        long cycle = machine.Cycle;
        Write(machine, LightweightA500Machine.CustomBase + 0x180, 0x0000, ref cycle);
        Write(machine, LightweightA500Machine.CustomBase + 0x182, 0x0F00, ref cycle);
        Write(machine, LightweightA500Machine.CustomBase + LightweightRegisters.Diwstrt, 0x2C81, ref cycle);
        Write(machine, LightweightA500Machine.CustomBase + LightweightRegisters.Diwstop, 0x2CC1, ref cycle);
        Write(machine, LightweightA500Machine.CustomBase + LightweightRegisters.Bplcon0, 0x1000, ref cycle);
        var dataCycle = (44L * LightweightClock.CpuCyclesPerLine) + (64L * 2);
        machine.AdvanceHardwareTo(dataCycle);
        cycle = dataCycle;

        Write(machine, LightweightA500Machine.CustomBase + LightweightRegisters.BpldatFirst, 0x8000, ref cycle);
        machine.ExecuteFrame();
        var frame = machine.Framebuffer.Span;

        Assert.Equal(Black, Pixel(frame, 128, 44));
        Assert.Equal(Red, Pixel(frame, 129, 44));
        Assert.Equal(Black, Pixel(frame, 130, 44));
    }

    [Fact]
    public void OcsExtraHalfBriteUsesTheTruncatedFourBitChannels()
    {
        using var machine = CreateStoppedMachine();
        const uint custom = LightweightA500Machine.CustomBase;
        long cycle = machine.Cycle;
        Write(machine, custom + 0x180, 0x0F93, ref cycle);
        Write(machine, custom + LightweightRegisters.Diwstrt, 0x2C81, ref cycle);
        Write(machine, custom + LightweightRegisters.Diwstop, 0x2CC1, ref cycle);
        Write(machine, custom + LightweightRegisters.Bplcon0, 0x6000, ref cycle);

        cycle = (44L * LightweightClock.CpuCyclesPerLine) + (62L * 2);
        machine.AdvanceHardwareTo(cycle);
        Write(machine, custom + LightweightRegisters.BpldatLast, 0xC000, ref cycle);
        Write(machine, custom + LightweightRegisters.BpldatFirst, 0, ref cycle);
        machine.ExecuteFrame();

        var frame = machine.Framebuffer.Span;
        Assert.Equal(unchecked((int)0xFF774411), Pixel(frame, 129, 44));
        Assert.Equal(unchecked((int)0xFFFF9933), Pixel(frame, 131, 44));
    }

    [Theory]
    [InlineData(454, 4, 5)]
    [InlineData(454, 5, 5)]
    [InlineData(908, 6, 5)]
    [InlineData(908, 7, 5)]
    [InlineData(454, 4, 6)]
    [InlineData(454, 7, 6)]
    public void OcsSinglePlayfieldInvalidPrioritySelectsColor16WhenPlaneFiveIsSet(
        int width, int priority, int planeCount)
    {
        using var machine = CreateStoppedMachine(width);
        ConfigurePriorityPlayfield(machine, [17, 1, 16, 31, 33, 49], priority, planeCount);

        machine.ExecuteFrame();

        AssertPriorityPixel(machine, 0, priority < 5 ? Blue : Green);
        AssertPriorityPixel(machine, 1, Red);
        AssertPriorityPixel(machine, 2, Green);
        AssertPriorityPixel(machine, 3, priority < 5 ? unchecked((int)0xFFFFFFFF) : Green);
        if (planeCount == 6)
        {
            AssertPriorityPixel(machine, 4, unchecked((int)0xFF770000));
            AssertPriorityPixel(machine, 5, priority < 5 ? unchecked((int)0xFF000077) : Green);
        }
    }

    [Fact]
    public void OcsSinglePlayfieldPriorityChangesAtTheLiveDeniseLatch()
    {
        using var machine = CreateStoppedMachine();
        ConfigurePriorityPlayfield(machine, Enumerable.Repeat(17, 16).ToArray(), priority: 4, planeCount: 5);
        var cycle = 44L * LightweightClock.CpuCyclesPerLine +
            68L * LightweightClock.CpuCyclesPerColorClock;
        machine.AdvanceHardwareTo(cycle);
        machine.WriteCustomRegisterFromCopper(LightweightRegisters.Bplcon2, 0x0038, cycle);
        machine.AdvanceHardwareTo(cycle + 8);
        machine.WriteCustomRegisterFromCopper(LightweightRegisters.Bplcon2, 0x0020, cycle + 8);

        machine.ExecuteFrame();

        AssertPriorityPixel(machine, 6, Blue);
        AssertPriorityPixel(machine, 7, Green);
        AssertPriorityPixel(machine, 14, Green);
        AssertPriorityPixel(machine, 15, Blue);
    }

    [Fact]
    public void OcsSinglePlayfieldInvalidPriorityDoesNotRemapSpriteColors()
    {
        using var machine = CreateStoppedMachine();
        ConfigurePriorityPlayfield(machine, [17, 17], priority: 7, planeCount: 5);
        const uint sprite = LightweightA500Machine.CustomBase + 0x140;
        long cycle = machine.Cycle;
        Write(machine, sprite, 0x2C40, ref cycle);
        Write(machine, sprite + 2, 0x2D00, ref cycle);
        Write(machine, sprite + 4, 0x8000, ref cycle);
        machine.Cpu.Cycles = cycle;

        machine.ExecuteFrame();

        AssertPriorityPixel(machine, 0, Blue);
        AssertPriorityPixel(machine, 1, Green);
    }

    [Fact]
    public void LaceSelectsAlternatingLongAndShortPalFields()
    {
        using var machine = CreateStoppedMachine();
        long cycle = machine.Cycle;
        Write(machine, LightweightA500Machine.CustomBase + LightweightRegisters.Bplcon0, 0x0004, ref cycle);

        machine.ExecuteFrame();
        var firstBoundary = machine.Cycle;
        Assert.False(machine.IsLongField);
        machine.ExecuteFrame();

        Assert.Equal(LightweightClock.PalShortFieldCycles, machine.Cycle - firstBoundary);
        Assert.True(machine.IsLongField);
        Assert.Equal(2, machine.CompletedFrames);
    }

    [Fact]
    public void UnsupportedDisplayModeIsReportedInsteadOfSilentlyAccepted()
    {
        using var machine = CreateStoppedMachine();
        long cycle = machine.Cycle;
        Write(machine, LightweightA500Machine.CustomBase + LightweightRegisters.Bplcon0, 0x9000, ref cycle);
        machine.AdvanceHardwareTo(cycle + 2);

        Assert.Equal("OCS hires output", machine.UnsupportedActiveFeature);

        cycle = machine.Cycle;
        Write(machine, LightweightA500Machine.CustomBase + LightweightRegisters.Bplcon0, 0x1000, ref cycle);
        machine.AdvanceHardwareTo(cycle + 2);

        Assert.Equal("OCS hires output", machine.UnsupportedActiveFeature);
    }

    private static LightweightA500Machine CreateStoppedMachine(int width = Width)
    {
        var machine = new LightweightA500Machine(new() { FramebufferWidth = width });
        long cycle = machine.Cycle;
        Write(machine, 0x1000, 0x4E72, ref cycle);
        Write(machine, 0x1002, 0x2700, ref cycle);
        machine.Reset();
        return machine;
    }

    private static void ConfigurePriorityPlayfield(LightweightA500Machine machine,
        int[] pixels, int priority, int planeCount)
    {
        const uint custom = LightweightA500Machine.CustomBase;
        long cycle = machine.Cycle;
        for (var plane = 0; plane < planeCount; plane++)
        {
            var pointer = (ushort)(0x2000 + 0x10 * plane);
            ushort data = 0;
            for (var pixel = 0; pixel < pixels.Length; pixel++)
                data |= (ushort)(((pixels[pixel] >> plane) & 1) << (15 - pixel));
            Write(machine, pointer, data, ref cycle);
            var register = custom + LightweightRegisters.BplPointerFirst + (uint)(4 * plane);
            Write(machine, register, 0, ref cycle);
            Write(machine, register + 2, pointer, ref cycle);
        }
        Write(machine, custom + 0x182, 0x0F00, ref cycle);
        Write(machine, custom + 0x1A0, 0x00F0, ref cycle);
        Write(machine, custom + 0x1A2, 0x000F, ref cycle);
        Write(machine, custom + 0x1BE, 0x0FFF, ref cycle);
        Write(machine, custom + LightweightRegisters.Diwstrt, 0x2C81, ref cycle);
        Write(machine, custom + LightweightRegisters.Diwstop, 0x2CC1, ref cycle);
        Write(machine, custom + LightweightRegisters.Ddfstrt, 0x0038, ref cycle);
        Write(machine, custom + LightweightRegisters.Ddfstop, 0x0040, ref cycle);
        Write(machine, custom + LightweightRegisters.Bplcon2, (ushort)(priority << 3), ref cycle);
        Write(machine, custom + LightweightRegisters.Bplcon0, (ushort)(planeCount << 12), ref cycle);
        Write(machine, custom + LightweightRegisters.DmaconWrite, 0x8300, ref cycle);
        machine.Cpu.Cycles = cycle;
    }

    private static void AssertPriorityPixel(LightweightA500Machine machine, int offset, int color)
    {
        var scale = machine.FramebufferWidth / Width;
        var index = 44 * machine.FramebufferWidth + (129 + offset) * scale;
        for (var subpixel = 0; subpixel < scale; subpixel++)
            Assert.Equal(color, machine.Framebuffer.Span[index + subpixel]);
    }

    private static void ConfigureOnePlane(
        LightweightA500Machine machine,
        ushort diwStart,
        ushort firstWord,
        ushort colorZero = 0)
    {
        const uint pointer = 0x2000;
        long cycle = machine.Cycle;
        Write(machine, pointer, firstWord, ref cycle);
        Write(machine, pointer + 2, 0, ref cycle);
        Write(machine, LightweightA500Machine.CustomBase + 0x180, colorZero, ref cycle);
        Write(machine, LightweightA500Machine.CustomBase + 0x182, 0x0F00, ref cycle);
        Write(machine, LightweightA500Machine.CustomBase + LightweightRegisters.BplPointerFirst, 0, ref cycle);
        Write(machine, LightweightA500Machine.CustomBase + LightweightRegisters.BplPointerFirst + 2, (ushort)pointer, ref cycle);
        Write(machine, LightweightA500Machine.CustomBase + LightweightRegisters.Diwstrt, diwStart, ref cycle);
        Write(machine, LightweightA500Machine.CustomBase + LightweightRegisters.Diwstop, 0x2CC1, ref cycle);
        Write(machine, LightweightA500Machine.CustomBase + LightweightRegisters.Ddfstrt, 0x0038, ref cycle);
        Write(machine, LightweightA500Machine.CustomBase + LightweightRegisters.Ddfstop, 0x0040, ref cycle);
        Write(machine, LightweightA500Machine.CustomBase + LightweightRegisters.Bplcon0, 0x1000, ref cycle);
        Write(machine, LightweightA500Machine.CustomBase + LightweightRegisters.DmaconWrite, 0x8300, ref cycle);
        machine.Cpu.Cycles = cycle;
    }

    private static int Pixel(ReadOnlySpan<int> frame, int x, int y)
        => frame[(y * Width) + x];

    private static void Write(
        LightweightA500Machine machine,
        uint address,
        ushort value,
        ref long cycle)
        => machine.WriteWord(address, value, ref cycle, M68kBusAccessKind.CpuDataWrite);

    private const int Black = unchecked((int)0xFF000000);
    private const int Red = unchecked((int)0xFFFF0000);
    private const int Green = unchecked((int)0xFF00FF00);
    private const int Blue = unchecked((int)0xFF0000FF);
}
