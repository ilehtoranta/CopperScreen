#if COPPERPLAY_SCOPED_MEMORY
using CopperPlay;
using CopperScreen;
using System.Text.Json;

internal static class OfflineGameMemory
{
    internal static int Run(string[] args)
    {
        if(args.Length!=5 || Directory.Exists(args[4]))
            throw new ArgumentException("--offline-game-memory <ROM> <disk A> <disk B> <new directory>");
        var options=CopperScreenStartupOptions.Parse(["--profile","lightweight-a500-kickstart13",
            "--kickstart",args[1],args[2]],AppContext.BaseDirectory);
        if(options.Error!=null) throw new InvalidDataException(options.Error);
        using var session=new CopperScreenLightweightSession(options);
        using var a=session.CreateGameLongplay("Observe",CopperScreenAdfImage.Load(args[2]),LongplayLimits.Default);
        using var b=session.CreateGameLongplay("Observe",CopperScreenAdfImage.Load(args[3]),LongplayLimits.Default);
        if(a.MemoryScope==b.MemoryScope || a.ProcedureScope==null || b.ProcedureScope==null ||
            a.ProcedureScope==b.ProcedureScope) throw new InvalidDataException("Choose two different floppy editions.");
        var root=Directory.CreateDirectory(args[4]).FullName;
        var storeRoot=Path.Combine(root,"CopperPlay.skills");
        // Test marker only. No game action, screenshot, or other game's real
        // physical experience is used to seed this isolation regression.
        var marker=new Experience("marker",[0],[0],new("test-only",5),[1]);
        var candidate=new SkillMemory();
        candidate.Learn(marker);
        var checks=Enumerable.Range(1,8).Select(i=>marker with {Source=i.ToString()}).ToArray();
        if(!new LongplaySkillStore(storeRoot).Consider(candidate,checks) ||
            !LongplaySkillStore.ForGame(storeRoot,a.MemoryScope).Consider(candidate,checks))
            throw new InvalidDataException("Marker fixture failed.");
        var general=new LongplayProcedureStore(storeRoot);
        general.Record(new(a.ProcedureScope,GameMemoryScope.Fingerprint("test-only","verified"u8),
            LearningProcedure.DiscoverControl,true));
        using var repeated=session.CreateGameLongplay("Another objective",CopperScreenAdfImage.Load(args[2]),LongplayLimits.Default);
        var firstRun=new CopperScreenGameLongplay.LearningRun(a,Path.Combine(root,"a.game-longplay"),false);
        var repeatRun=new CopperScreenGameLongplay.LearningRun(repeated,Path.Combine(root,"a-repeat.game-longplay"),false);
        var secondRun=new CopperScreenGameLongplay.LearningRun(b,Path.Combine(root,"b.game-longplay"),false);
        if(a.MemoryScope!=repeated.MemoryScope || a.ProcedureScope!=repeated.ProcedureScope ||
            firstRun.State.Agent.Memory.Updates!=1 || repeatRun.State.Agent.Memory.Updates!=1 ||
            secondRun.State.Agent.Memory.Updates!=0 || secondRun.State.Agent.GeneralMemory.Observations.Count!=1 ||
            firstRun.State.Agent.LocalMemory.Updates!=0 || secondRun.State.Agent.LocalMemory.Updates!=0)
            throw new InvalidDataException("Scoped game memory or separate procedural memory is not isolated.");
        firstRun.Save();
        var checkpoint=GameLongplayCheckpoint.Read(Path.Combine(root,"a.game-longplay"));
        if(checkpoint.Journal.MemoryScope!=a.MemoryScope || checkpoint.Journal.ProcedureScope!=a.ProcedureScope)
            throw new InvalidDataException("Memory scope did not survive checkpoint save.");
        var result=new {SameGameRetains=repeatRun.State.Agent.Memory.Updates,OtherGameRetains=secondRun.State.Agent.Memory.Updates,
            GeneralOutcomesVisible=secondRun.State.Agent.GeneralMemory.Observations.Count,OldUnscopedIgnored=true,CheckpointKeyVerified=true,
            RemoteRequests=0,MarkerOnly=true};
        var report=JsonSerializer.Serialize(result);
        File.WriteAllText(Path.Combine(root,"report.json"),report);
        Console.WriteLine(report);
        return 0;
    }
}
#endif
