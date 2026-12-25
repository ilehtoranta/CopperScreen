using System.Buffers.Binary;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.LogicalTree;
using CopperScreen;
using Plot = CopperScreen.CopperScreenDebugPlot;

namespace CopperScreen.Tests;

public sealed partial class LaunchWorkflowTests
{
    // A standalone 68000 program. Each WAIT changes COLOR00, the audio channels
    // loop over a common test wave at four different periods and amplitudes.
    private string InspectorRom()
    {
        var path = DefaultRomFixture(0, "scope");
        var rom = File.ReadAllBytes(path);
        BinaryPrimitives.WriteUInt32BigEndian(rom, 0x70000);
        BinaryPrimitives.WriteUInt32BigEndian(rom.AsSpan(4), 0xFC0100);
        var pc = 0x100;
        void Words(params ushort[] code)
        {
            foreach (var w in code)
            {
                BinaryPrimitives.WriteUInt16BigEndian(rom.AsSpan(pc), w);
                pc += 2;
            }
        }
        void Store(int address, int value) => Words(0x33fc, (ushort)value, (ushort)(address >> 16), (ushort)address);
        Words(0x13fc, 3, 0xbf, 0xe201, 0x13fc, 2, 0xbf, 0xe001); // DDRA, PRA, clear OVL
        var next = 0x2000;
        void Copper(int a, int b)
        {
            Store(next, a);
            Store(next + 2, b);
            next += 4;
        }
        for (var n = 0; n < 32; n++)
        {
            var color = ((n % 16) << 8) | ((15 - n % 16) << 4) | (n * 7 & 15);
            Store(0xdff180 + n * 2, color);
            Copper(((48 + 6 * n) << 8) | (n % 4 * 24 + 65), 0xfffe);
            Copper(0x0180, color);
        }
        Copper(0xffff, 0xfffe);
        for (var n = 0; n < 16; n++)
        {
            var wave = 15 * n - 120;
            Store(0x3000 + 2 * n, (wave & 255) * 257);
        }
        for (var n = 0; n < 4; n++)
        {
            var aud = 0xdff0a0 + 16 * n;
            Store(aud, 0);
            Store(aud + 2, 0x3000);
            Store(aud + 4, 16);
            Store(aud + 6, 250 + 91 * n);
            Store(aud + 8, 64 - n * 10);
        }
        Store(0xdff080, 0);
        Store(0xdff082, 0x2000);
        Store(0xdff096, 0x828f);
        Store(0xdff088, 0);
        Words(0x60fe);
        File.WriteAllBytes(path, rom);
        return path;
    }

    [Fact]
    public Task DebuggerShortcutsAndCommandBoxStepOnTheOwnerAndReleaseFocus() => UiAsync(async () =>
    {
        var window = new MainWindow([], new CopperScreenRecentSession(_root));
        window.Show();
        try
        {
            var disk = Path.Combine(_root, "keyboard.adf");
            File.WriteAllBytes(disk, new byte[901120]);
            window.SelectOriginalRom(InspectorRom());
            var launching = OpenGame(window, disk);
            Click(DialogAction(await GameDialog(window, "Launch floppy game"), "Start game"));
            await launching;
            var runtime = (CopperScreenRuntime)typeof(MainWindow).GetField("_runtime", GameInstance)!.GetValue(window)!;
            await Until(() => runtime.CurrentState.FrameNumber >= 3);
            var active = typeof(MainWindow).GetField("_visibleDebugSnapshot", GameInstance)!;
            CopperScreenDebugSnapshot? Snapshot() => (CopperScreenDebugSnapshot?)active.GetValue(window);
            void Shortcut(Key key, RawInputModifiers mods = RawInputModifiers.None)
            {
                window.KeyPress(key, mods, PhysicalKey.None, null);
                window.KeyRelease(key, mods, PhysicalKey.None, null);
            }

            Shortcut(Key.D, RawInputModifiers.Control | RawInputModifiers.Shift);
            await Until(() => Snapshot() != null);
            var command = Named<TextBox>(window, "Debugger command");
            Assert.True(command.Focus());
            command.Text = "set d6 12345678";
            Shortcut(Key.Enter);
            await Until(() => Snapshot()?.Cpu.DataRegisters[6] == 0x12345678);
            var cycles = Snapshot()!.Cpu.Cycles;
            Shortcut(Key.F11);
            await Until(() => Snapshot()!.Cpu.Cycles > cycles);
            Assert.Equal("Step", Snapshot()!.ReasonCode);
            window.UpdateLayout();
            var registers = (TextBlock)typeof(MainWindow).GetField("_debuggerRegisters", GameInstance)!.GetValue(window)!;
            Assert.Contains("A7=$", registers.Text);
            Assert.Contains("D6=$12345678", registers.Text);
            var view = registers.GetLogicalAncestors().OfType<ScrollViewer>().First();
            Assert.True(view.Extent.Width <= view.Viewport.Width + 1);
            Capture(window, "debug-registers");

            // Select a real four-word instruction with the mouse. Neither
            // instruction indexes nor addresses are parsed from display text.
            var pc = Snapshot()!.Cpu.ProgramCounter;
            command.Text = "d fc0100";
            Shortcut(Key.Enter);
            await Until(() => Snapshot()!.Disassembly[0].Contains("00FC0100"));
            window.UpdateLayout();
            var instructions = Named<ListBox>(window, "Disassembly");
            var item = Assert.IsType<ListBoxItem>(instructions.ContainerFromIndex(1));
            var position = item.TranslatePoint(new Point(120, item.Bounds.Height / 2), window)!.Value;
            window.MouseMove(position);
            window.MouseDown(position, MouseButton.Left);
            window.MouseUp(position, MouseButton.Left);
            Assert.Equal(1, instructions.SelectedIndex);
            Shortcut(Key.F9);
            await Until(() => Snapshot()?.Diagnostics.Length == 1);
            Assert.Contains("00FC0108", Snapshot()!.Diagnostics[0]);
            Assert.Contains("● 00FC0108", Snapshot()!.Disassembly[1]);
            Assert.Equal(1, instructions.SelectedIndex);
            Capture(window, "debug-disassembly");
            Shortcut(Key.Down);
            Assert.Equal(2, instructions.SelectedIndex);
            Shortcut(Key.Up);
            Assert.Equal(1, instructions.SelectedIndex);
            Click(Named<Button>(window, "Toggle instruction breakpoint"));
            await Until(() => Snapshot()?.Diagnostics.Length == 0);
            Click(Named<Button>(window, "Follow program counter"));
            await Until(() => Snapshot()!.Disassembly[0].Contains(pc.ToString("X8")));
            Assert.Equal(0, instructions.SelectedIndex);
            instructions.SelectedIndex = 5;
            var prior = Snapshot();
            Click(Named<Button>(window, "Follow program counter"));
            await Until(() => Snapshot() != prior);
            Assert.Equal(0, instructions.SelectedIndex);
            Shortcut(Key.F10, RawInputModifiers.Control);
            await Until(() => Snapshot()?.ReasonCode == "Breakpoint");
            Assert.Equal(pc, Snapshot()!.Cpu.ProgramCounter);
            Assert.Empty(Snapshot()!.Diagnostics);
            var field = Snapshot()!.FrameNumber;
            Shortcut(Key.F8);
            await Until(() => Snapshot()!.FrameNumber > field);
            Assert.Equal(field + 1, Snapshot()!.FrameNumber);
            var picker = Named<ComboBox>(window, "Debugger view");
            picker.SelectedItem = "Chipset";
            Assert.Contains("DSKBYTR", Snapshot()!.Inspector["Chipset"]);
            Capture(window, "debug-chipset");
            Shortcut(Key.Escape);
            await Until(() => Snapshot() == null && !runtime.CurrentState.IsPaused);
            await Until(() => runtime.CurrentState.FrameNumber >= field + 3);
        }
        finally
        {
            foreach (var dialog in window.OwnedWindows.ToArray()) dialog.Close();
            window.Close();
        }
    });

    [Fact]
    public Task DesktopDebuggerPreviewsOnlySelectedDisassemblyAndCopperTraceLines() => UiAsync(async () =>
    {
        var session = new CopperScreenRecentSession(_root);
        Assert.True(session.RememberAiModels(new("gpt-6-luna", "gpt-5.4")));
        var window = new MainWindow([], session);
        window.Show();
        try
        {
            CopperPlayUi.Configure(window);
            var disk = Path.Combine(_root, "explain.adf");
            File.WriteAllBytes(disk, new byte[901120]);
            window.SelectOriginalRom(InspectorRom());
            var launching = OpenGame(window, disk);
            Click(DialogAction(await GameDialog(window, "Launch floppy game"), "Start game"));
            await launching;
            var runtime = (CopperScreenRuntime)typeof(MainWindow).GetField("_runtime", GameInstance)!.GetValue(window)!;
            await Until(() => runtime.CurrentState.FrameNumber >= 3);
            Task Execute(string command) => (Task)typeof(MainWindow).GetMethod("RunDebuggerCommandAsync", GameInstance)!
                .Invoke(window, [command])!;
            await Execute("");
            // Compare the Help preview with the native capture of the same paused guest field.
            var expectedPath = Path.Combine(_root, "hint-control.png");
            Assert.True((await runtime.SaveScreenshotAsync(expectedPath)).Success);
            using (var expected = new Avalonia.Media.Imaging.Bitmap(expectedPath))
            {
                Click(Named<Button>(window, "Help"));
                var help = window.OwnedWindows.Single(w => w.Title == "CopperScreen Help");
                try
                {
                    help.GetLogicalDescendants().OfType<Expander>().Single(e => e.Header is "Game hint").IsExpanded = true;
                    Named<TextBox>(help, "Optional game question").Text = "What is on screen?";
                    var review = help.GetLogicalDescendants().OfType<Button>().Single(b => Equals(b.Content, "Preview game picture"));
                    Assert.True(review.IsEnabled);
                    Click(review);
                    await Until(() => help.OwnedWindows.Any(d => d.Title == "Review game hint"));
                    var preview = help.OwnedWindows.Single(w => w.Title == "Review game hint");
                    Assert.Contains("GPT-6 Luna", Named<TextBlock>(preview, "AI model for this request").Text);
                    var picture = Assert.IsType<Avalonia.Media.Imaging.Bitmap>(Named<Image>(preview, "Game picture to send to OpenAI").Source);
                    using var actualPng = new MemoryStream();
                    using var expectedPng = new MemoryStream();
                    picture.Save(actualPng);
                    expected.Save(expectedPng);
                    Assert.Equal(expectedPng.ToArray(), actualPng.ToArray());
                    Assert.Equal("What is on screen?", Named<TextBox>(preview, "Game question to send to OpenAI").Text);
                    Assert.False(Named<TextBox>(preview, "Game hint result").IsVisible);
                }
                finally
                {
                    foreach (var child in help.OwnedWindows.ToArray()) child.Close();
                    help.Close();
                }
            }

            var picker = Named<ComboBox>(window, "Debugger view");
            var list = Named<ListBox>(window, "Disassembly");
            list.Selection!.Clear();
            list.Selection.Select(1);
            list.Selection.Select(3);
            var disassembly = runtime.CurrentState.DebugSnapshot!.Disassembly;
            await CheckPreview("68k disassembly", [disassembly[1], disassembly[3]]);
            await Execute("trace");
            await Execute("frame");
            await Execute("frame");
            picker.SelectedItem = "Copper trace";
            var inspector = (SelectableTextBlock)typeof(MainWindow).GetField("_debuggerInspector", GameInstance)!.GetValue(window)!;
            var trace = inspector.Text!.ReplaceLineEndings("\n");
            var lines = trace.Split('\n');
            Assert.True(lines.Length > 2);
            var actualText = inspector.Text!;
            var start = actualText.IndexOf(lines[1], StringComparison.Ordinal);
            Assert.True(start > 0);
            inspector.SelectionStart = start;
            inspector.SelectionEnd = start + lines[1].Length;
            await CheckPreview("Copper execution trace", [lines[1]]);

            async Task CheckPreview(string view, string[] expected)
            {
                var before = runtime.CurrentState.DebugSnapshot!;
                var explain = window.GetLogicalDescendants().OfType<Button>().Single(b => Equals(b.Content, "Explain selection"));
                Click(explain);
                await Until(() => window.OwnedWindows.Any(d => d.Title == "Review debugger selection"));
                var dialog = window.OwnedWindows.Single(d => d.Title == "Review debugger selection");
                Assert.Equal("Model: GPT-5.4. API charges may apply.", Named<TextBlock>(dialog, "AI model for this request").Text);
                using var payload = JsonDocument.Parse(Named<TextBox>(dialog, "Report to send to OpenAI").Text!);
                Assert.Equal(view, payload.RootElement.GetProperty("view").GetString());
                Assert.Equal(expected, payload.RootElement.GetProperty("lines").EnumerateArray().Select(line => line.GetString()!).ToArray());
                Assert.Same(before, runtime.CurrentState.DebugSnapshot);
                dialog.Close();
            }
        }
        finally
        {
            foreach (var dialog in window.OwnedWindows.ToArray()) dialog.Close();
            window.Close();
        }
    });

    [Fact]
    public Task DesktopDebuggerReviewsAndComparesTwoActualStopsWithoutSending() => UiAsync(async () =>
    {
        var session = new CopperScreenRecentSession(_root);
        Assert.True(session.RememberAiModels(new(DebuggerId: "gpt-5.4")));
        var window = new MainWindow([], session);
        window.Show();
        try
        {
            CopperPlayUi.Configure(window);
            var disk = Path.Combine(_root, "stops.adf");
            File.WriteAllBytes(disk, new byte[901120]);
            window.SelectOriginalRom(InspectorRom());
            var launch = OpenGame(window, disk);
            Click(DialogAction(await GameDialog(window, "Launch floppy game"), "Start game"));
            await launch;
            Task Execute(string command) => (Task)typeof(MainWindow).GetMethod("RunDebuggerCommandAsync", GameInstance)!
                .Invoke(window, [command])!;
            var runtime = (CopperScreenRuntime)typeof(MainWindow).GetField("_runtime", GameInstance)!.GetValue(window)!;
            await Until(() => runtime.CurrentState.FrameNumber >= 3);
            await Execute("");
            var first = runtime.CurrentState.DebugSnapshot!;
            Assert.NotNull(first.StopContext);

            Button Action(string caption) => window.GetLogicalDescendants().OfType<Button>().Single(b => Equals(b.Content, caption));
            using (var json = OpenPreview("Explain this stop", "Review debugger stop"))
            {
                var location = json.RootElement.GetProperty("stop");
                Assert.Equal("Manual pause", location.GetProperty("reason").GetString());
                Assert.Equal($"${first.Cpu.ProgramCounter:X8}", location.GetProperty("pc").GetString());
                Assert.Same(first, runtime.CurrentState.DebugSnapshot);
            }

            Click(Action("Mark baseline"));
            Assert.False(Action("Compare two stops").IsEnabled);
            await Execute("d 00010000");
            Assert.Same(first.StopContext, runtime.CurrentState.DebugSnapshot!.StopContext);
            Assert.False(Action("Compare two stops").IsEnabled);
            await Execute("step");
            var second = runtime.CurrentState.DebugSnapshot!;
            Assert.NotSame(first.StopContext, second.StopContext);
            Assert.True(Action("Compare two stops").IsEnabled);
            using (var json = OpenPreview("Compare two stops", "Review debugger stop comparison"))
            {
                var root = json.RootElement;
                Assert.Equal("Manual pause", root.GetProperty("baseline").GetProperty("reason").GetString());
                Assert.Equal("Step", root.GetProperty("current").GetProperty("reason").GetString());
                Assert.Contains(root.GetProperty("changedCpuFields").EnumerateArray(), c => c.GetProperty("field").GetString() == "Cycles");
                Assert.DoesNotContain("stops.adf", root.GetRawText());
                Assert.Same(second, runtime.CurrentState.DebugSnapshot);
            }
            var settings = CopperPlayUi.Open(window);
            Click(CopperPlayUi.Command(settings, "Forget key"));
            settings.Close();
            Assert.False(Action("Explain this stop").IsVisible);
            Assert.False(Action("Explain selection").IsVisible);
            Assert.True(Action("Compare two stops").IsEnabled);
            Click(Action("Compare two stops"));
            var local = window.OwnedWindows.Single(w => w.Title == "Debugger stop comparison");
            Assert.Contains("changedCpuFields", Assert.IsType<TextBox>(local.Content).Text);
            local.Close();
            Click(Action("Clear baseline"));
            Assert.False(Action("Compare two stops").IsEnabled);

            JsonDocument OpenPreview(string button, string dialogTitle)
            {
                Click(Action(button));
                var dialog = window.OwnedWindows.Single(w => w.Title == dialogTitle);
                Assert.Equal("Model: GPT-5.4. API charges may apply.", Named<TextBlock>(dialog, "AI model for this request").Text);
                var preview = Named<TextBox>(dialog, "Debugger stop excerpt to send to OpenAI");
                Assert.False(Named<TextBox>(dialog, "Debugger stop result").IsVisible);
                var json = JsonDocument.Parse(preview.Text!);
                dialog.Close();
                return json;
            }
        }
        finally
        {
            foreach (var dialog in window.OwnedWindows.ToArray()) dialog.Close();
            window.Close();
        }
    });

    [Fact]
    public Task DesktopDebuggerPlotsTheCompletedCopperFieldAndFourLiveChannels() => UiAsync(async () =>
    {
        var window = new MainWindow([], new CopperScreenRecentSession(_root));
        window.Show();
        try
        {
            var disk = Path.Combine(_root, "scope.adf");
            File.WriteAllBytes(disk, new byte[901120]);
            window.SelectOriginalRom(InspectorRom());
            var launching = OpenGame(window, disk);
            Click(DialogAction(await GameDialog(window, "Launch floppy game"), "Start game"));
            await launching;
            var runtime = (CopperScreenRuntime)typeof(MainWindow).GetField("_runtime", GameInstance)!.GetValue(window)!;
            await Until(() => runtime.CurrentState.FrameNumber >= 3);
            Task Execute(string command) => (Task)typeof(MainWindow).GetMethod("RunDebuggerCommandAsync", GameInstance)!
                .Invoke(window, [command])!;
            await Execute("");
            var picker = Named<ComboBox>(window, "Debugger view");
            Assert.DoesNotContain("CD32", picker.Items.Cast<string>());
            picker.SelectedItem = Plot.Overlay;
            var plot = Named<Plot>(window, Plot.Overlay);
            Assert.Contains("Choose Trace", plot.Detail());
            await Execute("trace");
            await Execute("frame");
            await Execute("frame");
            Assert.Equal(Plot.Overlay, picker.SelectedItem);
            window.UpdateLayout();
            var graphics = runtime.CurrentState.DebugSnapshot!.Graphics!;
            var field = graphics.Field!;
            Assert.True(plot.Bounds.Width > 200 && plot.Bounds.Height > 100, plot.Bounds.ToString());
            Assert.Equal(field.Copper.Length, plot.Count);
            var write = field.Copper.First(e => e.WroteRegister && e.Beam.Line == 144);
            var width = Math.Min(plot.Bounds.Width, plot.Bounds.Height * 454 / field.Height);
            var height = width * field.Height / 454;
            var px = (plot.Bounds.Width - width) / 2 + width * (write.Beam.ColorClock + .5) / 227;
            var py = (plot.Bounds.Height - height) / 2 + height * (write.Beam.Line + .5) / field.Height;
            plot.SelectAt(new Point(px, py));
            Assert.Contains("V144", plot.Detail());
            Assert.Contains(write.Instruction.ToString(), plot.Detail());
            var row = write.Beam.Line * field.Width;
            var edge = Array.FindIndex(field.Pixels, row, field.Width, c => (c & 0xFFFFFF) == 0x00ff00) - row;
            Assert.Equal(67, write.Beam.ColorClock);
            Assert.Equal(66 * field.PixelsPerClock, edge);
            Assert.Contains($"x{edge}", plot.Detail());
            Capture(window, "debug-copper");

            picker.SelectedItem = Plot.Bus;
            Assert.True(plot.Count > field.Copper.Length);
            plot.SelectAt(new Point(px, py));
            Assert.Contains("Copper", plot.Detail());
            Capture(window, "debug-dma");
            picker.SelectedItem = Plot.Scope;
            Assert.Equal(4096, plot.Count);
            for (var ch = 0; ch < 4; ch++)
            {
                Assert.Contains(graphics.Levels, p => p[ch] > 0);
                Assert.Contains(graphics.Levels, p => p[ch] < 0);
            }
            plot.SelectAt(new Point(plot.Bounds.Width / 2, plot.Bounds.Height / 2));
            Assert.Contains("AUD3", plot.Detail());
            Capture(window, "debug-paula");

            picker.SelectedItem = Plot.Colors;
            Assert.Equal(32, plot.Count);
            plot.MoveBy(1);
            Assert.Contains("#11EE77", plot.Detail());
            Capture(window, "debug-colors");

            picker.SelectedItem = "Copper RAM";
            Assert.False(plot.IsEffectivelyVisible);
            Assert.Equal(0, plot.Count);
            await Execute("close");
            Assert.False(runtime.CurrentState.IsPaused);
        }
        finally
        {
            foreach (var dialog in window.OwnedWindows.ToArray()) dialog.Close();
            window.Close();
        }
    });
}
