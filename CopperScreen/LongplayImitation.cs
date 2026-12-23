using CopperPlay;
using CopperMod.Amiga.Lightweight;
using System.Text.Json;

namespace CopperScreen;

internal sealed partial class CopperScreenGameLongplay
{
    private DemonstrationPolicy? teacher;
    private static byte[] TeacherView(LightweightA500Machine m)=>
        DemonstrationPolicy.Encode(Picture(m,320,200),320,200);

    private static MemoryStream SnapshotForTraining(LightweightA500Machine machine)
    {
        var stream=new MemoryStream();
        machine.SaveLongplayState(stream);
        if(stream.Length>MaxOriginBytes) throw new InvalidDataException("Training snapshot too large.");
        stream.Position=0;
        return stream;
    }

    private static void TeachStep(LightweightA500Machine m,InputSegment input,CancellationToken cancel)=>
        GameLongplayAction.Apply(m,Hold(input),()=>{cancel.ThrowIfCancellationRequested();Step(m);});

    private static void TrainAt(LightweightA500Machine reference,PerformanceMemory route,int i,
        int[] controls,List<Correction> lessons,CancellationToken cancel)
    {
        var steps=route.Steps;
        using var origin=SnapshotForTraining(reference);
        using var expected=reference.CreateStateCandidate(origin);
        TeachStep(expected,steps[i].Input,cancel);
        byte[][] targets=new byte[3][];
        for(int j=0;j<3;j++)
        {
            TeachStep(expected,steps[i+j+1].Input,cancel);
            targets[j]=TeacherView(expected);
        }
        foreach(int perturb in controls.Where(c=>!DemonstrationPolicy.Same(steps[c].Input,steps[i].Input)).Take(2))
        {
            origin.Position=0;
            using var altered=reference.CreateStateCandidate(origin);
            TeachStep(altered,steps[i].Input with {Held=steps[perturb].Input.Held},cancel);
            using var anchor=SnapshotForTraining(altered);
            double Loss(int donor)
            {
                anchor.Position=0;
                using var branch=altered.CreateStateCandidate(anchor);
                double loss=0;
                for(int j=0;j<3;j++)
                {
                    var input=steps[i+1+j].Input;
                    TeachStep(branch,j==0 ? input with {Held=steps[donor].Input.Held} : input,cancel);
                    loss+=(j+1)*DemonstrationPolicy.Distance(targets[j],TeacherView(branch));
                }
                return loss/6;
            }
            double baseline=Loss(i+1),best=baseline;
            if(baseline<.001) continue;
            int winner=i+1;
            foreach(int c in controls)
            {
                if(DemonstrationPolicy.Same(steps[c].Input,steps[i+1].Input)) continue;
                double loss=Loss(c);
                if(loss<best) (best,winner)=(loss,c);
            }
            if(best<baseline*.85) lessons.Add(new(i,perturb,winner,TeacherView(altered),baseline,best));
        }
    }

    private string PolicyPath(string key)=>performanceFile+"."+key+".policy";

    private DemonstrationPolicy? ReadPolicy(PerformanceMemory route,string key)
    {
        if(teacher?.Route==key) return teacher;
        string path=PolicyPath(key);
        if(!File.Exists(path)) return null;
        // Each recorded view adds a base64-encoded byte array to the policy.
        const int viewBytes=4*((DemonstrationPolicy.Size+2)/3)+3;
        if(new FileInfo(path).Length>4*1024*1024+route.Steps.Length*viewBytes) throw new InvalidDataException("Oversized demonstration policy.");
        var p=JsonSerializer.Deserialize<DemonstrationPolicy>(File.ReadAllBytes(path));
        bool Donor(int i)=>i>=p!.Start && i<route.Steps.Length && DemonstrationPolicy.Movable(route.Steps[i].Input);
        if(p==null || p.Route!=key || p.Start<0 || p.Start>=route.Steps.Length ||
            p.Frames==null || p.Frames.Length!=route.Steps.Length-p.Start ||
            p.Frames.Any(f=>f?.Length!=DemonstrationPolicy.Size) ||
            p.Pace!=null && (p.Pace.Gauge is not {Width:>0 and <=Width} || p.Pace.Values?.Length!=p.Frames.Length ||
                p.Pace.Values.Any(v=>v<0 || v>p.Pace.Gauge.Width)) ||
            p.Finish!=null && (p.Finish.Length!=3 || p.Finish.Any(x=>x?.Length!=DemonstrationPolicy.FinishWidth*DemonstrationPolicy.FinishHeight)) ||
            p.Lessons is not {Length:<=2*DemonstrationPolicy.Trials} ||
            p.Lessons.Any(l=>l==null || !Donor(l.At) || l.At>=route.Steps.Length-1 ||
                !Donor(l.Perturbation) || !Donor(l.Response) || l.Observed?.Length!=DemonstrationPolicy.Size ||
                l.Baseline is <=0 or >1 || l.Corrected<0 || l.Corrected>=l.Baseline))
            throw new InvalidDataException("Invalid demonstration policy.");
        return teacher=p;
    }

    internal DemonstrationPolicy? LearnDemonstration(CancellationToken cancel)
    {
        if(Knowledge is not {Practice:true,Pending:null,Reviewing:false,Refinement:null} k ||
           demonstration is not {} route || !SupportsTrials || Direct is not {Length:0} ||
           Budget.Paused || Budget.State?.Outstanding!=null || Steps.Count!=k.TrajectoryStart ||
           !route.Matches(originId!,Goal,History())) return null;
        string key=RouteKey(route.Steps);
        if(ReadPolicy(route,key) is {Version:>=2} prior) return prior;
        int start=Math.Max(Steps.Count,route.Earlier?.LastOrDefault()?.End??PracticeOpening.Detect(route));
        var sites=DemonstrationPolicy.TrainingSites(DemonstrationPolicy.Sites(route,start));
        if(sites.Length==0) return null;
        var controls=DemonstrationPolicy.Controls(route,start);
        using var state=SnapshotForTraining(_machine);
        using var reference=_machine.CreateStateCandidate(state);
        List<Correction> lessons=[];
        List<byte[]> frames=[];
        List<int[]> finish=[];
        List<Indicator[]> readings=[];
        for(int i=Steps.Count;i<route.Steps.Length;i++)
        {
            if(sites.Contains(i)) TrainAt(reference,route,i,controls,lessons,cancel);
            TeachStep(reference,route.Steps[i].Input,cancel);
            if(Digest(reference)!=route.Steps[i].Outcome)
                throw new InvalidDataException("Teacher replay diverged.");
            if(i>=start)
            {
                frames.Add(TeacherView(reference));
                readings.Add(VisualMemory.ReadBars(Picture(reference,Width,Height),Width));
            }
            if(route.Steps.Length-i is 4 or 3 or 1)
                finish.Add(Picture(reference,DemonstrationPolicy.FinishWidth,DemonstrationPolicy.FinishHeight));
        }
        var trained=new DemonstrationPolicy(key,start,frames.ToArray(),lessons.ToArray(),finish.ToArray(),PaceTrace.Learn(readings),2);
        cancel.ThrowIfCancellationRequested();
        CopperScreenAtomicFile.Write(PolicyPath(key),JsonSerializer.SerializeToUtf8Bytes(trained),true);
        return teacher=trained;
    }

    internal byte[] CurrentTeacherView()=>TeacherView(_machine);

    internal int AppliedCorrections {get;private set;}
    internal bool FollowTeacher(CancellationToken cancel)
    {
        if(Knowledge is not {Pending:null,Reviewing:false,Refinement:null} ||
           demonstration is not {} route || Steps.Count==0 || Steps.Count>=route.Steps.Length ||
           Direct is not {Length:0} || Budget.Paused || Budget.State?.Outstanding!=null ||
           ReadPolicy(route,RouteKey(route.Steps)) is not {} policy || Steps.Count<=policy.Start ||
           !route.Matches(originId!,Goal,History().Take(policy.Start)) ||
           route.Matches(originId!,Goal,History())) return false;
        var recovery=RecoveryFor(route,policy);
        if(Knowledge.Practice && recovery==null) return false;
        for(int i=policy.Start;i<(recovery?.Start??Steps.Count);i++)
        {
            var a=Steps[i].Action;
            if(a.Kind!="hold" || a.Frames!=route.Steps[i].Input.Fields || a.X!=0 || a.Y!=0) return false;
        }
        int begin=Steps.Count;
        byte[]? previous=null;
        bool corrected=false;
        var pace=new RecoveryPace();
        while(Steps.Count<route.Steps.Length && !Budget.Paused)
        {
            cancel.ThrowIfCancellationRequested();
            int i=Steps.Count;
            if(recovery!=null)
            {
                var step=recovery.Steps[i-recovery.Start];
                if(Hold(step.Input)!=Hold(route.Steps[i].Input)) AppliedCorrections++;
                QueueDirect([step.Input]);
                ExecuteDirect(default);
                if(Steps[i].Picture!=step.Outcome) break;
                continue;
            }
            var a=Steps[^1].Action;
            var current=CurrentTeacherView();
            var decision=policy.Decide(route,i,current,new(a.Held(),a.Frames,a.X,a.Y),previous);
            previous=current;
            if(decision==null) break;
            var input=route.Steps[i].Input;
            long? reading=policy.Pace?.Read(VisualMemory.ReadBars(Picture(_machine,Width,Height),Width));
            int duration=pace.Adjust(route,policy,i,current,reading);
            if(duration<=MaxFields-Fields) input=input with {Fields=duration};
            if(!corrected && decision.Correcting)
            {
                input=input with {Held=route.Steps[decision.Donor].Input.Held};
                AppliedCorrections++;
                corrected=true;
            }
            else corrected=false;
            QueueDirect([input]);
            ExecuteDirect(default);
        }
        if(Steps.Count==route.Steps.Length)
        {
            int end=Fields;
            bool NearFinish()
            {
                var view=CurrentTeacherView();
                return policy.Frames.TakeLast(5).Any(frame=>DemonstrationPolicy.Distance(frame,view)<=.125);
            }
            while(!Budget.Paused && Fields<MaxFields && NearFinish() &&
                  policy.FollowThrough(route,Picture(_machine,DemonstrationPolicy.FinishWidth,DemonstrationPolicy.FinishHeight),
                      Fields-end) is {} follow && Fields+follow.Fields<=MaxFields)
            {
                cancel.ThrowIfCancellationRequested();
                QueueDirect([follow]);
                ExecuteDirect(default);
            }
            ReviewPerformance(true);
            Budget.Changed?.Invoke();
        }
        return Steps.Count>begin;
    }
}
