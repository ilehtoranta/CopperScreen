using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;

namespace CopperScreen;

internal sealed partial class MainWindow
{
    private Task OpenLemmingsLongplayAsync(Window owner)
    {
        var dialog = new Window
        {
            Title = "AI longplay: Lemmings", Width = 700, Height = 730, MinWidth = 390, MinHeight = 440,
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        var body = new StackPanel { Margin = new Thickness(18), Spacing = 10 };
        var setup = CreateSettingsGroupForm();
        body.Children.Add(SettingsNote("Create a continuous Lemmings Fun 1–3 recording. CopperScreen starts a separate read-only PAL Amiga and leaves your current game alone."));
        body.Children.Add(SettingsNote("Only cropped game images, level and action summaries go to OpenAI. No firmware, disks, saved states, filenames or desktop images are uploaded."));
        var limits = _recentSession.AiLongplayLimits;
        var limitNote = SettingsNote($"Uses GPT-6.3 Astra and your API key. This run allows up to {limits.MaxRequests} planning requests and an estimated {limits.BudgetUsd:F2} USD at standard rates. Change the limits in Settings > AI. If planning or replay verification fails, no video is exported.");
        AutomationProperties.SetName(limitNote, "Longplay run limits");
        body.Children.Add(limitNote);
        body.Children.Add(setup);
        var status = SettingsNote("Select the two original floppy images and an output folder.");
        AutomationProperties.SetName(status, "Longplay status");
        var preview = new Image { IsVisible = false, MaxHeight = 250, Stretch = Stretch.Uniform };
        AutomationProperties.SetName(preview, "Isolated game preview");
        var run = new Button { Content = "Start AI longplay", IsEnabled = false };
        var cancel = new Button { Content = "Close" };
        var consent = new CheckBox { Content = "I approve sending game previews and using my API project for this run." };
        bool hasBundled = typeof(LongplayMedia).Assembly.GetManifestResourceInfo(LongplayMedia.RomResource) != null;
        string? disk1 = null, disk2 = null, folder = null, rom = null;
        CancellationTokenSource? active = null;
        bool closed = false;

        void Update()
        {
            run.IsEnabled = active == null && consent.IsChecked == true && disk1 != null && disk2 != null &&
                folder != null && (hasBundled || rom != null);
        }

        void FileChoice(string label, string pattern, Action<string> assign)
        {
            var button = new Button { Content = "Choose…" };
            AutomationProperties.SetName(button, label);
            setup.Children.Add(CreateSettingsRow(label, button));
            button.Click += async (_, _) =>
            {
                try
                {
                    var picked = await dialog.StorageProvider.OpenFilePickerAsync(new()
                    {
                        Title = label, AllowMultiple = false, FileTypeFilter = [new FilePickerFileType(label) { Patterns = [pattern] }]
                    });
                    if (picked.FirstOrDefault()?.TryGetLocalPath() is not { } path) return;
                    assign(path);
                    button.Content = Path.GetFileName(path);
                    Update();
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
                { status.Text = "Could not open that picker. Choose a file on a local drive."; }
            };
        }

        FileChoice("Lemmings disk 1", "*.adf", path => disk1 = path);
        FileChoice("Lemmings disk 2", "*.adf", path => disk2 = path);
        if (!hasBundled)
        {
            setup.Children.Add(SettingsNote("This edition does not include the matching CopperStart Full firmware. Select the compatible ROM you already own."));
            FileChoice("CopperStart Full ROM", "*.rom", path => rom = path);
        }
        var chooseFolder = new Button { Content = "Choose…" };
        AutomationProperties.SetName(chooseFolder, "Longplay output folder");
        setup.Children.Add(CreateSettingsRow("Output folder", chooseFolder));
        chooseFolder.Click += async (_, _) =>
        {
            try
            {
                var folders = await dialog.StorageProvider.OpenFolderPickerAsync(new() { Title = "Longplay output folder" });
                if (folders.FirstOrDefault()?.TryGetLocalPath() is not { } path) return;
                folder = path;
                chooseFolder.Content = Path.GetFileName(path);
                Update();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
            { status.Text = "Could not open that picker. Select a local folder."; }
        };
        setup.Children.Add(consent);
        consent.IsCheckedChanged += (_, _) => Update();
        body.Children.Add(preview);
        body.Children.Add(status);
        var row = new WrapPanel();
        row.Children.Add(run);
        row.Children.Add(cancel);
        body.Children.Add(row);
        dialog.Content = new ScrollViewer { Content = body };
        dialog.Closing += (_, e) =>
        {
            if (active == null) return;
            e.Cancel = true;
            active.Cancel();
            status.Text = "Stopping the isolated run…";
        };
        dialog.Closed += (_, _) =>
        {
            closed = true;
            if (preview.Source is Bitmap image) image.Dispose();
            preview.Source = null;
        };
        cancel.Click += (_, _) =>
        {
            if (active == null) dialog.Close();
            else { active.Cancel(); status.Text = "Stopping the isolated run…"; }
        };

        run.Click += async (_, _) =>
        {
            if (!run.IsEnabled || active != null || disk1 is not { } a || disk2 is not { } b || folder is not { } target) return;
            if (ReadAiKey(out string message) is not { } key) { status.Text = message; return; }
            using var cts = new CancellationTokenSource();
            active = cts;
            var token = cts.Token;
            var budget = new LongplayBudget(limits);
            bool succeeded = false;
            setup.IsEnabled = false;
            run.IsEnabled = false;
            cancel.Content = "Cancel run";
            status.Text = "Validating the local disks and firmware…";
            var selectedRom = rom;
            var progress = new Progress<LongplayProgress>(p =>
            {
                if (closed || active != cts || token.IsCancellationRequested) return;
                status.Text = p.Message;
                if (p.Png == null) return;
                using var input = new MemoryStream(p.Png);
                var bitmap = new Bitmap(input);
                var old = preview.Source as Bitmap;
                preview.Source = bitmap;
                preview.IsVisible = true;
                old?.Dispose();
            });
            try
            {
                var result = await Task.Run(() =>
                {
                    var media = LongplayMedia.Load(a, b, selectedRom);
                    if (!Directory.Exists(target)) throw new DirectoryNotFoundException("The selected output folder is unavailable.");
                    var ai = new CopperScreenAiStartup(AiHttp.Value);
                    return new CopperScreenLemmingsLongplay(media).Run(target,
                        (o, t) => ai.PlanLongplayAsync(key, o, budget, t),
                        p => ((IProgress<LongplayProgress>)progress).Report(p), token, limits);
                }, token);
                succeeded = true;
                status.Text = $"Verified {result.Checks} cold replay checkpoints. Saved {Path.GetFileName(result.Video)} and {Path.GetFileName(result.Replay)}. " +
                    $"{result.Fields} fields, {result.Calls} model requests, estimated {budget.EstimatedUsd:F2} USD.";
            }
            catch (OperationCanceledException)
            {
                status.Text = token.IsCancellationRequested ? "Longplay cancelled. No unfinished video was kept." :
                    "OpenAI did not respond in time. No unfinished video was kept.";
            }
            catch (HttpRequestException)
            { status.Text = "Could not reach OpenAI. The run stopped without exporting an unfinished video."; }
            catch (Exception ex) when (ex is IOException or InvalidDataException or InvalidOperationException or UnauthorizedAccessException or CopperScreenAiException)
            { status.Text = ex.Message; }
            finally
            {
                if (!succeeded && budget.Requests > 0)
                    status.Text += $" Requests made: {budget.Requests}. Estimated cost including any outstanding request: {budget.EstimatedUsd:F2} USD.";
                active = null;
                consent.IsChecked = false;
                setup.IsEnabled = true;
                cancel.Content = "Close";
                Update();
            }
        };
        return dialog.ShowDialog(owner);
    }
}
