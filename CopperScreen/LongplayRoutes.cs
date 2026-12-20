namespace CopperScreen;

// Two movement hypotheses on the same raster. Neither establishes collision
// rules, controllability, or the identity of a landmark.
internal sealed record SurfaceEnd(LongplayPoint At, string Limit, LongplayPoint? NextSurface);
internal sealed record SurfaceRoute(LongplayPoint Foot, SurfaceEnd[] Left, SurfaceEnd[] Right, LongplayPoint? Staging);
internal sealed record OpenRoute(LongplayPoint? DirectObstruction, bool TargetCellReached,
    LongplayPoint Closest, LongplayPoint[] Waypoints, bool Truncated);
internal sealed record Clearance(int Left,int Right,int Up,int Down);
internal sealed record SceneRoute(LongplayPoint Origin, LongplayPoint? Target, Clearance ClearPixels,
    SurfaceRoute? Surface, OpenRoute? Open, int SampleAtFields=0);

internal sealed class RouteMap
{
    private const int Width=CopperScreenGameLongplay.Width, Height=CopperScreenGameLongplay.Height;
    private const int Tile=4, Columns=Width/Tile, Rows=Height/Tile;
    private readonly int[] pixels;
    private readonly bool[] known;

    private RouteMap(int[] pixels,bool[] known)
    {
        this.pixels=pixels;
        this.known=known;
    }

    // Only the disposable idle branch contributes samples. A majority removes
    // short-lived occlusion. Broad changes invalidate the stationary map.
    internal static RouteMap? Observe(int[] now,int[] middle,int[] later)
    {
        if (now.Length!=Width*Height || middle.Length!=now.Length || later.Length!=now.Length)
            throw new ArgumentException("Expected full scene rasters.");
        int changed=0;
        var pixels=new int[now.Length];
        var known=new bool[now.Length];
        for (int i=0;i<now.Length;i++)
        {
            if ((now[i]!=middle[i] || now[i]!=later[i]) && ++changed>now.Length/10) return null;
            if (now[i]==middle[i] || now[i]==later[i]) pixels[i]=now[i];
            else if (middle[i]==later[i]) pixels[i]=middle[i];
            else continue;
            known[i]=true;
        }
        return new(pixels,known);
    }

    // Infer a common local background instead of assigning meanings to colours.
    private bool[]? OpenCells(LongplayPoint origin)
    {
        var votes=new Dictionary<int,int>();
        int area=0, count=0, fill=0;
        for (int y=Math.Max(0,origin.Y-20);y<=Math.Min(Height-1,origin.Y+20);y++)
        for (int x=Math.Max(0,origin.X-20);x<=Math.Min(Width-1,origin.X+20);x++)
        {
            area++;
            int i=y*Width+x;
            if (!known[i]) continue;
            int color=pixels[i];
            int n=votes[color]=votes.GetValueOrDefault(color)+1;
            if (n>count) { count=n; fill=color; }
        }
        if (count*3<area) return null;
        var open=new bool[Rows*Columns];
        int total=0;
        for (int y=0;y<Height;y+=Tile)
        for (int x=0;x<Width;x+=Tile)
        {
            int matches=0;
            for (int row=y;row<y+Tile;row++)
            for (int col=x;col<x+Tile;col++)
            {
                int i=row*Width+col;
                if (known[i] && pixels[i]==fill) matches++;
            }
            if (matches>=11) { open[y/Tile*Columns+x/Tile]=true; total++; }
        }
        return total<open.Length/25 ? null : open;
    }

    private static LongplayPoint Centre(int cell) =>
        new(cell%Columns*Tile+Tile/2,cell/Columns*Tile+Tile/2);
    private static int Cell(LongplayPoint p) => p.Y/Tile*Columns+p.X/Tile;
    private static int DistanceSquared(int cell,LongplayPoint p)
    {
        int dx=cell%Columns*Tile+Tile/2-p.X, dy=cell/Columns*Tile+Tile/2-p.Y;
        return dx*dx+dy*dy;
    }

    internal SceneRoute? Plan(LongplayPoint origin, LongplayPoint? target)
    {
        static bool Inside(LongplayPoint p) => p.X>=0 && p.X<Width && p.Y>=0 && p.Y<Height;
        if (!Inside(origin) || target!=null && !Inside(target)) return null;
        var open=OpenCells(origin);
        if (open==null) return null;
        int start=Cell(origin);
        if (!open[start])
        {
            // Do not relocate an origin through a thick wall.
            int nearest=-1, distance=Tile*Tile*4+1;
            for (int i=0;i<open.Length;i++)
                if (open[i] && DistanceSquared(i,origin)<distance)
                {
                    nearest=i;
                    distance=DistanceSquared(i,origin);
                }
            if (nearest<0) return null;
            start=nearest;
        }
        int Clear(int step,int limit)
        {
            int n=0;
            while (n<limit && open[start+(n+1)*step]) n++;
            return n*Tile;
        }
        int x=start%Columns,y=start/Columns;
        var space=new Clearance(Clear(-1,x),Clear(1,Columns-1-x),Clear(-Columns,y),Clear(Columns,Rows-1-y));
        return new(Centre(start),target,space,TraceSurface(open,start,target),
            target==null ? null : Search(open,start,target));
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
                var origin=new LongplayPoint(p.X*Width/scene.Width,p.Y*Height/scene.Height);
                if (options.Any(r => SpatialGoal.Distance(r.Origin,origin)<16)) continue;
                if (Plan(origin,null) is { } local)
                    options.Add(local with { SampleAtFields=track.WaitFields+LongplayPointer.Interval });
            }
        }
        return options.ToArray();
    }

    // Trace contiguous support under a one-cell stepping assumption. Record
    // the next ledge separately, never connect a gap as an ordinary step.
    private static SurfaceRoute? TraceSurface(bool[] open,int start,LongplayPoint? target)
    {
        bool Floor(int cell) => cell>=0 && cell<open.Length-Columns && open[cell] && !open[cell+Columns];
        int foot=start;
        while (foot-start<3*Columns && !Floor(foot) && foot+Columns<open.Length) foot+=Columns;
        if (!Floor(foot)) return null;
        int staging=foot;
        SurfaceEnd[] Trace(int dx)
        {
            var ends=new List<SurfaceEnd>();
            int at=foot;
            // Each transition moves strictly forward. Inspect beyond the
            // first lip without assuming we have an action to cross it.
            while (ends.Count<4)
            {
                int x=at%Columns+dx;
                if (x<0 || x>=Columns)
                {
                    ends.Add(new(Centre(at),"edge",null));
                    break;
                }
                int next=at+dx;
                if (Floor(next)) at=next;
                else if (!open[next] && at>=Columns && open[at-Columns] && Floor(next-Columns))
                    at=next-Columns;
                else if (open[next] && Floor(next+Columns))
                    at=next+Columns;
                else
                {
                    int landing=-1;
                    string limit;
                    if (!open[next])
                    {
                        // Require room beside the entire exposed face.
                        int top=next;
                        while (top>=Columns && !open[top] && open[top-dx-Columns]) top-=Columns;
                        if (Floor(top)) landing=top;
                        limit=landing<0 ? "blocked" : "rise";
                    }
                    else
                    {
                        limit="support ends";
                        int best=int.MaxValue;
                        for (int step=1;step<=24 && at%Columns+step*dx is >=0 and <Columns;step++)
                        {
                            int col=at+step*dx;
                            for (int dy=-8;dy<=12;dy++)
                            {
                                int candidate=col+dy*Columns;
                                int cost=step+Math.Abs(dy);
                                if (!Floor(candidate) || cost>=best) continue;
                                int bend=dy<0 ? at+dy*Columns : col;
                                if (!open[bend] || Obstruction(open,at,bend)>=0 ||
                                    Obstruction(open,bend,candidate)>=0) continue;
                                best=cost;
                                landing=candidate;
                            }
                        }
                    }
                    ends.Add(new(Centre(at),limit,landing<0 ? null : Centre(landing)));
                    if (landing<0) break;
                    at=landing;
                }
                if (ends.Count==0 && target!=null && DistanceSquared(at,target)<DistanceSquared(staging,target))
                    staging=at;
            }
            return ends.ToArray();
        }
        var left=Trace(-1);
        var right=Trace(1);
        return new(Centre(foot),left,right,target==null ? null : Centre(staging));
    }

    // Four-way shortest paths. If the target is painted or disconnected,
    // report the nearest connected cell without claiming access.
    private static OpenRoute Search(bool[] open,int start,LongplayPoint target)
    {
        int end=Cell(target), closest=start;
        int hit=Obstruction(open,start,end);
        if (hit<0) return new(null,true,Centre(end),start==end ? [] : [Centre(end)],false);
        int[] previous=new int[open.Length];
        Array.Fill(previous,-1);
        previous[start]=start;
        var queue=new Queue<int>();
        queue.Enqueue(start);
        while (queue.TryDequeue(out int at))
        {
            if (at==end) { closest=end; break; }
            if (DistanceSquared(at,target)<DistanceSquared(closest,target)) closest=at;
            void Visit(int cell)
            {
                if (open[cell] && previous[cell]<0) { previous[cell]=at; queue.Enqueue(cell); }
            }
            if (at%Columns>0) Visit(at-1);
            if (at%Columns<Columns-1) Visit(at+1);
            if (at>=Columns) Visit(at-Columns);
            if (at<open.Length-Columns) Visit(at+Columns);
        }
        var path=new List<int>();
        for (int i=closest;i!=start;i=previous[i]) path.Add(i);
        path.Reverse();
        var waypoints=new List<LongplayPoint>();
        int anchor=start;
        foreach (int i in path)
        {
            if (Obstruction(open,anchor,i)>=0)
            {
                anchor=previous[i];
                waypoints.Add(Centre(anchor));
                if (waypoints.Count==8) break;
            }
        }
        bool truncated=waypoints.Count==8;
        if (!truncated && closest!=start) waypoints.Add(Centre(closest));
        return new(Centre(hit),closest==end,Centre(closest),waypoints.ToArray(),truncated);
    }

    // Traverse all cells touched by the line, including both sides of corners.
    private static int Obstruction(bool[] open,int from,int to)
    {
        int dx=to%Columns-from%Columns,dy=to/Columns-from/Columns;
        int sx=Math.Sign(dx),sy=Math.Sign(dy)*Columns;
        int nx=Math.Abs(dx),ny=Math.Abs(dy),x=0,y=0;
        while (x<nx || y<ny)
        {
            int step=(2*x+1)*ny-(2*y+1)*nx;
            if (step==0 && !open[from+sy]) return from+sy;
            if (step<=0)
            {
                from+=sx;
                x++;
                if (!open[from]) return from;
            }
            if (step>=0)
            {
                from+=sy;
                y++;
                if (!open[from]) return from;
            }
        }
        return -1;
    }
}
