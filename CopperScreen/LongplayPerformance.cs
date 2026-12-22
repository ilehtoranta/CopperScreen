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

    private void LoadPerformance(string scope,string? objective=null)
    {
        originId=scope;
        var id=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(scope+(objective??Goal))));
        performanceFile=Path.Combine(Path.GetDirectoryName(knowledgePath!)!,id+".performance.json");
        if(!File.Exists(performanceFile)) return;
        if(new FileInfo(performanceFile).Length>256*1024) throw new InvalidDataException("Oversized demonstration.");
        var memory=JsonSerializer.Deserialize<PerformanceMemory>(File.ReadAllBytes(performanceFile));
        if(memory?.Steps is not {Length:>0 and <=MaxDirectSteps} ||
            memory.Steps.Any(s=>s?.Outcome is not {Length:64} || !s.Outcome.All(Uri.IsHexDigit) ||
                !InputMacro.Valid([s.Input],GameLongplayAction.Available(IsCd32),1,MaxFields) ||
                !new GameLongplayAction("hold",string.Join("+",s.Input.Held),s.Input.Fields,s.Input.X,s.Input.Y).ValidHeld(IsCd32)) ||
            memory.Steps.Sum(s=>s.Input.Fields)>MaxFields || memory.Evidence==null || !ValidText(memory.Evidence,240))
            throw new InvalidDataException("Invalid demonstration.");
        demonstration=memory;
    }

    internal void ContinueAfterRecall(string objective)
    {
        if(demonstration==null || Steps.Count!=demonstration.Steps.Length ||
            !demonstration.Matches(originId!,Goal,History()) || !ValidText(objective,700) ||
            Budget.Paused || Budget.State?.Outstanding!=null)
            throw new InvalidOperationException("Expected a complete verified route.");
        Goal=objective;
        demonstration=null;
        LoadPerformance(originId!);
        Budget.Changed?.Invoke();
    }

    internal void ReviewPerformance(bool pending)=>Knowledge=Knowledge! with {Reviewing=pending};

    internal void RememberPerformance(string evidence,CancellationToken cancel=default)
    {
        if(performanceFile==null || (Knowledge is not {Practice:false} && prerequisite==null) || Direct is not {Length:0} ||
           Steps.Count==0 || Steps.Any(s=>s.Action.Kind!="hold") || !ValidText(evidence,240))
            throw new InvalidOperationException("Expected a complete forward demonstration.");
        var memory=prerequisite==null ? new PerformanceMemory(originId!,Goal,evidence,History().ToArray()) : ValidateExtension(evidence,cancel);
        Directory.CreateDirectory(Path.GetDirectoryName(performanceFile)!);
        if(demonstration==null || demonstration.Steps.Length>Steps.Count)
            CopperScreenAtomicFile.Write(performanceFile,JsonSerializer.SerializeToUtf8Bytes(memory),true);
        demonstration=memory;
    }

    internal string? FollowPerformance(bool continuous,CancellationToken cancel)
    {
        if(prerequisite!=null || demonstration==null || Budget.State?.Outstanding!=null || Budget.Paused ||
           Direct is not {Length:0} || Steps.Any(s=>s.Action.Kind!="hold") ||
           !demonstration.Matches(originId!,Goal,History())) return null;
        while(Steps.Count<demonstration.Steps.Length)
        {
            cancel.ThrowIfCancellationRequested();
            var step=demonstration.Steps[Steps.Count];
            QueueDirect([step.Input]);
            ExecuteDirect(cancel);
            if(Steps[^1].Picture!=step.Outcome)
            {
                demonstration=null;
                return continuous ? null : "Demonstration diverged. Reassess the current picture.";
            }
            if(!continuous && Steps.Count<demonstration.Steps.Length) return "Matched a learned input";
        }
        return "Matched verified performance. "+demonstration.Evidence;
    }
}