using System.Security.Cryptography;
using System.Text.Json;
using CopperPlay;

namespace CopperScreen;

// This store contains sensory examples and motor effects only. Accepted routes,
// aim text, emulator snapshots and review results stay with the recording.
internal sealed class LongplaySkillStore(string folder)
{
    private string Manifest=>Path.Combine(folder,"navigation-v1.json");
    private sealed record Index(string Current,string? Previous,Experience[] Checks);
    private string Blob(string id)=>Path.Combine(folder,id+".memory");
    private Index? Latest()=>File.Exists(Manifest)
        ? JsonSerializer.Deserialize<Index>(File.ReadAllBytes(Manifest))??throw new InvalidDataException("Invalid skill manifest.")
        : null;

    internal SkillMemory Load(bool rollback=false)
    {
        if(Latest() is not {} version) return new();
        string id=rollback ? version.Previous??throw new InvalidDataException("No previous skill.") : version.Current;
        if(id.Length!=64 || !id.All(Uri.IsHexDigit)) throw new InvalidDataException("Invalid skill digest.");
        var file=new FileInfo(Blob(id));
        if(file.Length>8*1024*1024) throw new InvalidDataException("Skill memory too large.");
        var bytes=File.ReadAllBytes(file.FullName);
        if(Convert.ToHexString(SHA256.HashData(bytes))!=id ||
            JsonSerializer.Deserialize<SkillMemory>(bytes) is not {Version:1} memory)
            throw new InvalidDataException("Skill memory incompatible or damaged. Keep the prior version.");
        return memory;
    }

    internal bool Consider(SkillMemory candidate,Experience[] heldOut)
    {
        if(heldOut.Length<8 || heldOut.Select(x=>x.Source).Distinct().Count()!=heldOut.Length) return false;
        Directory.CreateDirectory(folder);
        using var lease=new FileStream(Manifest+".lock",FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
        var index=Latest();
        var baseline=Load();
        var seen=candidate.Recent.Concat(candidate.Retained).Select(x=>x.Source).ToHashSet();
        if(heldOut.Any(x=>seen.Contains(x.Source))) return false;
        double Error(SkillMemory m,Experience[] cases)=>cases.Sum(x=>
            SkillMemory.Distance(m.Predict(x.Start,x.Trace,x.Input).Picture,x.End));
        if(Error(candidate,heldOut)>=Error(baseline,heldOut) ||
            index!=null && Error(candidate,index.Checks)>Error(baseline,index.Checks)) return false;
        var bytes=JsonSerializer.SerializeToUtf8Bytes(candidate);
        string id=Convert.ToHexString(SHA256.HashData(bytes));
        if(!File.Exists(Blob(id))) CopperScreenAtomicFile.Write(Blob(id),bytes);
        if(!File.ReadAllBytes(Blob(id)).SequenceEqual(bytes)) throw new InvalidDataException("Skill storage mismatch.");
        CopperScreenAtomicFile.Write(Manifest,JsonSerializer.SerializeToUtf8Bytes(
            new Index(id,index?.Current,[..(index?.Checks??[]).TakeLast(48),..heldOut])),true);
        return true;
    }
}