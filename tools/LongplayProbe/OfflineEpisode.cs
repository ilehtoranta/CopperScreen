using CopperPlay;
using CopperScreen;
using System.Text.Json;

internal static class OfflineEpisode
{
    // Exercise the real consultation schedule without a key, network,
    // hints or a positive verdict. The null-adviser mode stays available.
    private sealed class Audit : IEpisodeAdvisor
    {
        internal readonly List<object> Menus=[];
        internal int Reviews;

        public Task<EpisodeAnswer> Advise(string goal,byte[] picture,Experiment<GameLongplayAction>[] options,
            object evidence,CancellationToken cancel)
        {
            if(options.Any(o=>o.RestoresControl))
                throw new InvalidDataException("A recovery was available before advice.");
            Menus.Add(new { size=options.Length,clicks=options.Count(o=>o.Control.StartsWith("click",StringComparison.Ordinal)) });
            return Task.FromResult(new EpisodeAnswer([],false));
        }

        public Task<EpisodeReview> Check(string goal,byte[][] images,CancellationToken cancel)
        {
            Reviews++;
            return Task.FromResult(new EpisodeReview(Review.Uncertain,[],"Offline audit"));
        }
    }

    internal static async Task<int> Run(string[] args)
    {
        bool recheck=args[0]=="--offline-recheck";
        bool resume=args[0]=="--offline-resume" || recheck;
        if(recheck && args.Length!=6) throw new ArgumentException("--offline-recheck <checkpoint> <new report> <ROM> <disk> <position>");
        bool audit=args[^1]=="--audit-advice";
        if(audit) args=args[..^1];
        if(args.Length is <5 or >7 || !resume && args.Length==7)
            throw new ArgumentException("--offline-episode or --offline-resume <checkpoint> <new report> <ROM> <disk> [attempts] [resume through position] [--audit-advice]");
        var saved=GameLongplayCheckpoint.Read(args[1]);
        var options=CopperScreenStartupOptions.Parse(["--profile","lightweight-a500-kickstart13",
            "--kickstart",args[3],args[4]],AppContext.BaseDirectory);
        if(options.Error!=null) throw new InvalidDataException(options.Error);
        int attempts=args.Length>=6 ? int.Parse(args[5]) : 6;
        if(attempts is <1 or >511) throw new ArgumentOutOfRangeException(nameof(args));
        using var session=new CopperScreenLightweightSession(options);
        async Task<string> Restore()
        {
            var j=saved.Journal;
            using var game=session.CreateGameLongplay("",null,LongplayLimits.Default,saved with
            {
                Journal=j with { Note="",Context=null,Controls=null,TrialMemory=null,Milestones=null,Requests=0,EstimatedUsd=0 }
            });
            game.RestoreJournal(j.Steps,default);
            var before=game.Preview();
            int fields=game.Fields;
            var episode=new CopperScreenGameLongplay.Episode(game,null,default);
            var search=episode.Search;
            if(resume)
            {
                episode.Load(args[1]+".episode");
                search=episode.Search;
                var nodes=search.Positions;
                if(nodes.Count<2) throw new InvalidDataException("Missing or incompatible episode.");
                if(recheck)
                {
                    if(attempts>=nodes.Count) throw new ArgumentOutOfRangeException(nameof(args));
                    var recorded=nodes[attempts];
                    nodes.RemoveRange(attempts,nodes.Count-attempts);
                    // Legacy archives predate spatial plans. Reconstruct the
                    // survey from the parent's pixels, never the trial outcome.
                    if(nodes[recorded.Parent].Routes.Length==0) episode.Choices(recorded.Parent);
                    var replay=new ExperimentRequest<GameLongplayAction>(recorded.Parent,recorded.Action!,"recheck");
                    int horizon=recorded.Result.Simulated/recorded.Result.Copies-recorded.Result.Elapsed;
                    if(horizon is <0 or >360) throw new InvalidDataException("Invalid horizon.");
                    int id=episode.Try(replay,CopperScreenGameLongplay.Episode.DefaultLimits,horizon);
                    if(id<0 || !nodes[id].Result.Pictures.SequenceEqual(recorded.Result.Pictures) ||
                        !game.Preview().SequenceEqual(before) || game.Fields!=fields || game.Budget.Requests!=0 ||
                        !game.Steps.SequenceEqual(j.Steps)) throw new InvalidDataException("Archived trial replay mismatch.");
                    return JsonSerializer.Serialize(new {position=id,previous=recorded.Effects,nodes[id].Effects,
                        nodes[id].Result.Camera,nodes[id].Result.Change,nodes[id].Result.SceneChange,
                        routes=nodes[recorded.Parent].Routes,progress=search.Progress(id),game.Budget.Requests});
                }
                if(args.Length==7)
                {
                    int tip=int.Parse(args[6]);
                    if(tip<0 || tip>=nodes.Count) throw new ArgumentOutOfRangeException(nameof(args));
                    nodes.RemoveRange(tip+1,nodes.Count-tip-1);
                    // Re-survey at the cut without suggestions from its old menu.
                    nodes[tip].Choices=null;
                    nodes[tip].Advice=[];
                    nodes[tip].SurveyFields=0;
                    nodes[tip].Previews=[];
                }
            }
            int prior=search.Positions.Count;
            var defaults=CopperScreenGameLongplay.Episode.DefaultLimits;
            var limits=defaults with { Nodes=Math.Min(defaults.Nodes,prior+attempts) };
            var recorder=audit ? new Audit() : null;
            string stop=await episode.Run(recorder,limits);
            if(search.Positions.Count<=prior || search.Transitions>limits.Transitions || search.Fields>limits.Fields)
                throw new InvalidDataException("Missing or unbounded experiment.");
            // Historical inputs are evaluated separately, only after blind exploration.
            var controls=new List<object>();
            foreach(var note in (j.TrialMemory ?? []).Where(n=>!resume && n.Anchor==0 && TrialVariants.Target(n.Actions)>=0))
            {
                using var comparison=session.CreateGameLongplay("",null,LongplayLimits.Default,saved with
                {
                    Journal=j with { Steps=[],Note="",Context=null,Controls=null,TrialMemory=null,Milestones=null,Requests=0,EstimatedUsd=0 }
                });
                var probe=new CopperScreenGameLongplay.Episode(comparison,null,default);
                var actions=note.Actions.Take(TrialVariants.Target(note.Actions)+1).ToArray();
                var id=probe.Try(new(0,new("observed","unknown","recorded",actions),"compare"),limits,360);
                var row=probe.Search.Positions[id];
                controls.Add(new {row.Effects,row.Result.Activation,row.Result.Pictures,completion=probe.Search.Candidate(id)});
            }
            if(!game.Preview().SequenceEqual(before) || game.Fields!=fields || game.Budget.Requests!=0 ||
                !game.Steps.SequenceEqual(j.Steps) || game.VideoStart!=j.VideoStart || game.GuideStart!=j.GuideStart)
                throw new InvalidDataException("Private experiments altered the session.");
            return JsonSerializer.Serialize(new {anchor=j.Steps.Length,acceptedFields=fields,game.Budget.Requests,stop,
                prior,search.Transitions,search.Fields,consequences=search.Consequences(),soundHistory=search.Sounds().Evidence(),adviceMenus=recorder?.Menus,reviews=recorder?.Reviews,
                attempts=search.Positions.Skip(prior).Select((n,k)=>new
                {
                    n.Parent,n.Depth,n.Action,n.Time,n.Reason,n.Effects,n.Result.Activation,n.Result.Pictures,
                    n.Result.Camera,n.Result.Change,n.Result.Sounds,n.Visual,plan=search.Plan(prior+k),progress=search.Progress(prior+k),
                    routes=search.Positions[n.Parent].Routes,forecast=n.PriorForecast,previews=search.Positions[n.Parent].Previews,
                    controls=search.Positions[n.Parent].Choices!.Select(CopperScreenGameLongplay.Episode.ControlId)
                        .OfType<string>().Distinct(),
                    menu=search.Positions[n.Parent].Choices!.GroupBy(c=>c.Control.Split(':')[0]).ToDictionary(g=>g.Key,g=>g.Count())
                }),controls});
        }
        var first=await Restore();
        if(first!=await Restore()) throw new InvalidDataException("Non-deterministic episode.");
        using var output=new StreamWriter(File.Open(args[2],FileMode.CreateNew));
        output.Write(first);
        Console.WriteLine($"Reproduced from {saved.Journal.Steps.Length} steps twice, zero requests.");
        return 0;
    }
}
