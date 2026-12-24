using CopperPlay;
using CopperScreen;
using System.Text.Json;

internal static class OfflineEncounters
{
#if COPPERPLAY_ENCOUNTERS
    internal static int Audit(string[] args)
    {
        if(args.Length!=3) throw new ArgumentException("--offline-attribution attribution-folder fresh-report.json");
        var rows=Directory.EnumerateFiles(args[1],"*.json").OrderBy(path=>int.Parse(Path.GetFileNameWithoutExtension(path)))
            .Select(path=>
            {
                using var doc=JsonDocument.Parse(File.ReadAllBytes(path));
                var place=doc.RootElement.GetProperty("place").Deserialize<PlaceEffect>()!;
                var trial=doc.RootElement.GetProperty("trial").Deserialize<AttributionTrial>()!;
                var decision=ObjectAttribution.Assess(trial,place with {Cause=null});
                return new
                {
                    Step=int.Parse(Path.GetFileNameWithoutExtension(path)),place.Source,place.MeanGain,
                    InputFields=place.First.Fields,FullExposure=trial.ShortComparison!=null,
                    PreviousCause=place.Cause,Decision=decision
                };
            }).ToArray();
        if(rows.Length==0) throw new InvalidDataException("No trial files.");
        var summary=new
        {
            Trials=rows.Length,FullExposure=rows.Count(r=>r.FullExposure),
            LateTracks=rows.Sum(r=>r.Decision.LateTracks),
            PrimaryCandidates=rows.Count(r=>r.Decision.Original.Length==1),
            RepeatCandidates=rows.Count(r=>r.Decision.Reordered.Length==1),
            Attributed=rows.Count(r=>r.Decision.Cause!=null),
            Reasons=rows.GroupBy(r=>r.Decision.Reason).ToDictionary(g=>g.Key,g=>g.Count())
        };
        using var output=new FileStream(args[2],FileMode.CreateNew,FileAccess.Write);
        JsonSerializer.Serialize(output,new {summary,rows},new JsonSerializerOptions{WriteIndented=true});
        Console.WriteLine(JsonSerializer.Serialize(summary));
        return 0;
    }
#endif

    internal static int Run(string[] args)
    {
        if(args.Length!=7 || Directory.Exists(args[6]))
            throw new ArgumentException("--offline-encounters opening recording ROM disk boundary fresh-folder");
        var opening=GameLongplayCheckpoint.Read(args[1]);
        var recording=GameLongplayCheckpoint.Read(args[2]);
        int start=int.Parse(args[5]);
        var steps=recording.Journal.Steps;
        if(!opening.Origin.SequenceEqual(recording.Origin) || opening.Journal.Steps.Length!=0 ||
            start<0 || start>=steps.Length) throw new InvalidDataException("Mismatched route.");
        var settings=CopperScreenStartupOptions.Parse(["--profile","lightweight-a500-kickstart13",
            "--kickstart",args[3],args[4]],AppContext.BaseDirectory);
        if(settings.Error!=null) throw new InvalidDataException(settings.Error);
        using var session=new CopperScreenLightweightSession(settings);
        using var game=session.CreateGameLongplay("",null,LongplayLimits.Default,opening);
        game.UseKnowledge(args[6],true);
        game.StartDirect();
        int choices=0,trials=0,changes=0;
        var evidence=Directory.CreateDirectory(Path.Combine(args[6],"attribution")).FullName;
        foreach(var step in steps)
        {
            var a=step.Action;
            InputSegment input=new(a.Held(),a.Frames,a.X,a.Y);
            if(game.Steps.Count==start) game.ResetTransitions();
            if(game.Steps.Count>=start)
            {
                var before=game.Preview();
                int fields=game.Fields;
                var choice=game.EncounterControl(input,default,()=>trials++,data=>
                    File.WriteAllBytes(Path.Combine(evidence,$"{game.Steps.Count}.json"),JsonSerializer.SerializeToUtf8Bytes(data)));
                if(choice!=null) { choices++; if(!input.Held.Order().SequenceEqual(choice.Held.Order())) changes++; }
                if(game.Fields!=fields || !game.Preview().SequenceEqual(before) || game.Direct!.Length!=0)
                    throw new InvalidDataException("Counterfactual branch leaked into recording.");
            }
            game.QueueDirect([input]);
            game.ExecuteDirect(default);
            if(game.Steps[^1]!=step || game.Budget.Requests!=0) throw new InvalidDataException("Replay mismatch.");
        }
        var dir=Path.Combine(args[6],"CopperPlay.skills");
        int effects=0,places=0,attributed=0;
        if(Directory.Exists(dir))
            foreach(var file in Directory.GetFiles(dir,"*.trajectories.json"))
            {
                using var data=JsonDocument.Parse(File.ReadAllBytes(file));
                var lessons=data.RootElement.GetProperty("Encounters").GetProperty("Places");
                places+=lessons.GetArrayLength();
                attributed+=lessons.EnumerateArray().Count(p=>p.GetProperty("Cause").ValueKind==JsonValueKind.Object);
                effects+=data.RootElement.GetProperty("Encounters").GetProperty("Effects").GetArrayLength();
            }
        Console.WriteLine($"Replayed {steps.Length} exact inputs, {trials} comparisons, {effects} proximity matches, {places} place effects, {attributed} attributed, {choices} choices, {changes} proposed changes, zero requests.");
        return 0;
    }
}
