using CopperPlay;
using CopperScreen;
using System.Text.Json;

internal static class OfflineEncounters
{
#if COPPERPLAY_ENCOUNTERS
    internal static int Audit(string[] args)
    {
        bool retrack=args.Length==4 && args[3]=="--retrack";
        if(args.Length!=3 && !retrack)
            throw new ArgumentException("--offline-attribution attribution-folder fresh-report.json [--retrack]");
        var rows=Directory.EnumerateFiles(args[1],"*.json").OrderBy(path=>int.Parse(Path.GetFileNameWithoutExtension(path)))
            .Select(path=>
            {
                using var doc=JsonDocument.Parse(File.ReadAllBytes(path));
                var place=doc.RootElement.GetProperty("place").Deserialize<PlaceEffect>()!;
                var trial=doc.RootElement.GetProperty("trial").Deserialize<AttributionTrial>()!;
#if COPPERPLAY_CROSS_HORIZON
                // Preserve the original practice decision even when reassociating tracks.
                var practice=doc.RootElement.TryGetProperty("switchPractice",out var saved)
                    ? saved.Deserialize<TransitionPractice>() : null;
                var selected=doc.RootElement.TryGetProperty("verifiedSwitch",out var plan)
                    ? plan.Deserialize<InputSegment[]>() : null;
#endif
                var reference=place with {Cause=null};
                var baseline=ObjectAttribution.Assess(trial,reference);
                if(retrack)
                {
#if COPPERPLAY_ADAPTIVE_ENCOUNTERS
                    var root=doc.RootElement;
                    var capture=new DetectionReplay(root.GetProperty("View").Deserialize<VisualMemory>()!,
                        root.GetProperty("Interval").GetInt32(),root.GetProperty("detections").Deserialize<ObjectTrack[][][]>()!);
                    trial=capture.Reobserve(trial);
#else
                    throw new NotSupportedException("Retracking requires adaptive encounters.");
#endif
                }
                var decision=retrack ? ObjectAttribution.Assess(trial,reference) : baseline;
                return new
                {
                    Step=int.Parse(Path.GetFileNameWithoutExtension(path)),place.Source,place.MeanGain,
#if COPPERPLAY_CROSS_HORIZON
                    SwitchPractice=practice,VerifiedSwitch=selected,
#endif
                    InputFields=place.First.Fields,FullExposure=trial.ShortComparison!=null,
                    PreviousCause=place.Cause,PreviousPrimary=retrack ? baseline.PrimaryEvidence : null,Decision=decision
                };
            }).ToArray();
        if(rows.Length==0) throw new InvalidDataException("No trial files.");
        var summary=new
        {
            Retracked=retrack,
            PreviousLostPairs=rows.Sum(r=>r.PreviousPrimary?.LostTrack??0),
            EligiblePairs=rows.Sum(r=>r.Decision.PrimaryEvidence?.EligiblePairs??0),
            LostPairs=rows.Sum(r=>r.Decision.PrimaryEvidence?.LostTrack??0),
            Trials=rows.Length,FullExposure=rows.Count(r=>r.FullExposure),
#if COPPERPLAY_CROSS_HORIZON
            SwitchStudies=rows.Count(r=>r.SwitchPractice!=null),
            FreshSwitchTrials=rows.Sum(r=>r.SwitchPractice?.FreshCount??0),
            ExtendedSwitchTrials=rows.Sum(r=>r.SwitchPractice?.ExtendedCount??0),
            ExtendedWindows=rows.Count(r=>r.SwitchPractice?.Window is {FromExtendedPractice:true}),
            VerifiedSwitches=rows.Count(r=>r.VerifiedSwitch!=null),
#endif
            LateTracks=rows.Sum(r=>r.Decision.LateTracks),
            PrimaryCandidates=rows.Count(r=>r.Decision.Original.Length==1),
            RepeatCandidates=rows.Count(r=>r.Decision.Reordered.Length==1),
            Attributed=rows.Count(r=>r.Decision.Cause!=null),
#if COPPERPLAY_ADAPTIVE_ENCOUNTERS
            Timing=rows.GroupBy(r=>r.Decision.Exposure?.Outcome.ToString()??"Unavailable")
                .ToDictionary(g=>g.Key,g=>g.Count()),
#endif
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
        if(args.Length is not (7 or 9) || Directory.Exists(args[6]))
            throw new ArgumentException("--offline-encounters opening recording ROM disk boundary fresh-folder [prior-attribution-folder audit.json]");
        var opening=GameLongplayCheckpoint.Read(args[1]);
        var recording=GameLongplayCheckpoint.Read(args[2]);
        int start=int.Parse(args[5]);
        var steps=recording.Journal.Steps;
        if(!opening.Origin.SequenceEqual(recording.Origin) || opening.Journal.Steps.Length!=0 ||
            start<0 || start>=steps.Length) throw new InvalidDataException("Mismatched route.");
        var requested=new Dictionary<int,(InputSegment First,InputSegment Second)>();
        if(args.Length==9)
        {
#if COPPERPLAY_ENCOUNTERS
            using var audit=JsonDocument.Parse(File.ReadAllBytes(args[8]));
            foreach(var row in audit.RootElement.GetProperty("rows").EnumerateArray())
            {
                if(row.GetProperty("Decision").GetProperty("Cause").ValueKind!=JsonValueKind.Null) continue;
                int index=row.GetProperty("Step").GetInt32();
                using var data=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(args[7],$"{index}.json")));
                var place=data.RootElement.GetProperty("place").Deserialize<PlaceEffect>()!;
                if(index<Math.Max(1,start) || index>=steps.Length || !EncounterMemory.Valid(place) ||
                   place.Source!=steps[index-1].Picture || place.Source!=row.GetProperty("Source").GetString() ||
                   place.MeanGain!=row.GetProperty("MeanGain").GetDouble())
                    throw new InvalidDataException($"Mismatched evidence at {index}.");
                requested.Add(index,(place.First,place.Second));
            }
            if(requested.Count==0) throw new InvalidDataException("No unresolved trials.");
#else
            throw new NotSupportedException("Retests require encounter support.");
#endif
        }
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
            if(game.Steps.Count>=start && (args.Length==7 || requested.ContainsKey(game.Steps.Count)))
            {
                var before=game.Preview();
                int fields=game.Fields;
                int index=game.Steps.Count;
                bool retest=requested.TryGetValue(index,out var prior);
                if(retest && (input.Fields!=prior.First.Fields || input.X!=prior.First.X || input.Y!=prior.First.Y ||
                    !input.Held.Order().SequenceEqual(prior.First.Held.Order())))
                    throw new InvalidDataException($"Mismatched input at {index}.");
                string file=Path.Combine(evidence,$"{index}.json");
                var choice=game.EncounterControl(input,default,()=>trials++,data=>
                    File.WriteAllBytes(file,JsonSerializer.SerializeToUtf8Bytes(data)),retest ? prior.Second : null);
                if(retest && !File.Exists(file))
                    throw new InvalidDataException($"Recorded effect did not reproduce at {index}.");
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
