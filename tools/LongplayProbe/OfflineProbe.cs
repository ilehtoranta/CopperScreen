using CopperScreen;
using System.Text.Json;

internal static class OfflineProbe
{
    internal static int Beam(string[] args)
    {
        if (args.Length!=5) throw new ArgumentException("--offline-beam <checkpoint> <new report.json> <ROM> <disk>");
        var saved=GameLongplayCheckpoint.Read(args[1]);
        var options=CopperScreenStartupOptions.Parse(["--profile","lightweight-a500-kickstart13",
            "--kickstart",args[3],args[4]],AppContext.BaseDirectory);
        if (options.Error!=null) throw new InvalidDataException(options.Error);
        using var session=new CopperScreenLightweightSession(options);
        string Replay()
        {
            using var game=session.CreateGameLongplay("",null,LongplayLimits.Default,saved with
            {
                Journal=saved.Journal with { Requests=0,EstimatedUsd=0 }
            });
            game.RestoreJournal(saved.Journal.Steps,default);
            game.UseMilestones=game.UseBeamSearch=true;
            bool stalled=game.TrialLimitReached;
            if (stalled) game.ClearStalledProbes();
            var before=game.Preview();
            int fields=game.Fields,anchor=game.Steps.Count;
            var pointer=game.MeasurePointer(default);
            var survey=game.DiscoverControls(pointer,default);
            var verified=VerifiedAction.Menu(survey,pointer,anchor,fields,true,game.TrialMemory,game.KnownControls);
            var beam=game.SearchBranches(pointer,survey,default);
            var menu=beam.Menu(anchor,game.TrialMemory,verified);
            foreach (var b in menu)
            {
                var pick=JsonSerializer.SerializeToElement(new[] { new { kind="sequence",control=b.Id } });
                var (inputs,id)=CopperScreenAiStartup.ResolveActions(pick,verified,true,menu);
                var plan=new LongplayTrialPlan("probe","Observe a branch.",inputs,
                    game.Milestones.Active ?? new("Test a branch.","Observe a visible change."))
                    { SelectedSequence=id,BeamProof=b.Proof };
                using var replay=game.BeginTrial(plan,default);
                using var sham=game.BeginTrial(plan with { Actions=TrialVariants.Control(inputs) },default,true);
                b.Proof.Verify(replay,sham);
                if (!inputs.SequenceEqual(b.Inputs) || replay.EndFields-fields!=b.Fields || id!=b.Id ||
                    b.Decisions.Length is <2 or >3) throw new InvalidDataException("Incorrect branch expansion.");
            }
            if (!ReferenceEquals(beam,game.SearchBranches(pointer,survey,default)) ||
                beam.Fields>CopperScreenGameLongplay.BeamFieldLimit || beam.Transitions>24 ||
                !game.Preview().SequenceEqual(before) || game.Fields!=fields ||
                !game.Steps.SequenceEqual(saved.Journal.Steps) || game.Budget.Requests!=0)
                throw new InvalidDataException("Branch search exceeded its bounds or changed the run.");
            Console.WriteLine($"Anchor {anchor}, {beam.Transitions} edges, {beam.Fields} private fields, {menu.Length} replays.");
            return JsonSerializer.Serialize(new { anchor,stalled,beam.Transitions,beam.Fields,game.Budget.Requests,
                verified=verified.Length,branches=menu.Select(b => new { b.Id,b.Decisions,b.Inputs,b.Fields,
                    b.Effect,b.Counters,b.Proof }) });
        }
        var first=Replay();
        if (first!=Replay()) throw new InvalidDataException("Branch search did not reproduce.");
        using var output=new StreamWriter(File.Open(args[2],FileMode.CreateNew));
        output.Write(first);
        return 0;
    }

    internal static int Search(string[] args)
    {
        if (args.Length!=5) throw new ArgumentException("--offline-search <checkpoint> <new report.json> <ROM> <disk>");
        var saved=GameLongplayCheckpoint.Read(args[1]);
        var options=CopperScreenStartupOptions.Parse(["--profile","lightweight-a500-kickstart13",
            "--kickstart",args[3],args[4]],AppContext.BaseDirectory);
        if (options.Error!=null) throw new InvalidDataException(options.Error);
        using var session=new CopperScreenLightweightSession(options);
        string Replay()
        {
            using var game=session.CreateGameLongplay("",null,LongplayLimits.Default,saved with
            {
                Journal=saved.Journal with { Requests=0,EstimatedUsd=0,TrialMemory=null,Milestones=null }
            });
            game.RestoreJournal(saved.Journal.Steps,default);
            game.UseMilestones=true;
            var before=game.Preview();
            int fields=game.Fields;
            var pointer=game.MeasurePointer(default) ?? throw new InvalidDataException("A measurable pointer is required.");
            var result=game.SearchControlPairs(pointer,default);
            string? endPicture=null;
            if (result.Found)
            {
                var path=result.Candidate!;
                if (path.Actions.Count!=2 || path.State.Counters.Length==0)
                    throw new InvalidDataException("Expected a joint effect from two decisions.");
                var plan=new LongplayTrialPlan("probe","Observe a joint counter effect.",path.State.Inputs,
                    new("Test the combination.","The counter changes with both presses."));
                using var replay=game.BeginTrial(plan,default);
                using var control=game.BeginTrial(plan with { Actions=TrialVariants.Control(plan.Actions) },default,true);
                if (replay.After.SequenceEqual(control.After)) throw new InvalidDataException("No distinct replay effect.");
                endPicture=replay.Steps[^1].Picture;
            }
            if (!game.Preview().SequenceEqual(before) || game.Fields!=fields ||
                !game.Steps.SequenceEqual(saved.Journal.Steps) || game.Budget.Requests!=0)
                throw new InvalidDataException("Search changed the accepted run.");
            return JsonSerializer.Serialize(new { result.Found,stop=result.Stop.ToString(),
                result.Simulations,result.Candidate,endPicture,game.Budget.Requests });
        }
        var first=Replay();
        if (first!=Replay()) throw new InvalidDataException("Search result did not reproduce.");
        using var output=new StreamWriter(File.Open(args[2],FileMode.CreateNew));
        output.Write(first);
        Console.WriteLine(first);
        return 0;
    }

    internal static int Routes(string[] args)
    {
        if (args.Length!=5) throw new ArgumentException("--offline-routes <checkpoint> <new directory> <ROM> <disk>");
        var saved=GameLongplayCheckpoint.Read(args[1]);
        var options=CopperScreenStartupOptions.Parse(["--profile","lightweight-a500-kickstart13",
            "--kickstart",args[3],args[4]],AppContext.BaseDirectory);
        if (options.Error!=null) throw new InvalidDataException(options.Error);
        if (Directory.Exists(args[2])) throw new IOException("Use a new report directory.");
        using var session=new CopperScreenLightweightSession(options);
        (string Report,byte[] Before) Replay()
        {
            using var game=session.CreateGameLongplay("",null,LongplayLimits.Default,saved with
            {
                Journal=saved.Journal with { Requests=0,EstimatedUsd=0 }
            });
            game.RestoreJournal(saved.Journal.Steps,default);
            game.UseMilestones=true;
            int anchor=game.Steps.Count, fields=game.Fields;
            var before=game.Preview();
            var pointer=game.MeasurePointer(default,out var scene);
            var forecasts=game.IdleForecast(default,out var map);
            var routes=map?.Options(anchor,game.TrialMemory,pointer,scene);
            var history=game.TrialMemory.Where(n => n.Anchor==anchor).ToArray();
            var exploration=Enumerable.Range(0,history.Length+1).Select(count =>
            {
                var prefix=history.Take(count).ToArray();
                var attempts=StrategyReview.Attempts(anchor,prefix);
                var stalled=CopperPlay.Exploration.Stalled(attempts,StrategyReview.Radius);
                var origins=map?.Options(anchor,prefix,pointer,scene) ?? [];
                var objectives=map?.Discover(origins,attempts,pointer) ?? [];
                if (stalled!=null && objectives.Any(o => CopperPlay.Exploration.Nearby(
                    o.Position,stalled.Target,StrategyReview.Radius))) throw new InvalidDataException("Stalled target resurfaced.");
                return new { count,stalled,objectives,
                    wouldBlockNext=count<history.Length && StrategyReview.Matches(stalled,history[count].Spatial) };
            }).ToArray();
            var proposals=game.TrialMemory.Where(n => n.Anchor==anchor && n.Spatial!=null)
                .Select(n => new { n.Spatial,route=map?.Plan(n.Spatial) }).ToArray();
            if (!game.Preview().SequenceEqual(before) || game.Fields!=fields ||
                !game.Steps.SequenceEqual(saved.Journal.Steps) || game.Budget.Requests!=0)
                throw new InvalidDataException("Route analysis changed the run.");
            return (JsonSerializer.Serialize(new { anchor,fields,forecasts=forecasts.Count,
                tracks=pointer?.Tracks ?? scene?.Tracks,mapAvailable=map!=null,routes,proposals,exploration }),before);
        }
        var first=Replay();
        var second=Replay();
        if (first.Report!=second.Report || !first.Before.SequenceEqual(second.Before))
            throw new InvalidDataException("Route analysis did not reproduce.");
        Directory.CreateDirectory(args[2]);
        File.WriteAllBytes(Path.Combine(args[2],"before.png"),first.Before);
        File.WriteAllText(Path.Combine(args[2],"report.json"),first.Report);
        Console.WriteLine($"Verified routes from {saved.Journal.Steps.Length} steps twice, zero API requests.");
        return 0;
    }

    internal static int Horizons(string[] args)
    {
        if (args.Length is not (5 or 6)) throw new ArgumentException("--offline-horizons <checkpoint> <new directory> <ROM> <disk> [spatial observations JSON]");
        using var observations=args.Length==6 ? JsonDocument.Parse(File.ReadAllBytes(args[5])) : null;
        var saved = GameLongplayCheckpoint.Read(args[1]);
        var options = CopperScreenStartupOptions.Parse(["--profile","lightweight-a500-kickstart13",
            "--kickstart",args[3],args[4]],AppContext.BaseDirectory);
        if (options.Error != null) throw new InvalidDataException(options.Error);
        if (Directory.Exists(args[2])) throw new IOException("Use a new report directory.");
        var folder = Directory.CreateDirectory(args[2]).FullName;
        using var session = new CopperScreenLightweightSession(options);
        var rows = new List<object>();
        int index=0;
        foreach (var note in saved.Journal.TrialMemory ?? [])
        {
            if (TrialVariants.Target(note.Actions)<0) continue;
            var prefix = saved.Journal.Steps[..note.Anchor];
            using var game = session.CreateGameLongplay("",null,LongplayLimits.Default,saved with
            {
                Journal=saved.Journal with { Steps=prefix,TrialMemory=null,Milestones=null,EstimatedUsd=0,Requests=0 }
            });
            game.RestoreJournal(prefix,default);
            game.UseMilestones=true;
            var before=game.Preview();
            var plan=new LongplayTrialPlan("probe",note.Expected,note.Actions,new("Verify progress.","Observe a visible change."))
                { Spatial=note.Spatial };
            JsonElement row=default;
            if (observations!=null && observations.RootElement.TryGetProperty(index.ToString(),out row))
                plan=plan with { Spatial=SpatialGoal.Read(row) };
            using var trial=game.BeginTrial(plan,default);
            using var sham=game.BeginTrial(plan with { Actions=TrialVariants.Control(plan.Actions) },default,true);
            var samples=game.Horizons(trial,sham,default);
            foreach (var s in samples)
            {
                using var replay=game.ReplayHorizon(s,default);
                var control=s.Plan with { Actions=TrialVariants.Control(s.Plan.Actions) };
                using var check=game.BeginTrial(control,default,true);
                if (check.Steps[^1].Picture!=s.ControlPicture || !check.After.SequenceEqual(s.Control) ||
                    replay.EndFields!=trial.EndFields+s.ExtraFields || check.EndFields!=replay.EndFields)
                    throw new InvalidDataException("Matched replay mismatch.");
                var name=$"{index:D2}-{s.ExtraFields:D3}";
                File.WriteAllBytes(Path.Combine(folder,name+"-actual.png"),s.Actual);
                File.WriteAllBytes(Path.Combine(folder,name+"-control.png"),s.Control);
                using var actual=SkiaSharp.SKBitmap.Decode(s.Actual);
                using var baseline=SkiaSharp.SKBitmap.Decode(s.Control);
                int different=actual.Pixels.Zip(baseline.Pixels).Count(p => p.First!=p.Second);
                LongplayTrialJudgment? assessment=null;
                if (plan.Spatial is { } goal && row.ValueKind==JsonValueKind.Object &&
                    row.TryGetProperty(s.ExtraFields.ToString(),out var endpoint))
                    assessment=goal.Check(SpatialGoal.Read(endpoint),s.Changes,true,
                        new("confirmed","Offline candidate.",true,ExtraFields:s.ExtraFields));
                rows.Add(new { index,note.Anchor,note.Expected,s.ExtraFields,different,eligible=s.DistinctFrom(before),
                    plan.Spatial,s.Changes,assessment,
                    replay.EndFields,s.Picture,s.ControlPicture });
                Console.WriteLine($"{name} verified, {different} differing pixels");
            }
            if (!game.Preview().SequenceEqual(before) || !game.Steps.SequenceEqual(prefix) || game.Budget.Requests!=0)
                throw new InvalidDataException("Offline evaluation changed the run.");
            index++;
        }
        File.WriteAllText(Path.Combine(folder,"report.json"),JsonSerializer.Serialize(rows));
        return 0;
    }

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
            game.UseMilestones = true;
            var before = game.Preview();
            var pointer = game.MeasurePointer(default,out var sceneMotion);
            var survey = game.DiscoverControls(pointer,default);
            var menu = VerifiedAction.Menu(survey,pointer,game.Steps.Count,game.Fields,true,game.TrialMemory,game.KnownControls);
            Console.WriteLine(string.Join(" ",menu.Select(m => $"{m.Id}={m.Observed?.StatusWord ?? "?"}")));
            // Filter using the original history first. Only the disposable replay
            // may start a fresh batch for a checkpoint at the failed-trial limit.
            bool stalled = game.TrialLimitReached;
            if (stalled) game.ClearStalledProbes();
            var replays = new List<object>();
            foreach (var choice in menu)
            {
                var selection = JsonSerializer.SerializeToElement(new[] { new { kind = "sequence", control = choice.Id } });
                var (inputs,id) = CopperScreenAiStartup.ResolveActions(selection,menu,true);
                var plan = new LongplayTrialPlan("probe","Observe a visible change.",inputs,
                    game.Milestones.Active ?? new("Test a control.","The screen changes.")) { SelectedSequence = id };
                using var trial = game.BeginTrial(plan,default);
                using var sham = game.BeginTrial(CopperScreenAiStartup.WithoutFinalClick(plan)!,default,comparisonOnly:true);
                if (id != choice.Id || !trial.Steps.Select(s => s.Action).SequenceEqual(choice.Inputs) ||
                    trial.EndFields - trial.AnchorFields != choice.Fields ||
                    !trial.VisibleChange || trial.After.SequenceEqual(sham.After))
                    throw new InvalidDataException($"Sequence {id} did not reproduce its inputs and visible effect.");
                replays.Add(new { id, inputs = trial.Steps.Length, choice.Fields, endPicture = trial.Steps[^1].Picture });
            }
            if (!ReferenceEquals(survey,game.DiscoverControls(pointer,default)) ||
                !before.SequenceEqual(game.Preview()) || !game.Steps.SequenceEqual(saved.Journal.Steps) ||
                game.Budget.Requests != 0) throw new InvalidDataException("Control survey changed the run.");
            Console.WriteLine($"Steps {game.Steps.Count}, tested {survey.Tested}, repeated {survey.Responses.Length}, joint {survey.Responses.Count(r => r.Sequence != null)}, fields {survey.Fields}");
            Console.WriteLine($"Replayed {replays.Count} verified selections without committing.");
            var temp = Directory.CreateTempSubdirectory("control-survey-");
            try
            {
                var path = Path.Combine(temp.FullName,"survey.game-longplay");
                game.Save(path,false);
                var restored = GameLongplayCheckpoint.Read(path);
                if (!game.KnownControls.SequenceEqual(restored.Journal.Controls ?? []))
                    throw new InvalidDataException("Control memory failed to round-trip.");
            }
            finally { temp.Delete(true); }
            return JsonSerializer.Serialize(new { anchor = game.Steps.Count, stalled, pointer, sceneMotion, survey, menu, replays,
                controls = game.KnownControls });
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
