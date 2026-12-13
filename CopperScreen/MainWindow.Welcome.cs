using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;

namespace CopperScreen;

internal sealed partial class MainWindow
{
    private readonly CopperScreenRecentSession _recentSession;
    private Button _welcomeStart = null!, _welcomeRomButton = null!, _welcomeUseBundledRom = null!, _welcomeUseCopperOs = null!;
    private TextBlock _welcomeRom = null!, _welcomeMessage = null!;
    private Control _welcomeIdeRow = null!;
    private TextBlock _welcomeIde = null!;
    private StackPanel _welcomeRecent = null!;
    private ComboBox _welcomeModel = null!;
    private bool _updatingWelcomeModel;
    private bool _welcomeCopperOs;
    private Control _welcomeWorkspacePanel = null!, _welcomeHdfPanel = null!;
    private TextBlock _welcomeRequirements = null!, _welcomeHdf = null!;
    private ComboBox _welcomeWorkspaces = null!, _welcomeProfiles = null!;
    private TextBox _welcomeWorkspaceName = null!;
    private Button _welcomeCreateWorkspace = null!, _welcomeResumeWorkspace = null!, _welcomeSaveProfile = null!;
    private Button _welcomeLaunchLastWhdLoad = null!;
    private Button _cancelWhdLoad = null!;
    private Expander _welcomeNewWorkspace = null!;
    private Control _welcomeResumeControls = null!;

    private Border CreateIdlePanel()
    {
        _welcomeCopperOs = CopperScreenLaunchWorkflow.IsWorkspacePath(_settingsDraft.DriveDiskPaths[0], _recentSession.DataDirectory);
        var content = new StackPanel { Spacing = 16, MaxWidth = 570, Margin = new Thickness(32), HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Center };
        CreateWelcomeModelSelector();
        _welcomeRom = new TextBlock();
        AutomationProperties.SetName(_welcomeRom, "Selected ROM");
        _welcomeRomButton = CreatePanelButton("Choose ROM…", () => _ = PickRomAsync());
        _welcomeUseBundledRom = CreatePanelButton("Use built-in ROM", UseBundledRom);
        _welcomeUseCopperOs = CreatePanelButton("Use CopperOS", UseCopperOs);
        var setup = new StackPanel { Spacing = 10 };
        var modelLabel = new TextBlock { Text = "Amiga model", Foreground = CopperScreenAppearance.Text, FontWeight = FontWeight.SemiBold };
        AutomationProperties.SetLabeledBy(_welcomeModel, modelLabel);
        setup.Children.Add(modelLabel);
        setup.Children.Add(_welcomeModel);
        setup.Children.Add(new TextBlock { Text = "ROM", Foreground = CopperScreenAppearance.Text, FontWeight = FontWeight.SemiBold });
        setup.Children.Add(WithAction(_welcomeRom, _welcomeRomButton));
        setup.Children.Add(CommandGroup(_welcomeUseBundledRom, _welcomeUseCopperOs,
            CreatePanelButton("Scan ROM folder…", () => _ = ScanRomFolderAsync())));
        _welcomeIde = new TextBlock { Foreground = MutedText, TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(_welcomeIde, "A600 IDE master");
        _welcomeIdeRow = WithAction(_welcomeIde, CreatePanelButton("IDE disk…", () =>
        {
            ShowSettingsWindow();
            SelectSettingsPage(3);
            _storageTabs.SelectedIndex = 1;
        }));
        setup.Children.Add(_welcomeIdeRow);
        _welcomeRequirements = new TextBlock { Foreground = MutedText, FontSize = 13, TextWrapping = TextWrapping.Wrap };
        AutomationProperties.SetName(_welcomeRequirements, "ROM requirements");
        setup.Children.Add(_welcomeRequirements);
        _welcomeHdf = new TextBlock();
        AutomationProperties.SetName(_welcomeHdf, "CopperOS HDF selection");
        var hdfPanel = new StackPanel { Spacing = 8 };
        hdfPanel.Children.Add(new TextBlock { Text = "CopperOS hard disk", Foreground = CopperScreenAppearance.Text, FontWeight = FontWeight.SemiBold });
        _welcomeHdf.Foreground = MutedText;
        _welcomeHdf.TextTrimming = TextTrimming.CharacterEllipsis;
        hdfPanel.Children.Add(_welcomeHdf);
        _welcomeHdfPanel = hdfPanel;
        setup.Children.Add(hdfPanel);
        _welcomeWorkspacePanel = CreateWelcomeWorkspacePanel();
        setup.Children.Add(_welcomeWorkspacePanel);
        content.Children.Add(new Border { Background = Surface, CornerRadius = new CornerRadius(12), Padding = new Thickness(22), Height = 300, Child = new ScrollViewer { Content = setup, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled } });
        _welcomeMessage = new TextBlock { Foreground = MutedText, TextWrapping = TextWrapping.Wrap, FontSize = 13 };
        AutomationProperties.SetName(_welcomeMessage, "Startup guidance");
        var guidance = new ScrollViewer
        {
            Content = _welcomeMessage, MaxHeight = 64, IsVisible = false,
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled
        };
        _welcomeMessage.PropertyChanged += (_, args) =>
        {
            if (args.Property == TextBlock.TextProperty) guidance.IsVisible = !string.IsNullOrWhiteSpace(_welcomeMessage.Text);
        };
        content.Children.Add(guidance);
        _welcomeStart = CreatePanelButton("Start Amiga", () => _ = StartRuntimeFromSettingsAsync());
        MakePrimary(_welcomeStart);
        _welcomeStart.Padding = new Thickness(24, 10);
        _cancelWhdLoad = CreatePanelButton("Cancel launch", () => CancelWhdLoadPreparation());
        _cancelWhdLoad.IsVisible = false;
        var customise = CreatePanelButton("Configure Amiga…", ShowSettingsWindow);
        customise.Background = Brushes.Transparent;
        customise.BorderBrush = QuietBorder;
        var diskManager = CreatePanelButton("Disk Image Manager…", () => _ = ShowDiskImageManagerAsync());
        diskManager.Background = Brushes.Transparent;
        diskManager.BorderBrush = QuietBorder;
        var whdLoad = CreatePanelButton("Open WHDLoad…", () => _ = OpenWhdLoadAsync());
        whdLoad.Background = Brushes.Transparent;
        whdLoad.BorderBrush = QuietBorder;
        _welcomeLaunchLastWhdLoad = CreatePanelButton("Launch last WHDLoad game", () => _ = LaunchLastWhdLoadAsync());
        _welcomeLaunchLastWhdLoad.Background = Brushes.Transparent;
        _welcomeLaunchLastWhdLoad.BorderBrush = QuietBorder;
        content.Children.Add(new WrapPanel
        {
            ItemSpacing = 6,
            LineSpacing = 6,
            Children = { _welcomeStart, _cancelWhdLoad, customise, diskManager }
        });
        content.Children.Add(CreateGameLauncher(whdLoad, _welcomeLaunchLastWhdLoad));
        _welcomeProfiles = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch };
        AutomationProperties.SetName(_welcomeProfiles, "Saved launch profiles");
        var load = CreatePanelButton("Load profile", LoadWelcomeProfile);
        _welcomeSaveProfile = CreatePanelButton("Save launch profile", () =>
        {
            SaveCurrentProfile(); RefreshWelcomeProfiles();
            if (_settingsStartupError == null) _welcomeMessage.Text = "Launch profile saved. Select it under Saved launch profiles and choose Load profile to use it again.";
        });
        var profilesPanel = new StackPanel { Spacing = 8 };
        profilesPanel.Children.Add(SettingsNote("Save a profile to keep several setups. Loading a profile restores its ROM, disks and write settings."));
        profilesPanel.Children.Add(_welcomeProfiles);
        profilesPanel.Children.Add(CommandGroup(load, _welcomeSaveProfile));
        content.Children.Add(new Expander { Header = "Saved launch profiles", Content = profilesPanel, HorizontalAlignment = HorizontalAlignment.Stretch });
        RefreshWelcomeProfiles();
        _welcomeRecent = new StackPanel { Spacing = 6 };
        RefreshWelcomeRecentDisks();
        content.Children.Add(_welcomeRecent);
        return new Border { Background = CopperScreenAppearance.Background, Child = new ScrollViewer { Name = "LauncherScroll", Content = content, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled }, MaxHeight = 720, IsVisible = _runtime == null };
    }

    private void UpdateWelcomeStatus(bool valid, string error)
    {
        if (_welcomeStart == null || _runtime != null) return;
        RefreshWelcomeModel();
        var minimal = _settingsDraft.KickstartSource == CopperScreenKickstartSource.MinimalDiskBoot;
        var copperStart = _settingsDraft.KickstartSource == CopperScreenKickstartSource.CopperStart;
        var hdf = copperStart && _settingsDraft.HardDrives.Count > 0;
        _welcomeCopperOs = copperStart && CopperOsWorkspace.IsWorkspace(_settingsDraft.DriveDiskPaths[0]);
        _welcomeWorkspacePanel.IsVisible = _welcomeCopperOs;
        _welcomeHdfPanel.IsVisible = hdf;
        _welcomeIdeRow.IsVisible = _settingsDraft.Chipset.A600;
        _welcomeIdeRow.IsEnabled = !_settingsVisible && !_applyingSettings;
        if (_welcomeIdeRow.IsVisible)
        {
            var master = _settingsDraft.HardDrives.FirstOrDefault(d => d.Unit == 0);
            _welcomeIde.Text = master == null ? "No IDE disk · attach one for an A600HD"
                : $"IDE 0 · {(master.ReadOnly ? "Read-only" : "Writable")} · {Path.GetFileName(master.Path)}";
            ToolTip.SetTip(_welcomeIde, master?.Path);
        }
        if (_welcomeRecent != null) _welcomeRecent.IsVisible = _recentSession.RecentDisks.Count > 0 && !_welcomeCopperOs && !hdf;
        _welcomeHdf.Text = _settingsDraft.HardDrives.FirstOrDefault() is { } hardfile
            ? Path.GetFileName(hardfile.Path) + (hardfile.ReadOnly ? " · read-only" : " · changes saved between sessions")
            : "No personal hard disk available";
        ToolTip.SetTip(_welcomeHdf, _settingsDraft.HardDrives.FirstOrDefault()?.Path);
        var rom = minimal ? null : _kickstartRomBox.Text;
        _welcomeRom.Text = minimal && CopperScreenBundledMiniRom.Included ? "CopperStart Mini (built in)"
            : hdf ? "CopperStart ROM"
            : string.IsNullOrWhiteSpace(rom) ? "No ROM selected" : Path.GetFileName(rom);
        ToolTip.SetTip(_welcomeRom, rom);
        _welcomeRequirements.Text = minimal && CopperScreenBundledMiniRom.Included
            ? "Mini boots floppy disks. For Workbench or a game that needs AmigaOS, choose an original Kickstart ROM."
            : CopperScreenLaunchWorkflow.RomGuidance(_settingsDraft);
        _welcomeRequirements.IsVisible = minimal || copperStart || string.IsNullOrWhiteSpace(rom);
        var disk = _setupDiskBox.Text;
        var workspaceReady = !_welcomeCopperOs || CopperOsWorkspace.IsWorkspace(disk);
        _welcomeStart.IsEnabled = valid && workspaceReady && !_settingsVisible && !_applyingSettings;
        RefreshLastWhdLoadButton();
        _welcomeStart.Content = _applyingSettings ? "Starting…" : (_welcomeCopperOs || hdf) ? "Start CopperOS" : copperStart ? "Start CopperStart" : "Start Amiga";
        _welcomeRomButton.IsEnabled = !_settingsVisible && !_applyingSettings;
        _welcomeUseBundledRom.IsVisible = !_settingsDraft.Chipset.A600 && CopperScreenBundledMiniRom.Included && !minimal;
        _welcomeUseCopperOs.IsVisible = !_settingsDraft.Chipset.A600 && CopperScreenBootMethods.CopperStartEnabled && !copperStart;
        _welcomeUseBundledRom.IsEnabled = _welcomeUseCopperOs.IsEnabled = _welcomeModel.IsEnabled = !_settingsVisible && !_applyingSettings;
        _welcomeHdfPanel.IsEnabled = !_settingsVisible && !_applyingSettings;
        if (_welcomeCreateWorkspace != null)
        {
            _welcomeCreateWorkspace.IsEnabled = _welcomeResumeWorkspace.IsEnabled = _welcomeWorkspaces.IsEnabled = _welcomeWorkspaceName.IsEnabled = !_settingsVisible && !_applyingSettings;
            _welcomeSaveProfile.IsEnabled = valid && workspaceReady && !_settingsVisible && !_applyingSettings;
        }
        _welcomeMessage.Text = _settingsStartupError ?? (_welcomeCopperOs && valid
            ? workspaceReady ? "" : "Create a workspace or select one and choose Resume workspace."
            : hdf ? valid ? _settingsDraft.Chipset.DisplayChip == DisplayChipModel.AgaLisa ? "Startup takes about 25 seconds." : "" : error
            : copperStart ? valid ? "Experimental CopperStart boot" : error
            : minimal ? valid ? "" : error
            : valid || string.IsNullOrWhiteSpace(rom) ? "" : error);
        _welcomeMessage.Foreground = _settingsStartupError != null || (!valid && (minimal ? !string.IsNullOrWhiteSpace(disk) : !string.IsNullOrWhiteSpace(rom))) ? new SolidColorBrush(Color.Parse("#FFBCAC")) : MutedText;
    }

    private Control CreateWelcomeWorkspacePanel()
    {
        var panel = new StackPanel { Spacing = 10 };
        panel.Children.Add(SettingsNote("Create a private workspace from the qualified system image, or resume your saved files and settings. The original image stays unchanged."));
        panel.Children.Add(new Expander { Header = "Preview requirements and keeping your files", HorizontalAlignment = HorizontalAlignment.Stretch,
            Content = SettingsNote(CopperScreenLaunchWorkflow.CopperOsGuidance + "\nPair: " + CopperOsWorkspace.BundledSeed.PairId + "\nROM: " + CopperScreenCopperStartRom.Version) });
        _welcomeWorkspaceName = new TextBox { Text = "personal", PlaceholderText = "Workspace name" };
        AutomationProperties.SetName(_welcomeWorkspaceName, "New CopperOS workspace name");
        _welcomeCreateWorkspace = CreatePanelButton("Create workspace…", () => _ = CreateWelcomeWorkspaceAsync());
        var create = new StackPanel { Spacing = 8 };
        create.Children.Add(SettingsNote("New workspace name (letters, numbers, '-' or '_')"));
        create.Children.Add(_welcomeWorkspaceName);
        create.Children.Add(_welcomeCreateWorkspace);
        create.Children.Add(CreatePanelButton("Import workspace backup…", () => _ = ImportWorkspaceBackupAsync()));
        _welcomeNewWorkspace = new Expander { Header = "Create a new workspace", Content = create, HorizontalAlignment = HorizontalAlignment.Stretch };
        panel.Children.Add(_welcomeNewWorkspace);
        _welcomeWorkspaces = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch };
        AutomationProperties.SetName(_welcomeWorkspaces, "CopperOS workspaces");
        _welcomeResumeWorkspace = CreatePanelButton("Resume workspace", ResumeWelcomeWorkspace);
        var resume = new StackPanel { Spacing = 8 };
        resume.Children.Add(_welcomeWorkspaces);
        resume.Children.Add(_welcomeResumeWorkspace);
        var recovery = new StackPanel { Spacing = 8 };
        recovery.Children.Add(SettingsNote("Export a saved image or its previous checkpoint before repair. Import backups into a new workspace. Uninstalling removes app data."));
        recovery.Children.Add(CreatePanelButton("Export saved workspace…", () => _ = ExportWorkspaceBackupAsync(saved: true)));
        recovery.Children.Add(CreatePanelButton("Export previous checkpoint…", () => _ = ExportWorkspaceBackupAsync(saved: true, previous: true)));
        recovery.Children.Add(CreatePanelButton("Recover previous checkpoint…", () => _ = RecoverWorkspaceAsync()));
        resume.Children.Add(new Expander { Header = "Back up or recover a workspace", Content = recovery, HorizontalAlignment = HorizontalAlignment.Stretch });
        _welcomeResumeControls = resume;
        panel.Children.Add(resume);
        RefreshWelcomeWorkspaces();
        return panel;
    }

    private void RefreshWelcomeWorkspaces()
    {
        if (_welcomeWorkspaces == null) return;
        try
        {
            var selected = _welcomeWorkspaces.SelectedItem as string;
            var names = CopperScreenLaunchWorkflow.Workspaces(_recentSession.DataDirectory);
            _welcomeWorkspaces.ItemsSource = names;
            _welcomeWorkspaces.SelectedItem = names.FirstOrDefault(n => n == selected) ?? names.FirstOrDefault();
            _welcomeResumeControls.IsVisible = names.Length > 0;
            _welcomeNewWorkspace.IsExpanded = names.Length == 0;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException)
        { if (_settingsStatus != null) SetSettingsError("Could not list workspaces: " + ex.Message + " Check your app-data permissions."); }
    }

    private async Task CreateWelcomeWorkspaceAsync()
    {
        try
        {
            var draft = ReadSettingsDraft();
            _ = CopperScreenCopperStartRom.Read(draft.KickstartRomPath);
            var id = _welcomeWorkspaceName.Text?.Trim() ?? "";
            CopperOsWorkspace.ValidateId(id);
            if (CopperScreenLaunchWorkflow.Workspaces(_recentSession.DataDirectory).Contains(id, StringComparer.OrdinalIgnoreCase))
                throw new InvalidOperationException("That workspace already exists. Choose Resume workspace, or use a new name. Your files have not been replaced.");
            var seed = CopperScreenLaunchWorkflow.DiagnosticSeed(AppContext.BaseDirectory);
            if (seed == null)
            {
                var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
                {
                    Title = "Choose qualified CopperOS system image (original is preserved)", AllowMultiple = false,
                    FileTypeFilter = [new FilePickerFileType("CopperOS system image") { Patterns = ["*.adf", "*.gz"] }]
                });
                seed = files.FirstOrDefault()?.TryGetLocalPath();
                if (seed == null) return;
            }
            SetWelcomeDraft(CopperScreenLaunchWorkflow.Workspace(draft, _recentSession.DataDirectory, id, seed));
            RememberCurrentSession(); RefreshWelcomeWorkspaces();
            _welcomeWorkspaces.SelectedItem = id;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or NotSupportedException or System.Text.Json.JsonException)
        { SetSettingsError(ex.Message + " Choose the qualified pair, or resume another workspace. Existing work is preserved."); }
    }

    private void ResumeWelcomeWorkspace()
    {
        try
        {
            if (_welcomeWorkspaces.SelectedItem is not string id) throw new InvalidOperationException("Create a workspace first, or select an existing workspace.");
            SetWelcomeDraft(CopperScreenLaunchWorkflow.Workspace(ReadSettingsDraft(), _recentSession.DataDirectory, id, null));
            RememberCurrentSession();
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or NotSupportedException or System.Text.Json.JsonException)
        { SetSettingsError(ex.Message + " Keep the workspace files before repair; choose another workspace to continue."); }
    }

    private void SetWelcomeDraft(CopperScreenSettingsDraft draft)
    {
        ClearSettingsStartupError();
        _settingsDraft = draft;
        _committedSettings = draft.Clone();
        _latestState = CreateIdleState(draft);
        RefreshSettingsUi(); UpdateSettingsStatus(); UpdateToolbarStatus();
    }

    private void RefreshWelcomeProfiles()
    {
        var profiles = CopperScreenProfileStore.ListProfiles(AppContext.BaseDirectory, out var error, _recentSession.DataDirectory);
        _welcomeProfiles.ItemsSource = profiles.Where(p => p.IsAvailable).ToArray();
        _welcomeProfiles.SelectedIndex = profiles.Count > 0 ? 0 : -1;
        if (error != null && _settingsStatus != null) SetSettingsError(error);
    }

    private void LoadWelcomeProfile()
    {
        if (_welcomeProfiles.SelectedItem is not CopperScreenProfileSummary profile) return;
        if (!CopperScreenProfile.TryLoad(profile.Path, AppContext.BaseDirectory, out var loaded, out var error, _recentSession.DataDirectory))
        { SetSettingsError(error ?? "Could not load profile. Choose another profile."); return; }
        var draft = CopperScreenSettingsDraft.FromProfile(loaded);
        draft.Engine = CopperScreenEngine.Lightweight;
        _welcomeCopperOs = CopperScreenLaunchWorkflow.IsWorkspacePath(draft.DriveDiskPaths[0], _recentSession.DataDirectory);
        SetWelcomeDraft(draft);
    }

    private void RememberCurrentSession()
    {
        if (_runtime != null && _playingGame != null) RememberGame(_playingGame);
        if (_whdLoadLaunch != null)
        {
            _recentSession.Save(null, _outputVolume, _outputMuted);
            return;
        }
        var machine = _committedSettings.Clone();
        var options = machine.ToStartupOptions(AppContext.BaseDirectory);
        if (machine.KickstartSource != CopperScreenKickstartSource.MinimalDiskBoot)
            machine.KickstartRomPath = options.KickstartRomPath;
        for (var i = machine.DriveDiskPaths.Length - 1; i >= 0; i--)
        {
            machine.DriveDiskPaths[i] = options.DriveDiskPaths[i];
            _recentSession.RememberDisk(machine.DriveDiskPaths[i]);
        }
        _recentSession.Save(machine, _outputVolume, _outputMuted, AppContext.BaseDirectory);
        if (_recentSession.LastError is { } error) SetSettingsError(error);
    }

    private void RefreshWelcomeRecentDisks()
    {
        _welcomeRecent.Children.Clear();
        _welcomeRecent.IsVisible = _recentSession.RecentDisks.Count > 0 && !_welcomeCopperOs && CopperScreenLaunchWorkflow.StartChoice(_settingsDraft) != 3;
        if (!_welcomeRecent.IsVisible) return;
        _welcomeRecent.Children.Add(SectionLabel("Recent disks"));
        AddRecentDiskButtons(_welcomeRecent, 3, () => { });
    }

    private void AddRecentDiskButtons(StackPanel panel, int maximum, Action beforeInsert)
    {
        var count = 0;
        foreach (var path in _recentSession.RecentDisks)
        {
            if (CopperScreenLaunchWorkflow.IsWorkspacePath(path, _recentSession.DataDirectory)) continue;
            if (!CopperScreenDiskImageArchive.DiskPathExists(path)) continue;
            var button = CreatePanelButton(Path.GetFileName(path), () => { beforeInsert(); _ = InsertDriveDiskAsync(0, path); });
            button.Content = new TextBlock { Text = Path.GetFileName(path), TextTrimming = TextTrimming.CharacterEllipsis };
            button.HorizontalAlignment = HorizontalAlignment.Stretch;
            button.HorizontalContentAlignment = HorizontalAlignment.Left;
            button.Background = Brushes.Transparent;
            button.BorderThickness = new Thickness(0);
            ToolTip.SetTip(button, path);
            panel.Children.Add(button);
            if (++count == maximum) break;
        }
        if (count == 0) panel.Children.Add(new TextBlock { Text = "No recent disks available. Use Browse to choose a disk.", Foreground = MutedText, TextWrapping = TextWrapping.Wrap });
    }

    internal static bool IsSupportedDiskDrop(string? path) => path != null && (CopperScreenAdfImage.IsSupported(path) || Path.GetExtension(path).Equals(".zip", StringComparison.OrdinalIgnoreCase));

    private void ConfigureDiskDrop(Control target, int index, bool bootWhenIdle = false)
    {
        DragDrop.SetAllowDrop(target, true);
        target.AddHandler(DragDrop.DragOverEvent, (_, args) =>
        {
            var files = args.DataTransfer.TryGetFiles()?.ToArray();
            var launch = bootWhenIdle && _runtime == null;
            var supported = launch
                ? files is { Length: > 0 and <= 256 } && files.All(f => f.TryGetLocalPath() is { } p && CopperScreenLaunchMedia.Supports(p))
                : files is { Length: 1 } && !_welcomeCopperOs && CopperScreenLaunchWorkflow.StartChoice(_settingsDraft) != 3 &&
                    IsSupportedDiskDrop(files[0].TryGetLocalPath());
            args.DragEffects = !_settingsVisible && !_applyingSettings && supported ? DragDropEffects.Copy : DragDropEffects.None;
            args.Handled = true;
        });
        target.AddHandler(DragDrop.DropEvent, async (_, args) =>
        {
            args.Handled = true;
            if (_settingsVisible || _applyingSettings) return;
            var files = args.DataTransfer.TryGetFiles()?.ToArray();
            if (bootWhenIdle && _runtime == null)
            {
                if (files is { Length: > 0 } && files.All(f => f.TryGetLocalPath() != null))
                    await LaunchGameAsync(files.Select(f => f.TryGetLocalPath()!).ToArray());
                return;
            }
            var path = files is { Length: 1 } ? files[0].TryGetLocalPath() : null;
            if (_welcomeCopperOs || CopperScreenLaunchWorkflow.StartChoice(_settingsDraft) == 3 || !IsSupportedDiskDrop(path)) return;
            try
            {
                ReleaseInteractiveInput();
                if (!await TryAssignArchiveDiskSetAsync(path!)) await InsertDriveDiskAsync(index, path!);
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or NotSupportedException)
            { ShowDiskFeedback(ex.Message, false); }
        });
    }
}
