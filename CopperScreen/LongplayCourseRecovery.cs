using CopperPlay;
using System.Text.Json;

namespace CopperScreen;

internal sealed partial class CopperScreenGameLongplay
{
    private sealed record Rehearsal(string Route,string Anchor,int Start,DemonstrationStep[] Steps);
    internal int RecoveryTrials {get;private set;}
    private string RecoveryFile(string anchor)=>performanceFile+"."+anchor+".recovery";

    private int FirstChange(PerformanceMemory route)
    {
        int i=0;
        while(i<Steps.Count && i<route.Steps.Length &&
              Steps[i].Action==Hold(route.Steps[i].Input) && Steps[i].Picture==route.Steps[i].Outcome) i++;
        return i;
    }

    // Rehearse a deviation observed in practice. No altered state is installed
    // on the recording machine. Keep each simulated comparison on one clock.
    internal bool PractiseRecovery(CancellationToken cancel)
    {
        if(Knowledge is not {Practice:true,Pending:null,Reviewing:false,Refinement:null} ||
           !SupportsTrials || Budget.Paused || Budget.State?.Outstanding!=null || Direct is not {Length:0} ||
           demonstration is not {} route || Steps.Count==0 || Steps.Count+CourseRecovery.Window>route.Steps.Length ||
           FirstChange(route)!=Steps.Count-1 || Steps[^1].Action.Kind!="hold" ||
           Steps[^1].Action.Frames!=route.Steps[Steps.Count-1].Input.Fields ||
           Steps[^1].Action.X!=0 || Steps[^1].Action.Y!=0) return false;
        string key=RouteKey(route.Steps);
        int start=Steps.Count;
        if(ReadPolicy(route,key) is not {} policy || start<=policy.Start ||
            route.Steps[(start-1)..].Any(s=>!DemonstrationPolicy.Movable(s.Input))) return false;
        string anchor=RouteKey(History());
        var donors=DemonstrationPolicy.Controls(route,policy.Start);
        using var origin=SnapshotForTraining(_machine);
        using var current=_machine.CreateStateCandidate(origin);
        if(Digest(current)!=Steps[^1].Picture) throw new InvalidDataException("Recovery origin mismatch.");
        List<DemonstrationStep> history=[];
        for(int i=start;i<route.Steps.Length;)
        {
            cancel.ThrowIfCancellationRequested();
            int remaining=route.Steps.Length-i;
            int horizon=Math.Min(CourseRecovery.Window,remaining);
            CourseEdit? winner=null;
            if(horizon>=4)
            {
                using var state=SnapshotForTraining(current);
                CourseScore Score(CourseEdit? edit)
                {
                    state.Position=0;
                    using var trial=current.CreateStateCandidate(state);
                    List<byte[]> images=[];
                    List<long?> readings=[null];
                    for(int j=i;j<i+horizon;j++)
                    {
                        TeachStep(trial,CourseRecovery.Input(route,j,edit),cancel);
                        images.Add(TeacherView(trial));
                        if(policy.Pace!=null && j>i)
                        {
                            readings.Add(policy.Pace.Read(VisualMemory.ReadBars(Picture(trial,Width,Height),Width)));
                        }
                    }
                    RecoveryTrials++;
                    return CourseRecovery.Evaluate(route,policy,i,images,readings);
                }
                winner=CourseRecovery.Select(route,i,donors,i==start,Score);
            }
            int end=i+Math.Min(CourseRecovery.Stride,remaining);
            for(;i<end;i++)
            {
                var input=CourseRecovery.Input(route,i,winner);
                TeachStep(current,input,cancel);
                history.Add(new(input,Digest(current)));
            }
        }
        if(history.Select((s,i)=>Hold(s.Input)==Hold(route.Steps[start+i].Input)).All(x=>x)) return false;
        cancel.ThrowIfCancellationRequested();
        var result=new Rehearsal(key,anchor,start,history.ToArray());
        CopperScreenAtomicFile.Write(RecoveryFile(anchor),JsonSerializer.SerializeToUtf8Bytes(result),true);
        return true;
    }

    private Rehearsal? RecoveryFor(PerformanceMemory route,DemonstrationPolicy policy)
    {
        int start=FirstChange(route)+1;
        if(start<=policy.Start || start>Steps.Count) return null;
        string anchor=RouteKey(History().Take(start)),file=RecoveryFile(anchor);
        if(!File.Exists(file)) return null;
        if(new FileInfo(file).Length>4*1024*1024) throw new InvalidDataException("Oversized recovery.");
        var saved=JsonSerializer.Deserialize<Rehearsal>(File.ReadAllBytes(file));
        if(saved==null || saved.Route!=policy.Route || saved.Start!=start || saved.Anchor!=anchor) return null;
        if(saved.Steps==null || saved.Steps.Length!=route.Steps.Length-start) throw new InvalidDataException("Invalid recovery.");
        var donors=DemonstrationPolicy.Controls(route,policy.Start);
        for(int i=0;i<saved.Steps.Length;i++)
        {
            var s=saved.Steps[i];
            if(s?.Outcome is not {Length:64} || !s.Outcome.All(Uri.IsHexDigit) ||
               s.Input is not {X:0,Y:0,Held:not null,Fields:>0 and <=InputMacro.MaxDuration} ||
               !(DemonstrationPolicy.Same(s.Input,route.Steps[start+i].Input) ||
                 donors.Any(d=>DemonstrationPolicy.Same(s.Input,route.Steps[d].Input))) ||
               !Hold(s.Input).ValidHeld(IsCd32)) throw new InvalidDataException("Invalid recovery input.");
        }
        if(saved.Steps.Sum(x=>x.Input.Fields)!=route.Steps[start..].Sum(x=>x.Input.Fields))
            throw new InvalidDataException("Recovery time mismatch.");
        return new PerformanceMemory(originId!,Goal,"practice",saved.Steps)
            .Matches(originId!,Goal,History().Skip(start)) ? saved : null;
    }
}
