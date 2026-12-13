// Copyright (C) 2026 Ilkka Lehtoranta. SPDX-License-Identifier: MIT
namespace CopperMod.Amiga.Lightweight;

// Version 1 field order. Keep read and write paths together. Only hardware state
// crosses the boundary. Device wiring and fitted constants come from construction.
internal sealed partial class LightweightA1200Io
{
    internal void Transfer(LightweightStatePort p)
    {
        _cardControl = p.Value(_cardControl);
        _interruptRequest = p.Value(_interruptRequest);
        _interruptEnable = p.Value(_interruptEnable);
        _identificationBit = p.Value(_identificationBit);
        p.Match(_ide is not null);
        _ide?.Transfer(p);
        _ideInterruptLine = p.Value(_ideInterruptLine);
        _lastAccessEnd = p.Value(_lastAccessEnd);
    }
}

internal sealed partial class LightweightAtaDrive
{
    internal void Transfer(LightweightStatePort p)
    {
        _drive.Transfer(p);
        p.Block(_pio);
        _error = p.Value(_error);
        _features = p.Value(_features);
        _count = p.Value(_count);
        _sector = p.Value(_sector);
        _low = p.Value(_low);
        _high = p.Value(_high);
        _device = p.Value(_device);
        _status = p.Value(_status);
        _control = p.Value(_control);
        _command = p.Value(_command);
        _multiple = p.Value(_multiple);
        _nextLba = p.Value(_nextLba);
        _remaining = p.Value(_remaining);
        _loadRemaining = p.Value(_loadRemaining);
        _blockSectors = p.Value(_blockSectors);
        _pioLength = p.Value(_pioLength);
        _pioAt = p.Value(_pioAt);
        _loading = p.Value(_loading);
        _identify = p.Value(_identify);
        _irq = p.Value(_irq);
        _resetting = p.Value(_resetting);
        _writing = p.Value(_writing);
        _phaseCycle = p.Value(_phaseCycle);
        _heads = p.Value(_heads);
        _sectors = p.Value(_sectors);
        LightweightStatePort.Check((uint)_pioAt <= (uint)_pio.Length && (uint)_pioLength <= (uint)_pio.Length);
    }
}

internal sealed partial class LightweightStorageDrive
{
    internal void Transfer(LightweightStatePort p)
    {
        TransferProfile(p);
        p.Block(_cache);
        p.Block(_keys);
        p.Block(_consumed);
        p.Block(_sector);
        _replacement = p.Value(_replacement);
        _scheduled = p.Value(_scheduled);
        _prefetchNext = p.Value(_prefetchNext);
        _streamFirst = p.Value(_streamFirst);
        _seekStart = p.Value(_seekStart);
        _seekEnd = p.Value(_seekEnd);
        _seekFromCylinder = p.Value(_seekFromCylinder);
        _seekToCylinder = p.Value(_seekToCylinder);
        _head = p.Value(_head);
        _foreground = p.Value(_foreground);
        _readAhead = p.Value(_readAhead);
        NextCycle = p.Value(NextCycle);
        Ready = p.Value(Ready);
        Failed = p.Value(Failed);
        ReadySector = p.Value(ReadySector);
    }
}

internal sealed partial class LightweightAkiko
{
    internal void Transfer(LightweightStatePort p)
    {
        _eeprom.Transfer(p);
        _cd.Transfer(p);
        p.Block(_chunky);
        p.Block(_planes);
        _writeIndex = p.Value(_writeIndex);
        _readIndex = p.Value(_readIndex);
        _needsConversion = p.Value(_needsConversion);
    }
}

internal sealed partial class LightweightAkikoCd
{
    internal void Transfer(LightweightStatePort p)
    {
        TransferDisc(p);
        p.Block(_command);
        p.Block(_response);
        p.Block(_sector);
        p.Block(_subcode);
        _audio.Transfer(p);
        _requests = p.Value(_requests);
        _mask = p.Value(_mask);
        _control = p.Value(_control);
        _dataBase = p.Value(_dataBase);
        _ringsBase = p.Value(_ringsBase);
        _blocks = p.Value(_blocks);
        _tx = p.Value(_tx);
        _txEnd = p.Value(_txEnd);
        _rx = p.Value(_rx);
        _rxEnd = p.Value(_rxEnd);
        _subcodePosition = p.Value(_subcodePosition);
        _lastResponseByte = p.Value(_lastResponseByte);
        _received = p.Value(_received);
        _responseLength = p.Value(_responseLength);
        _responseIndex = p.Value(_responseIndex);
        _led = p.Value(_led);
        _mediaChange = p.Value(_mediaChange);
        _tocPacket = p.Value(_tocPacket);
        _lba = p.Value(_lba);
        _lastLba = p.Value(_lastLba);
        _sectorNumber = p.Value(_sectorNumber);
        _sectorRate = p.Value(_sectorRate);
        _sectorRemainder = p.Value(_sectorRemainder);
        _dataSlot = p.Value(_dataSlot);
        _dataOffset = p.Value(_dataOffset);
        _subcodeOffset = p.Value(_subcodeOffset);
        _slotDataBase = p.Value(_slotDataBase);
        _slotSubcodeBase = p.Value(_slotSubcodeBase);
        _sendSubcode = p.Value(_sendSubcode);
        _subcodePending = p.Value(_subcodePending);
        _commandCycle = p.Value(_commandCycle);
        _noticeCycle = p.Value(_noticeCycle);
        _sectorCycle = p.Value(_sectorCycle);
        _transferCycle = p.Value(_transferCycle);
        _txHoldLines = p.Value(_txHoldLines);
        _rxHoldLines = p.Value(_rxHoldLines);
        _audioCycle = p.Value(_audioCycle);
        _pauseCycle = p.Value(_pauseCycle);
        _pausedDeadline = p.Value(_pausedDeadline);
        _audioLba = p.Value(_audioLba);
        _audioEnd = p.Value(_audioEnd);
        _audioRemainder = p.Value(_audioRemainder);
        _audioStartNotice = p.Value(_audioStartNotice);
        _audioEndNotice = p.Optional(_audioEndNotice);
        _playing = p.Value(_playing);
        _paused = p.Value(_paused);
        _audioHasSector = p.Value(_audioHasSector);
        TurboReads = p.Value(TurboReads);
        LastOutputCycle = p.Value(LastOutputCycle);
    }
}

internal sealed partial class LightweightCd32Eeprom
{
    internal void Transfer(LightweightStatePort p)
    {
        p.Block(_contents);
        p.Block(_page);
        _pendingBytes = p.Value(_pendingBytes);
        _address = p.Value(_address);
        _readyCycle = p.Value(_readyCycle);
        _direction = p.Value(_direction);
        _latch = p.Value(_latch);
        _scl = p.Value(_scl);
        _hostSda = p.Value(_hostSda);
        _pullSdaLow = p.Value(_pullSdaLow);
        _bits = p.Value(_bits);
        _received = p.Value(_received);
        _ack = p.Value(_ack);
        _phase = p.Value(_phase);
        _afterAck = p.Value(_afterAck);
        Dirty = p.Value(Dirty);
        LightweightStatePort.Check(_pendingBytes is >= 0 and <= 0xFFFF && (uint)_address < Capacity &&
            _readyCycle >= 0 && (_readyCycle == 0 || _pendingBytes != 0) &&
            (_direction & ~(Scl | Sda)) == 0 && Enum.IsDefined(_phase) && Enum.IsDefined(_afterAck) &&
            (uint)_bits <= 8 && (_phase != Phase.Read || _bits < 8));
    }
}

internal sealed partial class LightweightCd32Pads
{
    internal void Transfer(LightweightStatePort p)
    {
        foreach (ref var channel in _ports.AsSpan()) channel.Transfer(p);
    }

    private partial struct Port
    {
        internal void Transfer(LightweightStatePort p)
        {
            Buttons = p.Optional(Buttons);
            Serial = p.Value(Serial);
            ClockHigh = p.Value(ClockHigh);
            Latched = p.Value(Latched);
            Bit = p.Value(Bit);
        }
    }
}

internal sealed partial class LightweightCd32Audio
{
    internal void Transfer(LightweightStatePort p)
    {
        p.Block(_sector);
        p.Block(_mix);
        _nextOutputSample = p.Value(_nextOutputSample);
        _sectorStartCycle = p.Value(_sectorStartCycle);
        _frameIndex = p.Value(_frameIndex);
        _audible = p.Value(_audible);
        _hasMixedSamples = p.Value(_hasMixedSamples);
    }
}

internal abstract partial class AutoconfigBoard
{
    internal void TransferBoard(LightweightStatePort p)
    {
        IsConfigured = p.Value(IsConfigured);
        IsShutUp = p.Value(IsShutUp);
        ConfiguredBase = p.Value(ConfiguredBase);
    }
}

internal sealed partial class AutoconfigChain
{
    internal void Transfer(LightweightStatePort p)
    {
        p.Match(_boards.Count);
        _currentBoardIndex = p.Value(_currentBoardIndex);
        _zorroIIHighNibble = p.Value(_zorroIIHighNibble);
        _zorroIILowNibble = p.Value(_zorroIILowNibble);
        _zorroIIHighWritten = p.Value(_zorroIIHighWritten);
        _zorroIILowWritten = p.Value(_zorroIILowWritten);
        _zorroIIIMiddleByte = p.Value(_zorroIIIMiddleByte);
        _zorroIIIHighByte = p.Value(_zorroIIIHighByte);
        _zorroIIIHighWritten = p.Value(_zorroIIIHighWritten);
        _zorroIIIMiddleWritten = p.Value(_zorroIIIMiddleWritten);
        LightweightStatePort.Check((uint)_currentBoardIndex <= (uint)_boards.Count);
    }
}
