using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.Platform.Storage;

namespace CopperScreen;

internal sealed partial class MainWindow
{
    private async Task ShowPlaythrough(Window owner, PortablePlaythrough script, string rom, string image)
    {
        using var screen = AutonomousDisplay.CreateScreen();
        var player = new PlaythroughPlayer();
        string edition = script.Tape.Edition;
        var dialog = new Window
        {
            Title = FeedbackView.Name(edition) + " · Playthrough", Width = 900, Height = 720,
            MinWidth = 480, MinHeight = 440, WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        var status = SettingsNote("Starting the private A500…");
        var pause = new Button { Content = "Pause" };
        var manual = new Button { Content = "Take control", IsEnabled = false };
        var stop = new Button { Content = "Stop" };
        var verify = new Button { Content = "Verify replay" };
        var upgrade = new Button { Content = "Save v2 copy", IsVisible = false };
        var play = new Button { Content = "Replay" };
        var movie = new Button { Content = "Export video" };
        var speed = new ComboBox { ItemsSource = new[] { "0.5×", "1×", "2×", "4×", "Unlimited" }, SelectedIndex = 1 };
        var chapter = new ComboBox
        {
            PlaceholderText = "Jump to chapter",
            ItemsSource = Enumerable.Range(1, script.Chapters.Length).Select(i => FeedbackView.Chapter(edition, i)).ToArray()
        };
        var panel = new StackPanel { Spacing = 6, Margin = new Thickness(10) };
        var extended = new CheckBox { Content = "Include loading, menus and extended ending" };
        var mp4 = new CheckBox { Content = "Also save MP4 (FFmpeg)" };
        var video = VideoExportSettings(_recentSession.VideoOptions, out var settings);
        var export = new StackPanel { Children = { video, extended, mp4, movie } };
        panel.Children.Add(status);
        panel.Children.Add(new WrapPanel { Children = { pause, speed, chapter, manual, stop, play, verify, upgrade } });
        panel.Children.Add(export);
        var controls = new ScrollViewer { Content = panel, MaxHeight = 230 };
        DockPanel.SetDock(controls, Dock.Bottom);
        dialog.Content = new DockPanel { Children = { controls, screen } };

        // Only the worker touches the private machine. The dispatcher
        // samples the newest complete frame without queuing stale pictures.
        int[] pixels = new int[FeedbackView.Width * FeedbackView.Height];
        object gate = new();
        string? pending = null;
        bool playable = false;
        player.Present = (machine, field, label) =>
        {
            lock (gate)
            {
                FeedbackView.CopyScreen(machine, pixels);
                playable = field > 0 && label != "Seeking";
                int index = Array.BinarySearch(script.Chapters, field);
                string stage = field < 0 ? "Boot" : FeedbackView.Chapter(edition, index >= 0 ? index + 1 : ~index);
                pending = $"{stage} · {Math.Abs(field):N0} fields · " +
                    (label == "Manual" ? "Arrows and Space · Return to replay discards manual changes" : label);
            }
        };
        FeedbackView? rendering = null;
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
        timer.Tick += (_, _) =>
        {
            if (rendering != null)
            {
                var progress = rendering.TakeLatest(ref pixels, out bool picture);
                if (picture) screen.Update(pixels);
                if (progress != null) status.Text = $"{progress.Detail} · {progress.Percent}%";
                return;
            }
            lock (gate)
            {
                if (pending == null) return;
                screen.Update(pixels);
                status.Text = pending;
                manual.IsEnabled = playable;
                pending = null;
            }
        };
        CancellationTokenSource? active = null;
        bool closing = false;
        async Task Run(bool check = false, string? folder = null, string? upgradePath = null)
        {
            if (active != null) return;
            using var cancel = new CancellationTokenSource();
            active = cancel;
            bool watching = !check && folder == null;
            player.Paused = player.TakeControl = false;
            player.Buttons = 0;
            player.Seek(-1);
            speed.SelectedIndex = check ? 4 : 1;
            player.Speed = check ? 0 : 1;
            pause.Content = "Pause";
            manual.Content = "Take control";
            chapter.SelectedIndex = -1;
            manual.IsEnabled = false;
            pause.IsEnabled = chapter.IsEnabled = true;
            pause.IsVisible = manual.IsVisible = speed.IsVisible = chapter.IsVisible = watching;
            upgrade.IsVisible = verify.IsVisible = play.IsVisible = export.IsVisible = false;
            stop.IsVisible = true;
            status.Text = folder != null ? "Rendering checked video…" : check ? "Verifying…" : "Booting…";
            rendering = folder == null ? null : new FeedbackView(edition, new LongplayBudget(LongplayLimits.Default));
            timer.Start();
            try
            {
                var options = settings();
                bool extra = extended.IsChecked == true, copy = mp4.IsChecked == true;
                string result = await Task.Run(() =>
                {
                    if (folder != null)
                    {
                        return CopperScreenGameLongplay.RenderPortable(script, rom, image, folder, options, extra, copy, rendering!, cancel.Token);
                    }
                    using var audio = watching ? MiniaudioAudioOutput.TryCreate(48000, 2, 1024, 6) : null;
                    player.Run(script, rom, image, cancel.Token, audio, upgradePath);
                    if (upgradePath != null) return "Saved " + Path.GetFileName(upgradePath);
                    return (script.Portable == null ? "Replay verified" : "Portable checks passed") +
                        " · " + script.Chapters.Length + " stages";
                });
                status.Text = result;
            }
            catch (OperationCanceledException) { status.Text = "Stopped"; }
            catch (Exception error) { status.Text = error.Message; }
            finally
            {
                timer.Stop();
                rendering = null;
                pending = null;
                active = null;
                pause.IsVisible = manual.IsVisible = speed.IsVisible = chapter.IsVisible = stop.IsVisible = false;
                verify.IsVisible = play.IsVisible = export.IsVisible = true;
                upgrade.IsVisible = script.Version == 1;
                if (closing) dialog.Close();
            }
        }
        stop.Click += (_, _) => active?.Cancel();
        play.Click += async (_, _) => await Run();
        verify.Click += async (_, _) => await Run(true);
        upgrade.Click += async (_, _) =>
        {
            var folders = await dialog.StorageProvider.OpenFolderPickerAsync(new() { Title = "Save verified v2 copy" });
            if (folders.Count == 1 && folders[0].TryGetLocalPath() is { } folder)
                await Run(check: true, upgradePath: Path.Combine(folder, $"{FeedbackView.Name(edition)}-{Guid.NewGuid():N}.copperplay"));
        };
        movie.Click += async (_, _) =>
        {
            var folders = await dialog.StorageProvider.OpenFolderPickerAsync(new() { Title = "Save longplay video" });
            if (folders.Count == 1 && folders[0].TryGetLocalPath() is { } folder) await Run(folder: folder);
        };
        pause.Click += (_, _) =>
        {
            player.Paused = !player.Paused;
            pause.Content = player.Paused ? "Resume" : "Pause";
        };
        chapter.SelectionChanged += (_, _) =>
        {
            if (chapter.SelectedIndex < 0) return;
            manual.IsEnabled = false;
            player.Seek(script.Chapters[chapter.SelectedIndex]);
            chapter.SelectedIndex = -1;
            player.Paused = false;
            pause.Content = "Pause";
            status.Text = "Seeking by replaying inputs…";
        };
        speed.SelectionChanged += (_, _) => player.Speed = speed.SelectedIndex switch
            { 0 => -1, 2 => 2, 3 => 4, 4 => 0, _ => 1 };
        manual.Click += (_, _) =>
        {
            player.Buttons = 0;
            player.TakeControl = !player.TakeControl;
            player.Paused = false;
            pause.Content = "Pause";
            pause.IsEnabled = chapter.IsEnabled = !player.TakeControl;
            manual.Content = player.TakeControl ? "Return to replay" : "Take control";
        };
        void Stick(KeyEventArgs e, bool down)
        {
            if (!player.TakeControl) return;
            int bit = e.Key switch { Key.Up => 1, Key.Down => 2, Key.Left => 4, Key.Right => 8, Key.Space => 16, _ => 0 };
            if (bit == 0) return;
            int opposite = bit switch { 1 => 2, 2 => 1, 4 => 8, 8 => 4, _ => 0 };
            player.Buttons = down ? (player.Buttons & ~opposite) | bit : player.Buttons & ~bit;
            e.Handled = true;
        }
        dialog.AddHandler(InputElement.KeyDownEvent, (_, e) => Stick(e, true), Avalonia.Interactivity.RoutingStrategies.Tunnel);
        dialog.AddHandler(InputElement.KeyUpEvent, (_, e) => Stick(e, false), Avalonia.Interactivity.RoutingStrategies.Tunnel);
        dialog.Deactivated += (_, _) => player.Buttons = 0;
        dialog.Closing += (_, e) =>
        {
            if (active == null) return;
            e.Cancel = closing = true;
            active.Cancel();
        };
        dialog.Opened += async (_, _) => await Run();
        await dialog.ShowDialog(owner);
    }
}
