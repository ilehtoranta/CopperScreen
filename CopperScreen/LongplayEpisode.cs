using CopperPlay;
using CopperMod.Amiga.Lightweight;
using System.Security.Cryptography;
using System.Text.Json;

namespace CopperScreen;

internal sealed record EpisodeProgress(int Attempts, int Time, string Reason);
internal sealed record EpisodeAnswer(Prediction[] Predictions,bool PossibleFinish);
#if COPPERPLAY_PROGRESS_GRAPH
internal sealed record EpisodeReview(Review Verdict,int[] References,string Evidence,ProgressReport? Reading=null);
#else
internal sealed record EpisodeReview(Review Verdict,int[] References,string Evidence);
#endif
internal interface IEpisodeAdvisor
{
    Task<EpisodeAnswer> Advise(string goal,byte[] picture,Experiment<GameLongplayAction>[] options,
        object evidence,CancellationToken cancel);
    Task<EpisodeReview> Check(string goal,byte[][] images,CancellationToken cancel);
}

internal sealed partial class CopperScreenGameLongplay
{
    internal sealed partial class Episode
    {
        private readonly CopperScreenGameLongplay game;
        private readonly string origin;
        private readonly string? archive;
        private readonly Dictionary<int,byte[]> cache=[];
        private readonly Dictionary<int,View> views=[];
        private readonly byte[] initial;
        private readonly CancellationToken cancel;
        internal EpisodeSearch<GameLongplayAction> Search { get; private set; }
        private sealed record Archive(int Version,string Origin,EpisodeSearch<GameLongplayAction> Search);
        private const int MaxBytes=8*1024*1024;
        internal static readonly EpisodeLimits DefaultLimits=new(2048,500_000,512,MaxSteps);

        internal Episode(CopperScreenGameLongplay game,string? archive,CancellationToken cancel)
        {
            if (!game.SupportsTrials || game.Faulted) throw new InvalidOperationException("Private trials unavailable.");
            this.game=game;
            this.archive=archive;
            this.cancel=cancel;
            initial=SaveMachine(game._machine);
            using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            hash.AppendData(game._origin);
            hash.AppendData(JsonSerializer.SerializeToUtf8Bytes(new {game.Goal,game.Steps}));
            origin=Convert.ToHexString(hash.GetHashAndReset());
            Search=EpisodeSearch<GameLongplayAction>.Start(new([],["scene"],Conditions(Picture(game._machine,Width,Height))));
            if (archive!=null && File.Exists(archive)) Load(archive);
        }

        internal void Load(string path)
        {
            try
            {
                using var input=File.OpenRead(path);
                if (input.Length>MaxBytes) throw new InvalidDataException("Oversized practice archive.");
                var saved=JsonSerializer.Deserialize<Archive>(input);
                if(saved is { Version:1 } && saved.Origin==origin && Valid(saved.Search)) Search=saved.Search;
                else throw new InvalidDataException("Incompatible practice archive.");
            }
            catch(Exception e) when(e is IOException or JsonException or InvalidDataException or UnauthorizedAccessException)
            { throw new InvalidDataException("Practice restore failed. Keep the checkpoint and its matching archive.",e); }
        }

        private bool Valid(EpisodeSearch<GameLongplayAction>? s)
        {
            if(s?.Positions is not { Count: >0 and <=512 } nodes) return false;
            for(int i=0;i<nodes.Count;i++)
            {
                var n=nodes[i];
                if(n?.Result?.After?.Visible==null || n.Result.After.Objectives==null || n.Effects==null ||
                    n.Result.Pictures==null || n.Result.Activation==null || n.Result.Activation.Any(s=>s==null) || n.Advice==null ||
                    n.Advice.Any(a=>a==null) || n.Result.Copies is <0 or >3 ||
                    !SoundCue.Valid(n.Result.Sounds,n.Result.Simulated) ||
                    n.Visual is {} v && (v.Objects is null or {Length:>32} || v.Indicators is null or {Length:>32}
                        || v.Objects.Any(t=>t==null || t.Missing is <0 or >2 || t.Area<=0 || t.Samples<1)
                        || v.Indicators.Any(f=>f==null || f.Samples<1 || f.Missing is <0 or >2)) ||
                    n.Previews is null or {Length:>5} || n.Previews.Any(p=>p==null || p.Motion==null ||
                        p.Indicators is null or {Length:>6} || p.Indicators.Any(d=>d==null) ||
                        !SoundCue.Valid(p.Sounds,p.Fields) ||
                        p.Feedback<1 || p.Feedback>p.Fields || p.Fields>36 || Math.Abs(p.Advantage)>3) ||
                    n.Routes is null or { Length:>3 } || n.Routes.Any(r=>r==null || r.Map==null ||
                        r.Target==null || r.Offset==null || r.Origin==null || r.Goal==null || r.Drift==null ||
                        r.Stages is not {Length:>0 and <=9} || r.Stages.Any(p=>p==null)) ||
                    n.SurveyFields is <0 or >MaxSurveyFields || n.Result.Simulated is <0 or >500000 || n.Time is <0 or >MaxFields ||
                    n.PendingChoices!=null && (n.Choices!=null || n.PendingChoices.Length>96 ||
                        n.PendingChoices.Any(a=>a==null || !LongplayTrialPlan.ValidActions(a.Inputs,true))) ||
                    n.Choices?.Any(a=>a==null || !LongplayTrialPlan.ValidActions(a.Inputs,true))==true) return false;
                if(i==0)
                {
                    if(n.Parent!=-1 || n.Action!=null || n.Time!=0 || n.Depth!=0) return false;
                    continue;
                }
                if(n.Parent<0 || n.Parent>=i || n.Depth!=nodes[n.Parent].Depth+1 || n.Depth>MaxSteps ||
                    n.Action==null || !LongplayTrialPlan.ValidActions(n.Action.Inputs,true) ||
                    n.Result.Pictures.Length!=n.Action.Inputs.Length ||
                    n.Time!=nodes[n.Parent].Time+n.Action.Inputs.Sum(x=>x.Frames+1) ||
                    n.Time+game.Fields>MaxFields || game.Steps.Count+s.Route(i).Sum(x=>x.Action!.Inputs.Length)>MaxSteps)
                    return false;
            }
            return true;
        }

        internal void Save()
        {
            if(archive==null) return;
            var bytes=JsonSerializer.SerializeToUtf8Bytes(new Archive(1,origin,Search));
            if(bytes.Length>MaxBytes) throw new InvalidDataException("Episode archive limit reached. The game is unchanged.");
            CopperScreenAtomicFile.WriteSnapshot(archive,s=>s.Write(bytes),replace:File.Exists(archive));
        }

        private static byte[] SaveMachine(LightweightA500Machine m)
        {
            using var stream=new MemoryStream();
            m.SaveLongplayState(stream);
            if(stream.Length>MaxOriginBytes) throw new InvalidDataException("Episode snapshot limit.");
            return stream.ToArray();
        }

        private void StepPrivate(LightweightA500Machine m)
        {
            cancel.ThrowIfCancellationRequested();
            Step(m);
        }

        private LightweightA500Machine Copy(byte[] bytes)
        {
            using var stream=new MemoryStream(bytes,false);
            return game._machine.CreateStateCandidate(stream);
        }

        private byte[] Snapshot(int index)
        {
            if(index==0) return initial;
            if(cache.TryGetValue(index,out var bytes)) return bytes;
            var n=Search.Positions[index];
            using var m=Copy(Snapshot(n.Parent));
            int k=0;
            foreach(var input in n.Action!.Inputs)
            {
                GameLongplayAction.Apply(m,input,()=>StepPrivate(m));
                if(Digest(m)!=n.Result.Pictures[k++]) throw new InvalidDataException("Private route replay mismatch.");
            }
            return Remember(index,m);
        }

        private byte[] Remember(int index,LightweightA500Machine m)
        {
            if(cache.Count>=6) cache.Remove(cache.Keys.First());
            return cache[index]=SaveMachine(m);
        }

        private static Landmark[] Features(int[] pixels)
        {
            var features=new List<Landmark>();
            for(int y=8;y<Height-8;y+=8)
            for(int x=8;x<Width-8;x+=8)
            {
                int i=y*Width+x;
                if(pixels[i]==pixels[i+4] && pixels[i]==pixels[i+4*Width]) continue;
                uint key=2166136261;
                for(int j=0;j<8;j+=2)
                for(int k=0;k<8;k+=2) key=unchecked((key^(uint)pixels[i+j*Width+k])*16777619);
                features.Add(new(key.ToString("X8"),new(x,y)));
            }
            return features.ToArray();
        }

        private View Map(int index)
        {
            if(views.TryGetValue(index,out var view)) return view;
            var parent=index==0 ? null : Map(Search.Positions[index].Parent);
            using var m=Copy(Snapshot(index));
            return views[index]=View.Align(parent,Features(Picture(m,Width,Height)),index.ToString());
        }

        // A clipped or obscured cursor may reappear after settling or moving
        // away from an edge. Test on copies and replay the successful setup
        // as a separate decision so the next survey uses the actual view.
        private static IEnumerable<GameLongplayAction> RecoveryProbes()
        {
            const int frames=LongplayPointer.Interval-1, shift=2*LongplayPointer.Offset;
            yield return new("wait","",frames);
            foreach(int y in new[]{-shift,shift})
            foreach(int x in new[]{shift,-shift})
                yield return new("mouse","move",frames,x,y);
        }

        // A legacy archive can already contain a charged survey without its menu.
        private const int RootSurveyReserve=10032;
        private const int MaxSurveyFields=15000+RootSurveyReserve;
        private const int ProbeFields=6*LongplayPointer.Interval;
        private const int SurveyReserve=ProbeFields+5*(ProbeFields+LongplayPointer.Interval);

        internal Experiment<GameLongplayAction>[] Choices(int index)
        {
            var n=Search.Positions[index];
            using var local=new CopperScreenGameLongplay(Copy(Snapshot(index)),game.Goal,LongplayLimits.Default);
            n.Routes=[];
            var pointer=local.MeasurePointer(cancel,index==0 ? null : []);
            // Reserve the worst case for the two-axis pointer probe and idle views.
            n.SurveyFields+=(index==0?192:ProbeFields)+(pointer==null ? 0 : 240);
            var numbers=LongplayNumbers.Read(Picture(local._machine,Width,Height),Width,Height);
            var options=new List<Experiment<GameLongplayAction>>();
            var count=game.Steps.Count+Search.Route(index).Sum(x=>x.Action!.Inputs.Length);
            void Offer(string control,string target,string timing,params GameLongplayAction[] inputs)
            {
                if(LongplayTrialPlan.ValidActions(inputs,true) && inputs.All(a=>a.Supported(game.IsCd32)) && count+inputs.Length<=MaxSteps &&
                    game.Fields+n.Time+inputs.Sum(x=>x.Frames+1)<=MaxFields)
                    options.Add(new(control,target,timing,inputs));
            }
            if(pointer!=null)
            {
                var map=Map(index);
                PixelPoint Screen(LongplayPoint p) => new(p.X*Width/pointer.Width,p.Y*Height/pointer.Height);
                if(index==0)
                {
                    local.UseMilestones=true;
                    var survey=local.DiscoverControls(pointer,cancel);
                    var high=VerifiedAction.Menu(survey,pointer,count,game.Fields,true,[],local.KnownControls);
                    foreach(var action in high)
                    {
                        string id=$"click:{action.Aim.X},{action.Aim.Y}";
                        string target=map.Identity(Screen(action.Target))+"/"+action.Track?.Direction;
                        Offer(id,target,"measured",action.Inputs);
                    }
                    var beam=local.SearchBranches(pointer,survey,cancel);
                    foreach(var option in beam.Menu(0,[],high))
                    {
                        var aim=option.Decisions.First().Aim;
                        var end=option.Decisions.Last().Aim;
                        if(aim!=null && end!=null) Offer($"click:{aim.X},{aim.Y}",
                            map.Identity(Screen(end)),"sequence "+option.Fields,option.Inputs);
                    }
                    n.SurveyFields+=survey.Fields+beam.Fields;
                }
                var buttons=ControlLocations(pointer,numbers).Take(12).ToArray();
                var tracks=pointer.Motion.Take(3).ToArray();
                string TrackId(LongplayMotion t)=>map.Identity(Screen(t.At12))+$"/{t.DriftPer12.X},{t.DriftPer12.Y}";
                foreach(var button in buttons)
                {
                    string id=$"click:{button.X},{button.Y}";
                    GameLongplayAction press=new("mouse","left",5);
                    GameLongplayAction[] setup=[..Travel(pointer.Cursor,button),press];
                    foreach(var track in tracks)
                    {
                        var target=TrackId(track);
                        foreach(var delay in new[]{0,12})
                        {
                            var aim=PredictPress(button,track,setup.Sum(a=>a.Frames+1)+delay);
                            if(aim.X<0 || aim.X>=pointer.Width || aim.Y<0 || aim.Y>=pointer.Height) continue;
                            GameLongplayAction[] wait=delay==0?[]:[new("wait","",delay-1)];
                            Offer(id,target,$"delay {delay}",[..setup,..wait,..Travel(button,aim),press]);
                        }
                    }
                    Offer(id,"selection","direct",setup);
                }
                foreach(var t in tracks)
                {
                    var aim=PredictPress(pointer.Cursor,t,0);
                    Offer("click",map.Identity(Screen(t.At12)),"direct",
                        [..Travel(pointer.Cursor,aim),new("mouse","left",5)]);
                }
                local.IdleForecast(cancel,out var routes);
                var goals=routes?.Discover(routes.Options(0,[],pointer,null),[],pointer) ?? [];
                if(routes!=null && tracks.Length>0)
                {
                    if(goals.Length==0)
                        goals=routes.Raster.Discover(Screen(tracks[0].At12),[],StrategyReview.Radius,
                            p=>Exploration.Nearby(p,Screen(pointer.Cursor),StrategyReview.Radius));
                    var previous=Search.Route(index).Reverse().TakeWhile(p=>!p.Result.SceneChange && p.Review==null)
                        .Take(6).Select(p=>Search.Focus(p.Parent,p.Action!.Target)).FirstOrDefault(p=>p!=null);
                    n.Routes=tracks.DistinctBy(TrackId).Select(t=>routes.Raster.Synthesize(map,TrackId(t),
                        Screen(t.At12),Screen(t.DriftPer12),goals,previous)).OfType<SpatialPlan>().ToArray();
                }
                foreach(var goal in goals)
                {
                    var point=new LongplayPoint(goal.Position.X*pointer.Width/Width,goal.Position.Y*pointer.Height/Height);
                    Offer("click",map.Identity(goal.Position),"landmark",
                        [..Travel(pointer.Cursor,point),new("mouse","left",5)]);
                }
                foreach(int dx in new[]{-100,100}) Offer("pan",dx.ToString(),"direct",new GameLongplayAction("mouse","move",16,dx));
            }
            if(pointer!=null && options.Count>2)
            {
                // Locating a cursor does not invalidate working keys or pad
                // controls. Keep the responsive ones on this route available.
                foreach(var prior in Search.Route(index).Reverse()
                    .Where(p=>p.Action!.Control is "key" or "joystick" &&
                        (p.Effects.Length>0 || p.Result.Activation.Length>0))
                    .Select(p=>p.Action!).DistinctBy(a=>(a.Control,a.Target,a.Timing)))
                    Offer(prior.Control,prior.Target,prior.Timing,prior.Inputs);
            }
            else
            {
                var tail=Search.Route(index).Reverse().ToArray();
                var inert=tail.TakeWhile(p=>p.Effects.Length==0 && p.Result.Activation.Length==0)
                    .Select(p=>p.Action!).ToArray();
                // A fresh episode can start in the middle of a recording.
                // Include recent accepted inputs before the private suffix.
                const int history=4;
                bool recentMouse=tail.Take(history).Any(p=>p.Action!.Inputs.Any(a=>a.Kind=="mouse")) ||
                    tail.Length<history && game.Steps.TakeLast(history-tail.Length).Any(s=>s.Action.Kind=="mouse");
                // One local repair, then survey the result. If it failed,
                // expose fallback controls instead of chaining more setups.
                if(pointer==null && recentMouse && n.Action?.RestoresControl!=true)
                {
                    foreach(var probe in RecoveryProbes())
                    {
                        n.SurveyFields+=ProbeFields+probe.Frames+1;
                        if(local.MeasurePointer(cancel,[probe])==null) continue;
                        Offer(probe.Kind,"reacquire",$"{probe.X},{probe.Y} after {probe.Frames+1}",probe);
                        if(options.Count>0) options[^1]=options[^1] with { RestoresControl=true };
                        break;
                    }
                }
                foreach(string key in new[]{"left","right","up","down","fire"}
                    .OrderBy(k=>inert.Any(a=>a.Control=="joystick" && a.Target==k)))
                    Offer("joystick",key,"direct",new GameLongplayAction("joystick",key,12));
                if(!game.IsCd32)
                    foreach(string key in new[]{"CursorLeft","CursorRight","CursorUp","CursorDown","Space"})
                        Offer("key",key,"direct",new GameLongplayAction("key",key,8));
            }
            if(pointer==null && !options.Any(o=>o.RestoresControl))
            {
                foreach(var dir in GameLongplayAction.DirectionsFor(game.IsCd32))
                    if(!options.Any(o=>o.Control=="joystick" && o.Target==dir))
                        Offer("joystick",dir,"direct",new GameLongplayAction("joystick",dir,12));
                int size=options.Count;
                for(int i=0;i<size;i++)
                {
                    var o=options[i];
                    if(o.Control is not ("key" or "joystick") || o.Inputs.Length!=1) continue;
                    var input=o.Inputs[0];
                    string[] channels=o.Control=="joystick" && o.Target!="second-fire"
                        ? o.Target.Split('-') : [o.Control+":"+o.Target];
                    int pulse=input.Frames;
                    var window=Search.Window(index,o.Control,o.Target,channels,pulse,o.Control=="key"?120:240);
                    if(window.Duration>36) window=window with { Duration=36 };
                    options[i]=o with { Hold=new(pulse,channels),Window=window.Duration==pulse ? window : null };
                    if(window.Duration==pulse) continue;
                    int old=options.Count;
                    Offer(o.Control,o.Target,"hold "+window.Duration,input with { Frames=window.Duration });
                    if(options.Count>old) options[^1]=options[^1] with {Hold=new(window.Duration,channels),Window=window};
                }
            }
            foreach(int delay in new[]{60,180,360}) Offer("wait","time",delay.ToString(),new GameLongplayAction("wait","",delay-1));
            // Keep the original measured sequence immutable. Permit one-axis
            // calibration probes as separate experiments under the same intent.
            foreach(var seed in options.Where(o=>o.Control.StartsWith("click:",StringComparison.Ordinal)
                && o.Timing is "measured" or "delay 0").Take(6).ToArray())
            {
                int last=TrialVariants.Target(seed.Inputs);
                if(last<0) continue;
                var press=seed.Inputs[last];
                var extended=seed.Inputs.ToArray();
                extended[last]=press with { Frames=press.Frames+3 };
                Offer(seed.Control,seed.Target,"hold "+extended[last].Frames,extended);
                if(last==0 || seed.Inputs[last-1].Control!="move") continue;
                foreach(int dx in new[]{-2,2})
                {
                    var offset=seed.Inputs.ToArray();
                    offset[last-1]=offset[last-1] with { X=offset[last-1].X+dx };
                    Offer(seed.Control,seed.Target,"offset "+dx,offset);
                }
            }
            // Preserve a chance to wait, scout and calibrate in crowded scenes.
            return options.OrderBy(o=>o.Timing=="delay 12" ? 1 : 0)
                .DistinctBy(o=>string.Join('|',o.Inputs.AsEnumerable()))
                .DistinctBy(o=>(o.Control,o.Target,o.Timing)).Take(96).ToArray();
        }
    }
}
