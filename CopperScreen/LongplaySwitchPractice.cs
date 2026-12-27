#if COPPERPLAY_CROSS_HORIZON
using CopperPlay;

namespace CopperScreen;

internal sealed partial class CopperScreenGameLongplay
{
    internal sealed record SwitchRecording(InputSegment[] Plan,EncounterSample[] Path);

    // Replay the complete requested input on a disposable machine. The
    // longer trials have their own final three deadlines, even when the
    // input begins with a hold we have already seen.
    internal EncounterSample[] SampleSwitch(MemoryStream state,PaceTrace gauge,InputSegment[] plan,
        int[] times,CancellationToken cancel)
    {
        if(Knowledge is not {Practice:true} || !SupportsTrials || Faulted || Budget.Paused ||
           Direct is not {Length:0} || times.Length==0 || times[^1]>MaxFields-Fields ||
           plan.Sum(p=>p.Fields)!=times[^1])
            throw new InvalidOperationException("A private switch trial is unavailable.");
        List<Indicator[]> bars=[];
        var scenes=Simulate(state,plan,times,cancel,bars);
        return scenes.Select((s,i)=>new EncounterSample([],s,gauge.Read(bars[i])/(double)gauge.Extent)).ToArray();
    }

    internal TransitionPractice? PracticeSwitch(MemoryStream state,PaceTrace gauge,ContrastTransfer study,
        int[] times,InputSegment[] target,EncounterSample[] prefix,IReadOnlyList<SwitchRecording> recordings,
        CancellationToken cancel)
    {
        if(Knowledge is not {Practice:true} || !SupportsTrials || Faulted || Budget.Paused ||
           Direct is not {Length:0}) return null;
        return StudySwitch(study,times,target,prefix,recordings,MaxFields-Fields,
            (plan,marks)=>SampleSwitch(state,gauge,plan,marks,cancel),cancel);
    }

    internal static TransitionPractice? StudySwitch(ContrastTransfer study,int[] times,InputSegment[] target,
        EncounterSample[] prefix,IReadOnlyList<SwitchRecording> recordings,int remaining,
        Func<InputSegment[],int[],EncounterSample[]> fresh,CancellationToken cancel)
    {
        if(study.Confirmation>remaining || times.Length==0 || times[^1]!=study.Through ||
           prefix.Length!=times.Length) return null;
        cancel.ThrowIfCancellationRequested();
        // Compare by field, including the continuation to confirmation.
        // CopperPlay may split or coalesce runs when requesting a replay.
        var blind=SwitchKey(target,study.Through);
        var archive=recordings.Where(r=>r.Path.Length>=prefix.Length+2 &&
            SwitchKey(r.Plan,study.Through)!=blind).DistinctBy(r=>SwitchKey(r.Plan,study.Through))
            .ToDictionary(r=>SwitchKey(r.Plan,study.Confirmation));
        EncounterSample[] Recorded(InputSegment[] plan,int[] marks)=>
            archive[SwitchKey(plan,study.Confirmation)].Path[..marks.Length];
        int extensions=study.Confirmation+2<=remaining ? 6 : 0;
        return study.PracticeAcrossHorizons(target,times,
            prefix.Select(s=>s with {Pace=null}).ToArray(),3,Recorded,
            archive.Values.Select(r=>r.Plan).ToArray(),3,fresh,extensions,cancel);
    }

    static string SwitchKey(InputSegment[] plan,int fields)=>string.Join('|',plan.SelectMany(p=>
        Enumerable.Repeat(string.Join('+',p.Held.Order(StringComparer.Ordinal)),p.Fields)).Take(fields));

    private TransitionPractice? ReviewSwitch(MemoryStream state,PaceTrace gauge,PlaceEffect place,AttributionTrial trial,
        List<SwitchRecording> recordings,int[] deadlines,EncounterSample[] baseline,CancellationToken cancel,out InputSegment[]? verifiedSwitch)
    {
        verifiedSwitch=null;
        if(Faulted || Budget.Paused || trial.Paths.Length<2) return null;
        var study=trajectories.Encounters.BeginContrastTransfer(place,trial.Times,trial.Paths[0],trial.Paths[1]);
        if(study==null || study.Through<5 || study.Confirmation>MaxFields-Fields) return null;
        int n=place.First.Fields;
        int edge=Math.Min(n,study.Through)/2;
        // Respect the actual release. Holding the second control until a
        // late forecast would teach a different action from the one verified.
        int held=Math.Min(n,study.Through);
        InputSegment[] target=[place.First with {Fields=edge},place.Second with {Fields=held-edge}];
        if(held<study.Through) target=[..target,new([],study.Through-held,0,0)];
        int[] marks=trial.Times.TakeWhile(t=>t<=study.Through).ToArray();
        var key=SwitchKey(target,study.Through);
        var known=recordings.FirstOrDefault(r=>SwitchKey(r.Plan,study.Through)==key);
        var prefix=known?.Path[..marks.Length] ?? SampleSwitch(state,gauge,target,marks,cancel);
        // The visible prefix ends at Through. Keep the complete proposed
        // input for retiming even when the observation ends mid-hold.
        InputSegment[] original=[place.First with {Fields=edge},place.Second with {Fields=n-edge}];
        var practice=PracticeSwitch(state,gauge,study,marks,n>held ? original : target,prefix,recordings,cancel);
        if(practice==null || Budget.Paused) return practice;

#if COPPERPLAY_TIMING_SEARCH
        InputSegment[]? candidate=practice.After==false ? original : null;
        if(practice.After==true && practice.Window is {InsideLower:false} window)
        {
            int k=Math.Clamp(edge,window.FirstSupported,window.LastSupported);
            if(k>0 && k<n) candidate=[place.First with {Fields=k},place.Second with {Fields=n-k}];
        }
        TransitionPractice? Study(InputSegment[] plan,EncounterSample[] path)
        {
            // A new study cannot inherit observations of its own target
            // from the midpoint comparison.
            if(SwitchKey(plan,study.Through)==key || Budget.Paused) return null;
            var other=trajectories.Encounters.BeginContrastTransfer(place,trial.Times,trial.Paths[0],trial.Paths[1]);
            return other==null ? null : PracticeSwitch(state,gauge,other,marks,plan,path[..marks.Length],recordings,cancel);
        }
        var selection=TimingSearch.Select(place,trial.Times,baseline,
            recordings.Select(r=>new TimingRecording(r.Plan,r.Path)),candidate,practice,Study,
            (plan,times)=>SampleSwitch(state,gauge,plan,times,cancel),cancel);
        if(!Budget.Paused && !Faulted) verifiedSwitch=selection?.Winner?.Plan;
        return practice with {Selection=selection};
#else
        // A predicted indicator response is only a reason to test a
        // crossover. Keep the original duration and check recovery against
        // the winning constant hold before changing any queued controls.
        if(baseline.Any(s=>s.Pace is not (>=0 and <=1))) return practice;
        double Mean(EncounterSample[] path)=>SustainedPace.Measure(place.Entry,deadlines,
            path.Select(s=>s.Pace!.Value).ToArray()).Mean;
        double best=Mean(baseline);
        List<int> candidates=[];
        if(practice.After==false) candidates.Add(edge);
        else if(practice.After==true && practice.Window is {InsideLower:false} window)
            candidates.Add(Math.Clamp(edge,window.FirstSupported,window.LastSupported));
#if COPPERPLAY_DELAYED_TIMING
        // Evidence about moving a release is not evidence about moving
        // the switch. Keep a fixed input duration for the real comparison.
        if(practice.LaterHigher is bool later && practice.DelayedTiming[0].Edge==edge)
            candidates.Add(edge+(later ? 1 : -1));
#endif
        foreach(int k in candidates.Distinct())
        {
            if(k<1 || k>=n) continue;
            InputSegment[] choice=[place.First with {Fields=k},place.Second with {Fields=n-k}];
            var check=SampleSwitch(state,gauge,[..choice,new([],deadlines[^1]-n,0,0)],deadlines,cancel);
            if(check.Any(s=>s.Pace is not (>=0 and <=1)) || check[^1].Pace<baseline[^1].Pace) continue;
            double mean=Mean(check);
            if(mean<=best || Budget.Paused) continue;
            best=mean;
            verifiedSwitch=choice;
        }
        return practice;
#endif
    }
}
#endif
