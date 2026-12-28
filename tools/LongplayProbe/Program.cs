using CopperScreen;
#if COPPERPLAY_ROUTE_TIMING
if(args.FirstOrDefault()=="--offline-route-timing") return OfflineRouteTiming.Run(args);
#endif
if (args.FirstOrDefault() is "--feedback" or "--feedback-replay") return await FeedbackCommand.Run(args);
#if COPPERPLAY_ENCOUNTERS
if(args.FirstOrDefault()=="--offline-attribution") return OfflineEncounters.Audit(args);
#endif
if(args.FirstOrDefault()=="--offline-encounters") return OfflineEncounters.Run(args);
#if COPPERPLAY_COLD
if(args.FirstOrDefault()=="--offline-cold") return OfflineCold.Run(args);
#endif
if(args.FirstOrDefault()=="--offline-manoeuvres") return OfflineTrajectories.Manoeuvres(args);
#if COPPERPLAY_PROGRESS_GRAPH
if(args.FirstOrDefault()=="--offline-progress") return OfflineProgress.Run(args);
#endif
#if COPPERPLAY_SEQUENCE_REVIEW
if(args.FirstOrDefault()=="--sequence-auto") return await SequenceAutoProbe.Run(args);
#endif
#if COPPERPLAY_SCOPED_MEMORY
if(args.FirstOrDefault()=="--offline-game-memory") return OfflineGameMemory.Run(args);
#endif
if(args.FirstOrDefault()=="--offline-drift") return OfflineDrift.Run(args);

if(args.FirstOrDefault()=="--offline-teacher") return OfflineTeacher.Run(args);

if(args.FirstOrDefault() is "--offline-journey" or "--offline-journey-repeat") return OfflineJourney.Run(args);

if(args.FirstOrDefault() is "--offline-trajectories" or "--offline-partial" or "--offline-combine" or "--offline-motion") return OfflineTrajectories.Run(args);

if(args.FirstOrDefault()=="--offline-anticipation") return OfflineTrajectories.Anticipate(args);
if(args.FirstOrDefault() is "--offline-optimization" or "--offline-timing") return OfflineSection.Run(args);
if(args.FirstOrDefault() is "--offline-long-route" or "--offline-section" or "--offline-pace" or "--offline-refine") return OfflineSection.Run(args);

if(args.FirstOrDefault() is "--direct" or "--direct-practice" or "--direct-recall") return await DirectCommand.Run(args);

if (args.FirstOrDefault() is "--navigation-practice" or "--navigation-performance")
    return await NavigationCommand.Run(args);
if (args.FirstOrDefault()=="--offline-verified-performance") return OfflinePerformance.Run(args);
if (args.FirstOrDefault()=="--offline-comparison") return OfflineSemantic.CompareRecording(args);
if (args.FirstOrDefault()=="--offline-recovery") return OfflineRecovery.Run(args);
if (args.FirstOrDefault() is "--offline-direct" or "--offline-promotion" or "--offline-learning" or "--offline-learning-restore") return await OfflineLearning.Run(args);

if (args.FirstOrDefault() is "--offline-episode" or "--offline-resume" or "--offline-recheck") return await OfflineEpisode.Run(args);
if (args.FirstOrDefault() == "--offline-beam") return OfflineProbe.Beam(args);
if (args.FirstOrDefault() == "--offline-search") return OfflineProbe.Search(args);
if (args.FirstOrDefault() == "--offline-routes") return OfflineProbe.Routes(args);
if (args.FirstOrDefault() == "--offline-horizons") return OfflineProbe.Horizons(args);
if (args.FirstOrDefault() == "--offline-labels") return OfflineNumbers.Labels(args);
if (args.FirstOrDefault() == "--offline-controls") return OfflineProbe.Controls(args);
if (args.FirstOrDefault() == "--offline-aim") return OfflineProbe.Aim(args);
if (args.FirstOrDefault() == "--offline-ocr") return OfflineNumbers.Run(args);
if (args.FirstOrDefault() == "--offline") return OfflineProbe.Run(args);

if (args.Length is not (7 or 8) || args.Length == 8 && args[7] != "gpt-6-luna" ||
    args[0] is not ("--live" or "--next-batch" or "--continuous") ||
    !decimal.TryParse(args[6], System.Globalization.CultureInfo.InvariantCulture, out var ceiling))
{
    Console.Error.WriteLine("Usage: --live|--next-batch|--continuous <checkpoint> <objective> <output folder> <ROM> <disk> <total USD> [gpt-6-luna]");
    return 2;
}
var saved = GameLongplayCheckpoint.Read(args[1]);
if (saved.Journal.Learning != null || saved.Journal.Reasoning is {Outstanding:not null})
    throw new InvalidOperationException("Restore this run in its original mode before continuing.");
if (saved.Journal.Reasoning!=null)
    throw new InvalidOperationException("Resume the original reasoning session. Starting a new batch cannot renew its budget.");
var root = Directory.CreateDirectory(args[3]).FullName;
using var lease = new FileStream(Path.Combine(root, "experiment.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
var past = Directory.GetDirectories(root).Select(d => Path.Combine(d, "run.game-longplay")).Where(File.Exists).ToArray();
decimal spent = past.Sum(p => GameLongplayCheckpoint.Read(p).Journal.EstimatedUsd);
Console.WriteLine($"Previous batches USD {spent}");
if (spent + saved.Journal.BudgetUsd > ceiling) throw new InvalidOperationException("Insufficient experiment budget for another batch.");
bool next = args[0] != "--live";
if (next && (!past.Contains(Path.GetFullPath(args[1])) || saved.Journal.Goal != args[2] ||
    !StrategyNode.Autonomous(saved.Journal)))
    throw new InvalidDataException("Expected a prior autonomous batch with the same objective.");
if (!next && (saved.Journal.Steps.Length != 0 || saved.Journal.Requests != 0))
    throw new InvalidDataException("A fresh opening is required.");
var options = CopperScreenStartupOptions.Parse(["--profile", "lightweight-a500-kickstart13",
    "--kickstart", args[4], args[5]], AppContext.BaseDirectory);
if (options.Error != null) throw new InvalidDataException(options.Error);
using var session = new CopperScreenLightweightSession(options);
string parent = Path.GetFullPath(args[1]);
var revisited = new HashSet<string>();
var archive = new StrategyArchive(saved with { Journal = saved.Journal with { Goal = args[2] } }, next ? past : []);
// Only retain journals from the autonomous parent chain within this experiment.
var history = new List<GameLongplayJournal>();
var eligible = past.ToHashSet(StringComparer.OrdinalIgnoreCase);
const int historyLimit = 32;
for (string path = parent; next && history.Count < historyLimit && eligible.Remove(path);)
{
    var journal = path == parent ? saved.Journal : GameLongplayCheckpoint.Read(path).Journal;
    if (journal.Goal != args[2] || journal.OriginPicture != saved.Journal.OriginPicture ||
        !StrategyNode.Autonomous(journal)) break;
    history.Add(journal);
    var link = Path.Combine(Path.GetDirectoryName(path)!, "parent.txt");
    if (!File.Exists(link)) break;
    path = File.ReadAllText(link).Trim();
}
using var stop = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) => { e.Cancel = true; stop.Cancel(); };
while (!stop.IsCancellationRequested)
{
    if (File.Exists(Path.Combine(root,"pause.request"))) return 0;
    // A stalled branch can be a consequence of an earlier irreversible move.
    // Replay up to the last accepted decision and report its observed dead end.
    string? deadEnd = null;
    string? fork = null;
    // A compound proof may become impossible to show in a single frame.
    // Retire that plan once at this prefix without granting success or changing inputs.
    if (next && saved.Journal.Milestones is { Active: not null } track &&
        File.Exists(Path.Combine(Path.GetDirectoryName(parent)!, "planner-help.txt")))
    {
        deadEnd = System.Text.Json.JsonSerializer.Serialize(new
        {
            retiredUnverifiedObjective = track.Active,
            reason = "Planner requested help. Inputs retained. Reassess the current screen and choose a new observable subgoal."
        });
        saved = saved with { Journal = saved.Journal with
        {
            Milestones = track with { Active = null, PartialAdvances = 0 }
        }};
    }
    else if (next && saved.Journal.TrialMemory is { } notes &&
        notes.Count(n => n.Anchor == saved.Journal.Steps.Length) >= LongplayTrialNote.MaxAtAnchor)
    {
        var choices = CopperScreenGameLongplay.ReplayDecisions(saved.Journal.Steps, history).ToArray();
        var failedObjective = saved.Journal.Milestones?.Active;
        var failures = notes.Where(n => n.Anchor == saved.Journal.Steps.Length).Select(n => n.Evidence).ToArray();
        // Back up another decision if a different attempt from the same
        // accepted prefix has already stalled. Never match by step count alone.
        var pivot = CopperScreenGameLongplay.SharedStallPivot(saved.Journal.Steps, history);
        if (pivot != null && !revisited.Add(saved.Journal.Steps[pivot.Value - 1].Picture)) pivot = null;
        var last = pivot != null ? choices.FirstOrDefault(n => n.Anchor == pivot) :
            choices.FirstOrDefault(n => !revisited.Contains(n.Anchor == 0
            ? saved.Journal.OriginPicture : saved.Journal.Steps[n.Anchor - 1].Picture));
        // Alternate local repair with best-first exploration across checkpoint siblings.
        var current = RecordedTest.Key(saved.Journal.Steps);
        var local = last == null ? null : RecordedTest.Key(saved.Journal.Steps.Take(last.Anchor));
        var alternative = pivot == null && (last == null || revisited.Count % 2 == 1)
            ? archive.Frontier.FirstOrDefault(n => n.Prefix != current && n.Prefix != local) : null;
        if (alternative != null)
        {
            parent = archive.Source(alternative);
            saved = GameLongplayCheckpoint.Read(parent);
            notes = saved.Journal.TrialMemory!;
            last = notes.First(n => n.Anchor == alternative.Anchor && n.Verdict == "confirmed");
            history.Insert(0, saved.Journal);
            if (history.Count > historyLimit) history.RemoveAt(historyLimit);
        }
        if (pivot == null && last == null && choices.Length > 0) break;
        int anchor = pivot ?? last?.Anchor ?? saved.Journal.Steps.Length;
        revisited.Add(anchor == 0 ? saved.Journal.OriginPicture : saved.Journal.Steps[anchor - 1].Picture);
        fork = RecordedTest.Key(saved.Journal.Steps.Take(anchor));
        deadEnd = System.Text.Json.JsonSerializer.Serialize(new
        {
            abandonedDecision = last?.Actions ?? saved.Journal.Steps.Skip(anchor).Take(8).Select(s => s.Action).ToArray(),
            repeatedDownstreamStalls = pivot != null,
            observedAfterDecision = last?.Evidence,
            previousBranch = new { failedObjective, failures }, switchedBranch = alternative != null
        });
        saved = saved with { Journal = saved.Journal with
        {
            Steps = saved.Journal.Steps[..anchor],
            TrialMemory = notes.Where(n => n.Anchor < anchor).ToArray(),
            Milestones = null
        }};
    }
    using var run = session.CreateGameLongplay("", null, LongplayLimits.Default, saved with
    {
        Journal = next ? saved.Journal with { Requests = 0, EstimatedUsd = 0 } :
            new(args[2], "", "", "", 0, 0, saved.Journal.OriginPicture, [],
            saved.Journal.MaxRequests, saved.Journal.BudgetUsd, 0, 0)
    });
    if (next) run.RestoreJournal(saved.Journal.Steps, stop.Token);
    run.UseMilestones = true;
    run.EnableExperiments = true;
    run.UseBeamSearch = true;
    run.ObserveCounters();
    run.AbandonedBranch = deadEnd;
    run.PriorBranches = history.ToArray();
    var key = new CopperScreenAiKeyVault("CopperScreen/OpenAI/ApiKey").Read()
        ?? throw new InvalidOperationException("Set the key in CopperScreen first.");
    using var client = CopperScreenAiStartup.CreateClient();
    var planner = args.Length == 8
        ? new CopperScreenAiStartup(client) { TrialModel = CopperScreenAiModels.GameHintOptions.Single(m => m.Id == args[7]) }
        : new CopperScreenAiStartup(client);
    bool useEpisodes=args[0]!="--next-batch" || File.Exists(parent+".episode");
    if (!useEpisodes) Console.WriteLine($"Trial model {planner.TrialModel.Id}");
    var folder = Directory.CreateDirectory(Path.Combine(args[3], Guid.NewGuid().ToString("N"))).FullName;
    Console.WriteLine(folder);
    if (next) File.WriteAllText(Path.Combine(folder, "parent.txt"), parent);
    if (fork != null) archive.Visit(folder, fork);
    archive.Report(folder);
    File.WriteAllBytes(Path.Combine(folder, "start.png"), run.Preview());
    string checkpoint = Path.Combine(folder, "run.game-longplay");
    run.Save(checkpoint, false);
    run.Budget.Changed = () => run.Save(checkpoint, true);
    if (useEpisodes)
    {
        run.Budget.AttachLedger();
        run.Save(checkpoint,true);
        if (args.Length==7)
            planner=new CopperScreenAiStartup(client) { TrialModel=CopperScreenAiModels.GameHintOptions.Single(m=>m.Id=="gpt-6-luna") };
        Console.WriteLine($"Episode adviser and independent review model {planner.TrialModel.Id}");
        if (next && File.Exists(parent + ".episode"))
            File.Copy(parent + ".episode",checkpoint + ".episode");
        var episode = new CopperScreenGameLongplay.Episode(run,checkpoint + ".episode",stop.Token);
        var progress = new Progress<EpisodeProgress>(p =>
        {
            Console.WriteLine($"Attempt {p.Attempts}, {p.Time} route fields. {p.Reason}");
            if (File.Exists(Path.Combine(root,"pause.request"))) stop.Cancel();
        });
        var result = await episode.Run(planner.EpisodeAdvisor(key,run.Budget),
            CopperScreenGameLongplay.Episode.DefaultLimits,progress);
        run.Save(checkpoint,true);
        Console.WriteLine($"{result}, {run.Budget.Requests} calls, total allocated USD {spent+run.Budget.EstimatedUsd}. {run.Budget.Summary}");
        if (result=="verified" && (run.GuideStart!=null || run.VideoStart!=null)) run.Export(folder,stop.Token);
        return 0;
    }
    else for (int i = 0; run.Budget.CanRequest; i++)
    {
        run.Lessons = archive.Lessons.Reverse().OrderByDescending(h => h.Confirmed > 0 && h.Failed > 0)
            .ThenByDescending(h => h.Confirmed + h.Failed).Take(5).ToArray();
        var outcome = await planner.RunVerifiedTrialAsync(key, run, stop.Token);
        run.Save(checkpoint, true);
        if (outcome.Status == "accepted")
        {
            run.ObserveCounters();
            File.WriteAllBytes(Path.Combine(folder, $"{i:D3}.counters.json"),
                System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(run.CounterReadings));
        }
        archive.Capture(folder, i, run);
        if (outcome.SelectedSequence is { } id)
            File.WriteAllText(Path.Combine(folder, $"{i:D3}.sequence.txt"),id);
        File.WriteAllBytes(Path.Combine(folder, $"{i:D3}-{outcome.Status}.png"), run.LastRejectedPicture ?? run.Preview());
        Console.WriteLine($"{run.Budget.Requests} calls, {run.Fields} fields, {outcome.Status} {outcome.Evidence}");
        bool replan = args[0] == "--continuous" && outcome.Status == "help" && outcome.Evidence == "" &&
            run.Milestones.Active != null && !run.TrialLimitReached &&
            !history.Any(h => h.Steps.SequenceEqual(run.Steps));
        if (replan) File.WriteAllText(Path.Combine(folder, "planner-help.txt"), "Reassess active milestone");
        if (File.Exists(Path.Combine(root, "pause.request"))) return 0;
        if (replan) break;
        if (outcome.Status == "goal") Console.WriteLine("Unverified planner claim. No automatic export.");
        if (outcome.Status is not ("accepted" or "retry"))
        {
            if (outcome.Status != "help" || run.Budget.CanRequest && !run.TrialLimitReached) return 0;
            break;
        }
    }
    if (!run.Budget.CanRequest || args[0] != "--continuous" || run.Budget.Requests == 0) break;
    spent += run.Budget.EstimatedUsd;
    Console.WriteLine($"Total estimated USD {spent}");
    if (spent + run.Budget.Limits.BudgetUsd > ceiling) break;
    parent = checkpoint;
    saved = GameLongplayCheckpoint.Read(parent);
    archive.Include(parent, saved);
    history.Insert(0, saved.Journal);
    if (history.Count > historyLimit) history.RemoveAt(historyLimit);
}
return 0;
