using CopperPlay;

namespace CopperScreen;

internal sealed partial class CopperScreenGameLongplay
{
    private PerformanceMemory? prerequisite;
    private bool recallingBoundary;
    private byte[]? boundaryState,boundaryBefore;
    private int boundaryFields;
    internal byte[]? BoundaryImage {get;private set;}

    private void CaptureBoundary()
    {
        if(Knowledge is {Practice:false})
        {
            BoundaryImage=Preview();
            ResetTransitions();
            return;
        }
        using var buffer=new MemoryStream();
        _machine.SaveLongplayState(buffer);
        if(buffer.Length>MaxOriginBytes) throw new InvalidDataException("Practice state too large.");
        boundaryState=buffer.ToArray();
        boundaryBefore=_beforeMove;
        BoundaryImage=Preview();
        boundaryFields=Fields;
        ResetTransitions();
    }

    private void RestoreSection(string scope,CheckpointSkill section)
    {
        if(BoundaryImage==null || Knowledge!.Practice && (boundaryState==null || !SupportsTrials)) throw new InvalidDataException("Missing practice state.");
        demonstration=null;
        LoadPerformance(scope,section.Prerequisite);
        if(demonstration==null || demonstration.Steps.Length!=section.Boundary ||
            !demonstration.Matches(scope,section.Prerequisite,History().Take(section.Boundary)))
            LoadPerformance(scope,section.Prerequisite,RouteKey(History().Take(section.Boundary)));
        if(demonstration==null || demonstration.Steps.Length!=section.Boundary ||
            !demonstration.Matches(scope,section.Prerequisite,History().Take(section.Boundary)))
            throw new InvalidDataException("The verified prerequisite has changed.");
        prerequisite=demonstration;
        demonstration=null;
        LoadPerformance(scope);
    }

    internal void StartSection(string objective,CancellationToken cancel,string? prior=null)
    {
        string previous=prior??Goal;
        if(Knowledge is not {Section:null} || Steps.Count!=0 || Knowledge.Practice && !SupportsTrials ||
            knowledgePath==null || previous==objective || !ValidText(previous,700) || !ValidText(objective,700))
            throw new InvalidOperationException("Expected a fresh practice session with a distinct objective.");
        var scope=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(_origin));
        demonstration=null;
        LoadPerformance(scope,previous);
        if(demonstration==null || demonstration.Duration()>=MaxFields ||
            demonstration.Earlier?.Any(b=>b.Objective==objective)==true)
            throw new InvalidDataException("Missing or full prerequisite.");
        // Do not publish a half-recalled prefix as a new practice checkpoint.
        StartDirect();
        var save=Budget.Changed;
        Budget.Changed=null;
        try
        {
            Goal=previous;
            recallingBoundary=true;
            try { FollowPerformance(true,cancel); }
            finally { recallingBoundary=false; }
            if(demonstration==null || Steps.Count!=demonstration.Steps.Length || Fields>=MaxFields ||
                !demonstration.Matches(scope,Goal,History()))
                throw new InvalidDataException("Prerequisite did not replay exactly.");
            CaptureBoundary();
            prerequisite=demonstration;
            Knowledge=Knowledge with {Section=new(Goal,Steps.Count,[]),TrajectoryStart=Steps.Count};
            Goal=objective;
            demonstration=null;
            LoadPerformance(scope);
        }
        catch { Faulted=true; throw; }
        finally { Budget.Changed=save; }
        save?.Invoke();
    }

    private CheckpointSkill? RetryPoint=>Knowledge?.SetupAttempts is {} attempts && TimeTrial
        ? new(Goal,Knowledge.TrajectoryStart,attempts) : prerequisite==null ? null : Knowledge?.Section;

    internal bool CanRetry=>Knowledge is {Practice:true,Pending:null,Reviewing:false,Recovery:null} &&
        RetryPoint is {} section && boundaryState!=null && Steps.Count>section.Boundary &&
        Direct is {Length:0} && !Budget.Paused;

    internal void RetrySection()
    {
        if(!CanRetry || boundaryState==null) throw new InvalidOperationException("No retryable practice section.");
        var section=RetryPoint!;
        var next=section.Retry(History().Skip(section.Boundary).ToArray());
        using var buffer=new MemoryStream(boundaryState,false);
        var candidate=_machine.CreateStateCandidate(buffer);
        if(Digest(candidate)!=Steps[section.Boundary-1].Picture)
        {
            candidate.Dispose();
            throw new InvalidDataException("Practice checkpoint mismatch.");
        }
        try
        {
            LearnOutcome(false);
#if COPPERPLAY_ROUTE_TIMING
            PrepareSectionReview(section.Boundary);
#endif
        }
        catch { candidate.Dispose(); throw; }
        ResetTransitions();
        _machine.Dispose();
        _machine=candidate;
        _steps.RemoveRange(section.Boundary,Steps.Count-section.Boundary);
        _videoAttempts = _videoAttempts.Restart(Fields - boundaryFields);
        Fields=boundaryFields;
        _beforeMove=boundaryBefore;
        Knowledge=Knowledge!.SetupAttempts!=null
            ? Knowledge with {SetupAttempts=next.Attempts,SearchTail=null,Refinement=null}
            : Knowledge with {Section=next,SearchTail=null,Refinement=null};
    }

    private PerformanceMemory ValidateExtension(string evidence,CancellationToken cancel)
    {
        var route=Knowledge!.Section!.Extend(prerequisite!,originId!,Goal,History().ToArray(),evidence);
        // A forward recording has already executed this exact path without retries.
        if(Knowledge.Practice) VerifyReplay(cancel);
        return route;
    }

    internal void VerifyReplay(CancellationToken cancel)
    {
        using var source=new MemoryStream(_origin,false);
        using var replay=_machine.CreateStateCandidate(source);
        foreach(var step in Steps)
        {
            GameLongplayAction.Apply(replay,step.Action,()=>{cancel.ThrowIfCancellationRequested(); Step(replay);});
            if(Digest(replay)!=step.Picture) throw new InvalidDataException("Combined performance diverged.");
        }
    }
}
