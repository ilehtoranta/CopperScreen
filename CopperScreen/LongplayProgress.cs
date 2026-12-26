#if COPPERPLAY_PROGRESS_GRAPH
using CopperPlay;
using CopperMod.Amiga.Lightweight;
using System.Security.Cryptography;

namespace CopperScreen;

internal sealed record ProgressReport(string State,int? Score,int? Lives,int? Bonuses)
{
    internal bool Valid()=>State!=null && CopperScreenGameLongplay.ValidText(State,120,true) &&
        Score is not <0 && Lives is not <0 && Bonuses is not <0;
}

internal sealed partial class CopperScreenGameLongplay
{
    private string? progressFile;
    private (ProgressReport Report,byte[] Picture,ProgressEdge Edge,int Count,byte[] Snapshot,DemonstrationStep[]? Applied)? pendingProgress;
    private ProgressGraph? progressGraph;
    private StrategySelector? strategy;
    internal sealed record Advice(string Policy,string Reason,string[] Candidates);
    internal Advice? StrategyAdvice { get; private set; }

    // Only advance the policy after an executed input, including journal restoration.
    private void UpdateStrategy(int[]? opening,GameLongplayAction action)
    {
        var scene=Picture(_machine,96,64);
        if(opening!=null)
        {
            var analysis=new OpeningAnalysis();
            analysis.Observe(0,opening);
            analysis.Observe(1,scene);
            strategy=new(analysis.Describe(RoutePreference.Parse(Goal).Objective,""),opening,"");
        }
        var directions=new Dictionary<string,string> {
            ["ArrowUp"]="joystick/up",["ArrowDown"]="joystick/down",
            ["ArrowLeft"]="joystick/left",["ArrowRight"]="joystick/right"
        };
        string Key(string control)=>directions.FirstOrDefault(d=>d.Value==control).Key??control;
        var menu=GameLongplayAction.Available(IsCd32);
        var allowed=Steps.TakeLast(16).Reverse().SelectMany(step=>step.Action.Held())
            .Concat(menu.Order(StringComparer.Ordinal)).Where(menu.Contains).Distinct().Select(Key).ToArray();
        var confirmed=action.Held().Select(Key).FirstOrDefault(k=>directions.ContainsKey(k))??action.Control;
        var selected=strategy!.Select(scene,allowed,new Dictionary<string,PixelPoint>(),confirmed);
        StrategyAdvice=new(strategy.Policy.ToString(),strategy.Reason,
            selected.Length==allowed.Length ? [] : selected.Take(8).Select(k=>directions.GetValueOrDefault(k,k)).ToArray());
    }
    internal const string MilestoneReplay="Replayed verified milestone.";
    internal byte[]? ProgressPicture=>pendingProgress?.Picture;
    internal bool HasRoutePreference=>TracksProgress && RoutePreference.Parse(Goal).Preference!=new RoutePreference();
    internal bool TracksProgress=>progressFile!=null && Knowledge is {Section:null,SetupAttempts:null} &&
        !TimeTrial && !Faulted && Steps.All(s=>s.Action.Kind=="hold");
    private int progressStart;
    private byte[]? progressSnapshot;
    private string? progressPrefix;

    internal void OpenProgress(string directory)
    {
        if(!SupportsTrials) return;
        RoutePreference.Parse(Goal);
        progressFile=Path.Combine(directory,"CopperPlay.skills","games",MemoryScope,"progress-v1.bin");
        progressGraph=null;
    }

    private ProgressGraph ReadProgress()
    {
        if(!File.Exists(progressFile)) return ProgressGraph.Empty(MemoryScope);
        using var stream=File.OpenRead(progressFile);
        if(stream.Length>ProgressGraph.MaxBytes) throw new InvalidDataException("Oversized progress graph.");
        byte[] bytes=new byte[stream.Length];
        stream.ReadExactly(bytes);
        return ProgressGraph.Open(bytes,MemoryScope,GameLongplayAction.Available(IsCd32));
    }

    private void PublishProgress(ProgressEdge edge)
    {
        var controls=GameLongplayAction.Available(IsCd32);
        Directory.CreateDirectory(Path.GetDirectoryName(progressFile!)!);
        using var lease=new FileStream(progressFile+".lock",FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
        var updated=ReadProgress().Remember(edge,controls);
        CopperScreenAtomicFile.Write(progressFile!,updated.Encode(controls),true);
        progressGraph=updated;
    }

    private static void ReplayTrace(LightweightA500Machine branch,ProgressEdge edge,CancellationToken cancel,
        DemonstrationStep[]? applied=null,Action? beforeLast=null)
    {
        if(SequenceStateDigest(branch)!=edge.From) throw new InvalidDataException("Progress anchor mismatch.");
        for(int i=0;i<edge.Trace.Length;i++)
        {
            var step=edge.Trace[i];
            if(i==edge.Trace.Length-1) beforeLast?.Invoke();
            var action=Hold(step.Input);
            int elapsed=0;
            GameLongplayAction.Apply(branch,action,()=>{cancel.ThrowIfCancellationRequested();Step(branch);elapsed++;});
            string picture=Digest(branch);
            if(picture!=step.Outcome || elapsed!=step.Input.Fields) throw new InvalidDataException("Progress trace mismatch.");
            if(applied!=null) applied[i]=new(new(action.Held(),elapsed,action.X,action.Y),picture);
        }
        if(SequenceStateDigest(branch)!=edge.To) throw new InvalidDataException("Progress endpoint mismatch.");
    }

    private void MarkProgress(byte[] state,int count)
    {
        progressStart=count;
        progressSnapshot=state;
        progressPrefix=RouteKey(History().Take(count));
    }

    private (ProgressEdge Edge,byte[] State,DemonstrationStep[]? Applied)? CaptureProgress(ProgressResult result,string evidence,
        ProgressReport? report,CancellationToken cancel)
    {
        if(!TracksProgress || Steps.Count==0) return null;
        if(progressStart>Steps.Count || progressStart>0 && progressPrefix!=RouteKey(History().Take(progressStart)))
        {
            progressStart=0;
            progressSnapshot=null;
        }
        if(Steps.Count-progressStart is <=0 or >4096) return null;
        var origin=progressSnapshot??_origin;
        using var state=SnapshotForTraining(_machine);
        var end=state.ToArray();
        using var stream=new MemoryStream(origin,false);
        using var branch=_machine.CreateStateCandidate(stream);
        static RouteReading? Read(int? n)=>n is int value ? new(value,false) : null;
        var edge=new ProgressEdge(Convert.ToHexString(SHA256.HashData(origin)),Convert.ToHexString(SHA256.HashData(end)),
            RoutePreference.Parse(Goal).Objective,evidence,result,History().Skip(progressStart).ToArray(),
            Read(report?.Score),Read(report?.Lives),Read(report?.Bonuses));
        if(edge.From==edge.To) return null;
        DemonstrationStep[]? applied=null;
#if COPPERPLAY_LESSONS
        if(lessons!=null && edge.Trace.Length<=LessonLibrary.MaxSteps &&
           (edge.Verified() || result==ProgressResult.Uncertain && report!=null))
            applied=new DemonstrationStep[edge.Trace.Length];
#endif
        if(edge.Verified() || report!=null) ReplayTrace(branch,edge,cancel,applied);
        PublishProgress(edge);
#if COPPERPLAY_LESSONS
        if(edge.Verified() && applied!=null) SaveLesson(edge,applied,cancel);
#endif
        return (edge,end,applied);
    }

    private ProgressReport? completionReport;
    internal void ObserveProgress(string status,ProgressReport? current,ProgressReport? prior,CancellationToken cancel)
    {
        if(!TracksProgress)
        {
#if COPPERPLAY_LESSONS
            if(status is "failed" or "retry") CheckLesson(true,status,cancel);
#endif
            return;
        }
        if(pendingProgress is {} p && prior!=null && prior.State==p.Report.State &&
            Steps.Count>=p.Count && RouteKey(History().Take(p.Count).TakeLast(p.Edge.Trace.Length))==RouteKey(p.Edge.Trace))
        {
            static RouteReading? Confirm(RouteReading? reading,int? value)=>
                reading!=null && reading.Value==value ? reading with {Confirmed=true} : reading;
            var edge=p.Edge with {Result=ProgressResult.Milestone,Score=Confirm(p.Edge.Score,prior.Score),
                Lives=Confirm(p.Edge.Lives,prior.Lives),Bonuses=Confirm(p.Edge.Bonuses,prior.Bonuses)};
            PublishProgress(edge);
#if COPPERPLAY_LESSONS
            if(p.Applied!=null) SaveLesson(edge,p.Applied,cancel);
#endif
            MarkProgress(p.Snapshot,p.Count);
        }
        pendingProgress=null;
        completionReport=status=="goal" ? current : null;
        if(status is "failed" or "retry" or "help" or "goal")
        {
#if COPPERPLAY_LESSONS
            if(status is "failed" or "retry") CheckLesson(true,status,cancel);
#endif
            CaptureProgress(status is "help" or "goal"?ProgressResult.Uncertain:ProgressResult.Failed,status,current,cancel);
            return;
        }
        if(current is {State.Length:>0} && !string.IsNullOrWhiteSpace(current.State) &&
            CaptureProgress(ProgressResult.Uncertain,current.State,current,cancel) is {} sample)
        {
            pendingProgress=(current,Preview(),sample.Edge,Steps.Count,sample.State,sample.Applied);

        }
    }

    internal void RecordCompletion(string evidence,ProgressReport? reading,CancellationToken cancel)
    {
#if COPPERPLAY_LESSONS
        if(!TracksProgress && ValidText(evidence,240)) CheckLesson(false,evidence,cancel);
#endif
        if(TracksProgress && ValidText(evidence,240))
        {
            static RouteReading? Check(int? original,int? second)=>original is int n ? new(n,n==second) : null;
            var report=completionReport;
            if(CaptureProgress(ProgressResult.Complete,evidence,report,cancel) is {} sample && report!=null)
                PublishProgress(sample.Edge with {Score=Check(report.Score,reading?.Score),Lives=Check(report.Lives,reading?.Lives),
                    Bonuses=Check(report.Bonuses,reading?.Bonuses)});
        }
    }

    internal string? FollowProgress(CancellationToken cancel)
    {
        if(!TracksProgress || Knowledge?.Practice!=false || Direct is not {Length:0} || Budget.Paused ||
           Budget.State?.Outstanding!=null || pendingProgress!=null) return null;
        var choice=Steps.Count==0 ? LongplayRouteChoice.Read(ChoiceFile) : null;
        if(!File.Exists(progressFile)) return choice==null ? null : StaleChoice;
        var graph=progressGraph??=ReadProgress();
        if(!graph.Edges.Any(e=>e.Verified())) return choice==null ? null : StaleChoice;
        var start=SequenceAnchor();
        // A reopened recording may already be standing at a verified milestone.
        if(Steps.Count>0 && progressStart!=Steps.Count && graph.Edges.Any(e=>e.Verified() && e.To==start))
        {
            using var restored=SnapshotForTraining(_machine);
            MarkProgress(restored.ToArray(),Steps.Count);
        }
        var path=choice==null ? graph.Plan(MemoryScope,start,Goal,MaxFields-Fields)
            : choice.Resolve(graph,start,Goal,MaxFields-Fields);
        if(path.Length==0) return choice==null ? null : StaleChoice;
        using var snapshot=SnapshotForTraining(_machine);
        using var branch=_machine.CreateStateCandidate(snapshot);
        try
        {
            foreach(var edge in path) ReplayTrace(branch,edge,cancel);
        }
        catch(InvalidDataException) { return choice==null ? null : StaleChoice; }
        if(SequenceAnchor()!=start || Budget.Paused) return null;
        foreach(var edge in path)
        {
            foreach(var step in edge.Trace)
            {
                cancel.ThrowIfCancellationRequested();
                QueueDirect([step.Input]);
                ExecuteDirect(default);
                if(Budget.Paused || Steps[^1].Picture!=step.Outcome) return "Route replay interrupted. Reassess.";
            }
            if(SequenceAnchor()!=edge.To) return "Route replay diverged. Reassess.";
        }
        using var end=SnapshotForTraining(_machine);
        MarkProgress(end.ToArray(),Steps.Count);
        if(choice!=null)
        {
            ConsumeChoice(choice);
            return "Selected route replayed. Paused at "+path[^1].Evidence;
        }
        return path[^1].Result==ProgressResult.Complete ? "Replayed verified completion." : MilestoneReplay;
    }
}
#endif
