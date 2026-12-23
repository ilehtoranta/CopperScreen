using CopperScreen;
using CopperPlay;
using System.Text.Json;

internal static class OfflineTeacher
{
    internal static int Run(string[] args)
    {
        bool continuity=args.LastOrDefault()=="--continuity";
        if(continuity) args=args[..^1];
        bool rehearse=args.LastOrDefault()=="--rehearse";
        if(rehearse) args=args[..^1];
        bool transfer=args.Length==8 && args[7]=="--transfer";
        if((!transfer && args.Length!=7) || Directory.Exists(args[4]))
            throw new ArgumentException("--offline-teacher opening ROM disk new-directory skill-folder verified-recording [--transfer] [--rehearse] [--continuity]");
        var opening=GameLongplayCheckpoint.Read(args[1]);
        var recording=GameLongplayCheckpoint.Read(args[6]);
        if(!opening.Origin.SequenceEqual(recording.Origin)) throw new InvalidDataException("Wrong opening.");
        var goal=recording.Journal.Goal;
        var folder=Directory.CreateDirectory(Path.Combine(args[4],"CopperPlay.skills")).FullName;
        foreach(var f in Directory.GetFiles(args[5],"*.performance.json"))
            File.Copy(f,Path.Combine(folder,Path.GetFileName(f)));
        if(continuity)
            foreach(var f in Directory.GetFiles(args[5],"*.policy"))
                File.Copy(f,Path.Combine(folder,Path.GetFileName(f)));
        var route=Directory.GetFiles(folder,"*.performance.json")
            .Select(f=>JsonSerializer.Deserialize<PerformanceMemory>(File.ReadAllBytes(f))!).Single(m=>m.Objective==goal);
        var history=recording.Journal.Steps.Select(s=>new DemonstrationStep(
            new(s.Action.Held(),s.Action.Frames,s.Action.X,s.Action.Y),s.Picture));
        if(route.Steps.Length!=recording.Journal.Steps.Length || !route.Matches(route.Origin,goal,history))
            throw new InvalidDataException("The selected recording is not the verified demonstration.");
        var settings=CopperScreenStartupOptions.Parse(["--profile","lightweight-a500-kickstart13",
            "--kickstart",args[2],args[3]],AppContext.BaseDirectory);
        if(settings.Error!=null) throw new InvalidDataException(settings.Error);
        using var session=new CopperScreenLightweightSession(settings);
        CopperScreenGameLongplay Open(bool practice)
        {
            var game=session.CreateGameLongplay("",null,LongplayLimits.Default,
                opening with {Journal=opening.Journal with {Goal=goal}});
            game.UseKnowledge(args[4],practice);
            if(route.Earlier?.LastOrDefault() is {} prior) game.StartSection(goal,default,prior.Objective);
            else game.StartDirect();
            return game;
        }
        using var trainer=Open(true);
        var before=trainer.Preview();
        var policy=trainer.LearnDemonstration(default)??throw new InvalidDataException("No training sites.");
        if(!before.SequenceEqual(trainer.Preview()) || trainer.Budget.Requests!=0)
            throw new InvalidDataException("Training leaked.");
        Console.WriteLine($"Verified {route.Steps.Length} teacher inputs. Learned {policy.Lessons.Length} corrections.");
        Console.WriteLine($"Pace indicator {policy.Pace?.Gauge.Kind??"unavailable"}, {policy.Pace?.Values.Count(v=>v!=null)??0} readings.");
        var sites=DemonstrationPolicy.Sites(route,policy.Start);
        var train=DemonstrationPolicy.TrainingSites(sites);
        var heldOut=sites.Except(train).Where(i=>!transfer ||
            train.All(j=>Math.Abs(i-j)>4) && route.Steps[i].Input.Fields==route.Steps[i+1].Input.Fields).ToArray();
        var tests=(from i in heldOut
                   let examples=policy.Lessons.Where(l=>DemonstrationPolicy.Same(route.Steps[i].Input,route.Steps[l.At].Input))
                   where examples.Any()
                   select (i,donor:examples.GroupBy(l=>l.Perturbation).MaxBy(g=>g.Count())!.Key)).ToArray();
        if(tests.Length==0) throw new InvalidDataException("No transferable correction.");
        var (at,donor)=tests[transfer ? 0 : tests.Length*2/3];
        Console.WriteLine($"Held-out intervention at {at}, alternate demonstrated control {donor}.");
        void Perturb(CopperScreenGameLongplay game)
        {
            for(int i=game.Steps.Count;i<=at;i++)
            {
                var input=route.Steps[i].Input;
                if(i==at) input=input with {Held=route.Steps[donor].Input.Held};
                game.QueueDirect([input]);
                game.ExecuteDirect(default);
                if(i<at && game.Steps[^1].Picture!=route.Steps[i].Outcome)
                    throw new InvalidDataException("Uncontrolled deviation.");
            }
        }
        var reference=policy.Frames;
        var errors=new List<double>();
        var corrected=new List<double>();
        void Measure(CopperScreenGameLongplay game,List<double> loss)
        {
            int i=game.Steps.Count-1;
            if(i>at && i<route.Steps.Length && loss.Count<i-at)
                loss.Add(DemonstrationPolicy.Distance(reference[i-policy.Start],game.CurrentTeacherView()));
        }
        Perturb(trainer);
        if(rehearse)
        {
            var perturbed=trainer.Preview();
            int fields=trainer.Fields;
            if(!trainer.PractiseRecovery(default) || fields!=trainer.Fields ||
               !perturbed.SequenceEqual(trainer.Preview()) || trainer.Budget.Requests!=0)
                throw new InvalidDataException("Recovery practice failed.");
            Console.WriteLine($"Private recovery trials {trainer.RecoveryTrials}.");
        }
        trainer.Budget.Changed=()=>Measure(trainer,errors);
        while(trainer.Steps.Count<route.Steps.Length)
        {
            trainer.QueueDirect([route.Steps[trainer.Steps.Count].Input]);
            trainer.ExecuteDirect(default);
        }
        File.WriteAllBytes(Path.Combine(args[4],"baseline-at-reference.png"),trainer.Preview());
        using var test=Open(false);
        Perturb(test);
        if(!test.Steps.SequenceEqual(trainer.Steps.Take(test.Steps.Count))) throw new InvalidDataException("Different injection.");
        string checkpoint=Path.Combine(args[4],"interrupted.game-longplay");
        bool captured=false,split=false;
        test.Budget.Changed=()=>
        {
            Measure(test,corrected);
            if(!continuity || test.Knowledge?.Recovery==null || split) return;
            bool pending=test.Direct is {Length:>0};
            if(!pending && (captured || test.Steps.Count<at+6)) return;
            test.Save(checkpoint,captured);
            captured=true;
            split=pending;
        };
        bool acted=test.FollowTeacher(default);
        if(corrected.Count!=0)
            Console.WriteLine($"Mean visual error over first three holds {errors.Take(3).Average():F6} vs {corrected.Take(3).Average():F6}, "+
                $"matched {corrected.Count} holds {errors.Take(corrected.Count).Average():F6} vs {corrected.Average():F6}");
        Console.WriteLine($"Follow-through fields {test.Fields-trainer.Fields}.");
        while(test.Fields>trainer.Fields)
        {
            trainer.QueueDirect([route.Steps[^1].Input with {Fields=Math.Min(test.Fields-trainer.Fields,route.Steps[^1].Input.Fields)}]);
            trainer.ExecuteDirect(default);
        }
        File.WriteAllBytes(Path.Combine(args[4],"uncorrected.png"),trainer.Preview());
        File.WriteAllBytes(Path.Combine(args[4],"recovered.png"),test.Preview());
        Console.WriteLine($"Corrections {test.AppliedCorrections}, reached {test.Steps.Count} inputs, review {test.Knowledge!.Reviewing}.");
        if(!acted || test.AppliedCorrections==0 || test.Budget.Requests!=0 || trainer.Budget.Requests!=0 ||
            !test.Knowledge.Reviewing || test.HasVerifiedPerformance || test.Fields!=trainer.Fields)
            throw new InvalidDataException("Incomplete recovery trial.");
        test.Save(Path.Combine(args[4],"recovered.game-longplay"),false);
        test.VerifyReplay(default);
        if(continuity)
        {
            if(!captured) throw new InvalidDataException("No recovery checkpoint was observed.");
            var saved=GameLongplayCheckpoint.Read(checkpoint);
            using var resumed=session.CreateGameLongplay("",null,LongplayLimits.Default,saved);
            resumed.RestoreJournal(saved.Journal.Steps,default);
            resumed.UseKnowledge(args[4],false);
            if(!resumed.FollowTeacher(default) || resumed.Fields!=test.Fields ||
               !resumed.Steps.SequenceEqual(test.Steps) || resumed.AppliedCorrections!=test.AppliedCorrections ||
               resumed.Knowledge is not {Reviewing:true,Recovery:null} || resumed.Budget.Requests!=0 ||
               !resumed.Preview().SequenceEqual(test.Preview()))
                throw new InvalidDataException("Recovery differed after restart.");
            Console.WriteLine($"Recovery checkpoint restored exactly. Split correction: {split}.");
        }
        Console.WriteLine("Forward recovery replay passed. No promotion or API calls.");
        return 0;
    }
}
