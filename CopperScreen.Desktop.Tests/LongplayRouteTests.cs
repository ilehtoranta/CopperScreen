using CopperScreen;

namespace CopperScreen.Tests;

public sealed class LongplayRouteTests
{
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
