#if COPPERPLAY_CROSS_HORIZON
using CopperPlay;

namespace CopperScreen.Tests;

public sealed class SwitchPracticeTests
{
    [Theory]
    [InlineData(true,2)]
    [InlineData(false,2)]
    [InlineData(true,1)]
    [InlineData(true,-1)]
    public void PracticeHonoursObservationDeadlinesAndRoomForExtensions(bool continuous,int spare)
    {
        const int run=18, through=24, edge=14;
        int[] marks=ObjectAttribution.ObservationFields(run);
        InputSegment a=new(["alpha"],run,0,0),b=new(["beta"],run,0,0);
        var history=Enumerable.Range(0,EncounterLandmarks.Window).Select(_=>new byte[EncounterLandmarks.Size]).ToArray();
        var place=new PlaceEffect("section","source",history,.5,0,a,b,.25,.25,.25);
        EncounterSample[] Trace(bool high)=>marks.Select(t=>
            new EncounterSample([],[0d],t<=through ? .5 : high ? .625 : .375)).ToArray();
        var study=new EncounterMemory().BeginContrastTransfer(place,marks,Trace(true),Trace(false))!;
        Assert.Equal(through,study.Through);
        var times=marks.TakeWhile(t=>t<=study.Confirmation).ToArray();
        InputSegment[] Change(int k)=>[a with {Fields=k},b with {Fields=through-k},new([],study.Confirmation-through,0,0)];
        string Code(InputSegment[] plan,int n)=>string.Concat(plan.SelectMany(x=>
            Enumerable.Repeat(x.Held.Length==0 ? '-' : x.Held[0][0],x.Fields)).Take(n));
        var target=Change(edge);
        HashSet<string> observed=[];
        EncounterSample[] Replay(InputSegment[] plan,int[] deadlines)
        {
            int end=deadlines[^3];
            string code=Code(plan,end);
            Assert.InRange(deadlines[^1],study.Confirmation,study.Confirmation+spare);
            Assert.Equal(times.Select(t=>t<through ? t : t+end-through),deadlines);
            Assert.Equal(deadlines[^1],plan.Sum(x=>x.Fields));
            Assert.False(code.StartsWith(Code(target,through),StringComparison.Ordinal));
            Assert.True(observed.Add(code));
            int first=code.TakeWhile(c=>c=='a').Count();
            int follow=continuous ? code.Split('a','-').Max(s=>s.Length) : code.Count(c=>c=='b');
            return Trace(first>=edge && (!code.Contains('b') || follow>=through-edge))[..deadlines.Length];
        }

        // Include a contradictory label for the withheld input and duplicate archive entries.
        var archive=new CopperScreenGameLongplay.SwitchRecording(Change(2),Trace(false));
        var result=CopperScreenGameLongplay.StudySwitch(study,times[..^2],target,Trace(false)[..(times.Length-2)],
            [new(target,Trace(false)),archive,archive],study.Confirmation+spare,Replay,default);
        if(spare<0)
        {
            Assert.Null(result);
            Assert.Empty(observed);
            return;
        }
        Assert.NotNull(result);
        Assert.Equal(result.FreshCount,observed.Count);
        Assert.InRange(result.FreshCount-result.ExtendedCount,0,3);
        Assert.DoesNotContain(result.Trials,t=>Code(t.Plan,through)==Code(target,through));
        Assert.Equal(spare<2 ? 0 : 6,result.ExtendedCount);
        if(spare>=2)
        {
            Assert.False(result.After);
            Assert.True(result.Window?.FromExtendedPractice);
            Assert.Equal(!continuous,result.Window?.InterruptionTolerated);
        }
    }
}
#endif
