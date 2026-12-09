namespace CopperMod.Amiga.Lightweight;

public sealed partial class LightweightA500Machine
{
    private const int AgaHorizontalBlankStart = 15, AgaHorizontalBlankStop = 92;

    /// <summary>The nominal fixed horizontal blank interval in low-resolution raster samples.</summary>
    public (int Start, int Stop)? FixedHorizontalBlank
        => IsEcsAgnus && (_registers.Read(LightweightRegisters.Beamcon0) & 0x4080) != 0
            ? null
            : IsAga ? (AgaHorizontalBlankStart, AgaHorizontalBlankStop)
            : (IsEcsAgnus || IsEcsDenise ? 0 : LightweightVideo.OcsHorizontalBlankStart, LightweightVideo.OcsHorizontalBlankStop);

    /// <summary>Current digital horizontal sync assertion, before pin polarity selection.</summary>
    public bool ProgrammableHorizontalSyncActive => IsEcsAgnus && (_registers.Read(LightweightRegisters.Beamcon0) & 0x100) != 0
        ? InRasterInterval(_clock.ColorClock, _registers.Read(LightweightRegisters.Hsstrt), _registers.Read(LightweightRegisters.Hsstop))
        : false;

    /// <summary>Current digital vertical sync assertion, before pin polarity selection.</summary>
    public bool ProgrammableVerticalSyncActive
    {
        get
        {
            if (!IsEcsAgnus || (_registers.Read(LightweightRegisters.Beamcon0) & 0x200) == 0)
                return false;
            var line = _clock.Line;
            if (InterlaceEnabled && !_clock.IsLongField && _clock.ColorClock < _registers.Read(LightweightRegisters.Hcenter))
                line = line == 0 ? _clock.LinesThisField - 1 : line - 1;
            return InRasterInterval(line, _registers.Read(LightweightRegisters.Vsstrt), _registers.Read(LightweightRegisters.Vsstop));
        }
    }

    internal bool IsRasterBlanked<TPath>(int line, int x)
        where TPath : struct, ILightweightExecutionPath
    {
        var beam = IsEcsAgnus ? _registers.Read(LightweightRegisters.Beamcon0) : (ushort)0x20;
        var vertical = (beam & 0x1000) != 0
            ? InRasterInterval(line, _registers.Read(LightweightRegisters.Vbstrt), _registers.Read(LightweightRegisters.Vbstop))
            : line < ((beam & 0x20) != 0 ? 26 : 21) || line >= ((beam & 0x20) != 0 ? 311 : 261);
        var horizontal = (beam & 0x4000) != 0
            ? InRasterInterval(x / 2, _registers.Read(LightweightRegisters.Hbstrt), _registers.Read(LightweightRegisters.Hbstop))
            : TPath.Aga ? IsInFixedAgaHorizontalBlank(x) : x < 98;
        return vertical || horizontal;
    }

    private bool IsInFixedAgaHorizontalBlank(int x)
    {
        if (x >= AgaHorizontalBlankStop) return false;
        if (x > AgaHorizontalBlankStart) return true;
        // NTSC alternates 227 and 228 CCK Agnus lines. The fixed Lisa blank
        // starts at the same output sample following either line length.
        var precedingLineOffset = _clock.AlternatingLines ? 2 * _clock.PreviousLineColorClocks - 455 : 0;
        return x >= AgaHorizontalBlankStart - precedingLineOffset;
    }

    private static bool InRasterInterval(int value, int start, int stop)
        => start <= stop ? value >= start && value < stop : value >= start || value < stop;

    // Hardwired Agnus RVB comparator: PAL 25, NTSC 20. Denise's visible
    // output begins on the following line. The fitted oscillator stays PAL.
    internal int SpriteControlReloadLine => IsEcsAgnus &&
        (_registers.Read(LightweightRegisters.Beamcon0) & 0x20) == 0 ? 20 : 25;

    private bool ReadLatchedLightPen => _lightPenLatched && (_video.EffectiveBplcon0 & 8) != 0 &&
        (!IsEcsAgnus || (_registers.Read(LightweightRegisters.Beamcon0) & 0x2000) == 0);
}
