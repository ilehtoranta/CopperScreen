using CopperPlay;

namespace CopperScreen;

// Preserve the planner's full-scene coordinates and forecast time at the host boundary.
internal sealed record SceneRoute(PixelPoint Origin, PixelPoint? Target, Clearance ClearPixels,
    SurfaceRoute? Surface, OpenRoute? Open, int SampleAtFields=0);

internal sealed class RouteMap(CopperPlay.RouteMap map)
{
    internal static RouteMap? Observe(int[] now,int[] middle,int[] later) =>
        CopperPlay.RouteMap.Observe(CopperScreenGameLongplay.Width,CopperScreenGameLongplay.Height,
            now,middle,later) is { } result ? new(result) : null;

    internal SceneRoute? Plan(LongplayPoint origin, LongplayPoint? target)
    {
        var route=map.Plan(new(origin.X,origin.Y),target==null ? null : new(target.X,target.Y));
        return route==null ? null : new(route.Origin,route.Target,route.ClearPixels,route.Surface,route.Open);
    }

    internal SceneRoute? Plan(SpatialGoal? goal) =>
        goal is { Mode: "approach" or "detour" } && goal.Start!=goal.Target && goal.Valid()
            ? Plan(goal.Start,goal.Target) : null;

    // Positions from earlier screens may be in a different camera frame.
    // Before the first proposal use just the current motion observations.
    internal SceneRoute[] Options(int anchor,IReadOnlyList<LongplayTrialNote> history,
        LongplayPointer? pointer,SceneMotion? scene)
    {
        var goal=history.LastOrDefault(n => n.Anchor==anchor)?.Spatial;
        var options=new List<SceneRoute>();
        if (Plan(goal) is { } route) options.Add(route);
        if (pointer!=null) scene=new(pointer.Width,pointer.Height,pointer.Tracks);
        if (scene!=null)
        {
            foreach (var track in scene.Tracks.OrderBy(t => t.WaitFields).Take(2))
            {
                var p=track.Start.At12;
                var origin=new LongplayPoint(p.X*map.Width/scene.Width,p.Y*map.Height/scene.Height);
                if (options.Any(r => SpatialGoal.Distance(new(r.Origin.X,r.Origin.Y),origin)<16)) continue;
                if (Plan(origin,null) is { } local)
                    options.Add(local with { SampleAtFields=track.WaitFields+LongplayPointer.Interval });
            }
        }
        return options.ToArray();
    }
}
