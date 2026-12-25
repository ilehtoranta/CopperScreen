using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Presenters;
using Avalonia.Media;
using Avalonia.Styling;

namespace CopperScreen;

internal sealed partial class MainWindow
{
    private Button _openDebugger = null!;
    private TextBox _debugCommand = null!;
    private ComboBox _debugView = null!;
    private Border _debuggerInspectorPane = null!;
    private SelectableTextBlock _debuggerInspector = null!;
    private Grid _debuggerCpuView = null!;
    private bool _executingDebugCommand;
    private const string CpuView = "CPU and stack";

    private Control BuildDisassemblyPane()
    {
        var list = _debuggerDisassembly;
        list.SelectionMode = SelectionMode.Multiple;
        list.FontFamily = FontFamily.Parse("Consolas");
        list.FontSize = 12;
        list.Foreground = new SolidColorBrush(Color.FromRgb(226, 238, 216));
        list.Background = Brushes.Transparent;
        list.BorderThickness = new Thickness(0);
        list.Padding = new Thickness(2);
        ScrollViewer.SetHorizontalScrollBarVisibility(list, ScrollBarVisibility.Auto);
        Avalonia.Automation.AutomationProperties.SetName(list, "Disassembly");
        var style = new Style(x => x.OfType<ListBoxItem>());
        style.Setters.Add(new Setter(MinHeightProperty, 18d));
        style.Setters.Add(new Setter(PaddingProperty, new Thickness(4, 0)));
        style.Setters.Add(new Setter(MarginProperty, new Thickness(0)));
        list.Styles.Add(style);
        var selected = new Style(x => x.OfType<ListBoxItem>().Class(":selected").Template().OfType<ContentPresenter>());
        selected.Setters.Add(new Setter(ContentPresenter.ForegroundProperty, CopperScreenAppearance.OnAccent));
        selected.Setters.Add(new Setter(ContentPresenter.BackgroundProperty, CopperScreenAppearance.Accent));
        list.Styles.Add(selected);

        var actions = new WrapPanel { Margin = new Thickness(5, 5, 0, 0) };
        void Add(string caption, string name, string command)
        {
            var button = CreatePanelButton(caption, () => _ = RunDebuggerCommandAsync(
                command == "d" ? "d" : SelectedInstructionCommand(command)));
            button.FontSize = 12;
            button.MinHeight = 26;
            button.CornerRadius = new CornerRadius(5);
            button.Padding = new Thickness(8, 2);
            button.Margin = new Thickness(0, 0, 4, 3);
            Avalonia.Automation.AutomationProperties.SetName(button, name);
            ToolTip.SetTip(button, name);
            actions.Children.Add(button);
        }
        Add("Break  F9", "Toggle instruction breakpoint", "break");
        Add("Run to  Ctrl+F10", "Run to the selected instruction once", "until");
        Add("Follow PC", "Follow program counter", "d");
        var grid = new Grid { RowDefinitions = new("Auto,*") };
        grid.Children.Add(actions);
        Grid.SetRow(list, 1);
        grid.Children.Add(list);
        return new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(230, 8, 10, 14)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(56, 66, 82)),
            BorderThickness = new Thickness(1),
            Child = grid
        };
    }

    private void ShowDisassembly(CopperScreenDebugSnapshot snapshot, uint? priorInstruction)
    {
        var list = _debuggerDisassembly;
        var focused = list.IsKeyboardFocusWithin;
        var index = list.SelectedIndex;
        // A stop toggle changes the glyph but leaves the selected line in
        // place. Following the PC or jumping elsewhere starts at the top.
        if (index < 0 || index >= snapshot.Disassembly.Length ||
            priorInstruction != snapshot.InstructionAddresses.FirstOrDefault())
            index = 0;
        list.ItemsSource = snapshot.Disassembly;
        list.SelectedIndex = index;
        list.ScrollIntoView(index);
        if (focused)
        {
            list.UpdateLayout();
            list.ContainerFromIndex(index)?.Focus();
        }
    }

    private string SelectedInstructionCommand(string op)
    {
        var snapshot = _visibleDebugSnapshot!;
        var index = _debuggerDisassembly.SelectedIndex;
        var pc = _debuggerCpuView.IsVisible && (uint)index < (uint)snapshot.InstructionAddresses.Length
            ? snapshot.InstructionAddresses[index] : snapshot.Cpu.ProgramCounter;
        return $"{op} {pc:X8}";
    }

    private Control BuildDebuggerCommands()
    {
        var panel = new StackPanel { Spacing = 6, Margin = new Thickness(0, 8, 0, 0) };
        var buttons = new WrapPanel();
        void Button(string caption, string command, string help)
        {
            var button = CreatePanelButton(caption, () => _ = RunDebuggerCommandAsync(command));
            button.Margin = new Thickness(0, 0, 5, 3);
            ToolTip.SetTip(button, help);
            buttons.Children.Add(button);
        }
        Button("Continue", "run", "Run with breakpoints and data watches (F5)");
        Button("Into", "step", "Execute one instruction or enter an interrupt (F11)");
        Button("Over", "over", "Step over a subroutine (F10)");
        Button("Out", "out", "Run until this subroutine returns (Shift+F11)");
        Button("Frame", "frame", "Advance to the next completed field (F8)");
        Button("Trace", "trace", "Toggle bounded CPU, DMA, Copper and Paula recording");
        Button("Clear stops", "clear", "Remove breakpoints and watchpoints");
        buttons.Children.Add(CreatePanelButton("Copy report", CopyDebuggerReport));
        _explainSelection = CreatePanelButton("Explain selection", () => _ = ExplainDebuggerSelectionAsync());
        ToolTip.SetTip(_explainSelection, "Preview selected disassembly or Copper trace lines for optional AI explanation.");
        buttons.Children.Add(_explainSelection);
        AddDebuggerStopActions(buttons);
        buttons.Children.Add(CreatePanelButton("Reset", async () => await ResetRuntimeAsync()));
        Button("Detach", "close", "Release probes and resume (Esc)");
        panel.Children.Add(buttons);
        panel.Children.Add(_debugBaselineStatus!);
        var commandBar = new Grid { ColumnDefinitions = new("Auto,*,Auto"), ColumnSpacing = 6 };
        _debugView = new ComboBox { MinWidth = 188, VerticalAlignment = VerticalAlignment.Center };
        Avalonia.Automation.AutomationProperties.SetName(_debugView, "Debugger view");
        _debugView.SelectionChanged += (_, _) => SelectDebuggerView();
        _debugCommand = new TextBox { PlaceholderText = "break 1000    watch w dff180 2    m 2000    d f80000    cop 4000",
            VerticalAlignment = VerticalAlignment.Center };
        Avalonia.Automation.AutomationProperties.SetName(_debugCommand, "Debugger command");
        ToolTip.SetTip(_debugCommand, "Use hexadecimal addresses. Choose Commands for help.");
        _debugCommand.KeyDown += async (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            e.Handled = true;
            await RunDebuggerCommandAsync(_debugCommand.Text ?? "");
        };
        var submit = CreatePanelButton("Execute", () => _ = RunDebuggerCommandAsync(_debugCommand.Text ?? ""));
        commandBar.Children.Add(_debugView);
        Grid.SetColumn(_debugCommand, 1);
        Grid.SetColumn(submit, 2);
        commandBar.Children.Add(_debugCommand);
        commandBar.Children.Add(submit);
        panel.Children.Add(commandBar);
        return panel;
    }

    private void UpdateDebuggerInspector(CopperScreenDebugSnapshot snapshot)
    {
        var selected = _debugView.SelectedItem as string;
        var views = new[] { CpuView }.Concat(CopperScreenDebugPlot.Views).Concat(snapshot.Inspector.Keys).ToArray();
        if (_debugView.ItemsSource is not string[] items || !items.SequenceEqual(views))
        {
            _debugView.ItemsSource = views;
            _debugView.SelectedItem = selected != null && views.Contains(selected) ? selected : CpuView;
        }
        SelectDebuggerView();
    }

    private void SelectDebuggerView()
    {
        var name = _debugView.SelectedItem as string ?? CpuView;
        var cpu = name == CpuView;
        _debuggerCpuView.IsVisible = cpu;
        var plot = CopperScreenDebugPlot.Views.Contains(name);
        ShowGraphics(plot ? name : null);
        _debuggerInspectorPane.IsVisible = !cpu && !plot;
        _debuggerInspector.Text = !cpu && !plot && _visibleDebugSnapshot?.Inspector.TryGetValue(name, out var value) == true
            ? value : "";
    }

    private async Task<bool> HandleDebuggerShortcutAsync(KeyEventArgs e)
    {
        if (_runtime == null) return false;
        var active = _visibleDebugSnapshot != null;
        var command = e.Key == Key.D && e.KeyModifiers == (KeyModifiers.Control | KeyModifiers.Shift)
            ? active ? "run" : "" : !active ? null : e.Key switch
            {
                Key.Escape => "close",
                Key.F5 => "run",
                Key.F8 => "frame",
                Key.F9 when e.KeyModifiers == KeyModifiers.None => SelectedInstructionCommand("break"),
                Key.F10 when e.KeyModifiers == KeyModifiers.Control && _debuggerCpuView.IsVisible => SelectedInstructionCommand("until"),
                Key.F10 when e.KeyModifiers == KeyModifiers.None => "over",
                Key.F11 => (e.KeyModifiers & KeyModifiers.Shift) != 0 ? "out" : "step",
                _ => null
            };
        if (command == null) return active;
        e.Handled = true;
        await RunDebuggerCommandAsync(command);
        return true;
    }

    private async Task RunDebuggerCommandAsync(string command)
    {
        if (_executingDebugCommand || _runtime is not { } runtime) return;
        _executingDebugCommand = true;
        try
        {
            _moreButton.Flyout?.Hide();
            if (_visibleDebugSnapshot == null) ReleaseInteractiveInput();
            var result = await runtime.DebugAsync(command);
            if (_runtime != runtime) return;
            PresentFrame(catchUpAudio: false);
            _latestState = result.State;
            RefreshDebuggerUi(result.State.DebugSnapshot);
            UpdateToolbarStatus(result.State);
            if (!result.Success) _bench.SetStatusMessage(result.Message);
            else if (result.State.DebugSnapshot == null) _presenter.Focus();
            else
            {
                var op = command.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.ToLowerInvariant();
                if (op == "m") _debugView.SelectedItem = "Memory";
                if (op == "cop") _debugView.SelectedItem = "Copper RAM";
                if (op is "d" or "break" or "watch" or "set") _debugView.SelectedItem = CpuView;
                if (op is "d" or "step" or "over" or "out" or "frame")
                {
                    _debuggerDisassembly.SelectedIndex = 0;
                    _debuggerDisassembly.ScrollIntoView(0);
                }
                if (command.Length > 0) _debugCommand.SelectAll();
            }
        }
        finally { _executingDebugCommand = false; }
    }
}
