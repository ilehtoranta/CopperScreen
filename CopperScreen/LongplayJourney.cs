using CopperPlay;
using CopperMod.Amiga.Lightweight;
using System.Text.Json;

namespace CopperScreen;

internal sealed partial class CopperScreenGameLongplay
{
    internal sealed record Stretch(string Scope,string Boundary,string Source,string Peer,int Round,
        int Support,int Lead,DemonstrationStep[] Steps)
    {
        public int CrossingField {get;init;}
    }
    internal Stretch? LastStretch {get;private set;}
    internal int JourneyTrials {get;private set;}

    private string StretchPath(string boundary,string scope)=>Path.Combine(
        Path.GetDirectoryName(knowledgePath!)!,boundary+"."+scope+".stretch.json");

    private Stretch ReadStretch(string file,string boundary)
    {
        if(new FileInfo(file).Length>256*1024) throw new InvalidDataException("Oversized journey.");
        var s=JsonSerializer.Deserialize<Stretch>(File.ReadAllBytes(file));
        static bool Hash(string? id)=>id is {Length:64} && id.All(Uri.IsHexDigit);
        if(s==null || s.Boundary!=boundary || !Hash(s.Source) || !Hash(s.Peer) || !Hash(s.Scope) ||
           s.Round is <0 or >1000000 || s.Support<4 || s.Lead<12 ||
           s.Steps is not {Length:>=4 and <=PartialProgress.Samples} ||
           s.Steps.Any(p=>p?.Input is not {X:0,Y:0} || !Hash(p.Outcome) ||
               !InputMacro.Valid([p.Input],GameLongplayAction.Available(IsCd32),1,InputMacro.MaxDuration) ||
               !Hold(p.Input).ValidHeld(IsCd32)) || s.CrossingField<0 || s.CrossingField>s.Steps.Sum(x=>x.Input.Fields)) throw new InvalidDataException("Invalid journey.");
        return s;
    }

    private string BoundaryKey(PerformanceMemory route)=>RouteKey(route.Steps.Prepend(
        new(new([],1,0,0),originId+"|"+route.Objective)));

#if COPPERPLAY_SECTION_SEARCH
    internal SectionSearchResult SearchSection(MemoryStream state,InputSegment[] plan,int editable,int round,CancellationToken cancel)
    {
#if COPPERPLAY_SECTION_PILOT
        PaceObservation[] Sample(InputSegment[] inputs,int[] times,SectionPilot? pilot)
#else
        PaceObservation[] Sample(InputSegment[] inputs,int[] times)
#endif
        {
            var reader=new PaceReader();
            List<Indicator[]> bars=[];
            Action<int,IReadOnlyList<double[]>,LightweightA500Machine>? beforeHold=null;
#if COPPERPLAY_SECTION_PILOT
#if COPPERPLAY_ADJUSTMENT_MEMORY
            if(pilot!=null) beforeHold=(i,seen,branch)=>
            {
                MemoryStream? anchor=null;
                PaceObservation[] Compare(InputSegment[] plan,int[] deadlines)
                {
                    anchor??=SnapshotForTraining(branch);
                    var isolated=new PaceReader();
                    List<Indicator[]> readings=[];
                    var frames=Simulate(anchor,plan,deadlines,cancel,null,
                        pixels=>readings.Add(isolated.Read(pixels,Width)));
                    JourneyTrials++;
                    return frames.Zip(readings,(image,indicators)=>new PaceObservation(image,indicators)).ToArray();
                }
                try { pilot.BeforeHold(inputs,i,seen,bars,Compare); }
                finally { anchor?.Dispose(); }
            };
#else
            if(pilot!=null) beforeHold=(i,seen,_)=>pilot.BeforeHold(inputs,i,seen,bars);
#endif
#endif
#if COPPERPLAY_ROUTE_PROGRESS
            List<byte[]> views=[];
            var images=Simulate(state,inputs,times,cancel,null,pixels=>
            {
                bars.Add(reader.Read(pixels,Width));
                views.Add(RouteProgress.Encode(pixels,Width,Height));
            },beforeHold);
            JourneyTrials++;
            return images.Select((image,i)=>new PaceObservation(image,bars[i]) {View=views[i]}).ToArray();
#else
            var images=Simulate(state,inputs,times,cancel,null,pixels=>bars.Add(reader.Read(pixels,Width)),beforeHold);
            JourneyTrials++;
            return images.Zip(bars,(image,indicators)=>new PaceObservation(image,indicators)).ToArray();
#endif
        }
#if COPPERPLAY_ADJUSTMENT_MEMORY
        var learning=Knowledge is {Practice:true} && !Budget.Paused
            ? new AdjustmentSession(PaceScope(),trajectories.Adjustments)
#if COPPERPLAY_SECTION_CREDIT
                {SectionWide=true}
#endif
            : null;
        var result=SectionSearch.Explore(plan,editable,round,Sample,cancel,learning);
        cancel.ThrowIfCancellationRequested();
#if COPPERPLAY_EXTENDED_SEARCH
        if(learning!=null && result.Winner==null && !Budget.Paused)
        {
            int room=MaxFields-Fields-plan.Sum(a=>a.Fields);
#if COPPERPLAY_CONTINUATION_EVIDENCE
            PaceObservation[] Probe(InputSegment[] inputs,int[] times)
            {
                var reader=new PaceReader();
                List<Indicator[]> bars=[];
                List<byte[]> views=[],alternate=[];
                var images=Simulate(state,inputs,times,cancel,observe:pixels=>
                {
                    views.Add(RouteProgress.Encode(pixels,Width,Height));
                    var numbers=LongplayNumbers.Read(pixels,Width,Height)
                        .Select(n=>new Indicator("number",n.X,n.Y,n.Width,n.Height,n.Value));
                    bars.Add([..reader.Read(pixels,Width),..numbers]);
                },sampled:(count,machine)=>
                {
                    if(count!=times.Length-5) return;
                    // Fork after the observed field. Replay only the last five
                    // intervals, preserving every subsequent input boundary.
                    using var fork=SnapshotForTraining(machine);
                    int start=times[count-1],end=0;
                    List<InputSegment> changes=[];
                    foreach(var input in inputs)
                    {
                        end+=input.Fields;
                        if(end<=start) continue;
                        var other=plan.Take(editable).FirstOrDefault(a=>!DemonstrationPolicy.Same(a,input));
                        if(other==null) return;
                        changes.Add(other with {Fields=Math.Min(input.Fields,end-start)});
                    }
                    Simulate(fork,changes.ToArray(),times[count..].Select(t=>t-start).ToArray(),cancel,
                        observe:p=>alternate.Add(RouteProgress.Encode(p,Width,Height)));
                    JourneyTrials++;
                });
                JourneyTrials++;
                return images.Select((image,i)=>new PaceObservation(image,bars[i])
                {
                    View=views[i],AlternateView=i<images.Length-alternate.Count ? null : alternate[i-images.Length+alternate.Count]
                }).ToArray();
            }
            var extension=ExtendedSearch.Explore(plan,editable,round,room,Probe,cancel);
#else
            var extension=ExtendedSearch.Explore(plan,editable,round,room,(p,t)=>Sample(p,t,null),cancel);
#endif
            result=result with {Extension=extension};
        }
#endif
        if(learning?.Pending.Count>0 && trajectoryPath!=null && !Budget.Paused)
        {
            using var lease=new FileStream(trajectoryPath+".lock",FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
            var shared=ReadTrajectories(null);
            bool changed=false;
            foreach(var lesson in learning.Pending) changed|=shared.Adjustments.Learn(lesson);
            if(changed) CopperScreenAtomicFile.Write(trajectoryPath,JsonSerializer.SerializeToUtf8Bytes(shared),true);
            foreach(var lesson in learning.Pending) trajectories.Adjustments.Learn(lesson);
            PinTrajectories();
        }
        return result;
#elif COPPERPLAY_SECTION_PILOT
        return SectionSearch.Explore(plan,editable,round,Sample,cancel);
#else
        return SectionSearch.Optimize(plan,editable,round,Sample,cancel);
#endif
    }
#endif

    private Stretch? PractiseJourney(Frontier leader,Stretch? saved,string boundary,CancellationToken cancel)
    {
        if(leader.Fields>MaxFields-Fields) return null;
        using var state=new MemoryStream();
        _machine.SaveLongplayState(state);
        if(state.Length>MaxOriginBytes) throw new InvalidDataException("Oversized journey snapshot.");
        string initial=Digest(_machine);
        var original=leader.Path.SkipLast(1).Select(a=>a.Input).ToArray();
        bool same=saved!=null && saved.Source==leader.Source && saved.Steps.Length==original.Length;
        var plan=same ? saved!.Steps.Select(s=>s.Input).ToArray() : original;
        int round=same ? saved!.Round : 0;
        DemonstrationStep[]? winner=null;
        int best=int.MaxValue;
        List<MotionEstimate>? referenceMotion=null;
        InputSegment[]? improved=null;
        IEnumerable<InputSegment[]> proposals=new[]{plan}.Concat(Journey.Experiments(plan,round));
#if COPPERPLAY_SECTION_SEARCH
        var route=trajectories.Progress.Runs.FirstOrDefault(r=>r.Section==PaceScope() && r.Id==leader.Source);
        if(route!=null)
        {
            // Leaders already exclude sparse runs. Score the recorded continuation
            // as well, but never commit any inputs past the supported handoff.
            InputSegment[] full=[..plan,..route.Anchors.Skip(plan.Length).Select(a=>a.Input)];
            if(full.Sum(a=>a.Fields)<=MaxFields-Fields)
            {
                var result=SearchSection(state,full,plan.Length,round,cancel);
#if COPPERPLAY_CHECKPOINT_CROSSING
                if(result.Extension is {} extension &&
                   LearnCrossing(state,full.Sum(a=>a.Fields),extension,cancel) is {} learned)
                    return new(PaceScope(),boundary,leader.Source,leader.Peer,(round+1)%1000000,
                        leader.Support,leader.Lead,learned.Steps) {CrossingField=learned.Crossing.Confirmed};
#endif
                if(result.Winner!=null)
                {
                    improved=result.Plan[..plan.Length];
                    proposals=new[]{plan,improved};
                }
#if COPPERPLAY_EXTENDED_SEARCH
                else if(result.Extension?.Winner is {} detour)
                {
                    // The tail is practice evidence. Recheck only the supported
                    // prefix against the host's handoff and momentum constraints.
                    improved=detour.Plan[..plan.Length];
                    proposals=new[]{plan,improved};
                }
#endif
                else if(result.Trials.Length>0) proposals=new[]{plan};
            }
        }
#endif
        foreach(var trial in proposals)
        {
            cancel.ThrowIfCancellationRequested();
            state.Position=0;
            using var branch=_machine.CreateStateCandidate(state);
            if(Digest(branch)!=initial) throw new InvalidDataException("Journey anchor mismatch.");
            List<double[]> images=[];
            List<DemonstrationStep> history=[];
            List<MotionEstimate> motion=[];
            foreach(var input in trial)
            {
                if(history.Count>=trial.Length-4) motion.Add(MeasureHold(branch,input,cancel));
                else GameLongplayAction.Apply(branch,Hold(input),()=>{cancel.ThrowIfCancellationRequested();Step(branch);});
                images.Add(SensoryInput.Encode(Picture(branch,Width,Height),Width,Height));
                history.Add(new(input,Digest(branch)));
            }
            JourneyTrials++;
            int elapsed=trial.Sum(p=>p.Fields);
            referenceMotion??=motion;
            if(elapsed>best || elapsed==best && trial!=improved || !Journey.Tracks(leader.Path,images) ||
               Journey.MomentumLoss(referenceMotion,motion)>.20) continue;
            best=elapsed;
            winner=history.ToArray();
        }
        if(winner==null) return null;
        return new(PaceScope(),boundary,leader.Source,leader.Peer,(round+1)%1000000,
            leader.Support,leader.Lead,winner);
    }

    internal Stretch StoreStretch(string file,Stretch candidate)
    {
        using var lease=new FileStream(file+".lock",FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
        if(File.Exists(file))
        {
            var saved=ReadStretch(file,candidate.Boundary);
            if(saved.Scope!=candidate.Scope) throw new InvalidDataException("Wrong journey scope.");
            bool replace=saved.CrossingField>0 || candidate.CrossingField>0
                ? candidate.CrossingField>0 && (saved.CrossingField==0 || candidate.CrossingField<saved.CrossingField)
                : saved.Source==candidate.Source && saved.Steps.Length==candidate.Steps.Length
                    ? candidate.Steps.Sum(x=>x.Input.Fields)<=saved.Steps.Sum(x=>x.Input.Fields)
                    : candidate.Lead*Math.Min(12,candidate.Support)>saved.Lead*Math.Min(12,saved.Support);
            if(!replace) return saved;
        }
        CopperScreenAtomicFile.Write(file,JsonSerializer.SerializeToUtf8Bytes(candidate),true);
        return candidate;
    }

    // Only practice can branch. A forward performance follows the exact
    // observed prefix and hands control back at the first mismatch or frontier.
    internal bool FollowJourney(CancellationToken cancel)
    {
        if(Knowledge is not {Section:{} section,Pending:null,Refinement:null,Reviewing:false} k ||
           prerequisite==null || demonstration!=null || Direct is not {Length:0} ||
           Budget.Paused || Budget.State?.Outstanding!=null || Steps.Count<section.Boundary ||
           section.Attempts.Length!=0 || !prerequisite.Matches(originId!,section.Prerequisite,
               History().Take(section.Boundary))) return false;
        int offset=Steps.Count-section.Boundary;
        string scope=PaceScope(),boundary=BoundaryKey(prerequisite),file=StretchPath(boundary,scope);
        var stretch=File.Exists(file) ? ReadStretch(file,boundary) : null;
        if(stretch!=null && stretch.Scope!=scope) throw new InvalidDataException("Wrong journey scope.");
        if(offset==0 && k.Practice && SupportsTrials && stretch is not {CrossingField:>0} &&
           Journey.Best(trajectories.Progress.Runs,scope,Features()) is {} leader)
        {
            var candidate=PractiseJourney(leader,stretch,boundary,cancel);
            if(candidate!=null)
            {
                stretch=StoreStretch(file,candidate);
            }
        }
        if(stretch==null || offset>=stretch.Steps.Length ||
           Fields+stretch.Steps.Skip(offset).Sum(s=>s.Input.Fields)>MaxFields ||
           !new PerformanceMemory(originId!,Goal,"partial",stretch.Steps)
               .Matches(originId!,Goal,History().Skip(section.Boundary))) return false;
        LastStretch=stretch;
        foreach(var s in stretch.Steps.Skip(offset))
        {
            cancel.ThrowIfCancellationRequested();
            if(Budget.Paused) break;
            QueueDirect([s.Input]);
            ExecuteDirect(default);
            if(Steps[^1].Picture!=s.Outcome) break;
        }
        return true;
    }

    // Evaluate the entry to a previously learned continuation on the same
    // private branch. This does not append future inputs to the goal recording.
    private Stretch? Continuation(PerformanceMemory route)
    {
        string key=BoundaryKey(route);
        return Directory.EnumerateFiles(Path.GetDirectoryName(knowledgePath!)!,key+".*.stretch.json")
            .Order(StringComparer.Ordinal).Take(12).Select(f=>ReadStretch(f,key))
            .MaxBy(s=>s.Support);
    }

    internal int ContinuationTrials {get;private set;}
    private static MotionEstimate MeasureHold(LightweightA500Machine machine,InputSegment input,CancellationToken cancel)
    {
        int interval=Math.Min(3,input.Fields/2),remaining=input.Fields;
        int[]? first=null,middle=null;
        GameLongplayAction.Apply(machine,Hold(input),()=>
        {
            cancel.ThrowIfCancellationRequested();
            if(remaining==2*interval) first=Picture(machine,320,200);
            if(remaining==interval) middle=Picture(machine,320,200);
            Step(machine);
            remaining--;
        });
        return interval==0 ? new MotionEstimate(0,0,0,0,0) :
            PredictiveControl.Measure(first!,middle!,Picture(machine,320,200),320,interval).Summary();
    }

    private sealed record ExitSample(double[][] Pictures,List<MotionEstimate> Motion);
    private ExitSample ExitTrace(LightweightA500Machine machine,Stretch continuation,bool reference,CancellationToken cancel)
    {
        List<double[]> pictures=[];
        List<MotionEstimate> motion=[];
        ContinuationTrials++;
        int fields=0;
        foreach(var s in continuation.Steps.Take(12))
        {
            motion.Add(MeasureHold(machine,s.Input,cancel));
            if(reference && Digest(machine)!=s.Outcome) throw new InvalidDataException("Stale continuation.");
            pictures.Add(SensoryInput.Encode(Picture(machine,Width,Height),Width,Height));
            fields+=s.Input.Fields;
            if(fields>=180) break;
        }
        return new(pictures.ToArray(),motion);
    }
}
