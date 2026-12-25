using Copper68k;
using CopperDisk;
using Xunit;

namespace CopperMod.Amiga.Lightweight.Tests;

public sealed class LightweightStateTests
{
    private static byte[] Capture(LightweightA500Machine m)
    {
        using var buffer = new MemoryStream();
        m.SaveState(buffer, [7, 9]);
        return buffer.ToArray();
    }

    private static LightweightA500Machine Resume(LightweightA500Machine m, byte[] snapshot)
    {
        using var input = new MemoryStream(snapshot);
        var candidate = m.CreateStateCandidate(input, out var extra);
        Assert.Equal(new byte[] { 7, 9 }, extra);
        return candidate;
    }

    private static void Compare(LightweightA500Machine m, LightweightA500Machine loaded)
    {
        Assert.Equal(m.Cycle, loaded.Cycle);
        Assert.Equal(m.CompletedFrames, loaded.CompletedFrames);
        Assert.Equal(m.Cpu.ProgramCounter, loaded.Cpu.ProgramCounter);
        Assert.Equal(m.Cpu.StatusRegister, loaded.Cpu.StatusRegister);
        Assert.Equal(m.DriveState, loaded.DriveState);
        Assert.True(m.ChipRam.Span.SequenceEqual(loaded.ChipRam.Span));
        Assert.True(m.Framebuffer.Span.SequenceEqual(loaded.Framebuffer.Span));
        Assert.True(m.AudioSamples.Span.SequenceEqual(loaded.AudioSamples.Span));
        Assert.Equal(Capture(m), Capture(loaded));
    }

    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 2)]
    public void RunAheadRebuildsFromLiveInputWithoutChangingTheOwner(bool ntsc, int fields)
    {
        var config = new LightweightA500Configuration
        {
            AgnusModel = LightweightAgnusModel.Mos8372A, NtscFloppy = ntsc,
            FramebufferWidth = 908, FramebufferHeight = ntsc ? 263 : 313, FastRamBytes = 512 * 1024
        };
        using var machine = new LightweightA500Machine(config);
        var rom = new byte[262144];
        // Vectors and a loop changing COLOR00 using JOY0DAT and a counter.
        Convert.FromHexString("0007000000FC0100").CopyTo(rom, 0);
        Convert.FromHexString("323900DFF00AB14133C100DFF180524060EE").CopyTo(rom, 0x100);
        machine.LoadKickstart(rom);
        machine.MountAdf(new byte[901120]);
        machine.SetDriveWriteProtected(0, true);
        machine.ExecuteFrame();
        using var preview = new LightweightA500Machine.RunAheadPreview(machine);
        for (int i = 0; i < 3; i++)
        {
            var previous = preview.Render(fields).ToArray();
            machine.SubmitInput(new(0, 0, 0, 23, 18, 0));
            machine.SetKeyState(17, i % 2 == 0);
            var state = Capture(machine);
            var pixels = preview.Render(fields).ToArray();
            Assert.Equal(state, Capture(machine));
            Assert.False(pixels.AsSpan().SequenceEqual(previous));
            Assert.False(pixels.AsSpan().SequenceEqual(machine.Framebuffer.Span));
            for (int step = 0; step < fields; step++) machine.ExecuteFrame();
            Assert.True(pixels.AsSpan().SequenceEqual(machine.Framebuffer.Span));
        }
        machine.SetDriveWriteProtected(0, false);
        Assert.True(preview.Render(fields).IsEmpty);
        Assert.False(machine.IsDriveDirty(0));
    }

    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 2)]
    public void RunAheadMatchesFreshPreviewsAndReseedsAfterSkippedFields(bool ntsc, int fields)
    {
        using var machine = new LightweightA500Machine(new()
        {
            AgnusModel = LightweightAgnusModel.Mos8372A, NtscFloppy = ntsc,
            FramebufferWidth = 908, FramebufferHeight = ntsc ? 263 : 313
        });
        var rom = new byte[262144];
        Convert.FromHexString("0007000000FC0100").CopyTo(rom, 0);
        Convert.FromHexString("33C000DFF180524060F6").CopyTo(rom, 0x100);
        machine.LoadKickstart(rom);
        using var preview = new LightweightA500Machine.RunAheadPreview(machine);
        using var reference = new LightweightA500Machine.RunAheadPreview(machine);
        for (int i = 0; i < 12; i++)
        {
            machine.ExecuteFrame();
            if (i == 7) continue;
            var expected = reference.Render(fields);
            Assert.False(expected.IsEmpty);
            Assert.True(expected.SequenceEqual(preview.Render(fields, uninterrupted: i > 0)));
        }
    }

    [Fact]
    public void RunAheadRejectsUnsupportedHardware()
    {
        using var machine = new LightweightA500Machine(new() { RtcEnabled = true });
        Assert.Throws<NotSupportedException>(() => new LightweightA500Machine.RunAheadPreview(machine));
    }

    [Fact]
    public void ManagedDf0ReplaysCommittedTracksAcrossRestartsWithoutAcceptingOtherBases()
    {
        var seed = new byte[901120];
        var levelTwo = (byte[])seed.Clone();
        var levelThree = (byte[])seed.Clone();
        levelTwo[10101] = 2;
        levelThree[10101] = 3;
        levelThree[^1] = 9;
        using var buffer = new MemoryStream();
        using (var first = new LightweightA500Machine())
        {
            first.MountAdf(levelTwo);
            first.SaveState(buffer, managedDf0Base: seed);
            Assert.False(first.IsDriveDirty(0));
            Assert.True(first.ExportAdf(0).AsSpan().SequenceEqual(levelTwo));
        }
        using var fresh = new LightweightA500Machine();
        fresh.MountAdf(levelThree);
        buffer.Position = 0;
        Assert.Throws<InvalidDataException>(() => fresh.CreateStateCandidate(buffer));
        buffer.Position = 0;
        using var restored = fresh.CreateStateCandidate(buffer, out _, seed);
        Assert.True(restored.ExportAdf(0).AsSpan().SequenceEqual(levelTwo));
        Assert.False(restored.IsDriveDirty(0));
        Assert.True(fresh.ExportAdf(0).AsSpan().SequenceEqual(levelThree));
        using var again = new MemoryStream();
        restored.SaveState(again, managedDf0Base: seed);
        Assert.Equal(buffer.ToArray(), again.ToArray());
    }

    [Theory]
    [InlineData(M68kCpuModel.M68000)]
    [InlineData(M68kCpuModel.M68010)]
    [InlineData(M68kCpuModel.M68EC020)]
    [InlineData(M68kCpuModel.M68020)]
    [InlineData(M68kCpuModel.M68030)]
    [InlineData(M68kCpuModel.M68040)]
    [InlineData(M68kCpuModel.M68060)]
    [InlineData(M68kCpuModel.M68040, M68kExecutionMode.Jit)]
    public void FreshMachineReplaysCpuAndOutputsExactly(M68kCpuModel cpu,
        M68kExecutionMode mode = M68kExecutionMode.Interpreter)
    {
        var config = new LightweightA500Configuration
        {
            CpuModel = cpu, CpuExecutionMode = mode, FastRamBytes = 512 * 1024
        };
        using var m = new LightweightA500Machine(config);
        m.SetKeyState(17, true);
        m.SubmitInput(new(1, 2, 4, 17, -8, 0));
        m.ExecuteFrame();
        using (var debugger = m.OpenDebugger()) debugger.Run(LightweightDebugCommand.StepInto);
        var image = Capture(m);
        using var fresh = new LightweightA500Machine(config);
        using var loaded = Resume(fresh, image);
        Compare(m, loaded);
        for (var i = 0; i < 3; i++)
        {
            var input = new LightweightInputState(0, (byte)(1 << i), 0, (short)i, 1, 0);
            m.SubmitInput(input);
            loaded.SubmitInput(input);
            m.ExecuteFrame();
            loaded.ExecuteFrame();
            Compare(m, loaded);
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData(LightweightCd32Region.Pal)]
    [InlineData(LightweightCd32Region.Ntsc)]
    public void EcsAndCd32PreserveFittedDevices(LightweightCd32Region? region)
    {
        var config = region is { } r ? LightweightA500Configuration.CreateCd32(r) :
            LightweightA500Configuration.CreateA600();
        using var m = new LightweightA500Machine(config);
        if (region.HasValue)
        {
            m.SetCd32PadButtons(1, (LightweightCd32Buttons)0x65);
            m.LoadCd32Nvram(Enumerable.Range(0, m.Cd32Nvram.Length).Select(i => (byte)i).ToArray());
        }
        m.ExecuteFrame();
        var image = Capture(m);
        using var loaded = Resume(m, image);
        Compare(m, loaded);
        m.ExecuteFrame();
        loaded.ExecuteFrame();
        Compare(m, loaded);
    }

    [Fact]
    public void RejectsCorruptionTruncationConfigurationAndMediaChangesWithoutChangingTheLiveMachine()
    {
        using var m = new LightweightA500Machine();
        var disk = new byte[901120];
        m.MountAdf(disk);
        m.ExecuteFrame();
        var saved = Capture(m);
        var corrupt = saved.ToArray();
        corrupt[corrupt.Length / 2] ^= 0x80;
        Assert.Throws<InvalidDataException>(() => Resume(m, corrupt));
        Assert.Throws<InvalidDataException>(() => Resume(m, saved[..^3]));
        using var different = new LightweightA500Machine(LightweightA500Configuration.CreateA600());
        Assert.Throws<InvalidDataException>(() => Resume(different, saved));
        Assert.Equal(saved, Capture(m));
        disk[100] = 45;
        m.MountAdf(disk);
        var live = Capture(m);
        Assert.Throws<InvalidDataException>(() => Resume(m, saved));
        Assert.Equal(live, Capture(m));
        m.ExecuteFrame();
        Assert.Equal(2, m.CompletedFrames);
    }

    [Fact]
    public void ForkDuringDiskDmaRestoresMagneticPositionAndPartialTrackWithoutTouchingLaterProgress()
    {
        var disk = new byte[901120];
        using var m = new LightweightA500Machine();
        m.MountAdf(disk);
        m.SetDriveWriteProtected(0, false);
        var cycle = m.Cycle;
        m.WriteByte(0xBFD100, 0x77, ref cycle, M68kBusAccessKind.CpuDataWrite);
        m.WriteByte(0xBFD300, 0xFF, ref cycle, M68kBusAccessKind.CpuDataWrite);
        m.AdvanceHardwareTo(m.Cycle + LightweightFloppyDrive.MotorSpinUpCycles);
        var before = Capture(m);
        var expected = disk.ToArray();
        for (var i = 0; i < 11 * 512; i++) expected[i] = (byte)(i * 13 + 37);
        var track = AmigaDosTrackEncoder.EncodeTrack(AmigaDiskLoader.FromAdfBytes(expected), 0, 0);
        const uint address = 0x4000;
        for (var i = 0; i < track.Length; i += 2)
            m.WriteChipWordDma(address + (uint)i, (ushort)((track[i] << 8) | track[i + 1]));
        m.WriteChipWordDma(address + (uint)track.Length, 0xAAAA);
        void Custom(ushort offset, ushort value) => m.WriteCustomRegisterFromCopper(offset, value, m.Cycle);
        Custom(0x09E, 0x8100);
        Custom(0x096, 0x8210);
        Custom(0x022, (ushort)address);
        Custom(0x024, (ushort)(0xC000 | (track.Length / 2 + 1)));
        Custom(0x024, (ushort)(0xC000 | (track.Length / 2 + 1)));
        var end = m.Cycle + (track.Length * 8 + 16) * 14 + 1000;
        m.AdvanceHardwareTo(m.Cycle + 23112);
        Assert.True(m.DiskDmaActive);
        Assert.True(m.IsDriveDirty(0));
        var active = Capture(m);
        m.AdvanceHardwareTo(end);
        Assert.Equal(expected, m.ExportAdf());
        var after = Capture(m);
        using var fresh = new LightweightA500Machine();
        fresh.MountAdf(disk);
        using var loaded = Resume(fresh, active);
        Assert.True(loaded.DiskDmaActive);
        loaded.AdvanceHardwareTo(end);
        Compare(m, loaded);
        Assert.Equal(expected, loaded.ExportAdf());
        using var earlier = Resume(m, before);
        Assert.Equal(disk, earlier.ExportAdf());
        using var later = Resume(earlier, after);
        Assert.Equal(expected, later.ExportAdf());
        Assert.Equal(disk, earlier.ExportAdf());
        Assert.Equal(0, disk[0]);
    }
}
