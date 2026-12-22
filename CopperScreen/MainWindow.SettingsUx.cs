using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using System.Text.Json;

namespace CopperScreen;

internal sealed partial class MainWindow
{
    private CopperScreenSettingsDraft _committedSettings = null!;
    private CopperScreenPresentationOptions _presentationOptions = CopperScreenPresentationOptions.Default;
    private TextBox _setupDiskBox = null!;
    private Button _settingsUseBundledRom = null!, _settingsUseCopperOs = null!, _settingsChooseCopperStartRom = null!;
    private TextBlock _romValidation = null!;
    private Slider _masterVolumeSlider = null!;
    private CheckBox _masterMuteBox = null!;
    private Button _settingsRevertButton = null!;
    private readonly TextBlock[] _bindingLabels = new TextBlock[CopperScreenJoystickKeyMap.Actions.Length];
    private readonly Button[] _bindingButtons = new Button[CopperScreenJoystickKeyMap.Actions.Length];
    private Action<CopperPad.CopperControllerSnapshot>? _padCapture;
    private bool _applyingSettings;
    private string? _validatedRomPath, _romError;
    private DateTime _validatedRomWriteTime;
    private long _validatedRomLength;
    private CopperScreenKickstartSource _validatedRomSource;
    private KickstartVersion _validatedRomVersion;
    private bool _validatedRomA1200;
    private string? _lastAutoSavedSettings;
    private CopperScreenSettingsDraft? _lastAutoSavedDraft;
    private bool _applyingLiveMedia;
    private string? _lastLiveMediaRequest;

    private void ApplyLiveSettings()
    {
        if (!_settingsVisible || _updatingSettingsUi || _applyingSettings) return;
        try
        {
            var draft = ReadSettingsDraft();
            _outputVolume = _masterVolumeSlider.Value;
            _outputMuted = _masterMuteBox.IsChecked == true;
            _runtime?.SetOutputVolume(_outputMuted ? 0 : (float)(_outputVolume / 100));
            if (JsonSerializer.Serialize(draft.Input) != JsonSerializer.Serialize(_committedSettings.Input))
            {
                _inputOptions = draft.Input;
                _committedSettings.Input = draft.Input;
                _runtime?.SetInputOptions(draft.Input);
                RebuildGamepadPortBindings();
                ApplyCurrentGamepadSnapshots();
            }
            if (draft.PresentationOptions != _committedSettings.PresentationOptions)
            {
                _presentationOptions = draft.PresentationOptions;
                _committedSettings.PresentationOptions = draft.PresentationOptions;
                _runtime?.SetPresentationOptions(draft.PresentationOptions);
                if (_presentationOptions.LacedMode != CopperScreenLacedPresentationMode.CrtPhosphor) DisableCrtPhosphorPresentation();
                ApplyPresenterGeometry();
            }
            if (_runtime != null && !_applyingLiveMedia && CopperScreenLaunchWorkflow.StartChoice(draft) == CopperScreenLaunchWorkflow.StartChoice(_committedSettings))
            {
                var request = JsonSerializer.Serialize(new { draft.DriveDiskPaths, draft.DriveWriteProtected, draft.FloppyDriveCount });
                if (request != _lastLiveMediaRequest)
                {
                    _lastLiveMediaRequest = request;
                    _ = ApplyLiveMediaAsync(draft);
                }
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or FormatException or OverflowException) { }
    }

    private async Task ApplyLiveMediaAsync(CopperScreenSettingsDraft draft)
    {
        var runtime = _runtime;
        if (runtime == null) return;
        _applyingLiveMedia = true;
        try
        {
            for (var i = 0; i < Math.Min(draft.FloppyDriveCount, _committedSettings.FloppyDriveCount); i++)
            {
                var state = runtime.CurrentState.Drives[i];
                if (state.DiskPath != draft.DriveDiskPaths[i])
                {
                    var result = string.IsNullOrWhiteSpace(draft.DriveDiskPaths[i])
                        ? await runtime.EjectDiskAsync(i) : await runtime.InsertDriveDiskAsync(i, draft.DriveDiskPaths[i]!);
                    if (!result.Success) { SetSettingsError(result.Message); return; }
                    state = result.State.Drives[i];
                }
                if (draft.DriveWriteProtected[i] is { } writeProtected && state.WriteProtected != writeProtected)
                {
                    var result = await runtime.SetDriveWriteProtectedAsync(i, writeProtected);
                    if (!result.Success) { SetSettingsError(result.Message); return; }
                }
                if (_runtime != runtime) return;
                _committedSettings.DriveDiskPaths[i] = draft.DriveDiskPaths[i];
                _committedSettings.DriveWriteProtected[i] = draft.DriveWriteProtected[i];
            }
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
        { SetSettingsError(ex.Message); }
        catch (OperationCanceledException) when (_isClosed || _runtime != runtime) { }
        finally
        {
            _applyingLiveMedia = false;
            if (!_isClosed && _runtime == runtime) UpdateSettingsStatus();
        }
    }

    private void RememberSettingsEdits()
    {
        if (!_settingsVisible || _updatingSettingsUi || _applyingSettings || _whdLoadLaunch != null) return;
        try
        {
            var draft = ReadSettingsDraft();
            var serialized = CopperScreenProfileStore.Serialize(draft, AppContext.BaseDirectory);
            var volume = _masterVolumeSlider.Value;
            var muted = _masterMuteBox.IsChecked == true;
            if (serialized == _lastAutoSavedSettings && volume == _recentSession.Volume && muted == _recentSession.Muted) return;
            _recentSession.Save(draft, volume, muted, AppContext.BaseDirectory);
            if (_recentSession.LastError is { } error) _settingsStartupError = error;
            else
            {
                _lastAutoSavedSettings = serialized;
                _lastAutoSavedDraft = draft.Clone();
            }
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or NotSupportedException or FormatException or OverflowException)
        {
            // A partially typed number/address is not a complete configuration.
            // Keep the most recent complete edit until the field can be read.
        }
    }

    private static TextBlock SettingsNote(string text) => new()
    {
        Text = text, Foreground = MutedText, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6)
    };

    private Control CreateSetupPage()
    {
        var layout = CreateSettingsPageLayout();
        layout.Spacing = 16;
        layout.Children.Add(new TextBlock { Text = "Start your Amiga", FontSize = 24, FontWeight = FontWeight.SemiBold, Foreground = Brushes.White });
        layout.Children.Add(CreateMachineControls());
        var form = CreateSettingsGroupForm();
        _kickstartRomBox = new TextBox { PlaceholderText = "Choose a boot ROM", MinWidth = 0 };
        _kickstartRomBox.TextChanged += (_, _) => MarkSettingsRestartRequired();
        var browse = CreatePanelButton("Choose ROM…", () => _ = PickRomAsync());
        AutomationProperties.SetName(browse, "Browse for boot ROM");
        form.Children.Add(CreateSettingsRow("ROM", WithAction(_kickstartRomBox, browse)));
        _settingsUseBundledRom = CreatePanelButton("Use built-in ROM", UseBundledRom);
        _settingsUseCopperOs = CreatePanelButton("Use CopperOS", UseCopperOs);
        _settingsChooseCopperStartRom = CreatePanelButton("Choose CopperStart ROM…", () => _ = PickRomAsync(copperStart: true));
        form.Children.Add(CommandGroup(_settingsUseBundledRom, _settingsUseCopperOs, _settingsChooseCopperStartRom));
        AutomationProperties.SetName(_kickstartRomBox, "Boot ROM path");
        _romValidation = SettingsNote("Choose a boot ROM.");
        AutomationProperties.SetName(_romValidation, "ROM validation");
        form.Children.Add(_romValidation);
        _copperStartSettingsNote = SettingsNote(string.Empty);
        _copperStartSettingsNote.IsVisible = false;
        AutomationProperties.SetName(_copperStartSettingsNote, "CopperStart requirements");
        form.Children.Add(_copperStartSettingsNote);
        _setupDiskBox = new TextBox { PlaceholderText = "Optional disk image", MinWidth = 0 };
        _setupDiskBox.TextChanged += (_, _) =>
        {
            if (_updatingSettingsUi || _drivePathBoxes[0] == null) return;
            _drivePathBoxes[0].Text = _setupDiskBox.Text;
        };
        var diskBrowse = CreatePanelButton("Browse…", () => _ = PickSettingsDiskAsync(0));
        AutomationProperties.SetName(diskBrowse, "Browse for startup disk");
        form.Children.Add(CreateSettingsRow("Startup disk", WithAction(_setupDiskBox, diskBrowse)));
        AutomationProperties.SetName(_setupDiskBox, "Optional startup disk path");
        _bootSettingsHelp = SettingsNote(string.Empty);
        form.Children.Add(SettingsHelp("Which boot ROM should I use?", _bootSettingsHelp));
        layout.Children.Add(CreateSettingsGroup("Boot and disk", form));

        var options = CreateSettingsGroupForm();
        _engineBox = AddComboSetting(options, "Engine", ["Lightweight", "Legacy"]);
        options.Children.Add(SettingsNote("Standard is the supported engine. Legacy is unavailable."));
        var reset = CreatePanelButton("Use supported Amiga 500 settings", UseSupportedMachine);
        options.Children.Add(reset);
        layout.Children.Add(new Expander { Header = "Machine options and availability", Content = options, HorizontalAlignment = HorizontalAlignment.Stretch });
        return CreateScrollableSettingsPage(layout);
    }

    private static Grid WithAction(Control field, Control action)
    {
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 8 };
        row.Children.Add(field);
        Grid.SetColumn(action, 1);
        row.Children.Add(action);
        return row;
    }

    private void UseSupportedMachine()
    {
        var rom = _kickstartRomBox.Text;
        var disk = _setupDiskBox.Text;
        _settingsDraft = new CopperScreenSettingsDraft
        {
            KickstartRomPath = rom,
            Input = _committedSettings.Input,
            PresentationOptions = _committedSettings.PresentationOptions
        };
        _settingsDraft.DriveDiskPaths[0] = string.IsNullOrWhiteSpace(disk) ? null : disk;
        _settingsDraft.DriveWriteProtected[0] = true;
        CopperScreenLaunchWorkflow.UseDefaultRom(_settingsDraft);
        _settingsStartupError = null;
        RefreshSettingsUi();
    }

    private void SetChipRamChoices(DmaChipModel model)
        => _chipRamBox.ItemsSource = CopperScreenAvailability.ChipRamChoices(model);

    private void UpdateChipRamChoices()
    {
        if (_updatingSettingsUi || _agnusModelBox.SelectedItem is not string selected) return;
        var model = Enum.Parse<DmaChipModel>(selected);
        var previous = _chipRamBox.SelectedItem as string;
        _updatingSettingsUi = true;
        try
        {
            var choices = CopperScreenAvailability.ChipRamChoices(model);
            _chipRamBox.ItemsSource = choices;
            var selectedChipRam = choices.Contains(previous) ? previous! : choices[0];
            _chipRamBox.SelectedItem = selectedChipRam;
            if (!CopperScreenMachinePresets.CanUseSlowRam(model, ParsePositiveInt(selectedChipRam, "Chip RAM (KiB)")))
                _pseudoFastRamBox.Text = "0";
        }
        finally { _updatingSettingsUi = false; }
        MarkSettingsRestartRequired();
    }

    private Control CreateProfilesPage()
    {
        var layout = CreateSettingsPageLayout();
        _profileDirectoryText = SettingsNote(string.Empty);
        _profileList = new ListBox
        {
            MinHeight = 180, MaxHeight = 270, HorizontalAlignment = HorizontalAlignment.Stretch,
            ItemTemplate = new FuncDataTemplate<CopperScreenProfileSummary>((profile, _) =>
            {
                if (profile == null) return new TextBlock();
                var item = new StackPanel { Spacing = 3, Margin = new Thickness(4) };
                item.Children.Add(new TextBlock { Text = profile.DisplayName, TextWrapping = TextWrapping.Wrap, FontWeight = FontWeight.SemiBold });
                item.Children.Add(new TextBlock
                {
                    Text = profile.UnavailableReason ?? (profile.IsBundled ? "Bundled preset" : "Personal profile"),
                    TextWrapping = TextWrapping.Wrap,
                    Foreground = MutedText,
                    FontSize = 12
                });
                ToolTip.SetTip(item, profile.UnavailableReason ?? profile.Path);
                return item;
            })
        };
        ScrollViewer.SetHorizontalScrollBarVisibility(_profileList, Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled);
        AutomationProperties.SetName(_profileList, "Machine profiles");
        _profileList.ContainerPrepared += (_, args) =>
        {
            if (_profileList.Items[args.Index] is CopperScreenProfileSummary profile)
            {
                args.Container.IsEnabled = profile.IsAvailable;
                AutomationProperties.SetName(args.Container, profile.ToString());
            }
        };
        layout.Children.Add(_profileList);
        var actions = new WrapPanel();
        var load = CreatePanelButton("Load profile", LoadSelectedProfile);
        load.IsEnabled = false;
        _profileList.SelectionChanged += (_, _) => load.IsEnabled = _profileList.SelectedItem is CopperScreenProfileSummary { IsAvailable: true };
        foreach (var button in new[] { load, CreatePanelButton("Save profile", SaveCurrentProfile), CreatePanelButton("Save a copy", SaveCurrentProfileAs) })
        { button.Margin = new Thickness(0, 0, 8, 0); actions.Children.Add(button); }
        layout.Children.Add(actions);
        layout.Children.Add(DisabledSettingsNote(load, "Select an available profile to load it."));
        layout.Children.Add(SettingsNote("Saving a bundled preset creates a personal copy."));
        var metadata = CreateSettingsGroupForm();
        _profileNameBox = AddTextSetting(metadata, "Display name");
        _profileDescriptionBox = AddTextSetting(metadata, "Description");
        _profileDescriptionBox.TextWrapping = TextWrapping.Wrap;
        _profileDescriptionBox.AcceptsReturn = true;
        _profileDescriptionBox.MinHeight = 64;
        _profileIdBox = AddTextSetting(metadata, "File name");
        layout.Children.Add(CreateSettingsGroup("Profile details", metadata));
        layout.Children.Add(new Expander { Header = "Personal profile folder", Content = _profileDirectoryText });
        return CreateScrollableSettingsPage(layout);
    }

    private void ConfigureChoices(ComboBox combo, string label)
    {
        // Display copy is independent of selection values and availability keys.
        string DisplayLabel(string value) => label == "Pixel aspect" && value == "LCD crisp (1:1 hires / 1:2 superhires)"
            ? "LCD crisp" : CopperScreenAvailability.ChoiceLabel(value);
        string? UnavailableReason(string value)
        {
            if (!CopperScreenAvailability.IsChoiceAvailable(label, value))
                return "Unsupported by this version";
            if (label == "CPU backend" && !CopperScreenMachinePresets.CpuChoices(_settingsDraft).Contains(value))
                return "Unavailable with this model and boot ROM";
            if (label == "Profile kind" && value == "Mouse" &&
                _controllerProfileChooser.SelectedItem is CopperScreenControllerProfile profile &&
                string.Equals(profile.Id, _settingsDraft.Input.Port2ProfileId, StringComparison.OrdinalIgnoreCase))
                return "A mouse requires Port 1";
            return null;
        }
        bool Available(string value) => UnavailableReason(value) == null;
        string ChoiceText(string value)
        {
            var text = DisplayLabel(value);
            if (label == "CPU backend" && value is ("AccurateM68000" or "AccurateM68010"))
                return text;
            return UnavailableReason(value) is { } reason ? $"{text} — {reason}" : text;
        }
        // Keyboard selection must also respect availability before a popup has
        // realized its containers. Programmatic loading keeps unsupported values visible.
        object? previous = combo.Items.FirstOrDefault(item => Available(item?.ToString() ?? ""));
        combo.SelectionChanged += (_, _) =>
        {
            if (combo.SelectedItem is not string selected) return;
            if (_updatingSettingsUi || Available(selected)) previous = selected;
            else combo.SelectedItem = previous;
        };
        combo.ItemTemplate = new FuncDataTemplate<string>((value, _) => new TextBlock
        {
            Text = value == null ? string.Empty : ChoiceText(value),
            TextWrapping = TextWrapping.Wrap
        });
        combo.ContainerPrepared += (_, args) =>
        {
            var value = combo.Items[args.Index]?.ToString() ?? "";
            args.Container.IsEnabled = Available(value);
            AutomationProperties.SetName(args.Container, ChoiceText(value));
        };
        combo.DropDownOpened += (_, _) =>
        {
            for (var i = 0; i < combo.ItemCount; i++)
                if (combo.ContainerFromIndex(i) is Control container)
                    container.IsEnabled = Available(combo.Items[i]?.ToString() ?? "");
        };
    }

    private void ConfigureControllerChoices(ComboBox combo, int port)
    {
        string? previousId = null;
        combo.SelectionChanged += (_, _) =>
        {
            if (combo.SelectedItem is not CopperScreenControllerProfile selected) return;
            if (_updatingSettingsUi || CopperScreenAvailability.IsControllerAvailable(port, selected.Kind)) previousId = selected.Id;
            else SelectControllerProfile(combo, previousId ?? "none");
        };
        combo.ItemTemplate = new FuncDataTemplate<CopperScreenControllerProfile>((profile, _) => new TextBlock
        {
            Text = profile == null ? string.Empty : InputChoiceName(port, profile),
            TextWrapping = TextWrapping.Wrap
        });
        combo.ContainerPrepared += (_, args) =>
        {
            if (combo.Items[args.Index] is not CopperScreenControllerProfile profile) return;
            args.Container.IsEnabled = CopperScreenAvailability.IsControllerAvailable(port, profile.Kind);
            AutomationProperties.SetName(args.Container, InputChoiceName(port, profile));
        };
    }

    private Control CreateAudioPage()
    {
        var layout = CreateSettingsPageLayout();
        var playback = CreateSettingsGroupForm();
        _masterVolumeSlider = new Slider { Minimum = 0, Maximum = 100, Value = _outputVolume, TickFrequency = 1, IsSnapToTickEnabled = true };
        var level = new TextBlock { Text = $"{_outputVolume:0}%", VerticalAlignment = VerticalAlignment.Center, MinWidth = 44 };
        _masterVolumeSlider.PropertyChanged += (_, args) =>
        {
            if (args.Property == Slider.ValueProperty) { level.Text = $"{_masterVolumeSlider.Value:0}%"; UpdateSettingsStatus(); }
        };
        AutomationProperties.SetName(_masterVolumeSlider, "Emulator playback volume");
        playback.Children.Add(CreateSettingsRow("Emulator volume", WithAction(_masterVolumeSlider, level)));
        playback.Children.Add(SettingsNote("Adjusts playback volume in CopperScreen."));
        _masterMuteBox = new CheckBox { Content = "Mute emulator audio", IsChecked = _outputMuted };
        _masterMuteBox.IsCheckedChanged += (_, _) => UpdateSettingsStatus();
        playback.Children.Add(_masterMuteBox);
        var latency = new CheckBox { Content = "Low latency (experimental, restart required)", IsChecked = _recentSession.LowLatency };
        latency.IsCheckedChanged += (_, _) =>
        {
            _recentSession.LowLatency = latency.IsChecked == true;
            _recentSession.Save(null, _recentSession.Volume, _recentSession.Muted);
            if (_recentSession.LastError is { } error) SetSettingsError(error);
        };
        playback.Children.Add(latency);
        playback.Children.Add(SettingsNote("Uses a smaller audio reserve on fixed-speed A500 machines. Standard is the default."));
        layout.Children.Add(CreateSettingsGroup("Playback", playback));
        var floppy = CreateSettingsGroupForm();
        _floppySoundsEnabledBox = new CheckBox { Content = "Play floppy drive sounds" };
        _floppySoundsEnabledBox.IsCheckedChanged += (_, _) => ApplyFloppySoundsEnabledSetting();
        floppy.Children.Add(_floppySoundsEnabledBox);
        _floppySoundModeBox = AddComboSetting(floppy, "Sound mode", ["Synthetic", "Samples"]);
        _floppySoundPackBox = AddTextSetting(floppy, "Sound pack");
        _floppySoundVolumeBox = AddTextSetting(floppy, "Drive volume (0–1)");
        floppy.Children.Add(SettingsNote("Requires restart"));
        layout.Children.Add(CreateSettingsGroup("Floppy drive effects", floppy));
        return CreateScrollableSettingsPage(layout);
    }

    private Control CreateKeyBindingRow(string action, int index)
    {
        _bindingLabels[index] = new TextBlock { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
        _bindingButtons[index] = CreatePanelButton("Change…", () => _ = CaptureBindingAsync(index, action));
        AutomationProperties.SetName(_bindingButtons[index], "Change joystick " + action.ToLowerInvariant() + " key");
        return CreateSettingsRow(action, WithAction(_bindingLabels[index], _bindingButtons[index]));
    }

    private void RefreshKeyBindingLabels(CopperScreenControllerProfile profile)
    {
        var pad = profile.Kind == CopperScreenControllerKind.Gamepad;
        for (var i = 0; i < _bindingLabels.Length; i++)
        {
            _bindingLabels[i].Foreground = CopperScreenAppearance.Text;
            _bindingLabels[i].Text = pad ? profile.Gamepad.Bindings[i].Replace(",", " / ")
                : profile.Kind == CopperScreenControllerKind.KeyboardJoystick
                    ? FormatControlKeys(profile.JoystickKeys.Binding(i)) : "—";
            _bindingButtons[i].IsEnabled = pad ? IsGamepadProfileConnected(profile) :
                profile.Kind == CopperScreenControllerKind.KeyboardJoystick;
        }
    }

    private void UpdateControllerBindings(CopperScreenControllerProfile updated)
    {
        _settingsDraft.Input = _settingsDraft.Input.WithControllerProfiles(_settingsDraft.Input.ControllerProfiles
            .Select(profile => profile.Id == updated.Id ? updated : profile));
        RefreshControllerSelectors();
        UpdateSettingsStatus();
    }

    private void ResetControllerBindings()
    {
        if (_controllerProfileChooser.SelectedItem is not CopperScreenControllerProfile current) return;
        if (current.Kind == CopperScreenControllerKind.Gamepad)
            UpdateControllerBindings(current with { Gamepad = CopperScreenGamepadMap.Standard });
        else if (current.Kind == CopperScreenControllerKind.KeyboardJoystick)
            UpdateControllerBindings(current with { JoystickKeys = current.Id == "wasd-joystick" ?
                CopperScreenJoystickKeyMap.Wasd : CopperScreenJoystickKeyMap.Numpad });
    }

    private async Task CaptureBindingAsync(int index, string action)
    {
        if (_controllerProfileChooser.SelectedItem is not CopperScreenControllerProfile selected) return;
        var pad = selected.Kind == CopperScreenControllerKind.Gamepad;
        var prompt = pad ? SettingsNote($"Release the controls, then press a button or move a stick for {action.ToLowerInvariant()}. Escape cancels.")
            : SettingsNote($"Press the key for {action.ToLowerInvariant()}.\nThis replaces the existing keys for this action. Escape cancels.");
        var dialog = new Window { Title = pad ? "Set gamepad control" : "Set joystick key", Width = 430, Height = 190, CanResize = false, WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = Surface };
        var panel = new StackPanel { Spacing = 16, Margin = new Thickness(20) };
        panel.Children.Add(prompt);
        panel.Children.Add(CreatePanelButton("Cancel", () => dialog.Close((string?)null)));
        dialog.Content = panel;
        dialog.AddHandler(KeyDownEvent, (_, args) =>
        {
            args.Handled = true;
            if (args.Key == Key.Escape) { dialog.Close((string?)null); return; }
            if (pad) return;
            var key = args.PhysicalKey == PhysicalKey.None ? args.Key.ToString() : args.PhysicalKey.ToString();
            if (args.Key == Key.F1 || CopperScreenJoystickKeyMap.IsReservedHostKeyName(key))
            { prompt.Text = "That key is reserved for CopperScreen controls. Choose another key, or Escape to cancel."; return; }
            dialog.Close(key);
        }, RoutingStrategies.Tunnel);
        if (pad)
        {
            if (!CopperScreenGamepadInput.TryFindControllerIdForProfile(selected.Id, _gamepadProfileIdsByControllerId, out var id)
                || !_gamepadControllersById.TryGetValue(id, out var controller)) return;
            var neutral = CopperScreenGamepadMap.PressedInput(controller.GetSnapshot()) == null;
            _padCapture = snapshot =>
            {
                if (snapshot.ControllerId != id || !dialog.IsVisible) return;
                var pressed = CopperScreenGamepadMap.PressedInput(snapshot);
                if (pressed == null) neutral = true;
                else if (neutral) dialog.Close(pressed);
            };
        }
        try
        {
            var result = await dialog.ShowDialog<string?>(_settingsWindow);
            if (result == null) return;
            var current = _settingsDraft.Input.ControllerProfiles.First(profile => profile.Id == selected.Id);
            UpdateControllerBindings(pad ? current with { Gamepad = current.Gamepad.Bind(index, result) }
                : current with { JoystickKeys = current.JoystickKeys.Bind(index, result) });
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
        {
            SetSettingsError("Could not change the control: " + ex.Message);
        }
        finally { _padCapture = null; }
    }

    private async Task PickRomAsync(bool copperStart = false)
    {
        var owner = _settingsVisible ? (TopLevel)_settingsWindow : this;
        var path = await PickReadableMediaPathAsync(owner, new FilePickerOpenOptions
        {
            Title = copperStart ? "Choose a CopperStart ROM" : "Choose a Kickstart or CopperStart ROM", AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("Boot ROM") { Patterns = ["*.rom", "*.bin", "*.kick", "*.zip"] }, FilePickerFileTypes.All]
        });
        if (path == null) return;
        if (copperStart)
        {
            ApplyRomSelection(draft =>
            {
                var bytes = CopperScreenCopperStartRom.Read(path);
                if (CopperScreenRomIdentity.IdentifyFirmware(path, bytes) is { IsCopperStart: true } image)
                    return CopperScreenLaunchWorkflow.SelectCopperStart(draft, image);
                _ = CopperScreenCopperStartRom.Read(path, draft.Chipset.DisplayChip == DisplayChipModel.AgaLisa);
                draft.KickstartRomPath = path;
                return draft;
            });
        }
        else SelectOriginalRom(path);
    }

    private async Task<string?> PickReadableMediaPathAsync(TopLevel owner, FilePickerOpenOptions options)
    {
        void ReportError(string message)
        {
            if (owner == this && _runtime != null) ShowDiskFeedback(message, false);
            else SetSettingsError(message);
        }

        try
        {
            var files = await owner.StorageProvider.OpenFilePickerAsync(options);
            if (files.Count == 0) return null;
            if (files[0].TryGetLocalPath() is not { } path)
            {
                ReportError("Choose a file available on this computer.");
                return null;
            }

            // Validate the same path the emulator will reopen, so access failures
            // are reported at selection rather than mistaken for a missing file.
            using var stream = File.OpenRead(path);
            return path;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ReportError($"Could not open the selected file. {ex.Message}");
            return null;
        }
    }

    internal void SelectOriginalRom(string path)
    {
        ApplyRomSelection(draft =>
        {
            var hint = CopperScreenMachinePresets.RecommendedKickstartVersion(CopperScreenMachinePresets.Identify(draft));
            var rom = CopperScreenKickstartRomArchive.ReadRomImage(path, CopperScreenKickstartSource.KickstartRom, hint);
            if (CopperScreenRomIdentity.IdentifyFirmware(path, rom) is { IsCopperStart: true } image)
                return CopperScreenLaunchWorkflow.SelectCopperStart(draft, image);
            var version = CopperScreenKickstartRomArchive.IdentifyNativeVersion(rom);
            if (CopperScreenBootMethods.Method(draft) != CopperScreenBootMethod.KickstartRom)
            {
                draft = SelectRememberedSetup(draft,
                    CopperScreenBootMethods.Choice(CopperScreenMachinePresets.Identify(draft), CopperScreenBootMethod.KickstartRom));
            }
            draft.KickstartSource = CopperScreenKickstartSource.KickstartRom;
            draft.KickstartRomPath = path;
            draft.RomVersion = version;
            return draft;
        });
    }

    private void UpdateSettingsRomControls()
    {
        var mini = _settingsDraft.KickstartSource == CopperScreenKickstartSource.MinimalDiskBoot;
        var copperStart = _settingsDraft.KickstartSource == CopperScreenKickstartSource.CopperStart;
        _kickstartRomBox.IsVisible = !mini && !_settingsDraft.WhdLoadFull;
        _settingsUseBundledRom.IsVisible = CopperScreenBundledMiniRom.Included && !mini && !_settingsDraft.WhdLoadFull;
        _settingsUseCopperOs.IsVisible = CopperScreenBootMethods.CopperStartEnabled && !copperStart;
        _settingsChooseCopperStartRom.IsVisible = CopperScreenBootMethods.CopperStartEnabled && copperStart && !_settingsDraft.WhdLoadFull;
    }

    private string? _validatedRomIdentity;

    private string? ValidateSelectedRom(CopperScreenSettingsDraft draft)
    {
        if (draft.WhdLoadFull)
            return CopperScreenWhdLoadFirmware.IsAvailable(AppContext.BaseDirectory) ? null : CopperScreenWhdLoadFirmware.UnavailableMessage;
        if (draft.KickstartSource == CopperScreenKickstartSource.MinimalDiskBoot)
        {
            if (!CopperScreenBundledMiniRom.Included) return CopperScreenBundledMiniRom.UnavailableMessage;
            var disk = draft.ToStartupOptions(AppContext.BaseDirectory).DriveDiskPaths[0];
            if (string.IsNullOrWhiteSpace(disk)) return null;
            if (!CopperScreenDiskImageArchive.DiskPathExists(disk)) return "Startup disk not found. Choose an existing ADF disk.";
            return ValidateMinimalBootDisk(disk);
        }
        var path = draft.ToStartupOptions(AppContext.BaseDirectory).KickstartRomPath;
        if (string.IsNullOrWhiteSpace(path)) return draft.KickstartSource == CopperScreenKickstartSource.CopperStart ? CopperScreenCopperStartRom.RecoveryFor(draft.Chipset.DisplayChip == DisplayChipModel.AgaLisa) : "Choose a supported native Kickstart ROM to continue.";
        var romFile = CopperScreenDiskImageArchive.TrySplitEntryPath(path, out var archive, out _) ? archive : path;
        if (!File.Exists(romFile)) return draft.KickstartSource == CopperScreenKickstartSource.CopperStart ? "ROM file not found. " + CopperScreenCopperStartRom.RecoveryFor(draft.Chipset.DisplayChip == DisplayChipModel.AgaLisa) : "ROM file not found. Choose an existing native Kickstart ROM.";
        var info = new FileInfo(romFile);
        if (_validatedRomPath == path && _validatedRomWriteTime == info.LastWriteTimeUtc && _validatedRomLength == info.Length &&
            _validatedRomSource == draft.KickstartSource && _validatedRomVersion == draft.RomVersion && _validatedRomA1200 == (draft.Chipset.DisplayChip == DisplayChipModel.AgaLisa)) return _romError;
        _validatedRomPath = path;
        _validatedRomWriteTime = info.LastWriteTimeUtc;
        _validatedRomLength = info.Length;
        _validatedRomSource = draft.KickstartSource;
        _validatedRomVersion = draft.RomVersion;
        _validatedRomA1200 = draft.Chipset.DisplayChip == DisplayChipModel.AgaLisa;
        try
        {
            CopperScreenRomEntry? entry;
            if (draft.KickstartSource == CopperScreenKickstartSource.CopperStart)
            {
                var bytes = CopperScreenCopperStartRom.Read(path, _validatedRomA1200);
                entry = CopperScreenRomIdentity.IdentifyFirmware(path, bytes);
            }
            else if (draft.ExternalMini || draft.ExternalFull)
                CopperScreenKickstartRomArchive.ReadSelectedCopperStart(path, draft.RomVersion, out entry);
            else
            {
                var bytes = CopperScreenKickstartRomArchive.ReadRomImage(path, CopperScreenKickstartSource.KickstartRom, draft.RomVersion);
                CopperScreenKickstartRomArchive.IdentifyNativeVersion(bytes, out entry);
            }
            _validatedRomIdentity = entry?.Identity;
            _romError = null;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or InvalidOperationException or NotSupportedException or ArgumentException)
        { _romError = ex.Message; }
        return _romError;
    }

    private string? _validatedBootDisk, _bootDiskError;
    private DateTime _validatedBootDiskWriteTime;
    private long _validatedBootDiskLength;
    private string? ValidateMinimalBootDisk(string path)
    {
        var backing = CopperScreenDiskImageArchive.TrySplitEntryPath(path, out var archive, out _) ? archive : path;
        var info = new FileInfo(backing);
        if (_validatedBootDisk == path && _validatedBootDiskWriteTime == info.LastWriteTimeUtc && _validatedBootDiskLength == info.Length)
            return _bootDiskError;
        _validatedBootDisk = path;
        _validatedBootDiskWriteTime = info.LastWriteTimeUtc;
        _validatedBootDiskLength = info.Length;
        try
        {
            _ = CopperScreenDiskImageArchive.LoadDiskImage(path);
            _bootDiskError = null;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or InvalidOperationException or NotSupportedException or ArgumentException)
        { _bootDiskError = ex.Message; }
        return _bootDiskError;
    }

    private void ApplyCommittedHostSettings()
    {
        _inputOptions = _committedSettings.Input;
        _presentationOptions = _committedSettings.PresentationOptions;
        _outputVolume = _masterVolumeSlider.Value;
        _outputMuted = _masterMuteBox.IsChecked == true;
        _runtime?.SetInputOptions(_inputOptions);
        _runtime?.SetPresentationOptions(_presentationOptions);
        _runtime?.SetOutputVolume(_outputMuted ? 0 : (float)(_outputVolume / 100));
        if (_presentationOptions.LacedMode != CopperScreenLacedPresentationMode.CrtPhosphor) DisableCrtPhosphorPresentation();
        ApplyPresenterGeometry();
        RebuildGamepadPortBindings();
        ApplyCurrentGamepadSnapshots();
    }

    private void CloseSettingsAfterApply()
    {
        _settingsVisible = false;
        _aiKeyBox?.Clear();
        _settingsWindow.Hide();
        _settingsStartupError = null;
        RefreshCopperBenchUi();
        UpdateSettingsStatus();
        if (_runtime != null) _presenter.Focus();
        else _welcomeStart.Focus();
    }
}
