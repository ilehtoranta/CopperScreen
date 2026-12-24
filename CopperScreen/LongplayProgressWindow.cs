#if COPPERPLAY_PROGRESS_GRAPH
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using CopperPlay;

namespace CopperScreen;

internal sealed partial class LongplayProgressWindow : Window
{
    private readonly LongplayTreeData data;
    private readonly TreeView tree=new();
    private readonly TextBlock details=Note("");
    private readonly Button choose=new() { Content="Use on next run",IsEnabled=false };
    private readonly Button clear=new() { Content="Clear selection" };
    private readonly ILookup<string,ProgressEdge> branches;
    private readonly string objective;
    private readonly ProgressEdge[] selected;

    private static TextBlock Note(string text)=>new() { Text=text,TextWrapping=TextWrapping.Wrap };
    private static string Value(RouteReading? reading)=>reading==null ? "—" :
        reading.Value.ToString("N0")+(reading.Confirmed ? "" : " ?");
    private string Time(int fields)=>$"≈ {fields/data.Hertz:0.0} s · {fields:N0} fields";

    internal LongplayProgressWindow(LongplayTreeData model)
    {
        data=model;
        Title="Progress tree";
        Width=980; Height=760; MinWidth=420; MinHeight=400;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        objective=RoutePreference.Parse(data.Goal).Objective;
        branches=data.Graph.Edges.Where(e=>e.Objective==objective).ToLookup(e=>e.From);
        selected=data.Selected?.Resolve(data.Graph,data.Origin,data.Goal,CopperScreenGameLongplay.MaxFields)??[];
        var heading=Note(string.IsNullOrEmpty(objective) ? "Normal play" : objective);
        heading.FontSize=19;
        heading.FontWeight=FontWeight.SemiBold;
        heading.MaxHeight=62;
        var summary=Note(data.Selected==null ? "Next run uses automatic route selection." :
            selected.Length==0 ? CopperScreenGameLongplay.StaleChoice :
            $"Next run → {selected[^1].Evidence}   ·   {Time(selected.Sum(e=>e.Fields()))}");
        var history=new CheckBox { Content="Show history and other starts" };
        var header=new StackPanel {Spacing=5,Children={heading,summary,
            Note("Follow the lines from the start. Times are cumulative.  — unknown    ? tentative"),history}};
        var close=new Button {Content="Close"};
        close.Click+=(_,_)=>Close();
        var buttons=new WrapPanel { Children={choose,clear,close} };
        foreach(var button in buttons.Children) button.Margin=new Thickness(0,0,8,4);
        var footer=new StackPanel {Spacing=8,Children={details,
            Note("Use the same start, objective and output folder with Luna-direct and Recall. Play with AI pauses at your selection. Practice explores independently."),buttons}};
        var body=new DockPanel {Margin=new Thickness(18)};
        DockPanel.SetDock(header,Dock.Top);
        DockPanel.SetDock(footer,Dock.Bottom);
        header.Margin=new Thickness(0,0,0,12);
        footer.Margin=new Thickness(0,12,0,0);
        body.Children.Add(header);
        body.Children.Add(footer);
        var diagram=Diagram();
        tree.IsVisible=false;
        body.Children.Add(new Grid {Children={diagram,tree}});
        history.IsCheckedChanged+=(_,_)=>{
            tree.IsVisible=history.IsChecked==true;
            diagram.IsVisible=!tree.IsVisible;
            Pick(tree.IsVisible ? (tree.SelectedItem as TreeViewItem)?.Tag as ProgressEdge[] : null);
        };
        Content=body;
        clear.IsEnabled=data.Selected!=null;
        clear.Click+=(_,_)=>Save([]);
        choose.Click+=(_,_)=>{
            if(choose.IsEnabled && activePath!=null) Save(activePath);
        };
        tree.SelectionChanged+=(_,_)=>Pick((tree.SelectedItem as TreeViewItem)?.Tag as ProgressEdge[]);
        foreach(var edge in branches[data.Origin]) tree.Items.Add(Branch([edge]));
        if(tree.Items.Count==0)
            details.Text="No branches from this start yet. Enable Recall and play to discover routes.";
        // Keep disconnected, older and other-objective observations available for inspection.
        var reachable=new HashSet<string>{data.Origin};
        var pending=new Queue<string>();
        pending.Enqueue(data.Origin);
        while(pending.TryDequeue(out var state))
            foreach(var e in branches[state])
                if(e.Result==ProgressResult.Milestone && reachable.Add(e.To)) pending.Enqueue(e.To);
        var other=new TreeViewItem {Header="Other starts and objectives · section times · view only"};
        foreach(var e in data.Graph.Edges.Where(e=>e.Objective!=objective || !reachable.Contains(e.From)))
            other.Items.Add(new TreeViewItem {Header=Row(e,e.Fields(),false)});
        if(other.Items.Count>0) tree.Items.Add(other);
    }

    private TreeViewItem Branch(ProgressEdge[] path)
    {
        var edge=path[^1];
        bool chosen=path.SequenceEqual(selected);
        var item=new TreeViewItem {Header=Row(edge,path.Sum(e=>e.Fields()),chosen),Tag=path};
        if(edge.Result!=ProgressResult.Milestone || path.Length>=64) return item;
        var children=branches[edge.To].Where(e=>!path.Any(p=>p.From==e.To)).ToArray();
        if(children.Length==0) return item;
        // Materialize only expanded paths in graphs with shared descendants.
        item.Items.Add("…");
        bool loaded=false;
        item.PropertyChanged+=(_,change)=>{
            if(loaded || change.Property!=TreeViewItem.IsExpandedProperty || !item.IsExpanded) return;
            loaded=true;
            item.Items.Clear();
            foreach(var child in children) item.Items.Add(Branch([..path,child]));
        };
        if(path.Length<selected.Length && path.SequenceEqual(selected.Take(path.Length))) item.IsExpanded=true;
        return item;
    }

    private Control Row(ProgressEdge edge,int fields,bool chosen)
    {
        var title=new TextBlock {Text=(chosen ? "✓ Next run   " : "")+edge.Evidence+"   ·   "+edge.To[..8],
            FontWeight=FontWeight.SemiBold,TextTrimming=TextTrimming.CharacterEllipsis,MaxWidth=550};
        var metrics=new TextBlock {Text=$"{edge.Result}   ·   {Time(fields)}   ·   Score {Value(edge.Score)}   ·   Lives {Value(edge.Lives)}",
            FontSize=13,Opacity=0.85};
        var row=new StackPanel {Spacing=3,Margin=new Thickness(0,5),Children={title,metrics}};
        ToolTip.SetTip(row,$"{edge.Objective}\n{edge.Evidence}\n{edge.From[..10]} → {edge.To[..10]}");
        return row;
    }

    private void Save(ProgressEdge[] path)
    {
        try
        {
            data.Save(path);
            Close(path.Length==0 ? "Automatic selection restored." : "Saved for the next matching Direct run.");
        }
        catch(Exception ex) when(ex is IOException or InvalidOperationException or InvalidDataException or
            UnauthorizedAccessException or System.Text.Json.JsonException)
        { details.Text=ex.Message; }
    }
}
#endif
