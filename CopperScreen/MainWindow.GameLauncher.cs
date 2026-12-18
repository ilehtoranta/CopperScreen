using System.Text.Json;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;

namespace CopperScreen;

internal sealed partial class MainWindow
{
    private CopperScreenGameLibrary Library => new(_recentSession.DataDirectory);
    private CopperScreenGameEntry? _playingGame;
    private string?[]? _gameBootDisks;
    private ComboBox _recentGames = null!;
    private bool _openingGame;

    private Control CreateGameLauncher(Button whdLoad, Button lastWhdLoad)
    {
        _recentGames = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch, MinWidth = 140 };
        AutomationProperties.SetName(_recentGames, "Recently played games");
        void OpenRecent(bool review)
        {
            if (_recentGames.SelectedItem is CopperScreenGameEntry entry)
                _ = LaunchGameCoreAsync([entry.Source], entry, review);
        }
        var play = CreatePanelButton("Play again", () => OpenRecent(false));
        var review = CreatePanelButton("Review game…", () => OpenRecent(true));
        var recent = new Grid
        {
            ColumnDefinitions = new("*,Auto,Auto"), ColumnSpacing = 8,
            Children = { _recentGames, review, play }
        };
        Grid.SetColumn(review, 1);
        Grid.SetColumn(play, 2);
        _recentGames.VerticalAlignment = VerticalAlignment.Center;
        var history = new StackPanel
        {
            Spacing = 5, Margin = new Thickness(0, 4, 0, 0),
            Children = { SettingsNote("Recently played"), recent }
        };
        void UpdateSelection()
        {
            var entry = _recentGames.SelectedItem as CopperScreenGameEntry;
            history.IsVisible = _recentGames.ItemCount > 0;
            play.IsEnabled = review.IsEnabled = entry != null;
            ToolTip.SetTip(_recentGames, entry == null ? null : string.Join(Environment.NewLine, entry.Media.Items));
        }
        _recentGames.SelectionChanged += (_, _) => UpdateSelection();
        RefreshRecentGames();
        UpdateSelection();
        var open = CreatePanelButton("Open game or setup…", () => _ = ChooseGameAsync());
        var actions = new WrapPanel
        {
            ItemSpacing = 6, LineSpacing = 6, Children = { open, whdLoad, lastWhdLoad }
        };
        var body = new StackPanel
        {
            Spacing = 8,
            Children =
            {
                new TextBlock { Text = "Games and setups", Foreground = CopperScreenAppearance.Text, FontWeight = FontWeight.SemiBold },
                SettingsNote("Drop disks, a CD, a WHDLoad game or a UAE setup here to start. Drop a disk on a drive to insert it without starting the Amiga."),
                actions, history
            }
        };
        return new Border
        {
            Background = Surface, CornerRadius = new CornerRadius(12),
            Padding = new Thickness(22, 16), Child = body
        };
    }

    private void RefreshRecentGames()
    {
        try
        {
            var entries = Library.Recent().ToArray();
            _recentGames.ItemsSource = entries;
            _recentGames.SelectedIndex = entries.Length == 0 ? -1 : 0;
        }
        catch (Exception ex) when (LaunchError(ex)) { SetSettingsError(ex.Message); }
    }

    private async Task ChooseGameAsync()
    {
        var files = await StorageProvider.OpenFilePickerAsync(new()
        {
            Title = "Open a game, disk set or setup", AllowMultiple = true,
            FileTypeFilter = [new("Games and setups")
            {
                Patterns = ["*.adf", "*.adz", "*.gz", "*.dms", "*.ipf", "*.scp", "*.zip", "*.cue", "*.iso",
                    "*.lha", "*.slave", "*.uae", "*.fs-uae"]
            }, FilePickerFileTypes.All]
        });
        if (files.Count > 0 && files.All(f => f.TryGetLocalPath() != null))
            await LaunchGameAsync(files.Select(f => f.TryGetLocalPath()!).ToArray());
    }

    private static bool LaunchError(Exception ex) => ex is IOException or InvalidOperationException or
        UnauthorizedAccessException or InvalidDataException or ArgumentException or NotSupportedException or
        JsonException or KeyNotFoundException or FormatException or OverflowException;

    private void RememberGame(CopperScreenGameEntry entry)
    {
        if (!ReferenceEquals(entry, _playingGame))
            _gameBootDisks = entry.Media.Kind == CopperScreenLaunchKind.Floppy
                ? (string?[])_committedSettings.DriveDiskPaths.Clone() : null;
        _playingGame = entry;
        _navigationDiskPath = null;
        try
        {
            var draft = _committedSettings.Clone();
            draft.Input = _inputOptions;
            if (_gameBootDisks is { } boot)
            {
                // A swap or a restored slot may have changed several drives.
                // Keep the launch order, without transferring write permission.
                for (var i = 0; i < draft.FloppyDriveCount; i++)
                {
                    if (draft.DriveDiskPaths[i] == boot[i]) continue;
                    draft.DriveDiskPaths[i] = boot[i];
                    draft.DriveWriteProtected[i] = true;
                }
            }
            Library.Remember(entry, draft);
        }
        catch (Exception ex) when (LaunchError(ex))
        { ShowDiskFeedback("Could not save this game's launch settings. " + ex.Message, false); }
    }

    private async Task ScanRomFolderAsync()
    {
        var folders = await StorageProvider.OpenFolderPickerAsync(new() { Title = "Find Kickstart and CD32 ROMs" });
        if (folders.FirstOrDefault()?.TryGetLocalPath() is not { } folder) return;
        try
        {
            _welcomeMessage.Text = "Checking ROMs…";
            var index = await Task.Run(() => CopperScreenRomLibrary.Scan(folder));
            index.Save(_recentSession.DataDirectory);
            var machine = CopperScreenMachinePresets.Identify(_settingsDraft);
            var dialog = CreateCd32Dialog("ROM library");
            var list = new ListBox { ItemsSource = index.Images, MaxHeight = 230, SelectedItem = index.Images.FirstOrDefault(x => x.Fits(machine)) };
            var note = SettingsNote($"{index.Images.Length} supported ROMs found. Select a Kickstart for {CopperScreenMachinePresets.Label(machine)}. The CD32 launcher uses indexed CD32 ROMs.");
            var details = SettingsNote("");
            var choose = CreatePanelButton("Use ROM", () =>
            {
                if (list.SelectedItem is CopperScreenRomEntry image && (image.IsCopperStart || image.Fits(machine))) dialog.Close(image);
            });
            void Describe()
            {
                var image = list.SelectedItem as CopperScreenRomEntry;
                choose.IsEnabled = image?.IsCopperStart == true || image?.Fits(machine) == true;
                details.Text = image == null ? "" : image.Path + (image.IsCopperStart
                    ? "\nUses " + CopperScreenMachinePresets.Label(image.PreferredModel(machine)) + " PAL."
                    : image.Fits(machine) ? "" : "\nThis image is for a different configuration.");
            }
            list.SelectionChanged += (_, _) => Describe();
            Describe();
            dialog.Content = new StackPanel
            {
                Margin = new Thickness(22), Spacing = 10,
                Children = { note, list, details, new ScrollViewer { MaxHeight = 125, Content = SettingsNote(string.Join("\n", index.Warnings)) },
                    CommandGroup(choose, CreatePanelButton("Done", () => dialog.Close(null))) }
            };
            var selected = await dialog.ShowDialog<CopperScreenRomEntry?>(this);
            if (selected != null)
            {
                if (selected.IsCopperStart) SelectOriginalRom(selected.Path);
                else
                {
                    var draft = _settingsDraft.Clone();
                    SelectNativeRom(draft, selected);
                    SetWelcomeDraft(draft);
                }
            }
            _welcomeMessage.Text = $"Indexed {index.Images.Length} ROMs from {folder}.";
        }
        catch (Exception ex) when (LaunchError(ex)) { SetSettingsError(ex.Message); }
    }

    private static void SelectNativeRom(CopperScreenSettingsDraft draft, CopperScreenRomEntry rom)
    {
        draft.KickstartSource = CopperScreenKickstartSource.KickstartRom;
        draft.KickstartRomPath = rom.Path;
        draft.RomVersion = rom.Version;
    }

    private Task LaunchGameAsync(string[] paths) => LaunchGameCoreAsync(paths, null, false);

    private async Task LaunchGameCoreAsync(string[] paths, CopperScreenGameEntry? recent, bool review)
    {
        if (_runtime != null || _openingGame || _applyingSettings || _settingsVisible || paths.Length == 0) return;
        _openingGame = true;
        try
        {
            // The original drop may have moved. A recent entry retains the
            // complete ordered set and can be repaired before the machine starts.
            var media = recent?.Media ?? await Task.Run(() => CopperScreenLaunchMedia.Inspect(paths));
            if (_runtime != null || _applyingSettings || _settingsVisible) return;
            if (media.Kind == CopperScreenLaunchKind.Configuration)
            {
                await ImportConfigurationAsync(media.Items[0]);
                return;
            }
            if (media.Kind == CopperScreenLaunchKind.CompactDisc && media.Items.Length > 1)
            {
                var selected = await SelectDiscAsync(media.Items);
                if (selected == null) return;
                media = new(media.Kind, [selected]);
            }
            var source = recent?.Source ?? (paths.Length == 1 && media.Kind == CopperScreenLaunchKind.Floppy
                ? CopperScreenDiskImageArchive.NormalizeDiskPath(paths[0]) : media.Items[0]);
            var library = Library;
            if (recent == null && media is { Kind: CopperScreenLaunchKind.Floppy, Items.Length: 1 })
            {
                var games = await Task.Run(() => library.GamesStartingWith(media.Items[0]));
                if (_runtime != null || _applyingSettings || _settingsVisible) return;
                if (games.Length > 1)
                {
                    recent = await SelectBootGameAsync(games, source, media);
                    if (recent == null) return;
                }
                else if (games.Length == 1) recent = games[0];
            }
            var saved = await Task.Run(() => recent != null ? library.FindSaved(recent)
                : media.Kind == CopperScreenLaunchKind.Floppy ? library.FindFloppySet(media.Items) : library.Find(source));
            if (_runtime != null || _applyingSettings || _settingsVisible) return;
            var recalled = saved?.Entry;
            if (recalled != null) source = recalled.Source;
            var input = saved?.Settings.Input;
            if (input != null)
                input = CopperScreenGamepadInput.Reconnect(input, _inputOptions.ControllerProfiles
                    .Where(p => p.Kind == CopperScreenControllerKind.Gamepad && IsGamepadProfileConnected(p)).ToArray());
            if (media.Kind == CopperScreenLaunchKind.WhdLoad)
            {
                var setup = recalled?.WhdLoad;
                await OpenWhdLoadAsync(source, !review && File.Exists(source) && setup != null &&
                    CopperScreenWhdLoadLaunch.MissingFiles(setup).Length == 0, setup, input);
                return;
            }
            if (media.Kind == CopperScreenLaunchKind.CompactDisc)
            {
                await OpenCd32LauncherAsync(recalled?.Cd32?.DiscPath ?? source, recalled?.Cd32, input, review, recalled?.Source);
                return;
            }

            CopperScreenSettingsDraft draft;
            if (recalled?.Media.Kind == CopperScreenLaunchKind.Floppy && saved != null)
            {
                media = recalled.Media;
                draft = CopperScreenBundledCopperOs.RefreshOwnedFloppyRom(saved.Value.Settings, _recentSession.DataDirectory);
                if (input != null) draft.Input = input;
                var firmwareMissing = draft.KickstartSource == CopperScreenKickstartSource.MinimalDiskBoot
                    ? !CopperScreenBundledMiniRom.Included
                    : !CopperScreenDiskImageArchive.DiskPathExists(draft.KickstartRomPath);
                if (review || firmwareMissing || media.Items.Any(path => !CopperScreenDiskImageArchive.DiskPathExists(path)))
                {
                    var updated = await PreviewGameAsync(media, draft, keepLayout: true);
                    if (updated == null) return;
                    (media, draft) = updated.Value;
                }
            }
            else
            {
                var preview = await PreviewGameAsync(media, _settingsDraft);
                if (preview == null) return;
                (media, draft) = preview.Value;
            }
            await StartGameAsync(new(source, media), draft);
        }
        catch (Exception ex) when (LaunchError(ex)) { SetSettingsError(ex.Message); }
        finally { _openingGame = false; }
    }

    private async Task StartGameAsync(CopperScreenGameEntry entry, CopperScreenSettingsDraft draft)
    {
        if (_runtime != null || _applyingSettings) return;
        if (entry.Media.Kind == CopperScreenLaunchKind.Floppy)
        {
            foreach (var disk in entry.Media.Items)
                if (!CopperScreenDiskImageArchive.DiskPathExists(disk))
                    throw new FileNotFoundException($"Disk moved or missing. Open the complete set again. {disk}", disk);
        }
        var previous = _settingsDraft;
        var committed = _committedSettings;
        var workspace = _welcomeCopperOs;
        try
        {
            _welcomeCopperOs = false;
            SetWelcomeDraft(draft);
            if (await StartRuntimeFromSettingsAsync(entry)) RememberGame(entry);
        }
        finally
        {
            if (_runtime == null)
            {
                var error = _settingsStartupError;
                _welcomeCopperOs = workspace;
                SetWelcomeDraft(previous);
                _committedSettings = committed;
                if (error != null) SetSettingsError(error);
            }
        }
    }

    private async Task<CopperScreenGameEntry?> SelectBootGameAsync(CopperScreenGameEntry[] games, string source,
        CopperScreenLaunchMedia media)
    {
        var dialog = CreateCd32Dialog("Choose a game");
        var choices = games.Where(e => e.Media.Items.Length > 1).ToList();
        choices.Add(games.FirstOrDefault(e => e.Media.Items.Length == 1) ?? new(source, media));
        var labels = choices.Select(e => e.Media.Items.Length == 1 ? "Start this disk alone" :
            string.Join("  ·  ", e.Media.Items.Skip(1).Select(CopperScreenDiskImageArchive.GetDisplayName))).ToArray();
        var list = new ListBox { ItemsSource = labels, SelectedIndex = 0, MaxHeight = 250 };
        var detail = SettingsNote("");
        void ShowSet() => detail.Text = list.SelectedIndex < 0 ? "" :
            string.Join(Environment.NewLine, choices[list.SelectedIndex].Media.Items);
        list.SelectionChanged += (_, _) => ShowSet();
        ShowSet();
        dialog.Content = new StackPanel
        {
            Margin = new Thickness(22), Spacing = 12,
            Children =
            {
                SettingsNote("Several games start with " + CopperScreenDiskImageArchive.GetDisplayName(media.Items[0]) +
                    ". Choose the other disks to load."),
                list, new ScrollViewer { MaxHeight = 130, Content = detail },
                CommandGroup(CreatePanelButton("Select", () => dialog.Close(list.SelectedIndex >= 0)),
                    CreatePanelButton("Cancel", () => dialog.Close(false)))
            }
        };
        return await dialog.ShowDialog<bool>(this) ? choices[list.SelectedIndex] : null;
    }

    private Task<string?> SelectDiscAsync(string[] entries, Window? owner = null)
    {
        var dialog = CreateCd32Dialog(owner == null ? "Choose a CD32 disc" : "Choose a floppy disk");
        var list = new ListBox { ItemsSource = entries, SelectedIndex = 0, MaxHeight = 300 };
        dialog.Content = new StackPanel
        {
            Margin = new Thickness(22), Spacing = 12,
            Children = { list, CommandGroup(CreatePanelButton("Select", () => dialog.Close(list.SelectedItem)),
                CreatePanelButton("Cancel", () => dialog.Close(null))) }
        };
        return dialog.ShowDialog<string?>(owner ?? this);
    }

    private async Task<(CopperScreenLaunchMedia Media, CopperScreenSettingsDraft Draft)?> PreviewGameAsync(
        CopperScreenLaunchMedia media, CopperScreenSettingsDraft initial, bool keepLayout = false)
    {
        var dialog = CreateCd32Dialog("Launch floppy game");
        var models = Enum.GetValues<CopperScreenMachineModel>();
        var current = CopperScreenMachinePresets.Identify(initial);
        var model = new ComboBox
        {
            ItemsSource = models.Select(CopperScreenMachinePresets.Label).ToArray(),
            SelectedIndex = Array.IndexOf(models, current), HorizontalAlignment = HorizontalAlignment.Stretch
        };
        var library = CopperScreenRomLibrary.Load(_recentSession.DataDirectory);
        var rom = new ComboBox
        {
            HorizontalAlignment = HorizontalAlignment.Stretch, PlaceholderText = "Choose a compatible Kickstart ROM"
        };
        AutomationProperties.SetName(model, "Game model");
        AutomationProperties.SetName(rom, "Game firmware");
        var selectedRoms = new List<CopperScreenRomEntry>();
        var note = SettingsNote("");
        var order = media.Items.ToList();
        var original = (media.OriginalItems ?? media.Items).ToList();
        var disks = new ListBox { MaxHeight = 180 };
        var unavailable = await Task.Run(() => order.Where(path =>
            !CopperScreenDiskImageArchive.DiskPathExists(path)).ToHashSet(StringComparer.Ordinal));
        var start = CreatePanelButton("Start game", () => dialog.Close(true));
        MakePrimary(start);
        void UpdateStart()
        {
            start.IsEnabled = rom.SelectedIndex >= 0 && !order.Any(unavailable.Contains);
            if (order.Any(unavailable.Contains)) note.Text = "Select each missing disk and choose Locate disk.";
        }
        // A setup can contain empty drives between mounted disks. Keep the
        // drive positions associated with the rows even when a file moves.
        var savedLayout = keepLayout ? initial.DriveDiskPaths.Take(initial.FloppyDriveCount)
            .Select(path => path == null ? -1 : order.FindIndex(item => CopperScreenGameLibrary.SamePath(item, path)))
            .ToArray() : [];
        var normalChoices = Math.Min(4, order.Count);
        var layouts = Enumerable.Range(1, normalChoices).Select(n => n == 1
            ? "DF0 only · swap with Previous / Next" : $"Use drives DF0 to DF{n - 1}").ToList();
        var sparse = !savedLayout.SequenceEqual(Enumerable.Range(0, savedLayout.Length));
        if (sparse) layouts.Add($"Keep saved layout · {savedLayout.Length} drives");
        var drives = new ComboBox
        {
            ItemsSource = layouts,
            SelectedIndex = sparse ? normalChoices : Math.Clamp(initial.FloppyDriveCount - 1, 0, normalChoices - 1),
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        int[] Layout() => drives.SelectedIndex == normalChoices ? savedLayout
            : Enumerable.Range(0, drives.SelectedIndex + 1).ToArray();
        void RefreshOrder(int selected)
        {
            var layout = Layout();
            disks.ItemsSource = order.Select((path, i) =>
            {
                var inDrive = Array.IndexOf(layout, i);
                var target = inDrive >= 0 ? $"DF{inDrive}" : "Swap";
                return $"{i + 1}   {target} · " + (unavailable.Contains(path) ? "Missing · " : "") +
                    CopperScreenDiskImageArchive.GetDisplayName(path);
            }).ToArray();
            disks.SelectedIndex = selected;
            UpdateStart();
        }
        void Move(int delta)
        {
            var i = disks.SelectedIndex;
            var target = i + delta;
            if (i < 0 || target < 0 || target >= order.Count) return;
            (order[i], order[target]) = (order[target], order[i]);
            (original[i], original[target]) = (original[target], original[i]);
            RefreshOrder(target);
        }
        async Task LocateDisk()
        {
            var index = disks.SelectedIndex;
            if (index < 0) return;
            try
            {
                var path = await PickReadableMediaPathAsync(dialog, new FilePickerOpenOptions
                {
                    Title = "Locate " + CopperScreenDiskImageArchive.GetDisplayName(order[index]),
                    AllowMultiple = false, FileTypeFilter = [new FilePickerFileType("Floppy disks")
                    {
                        Patterns = ["*.adf", "*.adz", "*.gz", "*.dms", "*.ipf", "*.scp", "*.zip"]
                    }, FilePickerFileTypes.All]
                });
                if (path == null) return;
                var selection = await Task.Run(() => CopperScreenLaunchMedia.Inspect([path]));
                if (selection.Kind != CopperScreenLaunchKind.Floppy)
                    throw new InvalidDataException("Choose a floppy image or a ZIP containing floppy images.");
                var disk = selection.Items.Length == 1 ? selection.Items[0] : await SelectDiscAsync(selection.Items, dialog);
                if (disk == null) return;
                await Task.Run(() => CopperScreenDiskImageArchive.LoadDiskImage(disk));
                if (order.Where((_, i) => i != index).Any(x => CopperScreenGameLibrary.SamePath(x, disk)))
                    throw new InvalidDataException("This disk is already in the list. Select the missing disk.");
                order[index] = disk;
                unavailable.Remove(disk);
                note.Text = "Check the machine and disk order before starting.";
                RefreshOrder(Math.Max(0, order.FindIndex(unavailable.Contains)));
            }
            catch (Exception ex) when (LaunchError(ex)) { note.Text = ex.Message; }
        }
        void LoadRoms(CopperScreenRomEntry? selection = null)
        {
            var machine = models[model.SelectedIndex];
            var choices = new List<object>();
            var currentMini = initial.KickstartSource == CopperScreenKickstartSource.MinimalDiskBoot;
            if (machine == current && initial.KickstartSource != CopperScreenKickstartSource.DiagRom &&
                !currentMini && initial.KickstartRomPath is { Length: > 0 } path &&
                CopperScreenDiskImageArchive.DiskPathExists(path))
                choices.Add("Current ROM · " + CopperScreenDiskImageArchive.GetDisplayName(path));
            choices.AddRange(selectedRoms.Concat(library.Images).Where(i => i.Fits(machine))
                .DistinctBy(i => i.Path)
                .OrderByDescending(i => i.Version == CopperScreenMachinePresets.RecommendedKickstartVersion(machine)));
            var mini = CopperScreenBundledMiniRom.Included && machine != CopperScreenMachineModel.Amiga600;
            if (mini) choices.Add("CopperStart Mini");
            rom.ItemsSource = choices;
            rom.IsEnabled = choices.Count > 0;
            rom.SelectedIndex = selection != null ? choices.IndexOf(selection) :
                mini && currentMini && current == machine ? choices.Count - 1 : choices.Count == 0 ? -1 : 0;
            note.Text = choices.Count == 0
                ? $"Choose a Kickstart ROM for {CopperScreenMachinePresets.Label(machine)} or scan a ROM folder on the start screen."
                : media.NeedsOrdering ? "Check the disk order. Place the boot disk first." : "Check the machine and boot disk.";
            UpdateStart();
        }
        async Task ChooseRom()
        {
            var machine = models[model.SelectedIndex];
            try
            {
                var path = await PickReadableMediaPathAsync(dialog, new FilePickerOpenOptions
                {
                    Title = "Choose a Kickstart or CopperStart ROM", AllowMultiple = false,
                    FileTypeFilter = [new FilePickerFileType("Boot ROM") { Patterns = ["*.rom", "*.bin", "*.kick", "*.zip"] }, FilePickerFileTypes.All]
                });
                if (path == null) return;
                var entry = CopperScreenRomLibrary.Identify(path, CopperScreenKickstartRomArchive.ReadRomImage(
                    path, CopperScreenKickstartSource.KickstartRom, CopperScreenMachinePresets.RecommendedKickstartVersion(machine)));
                if (entry.IsCopperStart && !entry.Fits(machine))
                    model.SelectedIndex = Array.IndexOf(models, entry.PreferredModel(machine));
                else if (!entry.Fits(machine))
                {
                    note.Text = $"The selected ROM does not support {CopperScreenMachinePresets.Label(machine)}.";
                    return;
                }
                selectedRoms.Insert(0, entry);
                LoadRoms(entry);
            }
            catch (Exception ex) when (LaunchError(ex)) { note.Text = ex.Message; }
        }
        var choose = CreatePanelButton("Choose ROM…", () => _ = ChooseRom());
        var firmwareRow = new Grid { ColumnDefinitions = new("*,Auto"), ColumnSpacing = 8, Children = { rom, choose } };
        Grid.SetColumn(choose, 1);
        model.SelectionChanged += (_, _) => { if (model.SelectedIndex >= 0) LoadRoms(); };
        rom.SelectionChanged += (_, _) =>
        {
            var full = rom.SelectedItem is CopperScreenRomEntry { Kind: CopperScreenRomKind.CopperStartFull } ||
                rom.SelectedItem is string and not "CopperStart Mini" && initial.ExternalFull;
            drives.IsEnabled = !full;
            if (full) drives.SelectedIndex = 0;
            RefreshOrder(disks.SelectedIndex);
        };
        RefreshOrder(Math.Max(0, order.FindIndex(unavailable.Contains)));
        LoadRoms();
        drives.IsVisible = layouts.Count > 1;
        drives.SelectionChanged += (_, _) => RefreshOrder(disks.SelectedIndex);
        var preview = new StackPanel
        {
            Margin = new Thickness(22), Spacing = 9,
            Children =
            {
                note, SectionLabel("Amiga model"), model, SectionLabel("ROM"), firmwareRow, SectionLabel("Disk order"), disks,
                CommandGroup(CreatePanelButton("Locate disk…", () => _ = LocateDisk()),
                    CreatePanelButton("Move up", () => Move(-1)), CreatePanelButton("Move down", () => Move(1))),
                drives,
                SettingsNote("Disks start write-protected. Hard disks and host folders remain disconnected."),
                CommandGroup(start, CreatePanelButton("Cancel", () => dialog.Close(false)))
            }
        };
        dialog.Content = new ScrollViewer { MaxHeight = 620, Content = preview };
        if (!await dialog.ShowDialog<bool>(this) || rom.SelectedIndex < 0) return null;
        var selected = models[model.SelectedIndex];
        var draft = selected == current ? initial.Clone() : CopperScreenMachinePresets.Apply(initial, selected);
        if (rom.SelectedItem is CopperScreenRomEntry { IsCopperStart: true } firmware)
            draft = CopperScreenLaunchWorkflow.SelectCopperStart(draft, firmware);
        draft.SourcePath = null;
        draft.HardDrives.Clear();
        draft.HostDirectories.Clear();
        draft.WhdLoadFull = false;
        draft.Id = "floppy-game";
        draft.DisplayName = CopperScreenDiskImageArchive.GetDisplayName(order[0]);
        if (rom.SelectedItem is CopperScreenRomEntry image) SelectNativeRom(draft, image);
        else if (rom.SelectedItem is "CopperStart Mini")
        {
            draft.KickstartSource = CopperScreenKickstartSource.MinimalDiskBoot;
            draft.KickstartRomPath = null;
            draft.RomVersion = KickstartVersion.CopperStartMini;
        }
        var layout = Layout();
        draft.FloppyDriveCount = layout.Length;
        Array.Clear(draft.DriveDiskPaths);
        Array.Fill(draft.DriveWriteProtected, true);
        for (var i = 0; i < layout.Length; i++)
            if (layout[i] >= 0) draft.DriveDiskPaths[i] = order[layout[i]];
        return (new(CopperScreenLaunchKind.Floppy, [.. order],
            OriginalItems: order.SequenceEqual(original) ? null : [.. original]), draft);
    }

    private async Task ImportConfigurationAsync(string source)
    {
        var previous = _settingsDraft.Clone();
        var imported = await Task.Run(() => CopperScreenConfigurationImport.Read(source, previous));
        var draft = imported.Draft;
        var machine = imported.Cd32 == null ? CopperScreenMachinePresets.Label(CopperScreenMachinePresets.Identify(draft)) : "CD32";
        var summary = new List<string>
        {
            $"{machine} · {draft.ChipRamKb} KiB Chip · {draft.PseudoFastRamKb} KiB slow · {draft.RealFastRamKb} KiB Fast",
            "ROM · " + (draft.KickstartRomPath ?? draft.KickstartSource.ToString()),
            "Write protection on. External folders and hard disks disconnected."
        };
        if (imported.Cd32 != null) summary.Add("Video standard · " + imported.Cd32.Region.ToString().ToUpperInvariant());
        if (imported.Cd32?.ExtendedRomPath is { } ext) summary.Add("Extended ROM · " + ext);
        if (imported.Cd32?.FmvRomPath is { } fmv) summary.Add("FMV cartridge ROM · " + fmv);
        if (imported.Cd32 == null)
            for (var i = 0; i < draft.FloppyDriveCount; i++) summary.Add($"DF{i} · {draft.DriveDiskPaths[i] ?? "Empty"}");
        summary.AddRange(imported.Media.Items.Select((path, i) => $"{i + 1}   {path}"));
        summary.AddRange(imported.Warnings);
        var dialog = CreateCd32Dialog("Review " + Path.GetFileName(source));
        var start = CreatePanelButton("Import and start", () => dialog.Close(true));
        start.IsEnabled = imported.Errors.Length == 0;
        MakePrimary(start);
        dialog.Content = new StackPanel
        {
            Margin = new Thickness(22), Spacing = 10,
            Children =
            {
                new ScrollViewer { MaxHeight = 410, Content = SettingsNote(string.Join("\n", imported.Errors.Concat(summary))) },
                CommandGroup(start, CreatePanelButton("Cancel", () => dialog.Close(false)))
            }
        };
        if (!await dialog.ShowDialog<bool>(this) || imported.Errors.Length != 0) return;
        if (imported.Cd32 != null) await OpenCd32LauncherAsync(imported.Cd32.DiscPath, imported.Cd32, review: true);
        else await StartGameAsync(new(imported.Media.Items[0], imported.Media), draft);
    }
}
