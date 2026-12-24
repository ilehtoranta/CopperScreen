using System.Security.Cryptography;
using System.Text.Json;
using CopperPlay;

namespace CopperScreen;

// This store contains sensory examples and motor effects only. Accepted routes,
// aim text, emulator snapshots and review results stay with the recording.
#if COPPERPLAY_SCOPED_MEMORY
internal sealed class LongplaySkillStore(string folder,string? scope=null)
#else
internal sealed class LongplaySkillStore(string folder)
#endif
{
#if COPPERPLAY_SCOPED_MEMORY
    internal static LongplaySkillStore ForGame(string root,string game)
    {
        if(!GameMemoryScope.Valid(game)) throw new InvalidDataException("Invalid game skill scope.");
        return new(Path.Combine(root,"games",game),game);
    }
    private string Manifest=>Path.Combine(folder,scope==null ? "navigation-v1.json" : "navigation-v2.json");
#else
    private string Manifest=>Path.Combine(folder,"navigation-v1.json");
#endif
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
#if COPPERPLAY_SCOPED_MEMORY
        if(Convert.ToHexString(SHA256.HashData(bytes))!=id)
            throw new InvalidDataException("Skill digest mismatch.");
        var decoded=scope==null ? JsonSerializer.Deserialize<SkillMemory>(bytes) :
            JsonSerializer.Deserialize<GameSkillMemory>(bytes)?.Open(scope);
        if(decoded is not {Version:1} memory)
#else
        if(Convert.ToHexString(SHA256.HashData(bytes))!=id ||
            JsonSerializer.Deserialize<SkillMemory>(bytes) is not {Version:1} memory)
#endif
            throw new InvalidDataException("Skill memory incompatible or damaged. Keep the prior version.");
        return memory;
    }

    internal bool Consider(SkillMemory candidate,Experience[] heldOut)=>Evaluate(candidate,heldOut).Accepted;

    internal Promotion Evaluate(SkillMemory candidate,Experience[] heldOut)
    {
        Directory.CreateDirectory(folder);
        using var lease=new FileStream(Manifest+".lock",FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
        var index=Latest();
        var baseline=Load();
        var decision=SkillPromotion.Dynamics(candidate,baseline,heldOut,index?.Checks??[]);
        if(!decision.Accepted) return decision;
        // A dynamics update cannot roll back separately verified controls.
        candidate=JsonSerializer.Deserialize<SkillMemory>(JsonSerializer.SerializeToUtf8Bytes(candidate))!;
        candidate.Controls.Contrasts.RemoveAll(c=>baseline.Controls.Validated.Any(s=>s.Motor==c.Motor));
        candidate.Controls.Validated.Clear();
        candidate.Controls.Validated.AddRange(baseline.Controls.Validated);
        Publish(candidate,index,[..(index?.Checks??[]).TakeLast(48),..heldOut]);
        return decision;
    }

    internal Promotion ConsiderControl(ResponseProbe[] observations,ControlKnowledge active)
    {
        Directory.CreateDirectory(folder);
        using var lease=new FileStream(Manifest+".lock",FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
        var index=Latest();
        var memory=Load();
        var skills=memory.Controls.Validated;
        var prior=skills.FirstOrDefault(x=>x.Motor==observations.FirstOrDefault()?.Motor);
        var decision=SkillPromotion.Evaluate(observations,prior,out var skill);
        if(skill==null) return decision;
        skills.RemoveAll(x=>x.Motor==skill.Motor);
        skills.Add(skill);
        // Supersede stale, unvalidated comparisons for this motor alone.
        memory.Controls.Contrasts.RemoveAll(x=>x.Motor==skill.Motor);
        Publish(memory,index,index?.Checks??[]);
        active.Validated.RemoveAll(x=>x.Motor==skill.Motor);
        active.Validated.Add(skill);
        return decision;
    }

    private void Publish(SkillMemory candidate,Index? index,Experience[] checks)
    {
#if COPPERPLAY_SCOPED_MEMORY
        var bytes=scope==null ? JsonSerializer.SerializeToUtf8Bytes(candidate) :
            JsonSerializer.SerializeToUtf8Bytes(new GameSkillMemory(scope,candidate));
#else
        var bytes=JsonSerializer.SerializeToUtf8Bytes(candidate);
#endif
        if(bytes.Length>8*1024*1024) throw new InvalidDataException("Skill memory too large.");
        string id=Convert.ToHexString(SHA256.HashData(bytes));
        if(!File.Exists(Blob(id))) CopperScreenAtomicFile.Write(Blob(id),bytes);
        if(!File.ReadAllBytes(Blob(id)).SequenceEqual(bytes)) throw new InvalidDataException("Skill storage mismatch.");
        CopperScreenAtomicFile.Write(Manifest,JsonSerializer.SerializeToUtf8Bytes(new Index(id,index?.Current,checks)),true);
    }
}