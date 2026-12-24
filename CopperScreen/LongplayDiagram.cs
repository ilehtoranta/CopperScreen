#if COPPERPLAY_PROGRESS_GRAPH
using CopperPlay;

namespace CopperScreen;

// Junctions describe the recorded inputs only. They are never replay anchors.
internal sealed class LongplayDiagram
{
    internal sealed class Node(int fields,ProgressEdge[] path)
    {
        internal readonly int Fields=fields;
        internal readonly ProgressEdge[] Path=path;
        internal readonly List<Node> Children=[];
        internal int Leaves=>Children.Count==0 ? 1 : Children.Sum(c=>c.Leaves);
    }

    private sealed class Line(ProgressEdge edge)
    {
        internal readonly ProgressEdge Edge=edge;
        internal readonly int Duration=edge.Fields();
        private int index,start;
        internal (string Held,int X,int Y,bool Latch) At(int field)
        {
            while(field>=start+Edge.Trace[index].Input.Fields)
                start+=Edge.Trace[index++].Input.Fields;
            var input=Edge.Trace[index].Input;
            return (string.Join("+",input.Held.Order(StringComparer.Ordinal)),
                field==start?input.X:0,field==start?input.Y:0,field==start);
        }
        internal int Next=>start+Edge.Trace[index].Input.Fields;
    }

    internal readonly Node Root=new(0,[]);
    private readonly ILookup<string,ProgressEdge> edges;
    private int remaining=512;
    internal bool Truncated {get;private set;}

    internal LongplayDiagram(ILookup<string,ProgressEdge> branches,string origin)
    {
        edges=branches;
        Expand(Root,origin);
    }

    private void Expand(Node parent,string state)
    {
        if(remaining<=0) {Truncated=true;return;}
        var outgoing=edges[state].Where(e=>!parent.Path.Any(p=>p.From==e.To)).ToArray();
        // Keep original observations in the history view. A later confirmation
        // of the same trace should not draw a second attempt.
        var verified=outgoing.Where(e=>e.Verified()).Select(e=>(e.To,Trace(e))).ToHashSet();
        var lines=outgoing.Where(e=>e.Result!=ProgressResult.Uncertain || !verified.Contains((e.To,Trace(e))))
            .Select(e=>new Line(e)).ToArray();
        Split(parent,parent,lines,0);
    }

    private static string Trace(ProgressEdge edge)=>Convert.ToHexString(
        System.Security.Cryptography.SHA256.HashData(System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(edge.Trace)));

    private void Finish(Node parent,Node anchor,Line line)
    {
        if(remaining--<=0) {Truncated=true;return;}
        var edge=line.Edge;
        var child=new Node(anchor.Fields+line.Duration,[..anchor.Path,edge]);
        parent.Children.Add(child);
        if(edge.Result==ProgressResult.Milestone && child.Path.Length<64) Expand(child,edge.To);
    }

    private void Split(Node parent,Node anchor,Line[] lines,int field)
    {
        if(lines.Length==0) return;
        if(lines.Length==1) {Finish(parent,anchor,lines[0]);return;}
        // Skip equal spans, even when two recordings hold the same control
        // for different durations. Preserve relative mouse input and relatches.
        while(true)
        {
            if(remaining<=0) {Truncated=true;return;}
            var groups=lines.Where(l=>l.Duration>field).GroupBy(l=>l.At(field)).ToArray();
            if(groups.Length==1 && groups[0].Count()==lines.Length)
            {
                field=lines.Min(l=>l.Next);
                continue;
            }
            if(field>0 && groups.Length>0)
            {
                var joint=new Node(anchor.Fields+field,[]);
                parent.Children.Add(joint);
                parent=joint;
            }
            foreach(var end in lines.Where(l=>l.Duration==field)) Finish(parent,anchor,end);
            foreach(var group in groups)
                Split(parent,anchor,group.ToArray(),group.Min(l=>l.Next));
            return;
        }
    }
}
#endif
