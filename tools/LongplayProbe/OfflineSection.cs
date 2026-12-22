using CopperScreen;
using CopperPlay;

internal static class OfflineSection
{
    internal static int Run(string[] args)
    {
        if(args.Length!=7) throw new ArgumentException("--offline-section opening recording ROM disk isolated-folder prerequisite");
        var opening=GameLongplayCheckpoint.Read(args[1]);
        var recording=GameLongplayCheckpoint.Read(args[2]);
        var settings=CopperScreenStartupOptions.Parse(["--profile","lightweight-a500-kickstart13",
            "--kickstart",args[3],args[4]],AppContext.BaseDirectory);
        if(settings.Error!=null) throw new InvalidDataException(settings.Error);
        using var session=new CopperScreenLightweightSession(settings);
        const string goal="Offline test only: reproduce two previously observed transitions";
        CopperScreenGameLongplay Open(string objective,bool practice)
        {
            var game=session.CreateGameLongplay("",null,LongplayLimits.Default,
                opening with {Journal=opening.Journal with {Goal=objective}});
            game.UseKnowledge(args[5],practice);
            return game;
        }
        using var trainer=Open(args[6],true);
        trainer.StartSection(goal,default);
        int start=trainer.Steps.Count;
        if(!trainer.Steps.SequenceEqual(recording.Journal.Steps.Take(start))) throw new InvalidDataException("Prefix mismatch");
        var picture=trainer.Preview();
        Console.WriteLine($"Matched {start} verified segments.");
        void Play(GameLongplayAction a)
        {
            trainer.QueueDirect([new(a.Held(),a.Frames,a.X,a.Y)]);
            trainer.ExecuteDirect(default);
        }
        Play(new("hold","",5));
        trainer.RetrySection();
        if(!picture.SequenceEqual(trainer.Preview()) || trainer.Knowledge!.Section!.Attempts.Length!=1)
            throw new InvalidDataException("Retry mismatch");
        foreach(var step in recording.Journal.Steps.Skip(start).Take(2))
        {
            Play(step.Action);
            if(trainer.Steps[^1]!=step) throw new InvalidDataException("Continuation mismatch");
        }
        Console.WriteLine("Restored practice state and matched two recorded inputs.");
        trainer.RememberPerformance("Offline fixture matched recorded outcomes.");
        using var forward=Open(goal,false);
        forward.StartDirect();
        if(forward.CanRetry || forward.FollowPerformance(true,default)==null ||
            !forward.Steps.SequenceEqual(trainer.Steps) || !forward.Preview().SequenceEqual(trainer.Preview()) ||
            trainer.Budget.Requests+forward.Budget.Requests!=0) throw new InvalidDataException("Forward mismatch");
        Console.WriteLine($"Matched {forward.Steps.Count} segments from origin without retries or API calls.");
        return 0;
    }
}