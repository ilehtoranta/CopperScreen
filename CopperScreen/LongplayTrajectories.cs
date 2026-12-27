using CopperPlay;
using System.Security.Cryptography;
using System.Text.Json;

namespace CopperScreen;

internal sealed partial class CopperScreenGameLongplay
{
    internal static IEnumerable<object> MeasureHolds(IEnumerable<(int Step,InputSegment Input,int[] Pixels,int Width)> samples)
    {
#if COPPERPLAY_SUSTAINED
        var window=new PaceWindow();
        var reader=new PaceReader();
        using var rows=samples.GetEnumerator();
        if(!rows.MoveNext()) yield break;
        while(true)
        {
            var row=rows.Current;
            window.Observe(row.Input,reader.Read(row.Pixels,row.Width));
            bool more=rows.MoveNext();
            if(window.Latest is {} hold && (!more || !DemonstrationPolicy.Same(row.Input,rows.Current.Input) ||
                row.Input.X!=rows.Current.Input.X || row.Input.Y!=rows.Current.Input.Y))
                yield return new {row.Step,hold};
            if(!more) yield break;
        }
#else
        throw new NotSupportedException("The selected CopperPlay package lacks sustained pace measurements.");
#endif
    }

    private readonly List<ControlTransition> transitions=[];
    private TrajectoryControl trajectories=new();
    private string? trajectoryPath;
    private double[]? priorPicture;
    private AnticipatoryControl? anticipation;
    private MotionTrace movement=new(SensoryInput.FeatureCount);
    private MotionModel? dynamics;
#if COPPERPLAY_NEAR_MISS
    private NearMiss? nearMiss;
#if COPPERPLAY_SUSTAINED
    private PaceReader paceReader=new();
    internal PaceWindow Sustained {get;private set;}=new();
    internal double? AvoidableFields {get;private set;}
#endif
#endif
    private string? trainedSection;

    private MotionModel? Dynamics(string section)
    {
        if(section!=trainedSection)
        {
            var runs=trajectories.Progress.Runs.Where(r=>r.Section==section).ToArray();
            dynamics=runs.Length>=2 ? new MotionModel(runs,SensoryInput.FeatureCount) : null;
            trainedSection=section;
        }
        return dynamics is {Samples:>=24} ? dynamics : null;
    }
    internal ChangeForecast? Forecast()=>trajectories.Runs.Count<2 ? null :
        (anticipation??=new(trajectories)).Predict(transitions);

    internal ResponseAdvice? Response()=>transitions.Count>0 && AnticipatoryControl.Recent(transitions) is {} context
        ? trajectories.Responses.Recall(context,transitions[^1].Input) : null;

    internal ResponseTrial[] LastTiming {get;private set;}=[];

    private void StoreTiming(ResponseTrial[] trials)
    {
        if(trajectoryPath==null || Knowledge is not {Practice:true} || Budget.Paused) return;
        using var lease=new FileStream(trajectoryPath+".lock",FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
        var shared=ReadTrajectories(null);
        bool changed=false;
        foreach(var trial in trials) changed|=shared.Responses.Learn(trial);
        if(changed) CopperScreenAtomicFile.Write(trajectoryPath,JsonSerializer.SerializeToUtf8Bytes(shared),true);
        foreach(var trial in trials) trajectories.Responses.Learn(trial);
        PinTrajectories();
    }

    internal string PaceScope()=>Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
        new {Goal,From=Knowledge?.Section?.Prerequisite})));

    internal PaceLesson? Pace()
    {
        if(trajectories.Progress.Runs.Count<2) return null;
        var section=PaceScope();
        return trajectories.Progress.Suggest(section,Features(),Dynamics(section),movement);
    }

    private double[] Features()=>SensoryInput.Encode(Picture(_machine,Width,Height),Width,Height);

    private void ObserveTransition(double[] before,GameLongplayAction action)
    {
        transitions.Add(new(TrajectoryControl.State(before,priorPicture),
            new(action.Held(),action.Frames,action.X,action.Y),Features()));
        movement.Observe(before,transitions[^1].Input,transitions[^1].Next);
        priorPicture=before;
#if COPPERPLAY_NEAR_MISS
#if COPPERPLAY_SUSTAINED
        Indicator[]? bars=null;
        if(Knowledge!=null && !recallingBoundary)
        {
            var pixels=Picture(_machine,Width,Height);
            bars=paceReader.Read(pixels,Width);
#if COPPERPLAY_ENCOUNTERS
            if(Knowledge.Practice || trajectories.Encounters.Effects.Count>0 || trajectories.Encounters.Places.Count>0)
                encounters.Observe(pixels,Width,action.Frames,bars);
#endif
            Sustained.Observe(transitions[^1].Input,bars);
        }
#endif
        if(Knowledge!=null && !recallingBoundary && trajectories.Progress.Runs.Count>=2 &&
           (Knowledge.Practice || trajectories.Pace.Corrections.Count>0))
        {
            var scope=PaceScope();
            if(nearMiss?.Section!=scope) nearMiss=new(trajectories.Progress.Runs,scope);
#if COPPERPLAY_SUSTAINED
            if(nearMiss.Supported) nearMiss.Observe(bars!);
#if COPPERPLAY_PACE_FEEDBACK
            if(!Knowledge.Practice) nearMiss.Feedback.Observe(transitions[^1].Input,nearMiss.Gauge);
#endif
#else
            if(nearMiss.Supported) nearMiss.Observe(VisualMemory.ReadBars(Picture(_machine,Width,Height),Width));
#endif
        }
#endif
    }

    internal void ResetTransitions()
    {
        transitions.Clear();
#if COPPERPLAY_ENCOUNTERS
        encounters=new();
#endif
#if COPPERPLAY_NEAR_MISS
        nearMiss=null;
#if COPPERPLAY_SUSTAINED
        paceReader=new();
        Sustained=new();
        AvoidableFields=null;
#endif
#endif
        movement=new(SensoryInput.FeatureCount);
        priorPicture=null;
    }

    private string VersionFile(string id)=>trajectoryPath+"."+id;
    private TrajectoryControl ReadTrajectories(string? version)
    {
        if(version!=null && (version.Length!=64 || !version.All(Uri.IsHexDigit)))
            throw new InvalidDataException("Invalid control memory version.");
        var file=version==null ? trajectoryPath! : VersionFile(version);
        if(version==null && !File.Exists(file)) return new();
        if(new FileInfo(file).Length>4*1024*1024) throw new InvalidDataException("Oversized control memory.");
        var bytes=File.ReadAllBytes(file);
        if(version!=null && Convert.ToHexString(SHA256.HashData(bytes))!=version)
            throw new InvalidDataException("Control memory mismatch.");
        var data=JsonSerializer.Deserialize<TrajectoryControl>(bytes);
#if COPPERPLAY_ADJUSTMENT_MEMORY
        if(data?.Adjustments?.Valid()!=true) throw new InvalidDataException("Invalid adjustment memory.");
#endif
        var menu=GameLongplayAction.Available(IsCd32);
        bool ValidControl(InputSegment p)=>InputMacro.Valid([p],menu,1,120) && p.X==0 && p.Y==0 &&
            new GameLongplayAction("hold",string.Join("+",p.Held),p.Fields).ValidHeld(IsCd32);
#if COPPERPLAY_ENCOUNTERS
        if(data?.Encounters?.Places is not {Count:<=EncounterMemory.Limit} || data.Encounters.Places.Any(e=>
            !EncounterMemory.Valid(e) || e.Section.Length!=64 || e.Source.Length!=64 ||
            !ValidControl(e.First) || !ValidControl(e.Second)))
            throw new InvalidDataException("Invalid place evidence.");
        if(data?.Encounters?.Effects is not {Count:<=EncounterMemory.Limit} || data.Encounters.Effects.Any(e=>
            !EncounterMemory.Valid(e) || e.Section.Length!=64 || e.Source.Length!=64 ||
            !ValidControl(e.Approach) || !ValidControl(e.Bypass)))
            throw new InvalidDataException("Invalid encounter evidence.");
#endif
        if(data?.Progress?.Runs is not {Count:<=PartialProgress.Limit} || data.Progress.Runs.Any(r=>
            r?.Id?.Length!=64 || r.Section?.Length!=64 || r.Anchors is not {Length:>=3 and <=PartialProgress.Samples} ||
            r.Anchors.Any(a=>a?.Picture?.Length!=SensoryInput.FeatureCount || a.Fields<0 || a.Fields>MaxFields ||
                a.Picture.Any(v=>!double.IsFinite(v) || Math.Abs(v)>2) ||
                !InputMacro.Valid([a.Input],menu,1,120) ||
                !new GameLongplayAction("hold",string.Join("+",a.Input.Held),a.Input.Fields,a.Input.X,a.Input.Y).ValidHeld(IsCd32)) ||
            r.Anchors.Zip(r.Anchors.Skip(1),(a,b)=>a.Fields>=b.Fields).Any(x=>x)))
            throw new InvalidDataException("Invalid partial progress memory.");
#if COPPERPLAY_NEAR_MISS
        if(data?.Pace?.Corrections is not {Count:<=PaceMemory.Limit} || data.Pace.Corrections.Any(c=>
            c==null || c.Section?.Length!=64 || c.Source?.Length!=64 ||
            c.Gauge is not {Kind:"horizontal" or "vertical",Width:>0 and <=Width,Height:>0 and <=Height} ||
            c.Reading<0 || c.Reading>(c.Gauge.Kind=="vertical" ? c.Gauge.Height : c.Gauge.Width) || c.Context?.Length!=3*SensoryInput.FeatureCount ||
            c.Context.Any(v=>!double.IsFinite(v) || Math.Abs(v)>4) ||
            !double.IsFinite(c.Gain) || c.Gain is <=.025 or >1 ||
            !ValidControl(c.Proposed) || !ValidControl(c.Pulse) || c.Pulse.Fields>c.Proposed.Fields))
            throw new InvalidDataException("Invalid pace memory.");
#endif
        if(data?.Responses?.Trials is not {Count:<=ResponseMemory.Limit} || data.Responses.Trials.Any(t=>
            t?.Source?.Length!=64 || !t.Source.All(Uri.IsHexDigit) ||
            t.Context?.Length!=3*SensoryInput.FeatureCount || t.Context.Any(x=>!double.IsFinite(x) || Math.Abs(x)>4) ||
            !ValidControl(t.Held) || !ValidControl(t.Pulse) || t.Pulse.Fields!=AnticipatoryControl.Lead/2 ||
            new[]{t.Continue,t.Early,t.Delayed}.Any(v=>!double.IsFinite(v) || Math.Abs(v)>1)))
            throw new InvalidDataException("Invalid timing memory.");
        if(data?.Runs is not {Count:<=32} || data.Runs.Any(r=>r?.Steps is not {Length:>0 and <=64} ||
            r.Steps.Any(s=>s?.State?.Length!=2*SensoryInput.FeatureCount || s.Next?.Length!=SensoryInput.FeatureCount ||
                s.State.Concat(s.Next).Any(v=>!double.IsFinite(v) || Math.Abs(v)>2) ||
                !InputMacro.Valid([s.Input],menu,1,120))))
            throw new InvalidDataException("Invalid control memory.");
        return data;
    }

    private void PinTrajectories()
    {
        if(trajectories.Runs.Count==0
#if COPPERPLAY_ADJUSTMENT_MEMORY
            && trajectories.Adjustments.Lessons.Count==0
#endif
#if COPPERPLAY_ENCOUNTERS
            && trajectories.Encounters.Effects.Count==0 && trajectories.Encounters.Places.Count==0
#endif
            ) return;
        var bytes=JsonSerializer.SerializeToUtf8Bytes(trajectories);
        var id=Convert.ToHexString(SHA256.HashData(bytes));
        if(!File.Exists(VersionFile(id))) CopperScreenAtomicFile.Write(VersionFile(id),bytes);
        Knowledge=Knowledge! with {TrajectoryVersion=id};
    }

    private void OpenTrajectories(string scope)
    {
        trajectoryPath=Path.Combine(Path.GetDirectoryName(knowledgePath!)!,scope+".trajectories.json");
        if(Knowledge!.TrajectoryVersion==null && Direct!=null) return;
        anticipation=null;
        trainedSection=null;
        trajectories=ReadTrajectories(Knowledge.TrajectoryVersion);
        if(Knowledge.TrajectoryVersion==null) PinTrajectories();
    }

    internal void LearnOutcome(bool success)
    {
        if(trajectoryPath==null || Knowledge==null || transitions.Count==0 || Budget.Paused) return;
        string id=Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(Steps)));
        Directory.CreateDirectory(Path.GetDirectoryName(trajectoryPath)!);
        using var lease=new FileStream(trajectoryPath+".lock",FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
        var shared=ReadTrajectories(null);
        bool changed=shared.Learn(id,success,transitions);
        changed|=shared.Progress.Learn(id,PaceScope(),transitions);
        if(changed)
            CopperScreenAtomicFile.Write(trajectoryPath,JsonSerializer.SerializeToUtf8Bytes(shared),true);
        anticipation=null;
        trainedSection=null;
        trajectories=shared;
        PinTrajectories();
    }

    internal ControlPrediction[] Predictions()=>trajectories.Runs.Count==0 ? [] :
        trajectories.Predict(TrajectoryControl.State(Features(),priorPicture),Dynamics(PaceScope()),movement);

    internal CombinedRoute? Combination()
    {
        if(trajectories.Progress.Runs.Count<2) return null;
        var section=PaceScope();
        return trajectories.Progress.Combine(section,Features(),Dynamics(section),movement);
    }

    internal PracticeSearch? LastSearch {get;private set;}

    private double[][] Simulate(MemoryStream state,InputSegment[] sequence,int[] times,CancellationToken cancel,
        List<Indicator[]>? bars=null,Action<int[]>? observe=null,
        Action<int,IReadOnlyList<double[]>,CopperMod.Amiga.Lightweight.LightweightA500Machine>? beforeHold=null,
        Action<int,CopperMod.Amiga.Lightweight.LightweightA500Machine>? sampled=null)
    {
        if(state.Length==0)
        {
            _machine.SaveLongplayState(state);
            if(state.Length>MaxOriginBytes) throw new InvalidDataException("Practice snapshot too large.");
        }
        state.Position=0;
        using var branch=_machine.CreateStateCandidate(state);
        List<double[]> images=[];
        int elapsed=0;
        for(int slot=0;slot<sequence.Length;slot++)
        {
            beforeHold?.Invoke(slot,images,branch);
            var input=sequence[slot];
            GameLongplayAction action=new("hold",string.Join("+",input.Held),input.Fields);
            if(!action.ValidHeld(IsCd32)) throw new InvalidDataException("Invalid practice input.");
            GameLongplayAction.Latch(branch,action);
            for(int i=0;i<input.Fields;i++)
            {
                cancel.ThrowIfCancellationRequested();
                Step(branch);
                if(++elapsed==times[images.Count])
                {
                    var pixels=Picture(branch,Width,Height);
                    images.Add(SensoryInput.Encode(pixels,Width,Height));
                    observe?.Invoke(pixels);
                    sampled?.Invoke(images.Count,branch);
#if COPPERPLAY_SUSTAINED
                    bars?.Add(paceReader.Read(pixels,Width,false));
#else
                    bars?.Add(VisualMemory.ReadBars(pixels,Width));
#endif
                }
            }
        }
        return images.ToArray();
    }

    internal CombinedRoute? CheckCombination(CombinedRoute route,InputSegment[] plan,CancellationToken cancel)
    {
        if(Knowledge is not {Practice:true} || !SupportsTrials || Budget.Paused ||
           Direct is not {Length:0} || Fields+route.Fields>MaxFields) return null;
        using var state=new MemoryStream();
        return PartialProgress.Refine(route,plan,(p,t)=>Simulate(state,p,t,cancel),cancel);
    }

    private PracticeSearch? Optimize(InputSegment[] plan,ControlPrediction[] predictions,ChangeForecast? forecast,CancellationToken cancel)
    {
        using var state=new MemoryStream();
        double[][] Rollout(InputSegment[] sequence,int[] times)=>Simulate(state,sequence,times,cancel);
        var candidates=predictions.Select(p=>p.Input);
        if(Pace() is {} pace) candidates=candidates.Prepend(pace.Input);
        if(forecast is {Warn:true,SuccessfulExample:{} example})
            candidates=candidates.Prepend(example);
        if(forecast is {Warn:true} && MaxFields-Fields>=2*AnticipatoryControl.Lead &&
            plan.All(p=>p.X==0 && p.Y==0) && AnticipatoryControl.Recent(transitions) is {} context)
        {
            var held=transitions[^1].Input;
            if(Response() is {} advice) candidates=candidates.Prepend(advice.Pulse);
            var source=Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(Steps)));
            LastTiming=TrajectoryOptimizer.CompareTiming(trajectories,source,context,held,
                candidates.Prepend(plan[0]),Rollout,cancel);
            if(LastTiming.Length>0)
            {
                StoreTiming(LastTiming);
                return null;
            }
        }
        return TrajectoryOptimizer.Search(trajectories,plan,candidates,
            Knowledge!.SearchTail,MaxFields-Fields,Rollout,cancel,forecast);
    }

    internal void QueuePredicted(InputSegment[] plan,ControlPrediction[] predictions,CancellationToken cancel=default)
    {
        var original=ValidateDirect(plan);
        var forecast=Forecast();
        LastSearch=null;
        LastTiming=[];
#if COPPERPLAY_SUSTAINED
        AvoidableFields=null;
#endif
#if COPPERPLAY_NEAR_MISS
#if COPPERPLAY_ENCOUNTERS
        if(plan.Length==1 && SelectEncounter(plan[0],cancel,out var verifiedSwitch) is {} selectedRoute)
        {
            QueueDirect(verifiedSwitch ?? [selectedRoute]);
            Knowledge=Knowledge! with {SearchTail=null};
            return;
        }
#endif
        if(nearMiss?.Gauge is {} gauge && nearMiss.Section==PaceScope() && plan.Length==1 &&
           Steps.Count>0 && AnticipatoryControl.Recent(transitions) is {} context)
        {
            var source=Steps[^1].Picture;
            InputSegment? correction=null;
            if(Knowledge is {Practice:true} && SupportsTrials)
            {
                using var state=new MemoryStream();
                PaceObservation[] Sample(InputSegment[] actions,int[] times)
                {
                    List<Indicator[]> bars=[];
                    var images=Simulate(state,actions,times,cancel,bars);
                    return images.Zip(bars,(image,indicators)=>new PaceObservation(image,indicators)).ToArray();
                }
                LastSearch=nearMiss.Search(plan,MaxFields-Fields,Sample,cancel);
                if(LastSearch is {Improved:true} faster)
                {
                    correction=faster.Plan[0];
#if COPPERPLAY_SUSTAINED
                    AvoidableFields=nearMiss.AvoidableFields;
#endif
                    if(trajectoryPath!=null && gauge.Values[^1] is long reading && !Budget.Paused)
                    {
                        var lesson=new PaceCorrection(nearMiss.Section,source,context,gauge.Gauge,
                            reading,plan[0],correction,faster.Score-faster.Baseline);
                        using var lease=new FileStream(trajectoryPath+".lock",FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
                        var shared=ReadTrajectories(null);
                        if(shared.Pace.Learn(lesson))
                            CopperScreenAtomicFile.Write(trajectoryPath,JsonSerializer.SerializeToUtf8Bytes(shared),true);
                        trajectories.Pace.Learn(lesson);
                        PinTrajectories();
                    }
                }
            }
            else if(Knowledge is {Practice:false})
            {
                correction=trajectories.Pace.Recall(nearMiss.Section,source,context,gauge,plan[0]);
#if COPPERPLAY_PACE_FEEDBACK
                correction=nearMiss.Feedback.Select(plan[0],correction,gauge);
#endif
            }
            if(correction!=null)
            {
                int rest=plan[0].Fields-correction.Fields;
                QueueDirect(rest>0 ? [correction,plan[0] with {Fields=rest}] : [correction]);
                Knowledge=Knowledge! with {SearchTail=null};
                return;
            }
        }
#endif
        if(Knowledge is {Practice:true} && SupportsTrials)
        {
            if(Combination() is {} route && CheckCombination(route,plan,cancel) is {} selected)
            {
                QueueDirect(selected.Plan);
                Knowledge=Knowledge with {SearchTail=null};
                return;
            }
            if(predictions.Length>0 || Pace()!=null || forecast is {Warn:true,SuccessfulExample:not null})
                LastSearch=Optimize(plan,predictions,forecast,cancel);
            if(LastSearch is {Improved:true} winner)
            {
                var (firstHold,tail)=winner.Split(forecast is {Warn:true} ? forecast.LeadFields/2 : InputMacro.MaxDuration);
                QueueDirect([firstHold]);
                Knowledge=Knowledge with {SearchTail=tail};
                return;
            }
            Knowledge=Knowledge with {SearchTail=null};
        }
        // Only replace continued holding. Preserve deliberate switches and pointer input.
        if(forecast is {Warn:true})
        {
            var pulse=ResponseMemory.Select(transitions[^1].Input,plan,LastTiming,Response());
            if(pulse!=null && pulse.Fields<=MaxFields-Fields)
            {
                QueueDirect([pulse]);
                return;
            }
        }
        Direct=original;
        var first=plan[0];
        if(TrajectoryControl.NeedsFeedback(predictions,first))
            Direct=[Direct![0] with {Frames=Math.Min(Direct[0].Frames,Math.Max(1,first.Fields/2))}];
    }
}
