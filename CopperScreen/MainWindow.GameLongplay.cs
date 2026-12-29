using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Threading;

namespace CopperScreen;

internal sealed partial class MainWindow
{
    private Task OpenGameLongplayAsync(Window owner)
    {
        var dialog = new Window
        {
            Title = "Longplay", Width = 720, Height = 820, MinWidth = 390, MinHeight = 440,
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        var body = new StackPanel { Margin = new Thickness(18), Spacing = 9 };
        var setup = CreateSettingsGroupForm();
        var controls = CreateSettingsGroupForm();
        bool configured = CopperPlayConfigured;
        var status = SettingsNote("");
        var statusArea = new ScrollViewer { MaxHeight = 100, Content = status };
        FramebufferPresenter? still = null;
        var preview = new Image { IsVisible = false, MaxHeight = 245, Stretch = Stretch.Uniform };
        var assumedGoal = Box("Gameplay objective", "Objective (optional)", 700);
        var note = Box("Current gameplay note", "Gameplay note", 300);
        var videoCue = Box("Video start cue", "Video start cue", 160);
        var guideCue = Box("Guide start cue", "Guide start cue", 160);
        var pick = Button("Select game media");
        var restore = Button("Open longplay checkpoint");
        var output = Button("Choose output folder");
        var fresh = new CheckBox { Content = "Boot from media", IsChecked = _runtime == null };
        var consent = new CheckBox { Content = "Allow AI planning" };
        var videoNow = new CheckBox { Content = "Record video from start" };
        var guideNow = new CheckBox { Content = "Write guide from start" };
        var start = Button("Create private run");
        var auto = Button("Play with AI");
        var one = Button("One AI move");
        var stop = Button("Pause");
        var save = Button("Save and stop");
        var export = Button("Export checked replay");
        var markVideo = Button("Start video here");
        var markGuide = Button("Start guide here");
        var clearVideo = Button("No video");
        var clearGuide = Button("No guide");
        var close = Button("Close");
        var mode = new ComboBox { ItemsSource = new[] { "Manual", "AI assisted", "Direct", "Navigation"
#if COPPERPLAY_FEEDBACK
            , "Autonomous"
#endif
        }, SelectedIndex = 0 };
        var shareContext = new CheckBox { Content = "Share extra context" };
        var verifiedTrials = new CheckBox { Content = "Verify progress" };
        var episodes = new CheckBox { Content = "Explore whole level" };
        string? episodeFile = null;
        string? learningFile = null;
        var semantic = new CheckBox { Content = "Recall verified routes" };
#if COPPERPLAY_PROGRESS_GRAPH
        semantic.IsChecked = true;
#endif
        var practice = new CheckBox { Content = "Practice" };
        var cap = _recentSession.AiLongplayLimits;
        var autonomous = new AutonomousPanel(cap.BudgetUsd);
        string feedbackLedger = Path.Combine(_recentSession.DataDirectory, "LongplayLedgers");
        AutonomousActivity? activity = null;
        bool fullExport = false;
        var renew = Button($"Authorize another estimated USD {cap.BudgetUsd:F2}");
        ToolTip.SetTip(renew, "Renew the run budget. Continuing still requires consent.");
        var trialNotes = SettingsNote("");
        var clearProbes = Button("Clear failed trials");
        var milestoneMode = new CheckBox { Content = "Track milestones", IsChecked = true };
        var attemptNotes = Box("Previous attempt notes", "Previous attempts", LongplayContext.MaxAttempts);
        var verification = Box("Verification criterion", "Verification criterion", LongplayContext.MaxVerify);
        var labelView = Box("Guest view label", "View name", LongplayContext.MaxLabel);
        var remember = Button("Remember current view");
        var clearViews = Button("Clear saved views");
        var confirmVerification = Button("Confirm criterion");
        var savedViews = SettingsNote("");
        bool waitingForVerification = false;

        CopperScreenAdfImage? disk = null;
        string? selectedEdition = null;
        string? directory = null, selectedCheckpoint = null, cd = null, floppyPath = null, hardSource = null;
        FileStream? checkpointLock = null;
        Action? persist = null;
        CopperScreenGameLongplay? game = null;
        CancellationTokenSource? active = null;
        bool savedAndStopped = false, cuesOffered = false;
        Bitmap? bitmap = null;
        var kind = new ComboBox { ItemsSource = new[] { "wait", "joystick", "mouse", "key" }, SelectedIndex = 0 };
        var control = new ComboBox { MinWidth = 100 };
        NumericUpDown frames = Number(1, 650, 20), x = Number(-100, 100, 0), y = Number(-100, 100, 0);
        var apply = Button("Apply manual move");
        var swap = Button("Swap DF0 (.adf)");
        AutomationProperties.SetName(status, "Game longplay status");

        setup.Children.Add(WithPopupHint(assumedGoal, "Gameplay objective", configured
            ? "Describe your goal. For Direct recall, append [route: fast score>=10000], [route: score], [route: bonuses] or [route: lives]."
            : "Name the goal of this local recording. You can leave this blank."));
        setup.Children.Add(WithPopupHint(fresh, "Boot from media",
            "Boot a floppy, CD32 disc, HDF or installed game in a private copy. Uncheck to copy the running Amiga."));
        var openScript = Button("Open playthrough");
        setup.Children.Add(Row(pick, restore, openScript));
        setup.Children.Add(SettingsNote("Sample playthroughs · Use your own Kickstart 1.3 ROM and matching game disk. No API key needed."));
        var rainbowSample = Button("Rainbow Islands · 28 rounds");
        var lotusSample = Button("Lotus 2 · 8 courses");
        setup.Children.Add(Row(rainbowSample, lotusSample));
        setup.Children.Add(Row(videoNow, guideNow));
        setup.Children.Add(WithPopupHint(output, "Choose output folder",
            "Keep checkpoints, .media folders and .origin files together and private. Exports are verified by replay."));
        setup.Children.Add(start);
#if COPPERPLAY_FEEDBACK
        var driverHint = SettingsNote("For Rainbow Islands or Lotus 2, use A500 Kickstart 1.3 and choose Autonomous after creating a private run.");
        if (configured) setup.Children.Add(driverHint);
#endif
        body.Children.Add(setup);
        body.Children.Add(preview);
        if (configured)
            controls.Children.Add(CreateSettingsRow("Mode", WithPopupHint(mode, "Longplay mode",
                "Manual uses local controls. AI assisted suggests moves. Direct holds inputs. Navigation learns controls. Autonomous plays supported floppy games with GPT-6 Luna.")));
        controls.Children.Add(autonomous.Content);
        static void Describe(Control field, string label)
        {
            AutomationProperties.SetName(field, label);
            ToolTip.SetTip(field, label);
        }
        Describe(kind, "Input type");
        Describe(control, "Key, button or direction");
        Describe(frames, "Duration in fields");
        Describe(x, "Horizontal movement");
        Describe(y, "Vertical movement");
        var fieldLabel = new TextBlock { Text = "Fields", VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center };
        var manual = WithPopupHint(Row(kind, control, fieldLabel, frames, x, y, apply, swap), "Manual controls",
            "Choose an input and its duration in guest fields. Wait advances without input. Mouse values are relative X and Y movements.");
        controls.Children.Add(manual);
        var recording = CreateSettingsGroupForm();
        recording.Children.Add(Row(markVideo, clearVideo, markGuide, clearGuide));
        if (configured)
        {
            recording.Children.Add(videoCue);
            recording.Children.Add(guideCue);
        }
        var contextPanel = CreateSettingsGroupForm();
        contextPanel.Children.Add(note);
        contextPanel.Children.Add(labelView);
        contextPanel.Children.Add(Row(remember, clearViews));
        contextPanel.Children.Add(savedViews);
        contextPanel.Children.Add(attemptNotes);
        if (configured)
        {
            contextPanel.Children.Add(verification);
            contextPanel.Children.Add(confirmVerification);
            contextPanel.Children.Add(WithPopupHint(shareContext, "Share extra context",
                "Send previous attempts, a criterion, up to four saved views and the picture before the last move."));
        }
        var assistance = CreateSettingsGroupForm();
        var trials = CreateSettingsGroupForm();
        trials.Children.Add(WithPopupHint(verifiedTrials, "Verify progress",
            "Test actions privately on floppy or CD32. Keep visually verified results. Mark video and guide starts manually."));
        trials.Children.Add(milestoneMode);
        var explore = WithPopupHint(episodes, "Explore whole level",
            "Play with AI explores alternative routes and checks the result independently.");
        trials.Children.Add(explore);
        trials.Children.Add(trialNotes);
        trials.Children.Add(clearProbes);
        var checks = SettingsHelp("Verification", trials);
        var learning = CreateSettingsGroupForm();
        var recall = WithPopupHint(semantic, "Recall verified routes",
            "Use observations and verified routes from the same starting state.");
        learning.Children.Add(recall);
        var priorObjective = Box("Verified starting objective", "Previous objective (optional)", 700);
        learning.Children.Add(priorObjective);
        learning.Children.Add(WithPopupHint(practice, "Practice",
            "Try private alternatives, save observations locally and share comparison pictures. Available on floppy and CD32."));
        var training = SettingsHelp("Learning and practice", learning);
        var disclosure = SettingsNote("");
        var limits = SettingsNote("");
        AutomationProperties.SetName(limits, "Run limits");
        assistance.Children.Add(checks);
        assistance.Children.Add(training);
        assistance.Children.Add(disclosure);
        assistance.Children.Add(limits);
        assistance.Children.Add(WithPopupHint(consent, "Allow AI planning",
            "Requests can include cues, recent inputs, previous and current images, extra pictures and motion estimates for verification. " +
            "No ROMs, disk images or state files are sent."));
        assistance.Children.Add(Row(auto, one));
        if (configured)
        {
            controls.Children.Add(assistance);
            controls.Children.Add(renew);
        }
        var notesGroup = SettingsHelp("Notes and saved views", contextPanel);
        var recordingGroup = SettingsHelp("Recording", recording);
        controls.Children.Add(notesGroup);
        controls.Children.Add(recordingGroup);
        var videoSettings = VideoExportSettings(_recentSession.VideoOptions, out var readVideo);
        controls.Children.Add(videoSettings);
        var fullMovie = Button("Export full longplay");
        var includeMp4 = new CheckBox { Content = "Also save MP4 (FFmpeg)" };
        var fullOptions = CreateSettingsGroupForm();
        fullOptions.Children.Add(SettingsNote("Save a chaptered MKV with original game audio from the playable opening through the ending. Export again with the same settings to resume."));
        var sequence = new FullLongplaySettings();
        fullOptions.Children.Add(sequence.Include);
        fullOptions.Children.Add(sequence.Options);
        fullOptions.Children.Add(Row(fullMovie, includeMp4));
        var saveScript = Button("Save portable playthrough");
        var legacyScript = new CheckBox { Content = "Use legacy v1 format (CopperScreen state hashes)" };
        fullOptions.Children.Add(legacyScript);
        fullOptions.Children.Add(saveScript);
        controls.Children.Add(fullOptions);
#if COPPERPLAY_PROGRESS_GRAPH
        var routes = Button("Progress tree");
        controls.Children.Add(routes);
        routes.Click+=async (_,_)=>await Work(async token=>
        {
            var current=game!;
            var folder=Path.GetDirectoryName(learningFile!)!;
            var model=await Task.Run(()=>current.ProgressTree(folder),token);
            var result=await new LongplayProgressWindow(model).ShowDialog<string?>(dialog);
            if(result!=null) SetStatus(result);
        });

#endif
        bool Locked() => game?.Direct != null || game?.Learning != null || game?.Feedback != null;
        bool Autonomous() => mode.SelectedItem is "Autonomous" || game?.Feedback != null;
        bool Assisted() => configured && mode.SelectedItem is "AI assisted";
        bool Direct() => configured && mode.SelectedItem is "Direct";
        bool Navigation() => configured && mode.SelectedItem is "Navigation";
        bool changingMode = false;
        mode.SelectionChanged += (_, _) =>
        {
            changingMode = true;
            consent.IsChecked = false;
            changingMode = false;
            if (!Locked()) practice.IsChecked = false;
            if (active == null) Present();
            Refresh();
        };
        autonomous.Grant.ValueChanged += (_, _) =>
        {
            consent.IsChecked = false;
            Refresh();
        };
        practice.IsCheckedChanged += (_,_) => Refresh();
        semantic.IsCheckedChanged += (_,_) =>
        {
            if (semantic.IsChecked != true && Direct()) practice.IsChecked = false;
            Refresh();
        };
        renew.Click += async (_,_)=>await Work(_=>
        {
            bool luna = game!.Feedback != null;
            if (luna && !autonomous.ValidGrant) throw new InvalidOperationException("Choose a valid spending limit.");
            game.Budget.AttachLedger(luna ? feedbackLedger : null);
            game.Budget.Authorize(cap, luna ? autonomous.Amount : game.Learning!=null ? cap.BudgetUsd : null);
            consent.IsChecked = false;
            SaveCheckpoint();
            SetStatus("Renewed. Allow AI planning again to continue.");
            return Task.CompletedTask;
        });
        body.Children.Add(controls);
        var footer = CreateSettingsGroupForm();
        footer.Margin = new Thickness(18, 4, 18, 12);
        footer.Children.Add(statusArea);
        footer.Children.Add(Row(save, export, stop, close));
        var page = new Grid { RowDefinitions = new RowDefinitions("*,Auto") };
        var scroll = new ScrollViewer { Content = body };
        page.Children.Add(scroll);
        Grid.SetRow(footer, 1);
        page.Children.Add(footer);
        dialog.Content = page;

        void Refresh()
        {
            if (activity != null) return;
            setup.IsVisible = game == null;
            setup.IsEnabled = game == null && active == null;
            fresh.IsEnabled = _runtime != null;
            save.IsVisible = export.IsVisible = game != null;
            stop.IsVisible = active != null;
            assumedGoal.IsEnabled = selectedCheckpoint == null;
            videoNow.IsEnabled = guideNow.IsEnabled = selectedCheckpoint == null;
            pick.IsEnabled = fresh.IsChecked == true;
            bool validSource = fresh.IsChecked == true ? disk != null || cd != null || hardSource != null : _runtime != null;
            start.IsEnabled = directory != null && validSource &&
                (selectedCheckpoint != null || CopperScreenGameLongplay.ValidText(assumedGoal.Text ?? "", 700, true));
            start.Content = selectedCheckpoint is null ? "Create private run" : "Restore private run";
            controls.IsVisible = game != null;
            videoSettings.IsEnabled = active == null;
            bool ready = active == null && game is { Faulted: false, Budget.Paused: false } && !savedAndStopped;
            bool canMove = ready && game!.HasRecordingRoom;
            bool verificationBlocked = waitingForVerification && shareContext.IsChecked == true &&
                verification.Text?.Trim() == game?.Context.Verify;
            bool luna = Autonomous();
            bool online = configured && (Assisted() || Direct() || Navigation() || luna);
            bool canEdit = ready && !Locked();
            bool idle = active == null && !savedAndStopped;
            bool handoff = ready && game is { Direct.Length: 0, FreshForFeedback: true, FeedbackEdition: not null };
            mode.IsEnabled = canEdit || handoff;
            manual.IsVisible = !luna && !Locked() && (!online || Assisted() || consent.IsChecked != true);
            autonomous.Content.IsVisible = luna;
            bool eligible = luna && game != null && autonomous.Update(game, configured, idle);
            bool complete = game?.Feedback is { } tape && game.CompletedStages == FeedbackDriver.Stages(tape.Edition);
            fullOptions.IsVisible = complete;
            legacyScript.IsVisible = saveScript.IsVisible = game is { CanSavePortable: true };
            if (complete) sequence.Load(game!);
            fullOptions.IsEnabled = idle && game is { CanExportFull: true };
            notesGroup.IsVisible = !luna;
            bool playableRecording = game?.Feedback != null;
            markVideo.Content = playableRecording ? "Video from opening" : "Start video here";
            markGuide.Content = playableRecording ? "Guide from opening" : "Start guide here";
            assistance.IsVisible = online && (!luna || eligible && !complete || active != null);
            auto.Content = luna ? "Play full game" : "Play with AI";
            one.Content = !luna ? "One AI move" : game?.FeedbackEdition == FeedbackDriver.Forest ? "Play next course" : "Play next round";
            checks.IsVisible = Assisted() && game is { SupportsTrials: true };
            training.IsVisible = Direct() || Navigation();
            recall.IsVisible = Direct();
            videoCue.IsVisible = guideCue.IsVisible = Assisted();
            bool verifying = Assisted() && verifiedTrials.IsChecked == true;
            disclosure.Text = luna
                ? "GPT-6 Luna receives game pictures, the stage goal and selected game readings. Charges apply. Trials run locally."
                : "OpenAI receives the objective, notes, controls and game pictures. Charges may apply." +
                (shareContext.IsChecked == true ? " Includes saved views, attempts and verification details." : "") +
                (verifying || practice.IsChecked == true ? " Includes comparison pictures and observations." : "");
            if (game != null && online)
            {
                var budget = game.Budget;
                limits.Text = luna
                    ? $"Estimated USD {budget.EstimatedUsd:F6} / {(game.Feedback == null ? autonomous.Amount : budget.Ceiling):F2} · {budget.Requests} requests"
                    : $"Estimated USD {budget.EstimatedUsd:F2} / {budget.Ceiling:F2}" +
                    (Direct() || Navigation() || budget.SpendingOnly ? " · Spending limit only" :
                        $" · {budget.Requests} / {budget.Limits.MaxRequests} requests");
                ToolTip.SetTip(limits, budget.Summary);
            }
            auto.IsEnabled = one.IsEnabled = online && ready && (luna ? eligible && !complete && (game?.Feedback != null || autonomous.ValidGrant) : canMove && !verificationBlocked) &&
                consent.IsChecked == true && game!.Budget.CanRequest;
            shareContext.IsEnabled = attemptNotes.IsEnabled = verification.IsEnabled = labelView.IsEnabled = ready;
            remember.IsEnabled = ready && CopperScreenGameLongplay.ValidText(labelView.Text?.Trim() ?? "", LongplayContext.MaxLabel);
            clearViews.IsEnabled = ready && game!.Context.Views.Length > 0;
            confirmVerification.IsEnabled = ready && shareContext.IsChecked == true &&
                !string.IsNullOrWhiteSpace(verification.Text) &&
                (game!.Context.Verify != verification.Text.Trim() || !game.VerificationConfirmed);
            savedViews.Text = game?.Context.Views is { Length: > 0 } views
                ? string.Join("\n", views.Select(v => $"After move {v.Step}: {v.Label}")) : "No saved views.";
            consent.IsEnabled = ready && online && (!luna || eligible && !complete && (game?.Feedback != null || autonomous.ValidGrant));
            verifiedTrials.IsEnabled = ready && game!.SupportsTrials;
            milestoneMode.IsVisible = verifiedTrials.IsChecked == true;
            milestoneMode.IsEnabled = ready;
            explore.IsVisible = verifiedTrials.IsChecked == true;
            episodes.IsEnabled = ready && game!.SupportsTrials;
            trialNotes.IsVisible = verifiedTrials.IsChecked == true;
            clearProbes.IsVisible = trialNotes.IsVisible && game?.TrialLimitReached == true;
            clearProbes.IsEnabled = ready;
            trialNotes.Text = game?.TrialMemory is { Count: > 0 } trials
                ? string.Join("\n", trials.TakeLast(3).Select(t => $"{t.Verdict}: {t.Evidence}")) : "No trials yet.";
            stop.IsEnabled = active != null;
            export.IsEnabled = idle && game is { CanExport: true };
            if (milestoneMode.IsChecked == true && game?.Milestones.Active is { } stage)
                trialNotes.Text = $"Milestone: {stage.Goal}\nEvidence needed: {stage.Proof}\n" + trialNotes.Text;
            save.IsEnabled = ready || savedAndStopped;
            save.Content = savedAndStopped ? "Resume" : "Save and stop";
            note.IsEnabled = videoCue.IsEnabled = guideCue.IsEnabled = ready;
            // Recording an already verified run is a local choice, even if the AI grant is spent.
            markVideo.IsEnabled = clearVideo.IsEnabled = markGuide.IsEnabled = clearGuide.IsEnabled =
                ready || idle && game is { HasFeedbackInputs: true, Faulted: false, Budget.StorageFailed: false };
            apply.IsEnabled = canMove && manual.IsVisible;
            swap.IsEnabled = apply.IsEnabled && game is { IsCd32: false };
#if COPPERPLAY_PROGRESS_GRAPH
            routes.IsVisible = !luna;
            routes.IsEnabled = !luna && active == null && game is { SupportsTrials: true, Faulted: false };
#endif
            semantic.IsEnabled = canEdit && Direct();
            practice.IsEnabled = canEdit && (Navigation() || Direct() && semantic.IsChecked == true) && game!.SupportsTrials;
            priorObjective.IsVisible = Direct() && semantic.IsChecked == true;
            priorObjective.IsEnabled = canEdit && game?.Steps.Count == 0;
            renew.IsVisible = configured && !complete && game?.Budget.Paused == true;
            renew.Content = $"Authorize another estimated USD {(game?.Feedback == null ? cap.BudgetUsd : autonomous.Amount):F2}";
            renew.IsEnabled = idle && game?.Budget is { StorageFailed: false, State: { Uncertain: false } s } &&
                (s.Outstanding == null || s.Pending != null) && (game.Feedback == null || autonomous.ValidGrant);
            close.IsEnabled = active == null;
        }

        void SetStatus(string detail)
        {
            statusArea.Offset = default;
            if (game is not { } current) { status.Text = detail; return; }
            string Mark(int? start) => start switch
            {
                null => "off",
                0 => "from start",
                _ when current.Feedback != null && start == current.Steps.Count => "from opening",
                _ => $"after move {start}"
            };
            if (current.Budget.StorageFailed) detail += " Checkpoint storage unavailable.";
            else if (current.Budget.Paused) detail += !configured ? " Checkpoint paused." :
                current.Budget.State is { Uncertain: true } or { Outstanding: not null, Pending: null }
                    ? " Usage needs reconciliation." : " Renew to continue.";
            else if (!configured && Locked()) detail += " Locked checkpoint · replay only.";
            status.Text = current.Feedback is { } tape
                ? $"{detail}\n{current.CompletedStages} of {FeedbackDriver.Stages(tape.Edition)} verified · {tape.Inputs.Length:N0} joystick fields · USD {current.Budget.EstimatedUsd + (current.Budget.State?.PreviousUsd ?? 0):F6} estimated" +
                  $"\nVideo {Mark(current.VideoStart)} · Guide {Mark(current.GuideStart)}"
                : $"{detail}\n{current.Steps.Count} moves · {current.Fields} fields · Video {Mark(current.VideoStart)} · Guide {Mark(current.GuideStart)}";
            ToolTip.SetTip(status, string.IsNullOrEmpty(current.Goal) ? null : current.Goal);
        }

        void Present()
        {
            if (game is not { } current) return;
            if (Autonomous() && current.FeedbackEdition != null)
            {
                if (still == null)
                {
                    still = AutonomousDisplay.CreateScreen();
                    still.Height = FeedbackView.Height;
                    body.Children.Insert(1, still);
                }
                var pixels = new int[FeedbackView.Width * FeedbackView.Height];
                current.CopyFeedbackScreen(pixels);
                still.Update(pixels);
                still.IsVisible = true;
                preview.IsVisible = false;
                return;
            }
            if (still != null) still.IsVisible = false;
            using var png = new MemoryStream(current.Preview(), writable: false);
            var next = new Bitmap(png);
            preview.Source = next;
            bitmap?.Dispose();
            bitmap = next;
            preview.IsVisible = true;
        }

        async Task<TResult> Follow<TResult>(CopperScreenGameLongplay current, string edition,
            AutonomousActivity operation, Func<FeedbackView, Task<TResult>> run)
        {
            bool watch = operation == AutonomousActivity.Watch;
            var view = new FeedbackView(edition, current.Budget, watch);
            using var display = new AutonomousDisplay(edition, operation);
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(watch ? 20 : 100) };
            timer.Tick += (_, _) => display.DisplayLatest(view, status);
            activity = operation;
            stop.Content = operation switch
            {
                AutonomousActivity.Prepare => "Cancel setup",
                AutonomousActivity.Restore => "Cancel restore",
                AutonomousActivity.Watch => "Stop replay",
                AutonomousActivity.Export => fullExport ? "Pause export" : "Cancel export",
                _ => "Pause"
            };
            scroll.IsVisible = save.IsVisible = export.IsVisible = false;
            page.Children.Add(display);
            timer.Start();
            try { return await Task.Run(() => run(view)); }
            finally
            {
                timer.Stop();
                page.Children.Remove(display);
                scroll.IsVisible = true;
                Present();
            }
        }

        void SaveCheckpoint() => persist?.Invoke();

        async Task Work(Func<CancellationToken, Task> work)
        {
            if (active != null) return;
            using var token = new CancellationTokenSource();
            active = token;
            Refresh();
            try { await work(token.Token); }
            catch (OperationCanceledException)
            {
                SetStatus(activity switch
                {
                    AutonomousActivity.Prepare => "Setup cancelled. The starting point is unchanged.",
                    AutonomousActivity.Restore => "Restore cancelled. The saved run is unchanged.",
                    AutonomousActivity.Watch => "Replay stopped. No AI requests.",
                    AutonomousActivity.Export when fullExport => "Export paused. Choose Export full longplay with the same settings to resume.",
                    AutonomousActivity.Export => "Export cancelled. The saved run is unchanged.",
                    AutonomousActivity.Play => "Paused. Verified stages and incurred charges are kept.",
                    _ => "Paused. The last accepted move and any dispatched requests are kept."
                });
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or InvalidOperationException or ArgumentException or OverflowException or
                UnauthorizedAccessException or NotSupportedException or CopperScreenAiException or HttpRequestException or
                System.Text.Json.JsonException)
            { SetStatus(ex.Message); }
            finally { active = null; activity = null; fullExport = false; stop.Content = "Pause"; Refresh(); }
        }

        async Task<string?> Pick(string title, string[] patterns)
        {
            var result = await dialog.StorageProvider.OpenFilePickerAsync(new()
            {
                Title = title, AllowMultiple = false, FileTypeFilter = [new(title) { Patterns = patterns }]
            });
            return result.Count == 1 ? result[0].TryGetLocalPath() : null;
        }

        assumedGoal.TextChanged += (_, _) => Refresh();
        fresh.IsCheckedChanged += (_, _) => Refresh();
        consent.IsCheckedChanged += (_, _) =>
        {
            if (!changingMode && consent.IsChecked != true && !Locked() && (Direct() || Navigation())) mode.SelectedItem = "Manual";
            Refresh();
        };
        verifiedTrials.IsCheckedChanged += (_, _) => Refresh();
        milestoneMode.IsCheckedChanged += (_, _) => Refresh();
        shareContext.IsCheckedChanged += (_, _) => Refresh();
        labelView.TextChanged += (_, _) => Refresh();
        verification.TextChanged += (_, _) => Refresh();
        clearProbes.Click += async (_, _) => await Work(_ =>
        {
            if (game is not { TrialLimitReached: true } current) return Task.CompletedTask;
            ReadGuidance(current);
            current.ClearStalledProbes();
            SaveCheckpoint();
            SetStatus("Cleared failed probes. Update the gameplay note before trying again. The guest, milestone and AI budget are unchanged.");
            return Task.CompletedTask;
        });
        remember.Click += async (_, _) => await Work(_ =>
        {
            if (game is not { } current) return Task.CompletedTask;
            ReadGuidance(current);
            current.RememberView(Read(labelView, LongplayContext.MaxLabel, false));
            labelView.Text = "";
            SaveCheckpoint();
            SetStatus("Saved this guest view and its label in the private checkpoint.");
            return Task.CompletedTask;
        });
        clearViews.Click += async (_, _) => await Work(_ =>
        {
            if (game is not { } current) return Task.CompletedTask;
            ReadGuidance(current);
            current.ClearViews();
            SaveCheckpoint();
            SetStatus("Cleared saved views.");
            return Task.CompletedTask;
        });
        confirmVerification.Click += async (_, _) => await Work(_ =>
        {
            if (game is not { } current) return Task.CompletedTask;
            ReadGuidance(current);
            if (current.Context.Verify.Length == 0) return Task.CompletedTask;
            current.VerificationConfirmed = true;
            waitingForVerification = false;
            SaveCheckpoint();
            SetStatus("Criterion confirmed.");
            return Task.CompletedTask;
        });
        pick.Click += async (_, _) => await Work(async _ =>
        {
            if (await Pick("Amiga game media",
                ["*.adf", "*.adz", "*.dms", "*.ipf", "*.scp", "*.gz", "*.hdf", "*.lha", "*.slave", "*.iso", "*.cue", "*.zip"]) is not { } path)
                return;
            bool optical = IsLongplayOptical(path, _runtime?.IsCd32 == true);
            if (optical && _runtime?.IsCd32 != true)
                throw new NotSupportedException("For an optical image, start a CD32 profile first.");
            bool hard = !optical && (CopperScreenWhdLoadLaunch.IsGame(path) ||
                Path.GetExtension(path).Equals(".hdf", StringComparison.OrdinalIgnoreCase));
            if (!optical && !hard && CopperOsWorkspace.IsWorkspace(path))
                throw new NotSupportedException("Export an independent ADF before using a CopperOS workspace disk here.");
            var selected = optical || hard ? null : await Task.Run(() => CopperScreenDiskImageArchive.LoadDiskImage(path));
            (disk, cd, floppyPath, hardSource) = (selected, optical ? path : null, selected != null ? path : null, hard ? path : null);
            pick.Content = "Media selected: " + Path.GetFileName(path);
#if COPPERPLAY_FEEDBACK
            if (configured)
            {
                selectedEdition = selected == null ? null : FeedbackDriver.IdentifyDisk(selected.Data);
                driverHint.Text = selectedEdition == null
                    ? "This media has no matching autonomous driver. Manual and other AI modes are still available."
                    : $"{FeedbackView.Name(selectedEdition)} detected. Use A500 Kickstart 1.3, then choose Autonomous in the private run.";
            }
#endif
        });
        rainbowSample.Click += async (_, _) => await OpenScript("Rainbow-Islands.copperplay");
        lotusSample.Click += async (_, _) => await OpenScript("Lotus-2.copperplay");
        openScript.Click += async (_, _) => await OpenScript(null);
        Task OpenScript(string? sample) => Work(async token =>
        {
            string? path = sample == null
                ? await Pick("Portable playthrough", ["*.copperplay"])
                : Path.Combine(AppContext.BaseDirectory, "Samples", sample);
            if (path == null) return;
            var script = await Task.Run(() => PortablePlaythrough.Read(path), token);
            await ShowPlaythrough(dialog, script);
        });
        saveScript.Click += async (_, _) => await Work(async token =>
        {
            if (game is not { CanSavePortable: true, Feedback: { } tape } current || directory == null) return;
            if (await Pick("Original Kickstart 1.3 ROM", ["*.rom", "*.bin"]) is not { } rom) return;
            string? image = floppyPath ?? await Pick("Original game floppy", ["*.adf", "*.zip"]);
            if (image == null) return;
            string file = Path.Combine(directory, $"{FeedbackView.Name(tape.Edition)}-{Guid.NewGuid():N}.copperplay");
            bool legacy = legacyScript.IsChecked == true;
            await Follow(current, tape.Edition, AutonomousActivity.Export, view =>
            {
                current.SavePortable(file, rom, image, view, token, legacy);
                return Task.FromResult(true);
            });
            _recentSession.RememberPlaythrough(new(rom, image));
            SetStatus("Saved portable playthrough · " + Path.GetFileName(file));
        });
        restore.Click += async (_, _) => await Work(async _ =>
        {
            if (selectedCheckpoint != null)
            {
                selectedCheckpoint = null;
                restore.Content = "Open longplay checkpoint";
                SetStatus("Choose a gameplay objective for a new run.");
                return;
            }
            selectedCheckpoint = await Pick("Game longplay checkpoint", ["*.game-longplay"]);
            if (selectedCheckpoint != null)
            {
                restore.Content = "Use a new run instead";
                SetStatus("Use the original machine profile and mounted disks. If this was a fresh boot, select the same media.");
                directory ??= Path.GetDirectoryName(selectedCheckpoint);
            }
        });
        output.Click += async (_, _) => await Work(async _ =>
        {
            var result = await dialog.StorageProvider.OpenFolderPickerAsync(new() { Title = "Longplay output folder" });
            if (result.Count == 1 && result[0].TryGetLocalPath() is { } path)
            {
                directory = path;
                output.Content = "Output folder selected";
            }
        });
        start.Click += async (_, _) => await Work(async token =>
        {
            if (directory == null) return;
            var runtime = _runtime;
            var freshMedia = fresh.IsChecked == true ? disk : null;
            var freshDisc = fresh.IsChecked == true ? cd : null;
            var freshHardDisk = fresh.IsChecked == true ? hardSource : null;
            if (runtime == null && freshMedia == null && freshHardDisk == null) return;
            string prefix = freshMedia != null && selectedEdition != null
                ? $"Longplay-{FeedbackView.Name(selectedEdition).Replace(' ', '-')}-" : "Longplay-";
            string path = selectedCheckpoint ?? Path.Combine(directory, prefix + Guid.NewGuid().ToString("N") + ".game-longplay");
            CopperScreenAtomicFile.ValidateDestination(path + ".lock");
            using var leaseHolder = new LongplayFileLease(path);
            var resume = selectedCheckpoint == null ? null : await Task.Run(() => GameLongplayCheckpoint.Read(path), token);
            string goal = assumedGoal.Text?.Trim() ?? "";
            string mediaFolder = path + ".media";
            CopperScreenAtomicFile.ValidateDestination(mediaFolder);
            CopperScreenGameLongplay created;
            if (freshHardDisk != null)
            {
                SetStatus("Preparing an isolated boot disk. The original will not be written.");
                var ready = await CreateNewHardDiskLongplayAsync(dialog, freshHardDisk, goal, cap, resume, mediaFolder, token);
                if (ready == null) return;
                created = ready;
            }
            else if (runtime != null && freshMedia == null)
            {
                SetStatus("Capturing the private starting point. Large mounted disks may take a moment.");
                created = await runtime.StartGameLongplayAsync(goal, freshMedia, cap, token, resume, freshDisc, mediaFolder);
            }
            else
            {
                var draft = _committedSettings.Clone();
                draft.HardDrives.Clear();
                draft.HostDirectories.Clear();
                draft.WhdLoadFull = false;
                Array.Clear(draft.DriveDiskPaths);
                Array.Fill(draft.DriveWriteProtected, true);
                // CopperStart A1200 requires a selected boot medium in the startup profile.
                draft.DriveDiskPaths[0] = floppyPath;
                var options = draft.ToStartupOptions(AppContext.BaseDirectory);
                created = await Task.Run(() =>
                {
                    using var session = new CopperScreenLightweightSession(options);
                    return session.CreateGameLongplay(goal, freshMedia, cap, resume);
                }, token);
            }
            try
            {
                if (created.Budget.State != null) created.Budget.AttachLedger(created.Feedback == null ? null : feedbackLedger);
                if (resume != null && created.Feedback is { } recording)
                {
                    SetStatus("Checking saved joystick inputs. No AI requests will be made.");
                    await Follow(created, recording.Edition, AutonomousActivity.Restore, view =>
                    {
                        created.RestoreJournal(resume.Journal.Steps, token, feedbackView: view);
                        return Task.FromResult(created.CompletedStages);
                    });
                }
                else if (resume != null) await Task.Run(() => created.RestoreJournal(resume.Journal.Steps, token, resume.Journal.Learning!=null && !resume.Journal.Practice && !created.Budget.Paused), token);
                else
                {
                    created.VideoStart = videoNow.IsChecked == true ? 0 : null;
                    created.GuideStart = guideNow.IsChecked == true ? 0 : null;
                }
                token.ThrowIfCancellationRequested();
                created.Save(path, replace: resume != null);
            }
            catch { created.Dispose(); throw; }
            game = created;
            SelectControls();
            checkpointLock = leaseHolder.Detach();
            episodeFile = path + ".episode";
            learningFile = path;
            ToolTip.SetTip(save, path);
            autonomous.SetLimit(created);
#if COPPERPLAY_FEEDBACK
            if (configured && created is { Direct.Length: 0, FreshForFeedback: true, FeedbackEdition: not null })
                mode.ItemsSource = new[] { "Direct", "Autonomous" };
#endif
            mode.SelectedItem = created.Feedback != null ? "Autonomous" : !configured ? "Manual" :
                created.Direct != null ? "Direct" : created.Learning != null ? "Navigation" : "Manual";
#if COPPERPLAY_PROGRESS_GRAPH
            semantic.IsChecked=resume==null || created.Knowledge!=null;
#else
            semantic.IsChecked=created.Knowledge!=null;
#endif
            practice.IsChecked=created.Knowledge?.Practice==true;
            if(created.Learning!=null)
            {
                practice.IsChecked=resume!.Journal.Practice;
            }
            persist = () => created.Save(path, replace: true);
            game.Budget.Changed = persist;
            note.Text = game.Note;
            videoCue.Text = game.VideoCue;
            guideCue.Text = game.GuideCue;
            attemptNotes.Text = game.Context.Attempts;
            verification.Text = game.Context.Verify;
            Present();
            SetStatus(created.Feedback != null ? "Saved inputs checked. Restored and paused." :
                resume == null ? "Private run ready." : "Restored and paused.");
        });
        auto.Click += async (_, _) => await Play(true);
        one.Click += async (_, _) => await Play(false);
        stop.Click += (_, _) =>
        {
            if (active == null) return;
            stop.Content = "Pausing…";
            stop.IsEnabled = false;
            active.Cancel();
        };
        autonomous.Prepare.Click += async (_, _) => await Work(async token =>
        {
            if (!Autonomous() || game is not { CanPrepareFeedback: true, FeedbackEdition: { } edition } current) return;
            consent.IsChecked = false;
            SetStatus("Preparing the opening locally. No AI requests.");
            await Follow(current, edition, AutonomousActivity.Prepare, view => Task.FromResult(current.PrepareFeedback(view, token)));
            SaveCheckpoint();
            SetStatus("Opening ready. Set a limit and allow AI planning to play.");
        });
        autonomous.Watch.Click += async (_, _) => await Work(async token =>
        {
            if (game is not { Feedback: { } tape, HasFeedbackInputs: true } current) return;
            SetStatus("Replaying verified inputs offline…");
            int checkedStages = await Follow(current, tape.Edition, AutonomousActivity.Watch,
                view => Task.FromResult(current.WatchFeedback(view, token)));
            SetStatus($"Replay matched the full machine state and {checkedStages} stages. No AI requests.");
        });
        close.Click += (_, _) => dialog.Close();
        save.Click += async (_, _) => await Work(_ =>
        {
            if (game == null) return Task.CompletedTask;
            if (savedAndStopped)
            {
                savedAndStopped = false;
                SetStatus("Ready.");
                return Task.CompletedTask;
            }
            if (game.Feedback == null) ReadGuidance(game);
            SaveCheckpoint();
            savedAndStopped = true;
            consent.IsChecked = false;
            SetStatus($"Saved and stopped. {Path.GetFileName(learningFile)}");
            return Task.CompletedTask;
        });
        fullMovie.Click += async (_, _) => await Work(async token =>
        {
            if (game is not { CanExportFull: true, Feedback: { } tape } current || directory == null) return;
            var video = readVideo();
            var timing = sequence.Read();
            fullExport = true;
            bool mp4 = includeMp4.IsChecked == true;
            var path = await Follow(current, tape.Edition, AutonomousActivity.Export,
                view => Task.FromResult(current.ExportFull(directory, video, mp4, view, token, timing)));
            SetStatus($"Full longplay saved · {Path.GetFileName(path)}" + (mp4 ? " and MP4" : "") + RememberVideoSettings(video));
        });
        export.Click += async (_, _) => await Work(async token =>
        {
            if (game is not { } current || directory == null) return;
            SetStatus("Verifying replay before exporting…");
            var video = current.VideoStart == null ? null : readVideo();
            var exported = current.Feedback is { } tape
                ? await Follow(current, tape.Edition, AutonomousActivity.Export, view => Task.FromResult(current.Export(directory, token, video, view)))
                : await Task.Run(() => current.Export(directory, token, video), token);
            SetStatus("Replay verified and saved: " + string.Join(", ", new[] { exported.Video, exported.Guide, exported.Replay }
                .Where(p => p != null).Select(p => Path.GetFileName(p))) + RememberVideoSettings(video));
        });
        kind.SelectionChanged += (_, _) => SelectControls();
        SelectControls();
        apply.Click += async (_, _) => await Work(async token =>
        {
            if (game is not { } current || kind.SelectedItem is not string action) return;
            ReadGuidance(current);
            var move = new GameLongplayAction(action, control.SelectedItem as string ?? "", (int)(frames.Value ?? 1),
                x.IsEnabled ? (int)(x.Value ?? 0) : 0, y.IsEnabled ? (int)(y.Value ?? 0) : 0);
            await Task.Run(() => current.Apply(move), token);
            SaveCheckpoint();
            Present();
            SetStatus(move.Describe());
        });
        swap.Click += async (_, _) => await Work(async token =>
        {
            if (game is not { } current || await Pick("Read-only disk for DF0", ["*.adf"]) is not { } path) return;
            ReadGuidance(current);
            await Task.Run(() => current.SwapFloppy(CopperScreenAdfImage.Load(path)), token);
            SaveCheckpoint();
            Present();
            SetStatus("Inserted the selected floppy in the private DF0.");
        });
        markVideo.Click += async (_, _) => await Mark(video: true, clear: false);
        clearVideo.Click += async (_, _) => await Mark(video: true, clear: true);
        markGuide.Click += async (_, _) => await Mark(video: false, clear: false);
        clearGuide.Click += async (_, _) => await Mark(video: false, clear: true);
        dialog.Closing += (_, e) => { if (active != null) { e.Cancel = true; active.Cancel(); } };
        dialog.Closed += (_, _) =>
        {
            still?.Dispose();
            preview.Source = null;
            bitmap?.Dispose();
            game?.Dispose();
            checkpointLock?.Dispose();
        };
        Refresh();
        return dialog.ShowDialog(owner);

        async Task Mark(bool video, bool clear) => await Work(_ =>
        {
            if (game == null) return Task.CompletedTask;
            int? index = clear ? null : game.Steps.Count;
            if (game.Feedback == null) ReadGuidance(game);
            if (video) game.VideoStart = index; else game.GuideStart = index;
            cuesOffered = false;
            SaveCheckpoint();
            SetStatus(clear ? "Output disabled." : game.Feedback != null ?
                "Export will include verified gameplay from the playable opening." :
                "Marked the current frame. The next accepted move is included.");
            return Task.CompletedTask;
        });

        async Task Play(bool continuous) => await Work(async token =>
        {
            if (game is not { } current || !configured || !(Assisted() || Direct() || Navigation() || Autonomous()) ||
                consent.IsChecked != true || savedAndStopped) return;
            if (ReadAiKey(out var error) is not { } key)
            {
                consent.IsChecked = false;
                SetStatus(error);
                return;
            }
            if (Autonomous())
            {
#if COPPERPLAY_FEEDBACK
                if (current.FeedbackEdition is not { } edition || !current.AtFeedbackStart ||
                    current.Feedback == null && !autonomous.ValidGrant) return;
                int total = FeedbackDriver.Stages(edition);
                int target = continuous ? total : current.CompletedStages + 1;
                decimal grant = autonomous.Amount;
                SetStatus("Starting GPT-6 Luna. Each completed stage is checked by replay before saving.");
                try
                {
                    int completed = await Follow(current, edition, AutonomousActivity.Play, view => current.PlayFeedbackAsync(
                        AiHttp.Value, key, feedbackLedger, grant, continuous, view, token));
                    string unit = edition == FeedbackDriver.Forest ? "course" : "round";
                    SetStatus(completed == total ? $"{FeedbackView.Name(edition)} complete. All stages verified and saved." :
                        completed == target ? $"Verified and saved through {unit} {completed}." :
                        $"Could not clear {unit} {completed + 1}. The last verified position is saved.");
                }
                finally { consent.IsChecked = false; }
#endif
                return;
            }
            ReadGuidance(current);
            string vc = current.VideoCue, gc = current.GuideCue;
            if (Direct())
            {
                if(current.ShareContext && current.Context.Verify.Length!=0 && !current.VerificationConfirmed)
                {
                    SetStatus("Confirm or clear the supervised criterion before direct play.");
                    return;
                }
                current.Budget.AttachLedger();
                var api=new CopperScreenAiStartup(AiHttp.Value)
                    { TrialModel=CopperScreenAiModels.GameHintOptions.Single(m=>m.Id=="gpt-6-luna") };
                if(semantic.IsChecked==true) current.UseKnowledge(Path.GetDirectoryName(learningFile!)!,practice.IsChecked==true);
                string result;
                var prior=priorObjective.IsVisible && current.Direct==null && current.Steps.Count==0 ? priorObjective.Text?.Trim() : null;
                try
                {
                    result=await Task.Run(()=>
                    {
                        if(!string.IsNullOrEmpty(prior)) current.StartSection(current.Goal,token,prior);
                        return api.RunDirect(key,current,continuous,token);
                    },token);
                }
                finally { Present(); }
                SetStatus($"Direct. {result} Held [{string.Join(", ",current.Steps.LastOrDefault()?.Action.Held()??[])}]");
                return;
            }
            if (Navigation())
            {
                current.Budget.AttachLedger();
                bool training=practice.IsChecked==true;
                var api=new CopperScreenAiStartup(AiHttp.Value)
                    { TrialModel=CopperScreenAiModels.GameHintOptions.Single(m=>m.Id=="gpt-6-luna") };
                var result=await Task.Run(()=>
                {
                    var run=new CopperScreenGameLongplay.LearningRun(current,learningFile!,training);
                    current.Budget.StartNavigationBudget();
                    return run.Run(api.Coach(key,current.Budget),continuous ? CopperScreenGameLongplay.MaxSteps : 1,token);
                },token);
                Present();
                SetStatus($"Navigation saved. {result}. Prior estimated USD {current.Budget.State?.PreviousUsd:F2}.");
                return;
            }
            var planner = new CopperScreenAiStartup(AiHttp.Value);
            if (Assisted() && current.SupportsTrials && verifiedTrials.IsChecked == true)
            {
                if (continuous && episodes.IsChecked == true && current.SupportsTrials)
                {
                    if (shareContext.IsChecked == true && !string.IsNullOrWhiteSpace(current.Context.Verify) &&
                        !current.VerificationConfirmed)
                    {
                        SetStatus("Confirm or clear the supervised criterion before autonomous exploration.");
                        return;
                    }
                    current.Budget.AttachLedger();
                    var luna = new CopperScreenAiStartup(AiHttp.Value)
                    {
                        TrialModel = CopperScreenAiModels.GameHintOptions.Single(m => m.Id == "gpt-6-luna")
                    };
                    var progress = new Progress<EpisodeProgress>(p =>
                        SetStatus($"Private attempt {p.Attempts}, route {p.Time} fields. {p.Reason}"));
                    SetStatus("Testing alternatives in private copies. Only a verified route will be kept.");
                    string outcome = await Task.Run(() => new CopperScreenGameLongplay.Episode(current,episodeFile,token)
                        .Run(luna.EpisodeAdvisor(key,current.Budget),CopperScreenGameLongplay.Episode.DefaultLimits,progress),token);
                    SaveCheckpoint();
                    Present();
                    Refresh();
                    SetStatus(outcome == "verified" ? "Completion independently checked. The route is ready to export." :
                        $"Exploration paused. {outcome}. The accepted game is unchanged.");
                    return;
                }
                current.UseMilestones = milestoneMode.IsChecked == true;
                current.UseBeamSearch = continuous && current.UseMilestones;
                do
                {
                    token.ThrowIfCancellationRequested();
                    SetStatus(current.UseBeamSearch
                        ? "Searching multi-step branches in private copies. The accepted game is paused."
                        : "Trying a short sequence in a disposable copy. The accepted game is paused.");
                    var result = await Task.Run(() => planner.RunVerifiedTrialAsync(key, current, token), token);
                    SaveCheckpoint();
                    Present();
                    Refresh();
                    if (result.Status == "verify") waitingForVerification = true;
                    SetStatus(result.Status switch
                    {
                        "accepted" => "Kept a checked trial: " + result.Evidence,
                        "retry" => "Discarded a trial: " + result.Evidence,
                        "verify" => "AI paused for verification. Check the current picture before you confirm the criterion.",
                        "goal" => "AI thinks the objective is reached. Check the current picture before exporting.",
                        _ => string.IsNullOrEmpty(result.Evidence) ? "AI could not find a safe, checkable next move." : result.Evidence
                    });
                    if (result.Status is not ("accepted" or "retry")) return;
                } while (continuous);
                return;
            }
            do
            {
                token.ThrowIfCancellationRequested();
                if (!current.Budget.CanRequest) { SetStatus("The AI limit was reached. Manual controls remain available."); return; }
                SetStatus("Waiting for one AI move. The private game is paused.");
                var result = await Task.Run(() => planner.PlanGameLongplayAsync(key, current,
                    cuesOffered ? "" : vc, cuesOffered ? "" : gc, token), token);
                if (result.Status == "verify")
                {
                    waitingForVerification = true;
                    SetStatus("AI paused for verification. Check the current picture before you confirm the criterion.");
                    return;
                }
                if (!cuesOffered && (result.Video && current.VideoStart is null && vc.Length != 0 ||
                    result.Guide && current.GuideStart is null && gc.Length != 0))
                {
                    cuesOffered = true;
                    SetStatus("AI thinks a start cue is visible. Check the image and mark the video and/or guide start if correct.");
                    return;
                }
                if (result.Action is not { } action)
                {
                    SetStatus(result.Status == "goal" ? "AI thinks the objective is reached. Check the picture before exporting." :
                        "AI needs help. Update the note or use manual controls.");
                    return;
                }
                await Task.Run(() => current.Apply(action), token);
                SaveCheckpoint();
                Present();
                SetStatus(action.Describe());
            } while (continuous);
        });

        void ReadGuidance(CopperScreenGameLongplay current)
        {
            var nextNote = Read(note, 300, true);
            var nextVideo = Read(videoCue, 160, true);
            var nextGuide = Read(guideCue, 160, true);
            if (nextVideo != current.VideoCue || nextGuide != current.GuideCue) cuesOffered = false;
            var nextAttempts = Read(attemptNotes, LongplayContext.MaxAttempts, true);
            var nextVerification = Read(verification, LongplayContext.MaxVerify, true);
            if (nextVerification != current.Context.Verify) waitingForVerification = false;
            current.UpdateContext(nextAttempts, nextVerification);
            current.ShareContext = shareContext.IsChecked == true;
            (current.Note, current.VideoCue, current.GuideCue) = (nextNote, nextVideo, nextGuide);
        }

        void SelectControls()
        {
            var k = kind.SelectedItem as string;
            control.ItemsSource = k switch
            {
                "key" => GameLongplayAction.Keys, "joystick" => GameLongplayAction.DirectionsFor(game?.IsCd32==true),
                "mouse" => new[] { "move", "left", "right" }, _ => new[] { "" }
            };
            control.SelectedIndex = 0;
            control.IsVisible = k != "wait";
            x.IsVisible = y.IsVisible = x.IsEnabled = y.IsEnabled = k == "mouse";
            frames.Maximum = k == "wait" ? 650 : k == "joystick" ? 240 : 120;
        }

        static string Read(TextBox box, int limit, bool empty)
        {
            string value = box.Text?.Trim() ?? "";
            return CopperScreenGameLongplay.ValidText(value, limit, empty) ? value :
                throw new InvalidDataException("Review the gameplay text. Remove any API keys or control characters.");
        }
        static Button Button(string label) => new() { Content = label };
        static WrapPanel Row(params Control[] items)
        {
            var panel = new WrapPanel();
            foreach (var item in items) { item.Margin = new Thickness(0, 0, 6, 4); panel.Children.Add(item); }
            return panel;
        }
        static NumericUpDown Number(int min, int max, int value) => new() { Minimum = min, Maximum = max, Value = value, MinWidth = 76 };
        static TextBox Box(string label, string placeholder, int length)
        {
            var box = new TextBox { PlaceholderText = placeholder, MaxLength = length, TextWrapping = TextWrapping.Wrap, AcceptsReturn = true };
            AutomationProperties.SetName(box, label);
            return box;
        }
    }

    private sealed class LongplayFileLease(string path) : IDisposable
    {
        private FileStream? _file = new(path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        internal FileStream Detach()
        {
            var result = _file!;
            _file = null;
            return result;
        }
        public void Dispose() => _file?.Dispose();
    }
}
