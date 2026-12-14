using Copper68k;
using Xunit;

namespace CopperMod.Amiga.Lightweight.Tests;

public sealed class LightweightSpriteDmaTests
{
    private const ushort DmaSetMasterAndSprites = 0x8220;

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    [InlineData(7)]
    public void CopperPositionWritesRestartDataDmaAfterNullControl(int channel)
    {
        using var machine = CreateStoppedMachine();
        const uint nullAddress = 0x2800, dataAddress = 0x3000;
        SetPointer(machine, channel, nullAddress, 0);
        WriteRegister(machine, LightweightRegisters.DmaconWrite, DmaSetMasterAndSprites, 0);
        machine.AdvanceHardwareTo(At(26, 100));
        Assert.Equal(nullAddress + 4, machine.GetLiveSpritePointer(channel));

        // Copper supplies POS/CTL separately. The pointer starts at pixel
        // data, not at another descriptor/header owned by the emulator.
        SeedWord(machine, dataAddress, 0x8000);
        SeedWord(machine, dataAddress + 2, 0x4000);
        SetPointer(machine, channel, dataAddress, machine.Cycle);
        var (pos, ctl) = EncodePosition(193, 50, 1);
        var register = (ushort)(LightweightRegisters.SpritePosFirst + channel * 8);
        WriteRegister(machine, register, pos, machine.Cycle);
        machine.AdvanceHardwareTo(machine.Cycle + 2);
        WriteRegister(machine, (ushort)(register + 2), ctl, machine.Cycle);
        machine.AdvanceHardwareTo(At(50, 0x34));

        Assert.Equal(pos, machine.GetSpriteDmaPos(channel));
        Assert.Equal(ctl, machine.GetSpriteDmaCtl(channel));
        Assert.Equal((ushort)0x8000, machine.GetSpriteDmaDataA(channel));
        Assert.Equal((ushort)0x4000, machine.GetSpriteDmaDataB(channel));
        Assert.Equal(dataAddress + 4, machine.GetLiveSpritePointer(channel));
    }

    [Theory]
    [InlineData(LightweightAgnusModel.Mos8371, 0x40)]
    [InlineData(LightweightAgnusModel.Mos8371, 0x20)]
    [InlineData(LightweightAgnusModel.Mos8372A, 0x40)]
    [InlineData(LightweightAgnusModel.Mos8372A, 0x20)]
    [InlineData(LightweightAgnusModel.Mos8372A, 0x60)]
    [InlineData(LightweightAgnusModel.Mos8375Pal2M, 0x60)]
    [InlineData(LightweightAgnusModel.Mos8374Alice, 0x40)]
    [InlineData(LightweightAgnusModel.Mos8374Alice, 0x20)]
    public void VerticalExtensionBitsAffectTheStartAndStopDmaComparisons(
        LightweightAgnusModel agnus, int extensions)
    {
        using var machine = CreateStoppedMachine(agnus);
        const uint address = 0x2800;
        var enhanced = agnus != LightweightAgnusModel.Mos8371;
        SeedWord(machine, address, 0x00C0);
        SeedWord(machine, address + 2, (ushort)(0x0206 | extensions));
        SeedWord(machine, address + 4, 0x8000);
        SeedWord(machine, address + 6, 0x4000);
        SeedWord(machine, address + 8, 0x8001);
        SeedWord(machine, address + 10, 0x4001);
        // If line 258 matches VSTOP, this pair becomes a new POS/CTL.
        // If EV9 moves VSTOP to line 770, it is still sprite data.
        SeedWord(machine, address + 12, 0xFE00);
        SeedWord(machine, address + 14, 0xFF00);
        SetPointer(machine, 0, address, 0);
        WriteRegister(machine, LightweightRegisters.DmaconWrite, DmaSetMasterAndSprites, 0);

        machine.AdvanceHardwareTo(At(256, 0x19));
        var startsOnVisibleLine = !enhanced || (extensions & 0x40) == 0;
        Assert.Equal(address + (startsOnVisibleLine ? 8u : 4u), machine.GetLiveSpritePointer(0));
        Assert.Equal(startsOnVisibleLine ? (ushort)0x8000 : (ushort)0, machine.GetSpriteDmaDataA(0));

        if (!startsOnVisibleLine)
        {
            return;
        }

        machine.AdvanceHardwareTo(At(258, 0x19));
        var stopsOnVisibleLine = !enhanced || (extensions & 0x20) == 0;
        Assert.Equal(stopsOnVisibleLine ? (ushort)0xFE00 : (ushort)0x00C0, machine.GetSpriteDmaPos(0));
        Assert.Equal(stopsOnVisibleLine ? (ushort)0x8001 : (ushort)0xFE00, machine.GetSpriteDmaDataA(0));
    }

    [Fact]
    public void PositionWriteBetweenControlWordsPreservesTheCtlFetch()
    {
        using var machine = CreateStoppedMachine();
        const uint address = 0x2800;
        var (pos, ctl) = EncodePosition(193, 50, 1);
        SeedWord(machine, address, pos);
        SeedWord(machine, address + 2, ctl);
        SetPointer(machine, 0, address, 0);
        WriteRegister(machine, LightweightRegisters.DmaconWrite, DmaSetMasterAndSprites, 0);
        machine.AdvanceHardwareTo(At(25, 0x16));
        WriteRegister(machine, LightweightRegisters.SpritePosFirst + 2, 0x7000, machine.Cycle);

        machine.AdvanceHardwareTo(At(25, 0x18));

        Assert.Equal(ctl, machine.GetSpriteDmaCtl(0));
        Assert.Equal((ushort)0, machine.GetSpriteDmaDataB(0));
        Assert.Equal(address + 4, machine.GetLiveSpritePointer(0));
    }

    [Fact]
    public void VerticalBlankPointerRewriteSurvivesUntilPalResetLine()
    {
        using var machine = CreateStoppedMachine();
        const uint oldAddress = 0x2800, nullAddress = 0x2C00;
        SeedWord(machine, oldAddress, 0xAAAA);
        SeedWord(machine, oldAddress + 2, 0xAAAA);
        SeedWord(machine, nullAddress, 0xFE00);
        SeedWord(machine, nullAddress + 2, 0xFF00);
        SetPointer(machine, 2, oldAddress, 0);
        WriteRegister(machine, LightweightRegisters.DmaconWrite, DmaSetMasterAndSprites, 0);

        // Native boot rewrites SPR2PTL while the old implementation already
        // has an illegal line-zero CTL request in flight.
        machine.AdvanceHardwareTo(At(0, 0x21));
        SetPointer(machine, 2, nullAddress, machine.Cycle);
        Assert.Equal(At(25, 0x15), machine.SpriteDmaNextCycle);
        machine.AdvanceHardwareTo(At(25, 0x15) - 1);
        Assert.Equal(nullAddress, machine.GetLiveSpritePointer(2));
        Assert.Equal(long.MinValue, machine.SpriteDmaLastOutputCycle);

        machine.AdvanceHardwareTo(At(25, 0x1D));
        Assert.Equal(nullAddress, machine.SpriteDmaPendingAddress);
        machine.AdvanceHardwareTo(At(25, 0x22));
        Assert.Equal(nullAddress + 4, machine.GetLiveSpritePointer(2));
        Assert.Equal((ushort)0xFE00, machine.GetSpriteDmaPos(2));
        Assert.Equal((ushort)0xFF00, machine.GetSpriteDmaCtl(2));
    }

    [Theory]
    [InlineData(false, 312)]
    [InlineData(true, 313)]
    public void FieldWrapDefersFreshControlUntilPalResetLine(bool longField, int lines)
    {
        using var machine = CreateStoppedMachine();
        WriteRegister(machine, LightweightRegisters.Vposw, longField ? (ushort)0x8000 : (ushort)0, 0);
        const uint address = 0x2800;
        // Active sprite whose stop is beyond either field boundary.
        var (pos, ctl) = EncodePosition(129, 300, 40);
        SeedWord(machine, address, pos);
        SeedWord(machine, address + 2, ctl);
        SetPointer(machine, 0, address, 0);
        WriteRegister(machine, LightweightRegisters.DmaconWrite, DmaSetMasterAndSprites, 0);
        machine.AdvanceHardwareTo(At(lines, 0));
        var priorOutput = machine.SpriteDmaLastOutputCycle;
        SetPointer(machine, 0, address, machine.Cycle);
        Assert.Equal(At(lines + 25, 0x15), machine.SpriteDmaNextCycle);
        machine.AdvanceHardwareTo(At(lines + 25, 0x15) - 1);
        Assert.Equal(address, machine.GetLiveSpritePointer(0));
        Assert.Equal(priorOutput, machine.SpriteDmaLastOutputCycle);
        machine.AdvanceHardwareTo(At(lines + 25, 0x18));
        Assert.Equal(address + 4, machine.GetLiveSpritePointer(0));
        Assert.Equal(pos, machine.GetSpriteDmaPos(0));
        Assert.Equal(ctl, machine.GetSpriteDmaCtl(0));
    }

    [Fact]
    public void EnableDuringBlankWaitsForResetLineAndAcceptedOutputSurvivesDisable()
    {
        using var machine = CreateStoppedMachine();
        const uint address = 0x3000;
        SeedWord(machine, address, 0xFE00);
        SeedWord(machine, address + 2, 0xFF00);
        SetPointer(machine, 0, address, 0);
        machine.AdvanceHardwareTo(At(24, 100));
        WriteRegister(machine, LightweightRegisters.DmaconWrite, DmaSetMasterAndSprites, machine.Cycle);
        machine.AdvanceHardwareTo(At(25, 0x15) - 1);
        Assert.Equal(long.MinValue, machine.SpriteDmaLastInputCycle);
        machine.AdvanceHardwareTo(At(25, 0x15));
        Assert.Equal(address, machine.SpriteDmaPendingAddress);
        WriteRegister(machine, LightweightRegisters.DmaconWrite, 0x0020, machine.Cycle);
        machine.AdvanceHardwareTo(At(25, 0x16));
        Assert.Equal(address + 2, machine.GetLiveSpritePointer(0));
        Assert.Equal((ushort)0xFE00, machine.GetSpriteDmaPos(0));
        machine.AdvanceHardwareTo(At(26, 0x34));
        Assert.Equal(At(25, 0x16), machine.SpriteDmaLastOutputCycle);
    }

    [Theory]
    [InlineData(-1, true, true)]
    [InlineData(0, false, false)]
    [InlineData(1, false, true)]
    public void EnableNearPosInputUsesTheAllocationPhaseForTheFollowingCtl(int offset, bool fetchPos, bool fetchCtl)
    {
        using var machine = CreateStoppedMachine();
        const uint address = 0x3000;
        SeedWord(machine, address, 0xFE00);
        SeedWord(machine, address + 2, 0xFF00);
        var enableCycle = At(25, 0x15) + offset;
        machine.AdvanceHardwareTo(enableCycle);
        SetPointer(machine, 0, address, enableCycle);
        WriteRegister(machine, LightweightRegisters.DmaconWrite, DmaSetMasterAndSprites, enableCycle);
        machine.AdvanceHardwareTo(At(25, 0x1A));
        var pointerAfterReload = address + (fetchPos ? 2u : 0u) + (fetchCtl ? 2u : 0u);
        Assert.Equal(pointerAfterReload, machine.GetLiveSpritePointer(0));
        Assert.Equal(fetchPos ? (ushort)0xFE00 : (ushort)0, machine.GetSpriteDmaPos(0));
        Assert.Equal(fetchCtl ? (fetchPos ? (ushort)0xFF00 : (ushort)0xFE00) : (ushort)0, machine.GetSpriteDmaCtl(0));
        machine.AdvanceHardwareTo(At(26, 0x34));
        Assert.Equal(pointerAfterReload, machine.GetLiveSpritePointer(0));
    }

    [Theory]
    [InlineData(0x0200, 0x8020, 29, true, true)]
    [InlineData(0x0200, 0x8020, 31, false, true)]
    [InlineData(0x0200, 0x8020, 33, false, false)]
    [InlineData(0x0020, 0x8200, 31, false, true)]
    public void OcsEnableOverlapLeavesTheSelectedSpriteSlotUnallocated(
        ushort firstGate, ushort enable, int horizontal, bool fetchPos, bool fetchCtl)
    {
        using var machine = CreateStoppedMachine();
        const uint address = 0x3000;
        const int channel = 3;
        SeedWord(machine, address, 0x4860);
        SeedWord(machine, address + 2, 0x4D00);
        SetPointer(machine, channel, address, 0);
        WriteRegister(machine, LightweightRegisters.DmaconWrite, (ushort)(0x8000 | firstGate), 0);

        var enableCycle = At(25, horizontal);
        machine.AdvanceHardwareTo(enableCycle);
        WriteRegister(machine, LightweightRegisters.DmaconWrite, enable, enableCycle);
        machine.AdvanceHardwareTo(At(25, 36));

        Assert.Equal(address + (fetchPos ? 2u : 0u) + (fetchCtl ? 2u : 0u),
            machine.GetLiveSpritePointer(channel));
        Assert.Equal(fetchPos ? (ushort)0x4860 : (ushort)0, machine.GetSpriteDmaPos(channel));
        Assert.Equal(fetchCtl ? (fetchPos ? (ushort)0x4D00 : (ushort)0x4860) : (ushort)0,
            machine.GetSpriteDmaCtl(channel));
    }

    [Theory]
    [InlineData(0x0000, 0x000000)]
    [InlineData(0x0040, 0x000040)]
    [InlineData(0xFFE0, 0x07FFE0)]
    public void OcsEnableOverlapWritesAreaBlitterModuloToTheSelectedSpritePointer(
        ushort modulo, uint spriteFetchAddress)
    {
        using var machine = CreateStoppedMachine();
        ushort[] copper = [0x1871, 0xFFFE, 0x0058, 0x4010, 0x0096, 0x0020,
            0x191D, 0xFFFE, 0x0096, 0x8020, 0xFFFF, 0xFFFE];
        for (var word = 0; word < copper.Length; word++)
            SeedWord(machine, 0x30200u + (uint)(word * 2), copper[word]);
        SetPointer(machine, 3, 0x30000, 0);
        SeedWord(machine, 0x30000, 0x4860);
        SeedWord(machine, spriteFetchAddress, 0x1234);
        for (var address = 0x40000u; address < 0x43000; address += 2)
            SeedWord(machine, address, 0xBBBB);
        WriteRegister(machine, LightweightRegisters.Copcon, 2, 0);
        WriteRegister(machine, LightweightRegisters.Bltcon0, 0x09F0, 0);
        WriteRegister(machine, LightweightRegisters.Bltafwm, 0xFFFF, 0);
        WriteRegister(machine, LightweightRegisters.Bltalwm, 0xFFFF, 0);
        WriteRegister(machine, LightweightRegisters.Bltapth, 4, 0);
        WriteRegister(machine, LightweightRegisters.Bltdpth, 3, 0);
        WriteRegister(machine, LightweightRegisters.Bltdpth + 2, 0x4000, 0);
        WriteRegister(machine, LightweightRegisters.Bltdmod, modulo, 0);
        WriteRegister(machine, LightweightRegisters.Cop1lch, 3, 0);
        WriteRegister(machine, LightweightRegisters.Cop1lcl, 0x0200, 0);
        WriteRegister(machine, LightweightRegisters.DmaconWrite, 0x86C0, 0);
        WriteRegister(machine, LightweightRegisters.Copjmp1, 0, 0);

        machine.AdvanceHardwareTo(At(25, 34) - 1);
        var destination = machine.GetBlitterPointer(LightweightRegisters.Bltdpth);
        SeedWord(machine, destination, 0x3456);
        machine.AdvanceHardwareTo(At(25, 34));
        Assert.Equal((ushort)0xBBBB, machine.ReadChipWordDma(destination));

        machine.AdvanceHardwareTo(At(25, 36));
        Assert.Equal((ushort)0, machine.GetSpriteDmaPos(3));
        Assert.Equal((ushort)0x1234, machine.GetSpriteDmaCtl(3));
        Assert.Equal(spriteFetchAddress + 2, machine.GetLiveSpritePointer(3));
    }

    [Theory]
    [InlineData(0x1911, 0x191F, 0x0FCA, 0x8000, 0x034046, 0x6222)]
    [InlineData(0x1911, 0x191F, 0x0FCA, 0x8020, 0x034046, 0x5111)]
    [InlineData(0x18C3, 0x191D, 0x0BCA, 0x8000, 0x03405C, 0x0008)]
    [InlineData(0x18C3, 0x191D, 0x0BCA, 0x8020, 0x03405C, 0x0000)]
    public void OcsSpriteEnableOverlapSuppressesTheLineBlitterRamTransfer(
        ushort blitterStart, ushort spriteEnable, ushort bltcon0, ushort dmacon,
        uint destination, ushort expected)
    {
        using var machine = CreateStoppedMachine();
        const uint copperList = 0x30200;
        ushort[] copper = [LightweightRegisters.DmaconWrite, 0x0020,
            blitterStart, 0xFFFE, LightweightRegisters.Bltsize, 0x0802,
            spriteEnable, 0xFFFE, LightweightRegisters.DmaconWrite, dmacon,
            LightweightRegisters.DmaconWrite, 0x0020, 0xFFFF, 0xFFFE];
        for (var word = 0; word < copper.Length; word++)
            SeedWord(machine, copperList + (uint)(word * 2), copper[word]);

        SeedWord(machine, 0x34044, 0x1111);
        SeedWord(machine, 0x34046, 0x2222);
        SeedWord(machine, 0x35000, 0xFFFF);
        WriteRegister(machine, LightweightRegisters.Copcon, 2, 0);
        WriteRegister(machine, LightweightRegisters.Bltcon0, bltcon0, 0);
        WriteRegister(machine, LightweightRegisters.Bltcon1, 0x0011, 0);
        WriteRegister(machine, LightweightRegisters.Bltafwm, 0xFFFF, 0);
        WriteRegister(machine, LightweightRegisters.Bltalwm, 0xFFFF, 0);
        WriteRegister(machine, LightweightRegisters.Bltcpth, 3, 0);
        WriteRegister(machine, LightweightRegisters.Bltcpth + 2, 0x4000, 0);
        WriteRegister(machine, LightweightRegisters.Bltbpth, 3, 0);
        WriteRegister(machine, LightweightRegisters.Bltbpth + 2, 0x5000, 0);
        WriteRegister(machine, LightweightRegisters.Bltdpth, 3, 0);
        WriteRegister(machine, LightweightRegisters.Bltdpth + 2, 0x4000, 0);
        WriteRegister(machine, LightweightRegisters.Bltcmod, 2, 0);
        WriteRegister(machine, LightweightRegisters.Bltdmod, 2, 0);
        WriteRegister(machine, LightweightRegisters.Bltbdat, 0xFFFF, 0);
        WriteRegister(machine, LightweightRegisters.Bltadat, 0x8000, 0);

        // Run the list once at line 100, as in the boot fixture. Its second
        // run draws at the programmed raster and starts with the advanced pointers.
        var start = At(100, 35);
        machine.AdvanceHardwareTo(start);
        WriteRegister(machine, LightweightRegisters.Cop1lch, (ushort)(copperList >> 16), start);
        WriteRegister(machine, LightweightRegisters.Cop1lcl, (ushort)(copperList & 0xFFFF), start);
        WriteRegister(machine, LightweightRegisters.DmaconWrite, 0x86C0, start);
        WriteRegister(machine, LightweightRegisters.Copjmp1, 0, start);

        machine.AdvanceHardwareTo(At(312 + 82, 0));

        Assert.False(machine.BlitterBusy);
        Assert.Equal(expected, machine.ReadChipWordDma(destination));
    }

    [Fact]
    public void BlankEndDeadlineFollowsMixedFieldLengthsAndReset()
    {
        using var machine = CreateStoppedMachine();
        WriteRegister(machine, LightweightRegisters.DmaconWrite, DmaSetMasterAndSprites, 0);
        long start = 0;
        foreach (var lines in new[] { 312, 313, 312 })
        {
            Assert.Equal(start + At(25, 0x15), machine.SpriteDmaNextCycle);
            WriteRegister(machine, LightweightRegisters.Vposw, lines == 313 ? (ushort)0x8000 : (ushort)0, start);
            start += At(lines, 0);
            machine.AdvanceHardwareTo(start);
        }
        Assert.Equal(start + At(25, 0x15), machine.SpriteDmaNextCycle);
        machine.Reset();
        WriteRegister(machine, LightweightRegisters.DmaconWrite, DmaSetMasterAndSprites, 0);
        Assert.Equal(At(25, 0x15), machine.SpriteDmaNextCycle);
    }

    [Theory]
    [InlineData(5, 100, 25)]
    [InlineData(25, 0, 25)]
    [InlineData(26, 100, 337)]
    public void PeripheralResetKeepsTheLiveFieldOrigin(int line, int horizontal, int firstLine)
    {
        using var machine = CreateStoppedMachine();
        WriteRegister(machine, LightweightRegisters.Vposw, 0, 0);
        var fieldStart = At(312, 0);
        var resetCycle = fieldStart + At(line, horizontal);
        machine.AdvanceHardwareTo(resetCycle);
        machine.ResetExternalDevices(resetCycle);
        Assert.Equal(resetCycle, machine.Cycle);
        const uint address = 0x3000;
        SeedWord(machine, address, 0xFE00);
        SeedWord(machine, address + 2, 0xFF00);
        SetPointer(machine, 0, address, resetCycle);
        WriteRegister(machine, LightweightRegisters.DmaconWrite, DmaSetMasterAndSprites, resetCycle);
        var firstInput = fieldStart + At(firstLine, 0x15);
        if (firstLine < 312) Assert.Equal(firstInput, machine.SpriteDmaNextCycle);
        machine.AdvanceHardwareTo(firstInput - 1);
        Assert.Equal(address, machine.GetLiveSpritePointer(0));
        machine.AdvanceHardwareTo(firstInput + 2);
        Assert.Equal(address + 2, machine.GetLiveSpritePointer(0));
    }

    [Fact]
    public void AllEightChannelsUseTheirTwoFixedPhysicalSlots()
    {
        using var machine = CreateStoppedMachine();
        for (var channel = 0; channel < 8; channel++)
        {
            var address = 0x2000u + (uint)(channel * 0x20);
            var (pos, ctl) = EncodePosition(129 + channel, 35, height: 1);
            SeedWord(machine, address, pos);
            SeedWord(machine, address + 2, ctl);
            SetPointer(machine, channel, address, cycle: 0);
        }
        WriteRegister(machine, LightweightRegisters.DmaconWrite,
            DmaSetMasterAndSprites, cycle: 0);

        for (var channel = 0; channel < 8; channel++)
        {
            var address = 0x2000u + (uint)(channel * 0x20);
            for (var word = 0; word < 2; word++)
            {
                var horizontal = 0x16 + (channel * 4) + (word * 2);
                machine.AdvanceHardwareTo(At(line: 25, horizontal));

                Assert.Equal(At(25, horizontal - 1), machine.SpriteDmaLastInputCycle);
                Assert.Equal(At(25, horizontal), machine.SpriteDmaLastOutputCycle);
                Assert.Equal(channel, machine.SpriteDmaLastChannel);
                Assert.Equal(word, machine.SpriteDmaLastWord);
                Assert.Equal(address + (uint)(word * 2), machine.SpriteDmaLastAddress);
            }

            Assert.Equal(address + 4, machine.GetLiveSpritePointer(channel));
            Assert.Equal(machine.GetLiveSpritePointer(channel),
                machine.GetSpritePointer(channel));
        }
    }

    [Fact]
    public void MasterAndSprenAreBothRequiredAndLateEnableDoesNotReplay()
    {
        using var machine = CreateStoppedMachine();
        const uint address = 0x2400;
        var (pos, ctl) = EncodePosition(129, 35, height: 1);
        SeedWord(machine, address, pos);
        SeedWord(machine, address + 2, ctl);
        SetPointer(machine, channel: 0, address, cycle: 0);
        WriteRegister(machine, LightweightRegisters.DmaconWrite, 0x8020, cycle: 0);

        machine.AdvanceHardwareTo(At(25, 100));
        Assert.Equal(long.MinValue, machine.SpriteDmaLastOutputCycle);

        var enableCycle = At(25, 100);
        WriteRegister(machine, LightweightRegisters.DmaconWrite, 0x8200, enableCycle);
        machine.AdvanceHardwareTo(At(26, 0x15) - 1);
        Assert.Equal(long.MinValue, machine.SpriteDmaLastInputCycle);

        machine.AdvanceHardwareTo(At(36, 0x34));
        Assert.Equal(long.MinValue, machine.SpriteDmaLastInputCycle);
        Assert.Equal(address, machine.GetLiveSpritePointer(0));
    }

    [Fact]
    public void AcceptedAddressSurvivesPointerWriteAndLaterInputUsesNewPointer()
    {
        using var machine = CreateStoppedMachine();
        const uint firstAddress = 0x2800;
        const uint replacementAddress = 0x2C00;
        var (pos, ctl) = EncodePosition(129, 35, height: 1);
        SeedWord(machine, firstAddress, pos);
        SeedWord(machine, replacementAddress, ctl);
        SetPointer(machine, channel: 0, firstAddress, cycle: 0);
        WriteRegister(machine, LightweightRegisters.DmaconWrite,
            DmaSetMasterAndSprites, cycle: 0);

        machine.AdvanceHardwareTo(At(25, 0x15));
        Assert.Equal(firstAddress, machine.SpriteDmaPendingAddress);
        Assert.Equal(At(25, 0x16), machine.SpriteDmaPendingOutputCycle);

        machine.AdvanceHardwareTo(At(25, 0x15) + 1);
        SetPointer(machine, channel: 0, replacementAddress, machine.Cycle);
        machine.AdvanceHardwareTo(At(25, 0x16));
        Assert.Equal(firstAddress, machine.SpriteDmaLastAddress);
        Assert.Equal(firstAddress + 2, machine.GetLiveSpritePointer(0));

        machine.AdvanceHardwareTo(At(25, 0x16) + 1);
        SetPointer(machine, channel: 0, replacementAddress, machine.Cycle);
        machine.AdvanceHardwareTo(At(25, 0x18));
        Assert.Equal(replacementAddress, machine.SpriteDmaLastAddress);
        Assert.Equal(replacementAddress + 2, machine.GetLiveSpritePointer(0));
        Assert.Equal(pos, machine.GetSpriteDmaPos(0));
        Assert.Equal(ctl, machine.GetSpriteDmaCtl(0));
    }

    [Fact]
    public void ControlDataAndTerminatorAdvanceOnePhysicalWordAtATime()
    {
        using var machine = CreateStoppedMachine();
        const uint address = 0x3000;
        var (pos, ctl) = EncodePosition(129, y: 27, height: 2);
        SeedWord(machine, address, pos);
        SeedWord(machine, address + 2, ctl);
        SeedWord(machine, address + 4, 0xA001);
        SeedWord(machine, address + 6, 0xB001);
        SeedWord(machine, address + 8, 0xA002);
        SeedWord(machine, address + 10, 0xB002);
        SeedWord(machine, address + 12, 0);
        SeedWord(machine, address + 14, 0);
        SetPointer(machine, channel: 0, address, cycle: 0);
        WriteRegister(machine, LightweightRegisters.DmaconWrite,
            DmaSetMasterAndSprites, cycle: 0);

        machine.AdvanceHardwareTo(At(25, 0x18));
        Assert.False(machine.IsSpriteDmaActive(0));
        Assert.Equal(address + 4, machine.GetLiveSpritePointer(0));

        machine.AdvanceHardwareTo(At(26, 0x34));
        Assert.Equal(At(25, 0x34), machine.SpriteDmaLastOutputCycle);
        Assert.Equal(address + 4, machine.GetLiveSpritePointer(0));

        machine.AdvanceHardwareTo(At(27, 0x18));
        Assert.True(machine.IsSpriteDmaActive(0));
        Assert.Equal((ushort)0xA001, machine.GetSpriteDmaDataA(0));
        Assert.Equal((ushort)0xB001, machine.GetSpriteDmaDataB(0));
        Assert.Equal(address + 8, machine.GetLiveSpritePointer(0));

        machine.AdvanceHardwareTo(At(28, 0x18));
        Assert.Equal((ushort)0xA002, machine.GetSpriteDmaDataA(0));
        Assert.Equal((ushort)0xB002, machine.GetSpriteDmaDataB(0));
        Assert.Equal(address + 12, machine.GetLiveSpritePointer(0));

        machine.AdvanceHardwareTo(At(29, 0x18));
        Assert.False(machine.IsSpriteDmaActive(0));
        Assert.Equal(address + 16, machine.GetLiveSpritePointer(0));
    }

    [Fact]
    public void EqualVerticalComparatorsFetchAnotherControlPairWithoutPixelData()
    {
        using var machine = CreateStoppedMachine();
        const uint address = 0x3000;
        SeedWord(machine, address, 0x2900);
        SeedWord(machine, address + 2, 0x2900);
        SetPointer(machine, 0, address, 0);
        WriteRegister(machine, LightweightRegisters.DmaconWrite, DmaSetMasterAndSprites, 0);

        machine.AdvanceHardwareTo(At(40, 0x34));
        Assert.Equal(address + 4, machine.GetLiveSpritePointer(0));

        machine.AdvanceHardwareTo(At(41, 0x34));
        Assert.Equal(address + 8, machine.GetLiveSpritePointer(0));
        Assert.Equal((ushort)0, machine.GetSpriteDmaPos(0));
        Assert.Equal((ushort)0, machine.GetSpriteDmaCtl(0));
        Assert.Equal((ushort)0, machine.GetSpriteDmaDataA(0));
    }

    [Theory]
    [InlineData(72, 0, 72, true)]
    [InlineData(72, 77, 80, true)]
    [InlineData(69, 77, 69, false)]
    public void DirectControlsUseVerticalEqualityAndKeepTheMatchedDataState(
        int start, int stop, int newStart, bool starts)
    {
        using var machine = CreateStoppedMachine();
        const uint nullAddress = 0x2800, dataAddress = 0x3000;
        SetPointer(machine, 0, nullAddress, 0);
        WriteRegister(machine, LightweightRegisters.DmaconWrite, DmaSetMasterAndSprites, 0);
        for (var word = 0; word < 10; word++)
            SeedWord(machine, dataAddress + (uint)(word * 2), (ushort)(0x8000 + word));

        machine.AdvanceHardwareTo(At(70, 0x08));
        WriteRegister(machine, LightweightRegisters.SpritePosFirst, (ushort)((start << 8) | 0x60), machine.Cycle);
        WriteRegister(machine, LightweightRegisters.SpritePosFirst + 2, (ushort)(stop << 8), machine.Cycle);
        SetPointer(machine, 0, dataAddress, machine.Cycle);
        machine.AdvanceHardwareTo(At(71, 0x34));
        Assert.Equal(dataAddress, machine.GetLiveSpritePointer(0));

        machine.AdvanceHardwareTo(At(74, 0x34));
        Assert.Equal(dataAddress + (starts ? 12u : 0u), machine.GetLiveSpritePointer(0));
        Assert.Equal(starts ? (ushort)0x8004 : (ushort)0, machine.GetSpriteDmaDataA(0));

        machine.AdvanceHardwareTo(At(75, 0x08));
        WriteRegister(machine, LightweightRegisters.SpritePosFirst,
            (ushort)((newStart << 8) | 0x60), machine.Cycle);
        WriteRegister(machine, LightweightRegisters.SpritePosFirst + 2, 0x4D00, machine.Cycle);
        machine.AdvanceHardwareTo(At(76, 0x34));
        Assert.Equal(dataAddress + (starts ? 20u : 0u), machine.GetLiveSpritePointer(0));

        machine.AdvanceHardwareTo(At(77, 0x34));
        Assert.Equal(dataAddress + (starts ? 24u : 4u), machine.GetLiveSpritePointer(0));
        Assert.Equal(starts ? (ushort)0 : (ushort)0x8000, machine.GetSpriteDmaPos(0));
        Assert.Equal(starts ? (ushort)0 : (ushort)0x8001, machine.GetSpriteDmaCtl(0));
    }

    [Fact]
    public void VerticalMatchesContinueWhileSpriteDmaIsDisabled()
    {
        using var machine = CreateStoppedMachine();
        const uint nullAddress = 0x2800, dataAddress = 0x3000;
        SetPointer(machine, 0, nullAddress, 0);
        WriteRegister(machine, LightweightRegisters.DmaconWrite, DmaSetMasterAndSprites, 0);
        SeedWord(machine, dataAddress, 0x8000);
        SeedWord(machine, dataAddress + 2, 0x4000);
        SeedWord(machine, dataAddress + 4, 0x2000);
        SeedWord(machine, dataAddress + 6, 0x1000);

        machine.AdvanceHardwareTo(At(70, 0x08));
        WriteRegister(machine, LightweightRegisters.SpritePosFirst, 0x4860, machine.Cycle);
        WriteRegister(machine, LightweightRegisters.SpritePosFirst + 2, 0x4D00, machine.Cycle);
        SetPointer(machine, 0, dataAddress, machine.Cycle);
        machine.AdvanceHardwareTo(At(71, 0x08));
        WriteRegister(machine, LightweightRegisters.DmaconWrite, 0x0020, machine.Cycle);

        machine.AdvanceHardwareTo(At(74, 0x08));
        Assert.Equal(dataAddress, machine.GetLiveSpritePointer(0));
        WriteRegister(machine, LightweightRegisters.DmaconWrite, 0x8020, machine.Cycle);
        machine.AdvanceHardwareTo(At(74, 0x34));
        Assert.Equal(dataAddress + 4, machine.GetLiveSpritePointer(0));
        Assert.Equal((ushort)0x8000, machine.GetSpriteDmaDataA(0));

        machine.AdvanceHardwareTo(At(76, 0x08));
        Assert.Equal(dataAddress + 8, machine.GetLiveSpritePointer(0));
        WriteRegister(machine, LightweightRegisters.DmaconWrite, 0x0020, machine.Cycle);
        machine.AdvanceHardwareTo(At(78, 0x08));
        WriteRegister(machine, LightweightRegisters.DmaconWrite, 0x8020, machine.Cycle);
        machine.AdvanceHardwareTo(At(79, 0x34));
        Assert.Equal(dataAddress + 8, machine.GetLiveSpritePointer(0));
        Assert.Equal((ushort)0x4860, machine.GetSpriteDmaPos(0));
        Assert.Equal((ushort)0x4D00, machine.GetSpriteDmaCtl(0));
    }

    [Theory]
    [InlineData(0x18, 0)]
    [InlineData(0x1C, 1)]
    [InlineData(0x20, 2)]
    [InlineData(0x30, 6)]
    [InlineData(0x38, 8)]
    public void SpriteControlFetchesStopAtOcsDdfStart(
        int ddfStart,
        int fullyAvailableChannels)
    {
        using var machine = CreateStoppedMachine();
        for (var channel = 0; channel < 8; channel++)
        {
            var address = 0x3800u + (uint)(channel * 0x20);
            var (pos, ctl) = EncodePosition(129 + channel, 45, height: 1);
            SeedWord(machine, address, pos);
            SeedWord(machine, address + 2, ctl);
            SetPointer(machine, channel, address, cycle: 0);
        }

        WriteRegister(machine, LightweightRegisters.Bplcon0, 0x6000, cycle: 0);
        WriteRegister(machine, LightweightRegisters.Ddfstrt, (ushort)ddfStart, cycle: 0);
        WriteRegister(machine, LightweightRegisters.Diwstrt, 0x0000, cycle: 0);
        WriteRegister(machine, LightweightRegisters.Diwstop, 0x0100, cycle: 0);
        WriteRegister(machine, LightweightRegisters.DmaconWrite, 0x8320, cycle: 0);
        machine.AdvanceHardwareTo(At(25, 0x34));

        for (var channel = 0; channel < 8; channel++)
        {
            var initial = 0x3800u + (uint)(channel * 0x20);
            var expectedAdvance = channel < fullyAvailableChannels
                ? 4u
                : channel == fullyAvailableChannels ? 2u : 0u;
            Assert.Equal(initial + expectedAdvance,
                machine.GetLiveSpritePointer(channel));
        }
    }

    [Theory]
    [InlineData(0x30, true)]
    [InlineData(0x38, false)]
    public void OcsDdfStartCanFreeCtlSlotBeforeFirstBitplaneGrant(int ddfStart, bool canceled)
    {
        using var machine = CreateStoppedMachine();
        const uint address = 0x62000;
        const int sprite = 6;
        SeedWord(machine, address, 0x2858);
        SeedWord(machine, address + 2, 0x2C00);
        SetPointer(machine, sprite, address, cycle: 0);
        WriteRegister(machine, LightweightRegisters.Diwstrt, 0x1050, cycle: 0);
        WriteRegister(machine, LightweightRegisters.Diwstop, 0x40CC, cycle: 0);
        WriteRegister(machine, LightweightRegisters.Ddfstrt, (ushort)ddfStart, cycle: 0);
        WriteRegister(machine, LightweightRegisters.Ddfstop, 0x00D8, cycle: 0);
        WriteRegister(machine, LightweightRegisters.Bplcon0, 0x4200, cycle: 0);
        WriteRegister(machine, LightweightRegisters.DmaconWrite, 0x8320, cycle: 0);

        machine.AdvanceHardwareTo(At(25, 47));
        Assert.Equal(address + 2, machine.GetLiveSpritePointer(sprite));
        Assert.Equal((ushort)0x2858, machine.GetSpriteDmaPos(sprite));
        Assert.Equal(canceled, machine.CanBlitterAdvanceControl(At(25, 47)));

        machine.AdvanceHardwareTo(At(25, 48));
        Assert.Equal(canceled ? address + 2 : address + 4, machine.GetLiveSpritePointer(sprite));
        Assert.Equal(canceled ? (ushort)0 : (ushort)0x2C00, machine.GetSpriteDmaCtl(sprite));
        Assert.NotEqual(At(25, 48), machine.BitplaneLastOutputCycle);

        machine.AdvanceHardwareTo(At(25, ddfStart + 2));
        Assert.Equal(At(25, ddfStart + 2), machine.BitplaneLastOutputCycle);
    }

    [Fact]
    public void PendingSpriteOutputBlocksCpuCopperAndBlitterAtThatSlot()
    {
        using var machine = CreateStoppedMachine();
        const uint address = 0x4400;
        var (pos, ctl) = EncodePosition(129, 35, height: 1);
        SeedWord(machine, address, pos);
        SeedWord(machine, address + 2, ctl);
        SetPointer(machine, channel: 0, address, cycle: 0);
        WriteRegister(machine, LightweightRegisters.DmaconWrite,
            DmaSetMasterAndSprites, cycle: 0);
        machine.AdvanceHardwareTo(At(25, 0x15));

        var outputCycle = At(25, 0x16);
        Assert.False(machine.CanCopperOwnOutputSlot(outputCycle));
        Assert.False(machine.CanBlitterAdvanceControl(At(25, 0x15)));

        long cpuCycle = outputCycle;
        _ = machine.ReadWord(
            0x1000,
            ref cpuCycle,
            M68kBusAccessKind.CpuDataRead);

        Assert.Equal(At(25, 0x18), cpuCycle);
        Assert.Equal(At(25, 0x18), machine.SpriteDmaLastOutputCycle);
        Assert.Equal(address + 2, machine.SpriteDmaLastAddress);
    }

    private static LightweightA500Machine CreateStoppedMachine(
        LightweightAgnusModel agnus = LightweightAgnusModel.Mos8371)
    {
        var alice = agnus == LightweightAgnusModel.Mos8374Alice;
        var machine = new LightweightA500Machine(new()
        {
            AgnusModel = agnus,
            DeniseModel = alice ? LightweightDeniseModel.Lisa4203 : LightweightDeniseModel.Mos8362,
            CpuModel = alice ? M68kCpuModel.M68EC020 : M68kCpuModel.M68000,
            ChipRamBytes = alice ? 2 * 1024 * 1024 : agnus == LightweightAgnusModel.Mos8375Pal2M ? 1024 * 1024 : 512 * 1024,
            SlowRamBytes = agnus is LightweightAgnusModel.Mos8371 or LightweightAgnusModel.Mos8372A ? 512 * 1024 : 0,
        });
        machine.WriteChipWordDma(0x1000, 0x4E72);
        machine.WriteChipWordDma(0x1002, 0x2700);
        machine.Reset();
        return machine;
    }

    private static void SetPointer(
        LightweightA500Machine machine,
        int channel,
        uint address,
        long cycle)
    {
        var high = (ushort)(LightweightRegisters.SpritePointerFirst + (channel * 4));
        WriteRegister(machine, high, (ushort)(address >> 16), cycle);
        WriteRegister(machine, (ushort)(high + 2), (ushort)address, cycle);
    }

    private static void SeedWord(
        LightweightA500Machine machine,
        uint address,
        ushort value)
        => machine.WriteChipWordDma(address, value);

    private static void WriteRegister(
        LightweightA500Machine machine,
        ushort offset,
        ushort value,
        long cycle)
        => machine.WriteCustomRegisterFromCopper(offset, value, cycle);

    private static long At(int line, int horizontal)
        => ((long)line * LightweightClock.CpuCyclesPerLine) +
            ((long)horizontal * LightweightClock.CpuCyclesPerColorClock);

    private static (ushort Pos, ushort Ctl) EncodePosition(
        int x,
        int y,
        int height)
    {
        var horizontal = x - 1;
        var stop = y + height;
        var pos = (ushort)(((y & 0xFF) << 8) | ((horizontal >> 1) & 0xFF));
        var ctl = (ushort)(((stop & 0xFF) << 8) |
            (horizontal & 1) |
            ((stop & 0x100) != 0 ? 0x0002 : 0) |
            ((y & 0x100) != 0 ? 0x0004 : 0));
        return (pos, ctl);
    }
}
