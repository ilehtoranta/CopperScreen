using CopperPlay;
using CopperMod.Amiga.Lightweight;

namespace CopperScreen;

internal sealed partial class CopperScreenGameLongplay
{
    internal string? RefineVerified(CancellationToken cancel)
    {
        if(Knowledge is not {Practice:true,Pending:null,Reviewing:false} k || Budget.Paused ||
           Budget.State?.Outstanding!=null || Direct is not {Length:0} || !SupportsTrials) return null;
        if(demonstration is not {} route || (!TimeTrial && prerequisite==null))
            return k.Refinement==null ? null : "Missing verified route. Practice stopped.";
        var edit=k.Refinement;
        if(edit==null && Steps.Count!=k.TrajectoryStart) return null;
        var windows=RouteRefinement.Windows(route,k.TrajectoryStart);
        string key=RouteKey(route.Steps);
        if(edit==null)
        {
            if(windows.Length==0 || !route.Matches(originId!,Goal,History())) return null;
            // Keep rotating after promotion changes the recording digest.
            // Only the cursor is shared. Each edit is bound to the exact route.
            string cursor=performanceFile+"."+k.TrajectoryStart+"."+route.Steps.Length+".cursor";
            int index=File.Exists(cursor) && new FileInfo(cursor).Length==4
                ? (int)(BitConverter.ToUInt32(File.ReadAllBytes(cursor))%windows.Length) : 0;
            int start=windows[index];
            bool connected=RouteRefinement.Connected(route,windows,start-RouteRefinement.Width);
            if(connected) start-=RouteRefinement.Width;
            edit=TryWindow(route,key,start,connected,cancel);
            CopperScreenAtomicFile.Write(cursor,BitConverter.GetBytes((index+1)%windows.Length),true);
            if(edit==null) return "No compatible shorter timing in this section. Kept the verified route.";
            Knowledge=k with {Refinement=edit,SearchTail=null};
            Budget.Changed?.Invoke();
        }
        if(edit.Route!=key || !windows.Contains(edit.Start) || Steps.Count>route.Steps.Length ||
            (edit.Donors==null ? !RouteRefinement.Variants(route,edit.Start).Any(v=>v.SequenceEqual(edit.Durations)) :
                !RouteRefinement.Connected(route,windows,edit.Start) ||
                !RouteRefinement.Plans(route,edit.Start).Any(p=>p.Durations.SequenceEqual(edit.Durations) &&
                    p.Donors.SequenceEqual(edit.Donors))) ||
            !route.Matches(originId!,Goal,History().Take(edit.Start)))
            throw new InvalidDataException("Stale practice edit.");
        for(int i=0;i<route.Steps.Length;i++)
        {
            var input=Timed(route,i,edit.Start,edit.Durations,edit.Donors);
            if(i<Steps.Count)
            {
                if(Steps[i].Action!=Hold(input)) throw new InvalidDataException("Edited history mismatch.");
                continue;
            }
            cancel.ThrowIfCancellationRequested();
            if(Budget.Paused) return "Reasoning paused";
            QueueDirect([input]);
            ExecuteDirect(default);
            if(i<edit.Start && Steps[i].Picture!=route.Steps[i].Outcome)
                throw new InvalidDataException("Verified prefix diverged.");
        }
        if(Steps[^1].Picture!=edit.Finish || Fields>=route.Duration())
            throw new InvalidDataException("Practice branch did not reproduce.");
        cancel.ThrowIfCancellationRequested();
        Knowledge=Knowledge! with {Refinement=null,Reviewing=true};
        Budget.Changed?.Invoke();
        return $"Section {edit.Start+1} shortened recording by {route.Duration()-Fields} fields. Awaiting review.";
    }

    private static InputSegment Timed(PerformanceMemory route,int i,int start,int[]? durations,int[]? donors)
    {
        var input=route.Steps[i].Input;
        return durations!=null && i>=start && i<start+durations.Length
            ? route.Steps[donors==null ? i : start+donors[i-start]].Input with {Fields=durations[i-start]} : input;
    }

    private static GameLongplayAction Hold(InputSegment s)=>new("hold",string.Join("+",s.Held),s.Fields,s.X,s.Y);

    private RouteEdit? TryWindow(PerformanceMemory route,string key,int start,bool connected,CancellationToken cancel)
    {
        using var state=new MemoryStream();
        _machine.SaveLongplayState(state);
        if(state.Length>MaxOriginBytes) throw new InvalidDataException("Practice state too large.");
        state.Position=0;
        using var baseline=_machine.CreateStateCandidate(state);
        var readings=new List<ScreenNumber[]>();
        ScreenNumber? gauge=null;
        ScreenNumber[] ReadGauge(LightweightA500Machine m)=>LongplayNumbers.Read(Picture(m,Width,Height),Width,Height)
            .Where(n=>n.Quality>=80).ToArray();
        void Advance(LightweightA500Machine machine,int i,int[]? durations,int[]? donors=null,List<PaceSample>? pace=null)
        {
            var input=Timed(route,i,start,durations,donors);
            if(pace==null)
                GameLongplayAction.Apply(machine,Hold(input),()=>{cancel.ThrowIfCancellationRequested();Step(machine);});
            else pace.Add(new(MeasureHold(machine,input,cancel),
                gauge==null ? null : ReadGauge(machine).FirstOrDefault(gauge.SameField)?.Value));
            if(durations==null && Digest(machine)!=route.Steps[i].Outcome)
                throw new InvalidDataException("Reference route diverged.");
        }
        for(int i=Steps.Count;i<start;i++)
        {
            Advance(baseline,i,null);
            if(connected && i>=start-20) readings.Add(ReadGauge(baseline));
        }
        // Only use a persistent, smoothly varying, reversible numeric indicator.
        // Exclude monotone timers and scores. Ambiguous displays use visual motion.
        if(readings.Count>=12)
        {
            bool Variable(ScreenNumber n)
            {
                var values=readings.Select(row=>row.FirstOrDefault(n.SameField)).OfType<ScreenNumber>()
                    .Select(x=>(double)x.Value).ToArray();
                var delta=values.Zip(values.Skip(1),(a,b)=>b-a).ToArray();
                return values.Length>=.8*readings.Count && values.Distinct().Count()>=6 &&
                    delta.Count(d=>d>0)>=2 && delta.Count(d=>d<0)>=2 &&
                    delta.All(d=>Math.Abs(d)<=.5*values.Max());
            }
            var candidates=readings[^1].Where(Variable).ToArray();
            if(candidates.Length==1) gauge=candidates[0];
        }
        state.SetLength(0);
        baseline.SaveLongplayState(state);
        if(state.Length>MaxOriginBytes) throw new InvalidDataException("Practice state too large.");
        string anchor=Digest(baseline);
        int join=start+(connected ? RouteRefinement.Span : RouteRefinement.Width)-1,last=route.Steps.Length-1;
        int[] marks=[join,join+(last-join)/2,last];
        int[][] reference=new int[3][];
        var continuation=Continuation(route);
        ExitSample? exit=null;
        int[]? midpoint=null;
        RouteTrial Measure(LightweightA500Machine machine,int[]? durations,int[]? donors=null)
        {
            List<PaceSample> pace=[];
            double firstError=0;
            double[] errors=new double[3];
            for(int i=start,m=0;i<=last;i++)
            {
                Advance(machine,i,durations,donors,connected && i<=join+RouteRefinement.Width ? pace : null);
                if(connected && i==start+RouteRefinement.Width-1)
                {
                    var mid=Picture(machine,256,160);
                    if(durations==null) midpoint=mid;
                    else firstError=RouteRefinement.Error(midpoint!,mid);
                }
                if(i!=marks[m]) continue;
                var pixels=Picture(machine,256,160);
                if(durations==null) reference[m]=pixels;
                else if(connected && m==2 &&
                    !RouteRefinement.PreservesDetail(reference[0],reference[1],reference[2],pixels,256))
                    errors[m]=1;
                else errors[m]=RouteRefinement.Error(reference[m],pixels);
                m++;
            }
            string finish=Digest(machine);
            if(continuation!=null)
            {
                var trace=ExitTrace(machine,continuation,durations==null,cancel);
                if(durations==null) exit=trace;
                else
                {
                    var drift=trace.Pictures.Zip(exit!.Pictures,Journey.Error).ToArray();
                    double loss=Journey.MomentumLoss(exit.Motion,trace.Motion);
                    errors[1]+=drift.Average()+.5*loss;
                    if(drift.TakeLast(2).Average()>.035 || drift.Max()>.075) errors[1]=1;
                }
            }
            return new(new(finish,errors[0],errors[1],errors[2]),firstError,pace.ToArray());
        }
        var referenceTrial=Measure(baseline,null);
        RouteTrial Rollout(int[] durations,int[]? donors)
        {
            state.Position=0;
            using var branch=_machine.CreateStateCandidate(state);
            if(Digest(branch)!=anchor) throw new InvalidDataException("Practice anchor mismatch.");
            return Measure(branch,durations,donors);
        }
        return connected
            ? RouteRefinement.SearchConnected(route,key,start,referenceTrial,p=>Rollout(p.Durations,p.Donors),cancel)
            : RouteRefinement.Search(route,key,start,d=>Rollout(d,null).Result,cancel);
    }
}
