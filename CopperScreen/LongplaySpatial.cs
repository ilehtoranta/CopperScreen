using System.Text.Json;
using System.Text.Json.Serialization;

namespace CopperScreen;

internal sealed record SpatialGoal(string Mode, LongplayPoint Start, LongplayPoint Target)
{
    internal bool Valid() => Mode is "approach" or "avoid" or "detour" or "other" &&
        InBounds(Start) && InBounds(Target);

    private static bool InBounds(LongplayPoint? point) =>
        point is { X: >= 0 and < CopperScreenGameLongplay.Width, Y: >= 0 and < CopperScreenGameLongplay.Height };

    private static object PointSchema()
    {
        static object Axis(int size) => new { type="integer",minimum=0,maximum=size-1 };
        return new { type="object",properties=new { x=Axis(CopperScreenGameLongplay.Width),
            y=Axis(CopperScreenGameLongplay.Height) },required=new[] { "x","y" },additionalProperties=false };
    }

    internal static object Schema(bool checking) => new
    {
        type="object",
        properties=new
        {
            mode=new { type="string",@enum=checking
                ? new[] { "approach","avoid","detour","other","unclear" }
                : new[] { "approach","avoid","detour","other" } },
            from=PointSchema(), to=PointSchema()
        },
        required=new[] { "mode","from","to" }, additionalProperties=false
    };

    internal static SpatialGoal? Read(JsonElement root)
    {
        if (!root.TryGetProperty("spatial",out var data)) return null;
        static LongplayPoint Point(JsonElement p)
        {
            int x=p.GetProperty("x").GetInt32(), y=p.GetProperty("y").GetInt32();
            var point=new LongplayPoint(x,y);
            return InBounds(point) ? point : throw new JsonException();
        }
        var mode=data.GetProperty("mode").GetString();
        if (mode is not ("approach" or "avoid" or "detour" or "other" or "unclear")) throw new JsonException();
        return new(mode,Point(data.GetProperty("from")),Point(data.GetProperty("to")));
    }

    public LongplayPoint Vector => new(Target.X-Start.X,Target.Y-Start.Y);
    internal static double Distance(LongplayPoint a, LongplayPoint b) =>
        Math.Sqrt((a.X-b.X)*(a.X-b.X)+(a.Y-b.Y)*(a.Y-b.Y));
    internal double Gain(LongplayPoint before,LongplayPoint after) =>
        (Mode=="avoid" ? -1 : 1)*(Distance(before,Target)-Distance(after,Target));

    // The checker reports the corresponding result and control positions.
    // Local geometry can veto a positive verdict, never create one.
    internal LongplayTrialJudgment Check(SpatialGoal? observation,SpatialChanges? changes,
        bool matched,LongplayTrialJudgment judgment)
    {
        if (judgment.Verdict!="confirmed") return judgment;
        static LongplayTrialJudgment Reject(string why) => new("uncertain",why,SpatialVeto:true);
        if (observation?.Mode!=Mode || Mode=="unclear")
            return Reject("The checker did not corroborate the proposed spatial relationship to the objective.");
        if (Mode is "other" or "detour") return judgment;
        var actual=observation.Start;
        var control=matched ? observation.Target : Start;
        double gain=Gain(Start,actual), advantage=Gain(control,actual);
        if (gain<4 || advantage<4)
            return Reject($"Insufficient {Mode} progress toward the declared objective. Gain from start {gain:F0} px, versus control {advantage:F0} px. Reassess direction and obstacles.");
        if (matched && (changes==null || !changes.Supports(actual)))
            return Reject("No distinct local change supports the reported position versus the matched control. Recheck the landmark or camera movement.");
        return judgment;
    }
}

internal sealed record SpatialTile(LongplayPoint Centre,int Pixels,int Gain);
internal sealed record SpatialChanges([property: JsonIgnore] SpatialTile[] Tiles)
{
    public IEnumerable<SpatialTile> Nearby => Tiles.Take(12);
    internal bool Supports(LongplayPoint point) => Tiles.Any(t => SpatialGoal.Distance(t.Centre,point)<=14);

    // Ignore pixels identical to the original scene or to the same-time
    // control. Tile centres locate differences, not identified game objects.
    internal static SpatialChanges Measure(SpatialGoal goal,int[] before,int[] result,int[] control)
    {
        const int size=8, width=CopperScreenGameLongplay.Width, height=CopperScreenGameLongplay.Height;
        var tiles=new List<SpatialTile>();
        for (int y=0;y<height;y+=size)
        for (int x=0;x<width;x+=size)
        {
            int count=0,sx=0,sy=0;
            for (int row=y;row<y+size;row++)
            for (int col=x;col<x+size;col++)
            {
                int i=row*width+col;
                if (result[i]==before[i] || result[i]==control[i]) continue;
                count++;
                sx+=col;
                sy+=row;
            }
            if (count<3) continue;
            var centre=new LongplayPoint(sx/count,sy/count);
            tiles.Add(new(centre,count,(int)Math.Round(goal.Gain(goal.Start,centre))));
        }
        return new(tiles.OrderBy(t => SpatialGoal.Distance(goal.Start,t.Centre)).ToArray());
    }
}
