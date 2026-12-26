using CopperScreen;
using static CopperScreen.FeedbackRecording;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Machine = CopperMod.Amiga.Lightweight.LightweightA500Machine;

// Experimental adapters for the two specific disk editions. No guest code,
// media, memory dumps or recorded input sequences are part of the driver.
internal sealed partial class FeedbackCommand
{
    private const string Model = "gpt-6-luna";
    private const string Forest = "82DC1FAF56823653CD3B0B299E179932C1FAE117B03CAE220E121D96AE8B3A06";
    private const string Islands = "B0AD54F6F9412F5EF61C158AD9FE76F5FCA375B71680A819FD2A4C2787A88638";
#if COPPERPLAY_FEEDBACK
    private const int MaxSimulation = 2_000_000;
    private readonly string folder;
    private readonly CancellationToken cancel;
    private readonly List<byte> route = [];
    private readonly LongplayBudget budget = new();
    private readonly CopperScreenAiStartup api;
    private readonly string key;
    private int simulated;
    private readonly string edition, openingHash;
    private readonly int through;
    private int cleared;
    private static readonly JsonSerializerOptions Json = JsonSerializerOptions.Web;

    private FeedbackCommand(string directory, decimal grant, HttpClient http, CancellationToken token,
        string edition, string openingHash, int through)
    {
        this.edition = edition;
        this.openingHash = openingHash;
        this.through = through;
        folder = directory;
        cancel = token;
        api = new CopperScreenAiStartup(http)
        {
            TrialModel = CopperScreenAiModels.GameHintOptions.Single(x => x.Id == Model)
        };
        key = new CopperScreenAiKeyVault("CopperScreen/OpenAI/ApiKey").Read()
            ?? throw new InvalidOperationException("Missing CopperScreen API key.");
        budget.AttachLedger(Path.Combine(folder, "ledger"));
        budget.StartNavigationBudget(grant, Model);
        budget.DeferConsumption = true;
    }

#endif

    internal static async Task<int> Run(string[] args)
    {
        try { return await Execute(args); }
        catch (OperationCanceledException)
        {
            Console.Error.WriteLine("Run cancelled.");
            return 130;
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or ArgumentException or
            InvalidDataException or NotSupportedException or JsonException or CopperScreenAiException or HttpRequestException)
        {
            Console.Error.WriteLine(ex.Message);
            return 2;
        }
    }

    private static async Task<int> Execute(string[] args)
    {
        bool replay = args[0] == "--feedback-replay";
#if !COPPERPLAY_FEEDBACK
        if (!replay) throw new NotSupportedException(
            "Live driving requires the feedback-enabled CopperPlay package. See tools/LongplayProbe/README.md.");
#endif
        decimal grant = 0;
        int through = 0;
        int target = replay ? 5 : 6;
        if ((replay ? args.Length is < 5 or > 6 : args.Length is < 6 or > 8) ||
            args.Length > target && (!int.TryParse(args[target], NumberStyles.None, CultureInfo.InvariantCulture, out through) || through < 1) ||
            !replay && (!decimal.TryParse(args[5], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out grant)
                || grant <= 0 || decimal.Round(grant, 2) != grant))
            throw new ArgumentException("--feedback <opening> <ROM> <disk> <fresh folder> <total USD> [through [progress.json]] or --feedback-replay <opening> <ROM> <disk> <folder> [through]");

        string folder = Path.GetFullPath(args[4]);
        var opening = GameLongplayCheckpoint.Read(args[1]);
        if (opening.Journal.Requests != 0 || opening.Journal.Reasoning?.Outstanding != null ||
            opening.Journal.Learning != null || opening.Journal.Steps.Any(s => s.Swap != null))
            throw new InvalidDataException("A fresh gameplay opening is required.");
        var disk = CopperScreenDiskImageArchive.LoadDiskImage(args[3]);
        string edition = Convert.ToHexString(SHA256.HashData(disk.Data));
        if (edition is not (Forest or Islands))
            throw new NotSupportedException("No feedback adapter for this disk edition.");

        int stages = edition == Forest ? 8 : 28;
        if (through > stages) throw new ArgumentOutOfRangeException(nameof(through));
        if (through == 0) through = stages;

        using var stop = new CancellationTokenSource();
        void Cancel(object? sender, ConsoleCancelEventArgs e) { e.Cancel = true; stop.Cancel(); }
        Console.CancelKeyPress += Cancel;
        try
        {
            var options = CopperScreenStartupOptions.Parse(["--profile", "lightweight-a500-kickstart13",
                "--kickstart", args[2], "--floppy-sounds", "off", args[3]], AppContext.BaseDirectory);
            if (options.Error != null) throw new InvalidDataException(options.Error);
            using var session = new CopperScreenLightweightSession(options);
            using var game = session.CreateGameLongplay("", null, LongplayLimits.Default, opening);
            game.RestoreJournal(opening.Journal.Steps, stop.Token);
            using var seed = game.ForkForFeedback();
            string start = Hash(seed);
            string file = Path.Combine(folder, "route.json");
            if (replay)
            {
                int confirmed = await Verify(seed, Read(file, edition, start), stop.Token);
                // No target means a reproducibility check only. An explicit
                // target also requires independent evidence of reaching it.
                if (args.Length <= target || confirmed >= through) return 0;
                Console.Error.WriteLine($"Replay fell short of the requested {through} objectives.");
                return 3;
            }

#if COPPERPLAY_FEEDBACK
            using var initial = Fork(seed, Snapshot(seed));
            FeedbackRecording? previous = null;
            int verified = 0;
            if (args.Length == 8)
            {
                previous = Read(args[7], edition, start);
                verified = await Verify(initial, previous, stop.Token);
            }
            int first = edition == Forest ? Car.Read(initial).Course : RoundNumber(initial);
            if (first < 1 || first > through || first != verified + 1 ||
                (edition == Forest ? !Car.Read(initial).Grid : Player(initial) < 0))
                throw new InvalidDataException("Expected an active first round or a verified stage boundary.");

            Directory.CreateDirectory(folder);
            if (Directory.EnumerateFileSystemEntries(folder).Any())
                throw new IOException("Use a fresh output directory for a new grant.");
            using var lease = new FileStream(Path.Combine(folder, "run.lock"), FileMode.CreateNew, FileAccess.Write, FileShare.None);
            using var client = CopperScreenAiStartup.CreateClient();
            var driver = new FeedbackCommand(folder, grant, client, stop.Token, edition, start, through);
            if (previous != null) driver.route.AddRange(previous.Inputs);
            driver.cleared = first - 1;
            try
            {
                byte[] end = edition == Forest ? await driver.Race(initial, first) : await driver.Climb(initial, first);
                var result = driver.Write(file, end);
                if (await Verify(seed, result, stop.Token) < driver.cleared)
                    throw new InvalidDataException("Replay did not confirm the reported objectives.");
                driver.Report($"Replay verified {driver.cleared} objectives with state {result.End}");
                Console.WriteLine($"Reached {driver.cleared} of {stages} objectives. Requested through {through}.");
                return driver.cleared == through ? 0 : 3;
            }
            finally { Console.WriteLine(driver.budget.Summary); }
#else
            throw new NotSupportedException("No live driver available.");
#endif
        }
        finally { Console.CancelKeyPress -= Cancel; }
    }

    private static async Task<int> Verify(Machine seed, FeedbackRecording run, CancellationToken token)
    {
        var progress = new Progress(run.Edition == Forest);
        await Console.Out.WriteLineAsync($"Verifying {run.Inputs.Length} input fields.");
        run.Replay(seed, token, (guest, at) =>
        {
            int before = progress.Count;
            progress.Observe(guest, at);
            if (progress.Count != before)
                Console.WriteLine($"Replay observed objective {progress.Count} at field {at}.");
        });
        await Console.Out.WriteLineAsync($"Replay matched {run.Inputs.Length} fields, full state {run.End}.");
        await Console.Out.WriteLineAsync($"Input SHA-256 {Convert.ToHexString(SHA256.HashData(run.Inputs))}.");
        await Console.Out.WriteLineAsync($"Confirmed objectives {progress.Count}, fields [{progress.Crossings}].");
        return progress.Count;
    }

#if COPPERPLAY_FEEDBACK
    private FeedbackRecording Write(string file, byte[] end)
    {
        var result = new FeedbackRecording(edition, openingHash, route.ToArray(), Convert.ToHexString(SHA256.HashData(end)));
        result.Write(file);
        return result;
    }

    private void Advance(int stage, byte[] state)
    {
        cleared = stage;
        Write(Path.Combine(folder, "progress.json"), state);
        Report($"Cleared {stage}");
    }

    private void Step(Machine m, int input)
    {
        cancel.ThrowIfCancellationRequested();
        if (simulated >= MaxSimulation || route.Count >= MaxFields)
            throw new InvalidOperationException("Field limit reached.");
        Apply(m, input);
        simulated++;
    }

    private void Report(string label)
    {
        string line = FormattableString.Invariant(
            $"{label} at {route.Count}, simulated {simulated}, {budget.Requests} requests, USD {budget.EstimatedUsd}");
        File.AppendAllText(Path.Combine(folder, "events.log"), line + Environment.NewLine);
        Console.WriteLine(line);
    }

    private void Capture(Machine m, string label)
    {
        File.WriteAllBytes(Path.Combine(folder, $"{route.Count:D6}-{label}.png"), CopperScreenGameLongplay.Preview(m));
        Report(label);
    }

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
        if (!budget.CanRequest) throw new InvalidOperationException("Feedback grant paused.");
        using var result = await api.AskFeedbackAsync(key, budget, prompt, CopperScreenGameLongplay.Preview(m), schema, cancel);
        if (budget.Paused) throw new InvalidOperationException("Feedback grant paused.");
        var policy = result.RootElement.Deserialize<T>(Json) ?? throw new InvalidDataException("Missing feedback policy.");
        File.WriteAllBytes(Path.Combine(folder, $"policy-{budget.Requests:D4}.json"), JsonSerializer.SerializeToUtf8Bytes(policy, Json));
        budget.AcceptResponse();
        Report($"Plan {typeof(T).Name}");
        return policy;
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
