#if COPPERPLAY_TIMING_MEMORY
using CopperPlay;
using System.Text.Json;

namespace CopperScreen;

// This file is separate from the verified performance and retry journal.
// Read under the writer lock for updates, including delayed review results.
internal sealed class SectionTimingStore(string directory,string scope,string source,bool cd32,int room)
{
    internal string FileName=>Path.Combine(directory,scope+".timing.json");
    const int MaxBytes=2*GameLongplayCheckpoint.MaxDirectBytes;

    static bool Digest(string? value)=>value is {Length:64} && value.All(Uri.IsHexDigit);

    bool Allowed(InputSegment input)=>input?.Held!=null &&
        InputMacro.Valid([input],GameLongplayAction.Available(cd32),1,InputMacro.MaxDuration) &&
        new GameLongplayAction("hold",string.Join("+",input.Held),input.Fields,input.X,input.Y).ValidHeld(cd32);

    bool ValidEdit(TimingEdit? e)=>e!=null && e.Step>=0 && e.Step<room && Digest(e.Source) &&
        e.Plan is {Length:>0 and <=InputMacro.MaxSegments} && e.Plan.All(p=>Allowed(p) && p.X==0 && p.Y==0);

    bool ValidAttempt(TimingAttempt? attempt)
    {
        if(attempt==null || attempt.Id==Guid.Empty || attempt.Round is <0 or >=1000000 ||
           attempt.Recording is not {Length:>0} trace || trace.Length>room ||
           trace.Any(s=>s==null || !Allowed(s.Input) || !Digest(s.Outcome)) ||
           attempt.Edits is not {Length:<=TimingMemory.Batch}) return false;
        int fields=trace.Sum(s=>s.Input.Fields);
        return fields>=120 && fields<=room && attempt.Edits.All(e=>ValidEdit(e) && e.Step<trace.Length &&
            e.Source==(e.Step==0 ? source : trace[e.Step-1].Outcome));
    }

    bool Valid(TimingMemory? memory)
    {
        if(memory is not {Version:1,Round:>=0 and <1000000,Proposals.Count:<=TimingMemory.Limit} ||
           memory.Scope!=scope || memory.Proposals.Any(p=>p==null || !Digest(p.Prefix) || !ValidEdit(p.Edit)) ||
           memory.Pending!=null && !ValidAttempt(memory.Pending)) return false;
        if(memory.Best is not {} best) return true;
        if(!ValidAttempt(best.Attempt) || best.Attempt.Edits.Length==0) return false;
        int fields=best.Attempt.Recording.Sum(s=>s.Input.Fields);
        bool Outcome(TimingOutcome? o)=>o is {Milestones:0,Progress:>=0 and <=1} &&
            o.Fields==fields && Digest(o.Finish);
        return Outcome(best.Baseline) && Outcome(best.Improved) && best.Improved.Progress>best.Baseline.Progress;
    }

    // Unknown, malformed and mismatched archives cannot supply actions.
    // Leave them untouched so a newer writer or the user can recover them.
    internal TimingMemory? Read()
    {
        if(!File.Exists(FileName)) return new(){Scope=scope};
        if(new FileInfo(FileName).Length>MaxBytes) return null;
        try
        {
            var memory=JsonSerializer.Deserialize<TimingMemory>(File.ReadAllBytes(FileName));
            return Valid(memory) ? memory : null;
        }
        catch(JsonException) { return null; }
    }

    internal bool Update(Func<TimingMemory,bool> change)
    {
        Directory.CreateDirectory(directory);
        using var lease=new FileStream(FileName+".lock",FileMode.OpenOrCreate,FileAccess.Write,FileShare.None);
        var memory=Read();
        if(memory==null || !change(memory) || !Valid(memory)) return false;
        var bytes=JsonSerializer.SerializeToUtf8Bytes(memory);
        if(bytes.Length>MaxBytes) return false;
        CopperScreenAtomicFile.Write(FileName,bytes,true);
        return true;
    }
}
#endif
