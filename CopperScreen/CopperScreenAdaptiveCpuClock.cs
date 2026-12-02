using System.Diagnostics;
using Copper68k;
using CopperMod.Amiga.Lightweight;

namespace CopperScreen;

internal sealed class CopperScreenAdaptiveCpuClock
{
    internal const int InitialMultiplier = 8;
    private const int MinimumMultiplier = 2;
    private const int MaximumMultiplier = 16384;
    private const int HeadroomFieldsBeforeIncrease = 4;
    private const int CompiledHeadroomFieldsBeforeIncrease = 2;

    private int _multiplier = InitialMultiplier;
    private int _headroomFields;
    private int _compiledHeadroomFields;
    private M68kJitStatistics _previousJit;
    private bool _fallbackBudgetExpired;

    internal void Reset()
    {
        _multiplier = InitialMultiplier;
        _previousJit = default;
        _fallbackBudgetExpired = false;
        ResetHeadroom();
    }

    internal void ExecuteFrame(LightweightA500Machine machine)
    {
        // Reserve half the field for the board and PCM if interpreter work
        // fills the budget, even when the accelerated clock is at its floor.
        var deadline = Stopwatch.GetTimestamp() + (long)(Stopwatch.Frequency * 0.5 / machine.VideoVBlankHz);
        _fallbackBudgetExpired = machine.ExecuteFrameWithFallbackBudget(deadline, MinimumMultiplier);
        if (_fallbackBudgetExpired)
        {
            _multiplier = MinimumMultiplier;
            ResetHeadroom();
        }
    }

    internal int? ObserveField(double workFraction, bool audioLow, bool cpuIdle, bool audioReserveHealthy = false,
        M68kJitStatistics jit = default)
    {
        var compiled = jit.CompiledInstructions - _previousJit.CompiledInstructions;
        var fallback = jit.FallbackInstructions - _previousJit.FallbackInstructions;
        _previousJit = jit;
        var next = _multiplier;
        if (workFraction > 0.95 || (audioLow && workFraction > 0.75))
        {
            // Return headroom quickly when a new workload, compilation or host load costs more.
            next = Math.Max(MinimumMultiplier, Math.Min(_multiplier - 1, (int)(_multiplier * 0.80 / workFraction)));
            ResetHeadroom();
        }
        else if (workFraction <= 0.72 && !audioLow && !cpuIdle)
        {
            // With half the PCM reserve available, use the shorter ramp for fields with at least 90% JIT retirements.
            var compiledHeadroom = audioReserveHealthy && !_fallbackBudgetExpired &&
                compiled > 0 && fallback >= 0 && fallback <= compiled / 9;
            _compiledHeadroomFields = compiledHeadroom ? _compiledHeadroomFields + 1 : 0;
            if (++_headroomFields == HeadroomFieldsBeforeIncrease ||
                _compiledHeadroomFields == CompiledHeadroomFieldsBeforeIncrease)
            {
                next = Math.Min(MaximumMultiplier, _multiplier + Math.Max(1, _multiplier / 4));
                ResetHeadroom();
            }
        }
        else
        {
            ResetHeadroom();
        }

        if (next == _multiplier)
            return null;

        _multiplier = next;
        return next;
    }

    private void ResetHeadroom()
    {
        _headroomFields = 0;
        _compiledHeadroomFields = 0;
    }
}
