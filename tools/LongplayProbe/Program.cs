using CopperScreen;

if (args.Length != 6 || args[0] != "--live")
{
    Console.Error.WriteLine("Usage: --live <empty opening checkpoint> <objective> <output folder> <ROM> <disk>");
    return 2;
}
var saved = GameLongplayCheckpoint.Read(args[1]);
if (saved.Journal.Steps.Length != 0 || saved.Journal.Requests != 0)
    throw new InvalidDataException("A fresh opening is required.");
var options = CopperScreenStartupOptions.Parse(["--profile", "lightweight-a500-kickstart13",
    "--kickstart", args[4], args[5]], AppContext.BaseDirectory);
if (options.Error != null) throw new InvalidDataException(options.Error);
using var session = new CopperScreenLightweightSession(options);
// Only the initial machine state crosses into the experiment.
using var run = session.CreateGameLongplay("", null, LongplayLimits.Default, saved with
{
    Journal = new(args[2], "", "", "", 0, 0, saved.Journal.OriginPicture, [],
        saved.Journal.MaxRequests, saved.Journal.BudgetUsd, 0, 0)
});
run.UseMilestones = true;
var key = new CopperScreenAiKeyVault("CopperScreen/OpenAI/ApiKey").Read()
    ?? throw new InvalidOperationException("Set the key in CopperScreen first.");
using var client = CopperScreenAiStartup.CreateClient();
var planner = new CopperScreenAiStartup(client);
var folder = Directory.CreateDirectory(Path.Combine(args[3], Guid.NewGuid().ToString("N"))).FullName;
Console.WriteLine(folder);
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
