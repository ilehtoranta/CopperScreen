using CopperScreen;
using CopperPlay;
using System.Text.Json;

internal sealed class OfflineLearning : IStrategyCoach
{
    internal int Calls;
    public Task<StrategyReply> Ask(string goal,string reason,byte[][] pictures,object evidence,CancellationToken cancel)
    {
        Calls++;
        return Task.FromResult(new StrategyReply("Explore","Look for repeated changes","Reconsider inconsistent evidence",-1,false));
    }
    public Task<EpisodeReview> Review(string goal,byte[][] pictures,CancellationToken cancel)=>
        throw new InvalidOperationException("The offline coach cannot certify completion.");

    private sealed class Recorded(bool deny) : HttpMessageHandler
    {
        internal int Sent;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken cancel)
        {
            if(deny || ++Sent!=1) throw new InvalidOperationException("Unexpected dispatch on restore.");
            var text=JsonSerializer.Serialize(new {aim="Explore",prediction="Changes recur",
                reconsider="Unchanged display",example=-1,finish=false});
            return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content=new StringContent(JsonSerializer.Serialize(new {id="offline",status="completed",
                    output=new[]{new {type="message",content=new[]{new {type="output_text",text}}}},
                    usage=new {input_tokens=20,output_tokens=15}}))
            });
        }
    }

    private static async Task CheckPause(CopperScreenLightweightSession session,GameLongplayCheckpoint origin,
        string folder,bool practice,bool restore)
    {
        string path=Path.Combine(folder,practice ? "paused-training.game-longplay" : "paused-play.game-longplay");
        var saved=restore ? GameLongplayCheckpoint.Read(path) :
            origin with {Journal=origin.Journal with {Goal="",MaxRequests=2,BudgetUsd=3m}};
        using var game=session.CreateGameLongplay("",null,LongplayLimits.Default,saved);
        game.RestoreJournal(saved.Journal.Steps,default);
        game.Budget.AttachLedger(Path.Combine(folder,"offline-ledger"));
        using var handler=new Recorded(restore);
        using var http=new HttpClient(handler);
        var api=new CopperScreenAiStartup(http);
        var coach=api.Coach("sk-test-longplay-only",game.Budget);
        var run=new CopperScreenGameLongplay.LearningRun(game,path,practice);
        int fields=game.Fields;
        if(await run.Run(coach,2,default)!="budget paused" || game.Fields!=fields ||
            run.State.Agent.Memory.Updates!=0 || run.State.SimulationFields!=0 || game.Budget.State?.Pending==null)
            throw new InvalidDataException("Budget stop failed.");
        if(!restore) return;
        game.Budget.Authorize(LongplayLimits.Default,LongplayLimits.Default.BudgetUsd);
        await run.Run(coach,3,default);
        var baseline=GameLongplayCheckpoint.Read(Path.Combine(folder,practice ? "practice.game-longplay" : "performance.game-longplay"));
        if(!game.Steps.SequenceEqual(baseline.Journal.Steps) || game.Budget.Requests!=0 ||
            game.Budget.State.PreviousRequests!=1 || game.Budget.State.Pending!=null)
            throw new InvalidDataException("Forward continuation differs from uninterrupted execution.");
        Console.WriteLine($"Renewed {practice} with matching inputs and pictures. Zero repeat dispatches.");
    }

    internal static async Task<int> Run(string[] args)
    {
        if(args.Length!=5) throw new ArgumentException("--offline-learning <checkpoint> <new directory> <ROM> <disk>");
        var saved=GameLongplayCheckpoint.Read(args[1]);
        var settings=CopperScreenStartupOptions.Parse(["--profile","lightweight-a500-kickstart13",
            "--kickstart",args[3],args[4]],AppContext.BaseDirectory);
        if(settings.Error!=null) throw new InvalidDataException(settings.Error);
        bool restore=args[0]=="--offline-learning-restore";
        if(args[0]=="--offline-learning" || restore)
        {
            // The mock transport tests one fresh reply and its exact restoration.
            // Keep the source journal untouched and resume only our own mock ledger.
            if(saved.Journal.Learning!=null || saved.Journal.Reasoning!=null)
                throw new InvalidDataException("Choose a pre-navigation checkpoint for the simulated pause test.");
            saved=saved with {Journal=saved.Journal with {Requests=0,EstimatedUsd=0,Usage=null}};
        }
        if(!restore && Directory.Exists(args[2])) throw new IOException("Use a new report directory.");
        Directory.CreateDirectory(args[2]);
        using var session=new CopperScreenLightweightSession(settings);
        if(args[0]=="--offline-direct") return await OfflineDirect.Run(session,saved,args[2]);
        if(args[0]=="--offline-promotion")
        {
            foreach(bool training in new[]{true,false})
            {
                using var game=session.CreateGameLongplay("",null,LongplayLimits.Default,saved);
                game.RestoreJournal(saved.Journal.Steps,default);
                var run=new CopperScreenGameLongplay.LearningRun(game,Path.Combine(args[2],training?"learn.game-longplay":"play.game-longplay"),training);
                int initial=run.State.Agent.Memory.Controls.Validated.Count;
                var reason=await run.Run(new OfflineLearning(),training?50:10,default);
                foreach(var e in run.State.Events.Where(e=>e.StartsWith("control ") || e.StartsWith("dynamics "))) Console.WriteLine(e);
                Console.WriteLine($"practice={training} initial={initial} verified={run.State.Agent.Memory.Controls.Validated.Count} decisions={run.State.Agent.Decisions} simulated={run.State.SimulationFields} requests={game.Budget.Requests} {reason}");
                if(game.Budget.Requests!=0 || (!training && run.State.SimulationFields!=0) ||
                   game.Steps.Skip(saved.Journal.Steps.Length).Any(s=>!s.Action.Supported(game.IsCd32)))
                    throw new InvalidDataException("Unexpected dispatch, simulation or control.");
            }
            return 0;
        }
        var results=new List<object>();
        foreach(bool practice in new[]{false,true})
        {
            await CheckPause(session,saved,args[2],practice,restore);
            if(restore) continue;
            string path=Path.Combine(args[2],practice ? "practice.game-longplay" : "performance.game-longplay");
            var coach=new OfflineLearning();
            CopperScreenGameLongplay Open(GameLongplayCheckpoint snapshot)
            {
                var game=session.CreateGameLongplay("",null,LongplayLimits.Default,snapshot);
                game.RestoreJournal(snapshot.Journal.Steps,default);
                return game;
            }
            using var first=Open(saved);
            var baseline=new CopperScreenGameLongplay.LearningRun(first,path,practice);
            await baseline.Run(coach,2,default);
            var midway=GameLongplayCheckpoint.Read(path);
            await baseline.Run(coach,1,default);
            using var second=Open(midway);
            var resumed=new CopperScreenGameLongplay.LearningRun(second,path,practice);
            await resumed.Run(coach,1,default);
            if(!second.Steps.SequenceEqual(first.Steps) || first.Budget.Requests!=0 || second.Budget.Requests!=0 ||
                !second.Preview().SequenceEqual(first.Preview()) || first.Learning!=second.Learning ||
                (resumed.State.SimulationFields>0)!=practice) throw new InvalidDataException("Learning restart mismatch");
            using var replay=Open(GameLongplayCheckpoint.Read(path));
            if(!replay.Preview().SequenceEqual(first.Preview())) throw new InvalidDataException("Replay mismatch.");
            results.Add(new {practice,second.Fields,second.Steps,resumed.State.SimulationFields,
                resumed.State.Agent.Memory.Updates,coach.Calls,second.Budget.Requests});
        }
        if(restore) return 0;
        var report=JsonSerializer.Serialize(results);
        File.WriteAllText(Path.Combine(args[2],"report.json"),report);
        Console.WriteLine(report);
        return 0;
    }
}