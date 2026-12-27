#if COPPERPLAY_TIMING_MEMORY
using CopperPlay;
using System.Text.Json;

namespace CopperScreen.Tests;

public sealed class SectionTimingStoreTests : IDisposable
{
    readonly DirectoryInfo folder=Directory.CreateTempSubdirectory("section-memory-");
    static readonly string Scope=new('A',64),Source=new('B',64),Prefix=new('C',64);
    SectionTimingStore Open(bool pad=false)=>new(folder.FullName,Scope,Source,pad,300);
    static TimingEdit Edit(string key)=>new(0,Source,[new([key],8,0,0)]);
    static DemonstrationStep[] Trace()=>[new(new([],90,0,0),Prefix),new(new([],90,0,0),Source)];

    [Fact]
    public void FreshReadersRecoverProposalsThenPendingAndVerifiedEvidence()
    {
        Assert.True(Open().Update(m=>{m.Remember(Prefix,Edit("joystick/up"));return true;}));
        Assert.Single(Open().Read()!.Proposals);
        Assert.True(Open().Update(m=>{m.Begin(Source,Trace(),_=>Prefix);return true;}));
        var pending=Open().Read()!.Pending!;
        Assert.Single(pending.Edits);
        TimingTrial before=new([],new(180,0,.4,Scope));
        TimingTrial after=new([0],new(180,0,.5,Prefix));
        TimingReview win=new(before,[after],after,[],true){Accepted=pending.Edits};
        Assert.True(Open().Update(m=>m.Complete(pending.Id,win)));
        var recalled=Open().Read()!;
        Assert.Null(recalled.Pending);
        Assert.True(recalled.Best!.Reproduced(win));
        Assert.False(recalled.Best.Reproduced(win with {Selected=after with {Outcome=after.Outcome! with {Finish=Source}}}));
        Assert.False(Open().Update(m=>m.Complete(pending.Id,null)));
        Assert.True(Open().Read()!.Best!.Reproduced(win));
    }

    [Fact]
    public void StaleWritersMergeInsteadOfDroppingUnrelatedSuggestions()
    {
        var left=Open();
        var right=Open();
        Assert.True(left.Update(m=>{m.Remember(Prefix,Edit("joystick/up"));return true;}));
        Assert.True(right.Update(m=>{m.Remember(Prefix,Edit("joystick/down"));return true;}));
        Assert.Equal(2,left.Read()!.Proposals.Count);
        Assert.True(left.Update(m=>{m.Begin(Source,Trace(),_=>Source);return true;}));
        var latest=right.Read()!;
        Assert.Empty(latest.Pending!.Edits);
        Assert.Equal(2,latest.Proposals.Count);
    }

    [Theory]
    [InlineData("invalid")]
    [InlineData("scope")]
    [InlineData("version")]
    [InlineData("device")]
    [InlineData("source")]
    public void InvalidArchivesAreNeverAppliedOrOverwritten(string mode)
    {
        var store=Open();
        var memory=new TimingMemory {Scope=mode=="scope" ? Prefix : Scope,Version=mode=="version" ? 9 : 1};
        memory.Remember(Prefix,Edit(mode=="device" ? "joystick/green" : "joystick/up"));
        if(mode=="source") memory.Pending=new(Guid.NewGuid(),0,Trace(),[Edit("joystick/up") with {Source=Scope}]);
        string text=mode=="invalid" ? "{" : JsonSerializer.Serialize(memory);
        File.WriteAllText(store.FileName,text);
        Assert.Null(store.Read());
        Assert.False(store.Update(_=>true));
        Assert.Equal(text,File.ReadAllText(store.FileName));
        if(mode=="device") Assert.NotNull(Open(true).Read());
    }

    public void Dispose()=>folder.Delete(true);
}
#endif
