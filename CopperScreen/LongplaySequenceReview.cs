#if COPPERPLAY_SEQUENCE_REVIEW
using CopperPlay;
using System.Security.Cryptography;

namespace CopperScreen;

internal sealed partial class CopperScreenGameLongplay
{
    internal string SequenceAnchor()=>SequenceStateDigest(_machine);
    private static string SequenceStateDigest(CopperMod.Amiga.Lightweight.LightweightA500Machine machine)
    {
        using var s=SnapshotForTraining(machine);
        return Convert.ToHexString(SHA256.HashData(s.GetBuffer().AsSpan(0,(int)s.Length)));
    }

    private SequenceFrame ReadSequenceFrame(CopperMod.Amiga.Lightweight.LightweightA500Machine guest,int fields)
    {
        var v=Observe(guest,false);
        return new(fields,v.Png,v.Features,SequenceStateDigest(guest));
    }

    private SequenceFrame[] CaptureSequence(InputSegment[] plan,CancellationToken cancel)
    {
        var start=SequenceAnchor();int original=Fields;
        using var state=SnapshotForTraining(_machine);
        using var branch=_machine.CreateStateCandidate(state);
        if(SequenceStateDigest(branch)!=start)throw new InvalidDataException("Branch origin mismatch.");
        List<SequenceFrame> result=[];int fields=0;
        foreach(var input in plan)
        {
            cancel.ThrowIfCancellationRequested();TeachStep(branch,input,cancel);fields+=input.Fields;
            result.Add(ReadSequenceFrame(branch,fields));
        }
        if(Fields!=original||SequenceAnchor()!=start)throw new InvalidDataException("Private branch changed live recording.");
        return result.ToArray();
    }

    // History is local to this attempt. Never mine across a disk swap, a
    // legacy action with an implicit release, or a verified section boundary.
    internal SequenceSpec? DiscoverSequence(SequenceMemory memory,SequenceGoal goal)
    {
        if(memory.Scope!=MemoryScope || Knowledge?.Practice!=true || Direct is not {Length:0} ||
           !SupportsTrials || Faulted || Budget.Paused) return null;
        return SequenceAutomation.NextCandidate(memory,goal,SequenceAnchor(),RecentSequenceInputs(),GameLongplayAction.Available(IsCd32));
    }

    private IEnumerable<InputSegment> RecentSequenceInputs()=>
        Steps.Skip(Knowledge!.TrajectoryStart).Reverse().Take(32)
            .TakeWhile(s=>s.Swap==null && s.Action.ValidHeld(IsCd32)).Reverse()
            .Select(s=>new InputSegment(s.Action.Held(),s.Action.Frames,s.Action.X,s.Action.Y));

#if COPPERPLAY_PROGRESS_GRAPH
    // Use the ordinary persisted comparison and budget path. Its interaction
    // sheet tests two distinct controls with equal exposure and a shared release.
    internal bool TryRecoveryComparison()
    {
        if(StrategyAdvice?.Policy!="Recover" || Knowledge is not
           {Practice:true,Pending:null,Reviewing:false,Refinement:null,SetupAttempts:null} ||
           !SupportsTrials || Faulted || TimeTrial || Direct is not {Length:0} ||
           Budget.Paused || Budget.State?.Outstanding!=null || ProgressPicture!=null ||
           MaxFields-Fields<InputMacro.MaxDuration) return false;
        var recent=RecentSequenceInputs();
        var pair=SequenceExperiment.Candidates(recent,GameLongplayAction.Available(IsCd32),limit:64)
            .FirstOrDefault(s=>s.Segments.Length==2 && DirectKnowledge.ValidPlan(s.Segments,IsCd32));
        if(pair==null) return false;
        BeginComparison(pair.Segments);
        Budget.Persist();
        return true;
    }
#endif

    internal async Task<(SequenceSpec Spec,SequenceAutomationResult Result)?> DiscoverAndReviewAsync(
        SequenceGoal goal,SequenceSpec? continuing,
        Func<SequenceReviewRequest,CancellationToken,Task<SequenceVisualGrade[]>> review,CancellationToken token)
    {
        if(knowledgePath==null || Knowledge?.Practice!=true || Budget.Paused) return null;
        string folder=Path.Combine(Path.GetDirectoryName(knowledgePath)!,"games",MemoryScope);
        string file=Path.Combine(folder,"sequences-v1.json");
        var controls=GameLongplayAction.Available(IsCd32);
        var memory=new SequenceMemory{Scope=MemoryScope};
        if(File.Exists(file))
        {
            if(new FileInfo(file).Length>32*1024*1024) throw new InvalidDataException("Sequence memory too large.");
            memory=System.Text.Json.JsonSerializer.Deserialize<SequenceMemory>(File.ReadAllBytes(file));
            if(memory==null || memory.Scope!=MemoryScope || !memory.Valid(controls))
                throw new InvalidDataException("Invalid sequence memory or game scope.");
        }
        var spec=continuing??DiscoverSequence(memory,goal);
        if(spec==null) return null;
        var result=await LearnVisualSequenceAsync(memory,goal,spec,review,token);
        token.ThrowIfCancellationRequested();
        Directory.CreateDirectory(folder);
        CopperScreenAtomicFile.Write(file,System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(memory),true);
        return (spec,result);
    }

    internal Task<SequenceAutomationResult> LearnVisualSequenceAsync(SequenceMemory memory,SequenceGoal goal,SequenceSpec spec,
        Func<SequenceReviewRequest,CancellationToken,Task<SequenceVisualGrade[]>> review,CancellationToken token)
    {
        if(Knowledge is not {Practice:true,Pending:null,Reviewing:false} || Budget.State?.Outstanding!=null ||
           !SupportsTrials||Faulted||Direct is not {Length:0}||Budget.Paused||memory.Scope!=MemoryScope)
            throw new InvalidOperationException("Sequence training needs a paused disposable-branch-capable direct session.");
        var start=SequenceAnchor();
        return SequenceAutomation.LearnAsync(memory,goal,spec,ReadSequenceFrame(_machine,0),start,
            GameLongplayAction.Available(IsCd32).ToHashSet(),SequenceAnchor,arm=>CaptureSequence(arm.Plan,token),review,token);
    }
}
#endif
