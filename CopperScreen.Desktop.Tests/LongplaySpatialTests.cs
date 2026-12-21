using CopperScreen;
using System.Text.Json;

namespace CopperScreen.Tests;

public sealed class LongplaySpatialTests
{
    private static readonly SpatialGoal Goal=new("approach",new(80,50),new(120,50));
    private static readonly LongplayTrialJudgment Accept=new("confirmed","Visible.",true,ExtraFields:180);

    [Theory]
    [InlineData("approach",100,80,true)]
    [InlineData("approach",100,105,false)]
    [InlineData("approach",75,65,false)]
    [InlineData("approach",82,80,false)]
    [InlineData("approach",165,80,false)]
    [InlineData("avoid",65,80,true)]
    [InlineData("avoid",65,60,false)]
    public void ComparesBothDistancesBeforeCommitting(string mode,int actual,int control,bool keep)
    {
        var goal=Goal with { Mode=mode };
        var observation=new SpatialGoal(mode,new(actual,50),new(control,50));
        var changes=new SpatialChanges([new(observation.Start,12,(int)goal.Gain(goal.Start,observation.Start))]);
        var judgment=goal.Check(observation,changes,true,Accept);
        Assert.Equal(keep,judgment.MilestoneReached);
        Assert.Equal(!keep,judgment.SpatialVeto);
        Assert.Equal(keep ? 180 : 0,judgment.ExtraFields);
    }

    [Fact]
    public void RequiresChangedPixelsNearClaimedResultAndExcludesSharedAnimation()
    {
        int[] before=new int[640*400],actual=new int[640*400],control=new int[640*400];
        Array.Fill(actual,1,640*50+96,6);
        Array.Fill(control,1,640*50+96,6);
        Array.Fill(actual,2,640*300+96,6);
        var observation=new SpatialGoal("approach",new(100,50),Goal.Start);
        var changes=SpatialChanges.Measure(Goal,before,actual,control);
        Assert.Single(changes.Tiles);
        Assert.True(Goal.Check(observation,changes,true,Accept).SpatialVeto);
        Array.Fill(actual,3,640*50+96,6);
        changes=SpatialChanges.Measure(Goal,before,actual,control);
        Assert.Equal(18,changes.Nearby.First().Gain);
        Assert.Equal(Accept,Goal.Check(observation,changes,true,Accept));
        Assert.Empty(SpatialChanges.Measure(Goal,actual,actual,control).Tiles);
    }

    [Fact]
    public void CannotSubstituteDetourOrOverruleNegativeEvidence()
    {
        var detour=Goal with { Mode="detour" };
        Assert.True(Goal.Check(detour,null,true,Accept).SpatialVeto);
        Assert.True(Goal.Check(null,null,true,Accept).SpatialVeto);
        Assert.Equal(Accept,detour.Check(detour,null,true,Accept));
        var failed=new LongplayTrialJudgment("failed","Still blocked.");
        Assert.Equal(failed,detour.Check(detour,null,true,failed));
        Assert.False((Goal with { Target=new(640,0) }).Valid());
        Assert.False((Goal with { Mode="unclear" }).Valid());
        var invalid=JsonSerializer.SerializeToElement(new { spatial=new { mode="avoid",
            from=new { x=1,y=400 },to=new { x=0,y=0 } } });
        Assert.Throws<JsonException>(() => SpatialGoal.Read(invalid));
    }
}
