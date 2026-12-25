// Copyright (C) 2026 Ilkka Lehtoranta. SPDX-License-Identifier: MIT
namespace CopperMod.Amiga.Lightweight;

// Version 1 field order. Keep read and write paths together. Only hardware state
// crosses the boundary. Device wiring and fitted constants come from construction.
public sealed partial class LightweightA500Machine
{
    private void TransferHardware(LightweightStatePort p, bool preview = false)
    {
        _adaptiveCpuClockMultiplier = p.Value(_adaptiveCpuClockMultiplier);
        _adaptiveCpuCycleOffset = p.Value(_adaptiveCpuCycleOffset);
        LightweightStatePort.Check(_adaptiveCpuClockMultiplier == 0
            ? _adaptiveCpuCycleOffset == 0
            : UsesAcceleratedCpuClock && _adaptiveCpuClockMultiplier >= 2);
        p.Match(_a1200Io is not null);
        _a1200Io?.Transfer(p);
        _refreshPointer = p.Value(_refreshPointer);
        p.Match(_akiko is not null);
        _akiko?.Transfer(p);
        if (_akiko is not null)
        {
            p.Match(_fmv is not null, "CD32 FMV cartridge");
            _fmv?.Transfer(p);
        }
        p.Match(_cd32Pads is not null);
        _cd32Pads?.Transfer(p);
        _cd32TodLines = p.Value(_cd32TodLines);
        p.Match(MotherboardClockHz);
        p.Match(_chipRamCpuAddressMask);
        p.Match(_chipRamDmaAddressMask);
        p.Match(_dmaCanAddressSlowRam);
        p.Match(_beamChipIdentification);
        p.Match(_cpuClockShift);
        if (!preview)
        {
            p.Block(_chipRam);
            p.Block(_slowRam);
        }
        _overlayUsesExtension = p.Value(_overlayUsesExtension);
        _clock.Transfer(p);
        _registers.Transfer(p);
        p.Match(_rtc is not null);
        _rtc?.Transfer(p);
        _chipBusLatch = p.Value(_chipBusLatch);
        _copper.Transfer(p);
        _bitplanes.Transfer(p);
        _blitter.Transfer(p);
        _spriteDma.Transfer(p);
        _sprites.Transfer(p);
        _paula.Transfer(p);
        _serial.Transfer(p);
        _ciaA.Transfer(p);
        _ciaB.Transfer(p);
        _nextDiskCycle = p.Value(_nextDiskCycle);
        _nextSerialCycle = p.Value(_nextSerialCycle);
        _selectedReaders = p.Value(_selectedReaders);
        _diskSerial.Transfer(p);
        _diskDma.Transfer(p);
        _keyboard.Transfer(p);
        _ciaBPortPins = p.Value(_ciaBPortPins);
        _parallelInputPins = p.Value(_parallelInputPins);
        _controllers.Transfer(p);
        _pots.Transfer(p);
        _lightPenLatched = p.Value(_lightPenLatched);
        _lightPenVpos = p.Value(_lightPenVpos);
        _lightPenVhpos = p.Value(_lightPenVhpos);
        _video.Transfer(p, preview);
        _input = new(p.Value(_input.JoystickPort0), p.Value(_input.JoystickPort1), p.Value(_input.MouseButtons),
            p.Value(_input.MouseDeltaX), p.Value(_input.MouseDeltaY), p.Value(_input.KeyCode));
        _overlayEnabled = p.Value(_overlayEnabled);
        _completedFrames = p.Value(_completedFrames);
        _nextOutputCycle = p.Value(_nextOutputCycle);
        _unsynchronizedField = p.Value(_unsynchronizedField);
        _nextDeviceCycle = p.Value(_nextDeviceCycle);
        _nextVerticalBlankLatchCycle = p.Value(_nextVerticalBlankLatchCycle);
        _nextCiaInterruptCycle = p.Value(_nextCiaInterruptCycle);
        _ciaATimedRequestCycle = p.Value(_ciaATimedRequestCycle);
        _ciaBTimedRequestCycle = p.Value(_ciaBTimedRequestCycle);
        _nextInterruptPinEvaluationCycle = p.Value(_nextInterruptPinEvaluationCycle);
        _blitterInterruptLatchCycle = p.Value(_blitterInterruptLatchCycle);
        p.Block(_interruptRequestVisibilityCycles);
        _interruptEnableVisibilityCycle = p.Value(_interruptEnableVisibilityCycle);
        _cpuVisibleIntena = p.Value(_cpuVisibleIntena);
        _cpuVisibleIntreq = p.Value(_cpuVisibleIntreq);
        _interruptPinLevel = p.Value(_interruptPinLevel);
        _interruptPinChangeCycle = p.Value(_interruptPinChangeCycle);
        _ec020PendingInterruptBoundary = p.Value(_ec020PendingInterruptBoundary);
        _unsupportedActiveFeature = p.Text(_unsupportedActiveFeature);
        DiwHighValid = p.Value(DiwHighValid);
        _ciaATodPulseCycle = p.Value(_ciaATodPulseCycle);
        _ciaBTodPulseCycle = p.Value(_ciaBTodPulseCycle);
        _cpuMemoryMapGeneration = p.Value(_cpuMemoryMapGeneration);
        _nextStorageCycle = p.Value(_nextStorageCycle);
        p.Match(_hasClockedStorage);
        p.Match(_autoconfig is not null);
        _autoconfig?.Transfer(p);
    }
}
