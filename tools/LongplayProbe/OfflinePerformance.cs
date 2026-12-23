using CopperScreen;

internal static class OfflinePerformance
{
    internal static int Run(string[] args)
    {
        if(args.Length!=7) throw new ArgumentException("--offline-verified-performance recording ROM disk memory-folder independently-verified-final-digest evidence");
        var saved=GameLongplayCheckpoint.Read(args[1]);
        var journal=saved.Journal;
        if(journal.Knowledge is not {Practice:false} || journal.Steps.Last().Picture!=args[5] ||
            journal.Reasoning?.Outstanding!=null || journal.Direct is not {Length:0})
            throw new InvalidDataException("Expected a verified performance recording.");
        var settings=CopperScreenStartupOptions.Parse(["--profile","lightweight-a500-kickstart13",
            "--kickstart",args[2],args[3]],AppContext.BaseDirectory);
        if(settings.Error!=null) throw new InvalidDataException(settings.Error);
        using var session=new CopperScreenLightweightSession(settings);
        using var original=session.CreateGameLongplay("",null,LongplayLimits.Default,saved);
        original.RestoreJournal(journal.Steps,default);
        original.UseKnowledge(args[4],false);
        original.RememberPerformance(args[6]);
        Console.WriteLine($"Verified replay of {original.Steps.Count} segments.");
        var opening=saved with {Journal=journal with {Steps=[],Direct=null,Knowledge=null,Requests=0,EstimatedUsd=0,Reasoning=null}};
        using var fresh=session.CreateGameLongplay("",null,LongplayLimits.Default,opening);
        fresh.UseKnowledge(args[4],false);
        fresh.StartDirect();
        var result=fresh.FollowPerformance(true,default);
        if(result==null || fresh.Budget.Requests!=0 || !fresh.Steps.SequenceEqual(original.Steps) ||
            !fresh.Preview().SequenceEqual(original.Preview())) throw new InvalidDataException("Recall mismatch.");
        Console.WriteLine($"{result} {fresh.Fields} fields, zero requests.");
        return 0;
    }
}