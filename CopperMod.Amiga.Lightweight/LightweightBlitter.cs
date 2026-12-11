using System.Numerics;
using System.Runtime.CompilerServices;

namespace CopperMod.Amiga.Lightweight;

/// <summary>
/// Compact blitter sequencer. Control inputs and their following physical
/// output phases are kept separate; only enabled channels own the Chip-RAM
/// bus.
/// </summary>
internal sealed class LightweightBlitter
{
    private enum AreaChannel : byte
    {
        Idle,
        A,
        B,
        C,
        D
    }

    private const byte AreaStageA = 1;
    private const byte AreaStageB = 2;
    private const byte AreaStageX = 4;
    private const byte AreaStageY = 8;
    private const byte AreaDestinationInput = 1;
    private const byte AreaDestinationSecondClock = 4;
    private const int LiveAreaDrainSlots = 4;

    private const ushort DmaconMaster = 0x0200;
    private const ushort DmaconBlitter = 0x0040;
    private const ushort DmaconNasty = 0x0400;
    private const ushort Bltcon1LineMode = 0x0001;
    private const ushort Bltcon1SingleDot = 0x0002;
    private const ushort Bltcon1LineAul = 0x0004;
    private const ushort Bltcon1LineSul = 0x0008;
    private const ushort Bltcon1LineSud = 0x0010;
    private const ushort Bltcon1LineSign = 0x0040;
    private const ushort Bltcon1Descending = 0x0002;
    private const ushort Bltcon1FillCarryIn = 0x0004;
    private const ushort Bltcon1InclusiveFill = 0x0008;
    private const ushort Bltcon1ExclusiveFill = 0x0010;
    private readonly uint _addressMask;
    private readonly bool _alice;

    internal LightweightBlitter(uint addressMask, bool alice)
    {
        _addressMask = addressMask;
        _alice = alice;
    }
    private const int NiceWaitBeforeYield = 2 * LightweightClock.CpuCyclesPerColorClock;

    private bool _active;
    private bool _beamStopped;
    private bool _dmaEnabled;
    private bool _busy;
    private long _cpuBusyClearCycle = long.MinValue;
    private bool _zero;
    private bool _useA;
    private bool _useB;
    private bool _useC;
    private bool _useD;
    private bool _disableOutput;
    private bool _bOnly;
    private bool _requiresDma;
    private bool _lineMode;
    private bool _wideLineWithoutChannels;
    private bool _lineDraw;
    private bool _lineSingleDot;
    private bool _lineSud;
    private bool _lineSul;
    private bool _lineAul;
    private bool _lineSign;
    private bool _descending;
    private bool _pendingDescending;
    private long _directionVisibilityCycle;
    private bool _fillEnabled;
    private bool _fillExclusive;
    private bool _fillCarryInitial;
    private bool _fillCarry;
    private bool _fillIdleFollowsDestination;
    private bool _effectiveNasty;
    private bool _pendingNasty;
    private long _nastyVisibilityCycle;
    private long _dmaEnableVisibilityCycle;
    private long _areaRestartCycle;
    private ushort _areaRestartWidth;
    private ushort _areaRestartHeight;
    private bool _cpuRequestPending;
    private bool _aliceInterruptPending;
    private bool _cpuStealInhibited;
    private long _cpuRequestCandidateCycle;
    private long _niceYieldCycle;
    private int _startupRemaining;
    private bool _aliceAreaReloadDelayed;
    private bool _aliceReloadAfterDestinationWrite;
    private int _phaseIndex;
    private int _phaseCount;
    private int _widthWords;
    private int _height;
    private int _wordX;
    private int _rowY;
    private int _lineIndex;
    private int _lineLength;
    private int _lineBit;
    private int _lineY;
    private int _lineLastDrawnY;
    private short _lineError;
    private int _lineSourceRowStride;
    private byte _minterm;
    private int _shiftA;
    private int _shiftB;
    private short _moduloA;
    private short _moduloB;
    private short _moduloC;
    private short _moduloD;
    [InlineArray(4)] private struct ModuloVisibilityCycles { private long _first; }
    private ModuloVisibilityCycles _moduloVisibilityCycles;
    private uint _delayedModuloWrites;
    private uint _pointerA;
    private uint _pointerB;
    private uint _pointerC;
    private uint _pointerD;
    private ushort _firstWordMask;
    private ushort _lastWordMask;
    private ushort _dataA;
    private ushort _dataB;
    private ushort _dataC;
    private ushort _previousA;
    private ushort _previousB;
    private ushort _shiftedAreaB;
    private ushort _areaResult;
    private long _areaResultCycle;
    private bool _areaChannelsChanged;
    private byte _areaRequestedChannels;
    private bool _areaUsesLiveStages;
    private byte _areaStages;
    private bool _areaSkipB;
    private bool _areaSkipY;
    private byte _areaDestinationDelay;
    private bool _areaDestinationArmed;
    private sbyte _areaRemainingDrainSlots;
    private bool _areaRetainedDestination;
    private bool _pendingAreaWord;
    private bool _pendingAreaModuloEnabled;
    private int _destinationX;
    private long _areaDrainCycle;
    private long _areaCompletionCycle;
    private bool _hasPendingOutput;
    private bool _pendingUsesBus;
    private AreaChannel _pendingChannel;
    private uint _pendingAddress;
    private short _pendingAreaModulo;
    private ushort _pendingWriteValue;
    private long _pendingOutputCycle;
    private bool _deferredStart;
    private int _deferredWidth, _deferredHeight;
    private long _startCycle;

    internal long NextCycle { get; private set; } = long.MaxValue;
    internal long PendingOutputCycle => _hasPendingOutput
        ? _pendingOutputCycle
        : long.MaxValue;
    internal long LastAcceptedInputCycle { get; private set; } = long.MinValue;
    internal long LastBusOutputCycle { get; private set; } = long.MinValue;
    internal long LastCompletionCycle { get; private set; } = long.MinValue;
    internal long LastTerminationCycle { get; private set; } = long.MinValue;
    internal bool Busy => _busy;
    internal bool Zero => _zero;
    internal bool Active => _active;
    internal bool EffectiveNasty => _effectiveNasty;
    internal ushort ReadStatusBits(long cycle)
        => (ushort)(((_busy || cycle < _cpuBusyClearCycle) ? 0x4000 : 0) |
            (_zero ? 0x2000 : 0));

    internal void Reset()
    {
        _areaRemainingDrainSlots = -1;
        _areaRetainedDestination = false;
        _active = false;
        _beamStopped = false;
        _dmaEnabled = false;
        _busy = false;
        _cpuBusyClearCycle = long.MinValue;
        _zero = true;
        _useA = false;
        _useB = false;
        _useC = false;
        _useD = false;
        _bOnly = false;
        _requiresDma = false;
        _lineMode = false;
        _wideLineWithoutChannels = false;
        _lineDraw = false;
        _lineSingleDot = false;
        _lineSud = false;
        _lineSul = false;
        _lineAul = false;
        _lineSign = false;
        _descending = false;
        _pendingDescending = false;
        _directionVisibilityCycle = long.MaxValue;
        _fillEnabled = false;
        _fillExclusive = false;
        _fillCarryInitial = false;
        _fillCarry = false;
        _fillIdleFollowsDestination = false;
        _effectiveNasty = false;
        _pendingNasty = false;
        _nastyVisibilityCycle = long.MaxValue;
        _dmaEnableVisibilityCycle = long.MaxValue;
        _areaRestartCycle = long.MaxValue;
        _cpuRequestPending = false;
        _aliceInterruptPending = false;
        _cpuStealInhibited = false;
        _cpuRequestCandidateCycle = long.MaxValue;
        _niceYieldCycle = long.MaxValue;
        _startupRemaining = 0;
        _aliceAreaReloadDelayed = false;
        _aliceReloadAfterDestinationWrite = false;
        _phaseIndex = 0;
        _phaseCount = 0;
        _widthWords = 0;
        _height = 0;
        _wordX = 0;
        _rowY = 0;
        _lineIndex = 0;
        _lineLength = 0;
        _lineBit = 0;
        _lineY = 0;
        _lineLastDrawnY = int.MinValue;
        _lineError = 0;
        _lineSourceRowStride = 0;
        _minterm = 0;
        _shiftA = 0;
        _shiftB = 0;
        _moduloA = 0;
        _moduloB = 0;
        _moduloC = 0;
        _moduloD = 0;
        _delayedModuloWrites = 0;
        _pointerA = 0;
        _pointerB = 0;
        _pointerC = 0;
        _pointerD = 0;
        _firstWordMask = 0;
        _lastWordMask = 0;
        _dataA = 0;
        _dataB = 0;
        _dataC = 0;
        _previousA = 0;
        _previousB = 0;
        _shiftedAreaB = 0;
        _areaResultCycle = long.MinValue;
        _areaChannelsChanged = false;
        _areaUsesLiveStages = false;
        _destinationX = 0;
        _areaDrainCycle = long.MaxValue;
        _areaCompletionCycle = long.MaxValue;
        _hasPendingOutput = false;
        _pendingUsesBus = false;
        _pendingChannel = default;
        _pendingAddress = 0;
        _pendingWriteValue = 0;
        _pendingOutputCycle = long.MaxValue;
        _deferredStart = false;
        _deferredWidth = _deferredHeight = 0;
        _startCycle = long.MinValue;
        NextCycle = long.MaxValue;
        LastAcceptedInputCycle = long.MinValue;
        LastBusOutputCycle = long.MinValue;
        LastCompletionCycle = long.MinValue;
        LastTerminationCycle = long.MinValue;
    }

    internal void OnDmaconChanged(
        ushort previous,
        ushort current,
        long cycle,
        LightweightA500Machine machine,
        bool fromCopper)
    {
        var dmaEnabled = IsDmaEnabled(current);
        if (IsDmaEnabled(previous) != dmaEnabled)
        {
            if (_active && !machine.IsEcsAgnus)
            {
                // The accepted input retains the old OCS DMA enable.
                _dmaEnableVisibilityCycle = _dmaEnabled == dmaEnabled ? long.MaxValue :
                    cycle + (fromCopper ? 1 : 2) * LightweightClock.CpuCyclesPerColorClock;
            }
            else
            {
                _dmaEnableVisibilityCycle = long.MaxValue;
                _dmaEnabled = dmaEnabled;
            }
        }
        if (((previous ^ current) & DmaconNasty) != 0)
        {
            _pendingNasty = (current & DmaconNasty) != 0;
            _nastyVisibilityCycle =
                cycle + (2 * LightweightClock.CpuCyclesPerColorClock);
            Publish(_nastyVisibilityCycle);
        }

        if (_active && _dmaEnabled)
        {
            Publish(NextCckAfter(cycle));
        }

        RefreshNextCycle(cycle, machine);
    }

    internal void OnRegisterWrite(
        ushort offset,
        ushort value,
        long cycle,
        LightweightA500Machine machine,
        bool fromCopper)
    {
        if (offset != LightweightRegisters.Bltsize &&
            !(machine.IsEcsAgnus && offset == LightweightRegisters.Bltsizh))
        {
            // Area DMA pointers are live registers, not a snapshot at BLTSIZE.
            // Keep any already accepted bus output's address/value intact.
            // Active line-mode reprogramming remains outside this correction.
            if (_active && !_lineMode)
            {
                switch (offset)
                {
                    case LightweightRegisters.Bltapth:
                    case LightweightRegisters.Bltapth + 2:
                        _pointerA = machine.GetBlitterPointer(LightweightRegisters.Bltapth);
                        break;
                    case LightweightRegisters.Bltbpth:
                    case LightweightRegisters.Bltbpth + 2:
                        _pointerB = machine.GetBlitterPointer(LightweightRegisters.Bltbpth);
                        break;
                    case LightweightRegisters.Bltcpth:
                    case LightweightRegisters.Bltcpth + 2:
                        _pointerC = machine.GetBlitterPointer(LightweightRegisters.Bltcpth);
                        break;
                    case LightweightRegisters.Bltdpth:
                    case LightweightRegisters.Bltdpth + 2:
                        _pointerD = machine.GetBlitterPointer(LightweightRegisters.Bltdpth);
                        break;
                }
            }
            return;
        }

        var combinedSize = offset == LightweightRegisters.Bltsize;
        var width = combinedSize ? value & 63 : value & 2047;
        var height = machine.GetCustomRegister(LightweightRegisters.Bltsizv) & 32767;
        if (width == 0) width = combinedSize ? 64 : 2048;
        if (height == 0) height = 32768;
        if (_active && !LiveAreaPulseLost)
        {
            // Reload the area counters without discarding the live shifter.
            var aliceAreaCopy = _alice &&
                !_areaChannelsChanged && _useA && !_useB && !_useC && _useD;
            if (_busy && !_lineMode && (aliceAreaCopy || (!machine.IsEcsAgnus && _areaUsesLiveStages)) &&
                !_fillEnabled &&
                (machine.GetCustomRegister(LightweightRegisters.Bltcon1) & Bltcon1LineMode) == 0)
            {
                _deferredStart = false;
                if (fromCopper || aliceAreaCopy)
                {
                    // A Copper MOVE reaches Alice during the current CCK.
                    // A CPU write reaches the area sequencer on the next CCK.
                    _areaRestartWidth = (ushort)width;
                    _areaRestartHeight = (ushort)height;
                    _areaRestartCycle = aliceAreaCopy && fromCopper ? cycle : NextCckAfter(cycle);
                    Publish(_areaRestartCycle);
                }
                else
                {
                    ReloadLiveAreaSize(width, height);
                    Publish(NextCckAfter(cycle));
                }
                return;
            }
            // Keep the alternating D-only phases and any accepted transfer.
            // The current result does not advance the reset word counter.
            // The second retained D write receives the first row modulo.
            if (!machine.IsEcsAgnus && _busy && !_lineMode &&
                !_areaUsesLiveStages && !_areaChannelsChanged && _areaResultCycle != long.MinValue &&
                !_useA && !_useB && !_useC && _useD && !_fillEnabled &&
                (machine.GetCustomRegister(LightweightRegisters.Bltcon1) & Bltcon1LineMode) == 0)
            {
                _widthWords = width;
                _height = height;
                _rowY = 0;
                _wordX = -1;
                _destinationX = width - 2;
                _zero = true;
                return;
            }
            _deferredStart = true;
            _deferredWidth = width;
            _deferredHeight = height;
            return;
        }

        Start(width, height, cycle, machine);
    }

    private void ReloadLiveAreaSize(int width, int height, bool delayedAliceReload = false)
    {
        // A retained X-stage word still reaches the input shift latch.
        if (_alice)
            _previousA = !delayedAliceReload && (_areaStages & AreaStageX) != 0
                ? MaskAreaSourceA()
                : (ushort)0;
        _widthWords = width;
        _height = height;
        _rowY = 0;
        _wordX = 0;
        _areaCompletionCycle = long.MaxValue;
        _aliceAreaReloadDelayed = delayedAliceReload;
        _areaRemainingDrainSlots = -1;
        _startupRemaining = _alice && !delayedAliceReload ? 1 : 2;
    }

    internal void WriteAreaControl0(ushort control, bool lowOnly, long cycle)
    {
        if (_active && !_lineMode)
        {
            // The next calculation sees the new control bits. A completed
            // result is still held for the destination slot.
            _minterm = (byte)control;
            if (!lowOnly)
            {
                _shiftA = control >> 12;
                _fillCarry = _fillCarryInitial;
                var channels = (byte)((control >> 8) & 15);
                if (channels != _areaRequestedChannels)
                {
                    _areaChannelsChanged |= !_useD || _areaUsesLiveStages ||
                        ((channels ^ _areaRequestedChannels) & 7) != 0;
                    _areaRequestedChannels = channels;
                    // A always has a stage. A-only changes to a fixed destination
                    // sequence need only change whether it reads Chip RAM.
                    if (!_areaChannelsChanged)
                    {
                        _useA = (channels & 8) != 0;
                    }
                    else if (!_beamStopped)
                    {
                        Publish(NextCckAfter(cycle));
                    }
                }
            }
        }
    }

    internal void WriteAreaControl1(ushort control, long cycle)
    {
        if (_active && !_lineMode)
        {
            _shiftB = control >> 12;
            _fillCarryInitial = (control & Bltcon1FillCarryIn) != 0;
            _fillCarry = _fillCarryInitial;
            var descending = (control & Bltcon1Descending) != 0;
            if (descending != _pendingDescending)
            {
                _pendingDescending = descending;
                _directionVisibilityCycle = descending == _descending
                    ? long.MaxValue : NextCckAfter(cycle);
                Publish(_directionVisibilityCycle);
            }
        }
    }

    internal void WriteSourceData(ushort offset, ushort value, LightweightA500Machine machine)
    {
        if (offset == LightweightRegisters.Bltbdat)
        {
            // B shifts on load. Keep the held word even when no B DMA
            // is scheduled for the next area calculation.
            var control = machine.GetCustomRegister(LightweightRegisters.Bltcon1);
            _shiftedAreaB = ShiftSource(value, ref _previousB, control >> 12,
                (control & Bltcon1Descending) != 0);
        }
        else if (_active && !_lineMode)
        {
            if (offset == LightweightRegisters.Bltadat) _dataA = value;
            else _dataC = value;
        }
    }

    internal void WriteAreaModulo(
        ushort offset,
        ushort value,
        long cycle,
        bool fromCopper,
        LightweightA500Machine machine)
    {
        if (!_active || _lineMode)
        {
            return;
        }

        // The register file still contains the preceding write. Settle any
        // visible value before the write replaces it.
        var stalled = _beamStopped || !_dmaEnabled;
        ApplyDelayedAreaModulos(cycle, stalled, machine);
        var index = (offset - LightweightRegisters.Bltcmod) >> 1;
        var bit = 1u << index;
        if (fromCopper && !stalled)
        {
            // Two full address clocks use the old value after a Copper MOVE.
            _moduloVisibilityCycles[index] = LightweightBusArbiter.AlignToSlot(
                cycle + 3 * LightweightClock.CpuCyclesPerColorClock);
            _delayedModuloWrites |= bit;
        }
        else
        {
            SetAreaModulo(offset, value);
            _delayedModuloWrites &= ~bit;
        }
    }

    private void ApplyDelayedAreaModulos(long cycle, bool stalled, LightweightA500Machine machine)
    {
        for (var writes = _delayedModuloWrites; writes != 0; writes &= writes - 1)
        {
            var index = BitOperations.TrailingZeroCount(writes);
            if (stalled || cycle >= _moduloVisibilityCycles[index])
            {
                var offset = (ushort)(LightweightRegisters.Bltcmod + index * 2);
                SetAreaModulo(offset, machine.GetCustomRegister(offset));
                _delayedModuloWrites &= ~(1u << index);
            }
        }
    }

    private void SetAreaModulo(ushort offset, ushort value)
    {
        var modulo = unchecked((short)value);
        switch (offset)
        {
            case LightweightRegisters.Bltamod: _moduloA = modulo; break;
            case LightweightRegisters.Bltbmod: _moduloB = modulo; break;
            case LightweightRegisters.Bltcmod: _moduloC = modulo; break;
            case LightweightRegisters.Bltdmod: _moduloD = modulo; break;
        }
    }

    internal bool HasCpuRequestAt(long cycle)
        => _cpuRequestPending && cycle == _cpuRequestCandidateCycle;

    internal void BeginCpuRequest(long candidateCycle)
    {
        _cpuRequestPending = true;
        _cpuRequestCandidateCycle = candidateCycle;
        _niceYieldCycle = candidateCycle + NiceWaitBeforeYield;
        // The motherboard gates the next CPU blitter steal with Alice's
        // interrupt output, leaving the final D transfer eligible.
        _cpuStealInhibited = _aliceInterruptPending;
        _aliceInterruptPending = false;
    }

    internal void UpdateCpuRequestCandidate(long candidateCycle)
        => _cpuRequestCandidateCycle = candidateCycle;

    internal void EndCpuRequest()
    {
        _cpuRequestPending = false;
        _cpuRequestCandidateCycle = long.MaxValue;
        _niceYieldCycle = long.MaxValue;
        _cpuStealInhibited = false;
    }

    internal void OnBeamSyncChanged(long cycle, LightweightA500Machine machine)
    {
        _beamStopped = !machine.BeamSyncRunning;
        NextCycle = long.MaxValue;
        RefreshNextCycle(cycle, machine);
    }

    internal void Step(long cycle, LightweightA500Machine machine)
    {
        System.Diagnostics.Debug.Assert(
            cycle == NextCycle,
            "Blitter must advance at its published CCK.");

        if (_dmaEnableVisibilityCycle <= cycle)
        {
            _dmaEnableVisibilityCycle = long.MaxValue;
            _dmaEnabled = IsDmaEnabled(machine.Dmacon);
        }

        if (_nastyVisibilityCycle <= cycle)
        {
            var changed = _effectiveNasty != _pendingNasty;
            _effectiveNasty = _pendingNasty;
            _nastyVisibilityCycle = long.MaxValue;
            if (changed && !_effectiveNasty && _cpuRequestPending)
            {
                _niceYieldCycle = Math.Max(_niceYieldCycle, cycle + NiceWaitBeforeYield);
            }
        }

        if (_areaCompletionCycle == cycle)
        {
            _areaCompletionCycle = long.MaxValue;
            PublishMainCompletion(cycle, machine);
        }

        var ownedBusThisCycle = false;
        if (_hasPendingOutput && _pendingOutputCycle == cycle)
        {
            ownedBusThisCycle = _pendingUsesBus;
            CompleteOutput(cycle, machine);
        }

        // The accepted transfer retires before the next direction is visible.
        if (_directionVisibilityCycle == cycle)
        {
            _descending = _pendingDescending;
            _directionVisibilityCycle = long.MaxValue;
        }

        if (_areaRestartCycle == cycle)
        {
            _areaRestartCycle = long.MaxValue;
            var width = _areaRestartWidth;
            var height = _areaRestartHeight;
            if (_active && (_areaUsesLiveStages || _alice))
            {
                if (!_areaUsesLiveStages) BeginLiveAreaStages(cycle);
                // A D transfer at the reset boundary can leave another old result
                // in the latch. A waiting CPU request keeps the reset row counter visible.
                _aliceReloadAfterDestinationWrite = _alice && ownedBusThisCycle &&
                    _pendingChannel == AreaChannel.D && _areaStages == AreaStageA;
                if (_alice && _startupRemaining == 0 && _areaStages == AreaStageA &&
                    _areaDestinationArmed && !_hasPendingOutput && _dmaEnabled &&
                    machine.CanBlitterAdvanceControl(cycle) &&
                    !ShouldYieldToCpu(cycle, machine, ownedBusThisCycle))
                {
                    TryAcceptLiveAreaPhase(cycle, machine, ownedBusThisCycle);
                    ReloadLiveAreaSize(width, height, delayedAliceReload: true);
                }
                else
                {
                    // A source retiring on this CCK or held in X by a stall
                    // reaches D after the new counters have been reset.
                    var sourceRetired = ownedBusThisCycle && _pendingChannel == AreaChannel.A;
                    var delayedAliceReload = _alice && (_areaStages & AreaStageX) != 0 &&
                        (sourceRetired || _hasPendingOutput || !_dmaEnabled || !machine.CanBlitterAdvanceControl(cycle) ||
                            ShouldYieldToCpu(cycle, machine, ownedBusThisCycle));
                    ReloadLiveAreaSize(width, height, delayedAliceReload);
                }
            }
            else
                Start(width, height, cycle, machine);
        }

        if (!_beamStopped && _active && !_hasPendingOutput && _startCycle != cycle &&
            CanClockBlitter())
        {
            if (_startupRemaining != 0)
            {
                AdvanceStartup(cycle, machine, ownedBusThisCycle);
            }
            else
            {
                TryAcceptPhase(cycle, machine, ownedBusThisCycle);
            }
        }

        NextCycle = long.MaxValue;
        RefreshNextCycle(cycle, machine);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal bool OwnsPendingOutputSlot(long cycle)
        => _hasPendingOutput && _pendingUsesBus && _pendingOutputCycle == cycle;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal bool OwnsOutputSlot(long cycle)
        => (_hasPendingOutput && _pendingUsesBus &&
                _pendingOutputCycle == cycle) ||
            LastBusOutputCycle == cycle;

    private void Start(
        int width, int height,
        long cycle,
        LightweightA500Machine machine)
    {
        var bltcon0 = machine.GetCustomRegister(LightweightRegisters.Bltcon0);
        var bltcon1 = machine.GetCustomRegister(LightweightRegisters.Bltcon1);
        _disableOutput = machine.IsEcsAgnus && (bltcon1 & 0x0080) != 0;
        _lineMode = (bltcon1 & Bltcon1LineMode) != 0;
        _useA = (bltcon0 & 0x0800) != 0;
        _useB = (bltcon0 & 0x0400) != 0;
        _useC = (bltcon0 & 0x0200) != 0;
        _useD = (bltcon0 & 0x0100) != 0;
        _areaRequestedChannels = (byte)((bltcon0 >> 8) & 15);
        _wideLineWithoutChannels = _lineMode && width > 2 && _areaRequestedChannels == 0;
        _descending = !_lineMode && (bltcon1 & Bltcon1Descending) != 0;
        _pendingDescending = _descending;
        _directionVisibilityCycle = long.MaxValue;
        _fillEnabled = !_lineMode &&
            (bltcon1 & (Bltcon1InclusiveFill | Bltcon1ExclusiveFill)) != 0;
        _fillExclusive = !_lineMode &&
            (bltcon1 & Bltcon1ExclusiveFill) != 0;
        _fillCarryInitial = !_lineMode &&
            (bltcon1 & Bltcon1FillCarryIn) != 0;
        _fillCarry = _fillCarryInitial;
        _fillIdleFollowsDestination = _fillEnabled && _useD && !_useC;
        _bOnly = !_lineMode && !_useA && _useB && !_useC && !_useD &&
            !_fillEnabled;
        // Ordinary line transfers depend on C. Wide lines with no channels
        // still need the master and blitter DMA enables to clock their counters.
        _requiresDma = _lineMode
            ? _useC || _wideLineWithoutChannels
            : _useA || _useB || _useC || _useD;
        _widthWords = width;
        if (_lineMode && _widthWords != 2 && !_wideLineWithoutChannels)
        {
            machine.ReportUnsupportedFeature(
                "Line-mode BLTSIZE width is unsupported with this channel configuration");
        }
        _height = height;

        _minterm = (byte)bltcon0;
        _shiftA = bltcon0 >> 12;
        _shiftB = bltcon1 >> 12;
        _firstWordMask = machine.GetCustomRegister(LightweightRegisters.Bltafwm);
        _lastWordMask = machine.GetCustomRegister(LightweightRegisters.Bltalwm);
        _moduloA = unchecked((short)machine.GetCustomRegister(LightweightRegisters.Bltamod));
        _moduloB = unchecked((short)machine.GetCustomRegister(LightweightRegisters.Bltbmod));
        _moduloC = unchecked((short)machine.GetCustomRegister(LightweightRegisters.Bltcmod));
        _moduloD = unchecked((short)machine.GetCustomRegister(LightweightRegisters.Bltdmod));
        _delayedModuloWrites = 0;
        _pointerA = machine.GetBlitterPointer(LightweightRegisters.Bltapth);
        _pointerB = machine.GetBlitterPointer(LightweightRegisters.Bltbpth);
        _pointerC = machine.GetBlitterPointer(LightweightRegisters.Bltcpth);
        _pointerD = machine.GetBlitterPointer(LightweightRegisters.Bltdpth);
        _dataA = machine.GetCustomRegister(LightweightRegisters.Bltadat);
        _dataB = machine.GetCustomRegister(LightweightRegisters.Bltbdat);
        _dataC = machine.GetCustomRegister(LightweightRegisters.Bltcdat);
        _previousA = 0;
        _previousB = 0;
        _wordX = 0;
        _rowY = 0;
        _phaseIndex = 0;
        if (_lineMode)
        {
            StartLine(bltcon1, machine.IsEcsAgnus);
        }
        else
        {
            // The last shifter stage is bypassed when D is disabled.
            _phaseCount = 2 + (_useB ? 1 : 0) +
                (_useD && (_useC || _fillEnabled) ? 1 : 0);
            _startupRemaining = 3;
        }
        _areaResultCycle = long.MinValue;
        _areaChannelsChanged = false;
        _areaUsesLiveStages = false;
        _areaRemainingDrainSlots = -1;
        _areaRetainedDestination &= !_lineMode && _useD;
        if (!_areaRetainedDestination)
        {
            _areaDestinationDelay = 0;
            _areaDestinationArmed = false;
        }
        _destinationX = 0;
        _areaDrainCycle = long.MaxValue;
        _areaCompletionCycle = long.MaxValue;
        _hasPendingOutput = false;
        _pendingUsesBus = false;
        _pendingOutputCycle = long.MaxValue;
        _active = true;
        _busy = true;
        _zero = true;
        _aliceAreaReloadDelayed = false;
        _aliceReloadAfterDestinationWrite = false;
        _deferredStart = false;
        _areaRestartCycle = long.MaxValue;
        _startCycle = cycle;
        LastCompletionCycle = long.MinValue;
        LastTerminationCycle = long.MinValue;
        Publish(NextCckAfter(cycle));
    }

    private void StartLine(ushort bltcon1, bool ecsAgnus)
    {
        _lineIndex = 0;
        _lineLength = _height;
        _lineBit = _shiftA & 0x0F;
        _lineY = 0;
        _lineLastDrawnY = int.MinValue;
        _lineSingleDot = (bltcon1 & Bltcon1SingleDot) != 0;
        _lineSud = (bltcon1 & Bltcon1LineSud) != 0;
        _lineSul = (bltcon1 & Bltcon1LineSul) != 0;
        _lineAul = (bltcon1 & Bltcon1LineAul) != 0;
        _lineSign = (bltcon1 & Bltcon1LineSign) != 0;
        _lineError = unchecked((short)_pointerA);
        _moduloA = (short)(_moduloA & ~1);
        _moduloB = (short)(_moduloB & ~1);
        _lineSourceRowStride = _moduloC & ~1;
        // B-enabled lines split the two B reads around C and leave a free
        // clock after C and D. Ordinary lines retain four phases.
        // With all channels off, each horizontal count still clocks two
        // internal phases. The row update falls on the first of the last pair.
        _phaseCount = _wideLineWithoutChannels ? 2 * _widthWords : _useB ? 6 : 4;
        // Ordinary OCS and Alice lines read C five CCKs after BLTSIZE and
        // write D two CCKs later. Texture DMA uses its own startup sequence.
        var ordinaryAliceLine = _alice && _widthWords == 2 && _useC && !_useB;
        _startupRemaining = _useB || (ecsAgnus && !ordinaryAliceLine) ? 4 : 3;
        PrepareLinePixel();
    }

    private void AdvanceStartup(
        long cycle,
        LightweightA500Machine machine,
        bool ownedBusThisCycle)
    {
        // The live destination latch still clocks when startup input stalls.
        if (_areaUsesLiveStages)
        {
            TryAcceptPhase(cycle, machine, ownedBusThisCycle);
            return;
        }

        if (_areaRetainedDestination) AdvanceAreaDestinationLatch();

        // The startup counter waits for an available control slot, including
        // when a waiting CPU has earned the next output.
        if (!machine.CanBlitterAdvanceControl(cycle) ||
            ShouldYieldToCpu(cycle, machine, ownedBusThisCycle))
        {
            if (_delayedModuloWrites != 0) ApplyDelayedAreaModulos(cycle, stalled: true, machine);
            return;
        }

        _startupRemaining--;
        if (_areaRetainedDestination)
        {
            // The first available startup slot can drain the previous result
            // through the new D pointer before either source is read.
            var write = _areaDestinationArmed && _useD;
            _areaRetainedDestination = false;
            _areaDestinationDelay = 0;
            _areaDestinationArmed = false;
            if (write)
            {
                _pendingWriteValue = _areaResult;
                _pendingAreaModuloEnabled = true;
                AcceptAreaTransfer(cycle, AreaChannel.D, usesBus: true);
                return;
            }
        }
        if (_startupRemaining != 0)
        {
            return;
        }

        TryAcceptPhase(cycle, machine, ownedBusThisCycle);
    }

    private void TryAcceptPhase(
        long cycle,
        LightweightA500Machine machine,
        bool ownedBusThisCycle)
    {
        if (_lineMode)
        {
            TryAcceptLinePhase(cycle, machine, ownedBusThisCycle);
            return;
        }

        if (_areaChannelsChanged || _areaUsesLiveStages)
        {
            if (_areaChannelsChanged)
            {
                if (!_areaUsesLiveStages) BeginLiveAreaStages(cycle);
                ApplyLiveAreaChannels();
            }
            TryAcceptLiveAreaPhase(cycle, machine, ownedBusThisCycle);
            return;
        }

        var canAdvance = _phaseIndex < _phaseCount && machine.CanBlitterAdvanceControl(cycle);
        if (_delayedModuloWrites != 0) ApplyDelayedAreaModulos(cycle, !canAdvance, machine);
        if (!canAdvance)
        {
            return;
        }

        var draining = _rowY == _height;
        if (draining && cycle < _areaDrainCycle)
        {
            return;
        }

        var channel = draining ? AreaChannel.D : GetPhaseChannel(_phaseIndex);
        var usesBus = channel == AreaChannel.D
            ? _useD && _areaResultCycle != long.MinValue
            : ChannelEnabled(channel);
        if (ShouldYieldToCpu(cycle, machine, ownedBusThisCycle))
        {
            if (_delayedModuloWrites != 0) ApplyDelayedAreaModulos(cycle, stalled: true, machine);
            return;
        }

        if (channel == AreaChannel.D)
        {
            if (_useD)
            {
                _pendingWriteValue = _areaResult;
            }
            else
            {
                _areaResult = ComputeAreaOutput();
                if (_areaResult != 0) _zero = false;
            }
        }

        if (!draining && _phaseIndex == _phaseCount - 1 && IsFinalWord())
        {
            if (_useD)
            {
                // Fill can drain the preceding result before the last idle phase.
                // The final write stays anchored to the last phase.
                _areaDrainCycle = cycle + 2 * LightweightClock.CpuCyclesPerColorClock;
                if (_alice) _areaCompletionCycle = _areaDrainCycle;
                else PublishMainCompletion(cycle, machine);
            }
            else if (channel == AreaChannel.C)
            {
                PublishMainCompletion(cycle, machine);
            }
        }

        AcceptAreaTransfer(cycle, channel, usesBus);
    }

    private void AcceptAreaTransfer(long cycle, AreaChannel channel, bool usesBus)
    {
        _pendingChannel = channel;
        _pendingUsesBus = usesBus;
        (_pendingAddress, _pendingAreaModulo) = channel switch
        {
            AreaChannel.A => (_pointerA, _moduloA),
            AreaChannel.B => (_pointerB, _moduloB),
            AreaChannel.C => (_pointerC, _moduloC),
            _ => (_pointerD, _moduloD)
        };
        _hasPendingOutput = true;
        _pendingOutputCycle = cycle + LightweightClock.CpuCyclesPerColorClock;
#if LIGHTWEIGHT_DIAGNOSTICS
        LastAcceptedInputCycle = cycle;
#endif
    }

    private void TryAcceptLinePhase(
        long cycle,
        LightweightA500Machine machine,
        bool ownedBusThisCycle)
    {
        // Internal line phases and suppressed D writes leave the bus free,
        // but Agnus still needs an available slot to advance the sequencer.
        if (_phaseIndex >= _phaseCount || !machine.CanBlitterAdvanceControl(cycle) ||
            ShouldYieldToCpu(cycle, machine, ownedBusThisCycle))
        {
            return;
        }

        var channel = GetLinePhaseChannel(_phaseIndex);
        // Single-dot mode suppresses the destination write on the same row.
        // The enabled C channel still reads and occupies its bus slot. In
        // B-enabled lines, both B reads follow the C enable.
        var usesBus = channel == AreaChannel.Idle
            ? false
            : _useB && channel != AreaChannel.D || channel == AreaChannel.C
                ? _useC
                : _lineDraw;
        _pendingChannel = channel;
        _pendingUsesBus = usesBus;
        _pendingAddress = channel switch
        {
            AreaChannel.B => _pointerB,
            AreaChannel.C => _pointerC,
            AreaChannel.D => _lineIndex == 0 ? _pointerD : _pointerC,
            _ => 0
        };
        _hasPendingOutput = true;
        _pendingOutputCycle = cycle + LightweightClock.CpuCyclesPerColorClock;
#if LIGHTWEIGHT_DIAGNOSTICS
        LastAcceptedInputCycle = cycle;
#endif
    }

    private void CompleteOutput(long cycle, LightweightA500Machine machine)
    {
        var channel = _pendingChannel;
        var usesBus = _pendingUsesBus;
        var address = _pendingAddress;
        var writeValue = _pendingWriteValue;
        _hasPendingOutput = false;
        _pendingUsesBus = false;
        _pendingOutputCycle = long.MaxValue;

        if (usesBus)
        {
            LastBusOutputCycle = cycle;
        }

        if (_lineMode)
        {
            CompleteLineOutput(
                channel,
                usesBus,
                address,
                writeValue,
                cycle,
                machine);
            return;
        }

        if (usesBus)
        {
            machine.ResolveAreaBlitterSpriteCollision(cycle, _pendingAreaModulo, _descending);
        }

        // The RAM transfer and pointer writeback use the same accepted address.
        switch (channel)
        {
            case AreaChannel.A when usesBus:
                _dataA = machine.ReadChipWordBus(address);
                _pointerA = AdvanceAreaSource(address, _pendingAreaModulo);
                machine.SetBlitterDataFromDma(LightweightRegisters.Bltadat, _dataA);
                machine.SetBlitterPointerFromDma(LightweightRegisters.Bltapth, _pointerA);
                break;
            case AreaChannel.B when usesBus:
                _dataB = machine.ReadChipWordBus(address);
                _shiftedAreaB = ShiftSource(_dataB, ref _previousB, _shiftB, _descending);
                _pointerB = AdvanceAreaSource(address, _pendingAreaModulo);
                machine.SetBlitterDataFromDma(LightweightRegisters.Bltbdat, _dataB);
                machine.SetBlitterPointerFromDma(LightweightRegisters.Bltbpth, _pointerB);
                if (!_areaUsesLiveStages && _bOnly && IsFinalWord())
                {
                    PublishMainCompletion(cycle, machine);
                }
                break;
            case AreaChannel.C when usesBus:
                _dataC = machine.ReadChipWordBus(address);
                _pointerC = AdvanceAreaSource(address, _pendingAreaModulo);
                machine.SetBlitterDataFromDma(LightweightRegisters.Bltcdat, _dataC);
                machine.SetBlitterPointerFromDma(LightweightRegisters.Bltcpth, _pointerC);
                break;
            case AreaChannel.D when usesBus:
                if (!_disableOutput) machine.WriteChipWordBus(address, writeValue);
                _pointerD = AddPointer(address, _descending ? -2 : 2);
                var startupDestination = !_areaUsesLiveStages && _startupRemaining != 0;
                if (_areaUsesLiveStages || startupDestination)
                {
                    if (_pendingAreaModuloEnabled)
                        _pointerD = AddModulo(_pointerD, _pendingAreaModulo, _descending);
                }
                else if (++_destinationX == _widthWords)
                {
                    _destinationX = 0;
                    _pointerD = AddModulo(_pointerD, _pendingAreaModulo, _descending);
                }
                machine.SetBlitterPointerFromDma(LightweightRegisters.Bltdpth, _pointerD);
                if (startupDestination) return;
                break;
        }

        if (_areaUsesLiveStages)
        {
            if (_pendingAreaWord) CompleteLiveAreaWord(cycle);
            return;
        }

        if (_useD && _rowY == _height)
        {
            FinishTermination(cycle, machine);
            return;
        }

        _phaseIndex++;
        if (_phaseIndex < _phaseCount)
        {
            return;
        }

        if (_useD)
        {
            // The D slot drains the preceding result while the current
            // sources feed the next result through the blitter data latch.
            _areaResult = ComputeAreaOutput();
            _areaResultCycle = cycle;
            if (_areaResult != 0) _zero = false;
            _phaseIndex = 0;
            if (++_wordX == _widthWords)
            {
                _wordX = 0;
                _rowY++;
                _fillCarry = _fillCarryInitial;
            }

            // A B enable written on the accepted D-only X input was
            // already visible to the bypass when X fed the next A stage.
            if (_areaChannelsChanged && !_useA && !_useB && !_useC && !_fillEnabled &&
                (_areaRequestedChannels & 4) != 0)
            {
                BeginLiveAreaStages(cycle);
                _areaSkipB = false;
            }
        }
        else
        {
            // A source-only C slot is the end of the word. Its fresh data
            // reaches the minterm after the accepted DMA read retires.
            if (channel == AreaChannel.C)
            {
                _areaResult = ComputeAreaOutput();
                if (_areaResult != 0) _zero = false;
            }
            _areaResultCycle = cycle;
            AdvanceWord(cycle, machine);
        }
    }

    private uint AdvanceAreaSource(uint pointer, short modulo)
    {
        pointer = AddPointer(pointer, _descending ? -2 : 2);
        var applyModulo = _areaUsesLiveStages
            ? _pendingAreaModuloEnabled
            : _useD && _wordX == _widthWords - 1;
        return applyModulo ? AddModulo(pointer, modulo, _descending) : pointer;
    }

    private void BeginLiveAreaStages(long cycle)
    {
        _areaUsesLiveStages = true;
        _areaSkipB = !_useB;
        _areaSkipY = !_useD || !(_useC || _fillEnabled);
        _areaStages = _rowY == _height ? (byte)0 : _phaseIndex switch
        {
            0 => AreaStageA,
            1 when _useB => AreaStageB,
            _ when _phaseIndex == _phaseCount - 1 && !_areaSkipY => AreaStageY,
            _ => AreaStageX
        };

        // The result latch is written one CCK after acceptance. Reconstruct
        // the two destination clocks from that retirement time.
        _areaDestinationDelay = 0;
        _areaDestinationArmed = false;
        if (_areaResultCycle == cycle)
            _areaDestinationDelay = AreaDestinationInput;
        else if (_areaResultCycle == cycle - LightweightClock.CpuCyclesPerColorClock)
            _areaDestinationDelay = AreaDestinationSecondClock;
        else if (_useD && _areaResultCycle != long.MinValue)
            _areaDestinationArmed = !_fillIdleFollowsDestination || _areaStages != AreaStageY;
    }

    private void ApplyLiveAreaChannels()
    {
        var channels = _areaRequestedChannels;
        _useA = (channels & 8) != 0;
        _useB = (channels & 4) != 0;
        _useC = (channels & 2) != 0;
        _useD = (channels & 1) != 0;
        if (!_useD) _areaDestinationArmed = false;
        _requiresDma = true;
        _areaChannelsChanged = false;
    }

    private void AdvanceAreaDestinationLatch()
    {
        // This latch runs on physical CCKs even when the input slot stalls.
        if ((_areaDestinationDelay & AreaDestinationSecondClock) != 0 && _useD)
            _areaDestinationArmed = true;
        _areaDestinationDelay = (byte)(((_areaDestinationDelay & AreaDestinationInput) << 1) |
            ((_areaDestinationDelay & 3) == AreaDestinationInput ? AreaDestinationSecondClock : 0));
    }

    private void TryAcceptLiveAreaPhase(
        long cycle,
        LightweightA500Machine machine,
        bool ownedBusThisCycle)
    {
        if (_areaRemainingDrainSlots == 0)
        {
            // The sequencer stops after its final drain slots. A D signal
            // still in the latch advances when the next blit clocks it again.
            _areaRetainedDestination = _areaDestinationArmed || _areaDestinationDelay != 0;
            FinishTermination(cycle, machine);
            return;
        }

        AdvanceAreaDestinationLatch();

        if (_rowY == _height && _areaStages == 0 && _areaDestinationDelay == 0 &&
            !_areaDestinationArmed && _areaCompletionCycle == long.MaxValue)
        {
            FinishTermination(cycle, machine);
            return;
        }

        if (LiveAreaPulseLost)
        {
            if (_deferredStart) FinishTermination(cycle, machine);
            return;
        }

        var canAdvance = _dmaEnabled && machine.CanBlitterAdvanceControl(cycle) &&
            !ShouldYieldToCpu(cycle, machine, ownedBusThisCycle);
        if (_delayedModuloWrites != 0) ApplyDelayedAreaModulos(cycle, !canAdvance, machine);
        if (!canAdvance) return;
        if (_areaRemainingDrainSlots > 0) _areaRemainingDrainSlots--;

        var stages = _areaStages;
        var channel = GetLiveAreaChannel(stages);
        _pendingAreaModuloEnabled = channel == AreaChannel.D
            ? _wordX == 0 && (!_alice || _rowY != 0 || _aliceAreaReloadDelayed ||
                (_aliceReloadAfterDestinationWrite && _cpuRequestPending))
            : _wordX == _widthWords - 1;
        if (channel == AreaChannel.D)
        {
            _aliceReloadAfterDestinationWrite = false;
            _areaDestinationArmed = false;
            _pendingWriteValue = _areaResult;
            // The retained result can reach D after startup. Apply its
            // modulo before clearing the delayed restart condition.
            if (_aliceAreaReloadDelayed && _startupRemaining == 0)
                _aliceAreaReloadDelayed = false;
        }

        var injectStart = _startupRemaining != 0 && --_startupRemaining == 0;
        if (_startupRemaining != 0 || (_alice && injectStart))
        {
            // A selected D transfer already holds its write value.
            _areaDestinationArmed = false;
            _zero = true;
        }

        AdvanceLiveAreaStages(stages, injectStart);
        if (_pendingAreaWord && _startupRemaining == 0 && IsFinalWord())
        {
            if (_alice && _useD)
                _areaCompletionCycle = cycle + 2 * LightweightClock.CpuCyclesPerColorClock;
            else
            {
                PublishMainCompletion(cycle, machine);
                if (!machine.IsEcsAgnus)
                    _areaRemainingDrainSlots = LiveAreaDrainSlots;
            }
        }

        AcceptAreaTransfer(cycle, channel, channel != AreaChannel.Idle);
    }

    private bool LiveAreaPulseLost => _areaUsesLiveStages && _startupRemaining == 0 &&
        _rowY < _height && _areaStages == 0 && _areaDestinationDelay == 0 &&
        !_areaDestinationArmed && !_hasPendingOutput;

    private void AdvanceLiveAreaStages(byte stages, bool injectStart)
    {
        var skipB = !_useB;
        var skipY = !_useD || !(_useC || _fillEnabled);
        var output = (stages & (skipY ? AreaStageX : AreaStageY)) != 0;

        if (_areaSkipB != skipB)
        {
            // Inserting B can feed both B and X from A on this clock.
            // Removing B discards both the bypassed B and A pulses.
            if (skipB) stages &= unchecked((byte)~AreaStageA);
            else stages = (byte)((stages & ~AreaStageB) | ((stages & AreaStageA) << 1));
        }
        if (_areaSkipY != skipY)
        {
            output = !skipY && (stages & AreaStageX) != 0;
            if (skipY) stages &= unchecked((byte)~AreaStageX);
        }
        _areaSkipB = skipB;
        _areaSkipY = skipY;

        // The stalled X pulse can produce a result in the first startup
        // phase. Only the new copy's pulses advance the reset counters.
        output &= !_alice || (!injectStart && (_startupRemaining == 0 || _aliceAreaReloadDelayed));
        // A source pulse held by contention already feeds the restarted copy.
        var startA = injectStart && (!_alice || (stages & AreaStageA) == 0);
        var next = startA ||
            (output && _startupRemaining == 0 && _rowY < _height && !IsFinalWord()) ? AreaStageA : 0;
        if (skipB)
            next |= (stages & AreaStageA) << 2;
        else
            next |= (stages & (AreaStageA | AreaStageB)) << 1;
        if (!skipY) next |= (stages & AreaStageX) << 1;
        _areaStages = (byte)next;
        _pendingAreaWord = output;
        if (output) _areaDestinationDelay |= AreaDestinationInput;
    }

    private AreaChannel GetLiveAreaChannel(byte stages)
    {
        var readA = _useA && (stages & AreaStageA) != 0;
        var readB = _useB && (stages & AreaStageB) != 0;
        // The address generators combine their register selects on the same
        // input. The overlapping A and B selections also resolve to BLTCDAT.
        if ((_useC && (stages & AreaStageX) != 0) || (readA && readB)) return AreaChannel.C;
        if (readA) return AreaChannel.A;
        if (readB) return AreaChannel.B;
        return _areaDestinationArmed && (stages & AreaStageA) == 0
            ? AreaChannel.D
            : AreaChannel.Idle;
    }

    private void CompleteLiveAreaWord(long cycle)
    {
        _areaResult = ComputeAreaOutput();
        _areaResultCycle = cycle;
        if (_areaResult != 0) _zero = false;
        if (_startupRemaining == 0 && _rowY < _height && ++_wordX == _widthWords)
        {
            _wordX = 0;
            _rowY++;
            _fillCarry = _fillCarryInitial;
        }
    }

    private void CompleteLineOutput(
        AreaChannel channel,
        bool usesBus,
        uint address,
        ushort writeValue,
        long cycle,
        LightweightA500Machine machine)
    {
        if (_wideLineWithoutChannels)
        {
            CompleteLineWithoutChannels(cycle, machine);
            return;
        }

        if (usesBus)
        {
            switch (channel)
            {
                case AreaChannel.B:
                {
                    _dataB = machine.ReadChipWordBus(address);
                    machine.SetBlitterDataFromDma(LightweightRegisters.Bltbdat, _dataB);
                    // Both reads use the same address. Only the second
                    // increments the pointer.
                    if (_phaseIndex == 3)
                    {
                        _pointerB = AddPointer(_pointerB, _moduloB);
                        machine.SetBlitterPointerFromDma(
                            LightweightRegisters.Bltbpth,
                            _pointerB);
                    }
                    break;
                }
                case AreaChannel.C:
                    // The slot still advances the line shifters. A sprite
                    // selection on the enable edge leaves the C latch held.
                    if (!machine.HasUnallocatedSpriteSelection(cycle))
                    {
                        _dataC = machine.ReadChipWordBus(address);
                        machine.SetBlitterDataFromDma(LightweightRegisters.Bltcdat, _dataC);
                    }
                    _pendingWriteValue = ComputeLineMinterm(RotateRight(_dataA, _lineBit), _lineIndex);
                    if (_pendingWriteValue != 0) _zero = false;
                    break;
                case AreaChannel.D:
                    if (!_disableOutput && !machine.HasUnallocatedSpriteSelection(cycle))
                        machine.WriteChipWordBus(address, writeValue);
                    _lineLastDrawnY = _lineY;
                    break;
            }
        }

        if (_phaseIndex == 2 && _useC && _zero)
        {
            // The internal phase advances the shifters and evaluates another
            // minterm from the held C word. The D slot keeps the first result.
            var xStep = _lineSud ? (_lineAul ? -1 : 1) : _lineSign ? 0 : (_lineSul ? -1 : 1);
            var shift = (_lineBit + xStep) & 0x0F;
            var mask = (ushort)((_dataA & _firstWordMask & _lastWordMask) >> shift);
            if (ComputeLineMinterm(mask, _lineIndex + 1) != 0) _zero = false;
        }

        if (_useB && _lineIndex + 1 == _lineLength)
        {
            if (_phaseIndex == 3) PublishMainCompletion(cycle, machine);
            else if (_phaseIndex == 4)
            {
                AdvanceLinePixel(cycle, machine);
                return;
            }
        }

        _phaseIndex++;
        if (_phaseIndex < _phaseCount)
        {
            return;
        }

        AdvanceLinePixel(cycle, machine);
    }

    private void CompleteLineWithoutChannels(long cycle, LightweightA500Machine machine)
    {
        _phaseIndex++;
        if (_phaseIndex == _phaseCount - 1)
        {
            // With no C read there is no X or Y step. The final control phase
            // still advances the texture, evaluates the held data and latches D.
            _lineSign = _lineError < 0;
            PublishLineTextureAndSign(machine, _lineIndex + 1);
            var mask = (ushort)((_dataA & _firstWordMask & _lastWordMask) >> _lineBit);
            if (ComputeLineMinterm(mask, _lineIndex + 1) != 0) _zero = false;
            _pointerD = _pointerC;
            machine.SetBlitterPointerFromDma(LightweightRegisters.Bltdpth, _pointerD);
        }
        else if (_phaseIndex == _phaseCount)
        {
            _phaseIndex = 0;
            _rowY = ++_lineIndex;
            if (_lineIndex == _lineLength)
            {
                PublishMainCompletion(cycle, machine);
                FinishTermination(cycle, machine);
            }
        }
    }

    private void AdvanceLinePixel(long cycle, LightweightA500Machine machine)
    {
        _lineIndex++;
        _rowY = _lineIndex;
        StepLineAddress();
        PublishLineRegisters(machine);
        if (_lineIndex >= _lineLength)
        {
            // Retain the advanced shift phases for the next blit.
            var bltcon0 = machine.GetCustomRegister(LightweightRegisters.Bltcon0);
            bltcon0 = (ushort)((bltcon0 & 0x0FFF) | (_lineBit << 12));
            machine.SetBlitterDataFromDma(LightweightRegisters.Bltcon0, bltcon0);
            PublishLineTextureAndSign(machine, _lineIndex);
            PublishMainCompletion(cycle, machine);
            FinishTermination(cycle, machine);
            return;
        }

        _phaseIndex = 0;
        PrepareLinePixel();
    }

    private void PublishLineTextureAndSign(LightweightA500Machine machine, int nextLine)
    {
        var control = machine.GetCustomRegister(LightweightRegisters.Bltcon1);
        var shiftB = (_shiftB - nextLine) & 0x0F;
        control = (ushort)((control & (0x0FFF & ~Bltcon1LineSign)) |
            (shiftB << 12) | (_lineSign ? Bltcon1LineSign : 0));
        machine.SetBlitterDataFromDma(LightweightRegisters.Bltcon1, control);
    }

    private void PrepareLinePixel()
        => _lineDraw = _useC &&
            (!_lineSingleDot || _lineY != _lineLastDrawnY);

    private void StepLineAddress()
    {
        if (!_lineSign)
        {
            MoveLineMinorAxis();
        }

        MoveLineMajorAxis();
        StepLineError();
    }

    private void StepLineError()
    {
        if (_useA)
        {
            var modulo = _lineSign ? _moduloB : _moduloA;
            _lineError = unchecked((short)(_lineError + modulo));
        }
        _lineSign = _lineError < 0;
    }

    private void MoveLineMajorAxis()
    {
        if (_lineSud)
        {
            MoveLineX(_lineAul ? -1 : 1);
        }
        else
        {
            MoveLineY(_lineAul ? -1 : 1);
        }
    }

    private void MoveLineMinorAxis()
    {
        if (_lineSud)
        {
            MoveLineY(_lineSul ? -1 : 1);
        }
        else
        {
            MoveLineX(_lineSul ? -1 : 1);
        }
    }

    private void MoveLineX(int direction)
    {
        if (direction >= 0)
        {
            _lineBit++;
            if (_lineBit <= 15)
            {
                return;
            }

            _lineBit = 0;
            _pointerC = AddPointer(_pointerC, 2);
            _pointerD = AddPointer(_pointerD, 2);
            return;
        }

        _lineBit--;
        if (_lineBit >= 0)
        {
            return;
        }

        _lineBit = 15;
        _pointerC = AddPointer(_pointerC, -2);
        _pointerD = AddPointer(_pointerD, -2);
    }

    private void MoveLineY(int direction)
    {
        var offset = direction >= 0
            ? _lineSourceRowStride
            : -_lineSourceRowStride;
        _pointerC = AddPointer(_pointerC, offset);
        _pointerD = AddPointer(_pointerD, offset);
        _lineY += direction;
    }

    private void PublishLineRegisters(LightweightA500Machine machine)
    {
        if (_useA)
        {
            _pointerA = (uint)(ushort)_lineError;
            machine.SetBlitterPointerFromDma(
                LightweightRegisters.Bltapth,
                _pointerA);
        }
        if (_useB)
        {
            machine.SetBlitterPointerFromDma(
                LightweightRegisters.Bltbpth,
                _pointerB);
        }

        machine.SetBlitterPointerFromDma(
            LightweightRegisters.Bltcpth,
            _pointerC);
        if (_lineIndex >= _lineLength)
        {
            // On OCS BLTDPT is only used by the first pixel and finishes as a
            // mirror of the live C pointer.
            _pointerD = _pointerC;
        }
        machine.SetBlitterPointerFromDma(
            LightweightRegisters.Bltdpth,
            _pointerD);
    }

    private void AdvanceWord(long cycle, LightweightA500Machine machine)
    {
        _wordX++;
        if (_wordX < _widthWords)
        {
            _phaseIndex = 0;
            return;
        }

        _wordX = 0;
        _rowY++;
        // The completed area pointers include the final row's modulo too.
        // A following BLTSIZE can continue directly from these registers.
        if (_useA)
        {
            _pointerA = AddModulo(_pointerA, _moduloA, _descending);
            machine.SetBlitterPointerFromDma(LightweightRegisters.Bltapth, _pointerA);
        }
        if (_useB)
        {
            _pointerB = AddModulo(_pointerB, _moduloB, _descending);
            machine.SetBlitterPointerFromDma(LightweightRegisters.Bltbpth, _pointerB);
        }
        if (_useC)
        {
            _pointerC = AddModulo(_pointerC, _moduloC, _descending);
            machine.SetBlitterPointerFromDma(LightweightRegisters.Bltcpth, _pointerC);
        }
        if (_rowY < _height)
        {
            _fillCarry = _fillCarryInitial;
            _phaseIndex = 0;
            return;
        }

        if (_busy)
        {
            PublishMainCompletion(cycle, machine);
        }
        FinishTermination(cycle, machine);
    }

    private void PublishMainCompletion(long cycle, LightweightA500Machine machine)
    {
        if (!_busy)
        {
            return;
        }

        _busy = false;
        // The CPU-visible DMACONR latch retains busy for the completion CCK.
        _cpuBusyClearCycle = cycle + LightweightClock.CpuCyclesPerColorClock;
        _aliceInterruptPending = _alice;
#if LIGHTWEIGHT_DIAGNOSTICS
        LastCompletionCycle = cycle;
#endif
        machine.ScheduleBlitterInterrupt(cycle);
    }

    private void FinishTermination(long cycle, LightweightA500Machine machine)
    {
        _active = false;
#if LIGHTWEIGHT_DIAGNOSTICS
        LastTerminationCycle = cycle;
#endif
        if (!_deferredStart)
        {
            return;
        }

        var deferredWidth = _deferredWidth;
        var deferredHeight = _deferredHeight;
        _deferredStart = false;
        _deferredWidth = _deferredHeight = 0;
        Start(deferredWidth, deferredHeight, cycle, machine);
    }

    private ushort ComputeAreaOutput()
    {
        var sourceA = ShiftSource(MaskAreaSourceA(), ref _previousA, _shiftA, _descending);
        var output = ApplyMinterm(_minterm, sourceA, _shiftedAreaB, _dataC);
        return _fillEnabled
            ? ApplyFill(output, _fillExclusive, ref _fillCarry)
            : output;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private ushort MaskAreaSourceA()
    {
        ushort mask = 0xFFFF;
        if (_wordX == 0)
        {
            mask &= _firstWordMask;
        }
        if (_wordX == _widthWords - 1)
        {
            mask &= _lastWordMask;
        }

        return (ushort)(_dataA & mask);
    }

    private ushort ComputeLineMinterm(ushort lineMask, int pixelIndex)
    {
        var textureBit = (_dataB & (1 << ((_shiftB - pixelIndex) & 0x0F))) != 0;
        var texture = textureBit ? (ushort)0xFFFF : (ushort)0;
        return ApplyMinterm(_minterm, lineMask, texture, _dataC);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool ShouldYieldToCpu(
        long cycle,
        LightweightA500Machine machine,
        bool ownedBusThisCycle)
    {
        // At the third blocked candidate the CPU can take the next output.
        // Higher priority DMA also consumes its wait time.
        if (!_cpuRequestPending || _effectiveNasty || _cpuStealInhibited ||
            cycle < _niceYieldCycle)
        {
            return false;
        }

        var cpuReceivesCurrentSlot =
            _cpuRequestCandidateCycle == cycle &&
            !ownedBusThisCycle &&
            !machine.IsHigherPriorityOutputOwned(cycle);
        return !cpuReceivesCurrentSlot;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private AreaChannel GetPhaseChannel(int index)
    {
        if (index == 0)
        {
            return AreaChannel.A;
        }

        index--;
        if (_useB)
        {
            if (index == 0)
            {
                return AreaChannel.B;
            }
            index--;
        }
        if (_fillIdleFollowsDestination)
        {
            return index == 0 ? AreaChannel.D : AreaChannel.Idle;
        }
        if (_useC || _fillEnabled)
        {
            if (index == 0)
            {
                return AreaChannel.C;
            }
        }
        return AreaChannel.D;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private AreaChannel GetLinePhaseChannel(int index)
    {
        if (_wideLineWithoutChannels) return AreaChannel.Idle;

        if (_useB)
        {
            return index switch
            {
                0 or 3 => AreaChannel.B,
                1 => AreaChannel.C,
                4 => AreaChannel.D,
                _ => AreaChannel.Idle
            };
        }

        return index switch
        {
            1 => AreaChannel.C,
            3 => AreaChannel.D,
            _ => AreaChannel.Idle
        };
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool ChannelEnabled(AreaChannel channel)
        => channel switch
        {
            AreaChannel.A => _useA,
            AreaChannel.B => _useB,
            AreaChannel.C => _useC,
            AreaChannel.D => _useD,
            _ => false
        };

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool IsFinalWord()
        => _rowY == _height - 1 && _wordX == _widthWords - 1;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsDmaEnabled(ushort dmacon)
        => (dmacon & (DmaconMaster | DmaconBlitter)) ==
            (DmaconMaster | DmaconBlitter);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private uint AddPointer(uint pointer, int offset)
        => unchecked(pointer + (uint)offset) & _addressMask;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private uint AddModulo(uint pointer, short modulo, bool descending)
    {
        var evenModulo = modulo & ~1;
        return AddPointer(pointer, descending ? -evenModulo : evenModulo);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static long NextCckAfter(long cycle)
        => LightweightBusArbiter.AlignToSlot(cycle + 1);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void RefreshNextCycle(long cycle, LightweightA500Machine machine)
    {
        if (_hasPendingOutput)
        {
            Publish(_pendingOutputCycle);
        }
        if (_areaRestartCycle != long.MaxValue)
        {
            Publish(_areaRestartCycle);
        }
        if (_directionVisibilityCycle != long.MaxValue)
        {
            Publish(_directionVisibilityCycle);
        }
        if (_dmaEnableVisibilityCycle != long.MaxValue)
        {
            Publish(_dmaEnableVisibilityCycle);
        }
        if (_nastyVisibilityCycle != long.MaxValue)
        {
            Publish(_nastyVisibilityCycle);
        }
        if (_areaCompletionCycle != long.MaxValue)
        {
            Publish(_areaCompletionCycle);
        }
        if (!_beamStopped && _active && !_hasPendingOutput && CanClockBlitter() &&
            !LiveAreaPulseLost)
        {
            Publish(NextCckAfter(cycle));
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool CanClockBlitter()
        => !_requiresDma || _dmaEnabled ||
            (_startupRemaining == 0 && (_areaChannelsChanged ||
                (_areaUsesLiveStages && _areaDestinationDelay != 0)));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void Publish(long cycle)
        => NextCycle = Math.Min(NextCycle, cycle);

    private static ushort ShiftSource(
        ushort current,
        ref ushort previous,
        int shift,
        bool descending)
    {
        shift &= 0x0F;
        if (shift == 0)
        {
            previous = current;
            return current;
        }

        uint combined = descending
            ? ((uint)current << 16) | previous
            : ((uint)previous << 16) | current;
        var value = descending
            ? (ushort)(combined >> (16 - shift))
            : (ushort)(combined >> shift);
        previous = current;
        return value;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static ushort RotateRight(ushort value, int bits)
    {
        bits &= 0x0F;
        return bits == 0
            ? value
            : (ushort)((value >> bits) | (value << (16 - bits)));
    }

    private static ushort ApplyFill(
        ushort value,
        bool exclusive,
        ref bool fillCarry)
    {
        ushort output = 0;
        for (var bit = 0; bit < 16; bit++)
        {
            var mask = (ushort)(1 << bit);
            var input = (value & mask) != 0;
            if (exclusive ? fillCarry ^ input : fillCarry || input)
            {
                output |= mask;
            }
            fillCarry ^= input;
        }
        return output;
    }

    private static ushort ApplyMinterm(
        byte minterm,
        ushort sourceA,
        ushort sourceB,
        ushort sourceC)
    {
        uint result = 0;
        var notA = (ushort)~sourceA;
        var notB = (ushort)~sourceB;
        var notC = (ushort)~sourceC;
        if ((minterm & 0x01) != 0) result |= (uint)(notA & notB & notC);
        if ((minterm & 0x02) != 0) result |= (uint)(notA & notB & sourceC);
        if ((minterm & 0x04) != 0) result |= (uint)(notA & sourceB & notC);
        if ((minterm & 0x08) != 0) result |= (uint)(notA & sourceB & sourceC);
        if ((minterm & 0x10) != 0) result |= (uint)(sourceA & notB & notC);
        if ((minterm & 0x20) != 0) result |= (uint)(sourceA & notB & sourceC);
        if ((minterm & 0x40) != 0) result |= (uint)(sourceA & sourceB & notC);
        if ((minterm & 0x80) != 0) result |= (uint)(sourceA & sourceB & sourceC);
        return (ushort)result;
    }
}
