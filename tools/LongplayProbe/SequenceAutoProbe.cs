#if COPPERPLAY_SEQUENCE_REVIEW
using CopperPlay;
using CopperScreen;
using System.Text.Json;

internal static class SequenceAutoProbe
{
    internal static async Task<int> Run(string[] args)
    {
        if(args.Length!=10 || Directory.Exists(args[5]))
            throw new ArgumentException("--sequence-auto opening recording ROM disk fresh-directory objective safety profile review-USD (0 for offline)");
        var amount=decimal.Parse(args[9],System.Globalization.CultureInfo.InvariantCulture);
        if(amount<0 || amount>3.50m) throw new ArgumentOutOfRangeException(nameof(amount));
        var goal=new SequenceGoal(args[6],args[7]);
        if(!goal.Valid()) throw new ArgumentException("Supply an objective and safety criterion.");
        var opening=GameLongplayCheckpoint.Read(args[1]);
        var recording=GameLongplayCheckpoint.Read(args[2]);
        if(!opening.Origin.SequenceEqual(recording.Origin) || opening.Journal.Steps.Length!=0 ||
           recording.Journal.MemoryScope!=opening.Journal.MemoryScope)
            throw new InvalidDataException("Opening or game scope mismatch.");
        var settings=CopperScreenStartupOptions.Parse(["--profile",args[8],"--kickstart",args[3],args[4]],AppContext.BaseDirectory);
        if(settings.Error!=null) throw new InvalidDataException(settings.Error);
        var root=Directory.CreateDirectory(args[5]).FullName;
        using var session=new CopperScreenLightweightSession(settings);
        using var game=session.CreateGameLongplay("",null,LongplayLimits.Default,opening);
        game.UseKnowledge(root,true);
        game.StartDirect();
        var budget=new LongplayBudget();
        using var client=amount>0 ? CopperScreenAiStartup.CreateClient() : null;
        if(client!=null)
        {
            budget.AttachLedger(Path.Combine(root,"ledger"));
            budget.StartNavigationBudget(amount,CopperScreenAiStartup.LongplayModel);
            budget.Changed=()=>CopperScreenAtomicFile.Write(Path.Combine(root,"budget.json"),
                JsonSerializer.SerializeToUtf8Bytes(new {budget.Requests,budget.EstimatedUsd,budget.State}),true);
        }
        int reviews=0;
        async Task<SequenceVisualGrade[]> Review(SequenceReviewRequest request,CancellationToken cancel)
        {
            reviews++;
            if(client==null)
            {
                // Unequal pixels alone cannot certify objective progress or safety.
                return request.Views.Select(v=>new SequenceVisualGrade(v.Id,null,SequenceSafety.Unknown,
                    "No offline objective evidence.")).ToArray();
            }
            if(!budget.CanRequest) throw new InvalidOperationException("Review budget paused.");
            var key=new CopperScreenAiKeyVault("CopperScreen/OpenAI/ApiKey").Read()
                ??throw new InvalidOperationException("Missing user key.");
            return await new CopperScreenAiStartup(client).ReviewSequenceAsync(key,budget,request,cancel);
        }

        int trials=0,ties=0,conclusive=0,promoted=0;
        SequenceSpec? candidate=null;
        foreach(var step in recording.Journal.Steps)
        {
            var a=step.Action;
            if(step.Swap!=null || !a.ValidHeld(game.IsCd32)) throw new InvalidDataException("Expected a direct journal.");
            game.QueueDirect([new(a.Held(),a.Frames,a.X,a.Y)]);
            game.ExecuteDirect(default);
            if(game.Steps[^1]!=step) throw new InvalidDataException("Recorded input failed exact replay.");
            if(trials>=SequenceMemory.Required || client!=null && !budget.CanRequest) continue;
            var before=game.SequenceAnchor();
            var fields=game.Fields;
            var result=await game.DiscoverAndReviewAsync(goal,candidate,Review,default);
            if(game.SequenceAnchor()!=before || fields!=game.Fields || game.Direct is not {Length:0})
                throw new InvalidDataException("Experiment changed the recording.");
            if(result==null) continue;
            trials++;
            var decision=result.Value.Result;
            if(decision.Conclusive) conclusive++;
            if(decision.Assessment?.Promoted==true) promoted++;
            if(!decision.Conclusive && decision.Assessment!=null) ties++;
            candidate=decision.Conclusive ? result.Value.Spec : null;
        }
        if(trials==0 || game.Budget.Requests!=0 || amount==0 && (budget.Requests!=0 || promoted!=0))
            throw new InvalidDataException("Missing trials, unexpected request or unsupported promotion.");
        var report=new {Inputs=game.Steps.Count,Trials=trials,Ties=ties,Reviews=reviews,Conclusive=conclusive,
            Promoted=promoted,LiveUnchanged=true,budget.Requests,budget.EstimatedUsd};
        File.WriteAllText(Path.Combine(root,"results.json"),JsonSerializer.Serialize(report));
        Console.WriteLine(JsonSerializer.Serialize(report));
        return 0;
    }
}
#endif
