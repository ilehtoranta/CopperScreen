using Copper68k;
using Xunit;

namespace CopperMod.Amiga.Lightweight.Tests;

public sealed class LightweightFloppyDriveTests
{
    [Fact]
    public void MountOwnsStandardAdfAndRejectsOtherGeometryWithoutLosingMedia()
    {
        var drive = new LightweightFloppyDrive();
        var image = new byte[LightweightFloppyDrive.StandardAdfBytes];
        image[0] = 0x42;
        drive.Mount(image);
        image[0] = 0;
        Assert.Equal(0x42, drive.Image[0]);
        Assert.Throws<ArgumentException>(() => drive.Mount(new byte[512]));
        Assert.Equal(0x42, drive.Image[0]);
    }

    [Fact]
    public void MotorLatchesOnlyAtSelectEdgeAndKeepsRunningWhenDeselected()
    {
        var drive = new LightweightFloppyDrive();
        drive.WriteControlPins(0x7F, 10); // Motor low, not selected.
        Assert.False(drive.MotorOn);
        drive.WriteControlPins(0x77, 20);
        Assert.True(drive.MotorOn);
        var ready = drive.ReadyCycle;
        drive.WriteControlPins(0xF7, 30); // Motor high while still selected.
        Assert.True(drive.MotorOn);
        drive.WriteControlPins(0xFF, 40);
        Assert.True(drive.MotorOn);
        Assert.Equal(ready, drive.ReadyCycle);
        drive.WriteControlPins(0xF7, 50);
        Assert.False(drive.MotorOn);
        Assert.Equal(long.MaxValue, drive.ReadyCycle);
    }

    [Fact]
    public void ReadyIsObservedAtExactModelDeadlineWithoutAdvancingAnotherClock()
    {
        var drive = MountedDrive();
        drive.WriteControlPins(0x77, 100);
        var ready = 100 + LightweightFloppyDrive.MotorSpinUpCycles;
        Assert.NotEqual(0, drive.ReadInputPins(ready - 1) & 0x20);
        Assert.Equal(0, drive.ReadInputPins(ready) & 0x20);
        drive.WriteControlPins(0x7F, ready + 1);
        Assert.Equal(0xFF, drive.ReadInputPins(ready + 1));
        drive.WriteControlPins(0x77, ready + 2);
        Assert.Equal(ready, drive.ReadyCycle);
        Assert.Equal(0, drive.ReadInputPins(ready + 2) & 0x20);
    }

    [Fact]
    public void InternalDdReadyOutlastsMotorOffWithoutContinuingDiskRotation()
    {
        var drive = MountedDrive();
        drive.WriteControlPins(0x77, 100);
        Assert.True(drive.UpdateRotation(100, mediaChanged: false));
        var stop = drive.ReadyCycle + 10;
        Assert.Equal(0, drive.ReadInputPins(stop - 1) & 0x20);

        drive.WriteControlPins(0xFF, stop - 2);
        drive.WriteControlPins(0xF7, stop);
        Assert.False(drive.MotorOn);
        Assert.False(drive.UpdateRotation(stop, mediaChanged: false));
        Assert.Equal(long.MaxValue, drive.NextBitCycle);
        Assert.Equal(0, drive.ReadInputPins(stop) & 0x20);

        drive.WriteControlPins(0xFF, stop + 10);
        Assert.NotEqual(0, drive.ReadInputPins(stop + 10) & 0x20);
        drive.WriteControlPins(0xF7, stop + 20);
        Assert.Equal(0, drive.ReadInputPins(stop + 59) & 0x20);
        Assert.NotEqual(0, drive.ReadInputPins(stop + 60) & 0x20);
    }

    [Fact]
    public void InternalDdMotorOffDoesNotAssertReadyBeforeSpinUp()
    {
        var drive = MountedDrive();
        drive.WriteControlPins(0x77, 100);
        drive.WriteControlPins(0xFF, 110);
        drive.WriteControlPins(0xF7, 120);
        Assert.False(drive.MotorOn);
        Assert.NotEqual(0, drive.ReadInputPins(120) & 0x20);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void InternalDdReadyHoldClearsOnResetOrMediaChange(bool reset)
    {
        var drive = MountedDrive();
        drive.WriteControlPins(0x77, 100);
        var stop = drive.ReadyCycle + 10;
        drive.WriteControlPins(0xFF, stop - 2);
        drive.WriteControlPins(0xF7, stop);
        Assert.Equal(0, drive.ReadInputPins(stop) & 0x20);
        if (reset) drive.ResetControl(stop + 1);
        else
        {
            drive.Eject();
            drive.Mount(new byte[LightweightFloppyDrive.StandardAdfBytes]);
            drive.WriteControlPins(0xFF, stop + 1);
        }
        drive.WriteControlPins(0xF7, stop + 2);
        Assert.NotEqual(0, drive.ReadInputPins(stop + 2) & 0x20);
    }

    [Theory]
    [InlineData(false, null)]
    [InlineData(true, null)]
    [InlineData(false, 2000)]
    [InlineData(true, 2000)]
    public void InsertingMediaWithMotorLatchedWaitsForReady(bool mountBeforeMotorStart, int? readyDelay)
    {
        using var machine = new LightweightA500Machine(configuration: new()
        {
            FloppyTimings = readyDelay.HasValue ? [new(MotorReadyDelayCycles: readyDelay)] : []
        });
        var delay = readyDelay ?? LightweightFloppyDrive.MotorSpinUpCycles;
        var image = new byte[LightweightFloppyDrive.StandardAdfBytes];
        if (mountBeforeMotorStart) machine.MountAdf(image);
        long cycle = 0;
        Write(machine, 0xBFD300, 0xFF, ref cycle);
        Write(machine, 0xBFD100, 0x7F, ref cycle);
        Write(machine, 0xBFD100, 0x77, ref cycle);
        cycle += delay + 1000;
        machine.AdvanceHardwareTo(cycle);
        if (mountBeforeMotorStart)
        {
            Assert.Equal(0, Read(machine, 0xBFE001, ref cycle) & 0x20);
            machine.EjectAdf();
        }

        Assert.True(machine.DriveState.MotorOn);
        Assert.NotEqual(0, Read(machine, 0xBFE001, ref cycle) & 0x20);
        machine.MountAdf(image);
        var deadline = machine.Cycle + delay;
        Assert.NotEqual(0, Read(machine, 0xBFE001, ref cycle) & 0x20);
        cycle = deadline - 100;
        Assert.NotEqual(0, Read(machine, 0xBFE001, ref cycle) & 0x20);
        cycle = deadline;
        Assert.Equal(0, Read(machine, 0xBFE001, ref cycle) & 0x20);
    }

    [Fact]
    public void SeededTimingRepeatsAfterColdResetAndVariesAcrossMotorStarts()
    {
        var drive = MountedDrive(new(Seed: 42));
        var first = StartMotor(drive, 100);
        for (var i = 0; i < 11; i++) drive.AdvanceRotation();
        var parkedBit = drive.BitPosition;
        var stop = drive.NextBitCycle - 2;
        drive.WriteControlPins(0xFF, stop - 2);
        drive.WriteControlPins(0xF7, stop);
        Assert.False(drive.UpdateRotation(stop, mediaChanged: false));
        var restarted = StartMotor(drive, stop + 100);
        Assert.Equal(parkedBit, restarted.Bit);
        Assert.Equal(2, restarted.NextBit);
        Assert.NotEqual(first.Ready, restarted.Ready);

        drive.ResetControl();
        Assert.Equal(first, StartMotor(drive, 100));
        var other = StartMotor(MountedDrive(new(Seed: 43)), 100);
        Assert.NotEqual(first.Bit, other.Bit);
        Assert.NotEqual(first.Ready, other.Ready);
    }

    [Fact]
    public void FloppyPhaseAndReadyOverridesAreIndependentWithOrWithoutSeed()
    {
        const int phase = 180_000;
        const int ready = 12_345;
        var original = StartMotor(MountedDrive(), 100);
        var phaseOnly = StartMotor(MountedDrive(new(SpindlePhaseCcks: phase)), 100);
        var readyOnly = StartMotor(MountedDrive(new(MotorReadyDelayCycles: ready)), 100);
        Assert.Equal(phase * (long)LightweightDiskSerial.TrackBits / (LightweightPaulaAudio.PalCpuFrequency / 10), phaseOnly.Bit);
        Assert.Equal(original.Ready, phaseOnly.Ready);
        Assert.Equal(original.Bit, readyOnly.Bit);
        Assert.Equal(original.NextBit, readyOnly.NextBit);
        Assert.Equal(ready, readyOnly.Ready);

        var seeded = StartMotor(MountedDrive(new(Seed: 42)), 100);
        var seededPhase = StartMotor(MountedDrive(new(42, SpindlePhaseCcks: phase)), 100);
        var seededReady = StartMotor(MountedDrive(new(42, MotorReadyDelayCycles: ready)), 100);
        Assert.Equal((phaseOnly.Bit, phaseOnly.NextBit, seeded.Ready), seededPhase);
        Assert.Equal((seeded.Bit, seeded.NextBit, readyOnly.Ready), seededReady);
    }

    private static (int Bit, long NextBit, long Ready) StartMotor(LightweightFloppyDrive drive, long cycle)
    {
        drive.WriteControlPins(0x7F, cycle - 2);
        drive.WriteControlPins(0x77, cycle);
        Assert.True(drive.UpdateRotation(cycle, mediaChanged: false));
        return (drive.BitPosition, drive.NextBitCycle - cycle, drive.ReadyCycle - cycle);
    }

    [Fact]
    public void DiskDmaReceivesDataWhileDriveReadyIsInactive()
    {
        using var machine = new LightweightA500Machine();
        machine.MountAdf(new byte[LightweightFloppyDrive.StandardAdfBytes]);
        long cycle = 0;
        Write(machine, 0xBFD300, 0xFF, ref cycle);
        Write(machine, 0xBFD100, 0x7F, ref cycle);
        Write(machine, 0xBFD100, 0x77, ref cycle);
        machine.WriteWord(0xDFF09E, 0x8500, ref cycle, M68kBusAccessKind.CpuDataWrite);
        machine.WriteWord(0xDFF07E, 0x4489, ref cycle, M68kBusAccessKind.CpuDataWrite);
        machine.WriteWord(0xDFF096, 0x8210, ref cycle, M68kBusAccessKind.CpuDataWrite);
        machine.WriteLong(0xDFF020, 0x60000, ref cycle, M68kBusAccessKind.CpuDataWrite);
        machine.WriteWord(0xDFF024, 0x8004, ref cycle, M68kBusAccessKind.CpuDataWrite);
        machine.WriteWord(0xDFF024, 0x8004, ref cycle, M68kBusAccessKind.CpuDataWrite);

        cycle += 100_000; // Include the index gap and first sector's sync before READY.
        machine.AdvanceHardwareTo(cycle);

        Assert.NotEqual(0, Read(machine, 0xBFE001, ref cycle) & 0x20);
        Assert.Equal(2, machine.Intreq & 2);
        Assert.False(machine.DiskDmaActive);
        Assert.NotEqual(0, machine.ReadChipWordDma(0x60000));
    }

    [Theory]
    [InlineData(631, false)]
    [InlineData(260_000, true)]
    public void MotorRestartPreservesTheParkedCellAndTheTimeRemainingInIt(int cells, bool ready)
    {
        var drive = MountedDrive();
        drive.WriteControlPins(0x77, 0);
        Assert.True(drive.UpdateRotation(0, mediaChanged: true));
        for (var i = 0; i < cells; i++) drive.AdvanceRotation();
        var stop = drive.NextBitCycle - 6;
        Assert.Equal(ready, stop >= drive.ReadyCycle);
        var parkedBit = drive.BitPosition;
        drive.WriteControlPins(0xFF, stop - 2);
        drive.WriteControlPins(0xF7, stop);
        Assert.False(drive.UpdateRotation(stop, mediaChanged: false));
        Assert.Equal(long.MaxValue, drive.NextBitCycle);

        var restart = stop + 100;
        drive.WriteControlPins(0x7F, restart - 2);
        drive.WriteControlPins(0x77, restart);
        Assert.True(drive.UpdateRotation(restart, mediaChanged: false));
        Assert.Equal(parkedBit, drive.BitPosition);
        Assert.Equal(((restart + 1) & ~1L) + 6, drive.NextBitCycle);

        for (var i = 0; i < 5; i++) drive.AdvanceRotation();
        var interrupted = drive.NextBitCycle - 6;
        Assert.True(interrupted < drive.ReadyCycle);
        drive.WriteControlPins(0xFF, interrupted - 2);
        drive.WriteControlPins(0xF7, interrupted);
        Assert.False(drive.UpdateRotation(interrupted, mediaChanged: false));

        restart = interrupted + 100;
        drive.WriteControlPins(0x7F, restart - 2);
        drive.WriteControlPins(0x77, restart);
        Assert.True(drive.UpdateRotation(restart, mediaChanged: false));
        Assert.Equal(parkedBit + 5, drive.BitPosition);
        Assert.Equal(((restart + 1) & ~1L) + 6, drive.NextBitCycle);
    }

    [Fact]
    public void StepMovesOnTheTrailingEdgeOfASelectedPulse()
    {
        var drive = MountedDrive();
        drive.WriteControlPins(0x75, 0); // Select, direction in, step high.
        drive.WriteControlPins(0x74, 10);
        Assert.Equal(0, drive.Cylinder);
        drive.WriteControlPins(0x74, 20);
        Assert.Equal(0, drive.Cylinder);
        drive.WriteControlPins(0x75, 30);
        Assert.Equal(1, drive.Cylinder);
        drive.WriteControlPins(0x77, 40); // Direction out before next pulse.
        drive.WriteControlPins(0x76, 50);
        Assert.Equal(1, drive.Cylinder);
        drive.WriteControlPins(0x77, 60);
        Assert.Equal(0, drive.Cylinder);
        drive.WriteControlPins(0x7D, 80); // Deselected inward pulse.
        drive.WriteControlPins(0x7C, 90);
        drive.WriteControlPins(0x7D, 100);
        Assert.Equal(0, drive.Cylinder);
    }

    [Fact]
    public void ChangeRequiresInsertedMediaAndStepWhileTrackZeroIsPhysical()
    {
        var drive = MountedDrive();
        drive.WriteControlPins(0xF7, 0);
        Assert.Equal(0, drive.ReadInputPins(0) & 0x1C);
        drive.WriteControlPins(0xF6, 10);
        Assert.Equal(0, drive.ReadInputPins(10) & 4);
        drive.WriteControlPins(0xF7, 15); // Step outward at track zero clears change.
        Assert.NotEqual(0, drive.ReadInputPins(15) & 4);
        drive.Eject();
        drive.WriteControlPins(0xF7, 20);
        drive.WriteControlPins(0xF6, 30);
        drive.WriteControlPins(0xF7, 35);
        Assert.True(drive.DiskChanged);
        Assert.Equal(0, drive.ReadInputPins(30) & 0x10);
        Assert.NotEqual(0, drive.ReadInputPins(30) & 0x28);
        drive.Mount(new byte[LightweightFloppyDrive.StandardAdfBytes]);
        Assert.True(drive.DiskChanged);
    }

    [Fact]
    public void ResetStopsMotorButRetainsMediaAndHeadPosition()
    {
        var drive = MountedDrive();
        drive.WriteControlPins(0x71, 0); // Side bit low selects head 1.
        drive.WriteControlPins(0x70, 10);
        drive.WriteControlPins(0x71, 20);
        Assert.Equal(1, drive.Head);
        Assert.Equal(1, drive.Cylinder);
        drive.ResetControl();
        Assert.True(drive.Mounted);
        Assert.Equal(1, drive.Cylinder);
        Assert.False(drive.DiskChanged);
        Assert.False(drive.MotorOn);
        Assert.False(drive.Selected);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void WarmResetPreservesTheAngularPositionOfRunningAndParkedDrives(bool parkedBeforeReset)
    {
        var drive = MountedDrive();
        drive.WriteControlPins(0x77, 0);
        Assert.True(drive.UpdateRotation(0, mediaChanged: true));
        for (var i = 0; i < drive.TrackBitLength + 631; i++) drive.AdvanceRotation();
        var stop = drive.NextBitCycle - 6;
        var position = drive.BitPosition;
        var revolution = drive.Revolution;
        var reset = stop;
        if (parkedBeforeReset)
        {
            drive.WriteControlPins(0xFF, stop - 2);
            drive.WriteControlPins(0xF7, stop);
            Assert.False(drive.UpdateRotation(stop, mediaChanged: false));
            reset += 100;
        }

        drive.ResetControl(reset);
        Assert.False(drive.MotorOn);
        Assert.Equal(long.MaxValue, drive.NextBitCycle);
        Assert.Equal(position, drive.BitPosition);
        Assert.Equal(revolution, drive.Revolution);

        var restart = reset + 100;
        drive.WriteControlPins(0x7F, restart - 2);
        drive.WriteControlPins(0x77, restart);
        Assert.True(drive.UpdateRotation(restart, mediaChanged: false));
        Assert.Equal(position, drive.BitPosition);
        Assert.Equal(restart + 6, drive.NextBitCycle);
    }

    [Fact]
    public void WarmResetKeepsStepAndSelectHighUntilCiaDrivesThePins()
    {
        using var machine = new LightweightA500Machine();
        machine.MountAdf(new byte[LightweightFloppyDrive.StandardAdfBytes]);
        long cycle = 0;
        Write(machine, 0xBFD100, 0xF5, ref cycle);
        Write(machine, 0xBFD300, 0xFF, ref cycle);
        Write(machine, 0xBFD100, 0xF4, ref cycle);
        Write(machine, 0xBFD100, 0xF5, ref cycle);
        Assert.Equal(1, machine.DriveState.Cylinder);

        machine.ResetExternalDevices(cycle);
        cycle = machine.Cycle;
        Write(machine, 0xBFD100, 0x00, ref cycle);
        Assert.False(machine.DriveState.Selected);
        Assert.Equal(0xFF, Read(machine, 0xBFD100, ref cycle));

        // Kickstart sets PRB before DDRB. The reset latch's zero never drives STEP.
        Write(machine, 0xBFD100, 0xFF, ref cycle);
        Write(machine, 0xBFD300, 0xFF, ref cycle);
        Assert.False(machine.DriveState.Selected);
        Assert.Equal(1, machine.DriveState.Cylinder);

        Write(machine, 0xBFD100, 0xF7, ref cycle);
        Write(machine, 0xBFD100, 0xF6, ref cycle);
        Assert.Equal(1, machine.DriveState.Cylinder);
        Write(machine, 0xBFD100, 0xF7, ref cycle);
        Assert.Equal(0, machine.DriveState.Cylinder);
    }

    [Fact]
    public void CiaDataDirectionControlsRealPinsAndStatusUsesInputBitsOnly()
    {
        using var machine = new LightweightA500Machine();
        machine.MountAdf(new byte[LightweightFloppyDrive.StandardAdfBytes]);
        long cycle = 0;
        Write(machine, 0xBFD100, 0x75, ref cycle);
        Assert.Equal(0xFC, Read(machine, 0xBFE001, ref cycle) & 0xFC);
        Write(machine, 0xBFD300, 0xFF, ref cycle); // DDR now drives the saved latch.
        Assert.Equal(0, Read(machine, 0xBFE001, ref cycle) & 0x1C);
        Write(machine, 0xBFD100, 0x74, ref cycle);
        Assert.Equal(0, Read(machine, 0xBFE001, ref cycle) & 0x14);
        Write(machine, 0xBFD100, 0x75, ref cycle);
        Assert.Equal(0x14, Read(machine, 0xBFE001, ref cycle) & 0x14);
        Write(machine, 0xBFD300, 0, ref cycle); // Select released by DDR, not PRB.
        Assert.Equal(0xFC, Read(machine, 0xBFE001, ref cycle) & 0xFC);
        Write(machine, 0xBFD300, 0xFF, ref cycle);
        Write(machine, 0xBFE001, 0xFF, ref cycle);
        Write(machine, 0xBFE201, 0xFF, ref cycle); // Outputs read their own latch.
        Assert.Equal(0xFF, Read(machine, 0xBFE001, ref cycle));
    }

    [Fact]
    public void MountEjectAndResetStayAtHostBoundaryAndEmptyDriveCanAcceptWriteDma()
    {
        using var machine = new LightweightA500Machine();
        var cycle = machine.Cycle;
        machine.MountAdf(new byte[LightweightFloppyDrive.StandardAdfBytes]);
        Assert.Equal(cycle, machine.Cycle);
        machine.Reset();
        Assert.True(machine.IsAdfMounted);
        machine.ResetExternalDevices(100);
        Assert.True(machine.IsAdfMounted);
        machine.EjectAdf();
        Assert.False(machine.IsAdfMounted);
        machine.WriteCustomRegisterFromCopper(0x024, 0x8001, machine.Cycle);
        Assert.Null(machine.UnsupportedActiveFeature);
        machine.WriteCustomRegisterFromCopper(0x024, 0x4000, machine.Cycle);
        machine.WriteCustomRegisterFromCopper(0x024, 0xC001, machine.Cycle);
        machine.WriteCustomRegisterFromCopper(0x024, 0xC001, machine.Cycle);
        Assert.True(machine.DiskDmaWriting);
        Assert.Null(machine.UnsupportedActiveFeature);
    }

    private static LightweightFloppyDrive MountedDrive(LightweightFloppyTiming timing = default)
    {
        var drive = new LightweightFloppyDrive(timing: timing);
        drive.Mount(new byte[LightweightFloppyDrive.StandardAdfBytes]);
        drive.UpdateRotation(0, mediaChanged: true);
        return drive;
    }

    [Fact]
    public void AdfHeadTravelsPastRecordedCylindersAndRecoversToTrackZero()
    {
        var drive = MountedDrive();
        drive.WriteControlPins(0x75, 0);
        for (var cylinder = 1; cylinder <= 100; cylinder++)
        {
            drive.WriteControlPins(0x74, cylinder * 20 - 10);
            drive.WriteControlPins(0x75, cylinder * 20);
            Assert.Equal(Math.Min(cylinder, 83), drive.Cylinder);
        }
        Assert.NotEqual(0, drive.ReadInputPins(2010) & 0x10);
        drive.WriteControlPins(0x77, 2020);
        for (var pulse = 0; pulse < 83; pulse++)
        {
            drive.WriteControlPins(0x76, 2030 + pulse * 20);
            drive.WriteControlPins(0x77, 2040 + pulse * 20);
        }
        Assert.Equal(0, drive.Cylinder);
        Assert.Equal(0, drive.ReadInputPins(4000) & 0x10);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CiaOverseekDoesNotStopExecutionAndCanRecoverToTrackZero(bool mounted)
    {
        using var machine = new LightweightA500Machine();
        if (mounted) machine.MountAdf(new byte[LightweightFloppyDrive.StandardAdfBytes]);
        long cycle = 0;
        Write(machine, 0xBFD100, 0x75, ref cycle);
        Write(machine, 0xBFD300, 0xFF, ref cycle);
        for (var pulse = 0; pulse < 100; pulse++)
        {
            Write(machine, 0xBFD100, 0x74, ref cycle);
            Write(machine, 0xBFD100, 0x75, ref cycle);
        }
        Assert.Null(machine.UnsupportedActiveFeature);
        Assert.NotEqual(0, Read(machine, 0xBFE001, ref cycle) & 0x10);
        Write(machine, 0xBFD100, 0x77, ref cycle);
        for (var pulse = 0; pulse < 83; pulse++)
        {
            Assert.NotEqual(0, Read(machine, 0xBFE001, ref cycle) & 0x10);
            Write(machine, 0xBFD100, 0x76, ref cycle);
            Write(machine, 0xBFD100, 0x77, ref cycle);
        }
        Assert.Equal(0, Read(machine, 0xBFE001, ref cycle) & 0x10);
        Assert.Null(machine.UnsupportedActiveFeature);
    }

    [Fact]
    public void AdfOvertravelHasNoRecordedTrackAndReturnSelectsTheRequestedSurface()
    {
        var drive = MountedDrive();
        drive.WriteControlPins(0x75, 0);
        for (var pulse = 0; pulse < 79; pulse++)
        {
            drive.WriteControlPins(0x74, pulse * 20 + 10);
            drive.WriteControlPins(0x75, pulse * 20 + 20);
        }
        var firstSurface = drive.Track.ToArray();
        drive.WriteControlPins(0x74, 1600);
        drive.WriteControlPins(0x71, 1610); // Inward STEP and head 1.
        Assert.Equal(80, drive.Cylinder);
        Assert.Equal(1, drive.Head);
        Assert.True(drive.Track.IsEmpty);
        Assert.Equal(0, drive.ReadBit());
        drive.WriteControlPins(0x72, 1620); // Outward STEP, keep head 1.
        drive.WriteControlPins(0x73, 1630);
        Assert.Equal(79, drive.Cylinder);
        Assert.Equal(1, drive.Head);
        Assert.False(firstSurface.AsSpan().SequenceEqual(drive.Track));
        drive.WriteControlPins(0x75, 1640); // STEP held high; select head 0 again.
        Assert.Equal(firstSurface, drive.Track.ToArray());
    }

    [Fact]
    public void SteadyDriveControlAndObservationDoNotAllocate()
    {
        var drive = MountedDrive();
        drive.WriteControlPins(0xF7, 0);
        _ = drive.ReadInputPins(0);
        var before = GC.GetAllocatedBytesForCurrentThread();
        var checksum = 0;
        for (var i = 1; i <= 10000; i++)
        {
            drive.WriteControlPins((byte)((i & 1) == 0 ? 0xF7 : 0xFF), i);
            checksum += drive.ReadInputPins(i);
        }
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(0, allocated);
        Assert.NotEqual(0, checksum);
    }

    private static void Write(LightweightA500Machine machine, uint address, byte value, ref long cycle)
        => machine.WriteByte(address, value, ref cycle, M68kBusAccessKind.CpuDataWrite);
    private static byte Read(LightweightA500Machine machine, uint address, ref long cycle)
        => machine.ReadByte(address, ref cycle, M68kBusAccessKind.CpuDataRead);
}
