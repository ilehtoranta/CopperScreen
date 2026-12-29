using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.Platform.Storage;

namespace CopperScreen;

internal sealed partial class MainWindow
{
    // Both supported games use at least 200 lines. Keep the top edge fixed
    // and grow the picture for lower HUD rows without zooming during fades.
    internal static int PlaythroughHeight(ReadOnlySpan<int> pixels, int width, int minimum)
    {
        for (int i = pixels.Length - 1; i >= width * minimum; i--)
            if ((pixels[i] & 0xFFFFFF) != 0) return i / width + 1;
        return minimum;
    }

    private async Task ShowPlaythrough(Window owner, PortablePlaythrough script)
    {
        using var screen = AutonomousDisplay.CreateScreen();
        // Keep the presenter's native pixel grid. Let the player alone scale
        // the complete image uniformly between integer zoom levels.
        screen.DevicePixelExactLayout = true;
        screen.UseLayoutRounding = false;
        var picture = new Viewbox { Child = screen, Stretch = Stretch.Uniform };
        var player = new PlaythroughPlayer();
        string edition = script.Tape.Edition;
        var dialog = new Window
        {
            Title = FeedbackView.Name(edition) + " · Playthrough", Width = 900, Height = 720,
            MinWidth = 480, MinHeight = 440, WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        var status = SettingsNote("Looking for matching media…");
        var pause = new Button { Content = "Pause" };
        var manual = new Button { Content = "Take control", IsEnabled = false };
        var stop = new Button { Content = "Stop" };
        var verify = new Button { Content = "Verify replay" };
        var upgrade = new Button { Content = "Save v2 copy", IsVisible = false };
        var play = new Button { Content = "Play" };
        var movie = new Button { Content = "Export video" };
        var speed = new ComboBox { ItemsSource = new[] { "0.5×", "1×", "2×", "4×", "Unlimited" }, SelectedIndex = 1 };
        var chapter = new ComboBox
        {
            PlaceholderText = "Jump to chapter",
            ItemsSource = Enumerable.Range(1, script.Chapters.Length).Select(i => FeedbackView.Chapter(edition, i)).ToArray()
        };
        var panel = new StackPanel { Spacing = 10, Margin = new Thickness(18) };
        var extended = new CheckBox { Content = "Include loading, menus and extended ending" };
        var mp4 = new CheckBox { Content = "Also save MP4 (FFmpeg)" };
        var video = VideoExportSettings(_recentSession.VideoOptions, out var settings);
        string? selectedRom = null, selectedDisk = null;
        using var search = new CancellationTokenSource();
        var romNote = SettingsNote("Kickstart 1.3 · checking local files…");
        var diskNote = SettingsNote("Game disk · checking local files…");
        var pickRom = new Button { Content = "Choose ROM…" };
        var pickDisk = new Button { Content = "Choose disk…" };
        static DockPanel MediaRow(TextBlock note, Button button)
        {
            DockPanel.SetDock(button, Dock.Right);
            button.Margin = new Thickness(12, 0, 0, 0);
            note.VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center;
            return new DockPanel { Children = { button, note } };
        }
        var intro = new StackPanel
        {
            Spacing = 10, Margin = new Thickness(0, 6, 0, 12),
            Children =
            {
                new TextBlock { Text = FeedbackView.Name(edition), FontSize = 24 },
                SettingsNote(PlaythroughMedia.Summary(script)),
                SettingsNote("Amiga 500 · PAL OCS · 68000 · 512 KiB chip + 512 KiB slow RAM"),
                MediaRow(romNote, pickRom), MediaRow(diskNote, pickDisk)
            }
        };
        var export = new StackPanel { Children = { video, extended, mp4 } };
        panel.Children.Add(intro);
        panel.Children.Add(status);
        var actions = new WrapPanel { Children = { pause, speed, chapter, manual, stop, play, verify, movie, upgrade } };
        foreach (var button in actions.Children) button.Margin = new Thickness(3);
        panel.Children.Add(actions);
        panel.Children.Add(export);
        var controls = new ScrollViewer { Content = panel };
        DockPanel.SetDock(controls, Dock.Top);
        var layout = new DockPanel { Children = { controls, picture } };
        dialog.Content = layout;
        pause.IsVisible = speed.IsVisible = chapter.IsVisible = manual.IsVisible = stop.IsVisible = picture.IsVisible = false;
        SetReady(false);

        void SetReady(bool idle)
        {
            pickRom.IsEnabled = pickDisk.IsEnabled = idle;
            play.IsEnabled = verify.IsEnabled = movie.IsEnabled = upgrade.IsEnabled =
                idle && selectedRom != null && selectedDisk != null;
        }

        void RefreshMedia()
        {
            string Describe(string? path, string hash) => path == null
                ? $"Missing · SHA-256 {hash[..12]}…"
                : "Matched · " + CopperScreenDiskImageArchive.GetDisplayName(path);
            romNote.Text = "Kickstart 1.3 · " + Describe(selectedRom, script.RomSha256);
            diskNote.Text = "DF0 · " + Describe(selectedDisk, edition);
            ToolTip.SetTip(romNote, selectedRom ?? script.RomSha256);
            ToolTip.SetTip(diskNote, selectedDisk ?? edition);
            pickRom.Content = selectedRom == null ? "Choose ROM…" : "Change ROM…";
            pickDisk.Content = selectedDisk == null ? "Choose disk…" : "Change disk…";
            SetReady(true);
            status.Text = play.IsEnabled ? "Ready" : "Choose the missing media to continue.";
            if (play.IsEnabled)
            {
                _recentSession.RememberPlaythrough(new(selectedRom, selectedDisk));
                if (_recentSession.LastError != null) status.Text = "Ready · Could not save media preferences.";
            }
        }

        async Task Locate(bool? chooseRom = null)
        {
            SetReady(false);
            try
            {
                var token = search.Token;
                if (chooseRom is bool firmware)
                {
                    var picked = await dialog.StorageProvider.OpenFilePickerAsync(new()
                    {
                        Title = firmware ? "Kickstart 1.3 ROM" : FeedbackView.Name(edition) + " floppy",
                        FileTypeFilter = [new(firmware ? "ROM" : "Game disk")
                        {
                            Patterns = firmware ? ["*.rom", "*.bin", "*.kick", "*.zip"] : ["*.adf", "*.zip"]
                        }]
                    });
                    if (picked.Count == 0 || picked[0].TryGetLocalPath() is not { } path) return;
                    status.Text = "Checking selection…";
                    string? match = await Task.Run(() => PlaythroughMedia.Find([path],
                        firmware ? script.RomSha256 : edition, firmware, token), token);
                    token.ThrowIfCancellationRequested();
                    if (match == null)
                    {
                        status.Text = firmware ? "No matching Kickstart ROM in that file." : "No matching game disk in that file.";
                        return;
                    }
                    if (firmware) selectedRom = match;
                    else selectedDisk = match;
                }
                else
                {
                    string?[] roms = [.. _recentSession.PlaythroughRoms(), _settingsDraft.KickstartRomPath,
                        _committedSettings.KickstartRomPath, _initialStartupOptions.KickstartRomPath];
                    string?[] disks = [.. _recentSession.PlaythroughDisks(), .. _settingsDraft.DriveDiskPaths,
                        .. _committedSettings.DriveDiskPaths, .. _initialStartupOptions.DriveDiskPaths];
                    selectedRom = await Task.Run(() => PlaythroughMedia.Find(roms, script.RomSha256, true, token), token);
                    selectedDisk = await Task.Run(() => PlaythroughMedia.Find(disks, edition, false, token), token);
                    token.ThrowIfCancellationRequested();
                }
                RefreshMedia();
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) { status.Text = ex.Message; }
            finally { if (!search.IsCancellationRequested) SetReady(true); }
        }
        pickRom.Click += async (_, _) => await Locate(true);
        pickDisk.Click += async (_, _) => await Locate(false);
        dialog.Closed += (_, _) => search.Cancel();

        // Only the worker touches the private machine. The dispatcher
        // samples the newest complete frame without queuing stale pictures.
        int[] pixels = new int[FeedbackView.Width * FeedbackView.Height];
        object gate = new();
        string? pending = null;
        bool playable = false;
        int visibleRows = 200;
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
                var progress = rendering.TakeLatest(ref pixels, out bool hasPicture);
                if (hasPicture) screen.Update(pixels);
                if (progress != null) status.Text = $"{progress.Detail} · {progress.Percent}%";
                return;
            }
            lock (gate)
            {
                if (pending == null) return;
                if (playable)
                {
                    visibleRows = PlaythroughHeight(pixels, FeedbackView.Width, visibleRows);
                    if (screen.EffectiveSourceSize.Height != visibleRows)
                        screen.SetSourceViewport(0, 0, FeedbackView.Width, visibleRows);
                }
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
            if (active != null || selectedRom is not { } rom || selectedDisk is not { } image) return;
            intro.IsVisible = movie.IsVisible = false;
            DockPanel.SetDock(controls, Dock.Bottom);
            controls.MaxHeight = 230;
            screen.SetSourceViewport(0, 0, FeedbackView.Width, FeedbackView.Height);
            visibleRows = 200;
            picture.IsVisible = true;
            layout.VerticalAlignment = VerticalAlignment.Center;
            panel.Margin = new Thickness(8, 6);
            panel.Spacing = 4;
            status.HorizontalAlignment = actions.HorizontalAlignment = HorizontalAlignment.Center;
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
                picture.IsVisible = false;
                layout.VerticalAlignment = VerticalAlignment.Stretch;
                panel.Margin = new Thickness(18);
                panel.Spacing = 10;
                status.HorizontalAlignment = actions.HorizontalAlignment = HorizontalAlignment.Stretch;
                intro.IsVisible = movie.IsVisible = true;
                DockPanel.SetDock(controls, Dock.Top);
                controls.MaxHeight = double.PositiveInfinity;
                play.Content = "Replay";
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
        dialog.Opened += async (_, _) => await Locate();
        await dialog.ShowDialog(owner);
    }
}
