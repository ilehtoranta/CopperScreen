using CopperPlay;

namespace CopperScreen;

// Preserve the planner's full-scene coordinates and forecast time at the host boundary.
internal sealed record SceneRoute(PixelPoint Origin, PixelPoint? Target, Clearance ClearPixels,
    SurfaceRoute? Surface, OpenRoute? Open, int SampleAtFields=0);

internal sealed class RouteMap(CopperPlay.RouteMap map)
{
    internal CopperPlay.RouteMap Raster => map;
    internal ObjectiveCandidate[] Discover(SceneRoute[] routes,StrategyAttempt[] attempts,LongplayPointer? pointer)
    {
        if (routes.Length==0) return [];
        var cursor=pointer==null ? null : new PixelPoint(pointer.Cursor.X*map.Width/pointer.Width,
            pointer.Cursor.Y*map.Height/pointer.Height);
        return map.Discover(routes[0].Origin,attempts,StrategyReview.Radius,
            p => cursor!=null && Exploration.Nearby(p,cursor,StrategyReview.Radius));
    }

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

internal static class StrategyReview
{
    internal const int Radius=24;

    internal static StrategyAttempt[] Attempts(int anchor,IEnumerable<LongplayTrialNote> history) =>
        history.Where(n => n.Anchor==anchor && n.Verdict!="confirmed" &&
            n.Spatial is { Mode:"approach" or "avoid" or "detour" } s && s.Start!=s.Target)
            .Select(n => Attempt(n.Spatial!)).ToArray();

    internal static StrategyAttempt Attempt(SpatialGoal goal) => new(goal.Mode,new(goal.Target.X,goal.Target.Y));

    internal static bool Matches(StrategyAttempt? stalled,SpatialGoal? goal) =>
        stalled!=null && goal!=null && goal.Mode==stalled.Method &&
        Exploration.Nearby(stalled.Target,Attempt(goal).Target,Radius);
}
