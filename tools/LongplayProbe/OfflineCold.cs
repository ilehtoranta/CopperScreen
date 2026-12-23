#if COPPERPLAY_COLD
using CopperScreen;
using System.Text.Json;

internal static class OfflineCold
{
    internal static int Run(string[] args)
    {
        if(args.Length!=6 || !int.TryParse(args[5],out int attempts) || attempts is <1 or >511)
            throw new ArgumentException("--offline-cold checkpoint new-report ROM disk attempts");
        var saved=GameLongplayCheckpoint.Read(args[1]);
        var settings=CopperScreenStartupOptions.Parse(["--profile","lightweight-a500-kickstart13",
            "--kickstart",args[3],args[4]],AppContext.BaseDirectory);
        if(settings.Error!=null) throw new InvalidDataException(settings.Error);
        using var session=new CopperScreenLightweightSession(settings);
        var j=saved.Journal;
        using var game=session.CreateGameLongplay("",null,LongplayLimits.Default,saved with
        {
            Journal=j with { Note="",Context=null,Controls=null,TrialMemory=null,Milestones=null,
                Knowledge=null,Requests=0,EstimatedUsd=0 }
        });
        game.RestoreJournal(j.Steps,default);
        var before=game.Preview();
        var episode=new CopperScreenGameLongplay.Episode(game,null,default);
        var plan=episode.ExploreCold(CopperScreenGameLongplay.Episode.DefaultLimits with { Nodes=attempts+1 });
        var tree=episode.Search;
        var archive=plan.Archive().ToArray();
        int last=tree.Positions.Count-1;
        if(last==0) throw new InvalidDataException("No trials.");
        var checks=archive.Select(f=>f.Example).Append(last).Append(plan.Best).Distinct()
            .Select(id=>new {id, replay=episode.CheckCold(plan,id)}).ToArray();
        if(checks.Any(x=>!x.replay.Exact) || !before.SequenceEqual(game.Preview()) || game.Budget.Requests!=0)
            throw new InvalidDataException("Cold verification failed.");
        using var report=new FileStream(args[2],FileMode.CreateNew);
        JsonSerializer.Serialize(report,new {plan.Best,plan.Evidence,episode.Outcomes,archive,checks,tree.Fields,
            tree.Transitions,route=plan.Route(plan.Best),branches=tree.Positions.Select(p=>
                new {p.Parent,p.Action,p.Reason,p.Result.Pictures,p.Effects,p.Time})});
        Console.WriteLine($"Trials {last}, branches revisited {tree.Positions.Skip(1).GroupBy(p=>p.Parent).Count(g=>g.Count()>1)}, failure groups {archive.Length}, verified routes {checks.Length}, API calls 0.");
        return 0;
    }
}
#endif
