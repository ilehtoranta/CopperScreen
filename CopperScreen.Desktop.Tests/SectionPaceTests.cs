#if COPPERPLAY_ROUTE_TIMING
using CopperPlay;

namespace CopperScreen.Tests;

public sealed class SectionPaceTests
{
    static readonly int[] Times=Enumerable.Range(0,25).Select(i=>10*i).ToArray();
    static PaceObservation[] Sample(Func<int,int>? delta=null)=>Times.Select((_,i)=>
        new PaceObservation([0d],[new Indicator("horizontal",30,10,100,6,
            40+4*(i%6)+(delta?.Invoke(i)??0))])).ToArray();

    [Fact]
    public void WholeSectionAndExitMustBothHoldUp()
    {
        var original=Sample();
        var pace=SectionPace.Learn(Times,original)!;
        double baseline=pace.Score(original)!.Value;
        Assert.True(pace.Score(Sample(i=>i>0 ? 2 : 0))>baseline);
        Assert.Null(pace.Score(Sample(i=>i==0 ? 0 : i<18 ? -6 : 3)));
        Assert.Null(pace.Score(Sample(i=>i==24 ? 15 : 0)));
        Assert.Null(pace.Score(Sample(i=>i==0 ? 0 : i<21 ? 8 : -1)));
    }

    [Fact]
    public void DurationWeightingDoesNotGiveShortBurstsEqualVotes()
    {
        var times=Times.ToArray();
        times[^1]+=100;
        var pace=SectionPace.Learn(times,Sample())!;
        Assert.True(pace.Score(Sample(i=>i>=23 ? 3 : 0))>pace.Score(Sample(i=>i is 9 or 10 ? 9 : 0)));
    }

    [Fact]
    public void ContradictoryOrMissingMeasurementsCannotWin()
    {
        var original=Sample();
        var pace=SectionPace.Learn(Times,original)!;
        var trial=Sample(i=>i>0 ? 5 : 0);
        trial[^1]=new([1d],trial[^1].Bars);
        Assert.Null(pace.Score(trial));
        trial[^1]=new([0d],[]);
        Assert.Null(pace.Score(trial));
        trial=Sample();
        trial[4]=new([0d],[]);
        Assert.NotNull(pace.Score(trial));
        trial[5]=new([0d],[]);
        Assert.Null(pace.Score(trial));
        var ambiguous=original.Select(o=>new PaceObservation([0d],[o.Bars[0],o.Bars[0] with {Y=90}])).ToArray();
        Assert.Null(SectionPace.Learn(Times,ambiguous));
    }

    [Fact]
    public void UnfamiliarControlsProduceBalancedLocalExperiments()
    {
        var pace=SectionPace.Learn(Times,Sample())!;
        TimingStep[] route=[new("a",new(["red"],40,0,0)),new("b",new(["blue"],50,0,0)),
            new("c",new(["green"],50,1,0)),new("d",new(["red"],100,0,0))];
        var edits=pace.Alternatives(route,0).ToArray();
        Assert.Equal(2,edits.Length);
        Assert.All(edits,e=>
        {
            Assert.Equal("a",e.Source);
            Assert.Equal(90,e.Plan.Sum(p=>p.Fields));
        });
        Assert.True(edits[0].Plan[0].Fields<40);
        Assert.True(edits[1].Plan[0].Fields>40);
    }

    [Fact]
    public void RehearsalEndsAtLastChangedHoldEvenWhenLaterInputsAreSplit()
    {
        InputSegment a=new(["a"],5,0,0),b=new(["b"],5,0,0),c=new([],5,0,0);
        Assert.Equal(0,CopperScreenGameLongplay.ChangedPrefix([a,b,c],
            [a with {Fields=2},a with {Fields=3},b,c]));
        Assert.Equal(2,CopperScreenGameLongplay.ChangedPrefix([a,b,c],
            [a with {Fields=3},b with {Fields=7},c]));
    }
}
#endif
