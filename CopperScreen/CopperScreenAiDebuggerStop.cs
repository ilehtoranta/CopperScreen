using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CopperScreen;

internal sealed record CopperScreenAiDebuggerLocation(
    string Reason, string Pc, long Field, int Line, int ColorClock,
    CopperScreenAiDebuggerAccess? WatchAccess, IReadOnlyList<string> Instructions);

internal sealed record CopperScreenAiDebuggerAccess(string Operation, string InstructionPc, string Address, int Bytes);
internal sealed record CopperScreenAiDebuggerDifference(string Field, string? Baseline, string? Current);

// Keep only the reviewed projection, never the debugger's full report or buffers.
internal sealed class CopperScreenAiDebuggerStop
{
    private static readonly JsonSerializerOptions PreviewOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private CopperScreenAiDebuggerStop(CopperScreenAiDebuggerLocation location, Dictionary<string, string> registers)
        => (Location, _registers) = (location, registers);

    internal CopperScreenAiDebuggerLocation Location { get; }
    private readonly Dictionary<string, string> _registers;

    internal static CopperScreenAiDebuggerStop? Capture(CopperScreenDebugSnapshot snapshot)
    {
        if (snapshot.StopContext is not { } stop) return null;
        var cpu = snapshot.Cpu;
        var instructions = stop.Instructions.Take(6)
            .Select(line => line.Length <= 120 ? line : line[..120]).ToArray();
        var access = stop.Access is { } hit
            ? new CopperScreenAiDebuggerAccess(hit.Kind.ToString(), Hex(hit.InstructionPc), Hex(hit.Address), hit.Bytes) : null;
        var location = new CopperScreenAiDebuggerLocation(
            stop.RegistersEdited ? "Registers edited while paused" : stop.ExecutionStop?.ToString() ?? "Manual pause",
            Hex(cpu.ProgramCounter), stop.Beam.Field, stop.Beam.Line, stop.Beam.ColorClock, access, instructions);
        var registers = new Dictionary<string, string>
        {
            ["LastPC"] = Hex(cpu.LastInstructionProgramCounter),
            ["LastOpcode"] = $"${cpu.LastOpcode:X4}",
            ["SR"] = $"${cpu.StatusRegister:X4} {cpu.Flags}",
            ["Cycles"] = cpu.Cycles.ToString(CultureInfo.InvariantCulture),
            ["CPU state"] = cpu.Halted ? "Halted" : cpu.Stopped ? "Stopped" : "Ready"
        };
        for (var i = 0; i < Math.Min(8, cpu.DataRegisters.Length); i++) registers[$"D{i}"] = Hex(cpu.DataRegisters[i]);
        for (var i = 0; i < Math.Min(8, cpu.AddressRegisters.Length); i++) registers[$"A{i}"] = Hex(cpu.AddressRegisters[i]);
        return new(location, registers);
    }

    internal CopperScreenAiDebuggerStopRequest Explain() => new(
        JsonSerializer.Serialize(new { stop = Location, registers = _registers }, PreviewOptions),
        Compare: false);

    internal CopperScreenAiDebuggerStopRequest CompareWith(CopperScreenAiDebuggerStop current)
    {
        var differences = new List<CopperScreenAiDebuggerDifference>();
        void Check(string field, string? before, string? after)
        {
            if (before != after) differences.Add(new(field, before, after));
        }

        Check("PC", Location.Pc, current.Location.Pc);
        foreach (var register in _registers.Keys.Union(current._registers.Keys))
            Check(register, _registers.GetValueOrDefault(register), current._registers.GetValueOrDefault(register));
        return new(JsonSerializer.Serialize(new
        {
            baseline = Location,
            current = current.Location,
            changedCpuFields = differences,
            unchangedCpuFieldsOmitted = true
        }, PreviewOptions), Compare: true);
    }

    private static string Hex(uint address) => $"${address:X8}";
}

internal sealed record CopperScreenAiDebuggerStopRequest(string Preview, bool Compare);
