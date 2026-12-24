#if COPPERPLAY_SCOPED_MEMORY
using System.Text.Json;
using CopperPlay;

namespace CopperScreen;

// This file is shared only by the recordings in one skill library. It contains
// abstract, validated procedure outcomes, never the game's controls or pictures.
internal sealed class LongplayProcedureStore(string root)
{
    private string Pathname=>Path.Combine(root,"general-procedures-v1.json");
    internal GeneralLearningMemory Load()
    {
        if(!File.Exists(Pathname)) return new();
        if(new FileInfo(Pathname).Length>256*1024)
            throw new InvalidDataException("General learning memory too large.");
        var memory=JsonSerializer.Deserialize<GeneralLearningMemory>(File.ReadAllBytes(Pathname));
        return memory is {} && memory.Valid() ? memory : throw new InvalidDataException("Invalid general learning memory.");
    }

    internal bool Record(ProcedureObservation observation)
    {
        Directory.CreateDirectory(root);
        using var lease=new FileStream(Pathname+".lock",FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
        var memory=Load();
        if(!memory.Record(observation)) return false;
        CopperScreenAtomicFile.Write(Pathname,JsonSerializer.SerializeToUtf8Bytes(memory),true);
        return true;
    }
}
#endif
