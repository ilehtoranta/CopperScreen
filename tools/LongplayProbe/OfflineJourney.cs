using CopperScreen;
using CopperPlay;

internal static class OfflineJourney
{
    internal static int Run(string[] args)
    {
        if(args.Length<7) throw new ArgumentException("--offline-journey opening ROM disk new-directory skill-folder recording1 recording2");
        bool repeat=args[0]=="--offline-journey-repeat";
        if((!repeat && args.Length<8) || Directory.Exists(args[4])) throw new InvalidDataException("Expected source recordings and a new directory.");
        var opening=GameLongplayCheckpoint.Read(args[1]);
        var settings=CopperScreenStartupOptions.Parse(["--profile","lightweight-a500-kickstart13",
            "--kickstart",args[2],args[3]],AppContext.BaseDirectory);
        if(settings.Error!=null) throw new InvalidDataException(settings.Error);
        var recordings=args.Skip(6).Select(GameLongplayCheckpoint.Read).ToArray();
        var first=recordings[0].Journal;
        var section=first.Knowledge?.Section??throw new InvalidDataException("No verified boundary.");
        var folder=Directory.CreateDirectory(Path.Combine(args[4],"CopperPlay.skills")).FullName;
        foreach(var f in Directory.GetFiles(args[5],repeat ? "*.json" : "*.performance.json"))
            File.Copy(f,Path.Combine(folder,Path.GetFileName(f)));
        using var session=new CopperScreenLightweightSession(settings);
        CopperScreenGameLongplay Open(bool practice)
        {
            var game=session.CreateGameLongplay("",null,LongplayLimits.Default,
                opening with {Journal=opening.Journal with {Goal=section.Prerequisite}});
            game.UseKnowledge(args[4],practice);
            game.StartSection(first.Goal,default);
            return game;
        }
        foreach(var source in repeat ? Array.Empty<GameLongplayCheckpoint>() : recordings)
        {
            var j=source.Journal;
            using var game=Open(true);
            if(!source.Origin.SequenceEqual(opening.Origin) || j.Goal!=first.Goal ||
               j.Knowledge?.Section?.Prerequisite!=section.Prerequisite || j.Knowledge.Section.Boundary!=game.Steps.Count ||
               !j.Steps.Take(game.Steps.Count).SequenceEqual(game.Steps))
                throw new InvalidDataException("Mismatched recording.");
            foreach(var step in j.Steps.Skip(game.Steps.Count))
            {
                var a=step.Action;
                game.QueueDirect([new(a.Held(),a.Frames,a.X,a.Y)]);
                game.ExecuteDirect(default);
                if(game.Steps[^1]!=step) throw new InvalidDataException("Recording mismatch.");
            }
            game.LearnOutcome(false);
            Console.WriteLine($"Replayed {game.Steps.Count} segments through {game.Fields} fields, {game.Budget.Requests} calls.");
        }
        var prior=Directory.GetFiles(folder,"*.stretch.json").Select(f=>
            System.Text.Json.JsonSerializer.Deserialize<CopperScreenGameLongplay.Stretch>(File.ReadAllBytes(f))!).ToArray();
        using var practice=Open(true);
        if(!practice.FollowJourney(default) || practice.LastStretch is not {} best || practice.JourneyTrials<2 ||
           practice.Budget.Requests!=0 || practice.Knowledge!.Reviewing ||
           !practice.Steps.Skip(section.Boundary).Select(s=>s.Picture).SequenceEqual(best.Steps.Select(s=>s.Outcome)))
            throw new InvalidDataException("Missing local practice.");
        if(repeat && !prior.Any(p=>p.Scope==best.Scope && p.Boundary==best.Boundary &&
            best.Round!=p.Round && best.Steps.Sum(x=>x.Input.Fields)<=p.Steps.Sum(x=>x.Input.Fields)))
            throw new InvalidDataException("Local practice did not preserve the previous best.");
        Console.WriteLine($"Round {best.Round}.");
        Console.WriteLine($"Leader {best.Source}, {best.Support} matches, lead >= {best.Lead} fields. "+
            $"{practice.JourneyTrials} private trials. Retained {best.Steps.Length} controls through field {practice.Fields}.");
        File.WriteAllBytes(Path.Combine(args[4],"frontier.png"),practice.Preview());
        using var forward=Open(false);
        if(!forward.FollowJourney(default) || !forward.Steps.SequenceEqual(practice.Steps) ||
            forward.FollowJourney(default) || forward.JourneyTrials!=0 || forward.Budget.Requests!=0)
            throw new InvalidDataException("Forward mismatch or skipped handoff.");
        Console.WriteLine("Exact forward replay and handoff passed. No promotion or API calls.");
        return 0;
    }
}
