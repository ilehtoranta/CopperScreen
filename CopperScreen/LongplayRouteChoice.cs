#if COPPERPLAY_PROGRESS_GRAPH
using CopperPlay;
using System.Security.Cryptography;
using System.Text.Json;

namespace CopperScreen;

internal sealed record LongplayRouteChoice(int Version,string Scope,string Origin,string Goal,string[] Keys)
{
    internal static string Key(ProgressEdge edge)=>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(edge)));

    internal static LongplayRouteChoice? Read(string file)
    {
        if(!File.Exists(file)) return null;
        using var stream=File.OpenRead(file);
        if(stream.Length<=16384 && JsonSerializer.Deserialize<LongplayRouteChoice>(stream) is
            {Version:1,Keys.Length:>0 and <=64,Goal.Length:<=700} choice &&
            GameMemoryScope.Valid(choice.Scope) && GameMemoryScope.Valid(choice.Origin) &&
            choice.Keys.All(GameMemoryScope.Valid)) return choice;
        throw new InvalidDataException("Invalid route selection. Clear it in Progress tree.");
    }

    internal ProgressEdge[] Resolve(ProgressGraph graph,string start,string goal,int fields)
    {
        if(Scope!=graph.Scope || Origin!=start || Goal!=RoutePreference.Parse(goal).Objective) return [];
        var edges=graph.Edges.ToLookup(Key);
        var path=new List<ProgressEdge>();
        foreach(var key in Keys)
        {
            if(edges[key].FirstOrDefault() is not {} edge || !edge.Verified() ||
                edge.Objective!=Goal || edge.From!=start || path.Any(e=>e.From==edge.To) ||
                path.LastOrDefault()?.Result==ProgressResult.Complete) return [];
            path.Add(edge);
            start=edge.To;
        }
        return Allowed(path,goal,fields) ? path.ToArray() : [];
    }

    internal static bool Allowed(IReadOnlyList<ProgressEdge> path,string goal,int fields)
    {
        if(path.Count is 0 or >64 || path.Sum(e=>e.Fields())>fields || path.Any(e=>!e.Verified())) return false;
        var preference=RoutePreference.Parse(goal).Preference;
        var last=path[^1];
        return (preference.MinimumScore is not int score || RouteReading.Known(last.Score)>=score) &&
            (preference.MinimumLives is not int lives || RouteReading.Known(last.Lives)>=lives);
    }
}

internal sealed record LongplayTreeData(ProgressGraph Graph,string Origin,string Goal,double Hertz,
    LongplayRouteChoice? Selected,Action<ProgressEdge[]> Save);

internal sealed partial class CopperScreenGameLongplay
{
    private string ChoiceFile=>Path.ChangeExtension(progressFile!,"next.json");
    internal const string StaleChoice="Selected route unavailable. Review or clear it in Progress tree.";

    internal LongplayTreeData ProgressTree(string directory)
    {
        OpenProgress(directory);
        if(progressFile==null) throw new NotSupportedException("This machine cannot verify route branches.");
        var graph=ReadProgress();
        var origin=Convert.ToHexString(SHA256.HashData(_origin));
        var goal=Goal;
        var file=ChoiceFile;
        LongplayRouteChoice? selected;
        try { selected=LongplayRouteChoice.Read(file); }
        catch(Exception ex) when(ex is JsonException or InvalidDataException)
        {
            selected=new(1,MemoryScope,origin,"",[]);
        }
        return new(graph,origin,goal,_machine.VideoVBlankHz,selected,path=>
        {
            if(file!=ChoiceFile) throw new InvalidOperationException("Memory folder changed.");
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            using var lease=new FileStream(file+".lock",FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
            if(path.Length==0) { File.Delete(file); return; }
            var choice=new LongplayRouteChoice(1,MemoryScope,origin,RoutePreference.Parse(goal).Objective,
                path.Select(LongplayRouteChoice.Key).ToArray());
            if(choice.Resolve(ReadProgress(),origin,goal,MaxFields).Length==0)
                throw new InvalidOperationException(StaleChoice);
            CopperScreenAtomicFile.Write(file,JsonSerializer.SerializeToUtf8Bytes(choice),true);
        });
    }

    private void ConsumeChoice(LongplayRouteChoice choice)
    {
        using var lease=new FileStream(ChoiceFile+".lock",FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
        if(LongplayRouteChoice.Read(ChoiceFile) is {} current && current.Scope==choice.Scope &&
            current.Origin==choice.Origin && current.Goal==choice.Goal && current.Keys.SequenceEqual(choice.Keys))
            File.Delete(ChoiceFile);
    }
}
#endif
