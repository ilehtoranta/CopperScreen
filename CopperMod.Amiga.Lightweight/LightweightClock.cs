using System.Runtime.CompilerServices;

namespace CopperMod.Amiga.Lightweight;

internal sealed partial class LightweightClock
{
    private readonly byte _executionPath;
    private byte _dispatchPath;

    internal void TraceOutputs(bool enabled) => _dispatchPath = enabled ? (byte)4 : _executionPath;
    internal LightweightClock(bool enhancedDisplay = false, bool aga = false, bool fmv = false)
        => _dispatchPath = _executionPath = (byte)(fmv ? 3 : aga ? 2 : enhancedDisplay ? 1 : 0);

    // Keep the normal A500 grant as the first fitted branch in the caller.
    // The alternate trace specializations are only reached when explicitly armed.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal long AdvanceToCpuGrant(long candidate, LightweightA500Machine machine)
        => _dispatchPath == 0 ? AdvanceToCpuGrant<OcsExecutionPath>(candidate, machine) :
           _dispatchPath == 1 ? AdvanceToCpuGrant<EcsExecutionPath>(candidate, machine) :
           _dispatchPath == 2 ? AdvanceToCpuGrant<AgaExecutionPath>(candidate, machine) :
           AdvanceOptionalGrant(candidate, machine);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private long AdvanceOptionalGrant(long candidate, LightweightA500Machine machine)
        => _dispatchPath == 3 ? AdvanceToCpuGrant<FmvExecutionPath>(candidate, machine) :
           _executionPath == 0 ? AdvanceToCpuGrant<InspectorExecutionPath<OcsExecutionPath>>(candidate, machine) :
           _executionPath == 1 ? AdvanceToCpuGrant<InspectorExecutionPath<EcsExecutionPath>>(candidate, machine) :
           _executionPath == 2 ? AdvanceToCpuGrant<InspectorExecutionPath<AgaExecutionPath>>(candidate, machine) :
           AdvanceToCpuGrant<InspectorExecutionPath<FmvExecutionPath>>(candidate, machine);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void AdvanceTo(long target, LightweightA500Machine machine)
    {
        if (_dispatchPath == 0) AdvanceTo<OcsExecutionPath>(target, machine);
        else if (_dispatchPath == 1) AdvanceTo<EcsExecutionPath>(target, machine);
        else if (_dispatchPath == 2) AdvanceTo<AgaExecutionPath>(target, machine);
        else AdvanceOptional(target, machine);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void AdvanceOptional(long target, LightweightA500Machine machine)
    {
        if (_dispatchPath == 3) AdvanceTo<FmvExecutionPath>(target, machine);
        else if (_executionPath == 0) AdvanceTo<InspectorExecutionPath<OcsExecutionPath>>(target, machine);
        else if (_executionPath == 1) AdvanceTo<InspectorExecutionPath<EcsExecutionPath>>(target, machine);
        else if (_executionPath == 2) AdvanceTo<InspectorExecutionPath<AgaExecutionPath>>(target, machine);
        else AdvanceTo<InspectorExecutionPath<FmvExecutionPath>>(target, machine);
    }

    internal const int CpuCyclesPerColorClock = 2;
    internal const int CpuCyclesPerLine = 454;
    internal const int BeamReadbackLeadColorClocks = 4;
    private const int OcsSyncStopColorClock = CpuCyclesPerLine / CpuCyclesPerColorClock - BeamReadbackLeadColorClocks;
    internal const int PalShortFieldLines = 312;
    internal const int PalLongFieldLines = 313;
    internal const int PalLinesPerFrame = PalLongFieldLines;
    internal const long PalShortFieldCycles = (long)CpuCyclesPerLine * PalShortFieldLines;
    internal const long PalLongFieldCycles = (long)CpuCyclesPerLine * PalLongFieldLines;
    internal const long CpuCyclesPerFrame = PalLongFieldCycles;

    internal long Cycle { get; private set; }
    internal int Line { get; private set; }
    internal int ColorClock { get; private set; }
    internal long FrameStartCycle { get; private set; }
    internal long FrameNumber { get; private set; }
    internal int LinesThisField { get; private set; }
    internal bool IsLongField => _longField;
    internal int ColorClocksPerLine { get; private set; } = 227;
    internal int PreviousLineColorClocks { get; private set; } = 227;
    internal bool PreviousLineWasLong { get; private set; }
    internal bool AlternatingLines { get; private set; }
    internal bool IsLongLine { get; private set; }
    internal long LineStartCycle => Cycle - ColorClock * 2 - _cpuPhase;
    private bool _longField = true;
    private bool _ecsGeometry;
    private bool _programmableSync;
    internal bool SyncStopped { get; private set; }
    internal bool UsesFixedPalSync => !_ecsGeometry && !_externalSync && !_programmableSync;
    internal long BeamCycleOffset { get; private set; }
    internal long NextLineCycle => SyncStopped ? long.MaxValue : Cycle + Math.Max(2 - _cpuPhase,
        ColorClocksPerLine * 2 - (ColorClock * CpuCyclesPerColorClock + _cpuPhase));
    internal long NextFrameCycle
    {
        get
        {
            if (SyncStopped) return long.MaxValue;
            if (_executionPath != 0)
            {
                var remaining = Math.Max(1, LinesThisField - Line);
                var currentExtra = IsLongLine ? 1 : 0;
                var longLines = AlternatingLines ? (remaining + currentExtra) / 2 : currentExtra;
                var shortLineClocks = ColorClocksPerLine - currentExtra;
                var nominal = LineStartCycle + remaining * (long)shortLineClocks * 2 + longLines * 2;
                return nominal + Math.Max(0, ColorClock * 2 + _cpuPhase - ColorClocksPerLine * 2 + 2 - _cpuPhase);
            }
            var nominalEnd = FrameStartCycle +
                ((long)LinesThisField * CpuCyclesPerLine);
            if (nominalEnd > Cycle)
                return nominalEnd;

            // VPOSW can change LOF after the selected field's nominal end.
            // The beam cannot end retroactively, so the current rasterline is
            // allowed to finish and becomes the field boundary.
            var cyclesIntoLine = (ColorClock * CpuCyclesPerColorClock) + _cpuPhase;
            return Cycle + CpuCyclesPerLine - cyclesIntoLine;
        }
    }

    private int _cpuPhase;
    private bool _externalSync;
    private int _horizontalLimit = CpuCyclesPerLine / CpuCyclesPerColorClock;
    private long _syncStopCycle;

    internal void Reset(bool longField)
    {
        Cycle = 0;
        Line = 0;
        ColorClock = 0;
        FrameStartCycle = 0;
        FrameNumber = 0;
        LinesThisField = longField ? PalLongFieldLines : PalShortFieldLines;
        _cpuPhase = 0;
        _externalSync = SyncStopped = false;
        BeamCycleOffset = 0;
        _horizontalLimit = CpuCyclesPerLine / CpuCyclesPerColorClock;
        ColorClocksPerLine = 227;
        PreviousLineColorClocks = 227;
        PreviousLineWasLong = false;
        AlternatingLines = false;
        IsLongLine = false;
        _longField = longField;
        _ecsGeometry = false;
        _programmableSync = false;
    }

    internal void SelectLongField(bool longField)
    {
        _longField = longField;
        if (!_ecsGeometry) LinesThisField = longField ? PalLongFieldLines : PalShortFieldLines;
    }

    internal void ConfigureEcs(LightweightA500Machine machine, bool clearLongLine = false)
    {
        var beam = machine.GetCustomRegister(LightweightRegisters.Beamcon0);
        var variable = (beam & 0x80) != 0;
        var pal = (beam & 0x20) != 0;
        AlternatingLines = !variable && !pal && (beam & 0x800) == 0;
        if (variable || clearLongLine) IsLongLine = false;
        // In fixed timing, the new toggle enable is sampled at the next
        // line boundary. A write can leave the current long line intact.
        ColorClocksPerLine = variable ? machine.GetCustomRegister(LightweightRegisters.Htotal) + 1 :
            227 + (IsLongLine ? 1 : 0);
        LinesThisField = variable ? machine.GetCustomRegister(LightweightRegisters.Vtotal) + 1 :
            pal ? (_longField ? 313 : 312) : (_longField ? 263 : 262);
        if (variable && machine.InterlaceEnabled && _longField) LinesThisField++;
        _ecsGeometry = variable || !pal;
        _programmableSync = (beam & 0x0303) != 0; // Variable sync or inverted H/V polarity.
        if (!SyncStopped) _horizontalLimit = ColorClocksPerLine;
    }

    internal void ApplyHorizontalPosition(int horizontal)
    {
        // Retained Legacy BeamClock policy: clamp the nine-bit ECS position to
        // this line's extent. Reposition the raster without advancing owner time.
        horizontal = Math.Clamp(horizontal, 0, ColorClocksPerLine - 1);
        FrameStartCycle -= (horizontal - ColorClock) * CpuCyclesPerColorClock;
        ColorClock = horizontal;
    }

    internal void SetExternalSync(bool enabled, LightweightA500Machine machine)
    {
        _externalSync = enabled;
        if (!SyncStopped)
        {
            // A write at or after the OCS hold point takes effect on the next line.
            _horizontalLimit = enabled && _executionPath == 0 && ColorClock < OcsSyncStopColorClock
                ? OcsSyncStopColorClock : ColorClocksPerLine;
            return;
        }
        if (enabled) return;

        var heldCycles = Cycle - _cpuPhase - _syncStopCycle;
        if (_executionPath == 0)
        {
            // Reported H0 precedes the vertical strobe. The owner still has
            // the end of this line to retire after the horizontal counter resumes.
            ColorClock = OcsSyncStopColorClock;
            FrameStartCycle += heldCycles;
        }
        else FrameStartCycle += heldCycles + CpuCyclesPerLine;
        BeamCycleOffset = (BeamCycleOffset + heldCycles) % CpuCyclesPerLine;
        SyncStopped = false;
        _horizontalLimit = ColorClocksPerLine;
        machine.OnBeamSyncChanged(Cycle);
    }

    // A pending CPU transfer uses the same physical CCK completion routine as
    // device-only advancement. Stay inside that loop while waiting instead of
    // re-entering the arbitrary-target AdvanceTo routine for every stolen slot.
    // Share one wait kernel per fitted execution path instead of copying the
    // ownership/CCK loop into the selector and CPU grant helper.
    [System.Runtime.CompilerServices.MethodImpl(
        System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    internal long AdvanceToCpuGrant<TPath>(long firstCandidate, LightweightA500Machine machine)
        where TPath : struct, ILightweightExecutionPath
    {
        machine.UpdateCpuRequestCandidate(firstCandidate);
        if (machine.HasClockedStorage)
            return AdvanceStorageCpuGrant<TPath>(firstCandidate, machine);

        // Unclocked storage cannot retire a separate event on an equal target.
        // Bypass the generic storage dispatcher, including its second feature test.
        if (firstCandidate != Cycle) AdvanceClockTo<TPath>(firstCandidate, machine);
        System.Diagnostics.Debug.Assert(_cpuPhase == 0);
        while (machine.IsCpuOutputOwned(Cycle))
        {
            var next = Cycle + CpuCyclesPerColorClock;
            machine.UpdateCpuRequestCandidate(next);
            Cycle = next;
            CompleteColorClock<TPath>(machine);
        }
        return Cycle;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private long AdvanceStorageCpuGrant<TPath>(long firstCandidate, LightweightA500Machine machine)
        where TPath : struct, ILightweightExecutionPath
    {
        AdvanceTo<TPath>(firstCandidate, machine);
        System.Diagnostics.Debug.Assert(_cpuPhase == 0);
        while (machine.IsCpuOutputOwned(Cycle) || machine.AkikoOwnsOutput(Cycle))
        {
            var next = Cycle + CpuCyclesPerColorClock;
            machine.UpdateCpuRequestCandidate(next);
            AdvanceTo<TPath>(next, machine);
        }
        return Cycle;
    }

    [System.Runtime.CompilerServices.MethodImpl(
        System.Runtime.CompilerServices.MethodImplOptions.AggressiveOptimization)]
    internal void AdvanceTo<TPath>(long targetCycle, LightweightA500Machine machine)
        where TPath : struct, ILightweightExecutionPath
    {
        if (!machine.HasClockedStorage)
        { AdvanceClockTo<TPath>(targetCycle, machine); return; }
        while (true)
        {
            var boundary = Math.Min(targetCycle, machine.NextStorageCycle);
            AdvanceClockTo<TPath>(boundary, machine);
            // Storage is not restricted to an Agnus CCK edge. In particular a
            // STOPped CPU must observe an odd-cycle completion without waiting
            // for another bus access. Even edges may already have retired it.
            if (machine.NextStorageCycle == Cycle) machine.TickStorage(Cycle);
            if (Cycle == targetCycle) return;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private void AdvanceClockTo<TPath>(long targetCycle, LightweightA500Machine machine)
        where TPath : struct, ILightweightExecutionPath
    {
        if (targetCycle < Cycle)
            throw new InvalidOperationException("The lightweight clock cannot move backwards.");

        // CPU accesses can stop on either CPU-cycle phase. Finish such a
        // partial CCK first, then keep the steady path to one add and one
        // boundary test per complete CCK. Active display workloads execute
        // this loop about 71,000 times per PAL frame.
        if (_cpuPhase != 0 && Cycle < targetCycle)
        {
            var remaining = CpuCyclesPerColorClock - _cpuPhase;
            var available = targetCycle - Cycle;
            if (available < remaining)
            {
                Cycle = targetCycle;
                _cpuPhase += (int)available;
                return;
            }

            Cycle += remaining;
            _cpuPhase = 0;
            CompleteColorClock<TPath>(machine);
        }

        // Canonical cycles are nonnegative and targetCycle is at least Cycle.
        // Compute the complete-CCK limit once instead of subtracting per CCK.
        var lastCompleteCckStart = targetCycle - CpuCyclesPerColorClock;
        while (Cycle <= lastCompleteCckStart)
        {
            Cycle += CpuCyclesPerColorClock;
            CompleteColorClock<TPath>(machine);
        }

        if (Cycle < targetCycle)
        {
            _cpuPhase = (int)(targetCycle - Cycle);
            Cycle = targetCycle;
        }
    }

    [System.Runtime.CompilerServices.MethodImpl(
        System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private void CompleteColorClock<TPath>(LightweightA500Machine machine)
        where TPath : struct, ILightweightExecutionPath
    {
        ColorClock++;
        if (ColorClock >= _horizontalLimit) CompleteRasterBoundary<TPath>(machine);
        if (Cycle >= machine.NextDeviceCycle)
        {
            machine.TickDevices<TPath>(Cycle);
        }
        // Only the inspector specialization observes DAC pins. Read after
        // device output, including during CPU waits and manual playback.
        if (TPath.Trace && (Cycle & 62) == 0) machine.TracePaula(Cycle);
    }

    // Raster rollover is rare; keep its callbacks out of the steady CCK kernel.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void CompleteRasterBoundary<TPath>(LightweightA500Machine machine)
        where TPath : struct, ILightweightExecutionPath
    {
        if (SyncStopped) ColorClock = 0;
        else if (_externalSync && (TPath.EnhancedDisplay || ColorClock == OcsSyncStopColorClock))
        {
            ColorClock = 0;
            SyncStopped = true;
            _syncStopCycle = Cycle;
            _horizontalLimit = 1;
            machine.OnBeamSyncChanged(Cycle);
        }
        else
        {
            PreviousLineColorClocks = ColorClocksPerLine;
            if (TPath.EnhancedDisplay) PreviousLineWasLong = IsLongLine;
            ColorClock = 0;
            if (!TPath.EnhancedDisplay && _externalSync) _horizontalLimit = OcsSyncStopColorClock;
            Line++;
            machine.OnLineCompleted(Cycle);
            if (Line >= LinesThisField)
            {
                Line = 0;
                FrameStartCycle = Cycle;
                FrameNumber++;
                machine.OnFrameCompleted(Cycle);
            }
            if (TPath.EnhancedDisplay && (AlternatingLines | IsLongLine))
            {
                IsLongLine = AlternatingLines && !IsLongLine;
                ColorClocksPerLine = 227 + (IsLongLine ? 1 : 0);
                _horizontalLimit = ColorClocksPerLine;
                machine.OnRasterTimingChanged(Cycle);
            }
        }
        machine.CompleteOutputIfDue(Cycle);
    }
}
