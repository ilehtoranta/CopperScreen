using System.Security.Cryptography;
using System.Text.Json;
using CopperPlay;

namespace CopperScreen;

internal sealed record DirectKnowledge(bool Practice,SemanticMemory Memory,InputSegment[]? Pending=null,bool Reviewing=false,CheckpointSkill? Section=null)
{
    internal static bool ValidPlan(InputSegment[] plan,bool pad)=>
        plan.Length is >=1 and <=3 && InputMacro.Valid(plan,GameLongplayAction.Available(pad),3,360) &&
        plan.All(p=>p.Fields==plan[0].Fields && (p.Held.Length!=0 || p.X!=0 || p.Y!=0) &&
            new GameLongplayAction("hold",string.Join("+",p.Held),p.Fields,p.X,p.Y).ValidHeld(pad)) &&
        plan.Select(p=>(string.Join("+",p.Held.Order(StringComparer.Ordinal)),p.X,p.Y)).Distinct().Count()==plan.Length;

    internal static bool ValidMemory(SemanticMemory? memory)=>memory?.Evidence is {Count:<=SemanticMemory.Limit} items &&
        items.All(e=>e is {Source.Length:64,Claim:not null,Observation:not null,Difference.Length:>=1 and <=3,Input:not null} &&
            e.Source.All(Uri.IsHexDigit) && CopperScreenGameLongplay.ValidText(e.Claim,140) &&
            CopperScreenGameLongplay.ValidText(e.Observation,180) && ValidPlan([e.Input],true) &&
            e.Difference.All(d=>d>=0 && d<=1));

    internal bool Valid()=> (Section==null || Practice && Section.Boundary>0 &&
        Section.Prerequisite!=null && CopperScreenGameLongplay.ValidText(Section.Prerequisite,700) &&
        Section.Attempts is {Length:<=4} && Section.Attempts.All(a=>a is {Fields:>0,Outcome.Length:64,LastInputs:not null} &&
            InputMacro.Valid(a.LastInputs,GameLongplayAction.Available(true),4,480))) && ValidMemory(Memory) && (Pending==null || Practice && ValidPlan(Pending,true));
}

internal sealed partial class CopperScreenGameLongplay
{
    internal DirectKnowledge? Knowledge {get;private set;}
    private string? knowledgePath;

    internal void UseKnowledge(string directory,bool practice)
    {
        if(practice && !SupportsTrials || Knowledge==null && Direct!=null ||
           Knowledge!=null && Knowledge.Practice!=practice || Learning!=null)
            throw new InvalidOperationException("Keep the original direct mode.");
        var scope=Convert.ToHexString(SHA256.HashData(_origin));
        knowledgePath=Path.Combine(directory,"CopperPlay.skills",scope+".semantic.json");
        if(Knowledge==null) Knowledge=new(practice,ReadMemory());
        if(Knowledge.Section is {} section) RestoreSection(scope,section);
        else if(!practice && !string.IsNullOrWhiteSpace(Goal))
            LoadPerformance(scope);
    }

    private SemanticMemory ReadMemory()
    {
        if(!File.Exists(knowledgePath)) return new();
        if(new FileInfo(knowledgePath!).Length>128*1024) throw new InvalidDataException("Oversized semantic memory.");
        var memory=JsonSerializer.Deserialize<SemanticMemory>(File.ReadAllBytes(knowledgePath!));
        return DirectKnowledge.ValidMemory(memory) ? memory! : throw new InvalidDataException("Invalid semantic memory.");
    }

    internal void BeginComparison(InputSegment[] plan)
    {
        if(Knowledge is not {Practice:true,Pending:null} || !SupportsTrials || Direct is not {Length:0} ||
           plan==null || !DirectKnowledge.ValidPlan(plan,IsCd32)) throw new InvalidDataException("Invalid comparison.");
        Knowledge=Knowledge with {Pending=plan};
    }

    internal (VisualComparison Data,byte[] Image,string Source) CompareDirect(CancellationToken token)
    {
        if(Knowledge is not {Practice:true,Pending:{} plan} || !SupportsTrials || Budget.Paused ||
           !DirectKnowledge.ValidPlan(plan,IsCd32)) throw new InvalidOperationException("No available practice comparison.");
        using var state=new MemoryStream();
        _machine.SaveLongplayState(state);
        if(state.Length>MaxOriginBytes) throw new InvalidDataException("Experiment snapshot too large.");
        const int width=256,height=160;
        var comparison=VisualExperiment.Compare(plan,width,height,(input,times)=>
        {
            state.Position=0;
            using var branch=_machine.CreateStateCandidate(state);
            GameLongplayAction.Latch(branch,new("hold",string.Join("+",input.Held),input.Fields,input.X,input.Y));
            var images=new List<int[]>();
            for(int i=1;i<=input.Fields;i++)
            {
                token.ThrowIfCancellationRequested();
                Step(branch);
                if(times.Contains(i)) images.Add(Picture(branch,width,height));
            }
            return images.ToArray();
        });
        using var png=new MemoryStream();
        CopperScreenPng.Encode(png,comparison.Pixels,comparison.Width,comparison.Height);
        var source=Convert.ToHexString(SHA256.HashData(state.GetBuffer().AsSpan(0,(int)state.Length)));
        return (comparison,png.ToArray(),source);
    }

    internal void FinishComparison(SemanticEvidence? evidence)
    {
        if(evidence!=null)
        {
            if(knowledgePath==null) throw new InvalidOperationException("Missing memory directory.");
            Directory.CreateDirectory(Path.GetDirectoryName(knowledgePath)!);
            using var lease=new FileStream(knowledgePath+".lock",FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
            var shared=ReadMemory();
            shared.Remember(evidence);
            CopperScreenAtomicFile.Write(knowledgePath,JsonSerializer.SerializeToUtf8Bytes(shared),true);
            Knowledge!.Memory.Remember(evidence);
        }
        Knowledge=Knowledge! with {Pending=null};
    }
}