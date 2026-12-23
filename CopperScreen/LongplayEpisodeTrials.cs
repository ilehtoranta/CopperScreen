using CopperPlay;
using CopperMod.Amiga.Lightweight;

namespace CopperScreen;

internal sealed partial class CopperScreenGameLongplay
{
    internal sealed partial class Episode
    {
        private static int[] Active(GameLongplayAction[] actions) => Enumerable.Range(0,actions.Length)
            .Where(i=>actions[i].Kind!="wait" && actions[i].Control!="move").TakeLast(2).ToArray();

        internal int Try(ExperimentRequest<GameLongplayAction> request,EpisodeLimits limits,int horizon=60)
        {
            var a=request.Action.Inputs;
            if(!LongplayTrialPlan.ValidActions(a,true) || a.Any(x=>!x.Supported(game.IsCd32))) throw new InvalidDataException("Invalid episode input.");
            var active=Active(a);
            int length=a.Sum(x=>x.Frames+1), copies=1+Math.Max(1,active.Length);
            int elapsed=game.Fields+Search.Positions[request.Parent].Time+length;
            if(elapsed>MaxFields || game.Steps.Count+Search.Route(request.Parent).Sum(n=>n.Action!.Inputs.Length)+a.Length>MaxSteps)
                throw new InvalidDataException("Route exceeds the journal limit.");
            horizon=Math.Min(horizon,MaxFields-elapsed);
            int cost=copies*(length+horizon);
            if(Search.Limit(limits)!=null || cost+Search.Fields>limits.Fields ||
                copies+Search.Transitions>limits.Transitions) return -1;

            var start=Snapshot(request.Parent);
            using var branch=Copy(start);
            var before=Picture(branch,Width,Height);
            var pictures=new List<string>();
            var sound=new SoundProbe();
            var omissions=new List<SoundProbe>();
            void Capture(LightweightA500Machine m,SoundProbe probe)
            {
                StepPrivate(m);
                probe.Add(m.AudioSamples.Span);
            }
            foreach(var input in a)
            {
                GameLongplayAction.Apply(branch,input,()=>Capture(branch,sound));
                pictures.Add(Digest(branch));
            }
            var end=SaveMachine(branch);
            int[] times=[..new[]{0,12,24,60,180,360,horizon}.Where(x=>x<=horizon).Distinct()];
            int[][] Sample(LightweightA500Machine m,SoundProbe probe)
            {
                int time=0;
                var outputs=new List<int[]>();
                foreach(int sample in times)
                {
                    while(time<sample) { Capture(m,probe); time++; }
                    outputs.Add(Picture(m,Width,Height));
                }
                return outputs.ToArray();
            }

            var actual=Sample(branch,sound);
#if COPPERPLAY_COLD
            var omitted=coldObserver==null ? null : new List<int[]>();
#endif
            var labels=new HashSet<string>();
            CameraMotion camera=default;
            ChangeRegions? residuals=null;
            HashSet<string>? effects=null;
            // Each active press has its own matched omission. Preserve target
            // motion, all other presses and every release field.
            foreach(int omit in active.DefaultIfEmpty(-1))
            {
                using var sham=Copy(start);
                var reference=new SoundProbe();
                omissions.Add(reference);
                for(int i=0;i<a.Length;i++)
                {
                    var input=a[i];
                    if(i==omit || omit<0) input=input.Kind=="mouse" && omit>=0 ?
                        input with { Control="move" } : new("wait","",input.Frames);
                    GameLongplayAction.Apply(sham,input,()=>Capture(sham,reference));
                }
                var matched=Sample(sham,reference);
#if COPPERPLAY_COLD
                omitted?.Add(matched[0]);
                omitted?.Add(matched[^1]);
#endif
                // Cursor relocation alone can look like motion or a persistent
                // edit. Only the next survey can confirm the recovered menu.
                if(request.Action.RestoresControl) continue;
                bool travel=active.Length==0 && a.Any(input=>input.Kind=="mouse");
                var detected=Measure(before,actual,matched,labels,out var shift,out var region,travel);
                if(residuals==null) residuals=region;
                else residuals.Intersect(region);
                if(shift!=default) camera=shift;
                if(effects==null) effects=detected;
                else effects.IntersectWith(detected);
            }
            var movement=CameraMotion.Detect(before,actual[0],Width,Height);
            bool cut=actual[0].Where((p,i)=>p!=before[i]).Count()>before.Length/3 && movement==default;
            var obs=new Observation([..effects ?? [],..labels,..(cut ? new[]{"scene"} : Array.Empty<string>())],
                ["scene"],Conditions(actual[0]));
            var localized=residuals?.Read(effects!.Contains("motion"),effects.Contains("structure"),
                Search.Focus(request.Parent,request.Action.Target)?.Origin);
            var cues=sound.Compare(omissions.ToArray());
            // Investigate unexplained cues using already simulated frames.
            // Include shared events, which may have occurred out of view.
            // These are temporal observations, never input-effect labels.
            if(!request.Action.RestoresControl)
            for(int i=0;i<cues.Length;i++)
            {
                var cue=cues[i];
                if(!cue.Shared && effects is {Count:>0} && cue.Field<=length) continue;
                int k=Array.FindIndex(times,t=>length+t>=cue.Field+6);
                if(k<0) k=times.Length-1;
                int prior=Array.FindLastIndex(times,t=>length+t<cue.Field);
                var from=prior<0 ? before : actual[prior];
                int changed=0;
                for(int j=0;j<from.Length;j++) if(from[j]!=actual[k][j]) changed++;
                var counters=Conditions(actual[k]);
                cues[i]=cue with {FollowUp=new(length+times[k],changed,counters[..Math.Min(256,counters.Length)])};
            }
            var result=new TrialResult(obs,[],labels.ToArray(),pictures.ToArray(),length,cost,copies,cut)
                { Camera=camera,Change=cut || localized is { Actual:null,Edit:null } ? null : localized,
                    Sounds=cues };
            int id=Search.Observe(request,result);
#if COPPERPLAY_COLD
            if(omitted!=null && horizon>=12)
                ObserveCold(id,request.Parent,before,actual[0],actual[^1],omitted,horizon);
#endif
            var parent=Search.Positions[request.Parent];
            parent.Visual??=ObserveVisual(VisualMemory.Empty,before,default);
            Search.Positions[id].Visual=ObserveVisual(cut ? VisualMemory.Empty : parent.Visual,actual[0],movement);
            if(cache.Count>=6) cache.Remove(cache.Keys.First());
            cache[id]=end;
            return id;
        }

        private static string Conditions(int[] pixels) => string.Join(",",Read(pixels)
            .Where(x=>x.Quality>=80).Take(16).Select(x=>$"{x.X},{x.Y}={x.Digits}"));

        private static ScreenNumber[] Read(int[] p) => LongplayNumbers.Read(p,Width,Height);

        private static VisualMemory ObserveVisual(VisualMemory prior,int[] pixels,CameraMotion shift) =>
            prior.Observe(pixels,Width,Read(pixels).Where(n=>n.Quality>=80 && n.Digits.Length<=18)
                .Select(n=>new Indicator("number",n.X,n.Y,n.Width,n.Height,n.Value)),shift);

        internal static HashSet<string> Measure(int[] before,int[][] actual,int[][] matched,HashSet<string> labels) =>
            Measure(before,actual,matched,labels,out _,out _);

        private static HashSet<string> Measure(int[] before,int[][] actual,int[][] matched,HashSet<string> labels,
            out CameraMotion camera,out ChangeRegions regions,bool travel=false)
        {
            var effects=new HashSet<string>();
            int middle=Math.Max(0,actual.Length-2);
            camera=default;
            regions=new();
            // Each omission has its own frame of reference. Never mutate
            // actual samples shared with other comparisons or scene review.
            actual=(int[][])actual.Clone();
            foreach(int k in new[]{0,middle,actual.Length-1}.Distinct())
            {
                var shift=CameraMotion.Detect(matched[k],actual[k],Width,Height);
                if(shift==default) continue;
                camera=shift;
                actual[k]=shift.Compensate(matched[k],actual[k],Width);
            }
            var change=TrialEffect.Compare(actual[0],matched[0],actual[middle],matched[middle],actual[^1],matched[^1]);
            if(change.Delayed==0 && change.Immediate==0) return effects;
            var mid=Read(actual[middle]);
            var end=Read(actual[^1]);
            var controlMid=Read(matched[middle]);
            var controlEnd=Read(matched[^1]);
            var original=Read(before);
            var counters=LongplayCounters.Compare(original,mid,end,controlMid,controlEnd);
            foreach(var c in counters) labels.Add($"counter {c.X},{c.Y} {c.Difference:+0;-0}");
            // Locate text in both branches. A disappearing status label or
            // rolling digit can otherwise look like a moving object.
            var ui=new List<LongplayWords.Bounds>();
            // Moving without a press can change a cursor's shape after it
            // leaves an object. Mask small initial difference clusters only
            // on these trials. Keep delayed changes elsewhere observable.
            if(travel && camera==default && change.Immediate>0)
            {
                var cells=new HashSet<(int X,int Y)>();
                const int size=16;
                for(int i=0;i<before.Length;i++)
                    if(actual[0][i]!=matched[0][i]) cells.Add((i%Width/size,i/Width/size));
                if(cells.Count*size*size<=before.Length/16)
                    foreach(var (x,y) in cells)
                        ui.Add(new((x-1)*size,(y-1)*size,(x+2)*size,(y+2)*size));
            }
            foreach(int sample in new[]{0,middle,actual.Length-1}.Distinct())
            {
                foreach(var word in LongplayWords.Changed(actual[sample],matched[sample],Width,Height,ui))
                    labels.Add("label "+word);
                LongplayWords.Changed(matched[sample],actual[sample],Width,Height,ui);
            }
            // A single sprite can resemble a digit. Require a field at the
            // same location before the action or in both matched branches.
            void MaskNumbers(ScreenNumber[] sample,ScreenNumber[] other)
            {
                foreach(var n in sample)
                {
                    if(n.Quality<80) continue;
                    bool Same(ScreenNumber b)=>b.Quality>=80 && n.SameField(b);
                    if(original.Any(Same) || other.Any(Same))
                        ui.Add(new(n.X-2,n.Y-2,n.Right+2,n.Y+n.Height+2));
                }
            }
            MaskNumbers(mid,controlMid);
            MaskNumbers(controlMid,mid);
            MaskNumbers(end,controlEnd);
            MaskNumbers(controlEnd,end);

            // Require a new difference after the press and evidence at
            // both later samples. Ignore an immediate highlight fading out.
            int stable=0,movingMid=0,movingEnd=0;
            for(int i=0;i<before.Length;i++)
            {
                if(actual[0][i]!=matched[0][i]) continue;
                bool atMid=actual[middle][i]!=matched[middle][i], atEnd=actual[^1][i]!=matched[^1][i];
                if(!atMid && !atEnd) continue;
                bool covered=false;
                foreach(var box in ui)
                    if(box.Contains(i%Width,i/Width)) { covered=true; break; }
                if(covered) continue;
                regions.Add(i%Width,i/Width,actual[0][i],actual[middle][i],actual[^1][i],matched[middle][i],matched[^1][i]);
                if(actual[middle][i]==actual[^1][i] && matched[middle][i]==matched[^1][i]) stable++;
                else
                {
                    if(atMid) movingMid++;
                    if(atEnd) movingEnd++;
                }
            }
            if(stable>=16) effects.Add("structure");
            if(movingMid>=8 && movingEnd>=8 && movingMid+movingEnd>=32) effects.Add("motion");
            if(change.Immediate>0) labels.Add("response");
            return effects;
        }

        private async Task<bool> Verify(int index,IEpisodeAdvisor advisor)
        {
            // Recreate the complete recording, including the accepted prefix.
            // The live machine stays untouched until the final ownership swap.
            using var source=new MemoryStream(game._origin,false);
            var m=(game._replaySeed??game._machine).CreateStateCandidate(source);
            bool keep=false;
            try
            {
                if(Digest(m)!=game._originPicture) throw new InvalidDataException("Episode replay origin mismatch.");
                var route=Search.Route(index).SelectMany(n=>n.Action!.Inputs.Zip(n.Result.Pictures,
                    (a,p)=>new GameLongplayStep(a,p))).ToArray();
                var images=new List<byte[]> { Preview(m) };
                int remaining=game.Steps.Count+route.Length;
                foreach(var step in game.Steps.Concat(route))
                {
                    if(remaining is 3 or 1) images.Add(Preview(m));
                    if(step.Swap is { } disk) Swap(m,game._swapImages[disk],()=>StepPrivate(m));
                    else GameLongplayAction.Apply(m,step.Action,()=>StepPrivate(m));
                    if(Digest(m)!=step.Picture) throw new InvalidDataException("Episode replay mismatch.");
                    remaining--;
                }
                images.Add(Preview(m));
                using(var later=Copy(SaveMachine(m)))
                {
                    for(int i=0;i<60;i++) StepPrivate(later);
                    images.Add(Preview(later));
                }
                EpisodeReview review;
                try { review=await advisor.Check(game.Goal,images.ToArray(),cancel).ConfigureAwait(false); }
                catch(Exception e) when(e is System.Text.Json.JsonException or KeyNotFoundException or
                    FormatException or InvalidOperationException or OverflowException)
                { review=new(Review.Uncertain,[],"Invalid review"); }
                cancel.ThrowIfCancellationRequested();
                if(game.Budget.Paused) return false;
                bool verified=Completion.Verified(true,review.Verdict,images.Count,review.References)
                    && review.References.Any(i=>i>0 && i<images.Count-1) && !string.IsNullOrWhiteSpace(review.Evidence);
                Search.Positions[index].ReviewEvidence=review.Evidence;
                if(!verified)
                {
                    Search.Positions[index].Review=review.Verdict==Review.Incomplete ?
                        nameof(Review.Incomplete) : nameof(Review.Uncertain);
                    return false;
                }
                var previous=game._machine;
                game._machine=m;
                keep=true;
                game._steps.AddRange(route);
                game.Fields+=Search.Positions[index].Time;
                game._beforeMove=images[^3];
                game.lastBeam=null;
                game.lastSurvey=null;
                game.Milestones=LongplayMilestoneTrack.Empty;
                previous.Dispose();
                Search.Positions[index].Review=nameof(Review.Complete);
                return true;
            }
            finally { if(!keep) m.Dispose(); }
        }

        // A button is the same control across different aims and timings.
        // Direct targeting, camera navigation and waiting remain available
        // without consuming the untested-button allocation.
        internal static string? ControlId(Experiment<GameLongplayAction> action) =>
            action.RestoresControl ? null : action.Control switch
            {
                "key" or "joystick" => action.Control+":"+action.Target,
                var name when name.StartsWith("click:",StringComparison.Ordinal) => name,
                _ => null
            };

        internal async Task<string> Run(IEpisodeAdvisor? advisor,EpisodeLimits limits,
            IProgress<EpisodeProgress>? progress=null)
        {
            if(advisor!=null) game.Budget.State ??= new();
            while(true)
            {
                cancel.ThrowIfCancellationRequested();
                if(game.Budget.Paused) return "advice budget";
                int last=Search.Positions.Count-1;
                if(last>0 && Search.Candidate(last) && advisor!=null)
                {
                    Save();
                    if(!game.Budget.CanRequest) return "candidate pending review";
                    if(await Verify(last,advisor).ConfigureAwait(false)) return "verified";
                    if(game.Budget.Paused) return "candidate pending review";
                    Save();
                }
                if(Search.Limit(limits) is { } stopped) return stopped.Reason;
                int parent=Search.Next(limits,out var request,ControlId);
                if(parent<0) return "no remaining route within limits";
                var n=Search.Positions[parent];
                if(request==null)
                {
                    if(n.PendingChoices==null)
                    {
                        int reserve=parent==0 ? RootSurveyReserve : SurveyReserve;
                        if(limits.Fields-Search.Fields<reserve || n.SurveyFields+reserve>MaxSurveyFields)
                            return "survey budget";
                        var menu=Choices(parent);
                        if(!menu.Any(a=>a.RestoresControl)) PreviewControls(parent,menu,limits);
                        n.PendingChoices=menu;
                    }
                    var choices=n.PendingChoices;
                    var repair=choices.FirstOrDefault(a=>a.RestoresControl);
                    if(repair==null && advisor!=null && choices.Length>0 && !n.Consulted &&
                        (parent==0 || parent-Search.Positions.FindLastIndex(p=>p.Consulted)>=6))
                    {
                        if(game.Budget.Requests+2>game.Budget.Limits.MaxRequests ||
                            game.Budget.EstimatedUsd+2*game.Budget.ReviewReserve>game.Budget.Limits.BudgetUsd)
                        {
                            Save();
                            return "advice budget";
                        }
                        using var at=Copy(Snapshot(parent));
                        var recent=Search.Route(parent).TakeLast(8).Select(p=>new
                        {
                            p.Time,p.Action?.Control,p.Action?.Target,p.Action?.Timing,p.Action?.Hold,p.Effects,p.Result.Camera,
                            p.Result.Activation,p.Result.Sounds,p.Result.Elapsed,p.Reason,p.Review
                        }).ToArray();
                        var trials=Search.Positions.Skip(1).ToLookup(p=>ControlId(p.Action!));
                        var coverage=choices.Select(ControlId).OfType<string>().Distinct().Select(id=>new
                        {
                            id, attempts=trials[id].Count(),
                            activationOnly=trials[id].Count(p=>p.Result.Activation.Length>0 && p.Effects.Length==0),
                            effects=trials[id].SelectMany(p=>p.Effects).Distinct()
                        });
                        var forecasts=choices.Select(a=>new {a.Control,a.Target,a.Timing,model=Search.Forecast(parent,a)})
                            .Where(x=>x.model.Localized>0 || x.model.RepeatPenalty>0)
                            .OrderByDescending(x=>Math.Abs(x.model.ExpectedGain)+x.model.RepeatPenalty).Take(6);
                        var evidence=new {plan=Search.Plan(parent),routes=n.Routes,forecasts,controlPreviews=n.Previews,recent,coverage,
                            consequences=Search.Consequences().TakeLast(6).Select(f=>new {
                                Search.Positions[f.Event].Action!.Control,Search.Positions[f.Event].Action!.Target,
                                f.Evidence,f.Direction,delay=Search.Positions[f.Observed].Time-Search.Positions[f.Event].Time}),
                            soundHistory=Search.Sounds().Evidence().OrderByDescending(s=>Math.Abs(s.Weight))
                                .ThenByDescending(s=>s.Parents+s.Shared).Take(8),
                            indicators=n.Visual?.Indicators.Where(f=>f.Samples>=2 && f.Missing==0 && f.Changes>0).Take(8),
                            objects=n.Visual?.Objects.Where(t=>t.Samples>=2 && t.Missing==0)
                                .OrderByDescending(t=>t.Dx!=0 || t.Dy!=0).Take(8),
                            controls=Search.Controls().TakeLast(16),objectives=Search.Objectives(parent).TakeLast(12),conditions=n.Result.After.Conditions};
                        EpisodeAnswer answer;
                        Save();
                        try { answer=await advisor.Advise(game.Goal,Preview(at),choices,evidence,cancel).ConfigureAwait(false); }
                        catch(Exception e) when(e is System.Text.Json.JsonException or KeyNotFoundException or
                            FormatException or InvalidOperationException or OverflowException)
                        { answer=new([],false); }
                        if(game.Budget.Paused) return "advice budget";
                        n.Advice=answer.Predictions.Where(h=>choices.Any(c=>c.Target==h.Target && c.Control==h.Control)).Take(4).ToArray();
                        if(answer.PossibleFinish && parent!=0 && n.Review==null &&
                            await Verify(parent,advisor).ConfigureAwait(false)) return "verified";
                        if(game.Budget.Paused) return "candidate pending review";
                        n.Consulted=true;
                    }
                    n.Choices=choices;
                    n.PendingChoices=null;
                    if(repair==null)
                    {
                        Save();
                        continue;
                    }
                    // This is a real private trial, charged to all the same
                    // budgets. The next iteration checks for a finish before
                    // surveying the recovered position for advice.
                    request=new(parent,repair,"recover measured control");
                }
                int id=Try(request,limits,n.Advice.Any(h=>h.Control==request.Action.Control &&
                    h.Target==request.Action.Target && h.Effect=="structure") ? 360 : 60);
                if(id<0) return "simulation budget";
                Save();
                progress?.Report(new(id,Search.Positions[id].Time,request.Reason));
            }
        }
    }
}
