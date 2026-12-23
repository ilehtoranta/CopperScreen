using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Threading;

namespace CopperScreen;

internal sealed partial class MainWindow
{
    private Task OpenLemmingsLongplayAsync(Window owner)
    {
        var dialog = new Window
        {
            Title = "AI longplay: Lemmings", Width = 700, Height = 820, MinWidth = 390, MinHeight = 440,
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        var body = new StackPanel { Margin = new Thickness(18), Spacing = 10 };
        var setup = CreateSettingsGroupForm();
        body.Children.Add(SettingsNote("Start a separate read-only Lemmings run or copy the current playfield. Your active game and disks stay untouched."));
        body.Children.Add(SettingsNote("CopperScreen checkpoints each decision locally. Keep a copied game's .origin file with its checkpoint. Outputs are saved only after replay verification."));
        var limits = _recentSession.AiLongplayLimits;
        var limitNote = SettingsNote("");
        AutomationProperties.SetName(limitNote, "Longplay run limits");
        body.Children.Add(limitNote);
        body.Children.Add(setup);
        var status = SettingsNote("Select the two original floppy images and an output folder.");
        AutomationProperties.SetName(status, "Longplay status");

        var preview = new Image { IsVisible = false, MaxHeight = 280, Stretch = Stretch.Uniform };
        AutomationProperties.SetName(preview, "Isolated game preview");
        var run = new Button { Content = "Start AI longplay", IsEnabled = false };
        var cancel = new Button { Content = "Close" };
        var takeOver = new Button { Content = "Take over", IsVisible = false };
        var consent = new CheckBox { Content = "Allow AI planning" };
        var launchPrompt = new TextBox
        {
            MaxLength = 300, AcceptsReturn = true, MinHeight = 58, TextWrapping = TextWrapping.Wrap,
            PlaceholderText = "Lemmings Fun 1–3, video from Fun 2 and guide from Fun 3"
        };
        AutomationProperties.SetName(launchPrompt, "Longplay launch prompt");
        var launchSummary = SettingsNote("");
        AutomationProperties.SetName(launchSummary, "Longplay plan preview");
        setup.Children.Add(launchPrompt);
        setup.Children.Add(SettingsNote("Try: Continue Lemmings Fun 2–3, video from Fun 2 and guide from Fun 3. Use your actual current Fun level. The launch prompt is interpreted locally."));
        setup.Children.Add(launchSummary);
        var noteBoxes = Enumerable.Range(1, 3).Select(n => NoteBox($"Fun {n} gameplay note")).ToArray();
        var noteForm = CreateSettingsGroupForm();
        noteForm.Children.Add(SettingsNote("Optional tips for the AI, saved in the local checkpoint, not in the video or input replay. Leave a field blank for no guidance."));
        for (int i = 0; i < noteBoxes.Length; i++)
            noteForm.Children.Add(CreateSettingsRow($"Fun {i + 1}", noteBoxes[i]));
        setup.Children.Add(new Expander { Header = "Level notes", Content = noteForm });

        static TextBox NoteBox(string name)
        {
            var box = new TextBox
            {
                MaxLength = LongplayGuidance.MaxLength, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 50
            };
            AutomationProperties.SetName(box, name);
            return box;
        }

        void SetNotes(LongplayGuidance? notes)
        {
            for (int i = 0; i < noteBoxes.Length; i++) noteBoxes[i].Text = notes?.ForLevel(i + 1) ?? "";
        }
        LongplayGuidance ReadNotes() => new(noteBoxes[0].Text?.Trim() ?? "",
            noteBoxes[1].Text?.Trim() ?? "", noteBoxes[2].Text?.Trim() ?? "");
        bool hasBundled = typeof(LongplayMedia).Assembly.GetManifestResourceInfo(LongplayMedia.RomResource) != null;
        string? disk1 = null, disk2 = null, folder = null, rom = null, checkpoint = null;
        LongplaySave? resume = null;
        CancellationTokenSource? active = null;
        bool closed = false;
        LongplayPlan selectedPlan = LongplayPlan.Default;
        int takeoverRequested = 0;
        TaskCompletionSource<LongplayChoice>? pendingMove = null;

        var manual = new StackPanel { IsVisible = false, Spacing = 6 };
        var kind = new ComboBox
        {
            ItemsSource = new[] { "Click", "Wait", "Climber", "Floater", "Bomber", "Blocker", "Builder", "Basher", "Miner", "Digger" },
            SelectedIndex = 0, MinWidth = 110
        };
        AutomationProperties.SetName(kind, "Manual action");
        var remaining = new NumericUpDown { Minimum = 0, Maximum = 4800, Increment = 25, Value = 50, MinWidth = 100 };
        var delay = new NumericUpDown { Minimum = 0, Maximum = 2400, Increment = 5, Value = 0, MinWidth = 100 };
        AutomationProperties.SetName(remaining, "Fields to advance");
        AutomationProperties.SetName(delay, "Fields before clicking");
        var position = SettingsNote("Click the preview to pick a target.");
        var apply = new Button { Content = "Apply move" };
        var restart = new Button { Content = "Restart level" };
        var aiContinue = new Button { Content = "Continue with AI" };
        var finish = new Button { Content = "End attempt (nuke)" };
        var pausedNote = NoteBox("Current level gameplay note");
        var saveNote = new Button { Content = "Save level note" };
        (int X, int Y)? point = null;
        LongplayIntervention? decision = null;

        void Update()
        {
            bool validPlan = LongplayPlan.TryParse(launchPrompt.Text, out var suggested, out var planError);
            selectedPlan = resume?.Plan ?? (resume == null ? suggested : LongplayPlan.Default);
            launchPrompt.IsEnabled = resume == null;
            if (resume != null) validPlan = true;
            if (validPlan && selectedPlan.Current && resume == null && _runtime == null)
            {
                validPlan = false;
                planError = "Start Lemmings first to copy a current game.";
            }
            launchSummary.Text = validPlan ? selectedPlan.Describe() : planError;
            run.IsEnabled = active == null && validPlan && disk1 != null && disk2 != null && folder != null && (hasBundled || rom != null);
            run.Content = resume == null ? "Start AI longplay" : "Resume longplay";
            var cap = resume?.Limits ?? limits;
            limitNote.Text = $"GPT-6.3 Astra: up to {cap.MaxRequests} planning requests and an estimated {cap.BudgetUsd:F2} USD at standard rates." +
                (resume == null ? " Change new-run limits in Settings > AI." :
                    $" This checkpoint has used {resume.Requests} requests and allocated {resume.EstimatedUsd:F6} USD.") +
                " Firmware, disks, filenames and saved states are never uploaded.";
        }

        launchPrompt.PropertyChanged += (_, e) =>
        {
            if (e.Property == TextBox.TextProperty) Update();
        };

        Button FileChoice(string label, string pattern, Action<string> assign)
        {
            var button = new Button { Content = "Choose." };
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
                catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or NotSupportedException)
                { status.Text = label == "Resume a saved longplay" ? ex.Message : "Could not open that picker. Choose a file on a local drive."; }
            };
            return button;
        }

        var chooseFolder = new Button { Content = "Choose." };
        var chooseCheckpoint = FileChoice("Resume a saved longplay", "*.longplay.json", path =>
        {
            var saved = LongplaySave.Read(path);
            checkpoint = path;
            resume = saved;
            SetNotes(saved.Guidance);
            if (folder == null)
            {
                folder = Path.GetDirectoryName(path);
                chooseFolder.Content = Path.GetFileName(folder);
            }
            status.Text = $"Fun {saved.Level}, field {saved.Field}. Select the same local game disks and firmware to resume.";
        });
        var newRun = new Button { Content = "Start a new recording instead" };
        newRun.Click += (_, _) =>
        {
            checkpoint = null;
            resume = null;
            SetNotes(null);
            chooseCheckpoint.Content = "Choose.";
            status.Text = "Select the two original floppy images and an output folder.";
            Update();
        };
        setup.Children.Add(newRun);
        FileChoice("Lemmings disk 1", "*.adf", path => disk1 = path);
        FileChoice("Lemmings disk 2", "*.adf", path => disk2 = path);
        setup.Children.Add(SettingsNote(hasBundled
            ? "Use the bundled Full ROM for new recordings. For older checkpoints, select the original Full ROM."
            : "Select the matching CopperStart Full firmware you already own."));
        var selectRom = FileChoice("CopperStart Full ROM", "*.rom", path => rom = path);
        if (hasBundled)
        {
            var useBundle = new Button { Content = "Use bundled Full ROM" };
            useBundle.Click += (_, _) =>
            {
                rom = null;
                selectRom.Content = "Choose.";
                Update();
            };
            setup.Children.Add(useBundle);
        }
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
        setup.Children.Add(SettingsNote("AI planning sends the cropped game image, action summary and only the active level's note to OpenAI. Don't include personal information or API keys in level notes. Leave planning off to play by hand."));
        body.Children.Add(status);
        var row = new WrapPanel();
        row.Children.Add(run);
        row.Children.Add(takeOver);
        row.Children.Add(cancel);
        body.Children.Add(row);
        body.Children.Add(preview);
        manual.Children.Add(position);
        manual.Children.Add(CreateSettingsRow("Move", kind));
        manual.Children.Add(CreateSettingsRow("Wait after the move (fields)", remaining));
        manual.Children.Add(CreateSettingsRow("Wait before clicking (fields)", delay));
        var controls = new WrapPanel();
        foreach (var b in new[] { apply, restart, finish, aiContinue }) controls.Children.Add(b);
        manual.Children.Add(controls);
        manual.Children.Add(CreateSettingsRow("Current level note", pausedNote));
        manual.Children.Add(saveNote);
        body.Children.Add(manual);
        dialog.Content = new ScrollViewer { Content = body };

        void SetPreview(byte[] png)
        {
            using var input = new MemoryStream(png);
            var bitmap = new Bitmap(input);
            var old = preview.Source as Bitmap;
            preview.Source = bitmap;
            preview.IsVisible = true;
            old?.Dispose();
        }

        void RefreshMove()
        {
            bool available = decision is { NeedsRestart: false };
            apply.IsEnabled = available && (kind.SelectedIndex == 1 ? remaining.Value > 0 : point != null &&
                (kind.SelectedIndex == 0 || point.Value.Y < 160));
            delay.IsEnabled = available && kind.SelectedIndex != 1;
            kind.IsEnabled = remaining.IsEnabled = finish.IsEnabled = available;
        }

        void Submit(LongplayChoice choice)
        {
            if (choice.Action != null && pendingMove != null)
            {
                if (!TryReadPausedNote(out var note)) return;
                if (note != decision?.Observation.LevelNote) choice = choice with { LevelNote = note };
            }
            if (choice.UseAi) Interlocked.Exchange(ref takeoverRequested, 0);
            if (pendingMove?.TrySetResult(choice) != true) return;
            pendingMove = null;
            decision = null;
            manual.IsVisible = false;
            takeOver.IsEnabled = true;
        }

        preview.PointerPressed += (_, e) =>
        {
            if (decision is not { NeedsRestart: false }) return;
            var p = e.GetPosition(preview);
            point = LongplayPreviewPoint(p.X, p.Y, preview.Bounds.Width, preview.Bounds.Height);
            position.Text = point is { } at ? $"Target: ({at.X}, {at.Y})." : "Click inside the game preview.";
            RefreshMove();
        };
        kind.SelectionChanged += (_, _) => RefreshMove();
        remaining.ValueChanged += (_, _) => RefreshMove();
        apply.Click += (_, _) =>
        {
            if (!apply.IsEnabled) return;
            int fields = (int)(remaining.Value ?? 0);
            if (kind.SelectedIndex == 1) Submit(new(new("wait", "", 0, 0, 0, fields)));
            else if (point is { } at && kind.SelectedItem is string name)
                Submit(new(new(kind.SelectedIndex == 0 ? "click" : "skill",
                    kind.SelectedIndex == 0 ? "" : name.ToLowerInvariant(), at.X, at.Y, (int)(delay.Value ?? 0), fields)));
        };
        restart.Click += (_, _) => Submit(new(new("restart", "", 0, 0, 0, 0)));
        finish.Click += (_, _) => Submit(new(new("finish", "", 0, 0, 0, 0)));
        bool TryReadPausedNote(out string note)
        {
            note = pausedNote.Text?.Trim() ?? "";
            if (LongplayGuidance.ValidNote(note)) return true;
            status.Text = "Use up to 240 characters of ordinary text for a level note.";
            return false;
        }
        saveNote.Click += (_, _) =>
        {
            if (pendingMove != null && TryReadPausedNote(out var note)) Submit(new(LevelNote: note));
        };
        aiContinue.Click += (_, _) =>
        {
            if (aiContinue.IsEnabled && TryReadPausedNote(out var note))
                Submit(new(UseAi: true, LevelNote: note == decision?.Observation.LevelNote ? null : note));
        };
        takeOver.Click += (_, _) =>
        {
            Interlocked.Exchange(ref takeoverRequested, 1);
            takeOver.IsEnabled = false;
            status.Text = "Taking over at the next safe pause.";
        };

        async Task<LongplayChoice> Intervene(LongplayIntervention prompt, CancellationToken token)
        {
            var answer = new TaskCompletionSource<LongplayChoice>(TaskCreationOptions.RunContinuationsAsynchronously);
            using var registration = token.Register(() => answer.TrySetCanceled(token));
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                if (closed || token.IsCancellationRequested) return;
                decision = prompt;
                pendingMove = answer;
                pausedNote.Text = prompt.Observation.LevelNote;
                point = null;
                restart.Content = prompt.RestartFromCopy ? "Restart from copied frame" : "Restart level";
                position.Text = prompt.NeedsRestart ? (prompt.RestartFromCopy
                    ? "Restart returns to the copied position, not the beginning of the level."
                    : "Restart returns to the beginning of this level, not the whole recording.") :
                    "Click the preview to pick a target, or choose Wait to advance without clicking.";
                SetPreview(prompt.Observation.Png);
                status.Text = $"Fun {prompt.Observation.Level}, field {prompt.Observation.Field}. {prompt.Reason}";
                manual.IsVisible = true;
                aiContinue.IsEnabled = prompt.CanUseAi;
                takeOver.IsEnabled = false;
                RefreshMove();
            });
            return await answer.Task.ConfigureAwait(false);
        }

        void Stop()
        {
            active?.Cancel();
            status.Text = "Stopping at the last saved decision.";
        }

        dialog.Closing += (_, e) =>
        {
            if (active == null) return;
            e.Cancel = true;
            Stop();
        };
        dialog.Closed += (_, _) =>
        {
            closed = true;
            if (preview.Source is Bitmap image) image.Dispose();
            preview.Source = null;
        };
        cancel.Click += (_, _) => { if (active == null) dialog.Close(); else Stop(); };

        run.Click += async (_, _) =>
        {
            if (!run.IsEnabled || active != null || disk1 is not { } a || disk2 is not { } b || folder is not { } target) return;
            var notes = ReadNotes();
            var plan = selectedPlan;
            if (!notes.Valid)
            {
                status.Text = "Use up to 240 characters of ordinary text for each level note.";
                return;
            }
            string? key = null;
            if (consent.IsChecked == true && (key = ReadAiKey(out string message)) == null)
            {
                status.Text = message + " Uncheck AI planning to continue by hand.";
                return;
            }
            using var cts = new CancellationTokenSource();
            active = cts;
            var token = cts.Token;
            var selectedRom = rom;
            var savePath = checkpoint ?? Path.Combine(target, "Lemmings-" + Guid.NewGuid().ToString("N")[..12] + ".longplay.json");
            var budget = new LongplayBudget(limits);
            bool succeeded = false, opened = false;
            setup.IsEnabled = run.IsEnabled = false;
            setup.IsVisible = false;
            takeOver.IsVisible = takeOver.IsEnabled = true;
            Interlocked.Exchange(ref takeoverRequested, 0);
            cancel.Content = "Save and stop";
            status.Text = "Validating the local disks and firmware.";
            var progress = new Progress<LongplayProgress>(p =>
            {
                if (closed || active != cts || token.IsCancellationRequested) return;
                status.Text = p.Message;
                if (p.Png != null) SetPreview(p.Png);
                if (p.Exporting) takeOver.IsVisible = false;
            });
            try
            {
                LongplayOrigin? origin = null;
                if (plan.Current && resume == null)
                {
                    if (_runtime is not { } runtime) throw new InvalidDataException("There is no active game to copy.");
                    var capture = await runtime.CaptureLongplayOriginAsync();
                    token.ThrowIfCancellationRequested();
                    var cursor = await PickLongplayCursorAsync(dialog, capture.Preview);
                    token.ThrowIfCancellationRequested();
                    if (cursor == null) { status.Text = "No game copy was started."; return; }
                    origin = new(capture.State, cursor.Value.X, cursor.Value.Y);
                }
                var result = await Task.Run(() =>
                {
                    var media = LongplayMedia.Load(a, b, selectedRom);
                    if (!Directory.Exists(target)) throw new DirectoryNotFoundException("The selected output folder is unavailable.");
                    using var lease = LongplaySave.Lock(savePath);
                    var saved = checkpoint != null ? LongplaySave.Read(savePath) : null;
                    if (saved != null && (saved.Limits != resume?.Limits || saved.Guidance != resume?.Guidance ||
                        saved.Plan != resume?.Plan || saved.OriginDigest != resume?.OriginDigest ||
                        saved.RomDigest != resume?.RomDigest))
                        throw new InvalidDataException("This checkpoint changed after selection. Open it again to review its usage limits and level notes.");
                    opened = true;
                    if (saved != null) budget = new(saved);
                    var ai = key == null ? null : new CopperScreenAiStartup(AiHttp.Value);
                    return new CopperScreenLemmingsLongplay(media).Run(target, savePath, saved, budget,
                        ai == null ? null : (o, t) => ai.PlanLongplayAsync(key!, o, budget, t),
                        p => ((IProgress<LongplayProgress>)progress).Report(p),
                        () => Volatile.Read(ref takeoverRequested) != 0, Intervene, token, notes, plan, origin);
                }, token);
                succeeded = true;
                string outputs = string.Join(", ", new[] { result.Video, result.Guide, result.Replay }
                    .Where(p => !string.IsNullOrEmpty(p)).Select(p => Path.GetFileName(p)));
                status.Text = $"Verified {result.Checks} replay checkpoints. Saved {outputs}. " +
                    $"{result.Fields} fields, {result.Calls} model requests. {budget.Summary}";
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            { status.Text = "Longplay stopped. No unfinished video was kept."; }
            catch (Exception ex) when (ex is IOException or InvalidDataException or InvalidOperationException or UnauthorizedAccessException or CopperScreenAiException)
            { status.Text = ex.Message; }
            finally
            {
                if (!succeeded)
                {
                    if (opened && File.Exists(savePath))
                    {
                        try
                        {
                            resume = LongplaySave.Read(savePath);
                            SetNotes(resume.Guidance);
                            checkpoint = savePath;
                            chooseCheckpoint.Content = Path.GetFileName(savePath);
                            status.Text += $" Resume from {resume.Field} using {Path.GetFileName(savePath)}.";
                        }
                        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
                        { status.Text += " The checkpoint could not be reopened."; }
                    }
                    if (budget.Requests > 0)
                        status.Text += $" Requests made: {budget.Requests}. {budget.Summary}";
                }
                pendingMove = null;
                decision = null;
                manual.IsVisible = false;
                active = null;
                consent.IsChecked = false;
                setup.IsEnabled = setup.IsVisible = true;
                takeOver.IsVisible = false;
                cancel.Content = "Close";
                Update();
            }
        };
        Update();
        return dialog.ShowDialog(owner);
    }

    private static async Task<(int X, int Y)?> PickLongplayCursorAsync(Window owner, byte[] png)
    {
        using var buffer = new MemoryStream(png);
        using var bitmap = new Bitmap(buffer);
        var dialog = new Window
        {
            Title = "Locate the Lemmings cursor", Width = 640, Height = 510,
            MinWidth = 390, MinHeight = 390, WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        var instructions = SettingsNote("On the copied frame, click the center of the game's cursor. This calibrates the copied mouse; it does not click or move the running game.");
        var preview = new Image { Source = bitmap, MaxHeight = 365, Stretch = Stretch.Uniform };
        var accept = new Button { Content = "Use this position", IsEnabled = false };
        var cancel = new Button { Content = "Cancel" };
        var controls = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 8, Children = { accept, cancel } };
        dialog.Content = new ScrollViewer
        {
            Content = new StackPanel { Margin = new Thickness(14), Spacing = 8, Children = { instructions, preview, controls } }
        };
        (int X, int Y)? point = null, confirmed = null;
        preview.PointerPressed += (_, e) =>
        {
            var p = e.GetPosition(preview);
            point = LongplayPreviewPoint(p.X, p.Y, preview.Bounds.Width, preview.Bounds.Height);
            accept.IsEnabled = point != null;
            if (point is { } location) instructions.Text = $"Cursor position: ({location.X}, {location.Y}).";
        };
        accept.Click += (_, _) => { confirmed = point; dialog.Close(); };
        cancel.Click += (_, _) => dialog.Close();
        await dialog.ShowDialog(owner);
        preview.Source = null;
        return confirmed;
    }

    internal static (int X, int Y)? LongplayPreviewPoint(double x, double y, double width, double height)
    {
        double scale = Math.Min(width / 320, height / 200);
        if (scale <= 0) return null;
        x = (x - (width - 320 * scale) / 2) / scale;
        y = (y - (height - 200 * scale) / 2) / scale;
        return x is >= 0 and < 320 && y is >= 0 and < 200 ? ((int)x, (int)y) : null;
    }
}
