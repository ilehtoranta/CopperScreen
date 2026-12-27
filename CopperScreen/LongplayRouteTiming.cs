#if COPPERPLAY_ROUTE_TIMING
using CopperPlay;
using CopperMod.Amiga.Lightweight;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace CopperScreen;

internal sealed partial class CopperScreenGameLongplay
{
    private readonly List<TimingEdit> sectionEdits=[];
    private sealed record SectionReplay(int Boundary,string Source,DemonstrationStep[] Recording,TimingEdit[] Edits,int Round)
    {
#if COPPERPLAY_TIMING_MEMORY
        internal Guid? PendingId {get;init;}
        internal TimingImprovement? Recall {get;init;}
#endif
    }
    private SectionReplay? pendingSection;
    internal TimingReview? LastSectionReview {get;private set;}

#if COPPERPLAY_TIMING_MEMORY
    private bool checkedTiming;
    private SectionTimingStore? TimingStore(int boundary)
    {
        if(knowledgePath==null || originId==null || boundary<=0 || Steps.Count<boundary ||
           boundaryState==null || Knowledge is not {Practice:true} || RetryPoint is not {} point ||
           point.Boundary!=boundary) return null;
        // The entire verified prefix disambiguates similar-looking handoffs.
        var key=System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(new
        {
            originId,Goal,point.Prerequisite,IsCd32,boundary,boundaryFields,
            route=RouteKey(History().Take(boundary))
        });
        return new(Path.GetDirectoryName(knowledgePath)!,Convert.ToHexString(SHA256.HashData(key)),
            Steps[boundary-1].Picture,IsCd32,MaxFields-boundaryFields);
    }

    private SectionReplay? RecallTiming(int boundary)
    {
        if(checkedTiming) return null;
        var memory=TimingStore(boundary)?.Read();
        var attempt=memory?.Pending ?? memory?.Best?.Attempt;
        if(attempt==null)
        {
            checkedTiming=true;
            return null;
        }
        return new(boundary,Steps[boundary-1].Picture,attempt.Recording,attempt.Edits,attempt.Round)
        {
            PendingId=memory!.Pending?.Id,
            Recall=memory.Pending==null ? memory.Best : null
        };
    }
#endif

    internal void RememberSectionEdit(TimingEdit edit)
    {
#if COPPERPLAY_TIMING_MEMORY
        if(Budget.Paused || Faulted || Knowledge is not {Practice:true} || RetryPoint is not {} point ||
           edit.Step!=Steps.Count-point.Boundary || Steps.Count==0 || Steps[^1].Picture!=edit.Source) return;
        if(TimingStore(point.Boundary) is {} store)
        {
            string key=RouteKey(History().Skip(point.Boundary));
            if(store.Update(m=>{m.Remember(key,edit);return true;})) return;
        }
#endif
        sectionEdits.Add(edit);
    }

    private void PrepareSectionReview(int boundary)
    {
        pendingSection=null;
        LastSectionReview=null;
#if COPPERPLAY_TIMING_MEMORY
        checkedTiming=true;
#endif
        if(SupportsTrials && boundary>0 && Fields-boundaryFields>=120 &&
           Steps.Skip(boundary).All(s=>s.Swap==null && s.Action.ValidHeld(IsCd32)))
        {
            var recording=History().Skip(boundary).ToArray();
            string source=Steps[boundary-1].Picture;
            pendingSection=new(boundary,source,recording,sectionEdits.ToArray(),RetryPoint!.Attempts.Length);
#if COPPERPLAY_TIMING_MEMORY
            if(TimingStore(boundary) is {} store)
            {
                TimingAttempt? attempt=null;
                bool saved=store.Update(m=>
                {
                    string Prefix(int i)=>RouteKey(recording.Take(i));
                    foreach(var edit in sectionEdits) m.Remember(Prefix(edit.Step),edit);
                    attempt=m.Begin(source,recording,Prefix);
                    return true;
                });
                if(saved && attempt!=null)
                    pendingSection=new(boundary,source,recording,attempt.Edits,attempt.Round){PendingId=attempt.Id};
            }
#endif
        }
        sectionEdits.Clear();
    }

    // Only the retry has permission to rewind. Every comparison here is on a
    // disposable machine. The active machine follows at most the changed prefix.
    internal bool PractiseSectionTiming(CancellationToken cancel)
    {
        if(boundaryState==null || Budget.Paused || Budget.State?.Outstanding!=null || Faulted || !SupportsTrials ||
           Knowledge is not {Practice:true,Pending:null,Reviewing:false,Recovery:null,Refinement:null} ||
           Direct is not {Length:0} || RetryPoint is not {} point || Steps.Count<point.Boundary) return false;
#if COPPERPLAY_TIMING_MEMORY
        pendingSection??=RecallTiming(point.Boundary);
#endif
        if(pendingSection is not {} retry) return false;
        int offset=Steps.Count-retry.Boundary;
        if(point.Boundary!=retry.Boundary || Steps[retry.Boundary-1].Picture!=retry.Source ||
           Digest(_machine)!=Steps[^1].Picture) return false;

        var result=ReviewSection(boundaryState,retry.Source,retry.Recording,retry.Edits,
            retry.Round,cancel,out var confirmed,allowStale:true);
        if(Budget.Paused || Faulted) return false;
        cancel.ThrowIfCancellationRequested();
#if COPPERPLAY_TIMING_MEMORY
        if(retry.Recall!=null && !retry.Recall.Reproduced(result)) result=null;
        if(retry.PendingId is {} id && TimingStore(retry.Boundary) is {} store &&
           !store.Update(m=>m.Complete(id,result))) result=null;
        checkedTiming=true;
#endif
        pendingSection=null;
        LastSectionReview=result;
        if(result is not {Confirmed:true} || confirmed==null) return false;
        int prefix=ChangedPrefix(retry.Recording.Select(s=>s.Input).ToArray(),result.Inputs);
        // A resumed practice journal may already contain part of this gain.
        // Never repeat those inputs or steer a divergent attempt back onto it.
        if(offset>=prefix) return false;
        for(int i=0;i<offset;i++)
        {
            var step=Steps[retry.Boundary+i];
            if(step.Action!=Hold(result.Inputs[i]) || step.Picture!=confirmed[i]) return false;
        }
        for(int i=offset;i<prefix;i++)
        {
            cancel.ThrowIfCancellationRequested();
            if(Budget.Paused) break;
            QueueDirect([result.Inputs[i]]);
            ExecuteDirect(default);
            if(Steps[^1].Picture!=confirmed[i]) throw new InvalidDataException("Section rehearsal diverged.");
        }
        return true;
    }

    // Leave the entire unchanged suffix (including the reported failure)
    // to the next decision. Compare held sets at field resolution, since
    // RouteTiming can split and coalesce the original decisions.
    internal static int ChangedPrefix(InputSegment[] original,InputSegment[] plan)
    {
        int step=0,left=original[0].Fields,through=0;
        for(int i=0;i<plan.Length;i++)
        {
            int remaining=plan[i].Fields;
            while(remaining>0)
            {
                if(!DemonstrationPolicy.Same(original[step],plan[i])) through=i+1;
                int n=Math.Min(left,remaining);
                remaining-=n;
                left-=n;
                if(left==0 && ++step<original.Length) left=original[step].Fields;
            }
        }
        return through;
    }

    // Reconstruct the verified boundary without resuming the journal's
    // budget, changing shared knowledge or invoking a reasoning provider.
    internal TimingReview? ReviewRecording(GameLongplayCheckpoint recording,int boundary,TimingEdit[] edits,
        CancellationToken cancel)
    {
        var steps=recording.Journal.Steps;
        if(!_origin.SequenceEqual(recording.Origin) || boundary<=0 || boundary>=steps.Length ||
           steps.Any(s=>s.Swap!=null || !s.Action.ValidHeld(IsCd32)) ||
           edits.Any(e=>e==null || e.Step<boundary || e.Step>=steps.Length || steps[e.Step-1].Picture!=e.Source))
            throw new InvalidDataException("Mismatched timing recording or source.");
        using var origin=new MemoryStream(_origin,false);
        using var branch=_machine.CreateStateCandidate(origin);
        foreach(var step in steps.Take(boundary))
        {
            GameLongplayAction.Apply(branch,step.Action,()=>{cancel.ThrowIfCancellationRequested();Step(branch);});
            if(Digest(branch)!=step.Picture) throw new InvalidDataException("Recording prefix diverged.");
        }
        using var snapshot=SnapshotForTraining(branch);
        var section=steps.Skip(boundary).Select(s=>new DemonstrationStep(
            new(s.Action.Held(),s.Action.Frames,s.Action.X,s.Action.Y),s.Picture)).ToArray();
        return ReviewSection(snapshot.ToArray(),steps[boundary-1].Picture,section,
            edits.Select(e=>e with {Step=e.Step-boundary}).ToArray(),0,cancel,out _);
    }

    private TimingReview? ReviewSection(byte[] state,string source,DemonstrationStep[] section,
        TimingEdit[] edits,int round,CancellationToken cancel,out string[]? confirmed,bool allowStale=false)
    {
        confirmed=null;
        int fields=section.Sum(s=>s.Input.Fields);
        if(fields<120 || fields>MaxFields) return null;
        var route=section.Select((s,i)=>new TimingStep(i==0 ? source : section[i-1].Outcome,s.Input)).ToArray();
        int count=Math.Clamp(fields/8,16,384);
        var times=Enumerable.Range(0,count+1).Select(i=>i*fields/count).ToArray();
        var menu=GameLongplayAction.Available(IsCd32);
        SectionPace? metric=null;
        string[]? pictures=null;
        bool first=true;
        TimingOutcome? Run(InputSegment[] actions,bool confirmation)
        {
            if(Budget.Paused || Faulted) return null;
            using var start=new MemoryStream(state,false);
            using var branch=_machine.CreateStateCandidate(start);
            if(Digest(branch)!=source) throw new InvalidDataException("Section anchor mismatch.");
            var reader=new PaceReader();
            var samples=new PaceObservation[times.Length];
            using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            int next=0,elapsed=0;
            var pixels=new int[Width*Height];
            void Observe()
            {
                CopyPicture(branch,pixels);
                hash.AppendData(MemoryMarshal.AsBytes(pixels.AsSpan()));
                samples[next++]=new(SensoryInput.Encode(pixels,Width,Height),reader.Read(pixels,Width))
                    {View=RouteProgress.Encode(pixels,Width,Height)};
            }
            Observe();
            if(confirmation) pictures=new string[actions.Length];
            for(int i=0;i<actions.Length;i++)
            {
                if(Budget.Paused || Faulted) return null;
                var action=Hold(actions[i]);
                if(!action.ValidHeld(IsCd32)) return null;
                GameLongplayAction.Apply(branch,action,()=>
                {
                    cancel.ThrowIfCancellationRequested();
                    Step(branch);
                    if(++elapsed==times[next]) Observe();
                });
                if(first && Digest(branch)!=section[i].Outcome)
                {
                    if(allowStale) return null;
                    throw new InvalidDataException($"Section diverged at input {i}.");
                }
                if(confirmation) pictures![i]=Digest(branch);
            }
            if(first)
            {
                metric=SectionPace.Learn(times,samples);
                first=false;
            }
            // All trials start beyond the same verified prerequisite. No
            // milestone is inferred from a gauge, score or final image.
            return metric?.Score(samples) is double value
                ? new(elapsed,0,value,Convert.ToHexString(hash.GetHashAndReset())) : null;
        }

        IEnumerable<TimingEdit> Candidates()
        {
            // Reserve real downstream observations. Never replay a known
            // failing tail on the active machine to chase a local gain.
            int limit=fields-Math.Min(InputMacro.MaxDuration,fields/8);
            var starts=new int[route.Length];
            for(int i=1;i<starts.Length;i++) starts[i]=starts[i-1]+route[i-1].Input.Fields;
            bool Eligible(TimingEdit edit)=>edit.Step>=0 && edit.Step<route.Length &&
                edit.Source==route[edit.Step].Source && InputMacro.Valid(edit.Plan,menu,InputMacro.MaxSegments,limit-starts[edit.Step]) &&
                edit.Plan.All(p=>Hold(p).ValidHeld(IsCd32));
            var supplied=edits.Where(Eligible).Take(12).ToArray();
            // Search observes the reference before it enumerates this iterator.
            if(supplied.Length>0)
                foreach(var edit in supplied) yield return edit;
            else if(metric!=null)
                foreach(var edit in metric.Alternatives(route,Math.Max(0,round)).Where(Eligible)) yield return edit;
        }
        var review=RouteTiming.Search(route,Candidates(),p=>Run(p,false),p=>Run(p,true),cancel);
        if(review is {Confirmed:true}) confirmed=pictures;
        return review;
    }
}
#endif
