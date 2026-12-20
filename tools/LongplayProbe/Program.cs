using CopperScreen;

if (args.Length != 7 || args[0] is not ("--live" or "--next-batch") ||
    !decimal.TryParse(args[6], System.Globalization.CultureInfo.InvariantCulture, out var ceiling))
{
    Console.Error.WriteLine("Usage: --live|--next-batch <checkpoint> <objective> <output folder> <ROM> <disk> <total USD>");
    return 2;
}
var saved = GameLongplayCheckpoint.Read(args[1]);
var root = Directory.CreateDirectory(args[3]).FullName;
using var lease = new FileStream(Path.Combine(root, "experiment.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
var past = Directory.GetDirectories(root).Select(d => Path.Combine(d, "run.game-longplay")).Where(File.Exists).ToArray();
decimal spent = past.Sum(p => GameLongplayCheckpoint.Read(p).Journal.EstimatedUsd);
Console.WriteLine($"Previous batches USD {spent}");
if (spent + saved.Journal.BudgetUsd > ceiling) throw new InvalidOperationException("Insufficient experiment budget for another batch.");
bool next = args[0] == "--next-batch";
if (next && (!past.Contains(Path.GetFullPath(args[1])) || saved.Journal.Goal != args[2] ||
    saved.Journal.Note != "" || saved.Journal.Requests == 0 || saved.Journal.Context is { Attempts.Length: > 0 }))
    throw new InvalidDataException("Expected a prior autonomous batch with the same objective.");
if (!next && (saved.Journal.Steps.Length != 0 || saved.Journal.Requests != 0))
    throw new InvalidDataException("A fresh opening is required.");
var options = CopperScreenStartupOptions.Parse(["--profile", "lightweight-a500-kickstart13",
    "--kickstart", args[4], args[5]], AppContext.BaseDirectory);
if (options.Error != null) throw new InvalidDataException(options.Error);
using var session = new CopperScreenLightweightSession(options);
// Only the initial machine state crosses into the experiment.
using var run = session.CreateGameLongplay("", null, LongplayLimits.Default, saved with
{
    Journal = next ? saved.Journal with { Requests = 0, EstimatedUsd = 0 } :
        new(args[2], "", "", "", 0, 0, saved.Journal.OriginPicture, [],
        saved.Journal.MaxRequests, saved.Journal.BudgetUsd, 0, 0)
});
if (next) run.RestoreJournal(saved.Journal.Steps, default);
run.UseMilestones = true;
var key = new CopperScreenAiKeyVault("CopperScreen/OpenAI/ApiKey").Read()
    ?? throw new InvalidOperationException("Set the key in CopperScreen first.");
using var client = CopperScreenAiStartup.CreateClient();
var planner = new CopperScreenAiStartup(client);
var folder = Directory.CreateDirectory(Path.Combine(args[3], Guid.NewGuid().ToString("N"))).FullName;
Console.WriteLine(folder);
if (next) File.WriteAllText(Path.Combine(folder, "parent.txt"), Path.GetFullPath(args[1]));
File.WriteAllBytes(Path.Combine(folder, "start.png"), run.Preview());
string checkpoint = Path.Combine(folder, "run.game-longplay");
run.Save(checkpoint, false);
run.Budget.Changed = () => run.Save(checkpoint, true);
using var stop = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; stop.Cancel(); };
for (int i = 0; run.Budget.CanRequest; i++)
{
    var outcome = await planner.RunVerifiedTrialAsync(key, run, stop.Token);
    run.Save(checkpoint, true);
    File.WriteAllBytes(Path.Combine(folder, $"{i:D3}-{outcome.Status}.png"), run.LastRejectedPicture ?? run.Preview());
    Console.WriteLine($"{run.Budget.Requests} calls, {run.Fields} fields, {outcome.Status} {outcome.Evidence}");
    if (outcome.Status == "goal" && run.Steps.Count > 0) run.Export(folder, stop.Token);
    if (outcome.Status is not ("accepted" or "retry")) break;
}
return 0;
