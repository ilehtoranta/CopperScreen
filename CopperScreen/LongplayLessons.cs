#if COPPERPLAY_LESSONS
using CopperPlay;
using CopperMod.Amiga.Lightweight;
using System.Security.Cryptography;
using System.Text.Json;

namespace CopperScreen;

internal sealed partial class CopperScreenGameLongplay
{
    private LessonLibrary? lessons;
    private string? lessonFile,lessonOrigin;
    internal sealed record LessonHint(string Result,InputSegment Input);

    // Only Direct recall opens a library. Merely viewing the progress tree must not enable learning.
    private void OpenLessons(string directory,string origin)
    {
        if(!SupportsTrials) return;
        lessonOrigin=origin;
        lessonFile=Path.Combine(directory,"CopperPlay.skills","games",MemoryScope,"lessons-v1.bin");
        try { lessons=ReadLessons(); }
        catch(Exception ex) when(ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            lessons=null;
            System.Diagnostics.Trace.TraceWarning("Lesson recall unavailable. Preserving the existing archive. "+ex.Message);
        }
    }

    private LessonLibrary ReadLessons()
    {
        if(!File.Exists(lessonFile)) return new(MemoryScope);
        using var stream=File.OpenRead(lessonFile);
        if(stream.Length>LessonLibrary.MaxBytes) throw new InvalidDataException("Oversized lesson archive.");
        var bytes=new byte[stream.Length];
        stream.ReadExactly(bytes);
        return LessonLibrary.Open(bytes,MemoryScope);
    }

    private void SaveLesson(ProgressEdge edge,DemonstrationStep[] applied,CancellationToken cancel)
    {
        if(lessons==null || !ValidText(edge.Objective,700) || edge.Trace.Length>LessonLibrary.MaxSteps) return;
        cancel.ThrowIfCancellationRequested();
        var context=new LessonContext(MemoryScope,edge.From,edge.Objective);
        var source=GameMemoryScope.Fingerprint("direct-lesson/v1",JsonSerializer.SerializeToUtf8Bytes(
            new {context,edge.To,edge.Result,route=RouteKey(edge.Trace)}));
        var proof=new LessonProof(source,edge.Evidence);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(lessonFile!)!);
            using var lease=new FileStream(lessonFile+".lock",FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
            // Merge against the latest disk contents. Never replace a damaged file with an empty library.
            var latest=ReadLessons();
            if(latest.VerifyTrace(context,proof,edge,GameLongplayAction.Available(IsCd32),applied,
                () => edge.Verified() || edge.Result==ProgressResult.Failed && edge.Evidence is "Death" or "Defeat"))
            {
                cancel.ThrowIfCancellationRequested();
                CopperScreenAtomicFile.Write(lessonFile!,latest.Encode(),true);
            }
            lessons=latest;
        }
        catch(Exception ex) when(ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            System.Diagnostics.Trace.TraceWarning("Lesson save skipped. "+ex.Message);
        }
    }

    // Only a new, persistent loss on a private replay corroborates a failure report.
    private static OutcomeFrame ResultFrame(LightweightA500Machine machine) =>
        new(LongplayWords.ResultLines(Picture(machine,Width,Height),Width,Height),new());

    private static string? ConfirmLoss(LightweightA500Machine branch,OutcomeFrame before,CancellationToken cancel)
    {
        var end=ResultFrame(branch);
        var kind=ColdOutcomes.Stable(end,end);
        if(kind is not (OutcomeKind.Death or OutcomeKind.Defeat) ||
           ColdOutcomes.Stable(before,before) is OutcomeKind.Death or OutcomeKind.Defeat) return null;
        for(int i=0;i<6;i++) { cancel.ThrowIfCancellationRequested(); Step(branch); }
        return ColdOutcomes.Stable(end,ResultFrame(branch))==kind ? kind.ToString() : null;
    }

    // Check an explicit loss on a private copy only when the current screen supports the report.
    // Reuse the same path for reviewed sections and time trials outside the progress graph.
    private void CheckLesson(bool failed,string evidence,CancellationToken cancel)
    {
        if(lessons==null || Faulted || Budget.Paused || !ValidText(Goal,700) || Steps.Count==0) return;
        var (start,origin)=LessonStart();
        if(Steps.Count-start is <=0 or >LessonLibrary.MaxSteps || Steps.Skip(start).Any(s=>s.Swap!=null || !s.Action.ValidHeld(IsCd32))) return;
        cancel.ThrowIfCancellationRequested();
        if(failed)
        {
            var end=ResultFrame(_machine);
            if(ColdOutcomes.Stable(end,end) is not (OutcomeKind.Death or OutcomeKind.Defeat)) return;
        }
        var edge=new ProgressEdge(OriginKey(origin),SequenceAnchor(),RoutePreference.Parse(Goal).Objective,
            evidence,failed ? ProgressResult.Failed : ProgressResult.Complete,History().Skip(start).ToArray());
        if(edge.From==edge.To) return;
        using var state=new MemoryStream(origin,false);
        using var branch=_machine.CreateStateCandidate(state);
        var applied=new DemonstrationStep[edge.Trace.Length];
        OutcomeFrame? before=null;
        ReplayTrace(branch,edge,cancel,applied,failed ? () => before=ResultFrame(branch) : null);
        if(failed)
        {
            if(ConfirmLoss(branch,before!,cancel) is not {} loss) return;
            edge=edge with {Evidence=loss};
        }
        SaveLesson(edge,applied,cancel);
    }

    private (int Start,byte[] Origin) LessonStart()
    {
        if(boundaryState!=null && Knowledge is {TrajectoryStart:>0} section &&
           (section.Section!=null || section.SetupAttempts!=null))
            return (section.TrajectoryStart,boundaryState);
        if(progressSnapshot!=null && progressStart<=Steps.Count &&
           progressPrefix==RouteKey(History().Take(progressStart)))
            return (progressStart,progressSnapshot);
        return (0,_origin);
    }

    private string OriginKey(byte[] origin)=>origin==_origin ? lessonOrigin! : Convert.ToHexString(SHA256.HashData(origin));

    internal LessonHint[] LessonAdvice()
    {
        if(lessons==null || Knowledge==null || Faulted || !ValidText(Goal,700)) return [];
        var (start,origin)=LessonStart();
        int count=Steps.Count-start;
        if(count is <0 or >=LessonLibrary.MaxSteps || Steps.Skip(start).Any(s=>s.Swap!=null || s.Action.Kind!="hold")) return [];
        var context=new LessonContext(MemoryScope,OriginKey(origin),RoutePreference.Parse(Goal).Objective);
        if(!ValidText(context.Objective,700)) return [];
        var routes=lessons.Find(context);
        if(routes.Length==0) return [];
        var prefix=History().Skip(start).Select(LessonStep.FromTrace).ToArray();
        var candidates=routes.Reverse().Where(l=>l.Opening==context.Origin && l.Steps.Count>count &&
            (l.Succeeded || l.Steps.Count==count+1) && l.Steps.Take(count).SequenceEqual(prefix));
        var hints=new List<LessonHint>();
        foreach(var group in candidates.GroupBy(l=>l.Steps[count].Inputs))
        {
            var first=group.First();
            if(group.Any(l=>l.Succeeded!=first.Succeeded)) continue;
            var step=first.Steps[count];
            var xy=step.Target.Split(',');
            if(xy.Length!=2 || !int.TryParse(xy[0],out int x) || !int.TryParse(xy[1],out int y)) continue;
            var hold=new GameLongplayAction("hold",step.Control,step.Fields,x,y);
            if(!hold.ValidHeld(IsCd32) || step.Fields>MaxFields-Fields) continue;
            var input=new InputSegment(hold.Held(),step.Fields,x,y);
            if(LessonStep.FromTrace(new(input,step.Observation))!=step) continue;
            hints.Add(new(first.Succeeded ? "success" : "failure",input));
            if(hints.Count==4) break;
        }
        return hints.ToArray();
    }
}
#endif
