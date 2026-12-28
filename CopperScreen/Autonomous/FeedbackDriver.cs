using System.Security.Cryptography;
using System.Text.Json;
using static CopperScreen.FeedbackRecording;
using Machine = CopperMod.Amiga.Lightweight.LightweightA500Machine;

namespace CopperScreen;

// This is the only planner for both the interactive Longplay and the probe.
// The host owns the key, ledger, cancellation and retention of trial evidence.
internal sealed partial class FeedbackDriver
{
    internal const string Model = "gpt-6-luna";
    internal const string Forest = "82DC1FAF56823653CD3B0B299E179932C1FAE117B03CAE220E121D96AE8B3A06";
    internal const string Islands = "B0AD54F6F9412F5EF61C158AD9FE76F5FCA375B71680A819FD2A4C2787A88638";

    internal static int Stages(string edition) => edition switch
    {
        Forest => 8, Islands => 28,
        _ => throw new NotSupportedException("No autonomous driver for this disk edition.")
    };

    internal static string? Identify(Machine machine)
    {
        if (machine.Cd32Region != null || machine.LongplayHasPrivateMedia || !machine.IsAdfMounted ||
            machine.CpuModel != Copper68k.M68kCpuModel.M68000 || machine.IsA600 ||
            !machine.TryInspectCodeWord(0xc7fffe, out _) ||
            machine.GetDriveFormat(0) != CopperMod.Amiga.Lightweight.LightweightFloppyFormat.Adf)
            return null;
        return IdentifyDisk(machine.ExportAdf());
    }

    internal static string? IdentifyDisk(ReadOnlySpan<byte> image)
    {
        string digest = Convert.ToHexString(SHA256.HashData(image));
        return digest is Forest or Islands ? digest : null;
    }

    internal static bool Ready(Machine guest, string edition, int completed) => edition switch
    {
        Forest => Car.Read(guest) is { Grid: true } car && car.Course == completed + 1,
        Islands => RoundNumber(guest) == completed + 1 && Player(guest) >= 0,
        _ => false
    };

    // An incremental check starts on the last independently verified grid
    // or active round. A cold replay always starts at objective one.
    internal static Progress Verify(Machine guest, FeedbackRecording run, CancellationToken token,
        int completed = 0, Action<int, int>? crossing = null, Action<Machine, int>? sample = null)
    {
        if (completed < 0 || completed >= Stages(run.Edition) || Identify(guest) != run.Edition)
            throw new InvalidDataException("Invalid replay boundary.");
        var progress = new Progress(run.Edition == Forest, completed);
        run.Replay(guest, token, (machine, at) =>
        {
            int before = progress.Count;
            progress.Observe(machine, at);
            if (progress.Count != before) crossing?.Invoke(progress.Count, at);
            if (at > 0) sample?.Invoke(machine, at);
        });
        return progress;
    }

#if COPPERPLAY_FEEDBACK
    private const int MaxSimulation = 2_000_000;
    private readonly CancellationToken cancel;
    private readonly List<byte> route = [];
    private readonly LongplayBudget budget;
    private readonly CopperScreenAiStartup api;
    private readonly string key, edition;
    private readonly int through;
    private int simulated;
    private string openingHash = "";
    private static readonly JsonSerializerOptions Json = JsonSerializerOptions.Web;

    internal int Cleared { get; private set; }
    internal required Action<int, FeedbackRecording> Boundary { get; init; }
    internal Action<string, int, int, Machine?>? Notice { get; init; }
    internal Action<int, int>? TrialProgress { get; init; }
    internal Action<int, byte[]>? Policy { get; init; }
    internal Action<Machine, int, int>? Preview { get; init; }

    internal FeedbackDriver(HttpClient http, string key, LongplayBudget budget, string edition, int through,
        CancellationToken token)
    {
        if (through < 1 || through > Stages(edition)) throw new ArgumentOutOfRangeException(nameof(through));
        this.edition = edition;
        this.through = through;
        this.key = key;
        this.budget = budget;
        cancel = token;
        api = new CopperScreenAiStartup(http)
        {
            TrialModel = CopperScreenAiModels.GameHintOptions.Single(x => x.Id == Model)
        };
    }

    internal async Task<FeedbackRecording> Drive(Machine initial, int verified, FeedbackRecording? previous)
    {
        cancel.ThrowIfCancellationRequested();
        if (openingHash.Length != 0 || verified < 0 || verified >= through || Identify(initial) != edition ||
            !Ready(initial, edition, verified) || (verified == 0) != (previous == null))
            throw new InvalidDataException("Expected an active first round or a verified stage boundary.");
        openingHash = Hash(initial);
        if (previous != null)
        {
            previous.Validate();
            if (previous.Edition != edition || previous.End != openingHash)
                throw new InvalidDataException("The recording does not match the current game.");
            route.AddRange(previous.Inputs);
            openingHash = previous.Start;
        }
        Cleared = verified;
        if (budget.State is not { PricingModel: Model, SpendingUsd: not null } || !budget.CanRequest)
            throw new InvalidOperationException("The Luna spending limit is paused.");
        budget.DeferConsumption = true;
        try
        {
            // Search restarts at a completed boundary. A billed decision from
            // an abandoned trial must never drive a different simulation.
            if (budget.State.Pending != null) budget.AcceptResponse();
            byte[] end = edition == Forest ? await Race(initial, verified + 1) : await Climb(initial, verified + 1);
            return Recording(end);
        }
        finally { budget.DeferConsumption = false; }
    }

    private FeedbackRecording Recording(byte[] state) =>
        new(edition, openingHash, route.ToArray(), Convert.ToHexString(SHA256.HashData(state)));

    private void Advance(int stage, byte[] state)
    {
        cancel.ThrowIfCancellationRequested();
        Boundary(stage, Recording(state));
        Cleared = stage;
        Report($"Cleared {stage}");
    }

    private void Step(Machine m, int input)
    {
        cancel.ThrowIfCancellationRequested();
        if (simulated >= MaxSimulation || route.Count >= MaxFields)
            throw new InvalidOperationException("Field limit reached.");
        Apply(m, input);
        simulated++;
        if ((simulated & 31) == 0) TrialProgress?.Invoke(route.Count, simulated);
    }

    internal void Report(string label) => Notice?.Invoke(label, route.Count, simulated, null);

    private void Capture(Machine m, string label) =>
        Notice?.Invoke(label, route.Count, simulated, m);

    // Sample an already loaded guest on the selected branch. Show a
    // trial's starting position before any speculative input is applied.
    private void Show(Machine guest) => Preview?.Invoke(guest, route.Count, simulated);

    // The guest may enable input while the screen is still fading in.
    // Wait on a disposable copy so the policy can act from the first field.
    private Machine LookAhead(Machine m, int fields)
    {
        var preview = Fork(m, Snapshot(m));
        try
        {
            for (int i = 0; i < fields; i++) Step(preview, 0);
            return preview;
        }
        catch
        {
            preview.Dispose();
            throw;
        }
    }

    private async Task<T> Ask<T>(Machine m, string prompt, object schema) where T : class
    {
        cancel.ThrowIfCancellationRequested();
        if (!budget.CanRequest) throw new InvalidOperationException("The Luna spending limit is paused.");
        Show(m);
        Report("Waiting for Luna");
        try
        {
            using var result = await api.AskFeedbackAsync(key, budget, prompt, CopperScreenGameLongplay.Preview(m), schema, cancel);
            if (budget.Paused) throw new InvalidOperationException("The Luna spending limit is paused.");
            var policy = result.RootElement.Deserialize<T>(Json) ?? throw new InvalidDataException("Missing feedback policy.");
            Policy?.Invoke(budget.Requests, JsonSerializer.SerializeToUtf8Bytes(policy, Json));
            Report($"Plan {typeof(T).Name}");
            return policy;
        }
        finally
        {
            if (!budget.Paused && budget.State?.Pending != null) budget.AcceptResponse();
        }
    }

    private static object Schema(object fields) => new
    {
        type = "object", additionalProperties = false,
        required = fields.GetType().GetProperties().Select(p => p.Name).ToArray(), properties = fields
    };
    private static object Range(int minimum, int maximum) => new { type = "integer", minimum, maximum };
    private static object Choice(params string[] values) => new { type = "string", @enum = values };
#endif
}
