using CopperPlay;
using CopperMod.Amiga.Lightweight;
using System.Text.Json;

namespace CopperScreen;

#if COPPERPLAY_ADAPTIVE
// The journal counts physical segments. A corrected demonstration input can
// produce two segments, and visual alignment can revisit an earlier input.
internal sealed record TeacherResume(string Route,string Policy,int Next,int JournalEnd,int Corrections,
    bool Corrected,byte[]? Previous,int Offset,RouteAlignment.State Alignment,
    RecoveryPace.State Pace,int? FinishAt)
{
    internal static string Fingerprint(DemonstrationPolicy policy)=>
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(policy)));

    internal void Validate(GameLongplayJournal journal)
    {
        if(journal.Knowledge is not {Pending:null,Reviewing:false,Refinement:null} ||
           journal.Direct is not {Length:<=1} || Next<=0 || Next>journal.Steps.Length+journal.Direct.Length ||
           JournalEnd!=journal.Steps.Length+journal.Direct.Length || Corrections<0 || Corrections>JournalEnd ||
           Route is not {Length:64} || !Route.All(Uri.IsHexDigit) ||
           Policy is not {Length:64} || !Policy.All(Uri.IsHexDigit) ||
           Previous!=null && Previous.Length!=DemonstrationPolicy.Size ||
           FinishAt is {} end && (end<0 || end>journal.Steps.Sum(x=>x.Action.Frames) ||
               journal.Steps.Sum(x=>x.Action.Frames)-end>InputMacro.MaxDuration))
            throw new InvalidDataException("Invalid demonstration checkpoint.");
        _=new RecoveryClock(Offset);
        _=new RouteAlignment(Alignment);
        _=new RecoveryPace(Pace);
    }
}
#endif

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
                p.Pace.Gauge.Kind=="vertical" && p.Pace.Gauge.Height is <1 or >Height ||
                p.Pace.Values.Any(v=>v<0 || v>(p.Pace.Gauge.Kind=="vertical" ? p.Pace.Gauge.Height : p.Pace.Gauge.Width))) ||
            p.Finish!=null && (p.Finish.Length!=3 || p.Finish.Any(x=>x?.Length!=DemonstrationPolicy.FinishWidth*DemonstrationPolicy.FinishHeight)) ||
            p.Lessons is not {Length:<=2*DemonstrationPolicy.Trials} ||
            p.Lessons.Any(l=>l==null || !Donor(l.At) || l.At>=route.Steps.Length-1 ||
                !Donor(l.Perturbation) || !Donor(l.Response) || l.Observed?.Length!=DemonstrationPolicy.Size ||
                l.Baseline is <=0 or >1 || l.Corrected<0 || l.Corrected>=l.Baseline))
            throw new InvalidDataException("Invalid demonstration policy.");
#if COPPERPLAY_ADAPTIVE
        if(p.Targets==null || p.Targets.Length>256 || p.Targets.Any(t=>t==null || t.At<p.Start ||
            t.At>=route.Steps.Length || !t.Valid(PointerWidth,_machine.FramebufferHeight)))
            throw new InvalidDataException("Invalid pointer targets.");
#endif
        return teacher=p;
    }

    internal DemonstrationPolicy? LearnDemonstration(CancellationToken cancel)
    {
        if(Knowledge is not {Practice:true,Pending:null,Reviewing:false,Refinement:null} k ||
           demonstration is not {} route || !SupportsTrials || Direct is not {Length:0} ||
           Budget.Paused || Budget.State?.Outstanding!=null || Steps.Count!=k.TrajectoryStart ||
           !route.Matches(originId!,Goal,History())) return null;
        string key=RouteKey(route.Steps);
        if(ReadPolicy(route,key) is {Version:>=2} prior)
        {
#if COPPERPLAY_ADAPTIVE
            if(prior.Version>=3 || route.Steps.Skip(prior.Start).All(s=>DemonstrationPolicy.Movable(s.Input)))
#endif
                return prior;
        }
        int start=Math.Max(Steps.Count,route.Earlier?.LastOrDefault()?.End??PracticeOpening.Detect(route));
        var sites=DemonstrationPolicy.TrainingSites(DemonstrationPolicy.Sites(route,start));
#if COPPERPLAY_ADAPTIVE
        var targets=new List<PointerTarget>();
        if(sites.Length==0 && route.Steps.Skip(start).All(s=>DemonstrationPolicy.Movable(s.Input))) return null;
#else
        if(sites.Length==0) return null;
#endif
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
#if COPPERPLAY_ADAPTIVE
            var move=route.Steps[i].Input;
            var priorView=i>=start && targets.Count<256 && !DemonstrationPolicy.Movable(move)
                ? Picture(reference,PointerWidth,reference.FramebufferHeight) : null;
#endif
            TeachStep(reference,route.Steps[i].Input,cancel);
#if COPPERPLAY_ADAPTIVE
            if(priorView!=null && PointerTarget.Learn(i,move,PointerWidth,priorView,
                Picture(reference,PointerWidth,reference.FramebufferHeight)) is {} target) targets.Add(target);
#endif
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
#if COPPERPLAY_ADAPTIVE
        trained=trained with {Version=3,Targets=targets.ToArray()};
#endif
        CopperScreenAtomicFile.Write(PolicyPath(key),JsonSerializer.SerializeToUtf8Bytes(trained),true);
        return teacher=trained;
    }

    internal byte[] CurrentTeacherView()=>TeacherView(_machine);

#if COPPERPLAY_ADAPTIVE
    private const int PointerWidth=454;
#endif
    internal int AppliedCorrections {get;private set;}
    internal bool FollowTeacher(CancellationToken cancel)
    {
#if COPPERPLAY_ADAPTIVE
        var saved=Knowledge?.Recovery;
        bool resuming=saved!=null;
        if(saved!=null && (demonstration==null || saved.Route!=RouteKey(demonstration.Steps) ||
            saved.Next>demonstration.Steps.Length || saved.FinishAt!=null && saved.Next!=demonstration.Steps.Length ||
            ReadPolicy(demonstration,saved.Route) is not {} restored || saved.Next<=restored.Start ||
            saved.Policy!=TeacherResume.Fingerprint(restored) ||
            Direct==null || Steps.Count+Direct.Length!=saved.JournalEnd))
            throw new InvalidDataException("Restore the matching demonstration and policy to resume recovery.");
        if(saved!=null && Direct is {Length:>0} && !Budget.Paused)
        {
            cancel.ThrowIfCancellationRequested();
            ExecuteDirect(default);
        }
#else
        const bool resuming=false;
#endif
        if(Knowledge is not {Pending:null,Reviewing:false,Refinement:null} ||
           demonstration is not {} route || Steps.Count==0 || !resuming && Steps.Count>=route.Steps.Length ||
           Direct is not {Length:0} || Budget.Paused || Budget.State?.Outstanding!=null ||
           ReadPolicy(route,RouteKey(route.Steps)) is not {} policy || Steps.Count<=policy.Start ||
           !route.Matches(originId!,Goal,History().Take(policy.Start)) ||
           route.Matches(originId!,Goal,History())) return false;
        var recovery=resuming ? null : RecoveryFor(route,policy);
        if(Knowledge.Practice && recovery==null && !resuming) return false;
#if COPPERPLAY_ADAPTIVE
        var clock=new RecoveryClock(saved?.Offset??0);
        var alignment=saved==null ? new RouteAlignment() : new RouteAlignment(saved.Alignment);
        if(saved!=null) AppliedCorrections=saved.Corrections;
#endif
        for(int i=policy.Start;!resuming && i<(recovery?.Start??Steps.Count);i++)
        {
            var a=Steps[i].Action;
#if COPPERPLAY_ADAPTIVE
            var expected=route.Steps[i].Input;
            if(a.Kind!="hold" || !clock.Observe(expected.Fields,a.Frames) ||
               (a.X!=expected.X || a.Y!=expected.Y) && (i!=Steps.Count-1 || recovery!=null ||
                !policy.Targets.Any(t=>t.At==i))) return false;
#else
            if(a.Kind!="hold" || a.Frames!=route.Steps[i].Input.Fields || a.X!=0 || a.Y!=0) return false;
#endif
        }
        int begin=Steps.Count;
        byte[]? previous=null;
        bool corrected=false;
        var pace=new RecoveryPace();
        int index=Steps.Count;
#if COPPERPLAY_ADAPTIVE
        if(saved!=null)
        {
            index=saved.Next;
            previous=saved.Previous;
            corrected=saved.Corrected;
            pace=new RecoveryPace(saved.Pace);
        }

        // ExecuteDirect persists after each segment, including the first
        // half of a split correction. The remaining tail is already in Direct.
        string? fingerprint=saved?.Policy;
        void Remember(int? finish=null)
        {
            Knowledge=Knowledge with {Recovery=new(policy.Route,fingerprint??=TeacherResume.Fingerprint(policy),
                index,Steps.Count+Direct!.Length,
                AppliedCorrections,corrected,previous,clock.Offset,alignment.Capture(),pace.Capture(),finish)};
        }
#endif
        while(index<route.Steps.Length && !Budget.Paused)
        {
            cancel.ThrowIfCancellationRequested();
            int i=index;
            if(recovery!=null)
            {
                var step=recovery.Steps[i-recovery.Start];
                if(Hold(step.Input)!=Hold(route.Steps[i].Input)) AppliedCorrections++;
                QueueDirect([step.Input]);
                ExecuteDirect(default);
                if(Steps[i].Picture!=step.Outcome) break;
                index++;
                continue;
            }
            var a=Steps[^1].Action;
            var current=CurrentTeacherView();
#if COPPERPLAY_ADAPTIVE
            int aligned=alignment.Locate(route,policy,i,current);
            if(aligned!=i)
            {
                index=i=aligned;
                corrected=false;
                pace.Realign();
            }
#endif
            var decision=policy.Decide(route,i,current,new(a.Held(),a.Frames,a.X,a.Y),previous);
#if COPPERPLAY_ADAPTIVE
            var expected=route.Steps[i-1].Input;
            var planned=route.Steps[i].Input;
            if(!DemonstrationPolicy.Movable(expected) || !DemonstrationPolicy.Movable(planned))
            {
                InputSegment[] plan=[planned];
                if(a.X!=expected.X || a.Y!=expected.Y)
                {
                    var target=policy.Targets.FirstOrDefault(t=>t.At==i-1);
                    var aim=target?.Plan(expected,new(a.Held(),a.Frames,a.X,a.Y),planned,
                        Picture(_machine,PointerWidth,_machine.FramebufferHeight));
                    if(aim==null) break;
                    plan=aim;
                    AppliedCorrections++;
                }
                else if(DemonstrationPolicy.Distance(policy.Frames[i-1-policy.Start],current)>.08) break;
                if(planned.Fields>MaxFields-Fields) break;
                QueueDirect(plan);
                index++;
                previous=current;
                corrected=false;
                Remember();
                ExecuteDirect(default);
                continue;
            }
            if(previous!=null && (decision==null || decision.Error>.08) &&
                ObjectiveRecovery.TowardGoal(route,policy,i,previous,current) is int donor)
                decision=new(donor,DemonstrationPolicy.Distance(policy.Frames[i-1-policy.Start],current),
                    !DemonstrationPolicy.Same(planned,route.Steps[donor].Input));
#endif
            previous=current;
            if(decision==null) break;
            var input=route.Steps[i].Input;
            long? reading=policy.Pace?.Read(VisualMemory.ReadBars(Picture(_machine,Width,Height),Width));
            int duration=pace.Adjust(route,policy,i,current,reading);
#if COPPERPLAY_ADAPTIVE
            duration=clock.Align(duration,expected.Fields,a.Frames,!corrected && decision.Correcting);
            if(duration>MaxFields-Fields) break;
#endif
            if(duration<=MaxFields-Fields) input=input with {Fields=duration};
            if(!corrected && decision.Correcting)
            {
                input=input with {Held=route.Steps[decision.Donor].Input.Held};
                AppliedCorrections++;
                corrected=true;
            }
            else corrected=false;
            InputSegment[] actions=[input];
#if COPPERPLAY_ADAPTIVE
            if(corrected && i+1<route.Steps.Length &&
                clock.Complete(planned,input,route.Steps[i+1].Input) is {} fill)
                actions=[input,fill];
            if(actions.Sum(s=>s.Fields)>MaxFields-Fields) break;
#endif
            QueueDirect(actions);
            index++;
#if COPPERPLAY_ADAPTIVE
            Remember();
#endif
            ExecuteDirect(default);
        }
        if(index==route.Steps.Length)
        {
#if COPPERPLAY_ADAPTIVE
            int end=saved?.FinishAt??Fields;
#else
            int end=Fields;
#endif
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
#if COPPERPLAY_ADAPTIVE
                Remember(end);
#endif
                ExecuteDirect(default);
            }
#if COPPERPLAY_ADAPTIVE
            if(Budget.Paused) return Steps.Count>begin;
            Knowledge=Knowledge with {Recovery=null};
#endif
            ReviewPerformance(true);
            Budget.Changed?.Invoke();
        }
#if COPPERPLAY_ADAPTIVE
        else if(!Budget.Paused && Knowledge.Recovery!=null)
            Knowledge=Knowledge with {Recovery=null};
        if(Knowledge.Reviewing) return true;
#endif
        return Steps.Count>begin;
    }
}
