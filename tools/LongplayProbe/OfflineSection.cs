using CopperScreen;
using CopperPlay;

internal static class OfflineSection
{
    internal static int Run(string[] args)
    {
        if(args.Length!=7) throw new ArgumentException("--offline-section opening recording ROM disk isolated-folder prerequisite");
        var opening=GameLongplayCheckpoint.Read(args[1]);
        var recording=GameLongplayCheckpoint.Read(args[2]);
        var settings=CopperScreenStartupOptions.Parse(["--profile","lightweight-a500-kickstart13",
            "--kickstart",args[3],args[4]],AppContext.BaseDirectory);
        if(settings.Error!=null) throw new InvalidDataException(settings.Error);
        using var session=new CopperScreenLightweightSession(settings);
        const string goal="Offline test only: reproduce two previously observed transitions";
        CopperScreenGameLongplay Open(string objective,bool practice)
        {
            var game=session.CreateGameLongplay("",null,LongplayLimits.Default,
                opening with {Journal=opening.Journal with {Goal=objective}});
            game.UseKnowledge(args[5],practice);
            return game;
        }
        if(args[0]=="--offline-long-route")
        {
            using var run=Open(args[6],false);
            run.StartDirect();
            if(run.FollowPerformance(true,default)==null || !run.HasVerifiedPerformance ||
                !run.Steps.SequenceEqual(recording.Journal.Steps))
                throw new InvalidDataException("Verified prefix mismatch.");
            int boundary=run.Steps.Count;
            Console.WriteLine($"Matched original {boundary} inputs at field {run.Fields}.");
            const string extension="Offline fixture for a long direct journal";
            run.ContinueAfterRecall(extension);
            var batch=Enumerable.Range(0,InputMacro.MaxSegments).Select(_=>new InputSegment([],1,0,0)).ToArray();
            while(run.Steps.Count<1900)
            {
                run.QueueDirect(batch);
                run.ExecuteDirect(default);
            }
            run.QueueDirect(batch);
            string file=Path.Combine(args[5],"long.game-longplay");
            run.Save(file,false);
            var saved=GameLongplayCheckpoint.Read(file);
            run.ExecuteDirect(default);
            if(!run.RememberPerformance("Offline fixture with single-field releases."))
                throw new InvalidDataException("Fixture already exists.");
            var fixtureFile=Directory.GetFiles(Path.Combine(args[5],"CopperPlay.skills"),"*.performance.json")
                .Single(f=>System.Text.Json.JsonSerializer.Deserialize<PerformanceMemory>(File.ReadAllBytes(f))!.Objective==extension);
            using var reader=new BinaryReader(File.OpenRead(file));
            reader.BaseStream.Position=8;
            int bytes=reader.ReadInt32();
            long size=new FileInfo(fixtureFile).Length;
            if(bytes<=256*1024 || size<=256*1024) throw new InvalidDataException("Storage threshold untested.");
            Console.WriteLine($"Journal {bytes} bytes, route {size} bytes. Restoring queued inputs.");
            using var restoredRun=session.CreateGameLongplay("",null,LongplayLimits.Default,saved);
            restoredRun.RestoreJournal(saved.Journal.Steps,default);
            restoredRun.UseKnowledge(args[5],false);
            restoredRun.ExecuteDirect(default);
            if(!restoredRun.HasVerifiedPerformance || restoredRun.Knowledge?.Section?.Boundary!=boundary ||
                !restoredRun.Steps.SequenceEqual(run.Steps) || !restoredRun.Preview().SequenceEqual(run.Preview()) ||
                restoredRun.Budget.Requests+run.Budget.Requests!=0) throw new InvalidDataException("Long replay mismatch.");
            Console.WriteLine($"Exact match at {restoredRun.Steps.Count} inputs, {restoredRun.Fields} fields, zero API calls.");
            return 0;
        }
        using var trainer=Open(args[6],true);
        if(args[0] is "--offline-pace" or "--offline-refine")
        {
            trainer.StartDirect();
            if(!trainer.TimeTrial || trainer.FollowPerformance(true,default)!=null)
                throw new InvalidDataException("Expected time trial without automatic replay.");
            var route=Directory.GetFiles(Path.Combine(args[5],"CopperPlay.skills"),"*.performance.json")
                .Select(f=>System.Text.Json.JsonSerializer.Deserialize<PerformanceMemory>(File.ReadAllBytes(f))!)
                .Single(m=>m.Objective==args[6]);
            int prefix=PracticeOpening.Detect(route);
            if(trainer.Steps.Count!=prefix || trainer.Budget.Requests!=0 ||
               !trainer.Steps.SequenceEqual(recording.Journal.Steps.Take(prefix)))
                throw new InvalidDataException("Setup mismatch.");
            if(args[0]=="--offline-refine")
            {
                Console.WriteLine($"Matched {prefix} setup inputs, {trainer.Fields} fields.");
                Console.WriteLine(trainer.RefineVerified(default));
                Console.WriteLine($"Continuation rollouts {trainer.ContinuationTrials}");
                var changed=new List<int>();
                if(trainer.Knowledge?.Reviewing!=true || trainer.Steps.Count!=route.Steps.Length ||
                    trainer.Fields>=route.Duration() || trainer.Budget.Requests!=0)
                    throw new InvalidDataException("Missing offline candidate.");
                for(int i=0;i<route.Steps.Length;i++)
                {
                    var a=trainer.Steps[i].Action;
                    var b=route.Steps[i].Input;
                    if(a.X!=b.X || a.Y!=b.Y)
                        throw new InvalidDataException("Control changed.");
                    if(!a.Held().SequenceEqual(b.Held))
                    {
                        Console.WriteLine($"Changed held set at {i}");
                        if(!route.Steps.Skip(i-1).Take(3).Any(s=>a.Held().SequenceEqual(s.Input.Held)))
                            throw new InvalidDataException("Unknown control.");
                    }
                    if(a.Frames!=b.Fields || !a.Held().SequenceEqual(b.Held)) changed.Add(i);
                }
                if(changed.First()<prefix || changed.Last()-changed.First()>=RouteRefinement.Span ||
                    changed.Last()>=route.Steps.Length-2) throw new InvalidDataException("Edit escaped window.");
                File.WriteAllBytes(Path.Combine(args[5],"candidate.png"),trainer.Preview());
                Console.WriteLine($"Checking {trainer.Fields} fields from origin, changed indices {string.Join(",",changed)}.");
                trainer.VerifyReplay(default);
                Console.WriteLine("Exact replay passed. No promotion or API calls.");
                return 0;
            }
            if(prefix>0)
            {
                var ready=trainer.Preview();
                File.WriteAllBytes(Path.Combine(args[5],"handoff.png"),ready);
                Console.WriteLine($"Matched {prefix} setup inputs, {trainer.Fields} fields, zero API calls.");
                trainer.QueueDirect([route.Steps[prefix].Input]);
                trainer.ExecuteDirect(default);
                if(!trainer.CanRetry || trainer.Steps[^1].Picture!=route.Steps[prefix].Outcome)
                    throw new InvalidDataException("Missing practice start.");
                var path=Path.Combine(args[5],"setup-test.game-longplay");
                trainer.Save(path,false);
                var saved=GameLongplayCheckpoint.Read(path);
                using var restored=session.CreateGameLongplay("",null,LongplayLimits.Default,saved);
                restored.RestoreJournal(saved.Journal.Steps,default);
                restored.UseKnowledge(args[5],true);
                if(!restored.CanRetry || !restored.Preview().SequenceEqual(trainer.Preview()))
                    throw new InvalidDataException("Setup checkpoint did not resume.");
                restored.RetrySection();
                if(!restored.Preview().SequenceEqual(ready) || restored.Fields!=route.Steps.Take(prefix).Sum(s=>s.Input.Fields) ||
                   restored.Budget.Requests!=0) throw new InvalidDataException("Restored setup did not match.");
                Console.WriteLine("Resumed and retried at the same gameplay start.");
                trainer.RetrySection();
                if(trainer.Steps.Count!=prefix || !ready.SequenceEqual(trainer.Preview()) ||
                   trainer.FollowPerformance(true,default)!=null || trainer.Knowledge!.SetupAttempts?.Length!=1)
                    throw new InvalidDataException("Practice restart mismatch.");
            }
            foreach(var step in route.Steps.Skip(prefix).SkipLast(1))
            {
                trainer.QueueDirect([step.Input]);
                trainer.ExecuteDirect(default);
                if(trainer.Steps[^1].Picture!=step.Outcome) throw new InvalidDataException("Prefix mismatch.");
            }
            var last=route.Steps[^1].Input;
            int left=last.Fields;
            while(left>0)
            {
                int n=Math.Min(left,Math.Max(1,last.Fields/10));
                trainer.QueueDirect([last with {Fields=n,X=left==last.Fields?last.X:0,Y=left==last.Fields?last.Y:0}]);
                trainer.ExecuteDirect(default);
                File.WriteAllBytes(Path.Combine(args[5],$"finish-{trainer.Fields}.png"),trainer.Preview());
                left-=n;
            }
            if(trainer.Steps[^1].Picture!=route.Final().Outcome || trainer.Budget.Requests!=0 ||
                trainer.Fields!=route.Duration()) throw new InvalidDataException("Finish mismatch.");
            Console.WriteLine($"Verified {route.Steps.Length} inputs, {trainer.Fields} fields. Intermediate pictures saved for inspection.");
            return 0;
        }
        trainer.StartSection(goal,default);
        int start=trainer.Steps.Count;
        if(!trainer.Steps.SequenceEqual(recording.Journal.Steps.Take(start))) throw new InvalidDataException("Prefix mismatch");
        var picture=trainer.Preview();
        Console.WriteLine($"Matched {start} verified segments.");
        if(args[0]=="--offline-timing")
        {
            int warnings=0,pairs=0,interventions=0;
            bool following=true;
            foreach(var step in recording.Journal.Steps.Skip(start))
            {
                if(trainer.Forecast() is not {Warn:true})
                {
                    Play(step.Action);
                    if(following && trainer.Steps[^1]!=step) throw new InvalidDataException("Replay drift.");
                    continue;
                }
                var before=trainer.Preview();
                int fields=trainer.Fields,count=trainer.Steps.Count;
                var held=trainer.Steps[^1].Action;
                trainer.QueuePredicted([new(held.Held(),60,0,0)],trainer.Predictions());
                if(!before.SequenceEqual(trainer.Preview()) || trainer.Fields!=fields || trainer.Steps.Count!=count)
                    throw new InvalidDataException("Private trial leaked.");
                warnings++;
                foreach(var test in trainer.LastTiming)
                {
                    pairs++;
                    Console.WriteLine($"At {count}: continue {test.Continue:F4}, early {test.Early:F4}, delayed {test.Delayed:F4}");
                }
                trainer.ExecuteDirect(default);
                following&=trainer.Steps[^1]==step;
                if(trainer.LastTiming.Length>0)
                {
                    bool act=trainer.LastTiming.Any(t=>t.Advantage>.025);
                    if(act) interventions++;
                    if(act==(trainer.Steps[^1].Action.Control==held.Control))
                        throw new InvalidDataException("Timing decision mismatch.");
                }
                if(warnings==4) break;
            }
            if(pairs==0 || trainer.Budget.Requests!=0) throw new InvalidDataException("No offline timing comparisons.");
            var committed=trainer.Steps.Skip(start).ToArray();
            trainer.RetrySection();
            foreach(var step in committed)
            {
                Play(step.Action);
                if(trainer.Steps[^1]!=step) throw new InvalidDataException("Timing trial altered replay.");
            }
            using var live=Open(goal,false);
            live.StartDirect();
            if(live.Budget.Requests!=0 || live.LastTiming.Length!=0) throw new InvalidDataException();
            Console.WriteLine($"Warnings {warnings}, comparisons {pairs}, interventions {interventions}, replay exact, memory reopened.");
            return 0;
        }
        if(args[0]=="--offline-optimization")
        {
            int trials=0,changed=0,decisions=0;
            foreach(var step in recording.Journal.Steps.Skip(start).Take(4))
            {
                var a=step.Action;
                InputSegment[] plan=[new(a.Held(),a.Frames,a.X,a.Y)];
                var before=trainer.Preview();
                int fields=trainer.Fields,count=trainer.Steps.Count;
                trainer.QueuePredicted(plan,trainer.Predictions());
                if(!before.SequenceEqual(trainer.Preview()) || trainer.Fields!=fields || trainer.Steps.Count!=count)
                    throw new InvalidDataException("Practice branch leaked.");
                if(trainer.LastSearch is {} result)
                {
                    decisions++;
                    trials+=result.Trials;
                    if(result.Improved) changed++;
                    Console.WriteLine($"{result.Trials} x {result.Horizon} fields, value {result.Baseline:F5} -> {result.Score:F5}, accepted={result.Improved}");
                }
                var queued=trainer.Direct!.Single();
                trainer.ExecuteDirect(default);
                if(trainer.Fields!=fields+queued.Frames || trainer.Steps.Count!=count+1 ||
                    trainer.Steps[^1].Action!=queued || trainer.Budget.Requests!=0)
                    throw new InvalidDataException("Unexpected committed action.");
            }
            var committed=trainer.Steps.Skip(start).ToArray();
            trainer.RetrySection();
            foreach(var step in committed)
            {
                Play(step.Action);
                if(trainer.Steps[^1]!=step) throw new InvalidDataException("Private trials altered replay.");
            }
            Console.WriteLine("Committed inputs replayed with matching digests.");
            using var live=Open(goal,false);
            live.StartDirect();
            live.QueuePredicted([new([],12,0,0)],trainer.Predictions());
            if(live.LastSearch!=null || live.Budget.Requests!=0 || decisions<2)
                throw new InvalidDataException("Expected repeated practice-only searches.");
            Console.WriteLine($"{decisions} searches, {trials} private trials, {changed} accepted. Forward search disabled.");
            return 0;
        }
        void Play(GameLongplayAction a)
        {
            trainer.QueueDirect([new(a.Held(),a.Frames,a.X,a.Y)]);
            trainer.ExecuteDirect(default);
        }
        Play(new("hold","",5));
        trainer.RetrySection();
        if(!picture.SequenceEqual(trainer.Preview()) || trainer.Knowledge!.Section!.Attempts.Length!=1)
            throw new InvalidDataException("Retry mismatch");
        foreach(var step in recording.Journal.Steps.Skip(start).Take(2))
        {
            Play(step.Action);
            if(trainer.Steps[^1]!=step) throw new InvalidDataException("Continuation mismatch");
        }
        Console.WriteLine("Restored practice state and matched two recorded inputs.");
        trainer.RememberPerformance("Offline fixture matched recorded outcomes.");
        using var forward=Open(goal,false);
        forward.StartSection(goal,default,args[6]);
        if(forward.BoundaryImage==null || !forward.BoundaryImage.SequenceEqual(picture) ||
            forward.Steps.Count!=start) throw new InvalidDataException("Forward boundary mismatch.");
        if(forward.CanRetry || forward.FollowPerformance(true,default)==null ||
            !forward.Steps.SequenceEqual(trainer.Steps) || !forward.Preview().SequenceEqual(trainer.Preview()) ||
            trainer.Budget.Requests+forward.Budget.Requests!=0) throw new InvalidDataException("Forward mismatch");
        Console.WriteLine($"Matched {forward.Steps.Count} segments from origin without retries or API calls.");
        const string third="Offline fixture: match the next recorded transition";
        forward.ContinueAfterRecall(third);
        var next=recording.Journal.Steps[start+2];
        var input=next.Action;
        forward.QueueDirect([new(input.Held(),input.Frames,input.X,input.Y)]);
        forward.ExecuteDirect(default);
        if(forward.Steps[^1]!=next || forward.CanRetry || forward.Budget.Requests!=0)
            throw new InvalidDataException("Forward extension mismatch.");
        forward.RememberPerformance("Offline fixture matched the next recorded outcome.");
        var routes=Directory.GetFiles(Path.Combine(args[5],"CopperPlay.skills"),"*.performance.json")
            .Select(f=>System.Text.Json.JsonSerializer.Deserialize<PerformanceMemory>(File.ReadAllBytes(f))!);
        var chain=routes.Single(r=>r.Objective==third);
        if(!chain.ValidChain() || chain.Earlier is not [var first,var second] || first.End!=start ||
            first.Objective!=args[6] || second.End!=start+2 || second.Objective!=goal || chain.Final().End!=start+3)
            throw new InvalidDataException("Missing checkpoint history.");
        Console.WriteLine($"Matched fixture boundaries {first.End}, {second.End}, {chain.Final().End}.");
        return 0;
    }
}