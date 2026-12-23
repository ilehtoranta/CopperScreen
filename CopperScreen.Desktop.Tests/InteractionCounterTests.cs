using CopperScreen;

namespace CopperScreen.Tests;

public sealed class InteractionCounterTests
{
    [Fact]
    public void OnlyCompleteUnambiguousMeasurementsWithBranchEffectsSurvive()
    {
        ScreenNumber[][] frames=Enumerable.Range(0,12).Select(i=>new ScreenNumber[]
        {
            new(20,40,16,8,i==11 ? "28" : "22",94),
            new(70,40,16,8,(50+i%3).ToString(),94)
        }).ToArray();
        var result=Assert.Single(LongplayCounters.MatchedSeries(frames));
        Assert.Equal(20,result.X);
        Assert.Equal(28,result.Values[11]);
        var old=frames[5];
        frames[5]=[old[0],old[0] with {X=21}];
        Assert.Empty(LongplayCounters.MatchedSeries(frames));
        frames[5]=[old[0] with {Quality=60}];
        Assert.Empty(LongplayCounters.MatchedSeries(frames));
        frames[5]=[];
        Assert.Empty(LongplayCounters.MatchedSeries(frames));
    }
}
