using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform.Storage;

namespace CopperScreen;

internal sealed partial class MainWindow
{
    private Button CreateLongplayMenu()
    {
        var menu = CreateToolbarButton("Longplay", () => { }, "Record, resume or watch a playthrough");
        DecorateShellButton(menu, "Longplay", "longplay");
        StyleShellCommand(menu);
        Button Command(string name, Func<Task> action) => CreatePanelButton(name, async () =>
        {
            menu.Flyout?.Hide();
            ReleaseInteractiveInput();
            RefreshCopperPlay();
            try { await action(); }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException
                or ArgumentException or NotSupportedException or InvalidOperationException or System.Text.Json.JsonException)
            {
                ShowDiskFeedback(ex.Message, false);
            }
        });

        var samples = new StackPanel { Spacing = 6 };
        samples.Children.Add(SettingsNote("Use your own Kickstart 1.3 ROM and matching game disk. No API key needed."));
        samples.Children.Add(Command("Rainbow Islands · 28 rounds", () => OpenRecordingAsync(this, "Rainbow-Islands.copperplay", default)));
        samples.Children.Add(Command("Lotus 2 · 8 courses", () => OpenRecordingAsync(this, "Lotus-2.copperplay", default)));
        var commands = new StackPanel { Width = 290, Spacing = 6 };
        commands.Children.Add(Command("New longplay", () => OpenGameLongplayAsync(this)));
        commands.Children.Add(Command("Open playthrough…", () => OpenRecordingAsync(this, null, default)));
        commands.Children.Add(SettingsHelp("Sample playthroughs", samples));
        commands.Children.Add(Command("Resume longplay…", () => OpenGameLongplayAsync(this, resume: true)));
        commands.Children.Add(Command("Lemmings longplay", () => OpenLemmingsLongplayAsync(this)));
        commands.Children.Add(Command("Video export settings", ShowLongplayVideoDefaultsAsync));
        menu.Flyout = new Flyout { Content = new ScrollViewer { MaxHeight = 480, Content = commands } };
        return menu;
    }

    private async Task OpenRecordingAsync(Window owner, string? sample, CancellationToken token)
    {
        string path;
        if (sample == null)
        {
            var files = await owner.StorageProvider.OpenFilePickerAsync(new()
            {
                Title = "Portable playthrough", AllowMultiple = false,
                FileTypeFilter = [new("Portable playthrough") { Patterns = ["*.copperplay"] }]
            });
            if (files.Count != 1 || files[0].TryGetLocalPath() is not { } selected) return;
            path = selected;
        }
        else path = Path.Combine(AppContext.BaseDirectory, "Samples", sample);
        var script = await Task.Run(() => PortablePlaythrough.Read(path), token);
        if (!token.IsCancellationRequested) await ShowPlaythrough(owner, script);
    }

    private Task ShowLongplayVideoDefaultsAsync()
    {
        var dialog = new Window
        {
            Title = "Video export settings", Width = 580, Height = 680,
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        var settings = VideoExportSettings(_recentSession.VideoOptions, out var read, defaults: true);
        settings.IsExpanded = true;
        var error = SettingsNote("");
        var save = CreatePanelButton("Save settings", () =>
        {
            if (_recentSession.RememberLongplayVideo(read().Options)) dialog.Close();
            else error.Text = "Could not save video settings.";
        });
        var panel = new StackPanel { Margin = new Thickness(16), Spacing = 8 };
        panel.Children.Add(settings);
        panel.Children.Add(error);
        panel.Children.Add(CommandGroup(save, CreatePanelButton("Cancel", dialog.Close)));
        dialog.Content = new ScrollViewer { Content = panel };
        return dialog.ShowDialog(this);
    }
}
