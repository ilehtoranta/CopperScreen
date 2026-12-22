using System.Text.Json;

namespace CopperScreen;

// Revision check prevents two copies of a checkpoint from spending the same grant.
internal sealed class ReasoningLedger(string directory)
{
    private sealed record Entry(long Revision,int Requests,decimal EstimatedUsd,string? Outstanding,bool Uncertain,decimal? SpendingUsd=null);
    private string PathFor(Guid id)=>Path.Combine(directory,id.ToString("N")+".json");
    private Entry? Read(Guid id)
    {
        string path=PathFor(id);
        if(!File.Exists(path)) return null;
        return JsonSerializer.Deserialize<Entry>(File.ReadAllBytes(path))??
            throw new InvalidDataException("Damaged experiment ledger.");
    }

    internal void Validate(ReasoningState state,int requests,decimal usd)
    {
        Validate(state);
        var entry=Read(state.Experiment);
        if(entry?.SpendingUsd!=state.SpendingUsd || entry!=null &&
            (entry.Requests!=checked(state.PreviousRequests+requests) || entry.EstimatedUsd!=state.PreviousUsd+usd))
            throw new InvalidDataException("Spending authorization differs from the ledger.");
    }

    private void Validate(ReasoningState state)
    {
        if(state.Experiment==Guid.Empty || (Read(state.Experiment)?.Revision??0)!=state.Revision)
            throw new InvalidDataException("Stale experiment. Restore the current checkpoint and ledger before continuing.");
    }

    internal ReasoningState Publish(ReasoningState state,int requests,decimal usd,RequestUsage? usage=null)
    {
        Directory.CreateDirectory(directory);
        string path=PathFor(state.Experiment);
        using var lease=new FileStream(path+".lock",FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
        Validate(state);
        var next=state with { Revision=checked(state.Revision+1) };
        var entry=new Entry(next.Revision,checked(state.PreviousRequests+requests),
            state.PreviousUsd+usd,state.Outstanding,state.Uncertain,state.SpendingUsd);
        if(usage!=null)
        {
            string receipts=Path.Combine(directory,state.Experiment.ToString("N")+".usage");
            Directory.CreateDirectory(receipts);
            string file=Path.Combine(receipts,entry.Requests+".json");
            if(!File.Exists(file) || !File.ReadAllBytes(file).SequenceEqual(JsonSerializer.SerializeToUtf8Bytes(usage)))
                CopperScreenAtomicFile.Write(file,JsonSerializer.SerializeToUtf8Bytes(usage),true);
        }
        CopperScreenAtomicFile.Write(path,JsonSerializer.SerializeToUtf8Bytes(entry),true);
        return next;
    }
}