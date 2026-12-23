using CopperPlay;
using CopperScreen;
using System.Text.Json;
using System.Security.Cryptography;

internal static class OfflineTrajectories
{
    internal static int Manoeuvres(string[] args)
    {
        if(args.Length!=3) throw new ArgumentException("--offline-manoeuvres recording first-step");
        var steps=GameLongplayCheckpoint.Read(args[1]).Journal.Steps;
        int first=int.Parse(args[2]);
        if(first<1 || first>steps.Length) throw new ArgumentOutOfRangeException(nameof(first));
        IEnumerable<(int,InputSegment,int[],int)> Samples()
        {
            for(int i=first;i<=steps.Length;i++)
            {
                var a=steps[i-1].Action;
                using var image=SkiaSharp.SKBitmap.Decode(Path.Combine(Path.GetDirectoryName(args[1])!,$"{i:D3}.png"))
                    ?? throw new InvalidDataException("Missing observation.");
                var pixels=image.Pixels.Select(c=>unchecked((int)(uint)c)).ToArray();
                yield return (i,new(a.Held(),a.Frames,a.X,a.Y),pixels,image.Width);
            }
        }
        Console.WriteLine(JsonSerializer.Serialize(CopperScreenGameLongplay.MeasureHolds(Samples())));
        return 0;
    }

    internal static int Anticipate(string[] args)
    {
        var model=JsonSerializer.Deserialize<TrajectoryControl>(File.ReadAllBytes(args[1]))!;
        var saved=GameLongplayCheckpoint.Read(args[2]);
        var id=Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(saved.Journal.Steps)));
        if(model.Runs.Last().Id!=id) throw new InvalidDataException("Expected the latest trajectory's checkpoint.");
        while(model.Runs.Count>2)
        {
            EvaluateLast(model);
        }
        return 0;
    }

    private static void EvaluateLast(TrajectoryControl model)
    {
        var held=model.Runs.Last();
        model.Runs.RemoveAt(model.Runs.Count-1);
        if(model.Runs.Any(r=>r.Id==held.Id)) throw new InvalidDataException("Duplicate test run.");
        var learner=new AnticipatoryControl(model);
        int n=0,warnings=0,hits=0,events=0,examples=0;
        double error=0,baseline=0;
        for(int i=1;i<held.Steps.Length;i++)
        {
            var forecast=learner.Predict(held.Steps[..i]);
            if(forecast==null || learner.ObservedShift(held.Steps,i) is not bool shift) continue;
            n++;
            if(shift) events++;
            error+=Math.Pow(forecast.Probability-(shift?1:0),2);
            baseline+=Math.Pow(learner.BaseRate-(shift?1:0),2);
            if(!forecast.Warn) continue;
            warnings++;
            if(shift) hits++;
            if(forecast.SuccessfulExample!=null) examples++;

        }
        if(n==0) { Console.WriteLine("No comparable windows for "+held.Id); return; }
        Console.WriteLine(JsonSerializer.Serialize(new {training=model.Runs.Count,held.Id,n,events,warnings,hits,
            examples,brier=error/n,baseline=baseline/n}));
    }

    private static int TestCombinations(string[] args,int boundary,string origin,PartialProgress learned)
    {
        var opening=GameLongplayCheckpoint.Read(args[3]);
        if(Convert.ToHexString(SHA256.HashData(opening.Origin))!=origin || opening.Journal.Steps.Length!=0 ||
            Directory.Exists(args[6])) throw new InvalidDataException("Expected same opening and fresh output.");
        var recording=GameLongplayCheckpoint.Read(Path.Combine(args[2],"direct.game-longplay"));
        var settings=CopperScreenStartupOptions.Parse(["--profile","lightweight-a500-kickstart13",
            "--kickstart",args[4],args[5]],AppContext.BaseDirectory);
        if(settings.Error!=null) throw new InvalidDataException(settings.Error);
        using var session=new CopperScreenLightweightSession(settings);
        using var game=session.CreateGameLongplay("",null,LongplayLimits.Default,opening);
        var model=new TrajectoryControl();
        foreach(var run in learned.Runs) model.Progress.Runs.Add(run with {Section=game.PaceScope()});
        var folder=Directory.CreateDirectory(Path.Combine(args[6],"CopperPlay.skills")).FullName;
        CopperScreenAtomicFile.Write(Path.Combine(folder,origin+".trajectories.json"),JsonSerializer.SerializeToUtf8Bytes(model));
        game.UseKnowledge(args[6],true);
        game.StartDirect();
        int tested=0,accepted=0;
        foreach(var step in recording.Journal.Steps)
        {
            var a=step.Action;
            InputSegment[] plan=[new(a.Held(),a.Frames,a.X,a.Y)];
            if(game.Steps.Count==boundary) game.ResetTransitions();
            if(game.Steps.Count>=boundary && game.Combination() is {} candidate)
            {
                var before=game.Preview();
                int fields=game.Fields;
                var winner=game.CheckCombination(candidate,plan,default);
                bool won=winner!=null;
                if(game.Fields!=fields || !game.Preview().SequenceEqual(before) || game.Direct!.Length!=0)
                    throw new InvalidDataException("Private comparison leaked.");
                Console.WriteLine($"At {game.Steps.Count}, switch {winner?.Switch??candidate.Switch}, horizon {candidate.Fields}, accepted {won}");
                tested++;
                if(won) accepted++;
            }
            game.QueueDirect(plan);
            game.ExecuteDirect(default);
            if(game.Steps[^1]!=step || game.Budget.Requests!=0) throw new InvalidDataException("Replay mismatch.");
        }
        Console.WriteLine($"Matched {game.Steps.Count} segments. Compared {tested}, accepted {accepted}, no API requests.");
        return tested>0 ? 0 : 1;
    }

    internal static int Run(string[] args)
    {
        if(args.Length<5) throw new ArgumentException("--offline-trajectories new-folder held-out-failure success failure [failure...]");
        bool simulate=args[0]=="--offline-combine";
        bool partialTest=simulate || args[0] is "--offline-partial" or "--offline-motion";
        if(simulate && args.Length<9) throw new ArgumentException("--offline-combine boundary test opening ROM disk new-directory training training...");
        int boundary=partialTest ? int.Parse(args[1]) : 0;
        string? prefix=null;
        var model=new TrajectoryControl();
        string? origin=null;
        string key="";
        var paths=new HashSet<string>();
        ControlTransition[] Read(string folder)
        {
            var saved=GameLongplayCheckpoint.Read(Path.Combine(folder,"direct.game-longplay"));
            string scope=Convert.ToHexString(SHA256.HashData(saved.Origin));
            origin??=scope;
            if(origin!=scope) throw new InvalidDataException("Mixed origins.");
            var steps=saved.Journal.Steps;
            key=Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(steps)));
            if(!paths.Add(key)) throw new InvalidDataException("Duplicate trajectory.");
            int start=steps.Length,fields=0;
            while(start>0 && fields<TrajectoryControl.Horizon) fields+=steps[--start].Action.Frames;
            if(partialTest)
            {
                if(boundary<1 || boundary>=steps.Length) throw new InvalidDataException("Invalid boundary.");
                string hash=Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(steps[..boundary])));
                prefix??=hash;
                if(prefix!=hash) throw new InvalidDataException("Unmatched prefix.");
                start=boundary;
            }
            double[] Features(int i)
            {
                using var image=SkiaSharp.SKBitmap.Decode(Path.Combine(folder,$"{i:D3}.png"))??throw new InvalidDataException("Missing observation.");
                return SensoryInput.Encode(image.Pixels.Select(c=>unchecked((int)(uint)c)).ToArray(),image.Width,image.Height);
            }
            var prev=!partialTest && start>0 ? Features(start-1) : null;
            var current=Features(start);
            var results=new List<ControlTransition>();
            for(int i=start;i<steps.Length;i++)
            {
                var a=steps[i].Action;
                if(a.Kind!="hold") throw new InvalidDataException("Expected persistent controls.");
                var next=Features(i+1);
                results.Add(new(TrajectoryControl.State(current,prev),new(a.Held(),a.Frames,a.X,a.Y),next));
                prev=current;
                current=next;
            }
            return results.ToArray();
        }
        if(partialTest)
        {
            foreach(string folder in args.Skip(simulate?7:3))
            {
                var history=Read(folder);
                model.Progress.Learn(key,prefix!,history);
                if(args[0]=="--offline-motion") model.Learn(key,false,history);
            }
            var test=Read(args[2]);
            var learned=JsonSerializer.Deserialize<PartialProgress>(JsonSerializer.Serialize(model.Progress))!;
            if(args[0]=="--offline-motion")
            {
                var old=new MotionModel(learned.Runs,SensoryInput.FeatureCount,false);
                var richer=new MotionModel(learned.Runs,SensoryInput.FeatureCount);
                var trace=new MotionTrace(SensoryInput.FeatureCount);
                int evaluated=0,common=0;
                double originalError=0,newError=0;
                double previous=0,motion=0,stationary=0;
                foreach(var step in test)
                {
                    var current=step.State[..step.Next.Length];
                    if(old.Predict(current,trace,step.Input) is {} a && richer.Predict(current,trace,step.Input) is {} b)
                    {
                        evaluated++;
                        for(int i=0;i<current.Length;i++)
                        {
                            double change=step.Next[i]-current[i];
                            previous+=Math.Pow(change-a[i],2);
                            motion+=Math.Pow(change-b[i],2);
                            stationary+=change*change;
                        }
                    }
                    var same=model.Predict(step.State).FirstOrDefault(p=>p.Input.Fields==step.Input.Fields &&
                        ResponseMemory.Same(p.Input,step.Input));
                    if(same!=null && richer.Predict(current,trace,step.Input) is {} prediction)
                    {
                        common++;
                        for(int i=0;i<current.Length;i++)
                        {
                            double change=step.Next[i]-current[i];
                            originalError+=Math.Pow(change-same.ExpectedChange[i],2);
                            newError+=Math.Pow(change-prediction[i],2);
                        }
                    }
                    trace.Observe(current,step.Input,step.Next);
                }
                Console.WriteLine(JsonSerializer.Serialize(new {richer.Samples,held=test.Length,evaluated,previous,motion,stationary,common,originalError,newError}));
                return evaluated>0 ? 0 : 1;
            }
            if(simulate) return TestCombinations(args,boundary,origin!,learned);
            int suggestions=0,early=0,combinations=0;
            int remaining=test.Sum(t=>t.Input.Fields);
            foreach(var t in test)
            {
                if(learned.Combine(prefix!,t.State[..t.Next.Length]) is {} route)
                {
                    if(combinations++<5) Console.WriteLine($"At {boundary+Array.IndexOf(test,t)} switch {route.Switch} duration {route.Fields} potential gain {route.Saving}");
                }
                if(learned.Suggest(prefix!,t.State[..t.Next.Length]) is {} suggestion)
                {
                    if(suggestion.OtherFields<=suggestion.Fields) throw new InvalidDataException("No time gain.");
                    suggestions++;
                    if(remaining>TrajectoryControl.Horizon) early++;
                }
                remaining-=t.Input.Fields;
            }
            Console.WriteLine(JsonSerializer.Serialize(new {training=learned.Runs.Count,boundary,test=test.Length,
                suggestions,early,combinations,verified=model.Runs.Count}));
            return 0;
        }
        foreach(string folder in args.Skip(3))
        {
            var steps=Read(folder);
            model.Learn(key,model.Runs.Count==0,steps);
        }
        var held=Read(args[2]);
        var file=Path.Combine(args[1],"CopperPlay.skills",origin+".trajectories.json");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        model=JsonSerializer.Deserialize<TrajectoryControl>(JsonSerializer.SerializeToUtf8Bytes(model))!;
        int matched=0,shortened=0;
        double predicted=0,idle=0;
        foreach(var step in held)
        {
            var estimates=model.Predict(step.State);
            if(TrajectoryControl.NeedsFeedback(estimates,step.Input)) shortened++;
            var match=estimates.FirstOrDefault(e=>e.Input.Fields==step.Input.Fields &&
                e.Input.X==step.Input.X && e.Input.Y==step.Input.Y && e.Input.Held.Order().SequenceEqual(step.Input.Held.Order()));
            if(match==null) continue;
            matched++;
            for(int i=0;i<step.Next.Length;i++)
            {
                double d=step.Next[i]-step.State[i];
                predicted+=Math.Pow(d-match.ExpectedChange[i],2);
                idle+=d*d;
            }
        }
        Console.WriteLine(JsonSerializer.Serialize(new {runs=model.Runs.Count,held=held.Length,matched,shortened,predicted,idle}));
        if(matched==0) return 1;
        // The held-out recording is also a reviewed failure. Include it only
        // after reporting validation, for future sessions, never for scoring.
        model.Learn(key,false,held);
        CopperScreenAtomicFile.Write(file,JsonSerializer.SerializeToUtf8Bytes(model));
        return 0;
    }
}