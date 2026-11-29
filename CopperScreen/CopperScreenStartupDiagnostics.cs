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
    internal const int MaxCpuDelayCycles = (int)LightweightClock.PalLongFieldCycles - 1;

    internal CopperScreenStartupDiagnostics Effective => Enabled ? this : Default;

    internal CopperScreenStartupDiagnostics Validate()
    {
        if (!Enum.IsDefined(RamPattern))
            throw new InvalidOperationException("Select a startup RAM pattern.");
        if (CpuDelayCycles < 0 || CpuDelayCycles > MaxCpuDelayCycles)
            throw new InvalidOperationException($"CPU boot delay must be between 0 and {MaxCpuDelayCycles} motherboard cycles.");
        return this;
    }
}
