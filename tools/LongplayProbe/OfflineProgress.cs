#if COPPERPLAY_PROGRESS_GRAPH
using CopperScreen;

// Test the mechanics with externally identified milestone boundaries.
// Synthetic labels are confined to a disposable folder. No model or ledger.
internal static class OfflineProgress
{
    internal static int Run(string[] args)
    {
        if(args.Length<5 || args.Length%2!=1)
            throw new ArgumentException("--offline-progress ROM disk-or-dash recording fields [recording fields ...]");
        string[] options=["--profile","lightweight-a500-kickstart13","--kickstart",args[1]];
        var settings=CopperScreenStartupOptions.Parse(args[2]=="-" ? options : [..options,args[2]],AppContext.BaseDirectory);
        if(settings.Error!=null) throw new InvalidDataException(settings.Error);
        using var session=new CopperScreenLightweightSession(settings);
        var folder=Directory.CreateTempSubdirectory("offline-progress-");
        try
        {
            string? anchor=null,fastest=null;
            int best=int.MaxValue;
            string? advice=null;
            for(int i=3;i<args.Length;i+=2)
            {
                var saved=GameLongplayCheckpoint.Read(args[i]);
                int fields=int.Parse(args[i+1]);
                var opening=saved with {Journal=saved.Journal with {Steps=[],Direct=null,Knowledge=null,Requests=0,
                    EstimatedUsd=0,Reasoning=null,Goal="offline [route: fast]"}};
                using var game=session.CreateGameLongplay("",null,LongplayLimits.Default,opening);
                anchor??=game.SequenceAnchor();
                if(anchor!=game.SequenceAnchor()) throw new InvalidDataException("Different origins.");
                var steps=saved.Journal.Steps;
                int count=0,time=0;
                while(time<fields) time+=steps[count++].Action.Duration;
                if(time!=fields) throw new InvalidDataException($"No exact boundary at {fields}. Next {time}.");
                game.UseKnowledge(folder.FullName,false);
                game.StartDirect();
                game.RestoreJournal(steps[..count],default);
                var report=new ProgressReport("offline boundary",null,null,null);
                game.ObserveProgress("move",report,null,default);
                game.ObserveProgress("move",null,report,default);
                Console.WriteLine($"Verified {count} segments, {game.Fields} fields");
                if(fields<best)
                {
                    (best,fastest)=(fields,game.SequenceAnchor());
                    advice=System.Text.Json.JsonSerializer.Serialize(game.StrategyAdvice);
                }
                if(i+2<args.Length) continue;
                using var fresh=session.CreateGameLongplay("",null,LongplayLimits.Default,opening);
                fresh.UseKnowledge(folder.FullName,false);
                fresh.StartDirect();
                if(fresh.FollowProgress(default)==null || fresh.SequenceAnchor()!=fastest ||
                   fresh.StrategyAdvice==null || System.Text.Json.JsonSerializer.Serialize(fresh.StrategyAdvice)!=advice ||
                   fresh.Fields!=best || fresh.Budget.Requests!=0) throw new InvalidDataException("Replay selection mismatch.");
                Console.WriteLine($"Replayed {best} fields, zero requests.");
            }
        }
        finally {folder.Delete(true);}
        return 0;
    }
}
#endif
