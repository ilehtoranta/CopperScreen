using System.Diagnostics;
using CopperMod.Amiga.Lightweight;

namespace CopperScreen;

internal sealed class CopperScreenAdaptiveCpuClock
{
    internal const int InitialMultiplier = 8;
    private const int MinimumMultiplier = 2;
    private const int MaximumMultiplier = 8192;
    private const int HeadroomFieldsBeforeIncrease = 4;

    private int _multiplier = InitialMultiplier;
    private int _headroomFields;

    internal void Reset()
    {
        _multiplier = InitialMultiplier;
        _headroomFields = 0;
    }

    internal void ExecuteFrame(LightweightA500Machine machine)
    {
        // Reserve half the field for the board and PCM if interpreter work
        // fills the budget, even when the accelerated clock is at its floor.
        var deadline = Stopwatch.GetTimestamp() + (long)(Stopwatch.Frequency * 0.5 / machine.VideoVBlankHz);
        if (machine.ExecuteFrameWithFallbackBudget(deadline, MinimumMultiplier))
        {
            _multiplier = MinimumMultiplier;
            _headroomFields = 0;
        }
    }

    internal int? ObserveField(double workFraction, bool audioLow, bool cpuIdle)
    {
        var next = _multiplier;
        if (workFraction > 0.95 || (audioLow && workFraction > 0.75))
        {
            // Return headroom quickly when a new workload, compilation or host load costs more.
            next = Math.Max(MinimumMultiplier, Math.Min(_multiplier - 1, (int)(_multiplier * 0.80 / workFraction)));
            _headroomFields = 0;
        }
        else if (workFraction <= 0.72 && !audioLow && !cpuIdle)
        {
            if (++_headroomFields == HeadroomFieldsBeforeIncrease)
            {
                next = Math.Min(MaximumMultiplier, _multiplier + Math.Max(1, _multiplier / 4));
                _headroomFields = 0;
            }
        }
        else
        {
            _headroomFields = 0;
        }

        if (next == _multiplier)
            return null;

        _multiplier = next;
        return next;
    }
}
