using System.Security.Cryptography;
using System.Text.Json;
using CopperPlay;

namespace CopperScreen;

internal sealed record DirectKnowledge(bool Practice,SemanticMemory Memory,InputSegment[]? Pending=null,bool Reviewing=false,CheckpointSkill? Section=null,string? TrajectoryVersion=null,int TrajectoryStart=0,InputSegment[]? SearchTail=null,PracticeAttempt[]? SetupAttempts=null,RouteEdit? Refinement=null)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
#if COPPERPLAY_ADAPTIVE
    public TeacherResume? Recovery {get;init;}
#else
    public JsonElement? Recovery {get;init;}
#endif

    internal static bool ValidPlan(InputSegment[] plan,bool pad)=>
        plan.Length is >=1 and <=3 && InputMacro.Valid(plan,GameLongplayAction.Available(pad),3,360) &&
        plan.All(p=>p.Fields==plan[0].Fields && (p.Held.Length!=0 || p.X!=0 || p.Y!=0) &&
            new GameLongplayAction("hold",string.Join("+",p.Held),p.Fields,p.X,p.Y).ValidHeld(pad)) &&
        plan.Select(p=>(string.Join("+",p.Held.Order(StringComparer.Ordinal)),p.X,p.Y)).Distinct().Count()==plan.Length;

    internal static bool ValidMemory(SemanticMemory? memory)=>memory?.Evidence is {Count:<=SemanticMemory.Limit} items &&
        memory.Interactions?.Trials is {Count:<=InteractionMemory.Limit} trials &&
        trials.All(t=>InteractionMemory.Valid(t) && ValidPlan([t.First],true) && ValidPlan([t.Second],true) &&
            CopperScreenGameLongplay.ValidText(t.Metric,100)) &&
        items.All(e=>e is {Source.Length:64,Claim:not null,Observation:not null,Difference.Length:>=1 and <=3,Input:not null} &&
            e.Source.All(Uri.IsHexDigit) && CopperScreenGameLongplay.ValidText(e.Claim,140) &&
            CopperScreenGameLongplay.ValidText(e.Observation,180) && ValidPlan([e.Input],true) &&
            e.Difference.All(d=>d>=0 && d<=1));

    private static bool ValidAttempts(PracticeAttempt[]? attempts)=>attempts is {Length:<=4} &&
        attempts.All(a=>a is {Fields:>0,Outcome.Length:64,LastInputs:not null} &&
            InputMacro.Valid(a.LastInputs,GameLongplayAction.Available(true),4,480));

    internal bool Valid()=> (Refinement==null || Practice && !Reviewing && Pending==null &&
        Refinement is {Route.Length:64,Finish.Length:64,Durations:not null} edit &&
        (edit.Donors==null ? edit.Durations.Length==RouteRefinement.Width :
            edit.Durations.Length==RouteRefinement.Span && edit.Donors.Length==RouteRefinement.Span &&
            edit.Donors.All(i=>i is >=0 and <RouteRefinement.Span)) &&
        edit.Start>=TrajectoryStart && edit.Route.All(Uri.IsHexDigit) && edit.Finish.All(Uri.IsHexDigit) &&
        edit.Durations.All(d=>d is >0 and <=InputMacro.MaxDuration)) && (SetupAttempts==null || Practice && Section==null && TrajectoryStart>0 &&
        ValidAttempts(SetupAttempts)) && (SearchTail==null || Practice && InputMacro.Valid(SearchTail,GameLongplayAction.Available(true),8,120) &&
        SearchTail.All(p=>p.X==0 && p.Y==0 && new GameLongplayAction("hold",string.Join("+",p.Held),p.Fields).ValidHeld(true))) && (Section==null || Section.Boundary>0 && (Practice || Section.Attempts is {Length:0} && TrajectoryStart==Section.Boundary) &&
        Section.Prerequisite!=null && CopperScreenGameLongplay.ValidText(Section.Prerequisite,700) &&
        ValidAttempts(Section.Attempts)) && ValidMemory(Memory) && (Pending==null || Practice && ValidPlan(Pending,true));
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
#if COPPERPLAY_PROGRESS_GRAPH
        OpenProgress(directory);
#endif
        if(Knowledge==null) Knowledge=new(practice,ReadMemory());
#if COPPERPLAY_LESSONS
        OpenLessons(directory,scope);
#endif
        OpenTrajectories(scope);
        if(Knowledge.Section is {} section) RestoreSection(scope,section);
        else if(!string.IsNullOrWhiteSpace(Goal))
            LoadPerformance(scope);
    }

    private SemanticMemory ReadMemory()
    {
        if(!File.Exists(knowledgePath)) return new();
        if(new FileInfo(knowledgePath!).Length>128*1024) throw new InvalidDataException("Oversized semantic memory.");
        var memory=JsonSerializer.Deserialize<SemanticMemory>(File.ReadAllBytes(knowledgePath!));
        if(!DirectKnowledge.ValidMemory(memory)) throw new InvalidDataException("Invalid semantic memory.");
        memory!.Interactions.Trials.RemoveAll(t=>!Separates(t.Values));
        return memory;
    }

    internal void BeginComparison(InputSegment[] plan)
    {
        if(Knowledge is not {Practice:true,Pending:null} || !SupportsTrials || Direct is not {Length:0} ||
           plan==null || !DirectKnowledge.ValidPlan(plan,IsCd32)) throw new InvalidDataException("Invalid comparison.");
        Knowledge=Knowledge with {Pending=plan,SearchTail=null};
    }

    internal (VisualComparison Data,byte[] Image,string Source,InteractionTrial Trial,byte[] Sheet,(int X,int Y,double[] Values)[] Counters) CompareDirect(CancellationToken token)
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
        // Keep full-resolution observations for OCR and consistency checks.
        List<ScreenNumber[]> readings=[];
        var trial=InteractionTrial.Run(plan[0],plan.Length>1 ? plan[1] : plan[0],sequence=>
        {
            state.Position=0;
            using var branch=_machine.CreateStateCandidate(state);
            return sequence.Select(input=>
            {
                GameLongplayAction.Apply(branch,new("hold",string.Join("+",input.Held),input.Fields,input.X,input.Y),
                    ()=>{token.ThrowIfCancellationRequested(); Step(branch);});
                var pixels=Picture(branch,Width,Height);
                readings.Add(LongplayNumbers.Read(pixels,Width,Height));
                return pixels;
            }).ToArray();
        },token);
        return (comparison,png.ToArray(),source,trial,InteractionSheet(trial),LongplayCounters.MatchedSeries(readings.ToArray()));
    }

    private static byte[] InteractionSheet(InteractionTrial trial)
    {
        int[] pixels=trial.Sheet(Width,Height);
        foreach(int divisor in new[]{2,3,4,5})
        {
            int w=Width/divisor,h=Height/divisor;
            var scaled=new int[12*w*h];
            for(int y=0;y<4*h;y++)
                for(int x=0;x<3*w;x++)
                    scaled[y*3*w+x]=pixels[(y*Height/h)*3*Width+x*Width/w];
            using var png=new MemoryStream();
            CopperScreenPng.Encode(png,scaled,3*w,4*h);
            if(png.Length<=LongplayContext.MaxImageBytes) return png.ToArray();
        }
        throw new InvalidDataException("Interaction image exceeds the request limit.");
    }

    internal InteractionAdvice[] InteractionAdvice()=>Knowledge?.Memory.Interactions is {Trials.Count:>0} memory
        ? new InteractionMemory {Trials=memory.Trials.Where(t=>Separates(t.Values)).ToList()}.Recall(PaceScope(),Features()) : [];

    private static bool Separates(double[] values)=>Enumerable.Range(3,9).Any(i=>values[i]!=values[i%3]);

    internal sealed record Instrument(string Kind,int X,int Y,double[] Values);
    internal sealed record Reading(string Metric,int Direction,bool Direct,int Instrument,double[] Values);

    internal static Instrument[] Instruments(InteractionTrial trial,(int X,int Y,double[] Values)[] counters)
    {
        var series=counters.Select(c=>new Instrument("number",c.X,c.Y,c.Values)).ToList();
        var frames=trial.Frames.SelectMany(row=>row).ToArray();
        var bars=frames.Select(p=>VisualMemory.ReadBars(p,Width)).ToArray();
        foreach(var field in bars[0])
        {
            var values=new List<double>();
            foreach(var frame in bars)
            {
                var hits=frame.Where(f=>VisualMemory.SameField(field,f)).Take(2).ToArray();
                if(hits.Length!=1 || bars[0].Count(f=>VisualMemory.SameField(hits[0],f))!=1) break;
                values.Add(hits[0].Value);
            }
            if(values.Count==12) series.Add(new(field.Kind,field.X,field.Y,values.ToArray()));
            else if(TrackFill(field,frames,bars) is {} fill)
                series.Add(new(field.Kind,field.X,field.Y,fill));
        }
        return series.Where(s=>trial.Consistent(s.Values) && Separates(s.Values))
            .OrderByDescending(s=>Coverage(s.Values)).Take(8).ToArray();
    }

    // A transparent gauge can cross a textured background. Learn fill
    // colours on clean frames, then require a fixed outline and a single
    // contiguous run anchored to the same end throughout the experiment.
    private static double[]? TrackFill(Indicator field,int[][] frames,Indicator[][] bars)
    {
        bool vertical=field.Kind=="vertical";
        int w=vertical ? field.Height : field.Width,h=vertical ? field.Width : field.Height;
        int Pixel(int i,int x,int y)=>frames[i][(field.Y+(vertical ? x : y))*Width+field.X+(vertical ? y : x)];
        int edge=Pixel(0,0,0);
        HashSet<int> palette=[];
        int samples=0;
        for(int i=0;i<frames.Length;i++)
        {
            for(int x=0;x<w;x++) if(Pixel(i,x,0)!=edge || Pixel(i,x,h-1)!=edge) return null;
            for(int y=0;y<h;y++) if(Pixel(i,0,y)!=edge || Pixel(i,w-1,y)!=edge) return null;
            var hits=bars[i].Where(f=>VisualMemory.SameField(field,f)).ToArray();
            if(hits.Length>1) return null;
            if(hits.Length==0) continue;
            if(hits[0] with {Value=field.Value} != field) return null;
            int background=Pixel(i,-1,h/2);
            if(background!=Pixel(i,w,h/2) || background==edge) continue;
            samples++;
            for(int x=1;x<w-1;x++)
            {
                int colour=Pixel(i,x,h/2);
                if(colour!=edge && colour!=background) palette.Add(colour);
            }
        }
        if(samples<2 || palette.Count==0) return null;
        double[] result=new double[frames.Length];
        bool left=true,right=true;
        for(int i=0;i<frames.Length;i++)
        {
            int first=-1,last=-1;
            for(int x=1;x<w-1;x++)
            {
                int colour=Pixel(i,x,h/2);
                if(!palette.Contains(colour)) continue;
                if(Pixel(i,x,h/2-1)!=colour || Pixel(i,x,h/2+1)!=colour) return null;
                if(first<0) first=x;
                if(last>=0 && last!=x-1) return null;
                last=x;
            }
            if(first<0) return null;
            left &= first<=3;
            right &= last>=w-4;
            if(!left && !right) return null;
            result[i]=last-first+1;
            if(bars[i].Any(f=>VisualMemory.SameField(field,f) && f.Value!=result[i])) return null;
        }
        return result;
    }

    private static int Coverage(double[] values)=>Enumerable.Range(0,3)
        .Sum(c=>Enumerable.Range(1,3).Any(r=>values[3*r+c]!=values[c]) ? c+1 : 0);

    internal static Reading? SelectReading(InteractionTrial trial,Instrument[] instruments,Reading[]? proposals)
    {
        var valid=new List<Reading>();
        if(proposals is not {Length:<=4}) return null;
        foreach(var p in proposals)
        {
            if(p is not {Direction:1 or -1,Metric:not null,Values:not null} || !ValidText(p.Metric,100) ||
                p.Instrument<0 || p.Instrument>instruments.Length || p.Instrument>0 && p.Values.Length!=0) continue;
            var values=p.Instrument==0 ? p.Values : instruments[p.Instrument-1].Values;
            if(trial.Consistent(values) && Separates(values)) valid.Add(p with {Metric=p.Metric.Trim(),Values=values});
        }
#if COPPERPLAY_PROGRESS
        var best=ProgressMeasurement.Select(trial,valid.Select(p=>new ProgressMeasurement(
            p.Metric,p.Direction,p.Values,p.Direct,p.Instrument>0)));
        return best==null ? null : valid.First(p=>p.Values==best.Values && p.Metric==best.Metric && p.Direct==best.Direct);
#else
        // The published 0.1.0 package predates the persistence scorer.
        return valid.Where(p=>!valid.Any(q=>p.Direction!=q.Direction &&
                (p.Values.SequenceEqual(q.Values) || string.Equals(p.Metric,q.Metric,StringComparison.OrdinalIgnoreCase))))
            .OrderByDescending(p=>p.Direct).ThenByDescending(p=>Coverage(p.Values))
            .ThenByDescending(p=>p.Instrument>0).ThenBy(p=>p.Metric,StringComparer.Ordinal).FirstOrDefault();
#endif
    }

    internal InteractionEvidence? ReadInteraction(string source,InteractionTrial trial,Instrument[] instruments,Reading[]? proposals)
    {
        var best=SelectReading(trial,instruments,proposals);
        return best==null ? null : new(source,PaceScope(),Features(),trial.A,trial.B,best.Metric,best.Direction,best.Values);
    }

    internal void FinishComparison(SemanticEvidence? evidence,InteractionEvidence? interaction)
    {
        if(evidence!=null || interaction!=null)
        {
            if(knowledgePath==null) throw new InvalidOperationException("Missing memory directory.");
            Directory.CreateDirectory(Path.GetDirectoryName(knowledgePath)!);
            using var lease=new FileStream(knowledgePath+".lock",FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
            var shared=ReadMemory();
            if(evidence!=null) shared.Remember(evidence);
            if(interaction!=null) shared.Interactions.Learn(interaction);
            CopperScreenAtomicFile.Write(knowledgePath,JsonSerializer.SerializeToUtf8Bytes(shared),true);
            if(evidence!=null) Knowledge!.Memory.Remember(evidence);
            if(interaction!=null) Knowledge!.Memory.Interactions.Learn(interaction);
        }
        Knowledge=Knowledge! with {Pending=null};
    }
}
