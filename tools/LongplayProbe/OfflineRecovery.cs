using CopperScreen;
using CopperPlay;
using System.Text.Json;
using System.Security.Cryptography;

internal static class OfflineRecovery
{
    // Replay a prefix from a completed recording in isolation. No live ledger,
    // future inputs or saved conclusions from beyond the cut are supplied.
    internal static int Run(string[] args)
    {
        if(args.Length!=7) throw new ArgumentException("--offline-recovery checkpoint ROM disk prefix moves new-folder");
        var saved=GameLongplayCheckpoint.Read(args[1]);
        int start=int.Parse(args[4]),count=int.Parse(args[5]);
        if(start<1 || start>saved.Journal.Steps.Length || count<1 || start+count>CopperScreenGameLongplay.MaxSteps ||
            Directory.Exists(args[6])) throw new ArgumentException("Invalid range or existing output.");
        var settings=CopperScreenStartupOptions.Parse(["--profile","lightweight-a500-kickstart13",
            "--kickstart",args[2],args[3]],AppContext.BaseDirectory);
        if(settings.Error!=null) throw new InvalidDataException(settings.Error);
        var journal=saved.Journal with {Steps=saved.Journal.Steps[..start],Learning=null,Reasoning=null,Requests=0,EstimatedUsd=0};
        using var session=new CopperScreenLightweightSession(settings);
        using var game=session.CreateGameLongplay("",null,LongplayLimits.Default,saved with {Journal=journal});
        game.RestoreJournal(journal.Steps,default,true);
        var play=new CopperScreenGameLongplay.Forward(game);
        var prefix=Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
            new {_originPicture=journal.OriginPicture,game.Goal,game.Steps})));
        var directory=Path.GetDirectoryName(Path.GetFullPath(args[1]))!;
        var pattern=Path.GetFileName(args[1])+".*.skill";
        CopperScreenGameLongplay.LearningRun.Snapshot? snapshot=null;
        foreach(var file in Directory.EnumerateFiles(directory,pattern).OrderBy(f=>f,StringComparer.Ordinal))
        {
            var bytes=File.ReadAllBytes(file);
            using var doc=JsonDocument.Parse(bytes);
            if(doc.RootElement.GetProperty("Prefix").GetString()!=prefix) continue;
            if(!file.EndsWith("."+Convert.ToHexString(SHA256.HashData(bytes))+".skill",StringComparison.Ordinal))
                throw new InvalidDataException("Bad snapshot.");
            var candidate=JsonSerializer.Deserialize<CopperScreenGameLongplay.LearningRun.Snapshot>(bytes)!;
            if(candidate.Practice || candidate.Agent.Decisions!=start || candidate.Agent.LastAdvice>=start) continue;
            snapshot=candidate;
            break;
        }
        var agent=snapshot?.Agent??throw new InvalidDataException("Missing prefix snapshot.");
        CopperScreenGameLongplay.RestorePhysicalHistory(agent,game.Steps);
        if(agent.Course.Samples==0) agent.Course=game.RecordedCourse!;
        var initial=new {agent.Course.Band,agent.Course.Current,agent.Course.Displaced,agent.Course.Departures,
            Effects=agent.Course.Responses.GroupBy(x=>x.Motor).Select(g=>new {g.Key,N=g.Count(),Shift=g.Average(x=>x.Shift)}).ToArray()};
        Directory.CreateDirectory(args[6]);
        var rows=new List<object>();
        for(int i=0;i<count;i++)
        {
            var now=play.Current();
            if(i==0) File.WriteAllBytes(Path.Combine(args[6],"start.png"),now.Png);
            var menu=CopperScreenGameLongplay.LearningRun.ControlsFor(game.IsCd32).Where(m=>game.Fields+m.Fields<=CopperScreenGameLongplay.MaxFields).ToArray();
            var choice=agent.Choose(now.Features,menu);
            play.Perform(choice.Input);
            var after=play.Current();
            agent.Course.See(after.Raster!,choice.Input,agent.Memory,after.Digest);
            agent.Observe("audit/"+i,now.Features,choice,after.Features);
            rows.Add(new {game.Fields,choice.Input,after.Digest,after.Features,agent.Course.Current,agent.Course.Displaced,agent.Course.Corrections,agent.Course.Returns});
            File.WriteAllBytes(Path.Combine(args[6],$"{i+1:D3}.png"),after.Png);
        }
        var report=new {prefix,start,count,game.Budget.Requests,game.Fields,agent.Recovery.Attempts,agent.Recovery.Restorations,agent.Memory.CourseLessons,initial,rows};
        File.WriteAllBytes(Path.Combine(args[6],"report.json"),JsonSerializer.SerializeToUtf8Bytes(report));
        Console.WriteLine($"{start}+{count}: {game.Fields} fields, {game.Budget.Requests} requests");
        return 0;
    }
}