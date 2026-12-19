using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Avalonia.Threading;

namespace CopperScreen;

internal sealed partial class MainWindow
{
    private sealed record WhdLoadRequest(string Game, string Data, CopperScreenWhdLoadSetup Setup);
    private CopperScreenWhdLoadLaunch? _whdLoadLaunch;
    private CopperScreenSettingsDraft? _whdLoadReturnDraft;
    private CancellationTokenSource? _whdLoadPreparation;
    private bool _closeAfterWhdLoadCancel;

    private void CancelWhdLoadPreparation(bool close = false)
    {
        if (_whdLoadPreparation == null) return;
        _closeAfterWhdLoadCancel |= close;
        _cancelWhdLoad.IsEnabled = false;
        _welcomeMessage.Text = "Cancelling WHDLoad launch…";
        _whdLoadPreparation.Cancel();
    }

    private async Task OpenWhdLoadAsync(string? gamePath = null, bool launchRemembered = false, CopperScreenWhdLoadSetup? recalled = null, CopperScreenInputOptions? input = null)
    {
        if (_runtime != null || _settingsVisible || _applyingSettings) return;
        CopperScreenWhdLoadLaunch? prepared = null;
        try
        {
            var previous = ReadSettingsDraft();
            var saved = recalled ?? CopperScreenWhdLoadSetup.Load(_recentSession.DataDirectory);
            var request = launchRemembered && saved?.Game is { } rememberedGame
                ? new WhdLoadRequest(rememberedGame, saved.Data ?? "", saved)
                : await PromptWhdLoadAsync(gamePath, previous, saved);
            if (request == null || _runtime != null || _applyingSettings) return;
            var setup = request.Setup with { Game = request.Game, Data = request.Data };
            using var preparation = new CancellationTokenSource();
            var token = preparation.Token;
            _whdLoadPreparation = preparation;
            _welcomeStart.IsVisible = false;
            _cancelWhdLoad.IsVisible = _cancelWhdLoad.IsEnabled = true;
            _applyingSettings = true;
            UpdateSettingsStatus(); UpdateToolbarStatus();
            _welcomeMessage.Text = "Preparing the WHDLoad session…";
            CopperScreenSettingsDraft draft;
            try
            {
                prepared = await Task.Run(() => CopperScreenWhdLoadLaunch.OpenAsync(request.Game, token), token);
                token.ThrowIfCancellationRequested();
                var preferredSlave = saved?.Game is { } lastGame && IsSameWhdLoadGame(lastGame, request.Game)
                    ? saved.Slave : null;
                var slave = prepared.Slaves.Count == 1 ? prepared.Slaves[0]
                    : launchRemembered && preferredSlave != null && prepared.Slaves.Contains(preferredSlave, StringComparer.Ordinal) ? preferredSlave
                    : await ChooseWhdLoadSlaveAsync(prepared.Slaves, preferredSlave, token);
                token.ThrowIfCancellationRequested();
                if (slave == null) return;
                var session = prepared;
                setup = setup with { Slave = slave };
                draft = await Task.Run(() => session.PrepareAsync(previous, setup, slave, request.Data,
                    _recentSession.DataDirectory, token), token);
                token.ThrowIfCancellationRequested();
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { return; }
            finally
            {
                _whdLoadPreparation = null;
                _cancelWhdLoad.IsVisible = false;
                _welcomeStart.IsVisible = true;
                _applyingSettings = false;
                UpdateSettingsStatus();
                UpdateToolbarStatus();
                if (token.IsCancellationRequested) _welcomeMessage.Text = "WHDLoad launch cancelled.";
                if (_closeAfterWhdLoadCancel)
                {
                    _closeAfterWhdLoadCancel = false;
                    // Close after the outer finally releases the staging directory and save lease.
                    Dispatcher.UIThread.Post(Close);
                }
            }

            _whdLoadReturnDraft = previous;
            _whdLoadLaunch = prepared;
            prepared = null;
            try
            {
                if (input != null) draft.Input = input;
                SetWelcomeDraft(draft);
                if (await StartRuntimeFromSettingsAsync())
                {
                    var entry = new CopperScreenGameEntry(request.Game,
                        new(CopperScreenLaunchKind.WhdLoad, [request.Game]), WhdLoad: setup);
                    RememberGame(entry);
                    setup.Save(_recentSession.DataDirectory);
                }
            }
            finally
            {
                if (_runtime == null)
                {
                    var error = _settingsStartupError;
                    SetWelcomeDraft(EndWhdLoadLaunch() ?? previous);
                    if (error != null) SetSettingsError(error);
                }
            }
        }
        catch (Exception ex) when (IsWorkspaceFileError(ex) || ex is FormatException or OverflowException)
        { SetSettingsError(ex.Message); }
        finally { prepared?.Dispose(); }
    }

    private Task LaunchLastWhdLoadAsync() => OpenWhdLoadAsync(launchRemembered: true);

    private static bool IsSameWhdLoadGame(string? first, string? second) =>
        string.Equals(first, second, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

    private void RefreshLastWhdLoadButton()
    {
        if (_welcomeLaunchLastWhdLoad == null) return;
        var saved = CopperScreenWhdLoadSetup.Load(_recentSession.DataDirectory);
        var game = saved?.Game;
        var gameExists = File.Exists(game);
        _welcomeLaunchLastWhdLoad.IsVisible = gameExists;
        _welcomeLaunchLastWhdLoad.IsEnabled = gameExists && !_settingsVisible && !_applyingSettings && _runtime == null;
        _welcomeLaunchLastWhdLoad.Content = gameExists
            ? $"Launch {Path.GetFileNameWithoutExtension(game)}"
            : "Launch last WHDLoad game";
    }

    private async Task<CopperScreenSettingsDraft?> FinishWhdLoadAsync()
    {
        if (_whdLoadLaunch is not { } launch) return null;
        // The runtime has already closed the HDF. Finish the export before
        // destroying the owner window so the user can copy a recovery path.
        _whdLoadLaunch = null;
        var previous = _whdLoadReturnDraft;
        _whdLoadReturnDraft = null;
        await Task.Run(launch.Dispose);
        if (launch.Recovery is { } recovery)
        {
            var dialog = new Window
            {
                Title = "WHDLoad save recovery", Width = 560, SizeToContent = SizeToContent.Height,
                WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false
            };
            var form = new StackPanel { Margin = new Thickness(22), Spacing = 14 };
            form.Children.Add(SettingsNote(recovery.Message));
            form.Children.Add(new TextBox
            {
                Text = recovery.Path, IsReadOnly = true, TextWrapping = Avalonia.Media.TextWrapping.Wrap,
                MaxHeight = 160, [Avalonia.Automation.AutomationProperties.NameProperty] = "Recovery path"
            });
            form.Children.Add(CreatePanelButton("Close", () => dialog.Close()));
            dialog.Content = form;
            await dialog.ShowDialog(this);
        }
        return previous;
    }

    private CopperScreenSettingsDraft? EndWhdLoadLaunch()
    {
        _whdLoadLaunch?.Dispose();
        _whdLoadLaunch = null;
        var previous = _whdLoadReturnDraft;
        _whdLoadReturnDraft = null;
        return previous;
    }

    private async Task<WhdLoadRequest?> PromptWhdLoadAsync(string? gamePath, CopperScreenSettingsDraft current, CopperScreenWhdLoadSetup? saved, Window? owner = null)
    {
        var dialog = new Window
        {
            Title = "Open WHDLoad game", Width = 620, MaxHeight = 720, SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false
        };
        var form = CreateSettingsGroupForm();
        form.Margin = new Thickness(20);
        form.Children.Add(SettingsNote("Amiga 1200 (PAL) · 68040 · 128 MiB Fast RAM · Workbench HDF"));
        var game = AddFile(form, "Game file", gamePath ?? saved?.Game, new("WHDLoad games") { Patterns = ["*.slave", "*.lha"] });
        var data = AddTextSetting(form, "Data drawer (optional)", markRestart: false);
        var savedData = saved?.Data ?? "";
        string DataForGame() => IsSameWhdLoadGame(game.Text, saved?.Game) ? savedData : "";
        data.Text = DataForGame();
        game.PropertyChanged += (_, args) =>
        {
            if (args.Property == TextBox.TextProperty && (string.IsNullOrEmpty(data.Text) || data.Text == savedData))
                data.Text = DataForGame();
        };
        form.Children.Add(SettingsNote("Choose a preinstalled game archive that includes its data. Installer-only archives need the original game files and a separate install; CopperScreen does not run their Install scripts. Keep a bare slave’s game files beside it."));
        var system = CreateSettingsGroupForm();
        system.Children.Add(SettingsNote("Choose your system files once. CopperScreen creates a temporary bootable HDF and starts the game automatically."));
        var nativeRom = current.KickstartSource is CopperScreenKickstartSource.KickstartRom or CopperScreenKickstartSource.Kickstart31Rom
            ? current.KickstartRomPath : null;
        var useOriginal = new CheckBox { Content = "Use an original Kickstart ROM", IsChecked = saved?.UseOriginalKickstart == true };
        system.Children.Add(useOriginal);
        var original = CreateSettingsGroupForm();
        var rom = AddFile(original, "Amiga 1200 Kickstart 3.0 or 3.1 ROM", saved?.Rom is { Length: > 0 } savedRom ? savedRom : nativeRom,
            new("Kickstart ROM") { Patterns = ["*.rom", "*.bin", "*.kick", "*.zip"] });
        var fullStatus = SettingsNote(CopperScreenWhdLoadFirmware.IsAvailable(AppContext.BaseDirectory)
            ? "CopperStart Full is selected."
            : CopperScreenWhdLoadFirmware.UnavailableMessage);
        system.Children.Add(fullStatus);
        system.Children.Add(original);
        void RefreshFirmwareChoice()
        {
            original.IsVisible = useOriginal.IsChecked == true;
            fullStatus.IsVisible = !original.IsVisible;
        }
        useOriginal.IsCheckedChanged += (_, _) => RefreshFirmwareChoice();
        RefreshFirmwareChoice();
        var currentWorkbench = current.DriveDiskPaths.FirstOrDefault(path => path != null &&
            Path.GetExtension(path).ToLowerInvariant() is ".adf" or ".adz" or ".gz" or ".zip");
        var workbench = AddFile(system, "Workbench system disk", saved?.Workbench ?? currentWorkbench,
            new("Workbench ADF or archive") { Patterns = ["*.adf", "*.adz", "*.gz", "*.zip"] });
        var downloadedLoader = Path.Combine(_recentSession.DataDirectory, "WHDLoad", "WHDLoad_usr_small.lha");
        var loader = AddFile(system, "WHDLoad executable or user package", saved?.Loader ?? (File.Exists(downloadedLoader) ? downloadedLoader : null),
            new("WHDLoad executable or LhA") { Patterns = ["WHDLoad", "*.lha"] });
        var status = SettingsNote(string.Empty);
        var downloading = false;
        system.Children.Add(CreatePanelButton("Download official WHDLoad user package…", async () =>
        {
            if (downloading) return;
            downloading = true;
            status.Text = "Downloading the official WHDLoad user package…";
            try
            {
                loader.Text = await CopperScreenWhdLoadLaunch.DownloadOfficialLoaderAsync(_recentSession.DataDirectory);
                status.Text = "Official WHDLoad user package downloaded and selected.";
            }
            catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidDataException or UnauthorizedAccessException or OperationCanceledException)
            {
                status.Text = "Could not download WHDLoad: " + ex.Message;
            }
            finally { downloading = false; }
        }));
        var kickstarts = AddTextSetting(system, "Kickstarts drawer (optional)", markRestart: false);
        kickstarts.Text = saved?.Kickstarts ?? "";
        system.Children.Add(CreatePanelButton("Browse Kickstarts drawer…", async () =>
        {
            var folders = await dialog.StorageProvider.OpenFolderPickerAsync(new() { Title = "Choose Kickstarts drawer" });
            if (folders.FirstOrDefault()?.TryGetLocalPath() is { } path) kickstarts.Text = path;
        }));
        form.Children.Add(new Expander { Header = "System files", Content = system, IsExpanded = saved == null });
        form.Children.Add(SettingsNote("Press F9 to quit WHDLoad inside the Amiga. CopperScreen keeps game saves between launches."));
        form.Children.Add(status);
        form.Children.Add(CommandGroup(CreatePanelButton("Cancel", () => dialog.Close()), CreatePanelButton("Launch game", () =>
        {
            try
            {
                var source = RequiredPath(game.Text, "Choose an installed .slave or a .lha archive.");
                if (!CopperScreenWhdLoadLaunch.IsGame(source)) throw new ArgumentException("Choose an installed .slave or a .lha archive.");
                var overrideRom = useOriginal.IsChecked == true;
                var romPath = overrideRom ? RequiredPath(rom.Text, "Choose an Amiga 1200 Kickstart 3.0 or 3.1 ROM.") : OptionalPath(rom.Text) ?? "";
                var setup = new CopperScreenWhdLoadSetup(romPath,
                    RequiredPath(workbench.Text, "Choose the Workbench system ADF."),
                    RequiredPath(loader.Text, "Choose WHDLoad or its user package."),
                    OptionalPath(kickstarts.Text) ?? "", UseOriginalKickstart: overrideRom);
                var missing = CopperScreenWhdLoadLaunch.MissingFiles(setup);
                if (missing.Length > 0) { status.Text = "WHDLoad needs " + string.Join(", ", missing) + "."; return; }
                dialog.Close(new WhdLoadRequest(source, data.Text?.Trim() ?? "", setup));
            }
            catch (ArgumentException ex) { status.Text = ex.Message; }
        })));
        dialog.Content = new ScrollViewer { Content = form };
        return await dialog.ShowDialog<WhdLoadRequest?>(owner ?? this);

        TextBox AddFile(StackPanel group, string label, string? initial, FilePickerFileType filter)
        {
            var field = AddTextSetting(group, label, markRestart: false);
            field.Text = initial ?? "";
            group.Children.Add(CreatePanelButton($"Browse {label.ToLowerInvariant()}…", async () =>
            {
                var files = await dialog.StorageProvider.OpenFilePickerAsync(new()
                {
                    Title = label, FileTypeFilter = [filter, FilePickerFileTypes.All]
                });
                if (files.FirstOrDefault()?.TryGetLocalPath() is { } path) field.Text = path;
            }));
            return field;
        }

        static string? OptionalPath(string? value) => string.IsNullOrWhiteSpace(value) ? null : Path.GetFullPath(value.Trim());
        static string RequiredPath(string? value, string error) => OptionalPath(value) ?? throw new ArgumentException(error);
    }

    private async Task<string?> ChooseWhdLoadSlaveAsync(IReadOnlyList<string> slaves, string? preferredSlave, CancellationToken token, Window? owner = null)
    {
        var dialog = new Window
        {
            Title = "Choose WHDLoad slave", Width = 540, SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, ShowInTaskbar = false
        };
        var form = CreateSettingsGroupForm();
        form.Margin = new Thickness(20);
        var choices = slaves.ToArray();
        var choice = AddComboSetting(form, "Slave", choices, markRestart: false);
        choice.SelectedIndex = Math.Max(0, Array.IndexOf(choices, preferredSlave));
        form.Children.Add(CommandGroup(CreatePanelButton("Cancel", () => dialog.Close()),
            CreatePanelButton("Continue", () => dialog.Close(choice.SelectedItem as string))));
        dialog.Content = form;
        using var onCancel = token.Register(dialog.Close);
        return await dialog.ShowDialog<string?>(owner ?? this);
    }
}
