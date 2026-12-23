using CopperScreen;
using CopperPlay;
using System.Text.Json;
using SkiaSharp;

internal static class OfflineDrift
{
    internal static int Run(string[] args)
    {
        if(args.Length!=7 || Directory.Exists(args[4])) throw new ArgumentException("--offline-drift opening ROM disk new-directory policy recording");
        var opening=GameLongplayCheckpoint.Read(args[1]);
        var recording=GameLongplayCheckpoint.Read(args[6]);
        if(!opening.Origin.SequenceEqual(recording.Origin)) throw new InvalidDataException("Wrong opening.");
        var policy=JsonSerializer.Deserialize<DemonstrationPolicy>(File.ReadAllBytes(args[5]))!;
        var settings=CopperScreenStartupOptions.Parse(["--profile","lightweight-a500-kickstart13",
            "--kickstart",args[2],args[3]],AppContext.BaseDirectory);
        if(settings.Error!=null) throw new InvalidDataException(settings.Error);
        using var session=new CopperScreenLightweightSession(settings);
        using var game=session.CreateGameLongplay("",null,LongplayLimits.Default,opening);
        game.StartDirect();
        Directory.CreateDirectory(args[4]);
        using var log=new StreamWriter(Path.Combine(args[4],"trace.jsonl"));
        foreach(var step in recording.Journal.Steps)
        {
            var a=step.Action;
            game.QueueDirect([new(a.Held(),a.Frames,a.X,a.Y)]);
            game.ExecuteDirect(default);
            if(game.Steps[^1]!=step) throw new InvalidDataException("Wrong replay.");
            int i=game.Steps.Count-1;
            if(i<policy.Start) continue;
            var png=game.Preview();
            using var image=SKBitmap.Decode(png);
            var view=game.CurrentTeacherView();
            var numbers=LongplayNumbers.Read(image.Pixels.Select(c=>unchecked((int)(uint)c)).ToArray(),image.Width,image.Height);
            log.WriteLine(JsonSerializer.Serialize(new {i,game.Fields,view,numbers}));
            File.WriteAllBytes(Path.Combine(args[4],i+".png"),png);
        }
        Console.WriteLine($"Verified {game.Steps.Count} inputs, {game.Fields} fields, {game.Budget.Requests} calls.");
        return 0;
    }
}
