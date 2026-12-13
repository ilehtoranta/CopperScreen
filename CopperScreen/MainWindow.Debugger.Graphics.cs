using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using CopperMod.Amiga.Lightweight;
using Plot = CopperScreen.CopperScreenDebugPlot;

namespace CopperScreen;

internal sealed partial class MainWindow
{
    private Control _debugGraphicsPane = null!;
    private Plot _debugPlot = null!;
    private WrapPanel _plotLegend = null!;

    private Control CreateGraphicsPane()
    {
        _debugPlot = new Plot();
        _plotLegend = new WrapPanel { VerticalAlignment = VerticalAlignment.Center };
        var status = new TextBlock { FontSize = 12, Foreground = Brushes.LightGray, VerticalAlignment = VerticalAlignment.Center };
        var header = new Grid { ColumnDefinitions = new("*, Auto"), ColumnSpacing = 8 };
        header.Children.Add(_plotLegend);
        Grid.SetColumn(status, 1);
        header.Children.Add(status);

        var detail = new TextBlock
        {
            VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, Foreground = Brushes.White,
            FontFamily = _debuggerRegisters.FontFamily, FontSize = 13
        };
        var actions = new Grid { ColumnDefinitions = new("*,Auto,Auto"), ColumnSpacing = 6 };
        var previous = CreatePanelButton("Previous", () => _debugPlot.MoveBy(-1));
        var next = CreatePanelButton("Next", () => _debugPlot.MoveBy(1));
        Grid.SetColumn(previous, 1);
        Grid.SetColumn(next, 2);
        actions.Children.Add(detail);
        actions.Children.Add(previous);
        actions.Children.Add(next);
        _debugPlot.Changed += () =>
        {
            status.Text = _debugPlot.Caption;
            detail.Text = _debugPlot.Detail();
            previous.IsEnabled = next.IsEnabled = _debugPlot.Count > 1;
        };
        var panel = new Grid
        {
            RowDefinitions = new("Auto,*,Auto"), RowSpacing = 8, IsVisible = false,
            Children = { header, _debugPlot, actions }
        };
        Grid.SetRow(_debugPlot, 1);
        Grid.SetRow(actions, 2);
        return panel;
    }

    private void ShowGraphics(string? view)
    {
        _debugGraphicsPane.IsVisible = view != null;
        _debugPlot.Show(view, view == null ? null : _visibleDebugSnapshot?.Graphics);
        _plotLegend.Children.Clear();
        if (view == null) return;
        AutomationProperties.SetName(_debugPlot, view);
        void Label(string text, int color = -1)
        {
            _plotLegend.Children.Add(new TextBlock
            {
                Text = text, Margin = new Thickness(0, 0, 14, 0), FontSize = 12,
                Foreground = color < 0 ? Brushes.LightGray : new SolidColorBrush(Plot.Ink[color])
            });
        }
        switch (view)
        {
            case Plot.Overlay:
                Label("● MOVE", 0);
                Label("● WAIT / SKIP", 2);
                Label("● Inhibited", 5);
                break;
            case Plot.Bus:
                foreach (var owner in Enum.GetValues<LightweightDmaOwner>()) Label("■ " + owner, (int)owner);
                break;
            case Plot.Scope:
                for (var ch = 0; ch < 4; ch++) Label("━ AUD" + ch, ch);
                Label("DAC × volume");
                break;
            case Plot.Colors:
                Label("Select a color to inspect its register and RGB value");
                break;
        }
        if (view is Plot.Overlay or Plot.Bus) Label("Click to inspect · Scroll to zoom");
        if (view == Plot.Scope) Label("Drag to inspect");
    }
}
