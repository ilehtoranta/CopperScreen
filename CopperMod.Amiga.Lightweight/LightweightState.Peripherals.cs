// Copyright (C) 2026 Ilkka Lehtoranta. SPDX-License-Identifier: MIT
namespace CopperMod.Amiga.Lightweight;

// Version 1 field order. Keep read and write paths together. Only hardware state
// crosses the boundary. Device wiring and fitted constants come from construction.
internal sealed partial class LightweightCia
{
    internal void Transfer(LightweightStatePort p)
    {
        p.Match(_compareTodRollover);
        p.Block(_registers);
        _timerA.Transfer(p);
        _timerB.Transfer(p);
        _interruptMask = p.Value(_interruptMask);
        _pendingInterrupts = p.Value(_pendingInterrupts);
        _tod = p.Value(_tod);
        _todAlarm = p.Value(_todAlarm);
        _pendingTodAlarmCycle = p.Value(_pendingTodAlarmCycle);
        _todReadLatch = p.Value(_todReadLatch);
        _todReadLatched = p.Value(_todReadLatched);
        TodRunning = p.Value(TodRunning);
        _serialShift = p.Value(_serialShift);
        _serialBits = p.Value(_serialBits);
        _serialOutputPending = p.Value(_serialOutputPending);
        _serialOutputShift = p.Value(_serialOutputShift);
        _serialOutputBits = p.Value(_serialOutputBits);
        _spOutputHigh = p.Value(_spOutputHigh);
        _cntOutputHigh = p.Value(_cntOutputHigh);
        _spInputHigh = p.Value(_spInputHigh);
        _cntInputHigh = p.Value(_cntInputHigh);
        _flagHigh = p.Value(_flagHigh);
        _pcPulses = p.Value(_pcPulses);
        _pcIndex = p.Value(_pcIndex);
        InterruptAsserted = p.Value(InterruptAsserted);
    }

    private sealed partial class CiaTimer
    {
        internal void Transfer(LightweightStatePort p)
        {
            p.Match(_isTimerB);
            _nextTickCycle = p.Value(_nextTickCycle);
            _pendingTimerInterruptCycle = p.Value(_pendingTimerInterruptCycle);
            _pulseEnd = p.Value(_pulseEnd);
            _advancedCycle = p.Value(_advancedCycle);
            _toggleHigh = p.Value(_toggleHigh);
            Latch = p.Value(Latch);
            Counter = p.Value(Counter);
            Control = p.Value(Control);
        }
    }
}

internal sealed partial class LightweightRealTimeClock
{
    internal void Transfer(LightweightStatePort p)
    {
        TransferCalendar(p);
        _controlD = p.Value(_controlD);
        _controlE = p.Value(_controlE);
        _controlF = p.Value(_controlF);
        p.Block(_heldRegisters);
        _heldDirty = p.Value(_heldDirty);
    }
}

internal partial struct LightweightControllers
{
    internal void Transfer(LightweightStatePort p)
    {
        _mouseX = p.Value(_mouseX);
        _mouseY = p.Value(_mouseY);
        _joy1Upper = p.Value(_joy1Upper);
        _joy0 = p.Value(_joy0);
        _joy1 = p.Value(_joy1);
        _buttons = p.Value(_buttons);
        _dongleFireHigh = p.Value(_dongleFireHigh);
        _dongleVerticalBit = p.Value(_dongleVerticalBit);
    }
}

internal partial struct LightweightKeyboard
{
    // Match physical keys at the resume boundary, retaining the keyboard
    // protocol, queued bytes and the guest's Caps Lock latch from the slot.
    internal void MatchKeys(in LightweightKeyboard live, long cycle)
    {
        const ulong caps = 1UL << (0x62 - 64);
        _physicalHigh = (_physicalHigh & ~caps) | (live._physicalHigh & caps);
        ApplyKeys(_physicalLow & ~live._physicalLow, 0, false, cycle);
        ApplyKeys(_physicalHigh & ~live._physicalHigh, 64, false, cycle);
        ApplyKeys(live._physicalLow & ~_physicalLow, 0, true, cycle);
        ApplyKeys(live._physicalHigh & ~_physicalHigh, 64, true, cycle);
    }

    private void ApplyKeys(ulong changes, int offset, bool down, long cycle)
    {
        while (changes != 0)
        {
            var key = offset + System.Numerics.BitOperations.TrailingZeroCount(changes);
            SetKeyState((byte)key, down, cycle);
            changes &= changes - 1;
        }
    }

    internal void Transfer(LightweightStatePort p)
    {
        _queue = p.Value(_queue);
        _head = p.Value(_head);
        _count = p.Value(_count);
        _bits = p.Value(_bits);
        _wireByte = p.Value(_wireByte);
        _currentRaw = p.Value(_currentRaw);
        _retryRaw = p.Value(_retryRaw);
        _startupStage = p.Value(_startupStage);
        _phase = p.Value(_phase);
        _hostLowSince = p.Value(_hostLowSince);
        _hostHigh = p.Value(_hostHigh);
        _sync = p.Value(_sync);
        _powerUp = p.Value(_powerUp);
        _retryPending = p.Value(_retryPending);
        _overflow = p.Value(_overflow);
        _heldLow = p.Value(_heldLow);
        _heldHigh = p.Value(_heldHigh);
        _startupLow = p.Value(_startupLow);
        _startupHigh = p.Value(_startupHigh);
        _physicalLow = p.Value(_physicalLow);
        _physicalHigh = p.Value(_physicalHigh);
        CapsLockOn = p.Value(CapsLockOn);
        NextCycle = p.Value(NextCycle);
        ClockHigh = p.Value(ClockHigh);
        DataHigh = p.Value(DataHigh);
        LightweightStatePort.Check((uint)_head < 10u && (uint)_count <= 10u);
    }
}

internal sealed partial class LightweightPotentiometers
{
    internal void Transfer(LightweightStatePort p)
    {
        p.Block(_thresholds);
        p.Block(_counts);
        _connected = p.Value(_connected);
        _started = p.Value(_started);
        _lastLine = p.Value(_lastLine);
        _releaseLine = p.Value(_releaseLine);
        _pins = p.Value(_pins);
        _drivenHigh = p.Value(_drivenHigh);
    }
}

internal sealed partial class LightweightPaulaAudio
{
    internal void Transfer(LightweightStatePort p)
    {
        foreach (ref var channel in _channels.AsSpan()) channel.Transfer(p);
        NextCycle = p.Value(NextCycle);
        PendingOutputCycle = p.Value(PendingOutputCycle);
        LastOutputCycle = p.Value(LastOutputCycle);
        p.Match(_clockFrequency);
        p.Block(_renderingAudio);
        p.Block(_completedAudio);
        _audioWriteIndex = p.Value(_audioWriteIndex);
        _completedAudioCount = p.Value(_completedAudioCount);
        _outputCycle = p.Value(_outputCycle);
        _sampleTicksRemaining = p.Value(_sampleTicksRemaining);
        _leftArea = p.Value(_leftArea);
        _rightArea = p.Value(_rightArea);
        _volumeAttachMask = p.Value(_volumeAttachMask);
        _periodAttachMask = p.Value(_periodAttachMask);
        LightweightStatePort.Check((uint)_audioWriteIndex <= (uint)_renderingAudio.Length &&
            (uint)_completedAudioCount <= (uint)_completedAudio.Length);
    }

    private partial struct Channel
    {
        internal void Transfer(LightweightStatePort p)
        {
            p.Match(_index);
            _holdingLatch = p.Value(_holdingLatch);
            _holdingLatchWritten = p.Value(_holdingLatchWritten);
            _outputLatch = p.Value(_outputLatch);
            _hasOutputWord = p.Value(_hasOutputWord);
            _nextByteIsLow = p.Value(_nextByteIsLow);
            _manualPlayback = p.Value(_manualPlayback);
            _irqCheck = p.Value(_irqCheck);
            _manualIrqCheckCycle = p.Value(_manualIrqCheckCycle);
            _nextSampleCycle = p.Value(_nextSampleCycle);
            _dmaEnabled = p.Value(_dmaEnabled);
            _streamInitialized = p.Value(_streamInitialized);
            _discardRequest = p.Value(_discardRequest);
            _pendingDiscard = p.Value(_pendingDiscard);
            _pendingReload = p.Value(_pendingReload);
            _delayedInterrupt = p.Value(_delayedInterrupt);
            _hasPrefetch = p.Value(_hasPrefetch);
            _currentAddress = p.Value(_currentAddress);
            _remainingWords = p.Value(_remainingWords);
            _pendingAddress = p.Value(_pendingAddress);
            _pendingRemainingWords = p.Value(_pendingRemainingWords);
            _pendingData = p.Value(_pendingData);
            _dmaInputCycle = p.Value(_dmaInputCycle);
            _dmaOutputCycle = p.Value(_dmaOutputCycle);
            _dmaLoadCycle = p.Value(_dmaLoadCycle);
            _beamHeld = p.Value(_beamHeld);
            _requestHeldForBeam = p.Value(_requestHeldForBeam);
            _beamOffset = p.Value(_beamOffset);
            Location = p.Value(Location);
            LengthWords = p.Value(LengthWords);
            Period = p.Value(Period);
            Volume = p.Value(Volume);
            CurrentSample = p.Value(CurrentSample);
        }
    }
}

internal sealed partial class LightweightPaulaSerial
{
    internal void Transfer(LightweightStatePort p)
    {
        _period = p.Value(_period);
        _holding = p.Value(_holding);
        _transmit = p.Value(_transmit);
        _receive = p.Value(_receive);
        _received = p.Value(_received);
        _holdingFull = p.Value(_holdingFull);
        _transmitting = p.Value(_transmitting);
        _receiving = p.Value(_receiving);
        _overrun = p.Value(_overrun);
        _break = p.Value(_break);
        _tx = p.Value(_tx);
        _rx = p.Value(_rx);
        _receiveBit = p.Value(_receiveBit);
        _receiveBits = p.Value(_receiveBits);
        _nextTransmit = p.Value(_nextTransmit);
        _nextReceive = p.Value(_nextReceive);
    }
}

internal partial struct LightweightDiskSerial
{
    internal void Transfer(LightweightStatePort p)
    {
        _receiver.Transfer(p);
        _idle = p.Value(_idle);
        _receiveBits = p.Value(_receiveBits);
        _shift = p.Value(_shift);
        _data = p.Value(_data);
        _byteReady = p.Value(_byteReady);
        _wordEqual = p.Value(_wordEqual);
        _slowPhase = p.Value(_slowPhase);
        _slowFirstBit = p.Value(_slowFirstBit);
    }
}

internal partial struct LightweightDiskReceiver
{
    internal void Transfer(LightweightStatePort p)
    {
        _phase = p.Value(_phase);
        _rate = p.Value(_rate);
        _history = p.Value(_history);
        _direction = p.Value(_direction);
        _phaseCorrections = p.Value(_phaseCorrections);
        _phaseAdd = p.Value(_phaseAdd);
        _frequencyCorrections = p.Value(_frequencyCorrections);
        _frequencyDirection = p.Value(_frequencyDirection);
        _pulse = p.Value(_pulse);
        _fast = p.Value(_fast);
        _cycle = p.Value(_cycle);
        Active = p.Value(Active);
        NextCycle = p.Value(NextCycle);
    }
}

internal partial struct LightweightDiskDma
{
    internal void Transfer(LightweightStatePort p)
    {
        _fifo = p.Value(_fifo);
        _fifoCount = p.Value(_fifoCount);
        _armed = p.Value(_armed);
        _waitingForSync = p.Value(_waitingForSync);
        _pendingCounts = p.Value(_pendingCounts);
        _inputCycle = p.Value(_inputCycle);
        _readSamplePending = p.Value(_readSamplePending);
        _readGrants = p.Value(_readGrants);
        _pendingAddress = p.Value(_pendingAddress);
        _pendingData = p.Value(_pendingData);
        _pendingWrite = p.Value(_pendingWrite);
        _writeShift = p.Value(_writeShift);
        _writeShiftBits = p.Value(_writeShiftBits);
        _writeBitsRemaining = p.Value(_writeBitsRemaining);
        _writeCycle = p.Value(_writeCycle);
        _beamHeld = p.Value(_beamHeld);
        _beamOffset = p.Value(_beamOffset);
        Active = p.Value(Active);
        Writing = p.Value(Writing);
        Remaining = p.Value(Remaining);
        NextCycle = p.Value(NextCycle);
        PendingOutputCycle = p.Value(PendingOutputCycle);
        LastOutputCycle = p.Value(LastOutputCycle);
    }
}

internal sealed partial class LightweightFloppyDrive
{
    internal void Transfer(LightweightStatePort p, LightweightFloppyDrive source, ReadOnlySpan<byte> managedBase)
    {
        TransferDisk(p, source, managedBase);
        TransferMechanism(p);
    }

    internal void TransferMechanism(LightweightStatePort p)
    {
        p.Match(_highDensityDrive);
        _highDensityMedia = p.Value(_highDensityMedia);
        _idBit = p.Value(_idBit);
        p.Match(_selectMask);
        _bitRateDenominator = p.Value(_bitRateDenominator);
        _bitWholeCcks = p.Value(_bitWholeCcks);
        _bitRemainder = p.Value(_bitRemainder);
        _fraction = p.Value(_fraction);
        _parkedRevolutionCcks = p.Value(_parkedRevolutionCcks);
        _readyStarts = p.Value(_readyStarts);
        _motorOffReadyUntil = p.Value(_motorOffReadyUntil);
        _trackBits = p.Value(_trackBits);
        _mediaSeed = p.Value(_mediaSeed);
        _revolutionSeed = p.Value(_revolutionSeed);
        _revolutionStartCycle = p.Value(_revolutionStartCycle);
        _revolution = p.Value(_revolution);
        _writeProtected = p.Value(_writeProtected);
        _controlPins = p.Value(_controlPins);
        _lastWriteCycle = p.Value(_lastWriteCycle);
        _writePosition = p.Value(_writePosition);
        _writeTrack = p.Value(_writeTrack);
        Format = p.Value(Format);
        IsDirty = p.Value(IsDirty);
        Cylinder = p.Value(Cylinder);
        MotorOn = p.Value(MotorOn);
        DiskChanged = p.Value(DiskChanged);
        ReadyCycle = p.Value(ReadyCycle);
        NextBitCycle = p.Value(NextBitCycle);
        BitPosition = p.Value(BitPosition);
        BindRestoredTrack(p);
    }
}
