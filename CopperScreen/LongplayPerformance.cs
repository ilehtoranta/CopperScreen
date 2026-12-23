using CopperPlay;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace CopperScreen;

internal sealed partial class CopperScreenGameLongplay
{
    private PerformanceMemory? demonstration;
    private string? performanceFile,originId;
    private IEnumerable<DemonstrationStep> History()=>Steps.Select(s=>new DemonstrationStep(
        new(s.Action.Held(),s.Action.Frames,s.Action.X,s.Action.Y),s.Picture));

    private static string RouteKey(IEnumerable<DemonstrationStep> history)=>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(history)));

    private void LoadPerformance(string scope,string? objective=null,string? archive=null)
    {
        originId=scope;
        var id=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(scope+(objective??Goal))));
        performanceFile=Path.Combine(Path.GetDirectoryName(knowledgePath!)!,id+".performance.json");
        demonstration=null;
        var path=archive==null ? performanceFile : performanceFile+"."+archive;
        if(!File.Exists(path)) return;
        if(new FileInfo(path).Length>GameLongplayCheckpoint.MaxDirectBytes) throw new InvalidDataException("Oversized demonstration.");
        var memory=JsonSerializer.Deserialize<PerformanceMemory>(File.ReadAllBytes(path));
        if(memory?.Steps is not {Length:>0} ||
            memory.Steps.Any(s=>s?.Outcome is not {Length:64} || !s.Outcome.All(Uri.IsHexDigit) ||
                !InputMacro.Valid([s.Input],GameLongplayAction.Available(IsCd32),1,MaxFields) ||
                !new GameLongplayAction("hold",string.Join("+",s.Input.Held),s.Input.Fields,s.Input.X,s.Input.Y).ValidHeld(IsCd32)) ||
            memory.Steps.Sum(s=>s.Input.Fields)>MaxFields || memory.Evidence==null || !ValidText(memory.Evidence,240) ||
            memory.Origin!=scope || memory.Objective!=(objective??Goal) || !memory.ValidChain() ||
            memory.Earlier?.Any(b=>!ValidText(b.Evidence,240) || !ValidText(b.Objective,700))==true)
            throw new InvalidDataException("Invalid demonstration.");
        demonstration=memory;
    }

    internal void ContinueAfterRecall(string objective)
    {
        if(Knowledge is not {Practice:false} || demonstration==null || Steps.Count!=demonstration.Steps.Length ||
            string.IsNullOrWhiteSpace(objective) || objective==Goal || demonstration.Earlier?.Any(b=>b.Objective==objective)==true ||
            !demonstration.Matches(originId!,Goal,History()) || !ValidText(objective,700) ||
            Budget.Paused || Budget.State?.Outstanding!=null)
            throw new InvalidOperationException("Expected a complete verified route.");
        CaptureBoundary();
        prerequisite=demonstration;
        Knowledge=Knowledge with {TrajectoryStart=Steps.Count,Section=new(Goal,Steps.Count,[])};
        Goal=objective;
        demonstration=null;
        LoadPerformance(originId!);
        Budget.Changed?.Invoke();
    }

    internal bool HasVerifiedPerformance=>demonstration!=null && Steps.Count==demonstration.Steps.Length &&
        demonstration.Matches(originId!,Goal,History());

    internal void FollowSetup(string sourceGoal,CancellationToken cancel)
    {
        if(Knowledge is not {Practice:false} || Steps.Count!=0 || originId==null || demonstration!=null)
            throw new InvalidOperationException("Expected a fresh forward objective.");
        LoadPerformance(originId,sourceGoal);
        var route=demonstration??throw new InvalidDataException("Missing setup route.");
        demonstration=null;
        int limit=PracticeOpening.Detect(route);
        if(limit==0) throw new InvalidDataException("No verified setup handoff.");
        StartDirect();
        foreach(var step in route.Steps.Take(limit))
        {
            cancel.ThrowIfCancellationRequested();
            QueueDirect([step.Input]);
            ExecuteDirect(default);
            if(Steps[^1].Picture!=step.Outcome) throw new InvalidDataException("Setup diverged.");
        }
        ResetTransitions();
        Knowledge=Knowledge with {TrajectoryStart=limit};
        Budget.Changed?.Invoke();
    }

    internal bool TimeTrial=>Knowledge is {Practice:true,Section:null} && demonstration!=null &&
        demonstration.Objective==Goal && demonstration.Earlier is not {Length:>0};

    internal object? PaceTarget()
    {
        if(!TimeTrial) return null;
        var route=demonstration!;
        bool aligned=route.Matches(originId!,Goal,History());
        int start=Knowledge!.SetupAttempts==null ? 0 : Knowledge.TrajectoryStart;
        int setupFields=Steps.Take(start).Sum(s=>s.Action.Frames);
        return new {verifiedFields=route.Duration(),remainingToBeat=route.Duration()-Fields,
            setupInputs=start,gameplayFields=Fields-setupFields,verifiedGameplayFields=route.Duration()-setupFields,
            attempts=Knowledge.SetupAttempts,
            aligned,referenceInputs=aligned ? route.Steps.Skip(Steps.Count).Take(3).Select(s=>s.Input).ToArray() : []};
    }

    internal void ReviewPerformance(bool pending)=>Knowledge=Knowledge! with {Reviewing=pending};

    internal bool RememberPerformance(string evidence,CancellationToken cancel=default)
    {
        if(performanceFile==null || (Knowledge is not {Practice:false} && prerequisite==null && !TimeTrial) || Direct is not {Length:0} ||
           Steps.Count==0 || Steps.Any(s=>s.Action.Kind!="hold") || !ValidText(evidence,240))
            throw new InvalidOperationException("Expected a complete forward demonstration.");
        var memory=prerequisite==null ? new PerformanceMemory(originId!,Goal,evidence,History().ToArray()) : ValidateExtension(evidence,cancel);
        if(TimeTrial) VerifyReplay(cancel);
        if(!memory.ValidChain()) throw new InvalidDataException("Invalid checkpoint chain.");
        Directory.CreateDirectory(Path.GetDirectoryName(performanceFile)!);
        bool promoted;
        using(var lease=new FileStream(performanceFile+".lock",FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None))
        {
            LoadPerformance(originId!);
            promoted=demonstration==null || memory.FasterThan(demonstration);
            if(promoted)
            {
                var bytes=JsonSerializer.SerializeToUtf8Bytes(memory);
                if(bytes.Length>GameLongplayCheckpoint.MaxDirectBytes) throw new InvalidDataException("Oversized demonstration.");
                if(demonstration!=null)
                {
                    var archive=performanceFile+"."+RouteKey(demonstration.Steps);
                    if(!File.Exists(archive)) CopperScreenAtomicFile.Write(archive,File.ReadAllBytes(performanceFile));
                }
                CopperScreenAtomicFile.Write(performanceFile,bytes,true);
                demonstration=memory;
            }
        }
        LearnOutcome(true);
        return promoted;
    }

    internal string? FollowPerformance(bool continuous,CancellationToken cancel)
    {
        bool opening=TimeTrial && !recallingBoundary;
        if(!recallingBoundary && Knowledge?.Practice==true && (!opening || Knowledge.SetupAttempts!=null) ||
           demonstration==null || Budget.State?.Outstanding!=null || Budget.Paused || Knowledge?.Pending!=null ||
           Direct is not {Length:0} || Steps.Any(s=>s.Action.Kind!="hold") ||
           !demonstration.Matches(originId!,Goal,History())) return null;
        int limit=opening ? PracticeOpening.Detect(demonstration) : demonstration.Steps.Length;
        if(limit==0 || Steps.Count>limit) return null;
        while(Steps.Count<limit)
        {
            cancel.ThrowIfCancellationRequested();
            var step=demonstration.Steps[Steps.Count];
            QueueDirect([step.Input]);
            ExecuteDirect(cancel);
            if(Steps[^1].Picture!=step.Outcome)
            {
                if(!opening && (recallingBoundary || !continuous || ReadPolicy(demonstration,RouteKey(demonstration.Steps))==null)) demonstration=null;
                return continuous ? null : "Demonstration diverged. Reassess the current picture.";
            }
            if(!continuous && Steps.Count<limit) return "Matched a learned input";
        }
        if(opening)
        {
            CaptureBoundary();
            Knowledge=Knowledge! with {TrajectoryStart=limit,SetupAttempts=[],SearchTail=null};
            Budget.Changed?.Invoke();
            return continuous ? null : "Matched setup. Ready for gameplay practice.";
        }
        return "Matched verified performance. "+demonstration.Evidence;
    }
}