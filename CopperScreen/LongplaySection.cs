using CopperPlay;

namespace CopperScreen;

internal sealed partial class CopperScreenGameLongplay
{
    private PerformanceMemory? prerequisite;
    private byte[]? boundaryState,boundaryBefore;
    private int boundaryFields;
    internal byte[]? BoundaryImage {get;private set;}

    private void CaptureBoundary()
    {
        using var buffer=new MemoryStream();
        _machine.SaveLongplayState(buffer);
        if(buffer.Length>MaxOriginBytes) throw new InvalidDataException("Practice state too large.");
        boundaryState=buffer.ToArray();
        boundaryBefore=_beforeMove;
        BoundaryImage=Preview();
        boundaryFields=Fields;
    }

    private void RestoreSection(string scope,CheckpointSkill section)
    {
        if(boundaryState==null || !SupportsTrials) throw new InvalidDataException("Missing practice state.");
        demonstration=null;
        LoadPerformance(scope,section.Prerequisite);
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
        if(Knowledge is not {Practice:true,Section:null} || Steps.Count!=0 || !SupportsTrials ||
            knowledgePath==null || previous==objective || !ValidText(previous,700) || !ValidText(objective,700))
            throw new InvalidOperationException("Expected a fresh practice session with a distinct objective.");
        var scope=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(_origin));
        LoadPerformance(scope,previous);
        if(demonstration==null || demonstration.Steps.Length>=MaxDirectSteps)
            throw new InvalidDataException("Missing or full prerequisite.");
        // Do not publish a half-recalled prefix as a new practice checkpoint.
        StartDirect();
        var save=Budget.Changed;
        Budget.Changed=null;
        try
        {
            Goal=previous;
            FollowPerformance(true,cancel);
            if(demonstration==null || Steps.Count!=demonstration.Steps.Length || Fields>=MaxFields ||
                !demonstration.Matches(scope,Goal,History()))
                throw new InvalidDataException("Prerequisite did not replay exactly.");
            CaptureBoundary();
            prerequisite=demonstration;
            Knowledge=Knowledge with {Section=new(Goal,Steps.Count,[])};
            Goal=objective;
            demonstration=null;
            LoadPerformance(scope);
        }
        catch { Faulted=true; throw; }
        finally { Budget.Changed=save; }
        save?.Invoke();
    }

    internal bool CanRetry=>Knowledge is {Practice:true,Section:{} section,Pending:null,Reviewing:false} &&
        Steps.Count>section.Boundary && Direct is {Length:0} && !Budget.Paused && prerequisite!=null;

    internal void RetrySection()
    {
        if(!CanRetry || boundaryState==null) throw new InvalidOperationException("No retryable practice section.");
        var section=Knowledge!.Section!;
        var next=section.Retry(History().Skip(section.Boundary).ToArray());
        using var buffer=new MemoryStream(boundaryState,false);
        var candidate=_machine.CreateStateCandidate(buffer);
        if(Digest(candidate)!=Steps[section.Boundary-1].Picture)
        {
            candidate.Dispose();
            throw new InvalidDataException("Practice checkpoint mismatch.");
        }
        _machine.Dispose();
        _machine=candidate;
        _steps.RemoveRange(section.Boundary,Steps.Count-section.Boundary);
        Fields=boundaryFields;
        _beforeMove=boundaryBefore;
        Knowledge=Knowledge with {Section=next};
    }

    private PerformanceMemory ValidateExtension(string evidence,CancellationToken cancel)
    {
        var route=Knowledge!.Section!.Extend(prerequisite!,originId!,Goal,History().ToArray(),evidence);
        using var source=new MemoryStream(_origin,false);
        using var replay=_machine.CreateStateCandidate(source);
        foreach(var step in Steps)
        {
            GameLongplayAction.Apply(replay,step.Action,()=>{cancel.ThrowIfCancellationRequested(); Step(replay);});
            if(Digest(replay)!=step.Picture) throw new InvalidDataException("Combined performance diverged.");
        }
        return route;
    }
}