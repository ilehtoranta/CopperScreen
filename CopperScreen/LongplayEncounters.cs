using CopperPlay;
using System.Text.Json;

namespace CopperScreen;

internal sealed partial class CopperScreenGameLongplay
{
#if COPPERPLAY_ENCOUNTERS
    private EncounterTracker encounters=new();

    internal InputSegment? EncounterControl(InputSegment proposed,CancellationToken cancel,Action? onTrial=null,Action<object>? evidence=null,InputSegment? replayAlternative=null)
    {
        // Matched offline retests must evaluate the recorded pair even when
        // a newer tracker proposes different candidates. Never use in performance.
        if(replayAlternative!=null && (Knowledge?.Practice!=true || evidence==null))
            throw new InvalidOperationException("Retest requires practice and an evidence sink.");
        var candidates=replayAlternative==null ? encounters.Candidates : Array.Empty<Encounter>();
        if(Knowledge==null || Budget.Paused ||
           encounters.Gauge is not {} gauge || Steps.Count==0 || proposed.Held.Length==0 ||
           proposed.Fields is <3 or >60 || !DemonstrationPolicy.Movable(proposed)) return null;
        string section=PaceScope(),source=Steps[^1].Picture;
        var known=candidates.Select(pair=>trajectories.Encounters.Predict(section,source,pair,proposed))
            .OfType<RouteChoice>().ToArray();
        if(known.Length>0) return known.All(k=>DemonstrationPolicy.Same(k.Input,known[0].Input)) ? known[0].Input : null;
        if(!Knowledge.Practice || !SupportsTrials || Direct is not {Length:0}) return null;

        if(gauge.Values[^1]==null || gauge.Values[^2]==null) return null;
        // A familiar approach may suggest a new test even if tracks are occluded.
        var history=encounters.History;
        double entry=gauge.Values[^1]!.Value/(double)gauge.Extent;
        double trend=entry-gauge.Values[^2]!.Value/(double)gauge.Extent;
        var suggested=replayAlternative ?? trajectories.Encounters.SuggestTrial(section,history,entry,trend,proposed);
        if(candidates.Length==0 && suggested==null) return null;
        var other=suggested ??
            transitions.TakeLast(48).Reverse().Select(t=>t.Input)
            .Where(a=>a.Held.Length>0 && DemonstrationPolicy.Movable(a) && !DemonstrationPolicy.Same(a,proposed))
            .GroupBy(a=>string.Join("+",a.Held.Order(StringComparer.Ordinal)))
            .Where(g=>g.Count()>=2).Select(g=>g.First()).FirstOrDefault();
        if(other==null) return null;
        using var state=new MemoryStream();
        // Every pair is observed on the same two branches. Do not fork
        // again for each object or count simultaneous encounters as replicas.
        int[] deadlines=[];
        Dictionary<InputSegment,EncounterSample[]> sampled=[];
        EncounterSample[] Sample(InputSegment[] plan,int[] times)
        {
            if(sampled.TryGetValue(plan[0],out var cached)) return cached;
            if(sampled.Count==0) { deadlines=times; onTrial?.Invoke(); }
            return sampled[plan[0]]=Trace(plan,times,false);
        }
#if COPPERPLAY_ADAPTIVE_ENCOUNTERS
        List<List<ObjectTrack[]>>? detections=evidence==null ? null : [];
#endif
        EncounterSample[] Trace(InputSegment[] plan,int[] times,bool dense)
        {
            var view=encounters.View;
#if COPPERPLAY_ADAPTIVE_ENCOUNTERS
            List<ObjectTrack[]>? frames=null;
            if(dense) {frames=[];detections?.Add(frames);}
#endif
            int previous=encounters.Interval,elapsed=0;
#if COPPERPLAY_ADAPTIVE_ENCOUNTERS
            List<ObjectTrack[]> paths=[],additional=[];
            List<ObjectGroup[]> groups=[];
#else
            List<ObjectTrack[]> paths=[];
#endif
            List<Indicator[]> bars=[];
            var scenes=Simulate(state,plan,times,cancel,bars,pixels=>
            {
                if(dense)
                {
                    int deadline=times[paths.Count],interval=deadline-elapsed;
                    view=view.AtInterval(previous,interval);
                    elapsed=deadline;
                    previous=interval;
                }
#if COPPERPLAY_ADAPTIVE_ENCOUNTERS
                view=frames==null ? view.Observe(pixels,Width) : view.ObserveWithDetections(pixels,Width,frames.Add);
                paths.Add(view.Objects);
                if(dense) {additional.Add(view.MeasuredReserve());groups.Add(view.Groups);}
            });
            var samples=scenes.Select((s,i)=>new EncounterSample(paths[i],s,
                gauge.Read(bars[i])/(double)gauge.Extent)
                {Additional=dense ? additional[i] : [],Groups=dense ? groups[i] : []}).ToArray();
            if(frames!=null) TrackContinuity.Extend(samples,frames,times);
            return samples;
#else
                view=view.Observe(pixels,Width);
                paths.Add(view.Objects);
            });
            return scenes.Select((s,i)=>new EncounterSample(paths[i],s,
                gauge.Read(bars[i])/(double)gauge.Extent)).ToArray();
#endif
        }
        var alternative=other with {Fields=proposed.Fields};
        if(candidates.Length==0)
        {
            var times=EncounterProbe.Deadlines(proposed.Fields);
            if(times[^1]>MaxFields-Fields) return null;
            InputSegment release=new([],times[^1]-proposed.Fields,0,0);
            Sample([proposed,release],times);
            Sample([alternative,release],times);
        }
        var results=candidates.Select(pair=>(Pair:pair,Effect:EncounterProbe.Compare(section,source,pair,proposed,
            alternative,MaxFields-Fields,Sample,cancel))).Where(r=>r.Effect!=null).Take(2).ToArray();
        if(sampled.Count!=2 || Budget.Paused) return null;
        var place=EncounterMemory.Evaluate(section,source,history,entry,trend,proposed,alternative,
            deadlines,sampled[proposed],sampled[alternative]);
        if(place!=null)
        {
#if COPPERPLAY_ADAPTIVE_ENCOUNTERS
            var trial=ObjectAttribution.Experiment(place,encounters.View.Objects,(plan,times)=>Trace(plan,times,true),cancel)
                with {OriginGroups=encounters.View.Groups};
            var assessment=ObjectAttribution.Assess(trial,place);
            place=place with {Cause=assessment.Cause,Exposure=assessment.Exposure};
            evidence?.Invoke(new {place,trial,detections,encounters.View,encounters.Interval,assessment.Reason,assessment.AnchorField,assessment.LateTracks,
#else
            var trial=ObjectAttribution.Experiment(place,encounters.View.Objects,(plan,times)=>Trace(plan,times,true),cancel);
            var assessment=ObjectAttribution.Assess(trial,place);
            place=place with {Cause=assessment.Cause};
            evidence?.Invoke(new {place,trial,assessment.Reason,assessment.AnchorField,assessment.LateTracks,
#endif
                assessment.PrimaryEvidence,assessment.RepeatEvidence,assessment.Original,assessment.Reordered});
        }
        var effect=results.Length==1 ? results[0].Effect : null;
        if(effect==null && place==null) return null;
        bool Store(EncounterMemory m)
        {
            bool changed=effect!=null && m.Learn(effect);
            if(place!=null) changed|=m.LearnPlace(place);
            return changed;
        }
        if(trajectoryPath!=null)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(trajectoryPath)!);
            using var lease=new FileStream(trajectoryPath+".lock",FileMode.OpenOrCreate,FileAccess.Write,FileShare.None);
            var shared=ReadTrajectories(null);
            if(Store(shared.Encounters))
                CopperScreenAtomicFile.Write(trajectoryPath,JsonSerializer.SerializeToUtf8Bytes(shared),true);
        }
        if(Store(trajectories.Encounters) && trajectoryPath!=null) PinTrajectories();
        if(place!=null) return place.MeanGain>0 ? proposed : alternative;
        return trajectories.Encounters.Predict(section,source,results[0].Pair,proposed)?.Input;
    }
#else
    internal InputSegment? EncounterControl(InputSegment proposed,CancellationToken cancel,Action? onTrial=null,Action<object>? evidence=null,InputSegment? replayAlternative=null)=>
        throw new NotSupportedException("The selected CopperPlay package lacks encounter learning.");
#endif
}
