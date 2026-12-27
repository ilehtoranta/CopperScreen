using CopperPlay;
using System.Text.Json;

namespace CopperScreen;

internal sealed partial class CopperScreenGameLongplay
{
#if COPPERPLAY_ENCOUNTERS
    private EncounterTracker encounters=new();
#if COPPERPLAY_EARLY_EXPERIMENTS
    private sealed record ApproachFork(EncounterTracker Owner,int Step,int Fields,string Source,string Section,
        VisualMemory View,int Interval,byte[][] History,PaceTrace Gauge);
    private ApproachFork? approachFork;
    private readonly MemoryStream approachState=new();

    private void CaptureApproach(GameLongplayAction action)
    {
        approachFork=null;
        if(_restoring || recallingBoundary || Knowledge is not {Practice:true} || Budget.Paused ||
           !SupportsTrials || Steps.Count==0 || action.Frames is <1 or >60 ||
           encounters.Gauge is not {} gauge || gauge.Values[^1]==null || gauge.Values[^2]==null) return;
        approachState.SetLength(0);
        _machine.SaveLongplayState(approachState);
        if(approachState.Length is 0 or >MaxOriginBytes) return;
        approachFork=new(encounters,Steps.Count,Fields,Steps[^1].Picture,PaceScope(),encounters.View,
            encounters.Interval,encounters.History,gauge);
    }
#endif

    internal InputSegment? EncounterControl(InputSegment proposed,CancellationToken cancel,Action? onTrial=null,Action<object>? evidence=null,InputSegment? replayAlternative=null)=>
        SelectEncounter(proposed,cancel,out _,onTrial,evidence,replayAlternative);

    private InputSegment? SelectEncounter(InputSegment proposed,CancellationToken cancel,out InputSegment[]? verifiedSwitch,
        Action? onTrial=null,Action<object>? evidence=null,InputSegment? replayAlternative=null)
    {
        verifiedSwitch=null;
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
#if COPPERPLAY_CROSS_HORIZON
        List<SwitchRecording> recordings=[];
        int[] studyMarks=ObjectAttribution.ObservationFields(proposed.Fields);
#endif
        EncounterSample[] Trace(InputSegment[] plan,int[] times,bool dense)
        {
            var path=TraceFrom(state,encounters.View,encounters.Interval,gauge,plan,times,dense);
#if COPPERPLAY_CROSS_HORIZON
            // Earlier approach forks have a different origin and never enter this archive.
            if(dense && times.SequenceEqual(studyMarks)) recordings.Add(new(plan,path));
#endif
            return path;
        }

        EncounterSample[] TraceFrom(MemoryStream snapshot,VisualMemory view,int previous,PaceTrace meter,
            InputSegment[] plan,int[] times,bool dense)
        {
#if COPPERPLAY_ADAPTIVE_ENCOUNTERS
            List<ObjectTrack[]>? frames=null;
            if(dense) {frames=[];detections?.Add(frames);}
#endif
            int elapsed=0;
#if COPPERPLAY_ADAPTIVE_ENCOUNTERS
            List<ObjectTrack[]> paths=[],additional=[];
            List<ObjectGroup[]> groups=[];
#else
            List<ObjectTrack[]> paths=[];
#endif
            List<Indicator[]> bars=[];
            var scenes=Simulate(snapshot,plan,times,cancel,bars,pixels=>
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
                meter.Read(bars[i])/(double)meter.Extent)
                {Additional=dense ? additional[i] : [],Groups=dense ? groups[i] : []}).ToArray();
            if(frames!=null) TrackContinuity.Extend(samples,frames,times);
            return samples;
#else
                view=view.Observe(pixels,Width);
                paths.Add(view.Objects);
            });
            return scenes.Select((s,i)=>new EncounterSample(paths[i],s,
                meter.Read(bars[i])/(double)meter.Extent)).ToArray();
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
#if COPPERPLAY_EARLY_EXPERIMENTS
        PlaceEffect? earlierPlace=null;
#endif
        if(place!=null)
        {
#if COPPERPLAY_ADAPTIVE_ENCOUNTERS
            var trial=ObjectAttribution.Experiment(place,encounters.View.Objects,(plan,times)=>Trace(plan,times,true),cancel)
                with {OriginGroups=encounters.View.Groups};
#if COPPERPLAY_EARLY_EXPERIMENTS
            trial=ObjectAttribution.ExploreBypasses(trial,place,(plan,marks)=>Trace(plan,marks,true),cancel,trajectories.Encounters);
#endif
            var assessment=ObjectAttribution.Assess(trial,place);
            place=place with {Cause=assessment.Cause,Exposure=assessment.Exposure};
#if COPPERPLAY_EARLY_EXPERIMENTS
            place=place with {Bypass=assessment.Bypass?.Timing};
            object? earlier=null;
            var primaryDetections=detections;
            if(approachFork is {} fork && fork.Owner==encounters && fork.Step==Steps.Count-1 &&
               fork.Source==Steps[^2].Picture && fork.Source!=source && fork.Section==section && !Budget.Paused &&
               VisualMemory.SameField(gauge.Gauge,fork.Gauge.Gauge))
            {
                int lead=Fields-fork.Fields;
                int duration=ObjectAttribution.EarlierDuration(assessment,lead,proposed.Fields);
                if(duration>0 && EncounterProbe.Deadlines(duration)[^1]<=MaxFields-fork.Fields)
                {
                    detections=evidence==null ? null : [];
                    var first=proposed with {Fields=duration};
                    var second=alternative with {Fields=duration};
                    var times=EncounterProbe.Deadlines(duration);
                    InputSegment idle=new([],times[^1]-duration,0,0);
                    EncounterSample[] Earlier(InputSegment[] inputs,int[] marks,bool dense)=>
                        TraceFrom(approachState,fork.View,fork.Interval,fork.Gauge,inputs,marks,dense);
                    // Track the approach even if the earlier response is too weak
                    // for a full experiment. Reuse these exact paths if it qualifies.
                    var fields=ObjectAttribution.ObservationFields(duration);
                    InputSegment[] left=[first,idle],right=[second,idle];
                    var a=Earlier(left,fields,true);
                    var b=Earlier(right,fields,true);
                    EncounterSample[] AtMarks(EncounterSample[] path)=>
                        times.Select(t=>path[Array.BinarySearch(fields,t)]).ToArray();
                    EncounterSample[] SampleEarlier(InputSegment[] plan,int[] marks)
                    {
                        if(marks.SequenceEqual(fields))
                        {
                            if(plan.SequenceEqual(left)) return a;
                            if(plan.SequenceEqual(right)) return b;
                        }
                        return Earlier(plan,marks,true);
                    }
                    double initial=fork.Gauge.Values[^1]!.Value/(double)fork.Gauge.Extent;
                    earlierPlace=EncounterMemory.Evaluate(section,fork.Source,fork.History,initial,
                        initial-fork.Gauge.Values[^2]!.Value/(double)fork.Gauge.Extent,first,second,times,AtMarks(a),AtMarks(b));
                    AttributionTrial? earlyTrial=null;
                    AttributionResult? outcome=null;
#if COPPERPLAY_TIMING_STUDY
                    TimingStudy? timing=null;
#endif
                    if(earlierPlace!=null)
                    {
                        earlyTrial=ObjectAttribution.Experiment(earlierPlace,fork.View.Objects,
                            SampleEarlier,cancel) with {OriginGroups=fork.View.Groups};
                        earlyTrial=ObjectAttribution.ExploreBypasses(earlyTrial,earlierPlace,SampleEarlier,cancel,trajectories.Encounters);
                        outcome=ObjectAttribution.Assess(earlyTrial,earlierPlace);
                        earlierPlace=earlierPlace with {Cause=outcome.Cause,Exposure=outcome.Exposure,Bypass=outcome.Bypass?.Timing};
#if COPPERPLAY_TIMING_STUDY
                        var prior=Steps[^1].Action;
                        timing=ObjectAttribution.StudyTiming(assessment.ExperimentResult?.Retry,
                            new(prior.Held(),lead,prior.X,prior.Y),place,trial,earlierPlace,earlyTrial,
                            (inputs,marks)=>Earlier(inputs,marks,false),cancel);
#if COPPERPLAY_PHYSICAL_RESPONSE
                        if(timing?.Evidence is {Explanation:"early input"} measured && !Budget.Paused)
                        {
                            PhysicalResponseProbe ObserveResponse(InputSegment[] plan,int[] marks)
                            {
                                var probe=new PhysicalResponseProbe(fork.View.Objects,Width);
                                int[] current=[];
                                Simulate(approachState,plan,marks,cancel,observe:pixels=>current=pixels,
                                    sampled:(_,machine)=>
                                    {
                                        var value=fork.Gauge.Read(paceReader.Read(current,Width,false));
                                        probe.Add(value/(double)fork.Gauge.Extent,current,machine.AudioSamples.Span);
                                    });
                                return probe;
                            }
                            var response=ObjectAttribution.StudyResponse(measured,first,second,ObserveResponse,cancel);
                            timing=timing with {Evidence=measured with {Response=response}};
                        }
#endif
                        if(timing!=null)
                            earlierPlace=timing.Evidence==null ? null : earlierPlace with {Timing=timing.Evidence};
#endif
                    }
                    earlier=new {lead,duration,fork.Step,fork.Source,fork.View,fork.Interval,
#if COPPERPLAY_TIMING_STUDY
                        timing,
#endif
                        fields,first,second,a,b,place=earlierPlace,trial=earlyTrial,detections,outcome};
                    detections=primaryDetections;
                }
            }
#endif
#if COPPERPLAY_CROSS_HORIZON
            var switchPractice=ReviewSwitch(state,gauge,place,trial,recordings,deadlines,
                sampled[place.MeanGain>0 ? proposed : alternative],cancel,out verifiedSwitch);
#if COPPERPLAY_ROUTE_TIMING
            // In retryable practice keep the incumbent as the reference.
            // A local win is a proposal for the next whole-section replay.
            if(evidence==null && RetryPoint is {} point && !Budget.Paused &&
               switchPractice?.Selection?.Propose(Steps.Count-point.Boundary) is {} edit)
            {
                RememberSectionEdit(edit);
                verifiedSwitch=null;
            }
#endif
#endif
            evidence?.Invoke(new {place,trial,detections,encounters.View,encounters.Interval,assessment.Reason,assessment.AnchorField,assessment.LateTracks,
#if COPPERPLAY_CROSS_HORIZON
                switchPractice,verifiedSwitch,
#endif
#if COPPERPLAY_EARLY_EXPERIMENTS
                earlier,assessment.Bypass,
#endif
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
#if COPPERPLAY_EARLY_EXPERIMENTS
            if(earlierPlace!=null) changed|=m.LearnPlace(earlierPlace);
#endif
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
