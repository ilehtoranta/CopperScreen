using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;

namespace CopperScreen;

internal sealed partial class MainWindow
{
    private Task OpenGameLongplayAsync(Window owner)
    {
        var dialog = new Window
        {
            Title = "AI longplay", Width = 720, Height = 820, MinWidth = 390, MinHeight = 440,
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        var body = new StackPanel { Margin = new Thickness(18), Spacing = 9 };
        var setup = CreateSettingsGroupForm();
        var controls = CreateSettingsGroupForm();
        var status = SettingsNote("Choose a starting point. The active machine and your disks will not be changed. Keep checkpoints, .media folders and .origin files private.");
        var preview = new Image { IsVisible = false, MaxHeight = 285, Stretch = Stretch.Uniform };
#if COPPERPLAY_PROGRESS_GRAPH
        var assumedGoal = Box("Gameplay objective", "Play normally or append [route: fast score>=10000], [route: score], [route: bonuses] or [route: lives] for Direct recall.", 700);
#else
        var assumedGoal = Box("Gameplay objective", "Leave blank to discover the objective.", 700);
#endif
        var note = Box("Current gameplay note", "Optional: controls, current level, or a hint for the AI", 300);
        var videoCue = Box("Video start cue", "Optional: e.g. when the race countdown appears", 160);
        var guideCue = Box("Guide start cue", "Optional: e.g. when the first race starts", 160);
        var pick = Button("Select game media");
        var restore = Button("Open longplay checkpoint");
        var output = Button("Choose output folder");
        var fresh = new CheckBox { Content = "Boot selected game media in the private copy" };
        var consent = new CheckBox { Content = "Allow AI planning using my API key" };
        var videoNow = new CheckBox { Content = "Video from the starting point" };
        var guideNow = new CheckBox { Content = "Guide from the starting point" };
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
        var shareContext = new CheckBox { Content = "Include extra gameplay context in AI requests" };
        var verifiedTrials = new CheckBox { Content = "Try actions privately and keep only visually verified progress" };
        var episodes = new CheckBox { Content = "Explore the whole level privately with Luna during Play with AI" };
        string? episodeFile = null;
        string? learningFile = null;
        var direct = new CheckBox { Content = "Luna-direct (persistent controls, locks mode on first use)" };
#if COPPERPLAY_PROGRESS_GRAPH
        var semantic = new CheckBox { IsChecked = true, Content = "Recall observations and verified routes. Practice saves observations and shares comparison pictures." };
#else
        var semantic = new CheckBox { Content = "Recall observations from this starting state. Practice shares comparison pictures and saves observations." };
#endif
        var learn = new CheckBox { Content = "Learn navigation with Luna (forward-only performance)" };
        var practice = new CheckBox { Content = "Practice with private alternatives" };
        var cap = _recentSession.AiLongplayLimits;
        var renew = Button($"Authorize another estimated USD {cap.BudgetUsd:F2}");
        var trialNotes = SettingsNote("");
        var clearProbes = Button("Clear failed probes at this position");
        var milestoneMode = new CheckBox { Content = "Work toward visible gameplay milestones", IsChecked = true };
        var attemptNotes = Box("Previous attempt notes", "What did you try, what happened, and what should change?", LongplayContext.MaxAttempts);
        var verification = Box("Verification criterion", "Optional: visible evidence to check before proceeding", LongplayContext.MaxVerify);
        var labelView = Box("Guest view label", "e.g. Left route, inventory, or the result of an earlier move", LongplayContext.MaxLabel);
        var remember = Button("Remember current view");
        var clearViews = Button("Clear saved views");
        var confirmVerification = Button("I verified the criterion");
        var savedViews = SettingsNote("");
        bool waitingForVerification = false;

        CopperScreenAdfImage? disk = null;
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

        setup.Children.Add(SettingsNote("Continue the current game or boot your chosen media in a copy of the running Amiga profile. Use floppy, CD32, HDF or installed WHDLoad media. No fixed games or ROM lists."));
        setup.Children.Add(assumedGoal);
        setup.Children.Add(fresh);
        setup.Children.Add(Row(pick, restore));
        setup.Children.Add(Row(videoNow, guideNow));
        setup.Children.Add(output);
        setup.Children.Add(start);
        body.Children.Add(setup);
        body.Children.Add(status);
        body.Children.Add(preview);
        controls.Children.Add(note);
        controls.Children.Add(videoCue);
        controls.Children.Add(guideCue);
        controls.Children.Add(Row(markVideo, clearVideo, markGuide, clearGuide));
        var contextPanel = new StackPanel { Spacing = 6 };
        contextPanel.Children.Add(SettingsNote("Pan or navigate with manual controls and remember up to four named views. Record previous failures as notes you can copy to a retry. Only the live guest image is current; no automatic map stitching."));
        contextPanel.Children.Add(labelView);
        contextPanel.Children.Add(Row(remember, clearViews));
        contextPanel.Children.Add(savedViews);
        contextPanel.Children.Add(attemptNotes);
        contextPanel.Children.Add(verification);
        contextPanel.Children.Add(confirmVerification);
        contextPanel.Children.Add(shareContext);
        controls.Children.Add(new Expander { Header = "Gameplay context and verification", Content = contextPanel });
        controls.Children.Add(SettingsNote($"AI receives your objective, optional notes/cues, recent controls and the current guest image. If enabled above, it also receives attempt notes, the verification criterion, up to four saved views and the view before the last move. No ROMs, disks or state files. New runs use an estimated USD {cap.BudgetUsd:F2} limit. Luna-direct shares the previous and current images, objective and recent inputs. Direct and navigation use spending limits. Other modes allow up to {cap.MaxRequests} calls. AI cannot certify that a game is complete."));
        controls.Children.Add(consent);
        controls.Children.Add(verifiedTrials);
        controls.Children.Add(milestoneMode);
        controls.Children.Add(episodes);
        controls.Children.Add(direct);
        controls.Children.Add(semantic);
#if COPPERPLAY_PROGRESS_GRAPH
        var routes=Button("Progress tree");
        controls.Children.Add(routes);
#endif
        var priorObjective=Box("Verified starting objective","Optional exact objective of a previously verified performance",700);
#if COPPERPLAY_PROGRESS_GRAPH
        routes.Click+=async (_,_)=>await Work(async token=>
        {
            var current=game!;
            var folder=Path.GetDirectoryName(learningFile!)!;
            var model=await Task.Run(()=>current.ProgressTree(folder),token);
            var result=await new LongplayProgressWindow(model).ShowDialog<string?>(dialog);
            if(result!=null) SetStatus(result);
        });

#endif
        controls.Children.Add(priorObjective);
        practice.IsCheckedChanged+=(_,_)=>Refresh();
        semantic.IsCheckedChanged += (_,_)=>Refresh();
        direct.IsCheckedChanged += (_,_)=>Refresh();
        controls.Children.Add(learn);
        controls.Children.Add(practice);
        controls.Children.Add(renew);
        learn.IsCheckedChanged += (_,_)=>Refresh();
        renew.Click += async (_,_)=>await Work(_=>
        {
            game!.Budget.AttachLedger();
            game.Budget.Authorize(cap,game.Learning!=null ? cap.BudgetUsd : null);
            SaveCheckpoint();
            SetStatus("Renewed. Select Play with AI to continue.");
            return Task.CompletedTask;
        });
        controls.Children.Add(SettingsNote("Verified trials share recent observations and guest pictures, including a comparison without the final click. Milestones can also share measured pointer and motion estimates, two idle forecasts, one picture during a wait and a follow-up picture for checking stability. Planning and checking share the same limits. Available for floppy and CD32. Mark output starts manually."));
        controls.Children.Add(trialNotes);
        controls.Children.Add(clearProbes);
        controls.Children.Add(Row(auto, one, stop));
        controls.Children.Add(new Expander { Header = "Manual guest controls", Content = Row(kind, control, frames, x, y, apply, swap) });
        controls.Children.Add(Row(save, export));
        body.Children.Add(controls);
        body.Children.Add(close);
        dialog.Content = new ScrollViewer { Content = body };

        void Refresh()
        {
            setup.IsEnabled = game == null && active == null;
            assumedGoal.IsEnabled = selectedCheckpoint == null;
            videoNow.IsEnabled = guideNow.IsEnabled = selectedCheckpoint == null;
            pick.IsEnabled = fresh.IsChecked == true;
            bool validSource = fresh.IsChecked == true ? disk != null || cd != null || hardSource != null : _runtime != null;
            start.IsEnabled = directory != null && validSource &&
                (selectedCheckpoint != null || CopperScreenGameLongplay.ValidText(assumedGoal.Text ?? "", 700, true));
            start.Content = selectedCheckpoint is null ? "Create private run" : "Restore private run";
            controls.IsVisible = game != null;
            bool ready = active == null && game is { Faulted: false, Budget.Paused: false } && !savedAndStopped;
            bool canMove = ready && game!.HasRecordingRoom;
            bool verificationBlocked = waitingForVerification && shareContext.IsChecked == true &&
                verification.Text?.Trim() == game?.Context.Verify;
            auto.IsEnabled = one.IsEnabled = canMove && !verificationBlocked && consent.IsChecked == true && game!.Budget.CanRequest;
            shareContext.IsEnabled = attemptNotes.IsEnabled = verification.IsEnabled = labelView.IsEnabled = ready;
            remember.IsEnabled = ready && CopperScreenGameLongplay.ValidText(labelView.Text?.Trim() ?? "", LongplayContext.MaxLabel);
            clearViews.IsEnabled = ready && game!.Context.Views.Length > 0;
            confirmVerification.IsEnabled = ready && shareContext.IsChecked == true &&
                !string.IsNullOrWhiteSpace(verification.Text) &&
                (game!.Context.Verify != verification.Text.Trim() || !game.VerificationConfirmed);
            savedViews.Text = game?.Context.Views is { Length: > 0 } views
                ? string.Join("\n", views.Select(v => $"After move {v.Step}: {v.Label}")) : "No saved views.";
            consent.IsEnabled = ready;
            verifiedTrials.IsEnabled = ready && game!.SupportsTrials;
            milestoneMode.IsVisible = verifiedTrials.IsChecked == true;
            milestoneMode.IsEnabled = ready;
            episodes.IsVisible = verifiedTrials.IsChecked == true;
            episodes.IsEnabled = ready && game!.SupportsTrials;
            trialNotes.IsVisible = verifiedTrials.IsChecked == true;
            clearProbes.IsVisible = trialNotes.IsVisible && game?.TrialLimitReached == true;
            clearProbes.IsEnabled = ready;
            trialNotes.Text = game?.TrialMemory is { Count: > 0 } trials
                ? string.Join("\n", trials.TakeLast(3).Select(t => $"{t.Verdict}: {t.Evidence}")) : "No trials yet.";
            stop.IsEnabled = active != null;
            export.IsEnabled = ready && (game!.VideoStart < game.Steps.Count || game.GuideStart < game.Steps.Count);
            if (milestoneMode.IsChecked == true && game?.Milestones.Active is { } stage)
                trialNotes.Text = $"Milestone: {stage.Goal}\nEvidence needed: {stage.Proof}\n" + trialNotes.Text;
            save.IsEnabled = ready || savedAndStopped;
            save.Content = savedAndStopped ? "Resume paused run" : "Save and stop";
            markVideo.IsEnabled = clearVideo.IsEnabled = markGuide.IsEnabled = clearGuide.IsEnabled =
                note.IsEnabled = videoCue.IsEnabled = guideCue.IsEnabled = ready;
            apply.IsEnabled = canMove;
            swap.IsEnabled = canMove && game is { IsCd32: false };
            direct.IsEnabled=ready && game!.Learning==null && game.Direct==null && learn.IsChecked!=true;
            learn.IsEnabled=ready && game!.Learning==null && direct.IsChecked!=true;
#if COPPERPLAY_PROGRESS_GRAPH
            routes.IsEnabled=active==null && game is {SupportsTrials:true,Faulted:false};
#endif
            semantic.IsEnabled=direct.IsEnabled && direct.IsChecked==true;
            practice.IsEnabled=(learn.IsEnabled && learn.IsChecked==true || semantic.IsEnabled && semantic.IsChecked==true) && game!.SupportsTrials;
            priorObjective.IsVisible=semantic.IsChecked==true && direct.IsChecked==true;
            priorObjective.IsEnabled=semantic.IsEnabled && game?.Steps.Count==0;
            renew.IsVisible=game?.Budget.Paused==true;
            renew.IsEnabled=active==null && game?.Budget.State is {Uncertain:false} s &&
                (s.Outstanding==null || s.Pending!=null);
            if(learn.IsChecked==true || direct.IsChecked==true)
                apply.IsEnabled=swap.IsEnabled=verifiedTrials.IsEnabled=episodes.IsEnabled=false;
            close.IsEnabled = active == null;
        }

        void SetStatus(string detail)
        {
            if (game is not { } current) { status.Text = detail; return; }
            string Mark(int? start) => start is int n ? $"after move {n}" : "not marked";
            if(current.Budget.Paused) detail+=current.Budget.State is {Uncertain:true} or {Outstanding:not null,Pending:null}
                ? " Paused for reconciliation. No automatic retry." : " Reasoning paused. No further play until renewal.";
            status.Text = $"{detail}\nObjective: {current.Goal}\nMoves: {current.Steps.Count}; fields: {current.Fields}; AI calls: {current.Budget.Requests}; allocated USD {current.Budget.EstimatedUsd:F6} of {current.Budget.Ceiling:F2}. {current.Budget.Summary}\nVideo: {Mark(current.VideoStart)}. Guide: {Mark(current.GuideStart)}.";
        }

        void Present()
        {
            if (game is not { } current) return;
            using var png = new MemoryStream(current.Preview(), writable: false);
            var next = new Bitmap(png);
            preview.Source = next;
            bitmap?.Dispose();
            bitmap = next;
            preview.IsVisible = true;
        }

        void SaveCheckpoint() => persist?.Invoke();

        async Task Work(Func<CancellationToken, Task> work)
        {
            if (active != null) return;
            using var token = new CancellationTokenSource();
            active = token;
            Refresh();
            try { await work(token.Token); }
            catch (OperationCanceledException) { SetStatus("Paused. The last accepted move and any dispatched requests are kept."); }
            catch (Exception ex) when (ex is IOException or InvalidDataException or InvalidOperationException or ArgumentException or OverflowException or
                UnauthorizedAccessException or NotSupportedException or CopperScreenAiException or HttpRequestException or
                System.Text.Json.JsonException)
            { SetStatus(ex.Message); }
            finally { active = null; Refresh(); }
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
        consent.IsCheckedChanged += (_, _) => Refresh();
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
            SetStatus("Criterion confirmed by the player. AI remains paused until you continue.");
            return Task.CompletedTask;
        });
        pick.Click += async (_, _) => await Work(async _ =>
        {
            if (await Pick("Amiga game media",
                ["*.adf", "*.adz", "*.dms", "*.ipf", "*.scp", "*.gz", "*.hdf", "*.lha", "*.slave", "*.iso", "*.cue", "*.zip"]) is not { } path)
                return;
            bool optical = Path.GetExtension(path).ToLowerInvariant() is ".iso" or ".cue" or ".zip";
            if (optical && _runtime?.IsCd32 != true)
                throw new NotSupportedException("For an optical image, start a CD32 profile first. Choose a loose image for floppy games.");
            bool hard = !optical && (CopperScreenWhdLoadLaunch.IsGame(path) ||
                Path.GetExtension(path).Equals(".hdf", StringComparison.OrdinalIgnoreCase));
            if (!optical && !hard && CopperOsWorkspace.IsWorkspace(path))
                throw new NotSupportedException("Export an independent ADF before using a CopperOS workspace disk here.");
            var selected = optical || hard ? null : await Task.Run(() => CopperScreenDiskImageArchive.LoadDiskImage(path));
            (disk, cd, floppyPath, hardSource) = (selected, optical ? path : null, selected != null ? path : null, hard ? path : null);
            pick.Content = "Media selected: " + Path.GetFileName(path);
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
            string path = selectedCheckpoint ?? Path.Combine(directory, "Longplay-" + Guid.NewGuid().ToString("N") + ".game-longplay");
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
                if(created.Budget.State!=null) created.Budget.AttachLedger();
                if (resume != null) await Task.Run(() => created.RestoreJournal(resume.Journal.Steps, token, resume.Journal.Learning!=null && !resume.Journal.Practice && !created.Budget.Paused), token);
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
            direct.IsChecked=created.Direct!=null;
#if COPPERPLAY_PROGRESS_GRAPH
            semantic.IsChecked=resume==null || created.Knowledge!=null;
#else
            semantic.IsChecked=created.Knowledge!=null;
#endif
            practice.IsChecked=created.Knowledge?.Practice==true;
            if(created.Learning!=null)
            {
                learn.IsChecked=true;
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
            SetStatus(resume == null ? "Private run ready." : "Restored and paused. No AI request was sent.");
        });
        auto.Click += async (_, _) => await Play(true);
        one.Click += async (_, _) => await Play(false);
        stop.Click += (_, _) => active?.Cancel();
        close.Click += (_, _) => dialog.Close();
        save.Click += async (_, _) => await Work(_ =>
        {
            if (game == null) return Task.CompletedTask;
            if (savedAndStopped)
            {
                savedAndStopped = false;
                SetStatus("Ready. Use manual controls or allow AI planning and continue.");
                return Task.CompletedTask;
            }
            ReadGuidance(game);
            SaveCheckpoint();
            savedAndStopped = true;
            consent.IsChecked = false;
            SetStatus("Saved and stopped. Keep the .game-longplay checkpoint and its .media folder together and private.");
            return Task.CompletedTask;
        });
        export.Click += async (_, _) => await Work(async token =>
        {
            if (game is not { } current || directory == null) return;
            SetStatus("Verifying replay before exporting…");
            var exported = await Task.Run(() => current.Export(directory, token), token);
            SetStatus("Replay verified and saved: " + string.Join(", ", new[] { exported.Video, exported.Guide, exported.Replay }
                .Where(p => p != null).Select(p => Path.GetFileName(p))));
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
            ReadGuidance(game);
            if (video) game.VideoStart = index; else game.GuideStart = index;
            cuesOffered = false;
            SaveCheckpoint();
            SetStatus(clear ? "Output disabled." : "Marked the current frame. The next accepted move is included.");
            return Task.CompletedTask;
        });

        async Task Play(bool continuous) => await Work(async token =>
        {
            if (game is not { } current || consent.IsChecked != true) return;
            if (ReadAiKey(out var error) is not { } key) { SetStatus(error); return; }
            ReadGuidance(current);
            string vc = current.VideoCue, gc = current.GuideCue;
            var planner = new CopperScreenAiStartup(AiHttp.Value);
            if(direct.IsChecked==true)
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
                SetStatus($"Luna-direct. {result} Held [{string.Join(", ",current.Steps.LastOrDefault()?.Action.Held()??[])}]");
                return;
            }
            if(learn.IsChecked==true)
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
            if (verifiedTrials.IsChecked == true)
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
            x.IsEnabled = y.IsEnabled = k == "mouse";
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
