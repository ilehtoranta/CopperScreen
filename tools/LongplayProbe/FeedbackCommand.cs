using CopperScreen;
using static CopperScreen.FeedbackDriver;
using static CopperScreen.FeedbackRecording;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Machine = CopperMod.Amiga.Lightweight.LightweightA500Machine;

// Only the probe stores diagnostics and policies. The interactive driver
// uses the private Longplay checkpoint and the existing desktop ledger.
internal static class FeedbackCommand
{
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
        if (opening.Journal.Feedback != null || opening.Journal.Requests != 0 || opening.Journal.Reasoning?.Outstanding != null ||
            opening.Journal.Learning != null || opening.Journal.Steps.Any(s => s.Swap != null))
            throw new InvalidDataException("A fresh gameplay opening is required.");
        var disk = CopperScreenDiskImageArchive.LoadDiskImage(args[3]);
        string edition = Convert.ToHexString(SHA256.HashData(disk.Data));
        int stages = Stages(edition);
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
                int confirmed = await Check(seed, Read(file, edition, start), stop.Token);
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
                verified = await Check(initial, previous, stop.Token);
            }
            if (verified >= through || !Ready(initial, edition, verified))
                throw new InvalidDataException("Expected an active first round or a verified stage boundary.");

            Directory.CreateDirectory(folder);
            if (Directory.EnumerateFileSystemEntries(folder).Any())
                throw new IOException("Use a fresh output directory for a new grant.");
            using var lease = new FileStream(Path.Combine(folder, "run.lock"), FileMode.CreateNew, FileAccess.Write, FileShare.None);
            using var client = CopperScreenAiStartup.CreateClient();
            string key = new CopperScreenAiKeyVault("CopperScreen/OpenAI/ApiKey").Read()
                ?? throw new InvalidOperationException("Missing CopperScreen API key.");
            var budget = new LongplayBudget();
            budget.AttachLedger(Path.Combine(folder, "ledger"));
            budget.StartNavigationBudget(grant, Model);
            var driver = new FeedbackDriver(client, key, budget, edition, through, stop.Token)
            {
                Boundary = (_, recording) => recording.Write(Path.Combine(folder, "progress.json")),
                Policy = (request, payload) =>
                    File.WriteAllBytes(Path.Combine(folder, $"policy-{request:D4}.json"), payload),
                Notice = (label, fields, simulated, guest) =>
                {
                    if (guest != null) File.WriteAllBytes(Path.Combine(folder, $"{fields:D6}-{label}.png"),
                        CopperScreenGameLongplay.Preview(guest));
                    string line = FormattableString.Invariant(
                        $"{label} at {fields}, simulated {simulated}, {budget.Requests} requests, USD {budget.EstimatedUsd}");
                    File.AppendAllText(Path.Combine(folder, "events.log"), line + Environment.NewLine);
                    Console.WriteLine(line);
                }
            };
            try
            {
                var result = await driver.Drive(initial, verified, previous);
                result.Write(file);
                if (await Check(seed, result, stop.Token) < driver.Cleared)
                    throw new InvalidDataException("Replay did not confirm the reported objectives.");
                driver.Report($"Replay verified {driver.Cleared} objectives with state {result.End}");
                Console.WriteLine($"Reached {driver.Cleared} of {stages} objectives. Requested through {through}.");
                return driver.Cleared == through ? 0 : 3;
            }
            finally { Console.WriteLine(budget.Summary); }
#else
            throw new NotSupportedException("No live driver available.");
#endif
        }
        finally { Console.CancelKeyPress -= Cancel; }
    }

    private static async Task<int> Check(Machine seed, FeedbackRecording run, CancellationToken token)
    {
        await Console.Out.WriteLineAsync($"Verifying {run.Inputs.Length} input fields.");
        var progress = Verify(seed, run, token, crossing: (objective, at) =>
            Console.WriteLine($"Replay observed objective {objective} at field {at}."));
        await Console.Out.WriteLineAsync($"Replay matched {run.Inputs.Length} fields, full state {run.End}.");
        await Console.Out.WriteLineAsync($"Input SHA-256 {Convert.ToHexString(SHA256.HashData(run.Inputs))}.");
        await Console.Out.WriteLineAsync($"Confirmed objectives {progress.Count}, fields [{progress.Crossings}].");
        return progress.Count;
    }
}
