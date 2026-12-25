// Copyright (C) 2026 Ilkka Lehtoranta. SPDX-License-Identifier: MIT
namespace CopperMod.Amiga.Lightweight;

// Version 1 field order. Keep read and write paths together. Only hardware state
// crosses the boundary. Device wiring and fitted constants come from construction.
internal sealed partial class LightweightClock
{
    internal void Transfer(LightweightStatePort p)
    {
        p.Match(_executionPath);
        Cycle = p.Value(Cycle);
        Line = p.Value(Line);
        ColorClock = p.Value(ColorClock);
        FrameStartCycle = p.Value(FrameStartCycle);
        FrameNumber = p.Value(FrameNumber);
        LinesThisField = p.Value(LinesThisField);
        ColorClocksPerLine = p.Value(ColorClocksPerLine);
        PreviousLineColorClocks = p.Value(PreviousLineColorClocks);
        PreviousLineWasLong = p.Value(PreviousLineWasLong);
        AlternatingLines = p.Value(AlternatingLines);
        IsLongLine = p.Value(IsLongLine);
        _longField = p.Value(_longField);
        _ecsGeometry = p.Value(_ecsGeometry);
        _programmableSync = p.Value(_programmableSync);
        SyncStopped = p.Value(SyncStopped);
        BeamCycleOffset = p.Value(BeamCycleOffset);
        _cpuPhase = p.Value(_cpuPhase);
        _externalSync = p.Value(_externalSync);
        _horizontalLimit = p.Value(_horizontalLimit);
        _syncStopCycle = p.Value(_syncStopCycle);
        LightweightStatePort.Check(Cycle >= 0 && FrameNumber >= 0 && LinesThisField > 0 && ColorClocksPerLine > 0);
    }
}

internal sealed partial class LightweightRegisters
{
    internal void Transfer(LightweightStatePort p)
    {
        p.Match(DmaAddressMask);
        p.Match(_pointerHighMask);
        p.Block(_values);
        Dmacon = p.Value(Dmacon);
        Adkcon = p.Value(Adkcon);
        Intena = p.Value(Intena);
        Intreq = p.Value(Intreq);
        DdfStopValue = p.Value(DdfStopValue);
    }
}

internal sealed partial class LightweightCopper
{
    internal void Transfer(LightweightStatePort p)
    {
        p.Match(_addressMask);
        _stage = p.Value(_stage);
        _pendingPurpose = p.Value(_pendingPurpose);
        _programCounter = p.Value(_programCounter);
        _pendingAddress = p.Value(_pendingAddress);
        _pendingOutputCycle = p.Value(_pendingOutputCycle);
        _decodeGeneration = p.Value(_decodeGeneration);
        _pendingGeneration = p.Value(_pendingGeneration);
        _firstWord = p.Value(_firstWord);
        _waitFirst = p.Value(_waitFirst);
        _waitSecond = p.Value(_waitSecond);
        _skipNextMove = p.Value(_skipNextMove);
        _beamStopped = p.Value(_beamStopped);
        _dmaEnabled = p.Value(_dmaEnabled);
        _jumpSecondList = p.Value(_jumpSecondList);
        _jumpDummyAddress = p.Value(_jumpDummyAddress);
        NextCycle = p.Value(NextCycle);
        LastOutputCycle = p.Value(LastOutputCycle);
        LastBusWord = p.Value(LastBusWord);
        LastAcceptedInputCycle = p.Value(LastAcceptedInputCycle);
        LastInstructionFirstInputCycle = p.Value(LastInstructionFirstInputCycle);
        LastMoveCycle = p.Value(LastMoveCycle);
    }
}

internal sealed partial class LightweightBitplanes
{
    internal void Transfer(LightweightStatePort p)
    {
        p.Match(_addressMask);
        p.Match(_ecs);
        p.Match(_aga);
        _fmode = p.Value(_fmode);
        _pendingFmode = p.Value(_pendingFmode);
        _pendingMode = p.Value(_pendingMode);
        _pendingFmodeCycle = p.Value(_pendingFmodeCycle);
        _fetchPeriod = p.Value(_fetchPeriod);
        _fetchUnit = p.Value(_fetchUnit);
        _maxFetchPlanes = p.Value(_maxFetchPlanes);
        _ddfMask = p.Value(_ddfMask);
        p.Block(_pointers);
        p.Block(_dataLatches);
        _effectiveBplcon0 = p.Value(_effectiveBplcon0);
        _effectivePlaneCount = p.Value(_effectivePlaneCount);
        _fetchOrder = p.Value(_fetchOrder);
        _terminalFetchOffset = p.Value(_terminalFetchOffset);
        _pendingBplcon0 = p.Value(_pendingBplcon0);
        _pendingBplcon0Cycle = p.Value(_pendingBplcon0Cycle);
        _ddfStart = p.Value(_ddfStart);
        _pendingDdfStart = p.Value(_pendingDdfStart);
        _pendingDdfStartCycle = p.Value(_pendingDdfStartCycle);
        _ddfStop = p.Value(_ddfStop);
        _pendingDdfStop = p.Value(_pendingDdfStop);
        _pendingDdfStopCycle = p.Value(_pendingDdfStopCycle);
        _startPermit = p.Value(_startPermit);
        _ocsVerticalStart = p.Value(_ocsVerticalStart);
        _ocsVerticalStop = p.Value(_ocsVerticalStop);
        _ocsVerticalWindowOpen = p.Value(_ocsVerticalWindowOpen);
        _ddfWindowOpen = p.Value(_ddfWindowOpen);
        _ecsSuperHiresFetchGate = p.Value(_ecsSuperHiresFetchGate);
        _requestedDmaEnabled = p.Value(_requestedDmaEnabled);
        _agaDmaChangeCycle = p.Value(_agaDmaChangeCycle);
        _agaNextDmaChangeCycle = p.Value(_agaNextDmaChangeCycle);
        _agaLateStartCycle = p.Value(_agaLateStartCycle);
        _restartFetchUnits = p.Value(_restartFetchUnits);
        _runActive = p.Value(_runActive);
        _beamStopped = p.Value(_beamStopped);
        _dmaEnabled = p.Value(_dmaEnabled);
        _sequenceOriginCycle = p.Value(_sequenceOriginCycle);
        _terminalUnitStartCycle = p.Value(_terminalUnitStartCycle);
        _completionCycle = p.Value(_completionCycle);
        _ownerLine = p.Value(_ownerLine);
        _hasPendingOutput = p.Value(_hasPendingOutput);
        _pendingPlane = p.Value(_pendingPlane);
        _pendingAddress = p.Value(_pendingAddress);
        _pendingModulo = p.Value(_pendingModulo);
        _pendingEcsRefresh = p.Value(_pendingEcsRefresh);
        _agaModuloLatches = p.Value(_agaModuloLatches);
        _pendingOutputCycle = p.Value(_pendingOutputCycle);
        NextCycle = p.Value(NextCycle);
        LastInputCycle = p.Value(LastInputCycle);
        LastOutputCycle = p.Value(LastOutputCycle);
        LastPlane = p.Value(LastPlane);
        LastAddress = p.Value(LastAddress);
        _syncStopCycle = p.Value(_syncStopCycle);
    }
}

internal sealed partial class LightweightBlitter
{
    internal void Transfer(LightweightStatePort p)
    {
        p.Match(_addressMask);
        p.Match(_alice);
        _active = p.Value(_active);
        _beamStopped = p.Value(_beamStopped);
        _dmaEnabled = p.Value(_dmaEnabled);
        _busy = p.Value(_busy);
        _cpuBusyClearCycle = p.Value(_cpuBusyClearCycle);
        _zero = p.Value(_zero);
        _useA = p.Value(_useA);
        _useB = p.Value(_useB);
        _useC = p.Value(_useC);
        _useD = p.Value(_useD);
        _disableOutput = p.Value(_disableOutput);
        _bOnly = p.Value(_bOnly);
        _requiresDma = p.Value(_requiresDma);
        _lineMode = p.Value(_lineMode);
        _wideLineWithoutChannels = p.Value(_wideLineWithoutChannels);
        _lineDraw = p.Value(_lineDraw);
        _lineSingleDot = p.Value(_lineSingleDot);
        _lineSud = p.Value(_lineSud);
        _lineSul = p.Value(_lineSul);
        _lineAul = p.Value(_lineAul);
        _lineSign = p.Value(_lineSign);
        _descending = p.Value(_descending);
        _pendingDescending = p.Value(_pendingDescending);
        _directionVisibilityCycle = p.Value(_directionVisibilityCycle);
        _fillEnabled = p.Value(_fillEnabled);
        _fillExclusive = p.Value(_fillExclusive);
        _fillCarryInitial = p.Value(_fillCarryInitial);
        _fillCarry = p.Value(_fillCarry);
        _fillIdleFollowsDestination = p.Value(_fillIdleFollowsDestination);
        _effectiveNasty = p.Value(_effectiveNasty);
        _pendingNasty = p.Value(_pendingNasty);
        _nastyVisibilityCycle = p.Value(_nastyVisibilityCycle);
        _dmaEnableVisibilityCycle = p.Value(_dmaEnableVisibilityCycle);
        _areaRestartCycle = p.Value(_areaRestartCycle);
        _areaRestartWidth = p.Value(_areaRestartWidth);
        _areaRestartHeight = p.Value(_areaRestartHeight);
        _cpuRequestPending = p.Value(_cpuRequestPending);
        _aliceInterruptPending = p.Value(_aliceInterruptPending);
        _cpuStealInhibited = p.Value(_cpuStealInhibited);
        _cpuRequestCandidateCycle = p.Value(_cpuRequestCandidateCycle);
        _niceYieldCycle = p.Value(_niceYieldCycle);
        _startupRemaining = p.Value(_startupRemaining);
        _aliceAreaReloadDelayed = p.Value(_aliceAreaReloadDelayed);
        _aliceReloadAfterDestinationWrite = p.Value(_aliceReloadAfterDestinationWrite);
        _phaseIndex = p.Value(_phaseIndex);
        _phaseCount = p.Value(_phaseCount);
        _widthWords = p.Value(_widthWords);
        _height = p.Value(_height);
        _wordX = p.Value(_wordX);
        _rowY = p.Value(_rowY);
        _lineIndex = p.Value(_lineIndex);
        _lineLength = p.Value(_lineLength);
        _lineBit = p.Value(_lineBit);
        _lineY = p.Value(_lineY);
        _lineLastDrawnY = p.Value(_lineLastDrawnY);
        _lineError = p.Value(_lineError);
        _lineSourceRowStride = p.Value(_lineSourceRowStride);
        _minterm = p.Value(_minterm);
        _shiftA = p.Value(_shiftA);
        _shiftB = p.Value(_shiftB);
        _moduloA = p.Value(_moduloA);
        _moduloB = p.Value(_moduloB);
        _moduloC = p.Value(_moduloC);
        _moduloD = p.Value(_moduloD);
        _moduloVisibilityCycles = p.Value(_moduloVisibilityCycles);
        _delayedModuloWrites = p.Value(_delayedModuloWrites);
        _pointerA = p.Value(_pointerA);
        _pointerB = p.Value(_pointerB);
        _pointerC = p.Value(_pointerC);
        _pointerD = p.Value(_pointerD);
        _firstWordMask = p.Value(_firstWordMask);
        _lastWordMask = p.Value(_lastWordMask);
        _dataA = p.Value(_dataA);
        _dataB = p.Value(_dataB);
        _dataC = p.Value(_dataC);
        _previousA = p.Value(_previousA);
        _previousB = p.Value(_previousB);
        _shiftedAreaB = p.Value(_shiftedAreaB);
        _areaResult = p.Value(_areaResult);
        _areaResultCycle = p.Value(_areaResultCycle);
        _areaChannelsChanged = p.Value(_areaChannelsChanged);
        _areaRequestedChannels = p.Value(_areaRequestedChannels);
        _areaUsesLiveStages = p.Value(_areaUsesLiveStages);
        _areaStages = p.Value(_areaStages);
        _areaSkipB = p.Value(_areaSkipB);
        _areaSkipY = p.Value(_areaSkipY);
        _areaDestinationDelay = p.Value(_areaDestinationDelay);
        _areaDestinationArmed = p.Value(_areaDestinationArmed);
        _areaRemainingDrainSlots = p.Value(_areaRemainingDrainSlots);
        _areaRetainedDestination = p.Value(_areaRetainedDestination);
        _pendingAreaWord = p.Value(_pendingAreaWord);
        _pendingAreaModuloEnabled = p.Value(_pendingAreaModuloEnabled);
        _destinationX = p.Value(_destinationX);
        _areaDrainCycle = p.Value(_areaDrainCycle);
        _areaCompletionCycle = p.Value(_areaCompletionCycle);
        _hasPendingOutput = p.Value(_hasPendingOutput);
        _pendingUsesBus = p.Value(_pendingUsesBus);
        _pendingChannel = p.Value(_pendingChannel);
        _pendingAddress = p.Value(_pendingAddress);
        _pendingAreaModulo = p.Value(_pendingAreaModulo);
        _pendingWriteValue = p.Value(_pendingWriteValue);
        _pendingOutputCycle = p.Value(_pendingOutputCycle);
        _deferredStart = p.Value(_deferredStart);
        _deferredWidth = p.Value(_deferredWidth);
        _deferredHeight = p.Value(_deferredHeight);
        _startCycle = p.Value(_startCycle);
        NextCycle = p.Value(NextCycle);
        LastAcceptedInputCycle = p.Value(LastAcceptedInputCycle);
        LastBusOutputCycle = p.Value(LastBusOutputCycle);
        LastCompletionCycle = p.Value(LastCompletionCycle);
        LastTerminationCycle = p.Value(LastTerminationCycle);
    }
}

internal sealed partial class LightweightSpriteDma
{
    internal void Transfer(LightweightStatePort p)
    {
        p.Match(_addressMask);
        p.Block(_pointers);
        foreach (ref var channel in _channels.AsSpan()) channel.Transfer(p);
        _nextInputCycle = p.Value(_nextInputCycle);
        _firstFieldInputCycle = p.Value(_firstFieldInputCycle);
        _enableOverlapInputCycle = p.Value(_enableOverlapInputCycle);
        _unallocatedOutputCycle = p.Value(_unallocatedOutputCycle);
        _unallocatedChannel = p.Value(_unallocatedChannel);
        _hasPendingOutput = p.Value(_hasPendingOutput);
        _pendingChannel = p.Value(_pendingChannel);
        _pendingPurpose = p.Value(_pendingPurpose);
        _pendingAddress = p.Value(_pendingAddress);
        _pendingFetchMode = p.Value(_pendingFetchMode);
        _fetchMode = p.Value(_fetchMode);
        _nextFetchMode = p.Value(_nextFetchMode);
        _scanDouble = p.Value(_scanDouble);
        _nextScanDouble = p.Value(_nextScanDouble);
        _fetchModeCycle = p.Value(_fetchModeCycle);
        _pendingOutputCycle = p.Value(_pendingOutputCycle);
        _beamHeld = p.Value(_beamHeld);
        _beamOffset = p.Value(_beamOffset);
        NextCycle = p.Value(NextCycle);
        LastInputCycle = p.Value(LastInputCycle);
        LastOutputCycle = p.Value(LastOutputCycle);
        LastChannel = p.Value(LastChannel);
        LastWord = p.Value(LastWord);
        LastAddress = p.Value(LastAddress);
    }

    private partial struct ChannelState
    {
        internal void Transfer(LightweightStatePort p)
        {
            Pos = p.Value(Pos);
            Ctl = p.Value(Ctl);
            DataA = p.Value(DataA);
            DataB = p.Value(DataB);
            ControlPairRaster = p.Value(ControlPairRaster);
            Active = p.Value(Active);
        }
    }
}

internal sealed partial class LightweightSprites
{
    internal void Transfer(LightweightStatePort p)
    {
        p.Match(_aga);
        foreach (ref var channel in _agaChannels.AsSpan()) channel.Transfer(p);
        p.Block(_agaCollisionMatches);
        _agaCollisionControl = p.Value(_agaCollisionControl);
        _agaBanks = p.Value(_agaBanks);
        _agaStep = p.Value(_agaStep);
        _agaSpriteShiftMask = p.Value(_agaSpriteShiftMask);
        _agaScanDouble = p.Value(_agaScanDouble);
        _agaPendingPayload = p.Value(_agaPendingPayload);
        foreach (ref var channel in _channels.AsSpan()) channel.Transfer(p);
        _armedMask = p.Value(_armedMask);
        _lineArmedMask = p.Value(_lineArmedMask);
        _upcomingMask = p.Value(_upcomingMask);
        _shiftingMask = p.Value(_shiftingMask);
        _latchedAttachedMask = p.Value(_latchedAttachedMask);
        _dirtyMask = p.Value(_dirtyMask);
        _outputLine = p.Value(_outputLine);
        _lastOutputX = p.Value(_lastOutputX);
        _nextStart = p.Value(_nextStart);
        _pendingOffset = p.Value(_pendingOffset);
        _pendingValue = p.Value(_pendingValue);
        _pendingSprite = p.Value(_pendingSprite);
        _pendingKind = p.Value(_pendingKind);
        _pendingInputCycle = p.Value(_pendingInputCycle);
        _collisionData = p.Value(_collisionData);
        _collisionControl = p.Value(_collisionControl);
        _collisionDual = p.Value(_collisionDual);
        _collisionPlanesEnabled = p.Value(_collisionPlanesEnabled);
        _collisionTailLine = p.Value(_collisionTailLine);
        _collisionSpriteEnable = p.Value(_collisionSpriteEnable);
        p.Block(_collisionMatches);
        NextCycle = p.Value(NextCycle);
        LastRegisterInputCycle = p.Value(LastRegisterInputCycle);
        p.Match(_ecsDenise);
        _superHires = p.Value(_superHires);
    }

    private partial struct AgaChannel
    {
        internal void Transfer(LightweightStatePort p)
        {
            DataA = p.Value(DataA);
            DataB = p.Value(DataB);
            ShiftA = p.Value(ShiftA);
            ShiftB = p.Value(ShiftB);
            Start = p.Value(Start);
            Step = p.Value(Step);
            NextIndex = p.Value(NextIndex);
            Pixel = p.Value(Pixel);
        }
    }

    private partial struct SpriteChannel
    {
        internal void Transfer(LightweightStatePort p)
        {
            Pos = p.Value(Pos);
            Ctl = p.Value(Ctl);
            DataA = p.Value(DataA);
            DataB = p.Value(DataB);
            ShiftA = p.Value(ShiftA);
            ShiftB = p.Value(ShiftB);
            Remaining = p.Value(Remaining);
        }
    }
}

internal sealed partial class LightweightVideo
{
    internal void Transfer(LightweightStatePort p, bool preview = false)
    {
        p.Match(_aga);
        p.Match(_outputScale switch { 4 => 0, 2 => 1, _ => 2 });
        p.Block(_agaPalette);
        p.Block(_agaHigh);
        p.Block(_agaLow);
        p.Block(_agaData);
        p.Block(_agaIntermediate);
        p.Block(_agaShift);
        p.Block(_agaDualPixels);
        _agaPendingData = p.Value(_agaPendingData);
        _agaDataCopyPending = p.Value(_agaDataCopyPending);
        _agaPendingBits = p.Value(_agaPendingBits);
        _agaBits = p.Value(_agaBits);
        _agaShiftMask = p.Value(_agaShiftMask);
        _agaBplcon4 = p.Value(_agaBplcon4);
        _agaFmode = p.Value(_agaFmode);
        _agaOddReloadDelay = p.Value(_agaOddReloadDelay);
        _agaEvenReloadDelay = p.Value(_agaEvenReloadDelay);
        _agaOddShiftPhase = p.Value(_agaOddShiftPhase);
        _agaEvenShiftPhase = p.Value(_agaEvenShiftPhase);
        _agaOutputCode = p.Value(_agaOutputCode);
        p.Match(_outputScale);
        p.Block(_dataLatches);
        p.Block(_intermediate);
        _pixelShiftersLow = p.Value(_pixelShiftersLow);
        _pixelShiftersHigh = p.Value(_pixelShiftersHigh);
        p.Block(_palette);
        if (!preview)
        {
            _completed = p.Buffer(_completed, 16 * 1024 * 1024);
            _rendering = p.Buffer(_rendering, 16 * 1024 * 1024);
        }
        _effectiveBplcon0 = p.Value(_effectiveBplcon0);
        _effectiveBplcon1 = p.Value(_effectiveBplcon1);
        _effectiveScrolls = p.Value(_effectiveScrolls);
        _hamColor = p.Value(_hamColor);
        _effectiveSpritePlayfieldPlacement = p.Value(_effectiveSpritePlayfieldPlacement);
        _effectiveBplcon2 = p.Value(_effectiveBplcon2);
        _lowResColorMode = p.Value(_lowResColorMode);
        p.Block(_dualPlayfieldPixels);
        _effectiveDiwStart = p.Value(_effectiveDiwStart);
        _effectiveDiwStop = p.Value(_effectiveDiwStop);
        _effectivePlaneCount = p.Value(_effectivePlaneCount);
        _effectivePlaneMask = p.Value(_effectivePlaneMask);
        _effectivePlanePairMask = p.Value(_effectivePlanePairMask);
        _horizontalWindowStart = p.Value(_horizontalWindowStart);
        _horizontalWindowStop = p.Value(_horizontalWindowStop);
        _verticalWindowStart = p.Value(_verticalWindowStart);
        _verticalWindowStop = p.Value(_verticalWindowStop);
        _pendingControlValue = p.Value(_pendingControlValue);
        _pendingControlOffset = p.Value(_pendingControlOffset);
        _pendingControlCycle = p.Value(_pendingControlCycle);
        _pendingDataValue = p.Value(_pendingDataValue);
        _pendingDataPlane = p.Value(_pendingDataPlane);
        _pendingDataCycle = p.Value(_pendingDataCycle);
        _pendingReloadParity = p.Value(_pendingReloadParity);
        _spriteOutputEnableLine = p.Value(_spriteOutputEnableLine);
        _renderLine = p.Value(_renderLine);
        _renderX = p.Value(_renderX);
        _renderIndex = p.Value(_renderIndex);
        _renderLineVerticallyBlanked = p.Value(_renderLineVerticallyBlanked);
        _renderLineVerticallyInWindow = p.Value(_renderLineVerticallyInWindow);
        _renderLineSpriteOutputEnabled = p.Value(_renderLineSpriteOutputEnabled);
        _renderCursorInitialized = p.Value(_renderCursorInitialized);
        _active = p.Value(_active);
        FramebufferWidth = p.Value(FramebufferWidth);
        FramebufferHeight = p.Value(FramebufferHeight);
        NextCycle = p.Value(NextCycle);
        UnsupportedActiveFeature = p.Text(UnsupportedActiveFeature);
        p.Match(_ecsAgnus);
        p.Match(_ecsDenise);
        p.Match(_ecsDisplay);
        p.Block(_ecsColors);
        _ecsBplcon2 = p.Value(_ecsBplcon2);
        _ecsBplcon3 = p.Value(_ecsBplcon3);
        _ecsDiwHigh = p.Value(_ecsDiwHigh);
        _ecsDiwHighValid = p.Value(_ecsDiwHighValid);
        _ecsLineClocks = p.Value(_ecsLineClocks);
        _ecsHeight = p.Value(_ecsHeight);
        p.Match(_initialEcsLineClocks);
        p.Match(_initialEcsHeight);
        _externalBlank = p.Value(_externalBlank);
        _ecsHorizontalStrobeMasked = p.Value(_ecsHorizontalStrobeMasked);
        _ecsHorizontalWindowOpen = p.Value(_ecsHorizontalWindowOpen);
        _ecsHorizontalWindowOffset = p.Value(_ecsHorizontalWindowOffset);
        LightweightStatePort.Check(FramebufferWidth > 0 && FramebufferHeight > 0 &&
            (long)FramebufferWidth * FramebufferHeight == _completed.Length &&
            (uint)_renderIndex <= (uint)_rendering.Length);
    }
}
