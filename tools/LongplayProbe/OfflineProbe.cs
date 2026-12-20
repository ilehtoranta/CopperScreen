using CopperScreen;
using System.Text.Json;

internal static class OfflineProbe
{
    internal static int Controls(string[] args)
    {
        if (args.Length != 5) throw new ArgumentException("--offline-controls <checkpoint> <new report.json> <ROM> <disk>");
        var saved = GameLongplayCheckpoint.Read(args[1]);
        var options = CopperScreenStartupOptions.Parse(["--profile", "lightweight-a500-kickstart13",
            "--kickstart", args[3], args[4]], AppContext.BaseDirectory);
        if (options.Error != null) throw new InvalidDataException(options.Error);
        using var session = new CopperScreenLightweightSession(options);
        string Replay()
        {
            using var game = session.CreateGameLongplay("", null, LongplayLimits.Default, saved with
            {
                Journal = saved.Journal with { EstimatedUsd = 0, Requests = 0 }
            });
            game.RestoreJournal(saved.Journal.Steps, default);
            var before = game.Preview();
            var pointer = game.MeasurePointer(default);
            var survey = game.DiscoverControls(pointer,default);
            if (!ReferenceEquals(survey,game.DiscoverControls(pointer,default)) ||
                !before.SequenceEqual(game.Preview()) || !game.Steps.SequenceEqual(saved.Journal.Steps) ||
                game.Budget.Requests != 0) throw new InvalidDataException("Control survey changed the run.");
            Console.WriteLine($"Steps {game.Steps.Count}, tested {survey.Tested}, repeated {survey.Responses.Length}, joint {survey.Responses.Count(r => r.Sequence != null)}, fields {survey.Fields}");
            return JsonSerializer.Serialize(new { anchor = game.Steps.Count, pointer, survey });
        }
        var json = Replay();
        if (Replay() != json) throw new InvalidDataException("Control survey did not repeat.");
        using var output = new StreamWriter(File.Open(args[2],FileMode.CreateNew));
        output.Write(json);
        return 0;
    }

    internal static int Aim(string[] args)
    {
        if (args.Length != 5) throw new ArgumentException("--offline-aim <checkpoint> <new report.json> <ROM> <disk>");
        var saved = GameLongplayCheckpoint.Read(args[1]);
        var options = CopperScreenStartupOptions.Parse(["--profile", "lightweight-a500-kickstart13",
            "--kickstart", args[3], args[4]], AppContext.BaseDirectory);
        if (options.Error != null) throw new InvalidDataException(options.Error);
        using var session = new CopperScreenLightweightSession(options);
        var reports = new List<object>();
        foreach (var note in saved.Journal.TrialMemory ?? [])
        {
            if (CopperScreenAiStartup.FinalClick(note.Actions) < 0) continue;
            var prefix = saved.Journal.Steps[..note.Anchor];
            using var game = session.CreateGameLongplay("", null, LongplayLimits.Default, saved with
            {
                Journal = saved.Journal with { Steps = prefix, TrialMemory = null, Milestones = null,
                    EstimatedUsd = 0, Requests = 0 }
            });
            game.RestoreJournal(prefix, default);
            var before = game.Preview();
            var result = game.CalibrateClick(note.Actions, default);
            var repeat = game.CalibrateClick(note.Actions, default);
            if (JsonSerializer.Serialize(result) != JsonSerializer.Serialize(repeat) ||
                !before.SequenceEqual(game.Preview()) || !game.Steps.SequenceEqual(prefix) || game.Budget.Requests != 0)
                throw new InvalidDataException("Calibration changed the run or did not repeat.");
            reports.Add(new { note.Anchor, note.NoClickEffect, note.Actions, result });
            Console.WriteLine($"Anchor {note.Anchor}, cursor {result?.Pointer?.Cursor}, candidates {result?.Search.Results.Length}, corrected {result?.Correction != null}");
        }
        using var output = File.Open(args[2], FileMode.CreateNew);
        JsonSerializer.Serialize(output,reports);
        return 0;
    }

    internal static int Run(string[] args)
    {
        if (args.Length != 7 || !int.TryParse(args[5], out int count) || !int.TryParse(args[6], out int horizon))
            throw new ArgumentException("--offline <checkpoint> <new output directory> <ROM> <disk> <count> <horizon>");
        var saved = GameLongplayCheckpoint.Read(args[1]);
        var journal = saved.Journal;
        var seed = journal.TrialMemory?.LastOrDefault(n => TrialVariants.Target(n.Actions) >= 0)
            ?? throw new InvalidDataException("No recorded active experiment.");
        var prefix = journal.Steps[..seed.Anchor];
        var options = CopperScreenStartupOptions.Parse(["--profile", "lightweight-a500-kickstart13",
            "--kickstart", args[3], args[4]], AppContext.BaseDirectory);
        if (options.Error != null) throw new InvalidDataException(options.Error);
        if (Directory.Exists(args[2])) throw new IOException("Use a new report directory.");
        using var session = new CopperScreenLightweightSession(options);
        using var game = session.CreateGameLongplay("", null, LongplayLimits.Default, saved with
        {
            Journal = journal with { Steps = prefix, TrialMemory = null, Milestones = null, EstimatedUsd = 0, Requests = 0 }
        });
        game.RestoreJournal(prefix, default);
        var before = game.Preview();
        var report = game.Explore(seed.Actions, count, horizon, default);
        var repeat = game.Explore(seed.Actions, 1, horizon, default);
        if (report.Results.Length == 0 || JsonSerializer.Serialize(report.Results[0]) != JsonSerializer.Serialize(repeat.Results.Single()) ||
            !before.SequenceEqual(game.Preview()) || !game.Steps.SequenceEqual(prefix) || game.Budget.Requests != 0)
            throw new InvalidDataException("Replay isolation or determinism check failed.");
        Directory.CreateDirectory(args[2]);
        var source = new FileInfo(args[1]);
        var root = source.Directory!.Parent;
        var archive = new StrategyArchive(saved, source.Name == "run.game-longplay" && root != null &&
            File.Exists(Path.Combine(root.FullName, "experiment.lock"))
            ? root.GetDirectories().Select(d => Path.Combine(d.FullName, "run.game-longplay")).Where(File.Exists)
            : [source.FullName]);
        archive.Report(args[2]);
        if (archive.Frontier.FirstOrDefault() is { } node)
        {
            var branch = GameLongplayCheckpoint.Read(archive.Source(node));
            var history = branch.Journal.Steps[..node.Anchor];
            if (RecordedTest.Key(history) != node.Prefix) throw new InvalidDataException("Mismatched fork.");
            using var fork = session.CreateGameLongplay("", null, LongplayLimits.Default, branch with
            {
                Journal = branch.Journal with { Steps = history, TrialMemory = null, Milestones = null, EstimatedUsd = 0, Requests = 0 }
            });
            fork.RestoreJournal(history, default);
            if (!fork.Steps.SequenceEqual(history) || fork.Budget.Requests != 0) throw new InvalidDataException("Fork replay failed.");
            File.WriteAllBytes(Path.Combine(args[2], "fork.png"), fork.Preview());
            Console.WriteLine($"Verified alternate fork at {node.Anchor} inputs.");
        }
        Console.WriteLine($"Hypotheses {archive.Lessons.Length}, possible forks {archive.Frontier.Length}.");
        File.WriteAllText(Path.Combine(args[2], "report.json"), JsonSerializer.Serialize(new { seed.Anchor, report }));
        if (report.Sheet != null) File.WriteAllBytes(Path.Combine(args[2], "outcomes.png"), report.Sheet);
        Console.WriteLine($"Verified prefix {seed.Anchor}, {report.Results.Length} experiments, {report.Results.DistinctBy(r => r.Group).Count()} groups, {report.FieldsSimulated} fields, zero requests.");
        return 0;
    }
}
