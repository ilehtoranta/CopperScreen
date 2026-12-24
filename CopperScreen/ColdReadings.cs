#if COPPERPLAY_COLD_PROGRESS
using CopperPlay;
namespace CopperScreen;

internal sealed class ColdReadings
{
    private readonly Dictionary<int,ScreenNumber[]> anchors = [];

    internal OutcomeWindow Window(int id,int parent,int width,int height,int[] before,int[] end,
        int[] later,List<int[]> omitted,bool reset)
    {
        ScreenNumber[] Read(int[] pixels) => LongplayNumbers.Read(pixels,width,height,wide:true)
            .Where(n=>n.Quality>=85 && n.Digits.Length<=18).ToArray();
        // Keep a field's alignment when the number of digits grows or shrinks.
        static bool Same(ScreenNumber a,ScreenNumber b) =>
            Math.Abs(a.Y-b.Y)<=1 && Math.Abs(a.Height-b.Height)<=1 &&
            Math.Min(Math.Abs(a.Right-b.Right),Math.Abs(a.X-b.X))<=Math.Max(2,a.Height/5);
        var original=Read(before);
        var fields=anchors.GetValueOrDefault(parent,original).ToList();
        foreach(var n in original)
            if(!fields.Any(f=>Same(n,f))) fields.Add(n);
        anchors[id]=fields.ToArray();
        OutcomeFrame Frame(int[] pixels,ScreenNumber[] numbers)
        {
            Dictionary<string,long> values=[];
            foreach(var field in fields)
            {
                var hits=numbers.Where(n=>Same(n,field)).ToArray();
                if(hits.Length==1 && fields.Count(f=>Same(hits[0],f))==1)
                    values[$"{field.Right},{field.Y}"]=hits[0].Value;
            }
            return new(LongplayWords.ResultLines(pixels,width,height),values);
        }
        return new(Frame(before,original),Frame(end,Read(end)),Frame(later,Read(later)),
            omitted.Select(c=>Frame(c,Read(c))).ToArray(),reset)
            {Place=PlaceSample.Measure(width,height,before,end,later,omitted)};
    }
}
#endif
