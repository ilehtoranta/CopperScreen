#if COPPERPLAY_ROUTE_TIMING
using CopperPlay;
using CopperScreen;
using System.Text.Json;

internal static class OfflineRouteTiming
{
    internal static int Run(string[] args)
    {
        if(args.Length is not (6 or 7))
            throw new ArgumentException("--offline-route-timing opening recording ROM disk fresh-report.json [edits.json]");
        if(File.Exists(args[5])) throw new IOException("Report exists.");
        var opening=GameLongplayCheckpoint.Read(args[1]);
        var recording=GameLongplayCheckpoint.Read(args[2]);
        var journal=recording.Journal;
        int boundary=journal.Knowledge?.Section?.Boundary ?? journal.Knowledge?.TrajectoryStart ?? 0;
        if(opening.Journal.Steps.Length!=0 || !opening.Origin.SequenceEqual(recording.Origin) ||
           boundary<=0 || boundary>=journal.Steps.Length)
            throw new InvalidDataException("A matching opening and recorded section are required.");
        TimingEdit[] edits=[];
        if(args.Length==7)
        {
            if(new FileInfo(args[6]).Length>GameLongplayCheckpoint.MaxDirectBytes)
                throw new InvalidDataException("Oversized timing proposals.");
            edits=JsonSerializer.Deserialize<TimingEdit[]>(File.ReadAllBytes(args[6])) ??
                throw new InvalidDataException("Expected timing proposals.");
        }
        var settings=CopperScreenStartupOptions.Parse(["--profile","lightweight-a500-kickstart13",
            "--kickstart",args[3],args[4]],AppContext.BaseDirectory);
        if(settings.Error!=null) throw new InvalidDataException(settings.Error);
        using var session=new CopperScreenLightweightSession(settings);
        using var game=session.CreateGameLongplay("",null,LongplayLimits.Default,opening);
        var before=game.Preview();
        int calls=game.Budget.Requests;
        var review=game.ReviewRecording(recording,boundary,edits,default);
        if(game.Budget.Requests!=calls || game.Steps.Count!=0 || !before.SequenceEqual(game.Preview()))
            throw new InvalidDataException("Private review changed the opening.");
        var summary=new {boundary,fields=journal.Steps.Skip(boundary).Sum(s=>s.Action.Frames),
            trials=review?.Trials.Length,confirmed=review?.Confirmed??false,
            baseline=review?.Baseline.Outcome?.Progress,selected=review?.Selected.Outcome?.Progress,
            steps=review?.Selected.Steps.Select(i=>i+boundary),requests=game.Budget.Requests-calls};
        using var file=new FileStream(args[5],FileMode.CreateNew,FileAccess.Write);
        JsonSerializer.Serialize(file,new {summary,review},new JsonSerializerOptions{WriteIndented=true});
        Console.WriteLine(JsonSerializer.Serialize(summary));
        return 0;
    }
}
#endif
