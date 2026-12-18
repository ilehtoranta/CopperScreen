using System.Runtime.CompilerServices;

namespace CopperMod.Amiga.Lightweight;

/// <summary>
/// Direct DDF and bitplane DMA path. The accepted address and modulo
/// are retained until the following CCK samples Chip RAM.
/// </summary>
internal sealed partial class LightweightBitplanes
{
    private const ushort DmaconMaster = 0x0200;
    private const ushort DmaconBitplane = 0x0100;
    private const int OcsDdfMask = 0x00FC;
    private const int EnhancedDdfMask = 0x00FE;
    private const int DdfLimitReleaseHorizontal = 0x18;
    private const int DdfHardStopCompareHorizontal = 0xD7;
    private const int DdfHardStopTargetHorizontal = 0xD8;
    private const int DdfWriteDelay = 4 * LightweightClock.CpuCyclesPerColorClock;
    private const int FetchUnitColorClocks = 8;
    private readonly uint _addressMask;
    private readonly bool _ecs, _aga;
    private int _fmode, _pendingFmode, _pendingMode;
    private long _pendingFmodeCycle = long.MaxValue;
    private int _fetchPeriod = 8, _fetchUnit = 8, _maxFetchPlanes = 8;
    private int _ddfMask;

    internal LightweightBitplanes(uint addressMask = 0x0007_FFFEu, bool ecs = false, bool aga = false)
    {
        _addressMask = addressMask;
        _ecs = ecs; _aga = aga;
        // ECS Agnus compares bit 1 of DDFSTRT and DDFSTOP in every resolution.
        _ddfMask = ecs && !aga ? EnhancedDdfMask : OcsDdfMask;
    }
    // Three bits per CCK, storing plane + 1 (zero is the idle slot).
    // Lores: -1,3,5,1,-1,2,4,0; hires: 3,1,2,0,3,1,2,0.
    private const uint LowResFetchOrder = 0x3585A0;
    private const uint HighResFetchOrder = 0x2D42D4;
    private const uint SuperHiresFetchOrder = 0x28A28A;

    private readonly uint[] _pointers = new uint[8];
    private readonly ushort[] _dataLatches = new ushort[8];
    private ushort _effectiveBplcon0;
    private int _effectivePlaneCount;
    private uint _fetchOrder;
    private int _terminalFetchOffset;
    private ushort _pendingBplcon0;
    private long _pendingBplcon0Cycle;
    private ushort _ddfStart;
    private ushort _pendingDdfStart;
    private long _pendingDdfStartCycle = long.MaxValue;
    private ushort _ddfStop;
    private ushort _pendingDdfStop;
    private long _pendingDdfStopCycle = long.MaxValue;
    private bool _startPermit;
    private int _ocsVerticalStart, _ocsVerticalStop;
    private bool _ocsVerticalWindowOpen;
    private bool _ddfWindowOpen;
    private bool _ecsSuperHiresFetchGate;
    private bool _requestedDmaEnabled;
    private long _agaDmaChangeCycle = long.MaxValue;
    private long _agaNextDmaChangeCycle = long.MaxValue;
    private long _agaLateStartCycle = long.MaxValue;
    private int _restartFetchUnits;
    private bool _runActive;
    // Updated at the canonical sync edge; no clock-object lookup per DMA CCK.
    private bool _beamStopped;
    private bool _dmaEnabled;
    private long _sequenceOriginCycle;
    private long _terminalUnitStartCycle;
    private long _completionCycle;
    private int _ownerLine;
    private bool _hasPendingOutput;
    private int _pendingPlane;
    private uint _pendingAddress;
    private short _pendingModulo;
    private EcsRefreshTransfer _pendingEcsRefresh;
    private AgaModuloLatches _agaModuloLatches;
    private long _pendingOutputCycle;

    private enum EcsRefreshTransfer : byte { None, MaskedStrobe, Data }

    [InlineArray(4)]
    private struct AgaModuloLatches
    {
        private short _first;
    }

    internal long NextCycle { get; private set; } = long.MaxValue;
    internal long PendingOutputCycle => _hasPendingOutput ? _pendingOutputCycle : long.MaxValue;
    internal long LastInputCycle { get; private set; } = long.MinValue;
    internal long LastOutputCycle { get; private set; } = long.MinValue;
    internal int LastPlane { get; private set; } = -1;
    internal uint LastAddress { get; private set; }
    internal ushort EffectiveBplcon0 => _effectiveBplcon0;
    internal bool RunActive => _runActive;
    internal int OwnerLine => _ownerLine;

    private long PendingDdfWriteCycle => Math.Min(_pendingDdfStartCycle, _pendingDdfStopCycle);

    internal void Reset()
    {
        _fmode = _pendingFmode = _pendingMode = 0; _pendingFmodeCycle = long.MaxValue;
        _fetchPeriod = _fetchUnit = _maxFetchPlanes = 8;
        Array.Clear(_pointers);
        Array.Clear(_dataLatches);
        _effectiveBplcon0 = 0;
        _effectivePlaneCount = 0;
        if (_aga) _ddfMask = OcsDdfMask;
        _fetchOrder = LowResFetchOrder;
        _terminalFetchOffset = 0;
        _pendingBplcon0 = 0;
        _pendingBplcon0Cycle = long.MaxValue;
        _ddfStart = _pendingDdfStart = 0;
        _pendingDdfStartCycle = long.MaxValue;
        _ddfStop = _pendingDdfStop = 0;
        _pendingDdfStopCycle = long.MaxValue;
        _startPermit = false;
        _ocsVerticalStart = 0;
        _ocsVerticalStop = LightweightDisplayWindow.DecodeOcsVerticalStop(0);
        _ocsVerticalWindowOpen = false;
        _ddfWindowOpen = false;
        _ecsSuperHiresFetchGate = false;
        _requestedDmaEnabled = false;
        _agaDmaChangeCycle = _agaNextDmaChangeCycle = _agaLateStartCycle = long.MaxValue;
        _restartFetchUnits = 0;
        _runActive = false;
        _beamStopped = false;
        _dmaEnabled = false;
        _sequenceOriginCycle = long.MaxValue;
        _terminalUnitStartCycle = long.MaxValue;
        _completionCycle = long.MaxValue;
        _ownerLine = -1;
        _hasPendingOutput = false;
        _pendingPlane = -1;
        _pendingAddress = 0;
        _pendingModulo = 0;
        _pendingEcsRefresh = EcsRefreshTransfer.None;
        _agaModuloLatches = default;
        _pendingOutputCycle = long.MaxValue;
        NextCycle = long.MaxValue;
        LastInputCycle = long.MinValue;
        LastOutputCycle = long.MinValue;
        LastPlane = -1;
        LastAddress = 0;
    }

    internal void OnRegisterWrite(
        ushort offset,
        ushort value,
        long cycle,
        LightweightA500Machine machine)
    {
        if (_aga && offset == LightweightRegisters.Fmode)
        {
            _pendingFmode = value & 0x4003;
            _pendingFmodeCycle = LightweightBusArbiter.AlignToSlot(cycle + 2);
            Publish(_pendingFmodeCycle);
        }
        if (offset == LightweightRegisters.DmaconWrite)
        {
            var enabled = IsDmaEnabled(machine.Dmacon);
            if (!_aga)
            {
                _dmaEnabled = enabled;
            }
            else if (enabled != _requestedDmaEnabled)
            {
                _requestedDmaEnabled = enabled;
                var change = LightweightBusArbiter.AlignToSlot(
                    cycle + 2 * LightweightClock.CpuCyclesPerColorClock);
                if (_agaDmaChangeCycle == long.MaxValue)
                    _agaDmaChangeCycle = change;
                else if (_agaDmaChangeCycle == change)
                    _agaDmaChangeCycle = long.MaxValue;
                else if (_agaNextDmaChangeCycle == change)
                    _agaNextDmaChangeCycle = long.MaxValue;
                else
                    _agaNextDmaChangeCycle = change;
                Publish(_agaDmaChangeCycle);
            }
        }
        if (offset == LightweightRegisters.Bplcon0)
        {
            _pendingBplcon0 = value;
            // OCS Agnus and Alice settle the control two CCKs after the write.
            // The request for that input has already been selected.
            var delay = (_ecs && !_aga ? 1 : 3) * LightweightClock.CpuCyclesPerColorClock;
            _pendingBplcon0Cycle = LightweightBusArbiter.AlignToSlot(cycle + delay);
            Publish(_pendingBplcon0Cycle);
        }
        else if (offset >= LightweightRegisters.BplPointerFirst &&
            offset <= LightweightRegisters.BplPointerLast)
        {
            var plane = (offset - LightweightRegisters.BplPointerFirst) >> 2;
            if ((uint)plane < (uint)_pointers.Length)
            {
                _pointers[plane] = machine.GetBitplanePointer(plane);
            }
        }
        else if (offset == LightweightRegisters.Ddfstrt)
        {
            // The write strobe suppresses comparison even when the value is unchanged.
            ApplyDdfStart(cycle);
            _pendingDdfStart = value;
            _pendingDdfStartCycle = LightweightBusArbiter.AlignToSlot(cycle + DdfWriteDelay);
            Publish(_pendingDdfStartCycle);
        }
        else if (offset == LightweightRegisters.Ddfstop && value != _pendingDdfStop)
        {
            // The comparator keeps the old stop through the register-write
            // pipeline, including when a Copper MOVE falls on the stop edge.
            ApplyDdfStop(cycle);
            _pendingDdfStop = value;
            _pendingDdfStopCycle = LightweightBusArbiter.AlignToSlot(cycle + DdfWriteDelay);
            Publish(_pendingDdfStopCycle);
        }
        else if (!_ecs && (offset is LightweightRegisters.Diwstrt or LightweightRegisters.Diwstop))
        {
            if (offset == LightweightRegisters.Diwstrt)
                _ocsVerticalStart = value >> 8;
            else
                _ocsVerticalStop = LightweightDisplayWindow.DecodeOcsVerticalStop(value);
            CompareOcsVerticalWindow(machine.BeamLine, machine.FieldLines);
        }

        if (ShouldClock() || (offset == LightweightRegisters.Htotal && NeedsHardStartRelease))
        {
            Publish(NextCckAfter(cycle));
        }
    }

    internal void OnFrameStart(long cycle, LightweightA500Machine machine)
    {
        _startPermit = false;
        _agaLateStartCycle = long.MaxValue;
        _runActive = false;
        _sequenceOriginCycle = long.MaxValue;
        _terminalUnitStartCycle = long.MaxValue;
        _completionCycle = long.MaxValue;
        _ownerLine = -1;
        if (ShouldClock())
        {
            Publish(NextCckAfter(cycle));
        }
        else if (NeedsHardStartRelease && DdfLimitReleaseHorizontal < machine.ColorClocksPerLine)
        {
            // The horizontal hard-start edge occurs even with BPLEN clear.
            Publish(cycle + DdfLimitReleaseHorizontal * LightweightClock.CpuCyclesPerColorClock);
        }
    }

    internal void CompareOcsVerticalWindow(int line, int fieldLines)
    {
        // PAL Agnus forces the display latch closed at the start of vertical blank.
        _ocsVerticalWindowOpen = line < fieldLines - 1 &&
            LightweightDisplayWindow.CompareVertical(
                line, _ocsVerticalStart, _ocsVerticalStop, _ocsVerticalWindowOpen);
    }

    private long _syncStopCycle;

    internal void OnBeamSyncChanged(long cycle, LightweightA500Machine machine)
    {
        _beamStopped = !machine.BeamSyncRunning;
        if (_beamStopped)
        {
            _syncStopCycle = cycle;
            _agaLateStartCycle = long.MaxValue;
            NextCycle = Math.Min(_agaDmaChangeCycle, Math.Min(PendingDdfWriteCycle,
                Math.Min(_pendingFmodeCycle, Math.Min(_pendingBplcon0Cycle, PendingOutputCycle))));
        }
        else
        {
            var delta = (cycle & ~1L) - _syncStopCycle;
            if (_sequenceOriginCycle != long.MaxValue) _sequenceOriginCycle += delta;
            if (_terminalUnitStartCycle != long.MaxValue) _terminalUnitStartCycle += delta;
            if (_completionCycle != long.MaxValue) _completionCycle += delta;
            Publish(NextCckAfter(cycle));
        }
    }

    internal void Step<TPath>(long cycle, LightweightA500Machine machine)
        where TPath : struct, ILightweightExecutionPath
    {
        System.Diagnostics.Debug.Assert(
            cycle == NextCycle,
            "Bitplanes must advance at their published CCK.");

        if (_hasPendingOutput && _pendingOutputCycle == cycle)
        {
            CompleteOutput<TPath>(cycle, machine);
        }

        ApplyDdfStop(cycle);
        ApplyDdfStart(cycle);
        var agaDmaRose = false;
        if (TPath.Aga && _agaDmaChangeCycle == cycle)
        {
            _dmaEnabled = !_dmaEnabled;
            agaDmaRose = _dmaEnabled;
            _agaDmaChangeCycle = _agaNextDmaChangeCycle;
            _agaNextDmaChangeCycle = long.MaxValue;
        }
        var modeChanged = TPath.Aga && _pendingFmodeCycle <= cycle;
        if (modeChanged) { _fmode = _pendingFmode; _pendingFmodeCycle = long.MaxValue; }
        if (_pendingBplcon0Cycle <= cycle || modeChanged)
        {
            if (_pendingBplcon0Cycle <= cycle)
            {
                _effectiveBplcon0 = _pendingBplcon0;
                _pendingBplcon0Cycle = long.MaxValue;
            }
            _effectivePlaneCount = GetSupportedPlaneCount<TPath>(_effectiveBplcon0);
            var hires = (_effectiveBplcon0 & 0x8000) != 0;
            var super = (TPath.EnhancedDisplay && _ecs) && (_effectiveBplcon0 & 0x8040) == 0x40;
            if (TPath.EnhancedDisplay && !TPath.Aga && EcsSuperHires != super)
            {
                _ddfWindowOpen = super && _runActive && _completionCycle == long.MaxValue;
                _ecsSuperHiresFetchGate = _ddfWindowOpen && _dmaEnabled;
                _restartFetchUnits = 0;
            }
            _fetchOrder = super ? SuperHiresFetchOrder : hires ? HighResFetchOrder : LowResFetchOrder;
            _terminalFetchOffset = super ? 12 : hires ? 8 : 0;
            if (TPath.Aga)
            {
                _ddfMask = super ? EnhancedDdfMask : OcsDdfMask;
                var res = super ? 2 : hires ? 1 : 0;
                var fetch = _fmode & 3;
                var mode = fetch == 3 ? 2 : fetch == 0 ? 0 : 1;
                _fetchPeriod = (8 << mode) >> res;
                _fetchUnit = Math.Max(8, _fetchPeriod);
                _maxFetchPlanes = Math.Min(8, _fetchPeriod);
                _effectivePlaneCount = GetSupportedPlaneCount<TPath>(_effectiveBplcon0);
                _terminalFetchOffset = (_fetchUnit - _fetchPeriod) * 2;
            }
        }

        if (_beamStopped)
        {
            NextCycle = Math.Min(_agaDmaChangeCycle, Math.Min(PendingDdfWriteCycle,
                Math.Min(_pendingFmodeCycle, Math.Min(_pendingBplcon0Cycle, PendingOutputCycle))));
            return;
        }

        var dmaEnabled = _dmaEnabled;
        var planeCount = _effectivePlaneCount;
        var ecsSuperHires = TPath.EnhancedDisplay && !TPath.Aga && EcsSuperHires;
        if (ecsSuperHires)
            AdvanceEcsSuperHiresDdfControl(cycle, machine, dmaEnabled);
        else
            AdvanceDdfControl<TPath>(cycle, machine, dmaEnabled, planeCount, agaDmaRose);
        TryAcceptInput<TPath>(cycle, machine, planeCount, ecsSuperHires);

        if (_runActive || _hasPendingOutput)
        {
            if (planeCount == 0 && !_hasPendingOutput && !ecsSuperHires)
            {
                // OCS keeps the DDF phase with zero enabled planes. Only the
                // control edges can change the run until a plane is enabled.
                NextCycle = Math.Min(_pendingBplcon0Cycle, PendingDdfWriteCycle);
                if (_completionCycle != long.MaxValue)
                {
                    Publish(_completionCycle);
                }
                else
                {
                    var horizontal = machine.BeamColorClock;
                    var lineClocks = machine.ColorClocksPerLine;
                    PublishNextHorizontalMatch(cycle, horizontal, lineClocks, _ddfStop & _ddfMask);
                    PublishNextHorizontalMatch(cycle, horizontal, lineClocks, DdfHardStopCompareHorizontal);
                }
                return;
            }
            // An active sequencer must observe the next CCK. Register input
            // and accepted RAM output cannot precede that physical phase, so
            // repeated minimum calculations cannot select an earlier event.
            NextCycle = cycle + LightweightClock.CpuCyclesPerColorClock;
            System.Diagnostics.Debug.Assert(_pendingBplcon0Cycle >= NextCycle);
            System.Diagnostics.Debug.Assert(!_hasPendingOutput || _pendingOutputCycle >= NextCycle);
            return;
        }

        NextCycle = Math.Min(PendingDdfWriteCycle, TPath.Aga
            ? Math.Min(Math.Min(_agaDmaChangeCycle, _agaLateStartCycle),
                Math.Min(_pendingFmodeCycle, _pendingBplcon0Cycle)) : _pendingBplcon0Cycle);
        // The OCS hard-limit release is visible even with no DMA requests.
        if (NeedsHardStartRelease || NeedsDdfControl())
        {
            PublishNextInactiveControlCycle<TPath>(cycle, machine);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal bool OwnsPendingOutputSlot(long cycle)
        => _hasPendingOutput && _pendingOutputCycle == cycle;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal bool OwnsOutputSlot(long cycle)
        => _hasPendingOutput && _pendingOutputCycle == cycle || LastOutputCycle == cycle;

    internal uint GetPointer(int plane)
        => (uint)plane < (uint)_pointers.Length ? _pointers[plane] : 0;

    internal ushort GetDataLatch(int plane)
        => (uint)plane < (uint)_dataLatches.Length ? _dataLatches[plane] : (ushort)0;

    private void AdvanceDdfControl<TPath>(
        long cycle,
        LightweightA500Machine machine,
        bool dmaEnabled,
        int planeCount,
        bool agaDmaRose)
        where TPath : struct, ILightweightExecutionPath
    {
        var horizontal = machine.BeamColorClock;
        var hardLimits = !TPath.EnhancedDisplay || HardLimitsEnabled;
        var enhancedAgnus = TPath.Aga || TPath.EnhancedDisplay && _ecs;
        var agaStopMatch = enhancedAgnus && horizontal == (_ddfStop & _ddfMask);
        var agaStartMatch = enhancedAgnus && MatchesDdfStart(cycle, horizontal);
        if (agaStopMatch) _ddfWindowOpen = false;
        else if (agaStartMatch) _ddfWindowOpen = true;
        var lateStart = TPath.Aga && cycle == _agaLateStartCycle;
        if (lateStart) _agaLateStartCycle = long.MaxValue;
        if (_runActive && (!dmaEnabled || planeCount == 0 && _ecs))
        {
            if (TPath.Aga && !dmaEnabled)
                RememberInterruptedStop(cycle, _fetchUnit);
            RetireFetchRun();
        }
        if (!_startPermit && horizontal == (hardLimits ? DdfLimitReleaseHorizontal : 0))
        {
            _startPermit = true;
        }

        if (_runActive)
        {
            if (cycle < _completionCycle)
            {
                if (TPath.Aga && HoldsEnhancedFetchCounter(machine, horizontal))
                    HoldFetchCounter();
                if (_completionCycle == long.MaxValue)
                {
                    if (horizontal == (_ddfStop & _ddfMask))
                    {
                        ArmStop<TPath>(cycle, cycle);
                    }
                    else if (hardLimits && horizontal == DdfHardStopCompareHorizontal)
                        ArmStop<TPath>(cycle, cycle + LightweightClock.CpuCyclesPerColorClock);
                }
                // The running sequencer cannot start again at this CCK.
                // Keep the inactive-window tests out of its steady path.
                return;
            }
            _startPermit = false;
            RetireFetchRun();
        }

        var start = TPath.Aga ? agaStartMatch : MatchesDdfStart(cycle, horizontal);
        if (TPath.Aga)
        {
            // The DDF latch opens without DMA and remains open until the stop
            // comparator matches, even when the hard limit stops fetching.
            if (agaDmaRose && _ddfWindowOpen && !agaStartMatch)
                _agaLateStartCycle = cycle + LightweightClock.CpuCyclesPerColorClock;
            start |= lateStart && _ddfWindowOpen;
            if (hardLimits && horizontal < DdfLimitReleaseHorizontal)
                return;
            start |= hardLimits && horizontal == DdfLimitReleaseHorizontal && _ddfWindowOpen;
        }

        // A missed ECS DDFSTOP preserves the start latch across lines.
        if (!TPath.Aga && enhancedAgnus && hardLimits && horizontal == DdfLimitReleaseHorizontal)
            start |= _ddfWindowOpen;

        if (_startPermit && dmaEnabled && start &&
            (!(TPath.EnhancedDisplay && _ecs && hardLimits) || horizontal >= DdfLimitReleaseHorizontal) &&
            (planeCount != 0 || !_ecs) &&
            IsVerticalWindowOpen<TPath>(machine))
        {
            StartFetchRun(cycle, machine.BeamLine, TPath.Aga ? _fetchUnit : FetchUnitColorClocks);
        }
    }

    private void AdvanceEcsSuperHiresDdfControl(long cycle, LightweightA500Machine machine, bool dmaEnabled)
    {
        var horizontal = machine.BeamColorClock;
        var stopMatch = horizontal == (_ddfStop & _ddfMask);
        if (stopMatch) _ddfWindowOpen = false;
        if (MatchesDdfStart(cycle, horizontal)) _ddfWindowOpen = true;

        // SuperHires bypasses the horizontal hard limits. The programmed
        // window and the stop sequencer survive a scanline boundary.
        var outputEnabled = dmaEnabled && IsVerticalWindowOpen<EcsExecutionPath>(machine);
        var fetchGate = outputEnabled && _ddfWindowOpen;
        var gateRose = fetchGate && !_ecsSuperHiresFetchGate;
        _ecsSuperHiresFetchGate = fetchGate;

        if (_runActive)
        {
            if (cycle >= _completionCycle)
                RetireFetchRun();
            else if (!outputEnabled)
            {
                RememberInterruptedStop(cycle, FetchUnitColorClocks, sequencerLead: 1);
                RetireFetchRun();
            }
            else
            {
                if (HoldsEnhancedFetchCounter(machine, horizontal)) HoldFetchCounter();
                if (stopMatch && _completionCycle == long.MaxValue)
                    ArmStop<EcsExecutionPath>(cycle, cycle);
                return;
            }
        }

        if (gateRose) StartFetchRun(cycle, machine.BeamLine, FetchUnitColorClocks);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void StartFetchRun(long cycle, int line, int unitClocks)
    {
        _runActive = true;
        _ownerLine = line;
        _sequenceOriginCycle = cycle;
        if (_restartFetchUnits != 0)
        {
            _terminalUnitStartCycle = cycle + (_restartFetchUnits - 1) * unitClocks *
                LightweightClock.CpuCyclesPerColorClock;
            _completionCycle = _terminalUnitStartCycle + FetchUnitColorClocks *
                LightweightClock.CpuCyclesPerColorClock;
            _restartFetchUnits = 0;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void RetireFetchRun()
    {
        _runActive = false;
        _ownerLine = -1;
        _sequenceOriginCycle = long.MaxValue;
        _terminalUnitStartCycle = long.MaxValue;
        _completionCycle = long.MaxValue;
    }

    private void RememberInterruptedStop(long cycle, int unitClocks, int sequencerLead = 0)
    {
        // BPRUN drains for two CCKs after the DMA gate falls. A fetch-unit
        // boundary during the drain can advance or clear the pending stop.
        const int cck = LightweightClock.CpuCyclesPerColorClock;
        // The ECS stop sequencer reaches the end of a unit one CCK before
        // the final request address. Compare in the sequencer's phase.
        cycle += sequencerLead * cck;
        var retiresAt = cycle + 2 * cck;
        var unitCycles = unitClocks * cck;
        var unitPosition = (cycle - _sequenceOriginCycle) & (unitCycles - 1);
        var unitLastCycle = cycle + unitCycles - unitPosition - cck;
        var terminalStart = _terminalUnitStartCycle - sequencerLead * cck;
        _restartFetchUnits = terminalStart <= cycle
            ? (_completionCycle - cck <= retiresAt ? 0 : 1)
            : terminalStart <= retiresAt ||
                (unitLastCycle > cycle && unitLastCycle <= retiresAt) ? 1 : 2;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void HoldFetchCounter()
    {
        _sequenceOriginCycle += LightweightClock.CpuCyclesPerColorClock;
        if (_terminalUnitStartCycle != long.MaxValue)
        {
            _terminalUnitStartCycle += LightweightClock.CpuCyclesPerColorClock;
            _completionCycle += LightweightClock.CpuCyclesPerColorClock;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool HoldsEnhancedFetchCounter(LightweightA500Machine machine, int horizontal)
    {
        // The odd-length rollover does not change the horizontal low bit.
        // Its repeated request reaches this address phase one CCK earlier.
        var lineClocks = machine.ColorClocksPerLine;
        return horizontal == lineClocks - 2 && (lineClocks & 1) != 0;
    }

    private void TryAcceptInput<TPath>(
        long cycle,
        LightweightA500Machine machine,
        int planeCount,
        bool ecsSuperHires)
        where TPath : struct, ILightweightExecutionPath
    {
        if (!_runActive)
        {
            return;
        }

        // AdvanceDdfControl has already retired a completed run at this CCK.
        // Starts and sync recovery cannot place its origin after this cycle.
        System.Diagnostics.Debug.Assert(cycle >= _sequenceOriginCycle && cycle < _completionCycle);

        // The active-run invariant makes this delta non-negative. One CCK is two
        // CPU cycles, so an arithmetic shift is the exact phase conversion
        // without the signed-division correction sequence.
        var deltaCcks = (cycle - _sequenceOriginCycle) >> 1;
        var slot = (int)(deltaCcks & (FetchUnitColorClocks - 1));
        var plane = (int)((_fetchOrder >> (slot * 3)) & 7) - 1;
        if (TPath.Aga)
        {
            slot = (int)(deltaCcks & (_fetchPeriod - 1));
            if (slot >= _maxFetchPlanes) return;
            var sequence = _maxFetchPlanes == 8 ? 0x15372648u : _maxFetchPlanes == 4 ? 0x1324u : 0x12u;
            plane = (int)(sequence >> (slot * 4) & 15) - 1;
        }
        if ((uint)plane >= (uint)planeCount)
        {
            return;
        }

        var outputCycle = cycle + LightweightClock.CpuCyclesPerColorClock;
        var sharesRefresh = TPath.Aga || ecsSuperHires;
        if (!machine.CanBitplaneOwnOutputSlot(outputCycle, sharesRefresh))
        {
            return;
        }

        var repeatAddress = sharesRefresh && LastOutputCycle == cycle && _pendingPlane == plane &&
            HoldsEnhancedFetchCounter(machine, machine.BeamColorClock);
        _hasPendingOutput = true;
        _pendingPlane = plane; if (TPath.Aga) _pendingMode = _fmode;
        if (!repeatAddress) _pendingAddress = _pointers[plane];
        if (TPath.EnhancedDisplay && !TPath.Aga)
        {
            _pendingEcsRefresh = EcsRefreshTransfer.None;
            if (ecsSuperHires && machine.TryGetFollowingEcsRefreshAddress(out var refreshAddress, out var dataStrobe))
            {
                _pendingAddress = refreshAddress;
                _pendingEcsRefresh = dataStrobe ? EcsRefreshTransfer.Data : EcsRefreshTransfer.MaskedStrobe;
            }
        }
        var applyModulo = _terminalUnitStartCycle != long.MaxValue &&
            cycle >= _terminalUnitStartCycle + _terminalFetchOffset;
        _pendingModulo = !applyModulo ? (short)0 :
            TPath.Aga && (_pendingMode & 0x4000) != 0
                ? machine.GetScanDoubleModulo(machine.BeamLine)
                : machine.GetBitplaneModulo(plane);
        _pendingOutputCycle = outputCycle;
#if LIGHTWEIGHT_DIAGNOSTICS
        LastInputCycle = cycle;
#endif
    }

    private void CompleteOutput<TPath>(long cycle, LightweightA500Machine machine)
        where TPath : struct, ILightweightExecutionPath
    {
        var plane = _pendingPlane;
        var address = _pendingAddress;
        _hasPendingOutput = false;
        _pendingOutputCycle = long.MaxValue;
        var mode = TPath.Aga ? _pendingMode & 3 : 0;
        var bits = mode == 3 ? 64 : mode == 0 ? 16 : 32;
        if (TPath.Aga)
        {
            var moduloSlot = (int)(cycle >> 1) & 3;
            if (machine.TryGetAgaBitplaneRefreshAddress(out var refreshAddress, out var dataStrobe))
            {
                // Refresh supplies the address and leaves this phase's
                // bitplane modulo latch as it was four CCKs earlier.
                var previousModulo = _agaModuloLatches[moduloSlot];
                if (dataStrobe) LatchOutput<TPath>(machine, cycle, plane, refreshAddress, mode, bits);
                var refreshedPointer = dataStrobe
                    ? refreshAddress : AdvancePointer<TPath>(refreshAddress, mode, bits, previousModulo);
                _pointers[plane] = refreshedPointer;
                machine.SetBitplanePointerFromDma(plane, refreshedPointer);
                return;
            }
            _agaModuloLatches[moduloSlot] = _pendingModulo;
        }
        else if (TPath.EnhancedDisplay && _pendingEcsRefresh != EcsRefreshTransfer.None)
        {
            // Refresh supplies the address. A sync strobe masks BPLxDAT
            // on RGA, so that slot advances the pointer without loading data.
            var dataStrobe = _pendingEcsRefresh == EcsRefreshTransfer.Data;
            if (dataStrobe) LatchOutput<TPath>(machine, cycle, plane, address, mode, bits);
            else if (machine.BeamColorClock == LightweightBusArbiter.FirstRefreshHorizontal)
                machine.OnEcsHorizontalStrobeMasked();
            var refreshedPointer = MaskAddress(dataStrobe ? address : address + 2);
            _pointers[plane] = refreshedPointer;
            machine.SetBitplanePointerFromDma(plane, refreshedPointer);
            return;
        }

        LatchOutput<TPath>(machine, cycle, plane, address, mode, bits);
        var pointer = AdvancePointer<TPath>(address, mode, bits, _pendingModulo);
        _pointers[plane] = pointer;
        machine.SetBitplanePointerFromDma(plane, pointer);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private uint AdvancePointer<TPath>(uint address, int mode, int bits, short pendingModulo)
        where TPath : struct, ILightweightExecutionPath
    {
        var stride = (uint)(bits / 8);
        var modulo = unchecked((uint)pendingModulo);
        uint nextAddress;
        if (TPath.Aga && mode != 0)
        {
            // Alice adds the word offset and the wide address separately.
            // The terminal modulo cannot carry out of the offset bits.
            var offsetMask = stride - 1;
            var wideAddress = unchecked((address & ~offsetMask) + stride + (modulo & ~offsetMask));
            var wordOffset = unchecked(address + modulo) & offsetMask;
            nextAddress = wideAddress | wordOffset;
        }
        else
        {
            nextAddress = unchecked(address + stride + modulo);
        }
        return MaskAddress(nextAddress);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void LatchOutput<TPath>(LightweightA500Machine machine, long cycle, int plane, uint address, int mode, int bits)
        where TPath : struct, ILightweightExecutionPath
    {
        var wide = TPath.Aga ? machine.ReadAgaBitplane(address, mode) : machine.ReadChipWordBus(address);
        if (TPath.Trace) machine.TraceDma(LightweightDmaOwner.Bitplane, address, wide, bits, plane);
        var value = (ushort)(wide >> (bits - 16));
        _dataLatches[plane] = value;
        if (TPath.Aga) machine.OnBitplaneWideOutput(plane, wide, bits, cycle);
        else machine.OnBitplaneDataOutput(plane, value, cycle);
        LastOutputCycle = cycle;
#if LIGHTWEIGHT_DIAGNOSTICS
        LastPlane = plane;
        LastAddress = address;
#endif
    }

    private void ArmStop<TPath>(long cycle, long targetCycle)
        where TPath : struct, ILightweightExecutionPath
    {
        _ = cycle;
        var unitCycles = (TPath.Aga ? _fetchUnit : FetchUnitColorClocks) *
            LightweightClock.CpuCyclesPerColorClock;
        var delta = Math.Max(0, targetCycle - _sequenceOriginCycle);
        var units = (delta + unitCycles - 1) / unitCycles;
        _terminalUnitStartCycle = _sequenceOriginCycle + (units * unitCycles);
        _completionCycle = _terminalUnitStartCycle + unitCycles;
    }

    private bool IsVerticalWindowOpen<TPath>(LightweightA500Machine machine)
        where TPath : struct, ILightweightExecutionPath
    {
        if (!TPath.EnhancedDisplay || !_ecs) return _ocsVerticalWindowOpen;
        if (machine.DiwHighValid)
        {
            var window = machine.DmaDisplayWindow;
            return machine.BeamLine >= window.VerticalStart && machine.BeamLine < window.VerticalStop ||
                window.VerticalStop > 4096 && machine.BeamLine < window.VerticalStop - 4096;
        }
        var start = machine.GetCustomRegister(LightweightRegisters.Diwstrt) >> 8;
        var stop = LightweightDisplayWindow.DecodeOcsVerticalStop(
            machine.GetCustomRegister(LightweightRegisters.Diwstop));
        if (stop <= start)
        {
            stop += 0x100;
        }
        return machine.BeamLine >= start && machine.BeamLine < stop;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int GetSupportedPlaneCount<TPath>(ushort bplcon0)
        where TPath : struct, ILightweightExecutionPath
    {
        var count = (bplcon0 >> 12) & 7;
        if (TPath.Aga) { count |= (bplcon0 & 16) >> 1; return count <= _maxFetchPlanes ? count : 0; }
        if ((TPath.EnhancedDisplay && _ecs) && (bplcon0 & 0x8040) == 0x40) return Math.Min(count, 2);
        if ((bplcon0 & 0x8000) != 0) return count <= 4 ? count : 0;
        // OCS and ECS Agnus alias BPU=7 to four lores DMA channels. Denise still
        // decodes the six physical data latches, including retained BPL5/6DAT.
        return count == 7 ? 4 : count;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool ShouldClock()
        => _runActive || _hasPendingOutput || NeedsDdfControl();

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool NeedsDdfControl()
        => EcsSuperHires || (_ecs || _aga || _dmaEnabled) && (_effectivePlaneCount != 0 || !_ecs);

    private bool EcsSuperHires => _ecs && !_aga && _fetchOrder == SuperHiresFetchOrder;

    private bool HardLimitsEnabled => !_ecs || (_effectiveBplcon0 & 0x20) == 0;

    private bool NeedsHardStartRelease => !_startPermit && !_aga && !EcsSuperHires && HardLimitsEnabled;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool IsDmaEnabled(ushort dmacon)
        => (dmacon & (DmaconMaster | DmaconBitplane)) ==
            (DmaconMaster | DmaconBitplane);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private uint MaskAddress(uint address) => address & _addressMask;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static long NextCckAfter(long cycle)
        => LightweightBusArbiter.AlignToSlot(cycle + 1);

    private void PublishNextInactiveControlCycle<TPath>(
        long cycle,
        LightweightA500Machine machine)
        where TPath : struct, ILightweightExecutionPath
    {
        var horizontal = machine.BeamColorClock;
        var hardLimits = !TPath.EnhancedDisplay || HardLimitsEnabled;
        var lineClocks = machine.ColorClocksPerLine;
        var start = _ddfStart & _ddfMask;
        var release = hardLimits ? DdfLimitReleaseHorizontal : 0;
        if (TPath.Aga)
        {
            PublishNextHorizontalMatch(cycle, horizontal, lineClocks, start);
            if (_ddfWindowOpen)
                PublishNextHorizontalMatch(cycle, horizontal, lineClocks, _ddfStop & _ddfMask);
            if (!_startPermit || hardLimits && _ddfWindowOpen)
                PublishNextHorizontalMatch(cycle, horizontal, lineClocks, release);
            return;
        }
        if (TPath.EnhancedDisplay && EcsSuperHires)
        {
            PublishNextHorizontalMatch(cycle, horizontal, lineClocks, start);
            if (_ddfWindowOpen)
            {
                PublishNextHorizontalMatch(cycle, horizontal, lineClocks, _ddfStop & _ddfMask);
                if (_dmaEnabled) PublishNextHorizontalMatch(cycle, horizontal, lineClocks, 0);
            }
            return;
        }

        if (TPath.EnhancedDisplay && _ecs)
        {
            PublishNextHorizontalMatch(cycle, horizontal, lineClocks, start);
            if (_ddfWindowOpen)
                PublishNextHorizontalMatch(cycle, horizontal, lineClocks, _ddfStop & _ddfMask);
            if (!_startPermit || hardLimits && _ddfWindowOpen && _dmaEnabled)
                PublishNextHorizontalMatch(cycle, horizontal, lineClocks, release);
            return;
        }

        PublishNextHorizontalMatch(cycle, horizontal, lineClocks, _startPermit ? start : release);
    }

    private void PublishNextHorizontalMatch(long cycle, int horizontal, int lineClocks, int target)
    {
        if ((uint)target >= (uint)lineClocks)
        {
            return;
        }

        var delta = target - horizontal;
        if (delta <= 0)
        {
            delta += lineClocks;
        }
        Publish(cycle + ((long)delta * LightweightClock.CpuCyclesPerColorClock));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void Publish(long cycle)
        => NextCycle = Math.Min(NextCycle, cycle);

    // OCS resolves the sprite address after the DDF start latch. This can
    // cancel a sprite even when the first bitplane output is a later slot.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal bool BlocksOcsSpriteAddress(long outputCycle, int outputHorizontal)
    {
        if (_runActive)
        {
            return outputCycle < _completionCycle;
        }

        var ddfStart = _pendingDdfStartCycle == outputCycle ? _pendingDdfStart : _ddfStart;
        return _dmaEnabled && _ocsVerticalWindowOpen &&
            (_startPermit || outputHorizontal == DdfLimitReleaseHorizontal) &&
            MatchesDdfStart(outputCycle, outputHorizontal, ddfStart);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool MatchesDdfStart(long cycle, int horizontal)
        => MatchesDdfStart(cycle, horizontal, _ddfStart);

    // Neither comparator value can match on the clock before publication.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool MatchesDdfStart(long cycle, int horizontal, ushort ddfStart)
        => horizontal == (ddfStart & _ddfMask) &&
            cycle + LightweightClock.CpuCyclesPerColorClock != _pendingDdfStartCycle;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void ApplyDdfStart(long cycle)
    {
        if (_pendingDdfStartCycle > cycle) return;

        _ddfStart = _pendingDdfStart;
        _pendingDdfStartCycle = long.MaxValue;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void ApplyDdfStop(long cycle)
    {
        if (_pendingDdfStopCycle > cycle) return;

        _ddfStop = _pendingDdfStop;
        _pendingDdfStopCycle = long.MaxValue;
    }
}
