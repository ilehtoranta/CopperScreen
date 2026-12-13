using System.Text.Json.Serialization;
using CopperMod.Amiga.Lightweight;

namespace CopperScreen;

internal sealed record CopperScreenStartupDiagnostics(
    bool Enabled = false,
    [property: JsonConverter(typeof(JsonStringEnumConverter<StartupRamPattern>))]
    StartupRamPattern RamPattern = StartupRamPattern.Seeded,
    uint RamSeed = 42,
    int CpuDelayCycles = 0)
{
    internal static readonly CopperScreenStartupDiagnostics Default = new();

    // Disabled profiles may keep the previous board's delay. The desktop
    // startup diagnostic applies to PAL computer profiles, not CD32 boots.
    internal static int MaxCpuDelayCycles(DmaChipModel chip, bool enabled)
        => (int)(enabled && chip != DmaChipModel.EcsAgnus &&
            LightweightAgnus.PalRomStartsWithShortField(CopperScreenLightweightSession.GetAgnusModel(chip))
            ? LightweightClock.PalShortFieldCycles : LightweightClock.PalLongFieldCycles) - 1;

    internal CopperScreenStartupDiagnostics Effective => Enabled ? this : Default;

    internal CopperScreenStartupDiagnostics Validate(DmaChipModel chip)
    {
        if (!Enum.IsDefined(RamPattern))
            throw new InvalidOperationException("Select a startup RAM pattern.");
        var max = MaxCpuDelayCycles(chip, Enabled);
        if (CpuDelayCycles < 0 || CpuDelayCycles > max)
            throw new InvalidOperationException($"CPU boot delay must be between 0 and {max} motherboard cycles.");
        return this;
    }
}
