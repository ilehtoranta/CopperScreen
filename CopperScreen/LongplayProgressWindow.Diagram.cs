#if COPPERPLAY_PROGRESS_GRAPH
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using CopperPlay;

namespace CopperScreen;

internal sealed partial class LongplayProgressWindow
{
    private ProgressEdge[]? activePath;
    private readonly List<(ProgressEdge[] Path,Border Card)> cards=[];
    private readonly List<(LongplayDiagram.Node Node,Avalonia.Controls.Shapes.Path Line)> links=[];
    private static readonly IBrush Ink=Brush.Parse("#EAF3FF"),Muted=Brush.Parse("#B4C7DD"),
        Accent=Brush.Parse("#64E4CF"),Wire=Brush.Parse("#57728D"),PanelFill=Brush.Parse("#182B41");

    private void Pick(ProgressEdge[]? path)
    {
        activePath=path;
        choose.IsEnabled=path!=null && LongplayRouteChoice.Allowed(path,data.Goal,CopperScreenGameLongplay.MaxFields);
        if(path==null) details.Text="Only routes from this start can be selected.";
        else
        {
            var last=path[^1];
            details.Text=$"Section {Time(last.Fields())}   ·   State {last.To[..10]}   ·   Bonuses {Value(last.Bonuses)}"+
                (choose.IsEnabled ? "" : "   ·   View only");
        }
        foreach(var (route,card) in cards)
        {
            bool match=path!=null && route.SequenceEqual(path);
            card.BorderBrush=match ? Accent : Wire;
            card.Background=match ? Brush.Parse("#124344") : PanelFill;
        }
        foreach(var (node,line) in links)
            line.Stroke=Contains(node,path) ? Accent : Wire;
    }

    private static bool Contains(LongplayDiagram.Node node,ProgressEdge[]? path)=>
        path!=null && (node.Path.Length==0 ? node.Children.Any(c=>Contains(c,path)) :
            node.Path.SequenceEqual(path.Take(node.Path.Length)));

    private static TextBlock Label(string text,double size,IBrush color,bool bold=false)=>new()
    {
        Text=text,FontSize=size,Foreground=color,FontWeight=bold ? FontWeight.SemiBold : FontWeight.Normal,
        TextTrimming=TextTrimming.CharacterEllipsis,MaxWidth=246
    };

    private Control Card(LongplayDiagram.Node node)
    {
        var path=node.Path;
        var edge=path[^1];
        var (status,color)=edge.Result switch
        {
            ProgressResult.Failed=>("FAILED",Brush.Parse("#FFA29B")),
            ProgressResult.Uncertain=>("UNVERIFIED",Brush.Parse("#FFCA72")),
            ProgressResult.Complete=>("COMPLETE",Accent),
            _=>("MILESTONE",Accent)
        };
        if(path.SequenceEqual(selected)) status+="    /    NEXT RUN";
        var text=new StackPanel {Spacing=4,Children={
            Label(status,11,color,true),
            Label(edge.Evidence,16,Ink,true),
            Label(Time(node.Fields),13,Muted),
            Label($"Score {Value(edge.Score)}     ·     Lives {Value(edge.Lives)}",14,Ink)}};
        var card=new Border {Width=278,Height=118,CornerRadius=new CornerRadius(10),Padding=new Thickness(13,10),
            Background=PanelFill,BorderBrush=Wire,BorderThickness=new Thickness(2),Child=text};
        cards.Add((path,card));
        var button=new Button {Content=card,Padding=new Thickness(0),BorderThickness=new Thickness(0),
            Background=Brushes.Transparent,Tag=path};
        Avalonia.Automation.AutomationProperties.SetName(button,$"{edge.Evidence}, {status}, {Time(node.Fields)}");
        ToolTip.SetTip(button,$"{edge.Evidence}\nSection {Time(edge.Fields())}\n{edge.From[..10]} → {edge.To[..10]}");
        button.Click+=(_,_)=>Pick(path);
        return button;
    }

    private Control Diagram()
    {
        var model=new LongplayDiagram(branches,data.Origin);
        const double pitch=302;
        var canvas=new Canvas {Width=pitch*model.Root.Leaves,Height=120,HorizontalAlignment=HorizontalAlignment.Center};
        // Keep a generation of outcomes level even if one route splits later.
        static int Junctions(LongplayDiagram.Node n)=>n.Path.Length>0 ? 0 :
            1+n.Children.Select(Junctions).DefaultIfEmpty().Max();
        void Place(LongplayDiagram.Node node,double left,double top,double row)
        {
            double mid=left+pitch*node.Leaves/2;
            bool joint=node.Path.Length==0;
            double height=joint ? 46 : 118;
            double width=joint ? 250 : 278;
            var caption=node.Fields==0 ? "START   ·   0 s" :
                $"INPUT SPLIT   ·   {node.Fields/data.Hertz:0.00} s   ·   {node.Fields:N0} fields";
            Control box=joint ? new Border {Width=width,Height=height,CornerRadius=new CornerRadius(23),
                Background=Brush.Parse("#223C57"),BorderThickness=new Thickness(1),BorderBrush=Wire,
                Child=new TextBlock {Text=caption,Foreground=Ink,FontWeight=FontWeight.SemiBold,
                    HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center}} : Card(node);
            Canvas.SetLeft(box,mid-width/2);
            Canvas.SetTop(box,top);
            canvas.Children.Add(box);
            double bottom=top+height;
            canvas.Height=Math.Max(canvas.Height,bottom+16);
            if(!joint) row=bottom+46+92*node.Children.Select(Junctions).DefaultIfEmpty().Max();
            double x=left;
            foreach(var child in node.Children)
            {
                double target=x+pitch*child.Leaves/2;
                double next=child.Path.Length==0 ? bottom+46 : row;
                var geometry=new StreamGeometry();
                using(var context=geometry.Open())
                {
                    context.BeginFigure(new Point(mid,bottom),false);
                    context.CubicBezierTo(new Point(mid,bottom+30),new Point(target,bottom+16),new Point(target,bottom+46));
                    if(next>bottom+46) context.LineTo(new Point(target,next));
                    context.EndFigure(false);
                }
                var line=new Avalonia.Controls.Shapes.Path {Data=geometry,Stroke=Wire,StrokeThickness=2.5,
                    IsHitTestVisible=false};
                canvas.Children.Add(line);
                links.Add((child,line));
                Place(child,x,next,row);
                x+=pitch*child.Leaves;
            }
        }
        Place(model.Root,0,14,14+92*Junctions(model.Root));
        if(model.Truncated) details.Text="Large graph. Open history for the remaining paths.";
        var scroll=new ScrollViewer {Content=canvas,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        return new Border {Background=Brush.Parse("#0B1726"),CornerRadius=new CornerRadius(12),
            ClipToBounds=true,Child=scroll};
    }
}
#endif
