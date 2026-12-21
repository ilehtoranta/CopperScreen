using CopperScreen;

namespace CopperScreen.Tests;

public sealed class LongplayRouteTests
{
    [Theory]
    [InlineData(0,0)]
    [InlineData(639,399)]
    [InlineData(200,150)]
    public void StrategySchemaExcludesOnlyTheRepeatedMethodInsideTheRegion(int x,int y)
    {
        var stalled=new CopperPlay.StrategyAttempt("approach",new(x,y));
        var schema=System.Text.Json.JsonSerializer.SerializeToElement(SpatialGoal.Schema(false,stalled));
        bool Allows(string mode,int px,int py)
        {
            foreach (var choice in schema.GetProperty("anyOf").EnumerateArray())
            {
                var p=choice.GetProperty("properties");
                if (!p.GetProperty("mode").GetProperty("enum").EnumerateArray().Any(v => v.GetString()==mode)) continue;
                var target=p.GetProperty("to").GetProperty("properties");
                bool Inside(string axis,int value) => value>=target.GetProperty(axis).GetProperty("minimum").GetInt32()
                    && value<=target.GetProperty(axis).GetProperty("maximum").GetInt32();
                if (Inside("x",px) && Inside("y",py)) return true;
            }
            return false;
        }
        foreach (int dx in new[]{-25,-24,0,24,25})
        foreach (int dy in new[]{-25,-24,0,24,25})
        {
            var target=new LongplayPoint(Math.Clamp(x+dx,0,639),Math.Clamp(y+dy,0,399));
            Assert.Equal(!StrategyReview.Matches(stalled,new("approach",new(10,10),target)),
                Allows("approach",target.X,target.Y));
            Assert.True(Allows("detour",target.X,target.Y));
        }
    }

    [Fact]
    public void UsesOnlySameAnchorTargetsAndKeepsForecastPositionsLabelled()
    {
        var scene=new int[640*400];
        var map=RouteMap.Observe(scene,scene,scene)!;
        var goal=new SpatialGoal("approach",new(160,160),new(80,300));
        var note=new LongplayTrialNote(4,[],"Test","failed","Unclear",true,Spatial:goal);
        var motion=new SceneMotion(320,200,[new(36,new(new(150,90),new(5,0)),new(160,90),"right")]);
        var options=map.Options(4,[note],null,motion);
        Assert.Equal(new CopperPlay.PixelPoint(goal.Target.X,goal.Target.Y),options[0].Target);
        Assert.Equal(48,options[1].SampleAtFields);
        Assert.Equal(new CopperPlay.PixelPoint(302,182),options[1].Origin);
        Assert.Empty(map.Options(5,[note],null,null));
        Assert.Null(map.Plan(goal with { Mode="avoid" }));
    }
}
