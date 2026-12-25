/*
 * Copyright (C) 2026 Ilkka Lehtoranta
 * SPDX-License-Identifier: MIT
 */

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Automation;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using CopperPad;
using CopperMod.Amiga.Lightweight;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace CopperScreen;

internal sealed partial class MainWindow : Window
{
	private const int StatusUpdateIntervalMilliseconds = 250;
	// A continuously replenished frame queue must yield to native input. Render
	// priority bypasses Avalonia's input-starvation protection when the host is busy.
	internal static readonly DispatcherPriority FramePresentationPriority = DispatcherPriority.Background;
	private const double DebuggerPanelWidth = 1120;
	private const double DebuggerLeftColumnWidth = 500;
	private const double SettingsNavigationWidth = 172;
	private const double SettingsRowLabelWidth = 166;
	private static readonly string[] SettingsPageTitles =
	[
		"Profiles",
		"Setup",
		"Memory",
		"Storage",
		"Display",
		"Audio",
		"Input",
		"CopperPlay",
		"Streaming",
		"Run-ahead"
	];
	private readonly Button?[] _driveSaveAdfButtons = new Button?[4];
	private readonly Button?[] _driveEjectButtons = new Button?[4];
	private readonly TextBlock?[] _driveActionNotes = new TextBlock?[4];
	private readonly TextBlock?[] _driveUnsavedNotes = new TextBlock?[4];
	private readonly Control?[] _driveMediaRows = new Control?[4];
	internal static readonly string[] AmigaDiskImagePickerPatterns = ["*.adf", "*.adz", "*.gz", "*.dms", "*.ipf", "*.scp", "*.zip"];
	private sealed record ArchiveDiskAssignmentDialogResult(CopperScreenDriveDiskAssignment[] Assignments, int FloppyDriveCount);
	private sealed record ArchiveEntryChoice(string Label, string? DiskPath)
	{
		public override string ToString() => Label;
	}

	private long _presentedFrames;
	private CopperScreenRuntime? _runtime;
    private readonly CopperScreenFrameNotification _frameNotification;
	private readonly CopperBenchViewModel _bench;
	private readonly CopperControllerHost _gamepadHost;
	private readonly FramebufferPresenter _presenter;
	private readonly Grid _root;
	private readonly Border _toolbar;
	private readonly SettingsWindow _settingsWindow;
	private readonly Border _benchPanel;
	private readonly Border _debuggerPanel;
	private readonly Border _gamepadAssignmentOverlay;
	private readonly TextBlock _ledFilterStatus;
	private readonly TextBlock _cpuPcStatus;
	private readonly TextBlock _lastPcStatus;
	private readonly TextBlock _frameStatus;
	private readonly TextBlock _perfStatus;
	private Border _perfStatusBox = null!;
	private readonly TextBlock _faultMessage = new() { TextWrapping = TextWrapping.Wrap, Foreground = Brushes.White };
	private readonly Border _faultBanner;
	private readonly TextBlock[] _driveStatusTexts = new TextBlock[4];
	private readonly Border[] _driveStatusBoxes = new Border[4];
	private readonly Button[] _driveStatusButtons = new Button[4];
	private Border _ledFilterBox = null!;
	private readonly TextBlock _benchPath;
	private readonly TextBlock _benchDetails;
	private readonly TextBlock _debuggerTitle;
	private readonly TextBlock _debuggerMessage;
	private readonly TextBlock _debuggerRegisters;
	private readonly ListBox _debuggerDisassembly;
	private readonly TextBlock _debuggerStack;
	private readonly TextBlock _debuggerDevices;
	private readonly Button _benchToggleButton;
	private readonly Button _pauseButton;
	private readonly Button _numpadModeButton;
	private readonly Button _fullscreenButton;
	private readonly Button _overscanButton;
	private readonly Button _writeProtectButton;
	private readonly Button _settingsButton;
	private readonly StackPanel _entryList;
	private readonly CopperScreenStartupOptions _initialStartupOptions;
	private CopperScreenSettingsDraft _settingsDraft;
	private CopperScreenInputOptions _inputOptions = CopperScreenInputOptions.Default;
	private readonly CopperScreenKeyboardJoystick[] _keyboardPorts = [new(), new()];
	private readonly Dictionary<string, string> _gamepadProfileIdsByControllerId = new(StringComparer.Ordinal);
	private readonly Dictionary<string, CopperController> _gamepadControllersById = new(StringComparer.Ordinal);
	private readonly Dictionary<string, int> _gamepadPortMasksByControllerId = new(StringComparer.Ordinal);
	private readonly Dictionary<string, CopperScreenJoystickActions> _lastGamepadActionsByControllerId = new(StringComparer.Ordinal);
	private readonly HashSet<string> _connectedGamepadControllerIds = new(StringComparer.Ordinal);
	private readonly HashSet<string> _queuedGamepadAssignmentControllerIds = new(StringComparer.Ordinal);
	private readonly HashSet<string> _ignoredGamepadAssignmentControllerIds = new(StringComparer.Ordinal);
	private readonly List<string> _gamepadControllerIdsToRemove = new();
	private readonly object _gamepadInputGate = new();
	private readonly Action _applyPendingGamepadInputsAction;
	private bool _gamepadInputPostQueued;
	private TextBlock _gamepadAssignmentTitle = null!;
	private TextBlock _gamepadAssignmentDetails = null!;
	private TextBlock _gamepadAssignmentPort1 = null!;
	private TextBlock _gamepadAssignmentPort2 = null!;
	private string? _activeGamepadAssignmentControllerId;
	private readonly HashSet<string> _neutralGamepads = new(StringComparer.Ordinal);
	private TextBlock _settingsStatus = null!;
	private Button _settingsCloseButton = null!;
	private Button _settingsStartButton = null!;
	private ContentControl _settingsPageHost = null!;
	private Control[] _settingsPages = Array.Empty<Control>();
	private Button[] _settingsNavigationButtons = Array.Empty<Button>();
	private int _settingsPageIndex;
	private string? _settingsStartupError;
	private ListBox _profileList = null!;
	private TextBlock _profileDirectoryText = null!;
	private TextBox _profileIdBox = null!;
	private TextBox _profileNameBox = null!;
	private TextBox _profileDescriptionBox = null!;
	private TextBox _kickstartRomBox = null!;
	private ComboBox _cpuBackendBox = null!;
	private ComboBox _engineBox = null!;
	private ComboBox _agnusModelBox = null!, _chipRamBox = null!, _deniseModelBox = null!;
	private TextBox _pseudoFastRamBox = null!;
	private TextBox _pseudoFastBaseBox = null!;
	private TextBox _realFastRamBox = null!;
	private TextBox _realFastBaseBox = null!;
	private TextBox _rtgVramBox = null!;
	private CheckBox _rtcEnabledBox = null!;
	private ComboBox _floppyDriveCountBox = null!;
    private readonly ComboBox[] _floppyDriveTypeBoxes = new ComboBox[4];
	private readonly TextBox[] _drivePathBoxes = new TextBox[4];
	private readonly Button[] _driveBrowseButtons = new Button[4];
	private readonly CheckBox[] _driveWriteProtectBoxes = new CheckBox[4];
	private CheckBox _floppySoundsEnabledBox = null!;
	private ComboBox _floppySoundModeBox = null!;
	private TextBox _floppySoundPackBox = null!;
	private TextBox _floppySoundVolumeBox = null!;
	private ComboBox _lacedPresentationModeBox = null!;
	private ComboBox _pixelAspectModeBox = null!;
	private ComboBox _port1ControllerBox = null!;
	private ComboBox _port2ControllerBox = null!;
	private ComboBox _controllerProfileChooser = null!;
	private TextBox _controllerProfileNameBox = null!;
	private ComboBox _controllerProfileKindBox = null!;
	private bool _settingsVisible;
	private bool _updatingSettingsUi;
	private long _lastSeenFrameNumber;
	private long _lastStatusUpdateTick;
	private CopperScreenState _latestState;
	private readonly HashSet<AmigaRawKey> _pressedAmigaKeys = new HashSet<AmigaRawKey>();
	private NumpadInputMode _numpadMode = NumpadInputMode.Joystick;
	private bool _showFullOverscan = true;
	private double? _lastMouseX;
	private double? _lastMouseY;
	private double _mouseDeltaRemainderX;
	private double _mouseDeltaRemainderY;
	private bool _mouseGrabActive;
	private bool _mouseGrabWaitingForCenter;
	private bool _mouseGrabRecenterPending;
	private IPointer? _mouseGrabPointer;
	private bool _mouseGrabRecapturePending;
	private Point? _mouseGrabCenterFramebufferPoint;
	private PixelPoint? _mouseGrabCenterScreenPoint;
	private CopperScreenDebugSnapshot? _visibleDebugSnapshot;
	private int _presentationQueued;
	private DispatcherOperation? _postedFrame;
	private long _nextFrameTurn;
	private readonly System.Threading.Timer _frameTurnTimer;
	private double _lastPresenterUpdateMilliseconds;
	private double _lastPresentationFrameMilliseconds;
	private volatile bool _isClosed;
	private bool _startupLayoutCompleted;
	private CopperScreenPresentationGeometry _presenterGeometry = new(358, 285, 320, 256, 2, 2, true, false);
	private readonly CrtPhosphorComposer _crtPhosphor = new();
	private bool _crtPhosphorAnimationQueued;

	public MainWindow(string[] args, CopperScreenRecentSession? recentSession = null, CopperScreenAiKeyVault? aiVault = null)
	{
        var whdLoadFile = args is [var game] && CopperScreenWhdLoadLaunch.IsGame(game) ? game : null;
        if (whdLoadFile != null) args = [];
        _frameNotification = new(PostFramePresentation);
		_frameTurnTimer = new System.Threading.Timer(_ => CheckFrameTurn(), null, Timeout.Infinite, Timeout.Infinite);
		_recentSession = recentSession ?? new(CopperScreenRecentSession.DefaultDirectory);
        _aiVault = aiVault;
        StartupHardDiskBackupCleanup = CopperScreenHardDiskBackupCleanup.Cleanup(_recentSession.DataDirectory);
		Title = "CopperScreen";
		FontSize = 14;
		MinWidth = 712;
		Background = Surface;
		Icon = LoadWindowIcon();
		// Start with room for the content and side controls, bounded by this monitor.
		var startupScreen = Screens.Primary;
		Width = Math.Min(1040, startupScreen == null ? 1040 : startupScreen.WorkingArea.Width / startupScreen.Scaling - 32);
		Height = Math.Min(760, startupScreen == null ? 760 : startupScreen.WorkingArea.Height / startupScreen.Scaling - 64);
		SizeToContent = SizeToContent.Manual;
		Focusable = true;
		var migrationError = CopperScreenProfileStore.MigrateLegacyProfiles(AppContext.BaseDirectory, _recentSession.DataDirectory);
		_initialStartupOptions = CopperScreenStartupOptions.Parse(args, AppContext.BaseDirectory, userDataDirectory: _recentSession.DataDirectory);
		_settingsDraft = CopperScreenSettingsDraft.FromStartupOptions(_initialStartupOptions);
		var lastMachine = args.Length == 0 ? _recentSession.LoadMachine(AppContext.BaseDirectory) : null;
		if (lastMachine != null)
			_settingsDraft = lastMachine;
		else if (args.Length == 0 && _initialStartupOptions.Error == null && CopperScreenBundledCopperzoid.Floppy != null)
			_settingsDraft = CopperScreenLaunchWorkflow.SelectStartChoice(_settingsDraft,
				CopperScreenBootMethods.Choice(CopperScreenMachinePresets.Identify(_settingsDraft), CopperScreenBootMethod.CopperStart));
		if (args.Length == 0)
			_settingsDraft = _recentSession.RestoreDisks(_recentSession.RestoreKickstart(_settingsDraft), clearIfMissing: false);
		// A saved native setup can still be waiting for a ROM. Do not silently
		// select the bundled firmware after the user has configured the model.
		if (lastMachine == null && !_initialStartupOptions.HasExplicitProfile && _initialStartupOptions.Error == null)
			CopperScreenLaunchWorkflow.UseDefaultRom(_settingsDraft);
		_outputVolume = _recentSession.Volume;
		_outputMuted = _recentSession.Muted;
		_settingsStartupError = _initialStartupOptions.Error ?? migrationError ?? _recentSession.LastError;
		if (args.Length == 0)
		{
			try { _settingsDraft = CopperScreenBundledCopperOs.PrepareForLaunch(_settingsDraft, _recentSession.DataDirectory); }
			catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
			{ _settingsStartupError = ex.Message; }
		}
		_committedSettings = _settingsDraft.Clone();
		_presentationOptions = _settingsDraft.PresentationOptions;
		_settingsPageIndex = 1;
		_inputOptions = _settingsDraft.Input;
		if (_initialStartupOptions.HasExplicitProfile)
		{
			try
			{
				_runtime = CopperScreenRuntime.Create(_initialStartupOptions, lowLatency: _recentSession.LowLatency,
					streamingPreferences: _recentSession.Streaming, runAheadFields: _recentSession.RunAheadFields);
				_activeStreaming = _recentSession.Streaming;
				_latestState = _runtime.CurrentState;
			}
			catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or NotSupportedException or IOException or InvalidDataException or UnauthorizedAccessException)
			{
				_settingsStartupError = ex.Message;
				_latestState = CreateIdleState(_settingsDraft);
				_settingsVisible = true;
			}
		}
		else
		{
			_latestState = CreateIdleState(_settingsDraft);
		}

		_bench = new CopperBenchViewModel();
		_gamepadHost = new CopperControllerHost(new HidSharpControllerProvider(new HidSharpControllerProviderOptions
		{
			RequireGameControllerUsage = true
		}));
		_gamepadHost.ControllersChanged += OnGamepadControllersChanged;
		_applyPendingGamepadInputsAction = ApplyPendingGamepadInputs;

		_presenter = new FramebufferPresenter(
			_runtime?.Width ?? CopperScreenDefaults.PalHighResWidth,
			_runtime?.Height ?? CopperScreenDefaults.PalHighResHeight)
		{
			Focusable = true,
			Cursor = new Cursor(StandardCursorType.None),
			HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch,
			VerticalAlignment = Avalonia.Layout.VerticalAlignment.Stretch
		};
		_presenterGeometry = _runtime?.PresentationGeometry ?? _presenterGeometry;
		ApplyPresenterGeometry();
		ApplyPresenterViewport();
		_ledFilterStatus = CreateToolbarTextBlock(fontSize: 10, textAlignment: TextAlignment.Center);
		_cpuPcStatus = CreateToolbarTextBlock(fontSize: 10, textAlignment: TextAlignment.Center);
		_lastPcStatus = CreateToolbarTextBlock(fontSize: 10, textAlignment: TextAlignment.Center);
		_frameStatus = CreateToolbarTextBlock(fontSize: 10, textAlignment: TextAlignment.Center);
		_perfStatus = CreateToolbarTextBlock(fontSize: 10, textAlignment: TextAlignment.Center);
		_benchPath = new TextBlock();
		_benchDetails = new TextBlock();
		_debuggerTitle = new TextBlock();
		_debuggerMessage = new TextBlock();
		_debuggerRegisters = new TextBlock();
		_debuggerDisassembly = new ListBox();
		_debuggerStack = new TextBlock();
		_debuggerDevices = new TextBlock();
		_benchToggleButton = CreateToolbarButton("Bench", ToggleCopperBench, "Show or hide the CopperBench overlay");
		_pauseButton = CreateToolbarButton("Pause", TogglePause, "Pause or resume emulation");
		_numpadModeButton = CreateToolbarButton("Keyboard: joystick controls", ToggleNumpadMode, "Switch mapped keyboard keys between joystick controls and Amiga keys (NumLock)");
		_fullscreenButton = CreateToolbarButton("Full", ToggleFullscreen, "Toggle fullscreen mode");
		_overscanButton = CreateToolbarButton("Crop", ToggleOverscan, "Toggle between full overscan and cropped display");
		_settingsButton = CreateToolbarButton("Settings", ToggleSettings, "Show emulator settings");
		_writeProtectButton = CreateToolbarButton("WP ON", async () =>
		{
			await ToggleWriteProtectAsync().ConfigureAwait(true);
		}, "Toggle DF0: write protection");
		_entryList = new StackPanel { Orientation = Orientation.Vertical, Spacing = 2 };
		_root = new Grid
		{
			ColumnDefinitions = new ColumnDefinitions("*,0"),
			RowDefinitions =
			{
				new RowDefinition(GridLength.Auto),
				new RowDefinition(new GridLength(1, GridUnitType.Star)),
				new RowDefinition(GridLength.Auto)
			}
		};
		_benchPanel = CreateCopperBenchPanel();
		_debuggerPanel = CreateDebuggerPanel();
		_toolbar = CreateToolbar();
		_statusBar = CreateStatusBar();
		_idlePanel = CreateIdlePanel();
		Grid.SetRow(_statusBar, 2);
		Grid.SetRow(_idlePanel, 1);
		_settingsWindow = CreateSettingsWindow();
		_gamepadAssignmentOverlay = CreateGamepadAssignmentOverlay();
		_root.Children.Add(_presenter);
		_root.Children.Add(_idlePanel);
		_root.Children.Add(_statusBar);
		_root.Children.Add(_benchPanel);
		_root.Children.Add(_debuggerPanel);
		_root.Children.Add(_toolbar);
		_root.Children.Add(_gamepadAssignmentOverlay);
		_root.Children.Add(CreateRestartNotice());
		_faultBanner = new Border
		{
			Child = _faultMessage, IsVisible = false, IsHitTestVisible = false,
			Background = new SolidColorBrush(Color.FromRgb(100, 28, 20)),
			Padding = new Thickness(12), Margin = new Thickness(12),
			HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Bottom
		};
		Grid.SetRowSpan(_faultBanner, 2);
		_root.Children.Add(_faultBanner);
		Content = _root;
		ConfigureDiskDrop(_presenter, 0);
		ConfigureDiskDrop(_idlePanel, 0, bootWhenIdle: true);
		ApplyWindowPresentationMode();
		RefreshCopperBenchUi();
		RefreshDebuggerUi(_latestState.DebugSnapshot);
		RefreshSettingsUi();
		if (_runtime != null)
		{
			_runtime.FramePublished += QueueFramePresentation;
			_runtime.HostClipboardTextChanged += PublishGuestClipboardText;
			_runtime.HostClipboardImageChanged += PublishGuestClipboardImage;
			_runtime.RecordingFailed += ShowRecordingFailure;
		}

		Opened += (_, _) =>
		{
			// Preserve user resizing, maximization and fullscreen restoration.
			SizeToContent = SizeToContent.Manual;
			ApplyWindowPresentationMode();
			if (_settingsVisible)
			{
				ShowSettingsWindow();
			}
			else
			{
				if (_runtime != null) _presenter.Focus();
				else _welcomeRomButton.Focus();
			}

			_runtime?.SetOutputVolume(_outputMuted ? 0 : (float)(_outputVolume / 100));
			_runtime?.Start();
			if (_runtime != null) RememberCurrentSession();
			_ = QueueHostClipboardTextAsync();
			StartGamepadHost();
			PresentNextFrame(forceStatus: true);
            if (whdLoadFile != null) _ = OpenWhdLoadAsync(whdLoadFile);
		};
		_presenter.PointerMoved += (_, args) => UpdateMousePort(args);
		_presenter.PointerPressed += (_, args) =>
		{
			_presenter.Focus();
			if (BeginMouseGrab(args))
			{
				UpdateMouseButtons(args);
			}
			else
			{
				UpdateMousePort(args);
			}

			args.Handled = true;
#if COPPERSCREEN_LIVE_PROBE
            // A forced refresh here can repaint the old picture before the
            // owner has applied the button. Let the next publication drive it.
            if (LivePrediction.Guarded) return;
#endif
			if (_runtime?.DeferInputPresentation != true) PresentFrame(catchUpAudio: false);
		};
		_presenter.PointerReleased += (_, args) =>
		{
			UpdateMousePort(args);
			if (_mouseGrabPointer == args.Pointer)
			{
				PreserveMouseGrabOnButtonRelease(args.Pointer);
			}
			args.Handled = true;
#if COPPERSCREEN_LIVE_PROBE
            // A forced refresh here can repaint the old picture before the
            // owner has applied the button. Let the next publication drive it.
            if (LivePrediction.Guarded) return;
#endif
			if (_runtime?.DeferInputPresentation != true) PresentFrame(catchUpAudio: false);
		};
		_presenter.PointerExited += (_, _) =>
		{
			if (!_mouseGrabActive)
			{
				ResetMouseTracking();
			}
		};
		KeyDown += OnKeyDown;
		KeyUp += OnKeyUp;
		_presenter.LostFocus += (_, _) => ReleaseInteractiveInput();
		_presenter.PointerCaptureLost += (_, args) =>
		{
			if (!_mouseGrabRecapturePending || _mouseGrabPointer != args.Pointer || args.Pointer.Captured != null)
			{
				ReleaseInteractiveInput();
			}
		};
		PropertyChanged += (_, args) =>
		{
			if (args.Property == WindowStateProperty)
			{
				RefreshCopperBenchUi();
			}
		};
		Deactivated += (_, _) => ReleaseInteractiveInput();
		Closing += async (_, args) =>
		{
			if (_checkingDiskChanges) { args.Cancel = true; return; }
			if (_applyingSettings)
			{
				args.Cancel = true;
				CancelWhdLoadPreparation(close: true);
				return;
			}
			RememberSettingsEdits();
			if (!_allowDiscardOnClose && _runtime != null)
			{
				args.Cancel = true;
				_checkingDiskChanges = true;
				try
				{
                    var wasPaused = _runtime.CurrentState.IsPaused;
                    if (!wasPaused) await _runtime.TogglePausedAsync();
                    var persisted = await _runtime.SavePersistentStorageAsync();
                    if (!persisted.Success)
                    {
                        SetSettingsError(persisted.Message); ShowDiskFeedback(persisted.Message, false);
                        var workspace = CopperOsWorkspace.IsWorkspace(_committedSettings.DriveDiskPaths[0]);
                        var recovery = workspace ? " Keep this session open and use Export workspace to save elsewhere. Discard keeps the last complete checkpoint."
                            : " Direct hard-disk and shared-folder writes already made cannot be undone. Keep open and restore storage access, or close despite the error; unflushed changes may be lost.";
                        if (!await ConfirmDiscardOnCloseAsync(persisted.Message + recovery, directStorage: !workspace))
                        {
                            if (!wasPaused) await _runtime.TogglePausedAsync();
                            return;
                        }
                        await _runtime.DiscardPersistentStorageAsync();
                        await CompleteShutdownAsync(); return;
                    }
					var state = _runtime.CurrentState;
					if (state.Drives.Any(d => d.HasUnsavedChanges) && !await ConfirmDiscardOnCloseAsync())
					{
						if (!wasPaused) await _runtime.TogglePausedAsync();
						return;
					}
					await CompleteShutdownAsync();
				}
				finally { _checkingDiskChanges = false; }
				return;
			}
			if (!_allowDiscardOnClose && _gamepadHost.GetControllers().Count > 0)
			{
				args.Cancel = true;
				_checkingDiskChanges = true;
				try { await CompleteShutdownAsync(); }
				finally { _checkingDiskChanges = false; }
				return;
			}
			_isClosed = true;
			DisableCrtPhosphorPresentation();
			_settingsWindow.AllowClose = true;
			_settingsWindow.Close();
		};
		Closed += (_, _) =>
        {
			_isClosed = true;
            _frameNotification.Dispose();
            _frameTurnTimer.Dispose();
			if (_runtime is { } runtime)
			{
				_runtime = null;
				runtime.FramePublished -= QueueFramePresentation;
				runtime.HostClipboardTextChanged -= PublishGuestClipboardText;
				runtime.HostClipboardImageChanged -= PublishGuestClipboardImage;
				runtime.RecordingFailed -= ShowRecordingFailure;
				try { runtime.Dispose(); }
				catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or AggregateException)
				{ CopperScreenCrashLog.WriteException("Storage shutdown after explicit close", ex, ex); }
			}

#if LOCAL_LATENCY
            LocalLatency.Save();
#endif
			_gamepadHost.ControllersChanged -= OnGamepadControllersChanged;
			_gamepadHost.Dispose();
            EndWhdLoadLaunch();
		};
	}

	protected override void OnResized(WindowResizedEventArgs e)
	{
		base.OnResized(e);
		if (_faultBanner != null) ApplyWindowPresentationMode();
		if (!_startupLayoutCompleted && e.Reason == WindowResizeReason.Layout && _root != null)
		{
			// Avalonia's first SizeToContent pass arranges against the previous
			// client size, then resizes the native window. Finish the resulting
			// layout here, before Show starts rendering those stale bounds.
			_startupLayoutCompleted = true;
			UpdateLayout();
		}
	}

	private static CopperScreenState CreateIdleState(CopperScreenSettingsDraft draft)
	{
		var drives = new CopperScreenDriveState[4];
		for (var i = 0; i < drives.Length; i++)
		{
			var connected = i < draft.FloppyDriveCount;
			var path = draft.DriveDiskPaths[i];
			drives[i] = new CopperScreenDriveState(
				i,
				connected,
				connected && !string.IsNullOrWhiteSpace(path),
				string.IsNullOrWhiteSpace(path) ? "No disk" : Path.GetFileName(path),
				string.IsNullOrWhiteSpace(path) ? null : path,
				0,
				0,
				false,
				false,
				draft.DriveWriteProtected[i] ?? true,
				false);
		}

		return new CopperScreenState(
			draft.DisplayName,
			string.IsNullOrWhiteSpace(draft.DriveDiskPaths[0]) ? "No disk" : Path.GetFileName(draft.DriveDiskPaths[0]) ?? "No disk",
			draft.DriveDiskPaths[0],
			new CopperScreenCpuState(0, 0, 0),
			drives,
			null,
			"settings",
			false,
			false,
			false,
			false,
			false,
			false,
			0,
			0,
			0,
			0,
			0,
			0,
			0,
			0,
			2,
			0,
			0,
			0,
			0,
			0,
			0,
			0,
			0,
			0,
			false,
			0);
	}

	private void StartGamepadHost()
	{
		try
		{
			_gamepadHost.Start();
			SyncGamepadControllers();
		}
		catch (Exception ex) when (ex is IOException or InvalidDataException or InvalidOperationException or TimeoutException or UnauthorizedAccessException or NotSupportedException)
		{
			SetSettingsError("Gamepad scan failed: " + ex.Message);
		}
	}

	private void OnGamepadControllersChanged(object? sender, CopperControllersChangedEventArgs args)
		=> Dispatcher.UIThread.Post(() =>
		{
			if (_isClosed) return;
			try
			{
				SyncGamepadControllers();
			}
			catch (Exception ex)
			{
				SetSettingsError("Gamepad refresh failed: " + ex.Message);
			}
		});

	private void SyncGamepadControllers()
	{
		var controllers = _gamepadHost.GetControllers();
		_connectedGamepadControllerIds.Clear();
		var connected = controllers.Where(c => CopperScreenGamepadInput.IsJoystickController(c.Info))
			.Select(c => CopperScreenGamepadInput.CreateProfile(c.Info)).ToArray();
		_settingsDraft.Input = CopperScreenGamepadInput.Reconnect(_settingsDraft.Input, connected);
		_committedSettings.Input = CopperScreenGamepadInput.Reconnect(_committedSettings.Input, connected);
		foreach (var controller in controllers)
		{
			if (!CopperScreenGamepadInput.IsJoystickController(controller.Info))
			{
				continue;
			}

			var profile = CopperScreenGamepadInput.CreateProfile(controller.Info);
			_connectedGamepadControllerIds.Add(controller.Info.Id);
			_gamepadProfileIdsByControllerId[controller.Info.Id] = profile.Id;
			AttachGamepadController(controller);
			QueueGamepadAssignmentIfNeeded(controller, profile.Id);
		}

		RemoveDisconnectedGamepadControllers();
		if (_activeGamepadAssignmentControllerId is { } active)
			RefreshGamepadAssignmentOverlayText(_gamepadControllersById[active]);
		// Setting input options releases active controls. An unrelated change
		// to the list of available devices must leave both live ports alone.
		var old = _inputOptions;
		_inputOptions = _committedSettings.Input;
		if (old.Port1ProfileId != _inputOptions.Port1ProfileId || old.Port2ProfileId != _inputOptions.Port2ProfileId)
			_runtime?.SetInputOptions(_inputOptions);
		if (_port1ControllerBox != null)
		{
			RefreshControllerSelectors();
		}

		RebuildGamepadPortBindings();
		ApplyCurrentGamepadSnapshots();
		TryShowNextGamepadAssignmentOverlay();
	}

	private void AttachGamepadController(CopperController controller)
	{
		if (_gamepadControllersById.TryGetValue(controller.Info.Id, out var existing) &&
			ReferenceEquals(existing, controller))
		{
			return;
		}

		if (existing != null)
		{
			existing.ElementChanged -= OnGamepadElementChanged;
			existing.ProfileChanged -= OnGamepadProfileChanged;
		}

		_gamepadControllersById[controller.Info.Id] = controller;
		controller.ElementChanged += OnGamepadElementChanged;
		controller.ProfileChanged += OnGamepadProfileChanged;
	}

	private void RemoveDisconnectedGamepadControllers()
	{
		_gamepadControllerIdsToRemove.Clear();
		foreach (var controllerId in _gamepadControllersById.Keys)
		{
			if (!_connectedGamepadControllerIds.Contains(controllerId))
			{
				_gamepadControllerIdsToRemove.Add(controllerId);
			}
		}

		foreach (var controllerId in _gamepadControllerIdsToRemove)
		{
			if (_gamepadControllersById.Remove(controllerId, out var controller))
			{
				controller.ElementChanged -= OnGamepadElementChanged;
				controller.ProfileChanged -= OnGamepadProfileChanged;
			}

			_gamepadProfileIdsByControllerId.Remove(controllerId);
			_gamepadPortMasksByControllerId.Remove(controllerId);
			_lastGamepadActionsByControllerId.Remove(controllerId);
			_queuedGamepadAssignmentControllerIds.Remove(controllerId);
			_neutralGamepads.Remove(controllerId);
			if (string.Equals(_activeGamepadAssignmentControllerId, controllerId, StringComparison.Ordinal))
			{
				_activeGamepadAssignmentControllerId = null;
				_gamepadAssignmentOverlay.IsVisible = false;
			}
		}
	}

	private void RebuildGamepadPortBindings()
	{
		_gamepadPortMasksByControllerId.Clear();
		_lastGamepadActionsByControllerId.Clear();
		for (var portIndex = 0; portIndex < _keyboardPorts.Length; portIndex++)
		{
			var profile = _inputOptions.GetProfileForPort(portIndex + 1);
			if (profile.Kind != CopperScreenControllerKind.Gamepad) continue;
			if (!CopperScreenGamepadInput.TryFindControllerIdForProfile(profile.Id,
				_gamepadProfileIdsByControllerId, out var controllerId))
			{
				// Release a removed gamepad without dropping a held mouse
				// button or a keyboard joystick on the other port.
				SetJoystickPort(portIndex, CopperScreenJoystickActions.None);
				continue;
			}

			_queuedGamepadAssignmentControllerIds.Remove(controllerId);
			_neutralGamepads.Remove(controllerId);
			if (_activeGamepadAssignmentControllerId == controllerId)
			{
				_activeGamepadAssignmentControllerId = null;
				_gamepadAssignmentOverlay.IsVisible = false;
			}
			var portMask = 1 << portIndex;
			_gamepadPortMasksByControllerId.TryGetValue(controllerId, out var controllerPortMask);
			_gamepadPortMasksByControllerId[controllerId] = controllerPortMask | portMask;
		}
	}

	[HotPath]
	private void OnGamepadElementChanged(object? sender, CopperElementChangedEventArgs args)
		=> QueueGamepadInput();

	[HotPath]
	private void OnGamepadProfileChanged(object? sender, CopperProfileChangedEventArgs args)
		=> QueueGamepadInput();

	[HotPath]
	private void QueueGamepadInput()
    {
#if LOCAL_LATENCY
        LocalLatency.Mark("gamepad");
#endif
		if (_isClosed) return;
		lock (_gamepadInputGate)
		{
			if (_gamepadInputPostQueued)
			{
				return;
			}

			_gamepadInputPostQueued = true;
		}

		Dispatcher.UIThread.Post(_applyPendingGamepadInputsAction);
	}

	private void ApplyPendingGamepadInputs()
	{
		if (_isClosed) return;
		lock (_gamepadInputGate)
		{
			_gamepadInputPostQueued = false;
		}

		ApplyCurrentGamepadSnapshots();
	}

	private void ApplyCurrentGamepadSnapshots()
	{
		foreach (var controller in _gamepadControllersById.Values)
		{
			ApplyGamepadSnapshot(controller);
		}
	}

	private void ApplyGamepadSnapshot(CopperController controller)
	{
		if (_settingsVisible && _controllerProfileChooser.SelectedItem is CopperScreenControllerProfile selected &&
			_gamepadProfileIdsByControllerId.TryGetValue(controller.Info.Id, out var selectedId) && selected.Id == selectedId)
		{
			var state = controller.GetSnapshot();
			_padCapture?.Invoke(state);
			var active = selected.Gamepad.GetActions(state);
			for (var i = 0; i < _bindingLabels.Length; i++)
				_bindingLabels[i].Foreground = ((int)active & (1 << i)) != 0 ? Accent : CopperScreenAppearance.Text;
			return;
		}
		if (_settingsVisible || !IsActive) return;
		if (_runtime == null)
		{
			return;
		}

		if (IsGamepadAssignmentOverlayVisible() &&
			(string.Equals(_activeGamepadAssignmentControllerId, controller.Info.Id, StringComparison.Ordinal) ||
			 _queuedGamepadAssignmentControllerIds.Contains(controller.Info.Id)))
		{
			ApplyGamepadAssignmentSnapshot(controller);
			return;
		}

		if (!_gamepadPortMasksByControllerId.TryGetValue(controller.Info.Id, out var portMask))
		{
			return;
		}

		var snapshot = controller.GetSnapshot();
		var profile = _inputOptions.GetProfileForPort((portMask & 1) != 0 ? 1 : 2);
		var actions = profile.Gamepad.GetActions(snapshot);
		if (_lastGamepadActionsByControllerId.TryGetValue(controller.Info.Id, out var previousActions) &&
			previousActions == actions)
		{
			return;
		}

		_lastGamepadActionsByControllerId[controller.Info.Id] = actions;
		for (var portIndex = 0; portIndex < _keyboardPorts.Length; portIndex++)
		{
			if ((portMask & (1 << portIndex)) != 0)
			{
				SetJoystickPort(portIndex, actions);
			}
		}
	}

	private void QueueGamepadAssignmentIfNeeded(CopperController controller, string profileId)
	{
		if (_ignoredGamepadAssignmentControllerIds.Contains(controller.Info.Id) ||
			_queuedGamepadAssignmentControllerIds.Contains(controller.Info.Id) ||
			string.Equals(_activeGamepadAssignmentControllerId, controller.Info.Id, StringComparison.Ordinal) ||
			IsGamepadProfileAssigned(profileId))
		{
			return;
		}

		_queuedGamepadAssignmentControllerIds.Add(controller.Info.Id);
		ObserveNeutral(controller.GetSnapshot());
	}

	private bool IsGamepadProfileAssigned(string profileId)
		=> string.Equals(_settingsDraft.Input.Port1ProfileId, profileId, StringComparison.OrdinalIgnoreCase) ||
			string.Equals(_settingsDraft.Input.Port2ProfileId, profileId, StringComparison.OrdinalIgnoreCase);

	private void TryShowNextGamepadAssignmentOverlay()
	{
		if (!CanShowGamepadAssignmentOverlay())
		{
			RefreshGamepadAssignmentOverlayVisibility();
			return;
		}

		if (_activeGamepadAssignmentControllerId != null)
		{
			RefreshGamepadAssignmentOverlayVisibility();
			return;
		}

		while (_queuedGamepadAssignmentControllerIds.Count > 0)
		{
			var controllerId = _queuedGamepadAssignmentControllerIds.First();
			_queuedGamepadAssignmentControllerIds.Remove(controllerId);
			if (!_gamepadControllersById.TryGetValue(controllerId, out var controller) ||
				!_gamepadProfileIdsByControllerId.TryGetValue(controllerId, out var profileId) ||
				_ignoredGamepadAssignmentControllerIds.Contains(controllerId) ||
				IsGamepadProfileAssigned(profileId))
			{
				continue;
			}

			_activeGamepadAssignmentControllerId = controllerId;
			RefreshGamepadAssignmentOverlayText(controller);
			RefreshGamepadAssignmentOverlayVisibility();
			ObserveNeutral(controller.GetSnapshot());
			return;
		}

		RefreshGamepadAssignmentOverlayVisibility();
	}

	private bool CanShowGamepadAssignmentOverlay()
		=> _runtime != null &&
			!_settingsVisible &&
			!_bench.IsOverlayVisible &&
			_visibleDebugSnapshot == null;

	private void RefreshGamepadAssignmentOverlayVisibility()
	{
		_gamepadAssignmentOverlay.IsVisible = _activeGamepadAssignmentControllerId != null && CanShowGamepadAssignmentOverlay();
	}

	private bool IsGamepadAssignmentOverlayVisible()
		=> _activeGamepadAssignmentControllerId != null && _gamepadAssignmentOverlay.IsVisible;

	private void RefreshGamepadAssignmentOverlayText(CopperController controller)
	{
		_gamepadAssignmentTitle.Text = "Assign Gamepad";
		var id = _gamepadProfileIdsByControllerId[controller.Info.Id];
		var profile = _settingsDraft.Input.ControllerProfiles.FirstOrDefault(p => p.Id == id)
			?? CopperScreenGamepadInput.CreateProfile(controller.Info);
		_gamepadAssignmentDetails.Text = profile + Environment.NewLine +
			(_queuedGamepadAssignmentControllerIds.Count == 0
				? "Move left or right to choose an Amiga joystick port."
				: "Move any unassigned gamepad left or right to choose its port.");
		_gamepadAssignmentPort1.Text = "Move left" + Environment.NewLine + "Port 1" + Environment.NewLine + "Currently: " + GetPortAssignmentDisplayName(1);
		_gamepadAssignmentPort2.Text = "Move right" + Environment.NewLine + "Port 2" + Environment.NewLine + "Currently: " + GetPortAssignmentDisplayName(2);
	}

	private string GetPortAssignmentDisplayName(int port)
		=> _settingsDraft.Input.GetProfileForPort(port).ToString();

	private void ObserveNeutral(CopperControllerSnapshot snapshot)
	{
		if (snapshot.IsConnected && (CopperScreenGamepadInput.GetActions(snapshot) &
			(CopperScreenJoystickActions.Left | CopperScreenJoystickActions.Right)) == 0)
			_neutralGamepads.Add(snapshot.ControllerId);
	}

	private void ApplyGamepadAssignmentSnapshot(CopperController controller)
	{
		// Enumeration order is invisible to the players. The first neutral
		// unassigned device moved by a player should claim that port.
		var id = controller.Info.Id;
		if (!_gamepadProfileIdsByControllerId.TryGetValue(id, out var profileId) ||
			IsGamepadProfileAssigned(profileId)) return;
		var snapshot = controller.GetSnapshot();
		if (!CopperScreenGamepadInput.TryGetAssignmentPort(snapshot, out var port))
		{
			ObserveNeutral(snapshot);
			return;
		}
		if (!_neutralGamepads.Remove(id)) return;
		_queuedGamepadAssignmentControllerIds.Remove(id);
		if (_activeGamepadAssignmentControllerId == id)
		{
			_activeGamepadAssignmentControllerId = null;
			_gamepadAssignmentOverlay.IsVisible = false;
		}

		ClearSettingsStartupError();
		_settingsDraft.Input = _settingsDraft.Input.WithPortAssignment(port, profileId);
		_committedSettings.Input = _settingsDraft.Input;
		_inputOptions = _settingsDraft.Input;
		_runtime?.SetInputOptions(_inputOptions);
		if (_activeGamepadAssignmentControllerId is { } waiting)
			RefreshGamepadAssignmentOverlayText(_gamepadControllersById[waiting]);
		RefreshControllerSelectors();
		RebuildGamepadPortBindings();
		ApplyCurrentGamepadSnapshots();
		RememberCurrentSession();
		UpdateSettingsStatus();
		TryShowNextGamepadAssignmentOverlay();
	}

	private void IgnoreActiveGamepadAssignment()
	{
		if (_activeGamepadAssignmentControllerId != null)
		{
			_neutralGamepads.Remove(_activeGamepadAssignmentControllerId);
			_ignoredGamepadAssignmentControllerIds.Add(_activeGamepadAssignmentControllerId);
		}

		_activeGamepadAssignmentControllerId = null;
		_gamepadAssignmentOverlay.IsVisible = false;
		TryShowNextGamepadAssignmentOverlay();
	}

	private static WindowIcon LoadWindowIcon()
	{
		using var stream = AssetLoader.Open(new Uri("avares://CopperScreen/Assets/CopperScreen.ico"));
		return new WindowIcon(stream);
	}

	private void PresentFrame(bool catchUpAudio = true)
	{
		_ = catchUpAudio;
		PresentNextFrame(forceStatus: true);
	}

	private void QueueFramePresentation()
	{
		if (!_isClosed && Interlocked.Exchange(ref _presentationQueued, 1) == 0)
			_frameNotification.Signal();
	}

	internal static DispatcherPriority FramePriorityAt(long now, long due)
		=> now >= due ? DispatcherPriority.Render : FramePresentationPriority;

	private static int MillisecondsUntilFrameTurn(long now, long due)
		=> now >= due ? 0 : (int)Math.Ceiling(Stopwatch.GetElapsedTime(now, due).TotalMilliseconds);

	private void PostFramePresentation()
	{
		if (_isClosed) return;
		try
		{
			// Within a field interval, leave input first in line. Once the interval
			// expires, one ready frame can run even with native messages pending.
			var priority = FramePriorityAt(Stopwatch.GetTimestamp(), Volatile.Read(ref _nextFrameTurn));
			var frame = Dispatcher.UIThread.InvokeAsync(PresentPostedFrame, priority);
			Volatile.Write(ref _postedFrame, frame);
			if (priority == FramePresentationPriority) CheckFrameTurn();
		}
		catch
		{
			Interlocked.Exchange(ref _presentationQueued, 0);
			throw;
		}
	}

	private void CheckFrameTurn()
	{
		var frame = Volatile.Read(ref _postedFrame);
		if (_isClosed || frame?.Status != DispatcherOperationStatus.Pending || frame.Priority != FramePresentationPriority)
			return;

		var delay = MillisecondsUntilFrameTurn(Stopwatch.GetTimestamp(), Volatile.Read(ref _nextFrameTurn));
		if (delay == 0)
			frame.Priority = DispatcherPriority.Render;
		else
			_frameTurnTimer.Change(delay, Timeout.Infinite);
	}

	private void PresentPostedFrame()
	{
		try
		{
			// Keep the coalesced notification pending until the UI takes one completed
			// field. The audio owner never waits for a compositor callback.
			var pace = _runtime?.PresentOnAnimationFrame == true;
#if COPPERSCREEN_LIVE_PROBE
            // Two fast completions can otherwise overwrite one compositor update.
            // Wait only within half a transport turn. Ordinary PAL deliveries go straight through.
            pace |= LivePrediction.Guarded &&
                Volatile.Read(ref _nextFrameTurn) - Stopwatch.GetTimestamp() > Stopwatch.Frequency / 120;
#endif
            if (!_isClosed && pace)
				RequestAnimationFrame(PresentStreamFrame);
			else
				PresentQueuedFrame();
		}
		catch (Exception error)
		{
			// InvokeAsync stores exceptions on its operation. Preserve the original
			// Post behaviour so the application's UI exception handler receives them.
			Dispatcher.UIThread.Post(System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error).Throw,
				DispatcherPriority.Send);
		}
	}

	private void PresentStreamFrame(TimeSpan _) => PresentQueuedFrame();

	private void PresentQueuedFrame()
	{
		try
		{
			if (_isClosed) return;
			PresentNextFrame();
		}
		finally
		{
			// Complete this turn before admitting another. Slow paints and bursts
			// of completed guest fields still give the input loop time to run.
			var interval = (long)Math.Ceiling(_latestState.FieldMilliseconds * Stopwatch.Frequency / 1000);
#if COPPERSCREEN_LIVE_PROBE
            // Give a queued PAL frame render priority by the next transport turn.
            if (LivePrediction.Guarded) interval = Stopwatch.Frequency / 60;
#endif
            Volatile.Write(ref _nextFrameTurn, Stopwatch.GetTimestamp() + interval);
			Interlocked.Exchange(ref _presentationQueued, 0);
		}
		if (_runtime?.HasPendingPresentationFrames == true)
			QueueFramePresentation();
	}

	private void PresentNextFrame(bool forceStatus = false)
	{
		if (_runtime == null)
		{
			return;
		}

		var presentationStartTimestamp = Stopwatch.GetTimestamp();
		using var frameLease = _runtime.TryAcquireNextPresentationFrame(ref _lastSeenFrameNumber, forceStatus);
		if (frameLease == null)
		{
			return;
		}

		var state = frameLease.State;
		_latestState = state;
		UpdateDriveActivity(state);
		RefreshDebuggerUi(state.DebugSnapshot);
		if (state.FrameNumber != _presentedFrames)
		{
			var dimensionsChanged = _presenter.PixelWidth != state.FramebufferWidth || _presenter.PixelHeight != state.FramebufferHeight;
			_presenter.EnsureDimensions(state.FramebufferWidth, state.FramebufferHeight);
			ApplyPresenterGeometry(state.PresentationGeometry);
			if (dimensionsChanged)
			{
				ApplyPresenterViewport();
			}
			PresentFramebuffer(frameLease.Framebuffer, state);
#if LOCAL_LATENCY
            LocalLatency.Mark("present", state.FrameNumber);
#elif COPPERSCREEN_LIVE_PROBE
            if (LivePrediction.Guarded) Interlocked.Increment(ref LivePrediction.PresentedFrames);
#endif
			_lastPresenterUpdateMilliseconds = _presenter.LastUpdateMilliseconds;
			_presentedFrames = state.FrameNumber;
		}

		if (state.CopperBenchRequestPending)
		{
			_runtime.ConsumeCopperBenchRequest();
			_ = ShowCopperBenchAsync();
			RefreshCopperBenchUi();
		}

		var now = Environment.TickCount64;
		if (forceStatus ||
			state.CopperBenchRequestPending ||
			now - _lastStatusUpdateTick >= StatusUpdateIntervalMilliseconds)
		{
			_lastStatusUpdateTick = now;
			UpdateToolbarStatus(state);
			if (_settingsVisible && _recentSession.RunAheadFields != 0) UpdateRunAheadStatus(_settingsDraft);
			Title = "CopperScreen — " + state.ProfileName;
			CopperScreenCrashLog.Heartbeat(() => BuildCrashLogState(state));
		}

		_lastPresentationFrameMilliseconds = Stopwatch.GetElapsedTime(presentationStartTimestamp).TotalMilliseconds;
	}

	private void PresentFramebuffer(int[] framebuffer, CopperScreenState state)
	{
		if (!ShouldUseCrtPhosphor(state))
		{
			if (state.IsPaused && _crtPhosphor.HasBuffers &&
				_presentationOptions.LacedMode == CopperScreenLacedPresentationMode.CrtPhosphor &&
				state.IsInterlaced)
			{
				// A user pause holds the final phosphor image rather than simulating a powered-off tube.
				_crtPhosphorAnimationQueued = false;
				return;
			}

			DisableCrtPhosphorPresentation();
			_presenter.Update(framebuffer);
			return;
		}

		var now = Stopwatch.GetTimestamp();
		var fieldDurationSeconds = _presenterGeometry.IsPal ? 1.0 / 50.0 : 1.0 / 60.0;
		_crtPhosphor.SubmitField(
			framebuffer,
			_presenter.PixelWidth,
			_presenter.PixelHeight,
			state.InterlaceField,
			fieldDurationSeconds,
			now);
		_presenter.Update(_crtPhosphor.Output);
		QueueCrtPhosphorAnimationFrame();
	}

	private bool ShouldUseCrtPhosphor(CopperScreenState state)
		=> !_isClosed &&
			!state.IsPaused &&
			state.IsInterlaced &&
			_presentationOptions.LacedMode == CopperScreenLacedPresentationMode.CrtPhosphor;

	private void QueueCrtPhosphorAnimationFrame()
	{
		if (_crtPhosphorAnimationQueued || !_crtPhosphor.HasBuffers || _isClosed)
		{
			return;
		}

		_crtPhosphorAnimationQueued = true;
		RequestAnimationFrame(OnCrtPhosphorAnimationFrame);
	}

	private void OnCrtPhosphorAnimationFrame(TimeSpan _)
	{
		_crtPhosphorAnimationQueued = false;
		if (_isClosed || _runtime == null || !ShouldUseCrtPhosphor(_latestState))
		{
			return;
		}

		_crtPhosphor.Advance(Stopwatch.GetTimestamp());
		_presenter.Update(_crtPhosphor.Output);
		_lastPresenterUpdateMilliseconds = _presenter.LastUpdateMilliseconds;
		if (_crtPhosphor.HasPendingDecay)
		{
			QueueCrtPhosphorAnimationFrame();
		}
	}

	private void DisableCrtPhosphorPresentation()
	{
		_crtPhosphorAnimationQueued = false;
		_crtPhosphor.Reset();
	}

	private string BuildCrashLogState(CopperScreenState state)
	{
		var drive = state.Drives.Length > 0 ? FormatDriveStatus(state.Drives[0]) : "DF0 unavailable";
		var debugger = state.DebugSnapshot == null ? "none" : state.DebugSnapshot.ReasonCode;
		return $"frame={_presentedFrames}, rendered={state.FramesRendered}, paused={state.IsPaused}, profile=\"{state.ProfileName}\", disk=\"{state.DiskName}\", drive=\"{drive}\", pc=0x{state.Cpu.ProgramCounter & 0x00FF_FFFF:X6}, lastPc=0x{state.Cpu.LastInstructionProgramCounter & 0x00FF_FFFF:X6}, sr=0x{state.Cpu.StatusRegister:X4}, filter={state.AudioFilterEnabled}, debugger={debugger}, status=\"{state.StatusText}\", queuedAudio={state.QueuedAudioBuffers}, dropped={state.DroppedFrames}, skipped={state.PresentationSkippedFrames}, bufferDropped={state.PresentationBufferDroppedFrames}, audioSubmitFailures={state.AudioSubmitFailures}, emuMs={state.LastEmulationFrameMilliseconds:F2}, cpuMs={state.LastCpuFrameMilliseconds:F2}, hwMs={state.LastHardwareFrameMilliseconds:F2}, displayMs={state.LastDisplayFrameMilliseconds:F2}, audioMs={state.LastAudioFrameMilliseconds:F2}, reserveMs={state.LastPresentationBufferReserveMilliseconds:F2}, publishMs={state.LastPublishFrameMilliseconds:F2}, copyMs={state.LastPublishCopyMilliseconds:F2}, presentMs={_lastPresentationFrameMilliseconds:F2}, uploadMs={_lastPresenterUpdateMilliseconds:F2}, renderMs={_presenter.LastRenderMilliseconds:F2}, framebuffer={_runtime?.Width ?? CopperScreenDefaults.PalHighResWidth}x{_runtime?.Height ?? CopperScreenDefaults.PalHighResHeight}";
	}

	private static string FormatDriveStatus(CopperScreenDriveState drive)
	{
		if (!drive.Connected)
		{
			return $"DF{drive.Index} disconnected";
		}

		if (!drive.HasDisk)
		{
			return $"DF{drive.Index} empty";
		}

		var flags = string.Concat(drive.ActiveDma ? 'D' : drive.MotorOn ? 'M' : '-', drive.Selected ? 'S' : '-');
		return $"DF{drive.Index} cyl {drive.Cylinder:00}.{drive.Head} {flags}";
	}

	private void UpdateMousePort(PointerEventArgs args)
	{
		var runtime = _runtime;
		if (runtime == null || _settingsVisible)
		{
			return;
		}

		if (_mouseGrabActive)
		{
			UpdateGrabbedMousePort(args);
			UpdateMouseButtons(args);
			return;
		}

		var position = args.GetPosition(_presenter);
		if (_presenter.TryMapPointToFramebuffer(position, out var framebufferPoint))
		{
			var mousePoint = MapPresentationPointToAmigaMousePoint(framebufferPoint);
			runtime.SetMousePresentationPosition((int)Math.Round(framebufferPoint.X), (int)Math.Round(framebufferPoint.Y));
			if (_lastMouseX.HasValue && _lastMouseY.HasValue)
			{
				var deltaX = ConsumeWholeMouseDelta(ref _mouseDeltaRemainderX, mousePoint.X - _lastMouseX.Value);
				var deltaY = ConsumeWholeMouseDelta(ref _mouseDeltaRemainderY, mousePoint.Y - _lastMouseY.Value);
				if (deltaX != 0 || deltaY != 0)
				{
					runtime.MoveMousePort(deltaX, deltaY);
				}
			}

			_lastMouseX = mousePoint.X;
			_lastMouseY = mousePoint.Y;
		}
		else
		{
			ResetMouseTracking();
		}

		UpdateMouseButtons(args);
	}

	private void UpdateGrabbedMousePort(PointerEventArgs args)
	{
		var runtime = _runtime;
		if (runtime == null)
		{
			return;
		}

		if (!_mouseGrabCenterFramebufferPoint.HasValue)
		{
			ReleaseMouseGrab();
			return;
		}

		if (TryGetGrabbedMouseFramebufferPoint(args, out var framebufferPoint, out var screenPoint))
		{
			var center = _mouseGrabCenterFramebufferPoint.Value;
			if (_mouseGrabWaitingForCenter)
			{
				if (!IsMouseGrabCenterPoint(framebufferPoint, center) ||
					(_mouseGrabCenterScreenPoint.HasValue &&
					screenPoint.HasValue &&
					!IsNearScreenPoint(screenPoint.Value, _mouseGrabCenterScreenPoint.Value)))
				{
					_ = RecenterMouseGrabPointer();
					return;
				}

				_mouseGrabWaitingForCenter = false;
				_mouseGrabRecenterPending = false;
				_mouseGrabCenterFramebufferPoint = center;
				_ = RecenterMouseGrabPointer();
				return;
			}

			if (_mouseGrabRecenterPending &&
				IsMouseGrabRecenterEcho(framebufferPoint, center, screenPoint, _mouseGrabCenterScreenPoint))
			{
				_mouseGrabRecenterPending = false;
				return;
			}

			_mouseGrabRecenterPending = false;
			var mousePoint = MapPresentationPointToAmigaMousePoint(framebufferPoint);
			var centerMousePoint = MapPresentationPointToAmigaMousePoint(center);
			var deltaX = ConsumeWholeMouseDelta(ref _mouseDeltaRemainderX, mousePoint.X - centerMousePoint.X);
			var deltaY = ConsumeWholeMouseDelta(ref _mouseDeltaRemainderY, mousePoint.Y - centerMousePoint.Y);
			if (deltaX != 0 || deltaY != 0)
			{
				runtime.MoveMousePort(deltaX, deltaY);
			}
		}

		_ = RecenterMouseGrabPointer();
	}

	private void UpdateMouseButtons(PointerEventArgs args)
    {
#if LOCAL_LATENCY
        LocalLatency.Mark("mouse");
#endif
		if (_runtime == null)
		{
			return;
		}

		var properties = args.GetCurrentPoint(_presenter).Properties;
		_runtime.SetMouseButtons(properties.IsLeftButtonPressed, properties.IsRightButtonPressed);
	}

	internal static int ConsumeWholeMouseDelta(ref double remainder, double delta)
	{
		var accumulated = remainder + delta;
		var whole = (int)Math.Truncate(accumulated);
		remainder = accumulated - whole;
		return whole;
	}

	internal static Point MapPresentationPointToAmigaMousePoint(Point framebufferPoint)
		=> new(framebufferPoint.X * 0.5, framebufferPoint.Y * 0.5);

	private void PublishGuestClipboardText(string text)
		=> Dispatcher.UIThread.Post(async () =>
		{
			if (_isClosed) return;
			var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
			if (clipboard == null) return;
			try { await clipboard.SetTextAsync(text); }
			catch (Exception ex) { Debug.WriteLine($"Unable to update host clipboard: {ex.Message}"); }
		});

	private void PublishGuestClipboardImage(ClipboardImage image)
		=> Dispatcher.UIThread.Post(async () =>
		{
			if (_isClosed) return;
			var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
			if (clipboard == null) return;
			try
			{
				using var bitmap = CreateClipboardBitmap(image);
				await clipboard.SetBitmapAsync(bitmap);
			}
			catch (Exception ex) { Debug.WriteLine($"Unable to update host clipboard image: {ex.Message}"); }
		});

	private async Task QueueHostClipboardTextAsync()
	{
		var runtime = _runtime;
		if (_isClosed || runtime == null) return;
		var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
		if (clipboard == null) return;
		try
		{
			var bitmap = await clipboard.TryGetBitmapAsync();
			if (bitmap != null)
			{
				using (bitmap)
					if (!_isClosed && _runtime == runtime) runtime.SetHostClipboardImage(ReadClipboardBitmap(bitmap));
				return;
			}
			var text = await clipboard.TryGetTextAsync();
			if (text != null && !_isClosed && _runtime == runtime) runtime.SetHostClipboardText(text);
		}
		catch (Exception ex) { Debug.WriteLine($"Unable to read host clipboard: {ex.Message}"); }
	}

	private static ClipboardImage ReadClipboardBitmap(Bitmap bitmap)
	{
		var width = bitmap.PixelSize.Width; var height = bitmap.PixelSize.Height;
		if (width <= 0 || height <= 0 || width > 2048 || height > 2048 || (long)width * height > 2_000_000)
			throw new InvalidOperationException("Clipboard image is outside the supported ILBM bounds.");
		using var copy = new WriteableBitmap(
			new PixelSize(width, height),
			bitmap.Dpi,
			PixelFormat.Bgra8888,
			AlphaFormat.Unpremul);
		using var locked = copy.Lock();
		bitmap.CopyPixels(locked);
		var pixels = new uint[checked(width * height)]; var row = new byte[checked(width * 4)];
		for (var y = 0; y < height; y++)
		{
			Marshal.Copy(IntPtr.Add(locked.Address, y * locked.RowBytes), row, 0, row.Length);
			Buffer.BlockCopy(row, 0, pixels, y * row.Length, row.Length);
		}
		return new ClipboardImage(width, height, pixels);
	}

	private static WriteableBitmap CreateClipboardBitmap(ClipboardImage image)
	{
		var bitmap = new WriteableBitmap(new PixelSize(image.Width, image.Height), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Opaque);
		using var locked = bitmap.Lock();
		var row = new byte[checked(image.Width * 4)];
		for (var y = 0; y < image.Height; y++)
		{
			Buffer.BlockCopy(image.Bgra32, y * row.Length, row, 0, row.Length);
			Marshal.Copy(row, 0, IntPtr.Add(locked.Address, y * locked.RowBytes), row.Length);
		}
		return bitmap;
	}

	private async void OnKeyDown(object? sender, KeyEventArgs args)
    {
#if LOCAL_LATENCY
        LocalLatency.Mark("key");
        if (args.Key == Key.F8 && LocalLatency.Enabled)
        {
            SetJoystickPort(1, CopperScreenJoystickActions.Fire);
            args.Handled = true;
            return;
        }
#endif
		if (_settingsVisible)
		{
			return;
		}

        if (args.Key == Key.Escape && _whdLoadPreparation != null)
        {
            args.Handled = true;
            CancelWhdLoadPreparation();
            return;
        }

        if (_runtime != null && args.KeyModifiers == KeyModifiers.Control && args.Key is Key.F5 or Key.F9)
        {
            args.Handled = true;
            if (!_stateShortcutDown)
            {
                _stateShortcutDown = true;
                await UseStateSlotAsync(0, load: args.Key == Key.F9);
            }
            return;
        }
        if (await HandleDebuggerShortcutAsync(args)) return;

		if (args.Key == Key.F1)
		{
			ReleaseMouseGrab();
			if (!_toolbar.IsVisible)
			{
				if (WindowState == WindowState.FullScreen) _bench.ToggleToolbar();
				else _windowedControlsVisible = true;
				RefreshCopperBenchUi();
			}
			_moreButton.Flyout?.ShowAt(_moreButton);
			args.Handled = true;
			return;
		}

		if (args.Key == Key.Escape && IsGamepadAssignmentOverlayVisible())
		{
			IgnoreActiveGamepadAssignment();
			args.Handled = true;
			return;
		}

		if (_mouseGrabActive && (args.Key == Key.F10 || args.PhysicalKey == PhysicalKey.F10))
		{
			ReleaseInteractiveInput();
			args.Handled = true;
			return;
		}

		if (args.Key == Key.F11 || args.PhysicalKey == PhysicalKey.F11)
		{
			ReleaseMouseGrab();
			if (WindowState == WindowState.FullScreen)
			{
				_bench.ToggleToolbar();
			}
			else _windowedControlsVisible = !_windowedControlsVisible;

			RefreshCopperBenchUi();
			if (!_toolbar.IsVisible)
			{
				if (_runtime != null) _presenter.Focus();
				else _welcomeRomButton.Focus();
			}
			args.Handled = true;
			return;
		}

		if ((args.Key == Key.Enter || args.Key == Key.Return || args.PhysicalKey == PhysicalKey.Enter || args.PhysicalKey == PhysicalKey.NumPadEnter) &&
			(args.KeyModifiers & KeyModifiers.Alt) != 0)
		{
			ReleaseMouseGrab();
			ToggleFullscreen();
			args.Handled = true;
			return;
		}

		if (_runtime == null || !_presenter.IsKeyboardFocusWithin) return;

		if (args.Key == Key.F12 || args.PhysicalKey == PhysicalKey.F12)
		{
			if ((args.KeyModifiers & KeyModifiers.Shift) != 0)
			{
				await InsertPreviousDiskAsync().ConfigureAwait(true);
			}
			else
			{
				await InsertNextDiskAsync().ConfigureAwait(true);
			}

			args.Handled = true;
			return;
		}

		if (args.Key == Key.NumLock || args.PhysicalKey == PhysicalKey.NumLock)
		{
			ToggleNumpadMode();
			args.Handled = true;
			return;
		}

		if ((args.Key == Key.Enter || args.Key == Key.Return || args.PhysicalKey == PhysicalKey.Enter || args.PhysicalKey == PhysicalKey.NumPadEnter) &&
			_bench.IsOverlayVisible)
		{
			await ActivateCopperBenchSelectedAsync().ConfigureAwait(true);
			args.Handled = true;
			return;
		}

		if (args.Key == Key.Escape && _bench.IsOverlayVisible)
		{
			_bench.HideOverlay();
			RefreshCopperBenchUi();
			args.Handled = true;
			return;
		}

		if (_numpadMode == NumpadInputMode.Joystick && TrySetJoystickKey(args, pressed: true))
		{
			args.Handled = true;
			if (_runtime?.DeferInputPresentation != true) PresentFrame(catchUpAudio: false);
			return;
		}

		if (args.Key == Key.V && (args.KeyModifiers & KeyModifiers.Control) != 0)
		{
			await QueueHostClipboardTextAsync();
		}

		if (AmigaHostKeyMapper.TryMap(args.Key, args.PhysicalKey, _numpadMode, out var rawKey))
		{
			if (_pressedAmigaKeys.Add(rawKey))
			{
				_runtime.KeyDown(rawKey);
				if (_runtime?.DeferInputPresentation != true) PresentFrame(catchUpAudio: false);
			}

			args.Handled = true;
		}
	}

	private void OnKeyUp(object? sender, KeyEventArgs args)
    {
#if LOCAL_LATENCY
        LocalLatency.Mark("key");
        if (args.Key == Key.F8 && LocalLatency.Enabled)
        {
            SetJoystickPort(1, CopperScreenJoystickActions.None);
            args.Handled = true;
            return;
        }
#endif
        if (_stateShortcutDown && args.Key is Key.F5 or Key.F9)
        {
            _stateShortcutDown = false;
            args.Handled = true;
            return;
        }
		if (_settingsVisible || _runtime == null)
		{
			return;
		}

		if (args.Key == Key.NumLock || args.PhysicalKey == PhysicalKey.NumLock)
		{
			args.Handled = true;
			return;
		}

		if (_numpadMode == NumpadInputMode.Joystick && TrySetJoystickKey(args, pressed: false))
		{
			args.Handled = true;
			if (_runtime?.DeferInputPresentation != true) PresentFrame(catchUpAudio: false);
			return;
		}

		if (AmigaHostKeyMapper.TryMap(args.Key, args.PhysicalKey, _numpadMode, out var rawKey))
		{
			if (_pressedAmigaKeys.Remove(rawKey))
			{
				_runtime.KeyUp(rawKey);
				if (_runtime?.DeferInputPresentation != true) PresentFrame(catchUpAudio: false);
			}

			args.Handled = true;
		}
	}

	private void SetJoystickPort(int portIndex, CopperScreenJoystickActions actions)
		=> _runtime?.SetJoystickActions(portIndex, actions);

	private bool TrySetJoystickKey(KeyEventArgs args, bool pressed)
	{
		var handled = false;
		for (var port = 0; port < _keyboardPorts.Length; port++)
		{
			if (!_inputOptions.TryGetKeyboardJoystickMap(port, out var map)) continue;
			if (!_keyboardPorts[port].Set(map, args.Key, args.PhysicalKey, _runtime?.IsCd32 == true, pressed))
				continue;
			SetJoystickPort(port, _keyboardPorts[port].Actions);
			handled = true;
		}
		return handled;
	}

	private static bool TryGetJoystickKey(KeyEventArgs args, out JoystickKeys joystickKey)
	{
		joystickKey = GetJoystickKey(args.Key, args.PhysicalKey);
		return joystickKey != JoystickKeys.None;
	}

	internal static JoystickKeys GetJoystickKey(Key key, PhysicalKey physicalKey)
	{
		if (physicalKey != PhysicalKey.None)
		{
			return physicalKey switch
			{
				PhysicalKey.NumPad1 => JoystickKeys.NumPad1,
				PhysicalKey.NumPad2 => JoystickKeys.NumPad2,
				PhysicalKey.NumPad3 => JoystickKeys.NumPad3,
				PhysicalKey.NumPad4 => JoystickKeys.NumPad4,
				PhysicalKey.NumPad5 or PhysicalKey.NumPadClear => JoystickKeys.NumPad5,
				PhysicalKey.NumPad6 => JoystickKeys.NumPad6,
				PhysicalKey.NumPad7 => JoystickKeys.NumPad7,
				PhysicalKey.NumPad8 => JoystickKeys.NumPad8,
				PhysicalKey.NumPad9 => JoystickKeys.NumPad9,
				PhysicalKey.NumPadDecimal => JoystickKeys.Decimal,
				_ => JoystickKeys.None
			};
		}

		return GetJoystickKeyFromLogicalKey(key);
	}

	private static JoystickKeys GetJoystickKeyFromLogicalKey(Key key)
	{
		return key switch
		{
			Key.NumPad1 => JoystickKeys.NumPad1,
			Key.NumPad2 => JoystickKeys.NumPad2,
			Key.NumPad3 => JoystickKeys.NumPad3,
			Key.NumPad4 => JoystickKeys.NumPad4,
			Key.NumPad5 => JoystickKeys.NumPad5,
			Key.NumPad6 => JoystickKeys.NumPad6,
			Key.NumPad7 => JoystickKeys.NumPad7,
			Key.NumPad8 => JoystickKeys.NumPad8,
			Key.NumPad9 => JoystickKeys.NumPad9,
			Key.Decimal => JoystickKeys.Decimal,
			Key.Delete => JoystickKeys.Delete,
			_ => JoystickKeys.None
		};
	}

	private void ReleaseInteractiveInput()
    {
        _stateShortcutDown = false;
        var keys = _pressedAmigaKeys.ToArray();
        _pressedAmigaKeys.Clear();
        foreach (var port in _keyboardPorts) port.Clear();
        _lastGamepadActionsByControllerId.Clear();
        _runtime?.ReleaseInteractiveInput(keys);
        ReleaseMouseGrab();
    }

	private Border CreateToolbar()
	{
		return CreateMainToolbar();
	}

	private SettingsWindow CreateSettingsWindow()
	{
		return new SettingsWindow(CreateSettingsPanel(), HideSettings);
	}

	private Border CreateSettingsPanel()
	{
		var panel = new Grid
		{
			RowDefinitions =
			{
				new RowDefinition(GridLength.Auto),
				new RowDefinition(new GridLength(1, GridUnitType.Star)),
				new RowDefinition(GridLength.Auto)
			}
		};

		var header = new Grid
		{
			ColumnDefinitions =
			{
				new ColumnDefinition(new GridLength(1, GridUnitType.Star)),
				new ColumnDefinition(GridLength.Auto)
			},
			Margin = new Thickness(0, 0, 0, 8)
		};
		header.Children.Add(new TextBlock
		{
			Text = "Amiga configuration",
			FontSize = 18,
			FontWeight = FontWeight.SemiBold,
			Foreground = Brushes.White,
			VerticalAlignment = VerticalAlignment.Center
		});
		_settingsCloseButton = CreatePanelButton("Close", HideSettings);
		Grid.SetColumn(_settingsCloseButton, 1);
		header.Children.Add(_settingsCloseButton);
		Grid.SetRow(header, 0);
		panel.Children.Add(header);

		_settingsPages =
		[
			CreateProfilesSettingsPage(),
			CreateMachineSettingsPage(),
			CreateMemorySettingsPage(),
			CreateStorageSettingsPage(),
			CreateDisplaySettingsPage(),
			CreateAudioSettingsPage(),
			CreateInputSettingsPage(),
			CreateAiSettingsPage(),
			CreateStreamingPage(),
			CreateRunAheadPage()
		];
		_settingsPageIndex = Math.Clamp(_settingsPageIndex, 0, _settingsPages.Length - 1);

		var settingsBody = new Grid
		{
			HorizontalAlignment = HorizontalAlignment.Stretch,
			VerticalAlignment = VerticalAlignment.Stretch,
			ColumnDefinitions =
			{
				new ColumnDefinition(new GridLength(SettingsNavigationWidth)),
				new ColumnDefinition(new GridLength(1, GridUnitType.Star))
			}
		};

		settingsBody.Children.Add(CreateSettingsNavigation());
		_settingsPageHost = new ContentControl
		{
			Content = _settingsPages[_settingsPageIndex],
			HorizontalAlignment = HorizontalAlignment.Stretch,
			VerticalAlignment = VerticalAlignment.Stretch,
			Margin = new Thickness(8, 0, 0, 0)
		};
		Grid.SetColumn(_settingsPageHost, 1);
		settingsBody.Children.Add(_settingsPageHost);
		Grid.SetRow(settingsBody, 1);
		panel.Children.Add(settingsBody);
		RefreshSettingsNavigation();

		var commands = new Grid
		{
			ColumnDefinitions =
			{
				new ColumnDefinition(new GridLength(1, GridUnitType.Star)),
				new ColumnDefinition(GridLength.Auto)
			},
			Margin = new Thickness(0, 10, 0, 0)
		};
		_settingsStatus = new TextBlock
		{
			Foreground = new SolidColorBrush(Color.FromRgb(226, 232, 240)),
			VerticalAlignment = VerticalAlignment.Center,
			TextWrapping = TextWrapping.Wrap
		};
		commands.Children.Add(_settingsStatus);
		var buttons = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Spacing = 6,
			HorizontalAlignment = HorizontalAlignment.Right
		};
		_settingsRevertButton = CreatePanelButton("Revert pending changes", RevertPendingChanges);
		AutomationProperties.SetName(_settingsRevertButton, "Revert pending changes in Settings");
		buttons.Children.Add(_settingsRevertButton);
		_settingsStartButton = CreatePanelButton("Start Amiga", () => _ = StartRuntimeFromSettingsAsync());
		MakePrimary(_settingsStartButton);
		buttons.Children.Add(_settingsStartButton);
		Grid.SetColumn(buttons, 1);
		commands.Children.Add(buttons);
		Grid.SetRow(commands, 2);
		panel.Children.Add(commands);

		return new Border
		{
			CornerRadius = new CornerRadius(6),
			Background = new SolidColorBrush(Color.FromArgb(246, 18, 22, 28)),
			BorderBrush = new SolidColorBrush(Color.FromRgb(92, 108, 132)),
			BorderThickness = new Thickness(1),
			Padding = new Thickness(12),
			Margin = new Thickness(0),
			HorizontalAlignment = HorizontalAlignment.Stretch,
			VerticalAlignment = VerticalAlignment.Stretch,
			Child = panel
		};
	}

	private Border CreateGamepadAssignmentOverlay()
	{
		_gamepadAssignmentTitle = new TextBlock
		{
			Text = "Assign Gamepad",
			FontSize = 20,
			FontWeight = FontWeight.SemiBold,
			Foreground = CopperScreenAppearance.Text,
			TextAlignment = TextAlignment.Center
		};
		_gamepadAssignmentDetails = new TextBlock
		{
			Foreground = MutedText,
			TextAlignment = TextAlignment.Center,
			TextWrapping = TextWrapping.Wrap
		};
		_gamepadAssignmentPort1 = CreateGamepadAssignmentPortHint();
		_gamepadAssignmentPort2 = CreateGamepadAssignmentPortHint();

		var portGrid = new Grid
		{
			ColumnDefinitions =
			{
				new ColumnDefinition(new GridLength(1, GridUnitType.Star)),
				new ColumnDefinition(new GridLength(1, GridUnitType.Star))
			},
			ColumnSpacing = 10
		};
		portGrid.Children.Add(WrapGamepadAssignmentHint(_gamepadAssignmentPort1));
		var port2 = WrapGamepadAssignmentHint(_gamepadAssignmentPort2);
		Grid.SetColumn(port2, 1);
		portGrid.Children.Add(port2);

		var commands = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Spacing = 8,
			HorizontalAlignment = HorizontalAlignment.Center
		};
		commands.Children.Add(CreatePanelButton("Ignore", IgnoreActiveGamepadAssignment));

		var panel = new StackPanel
		{
			Orientation = Orientation.Vertical,
			Spacing = 12,
			MaxWidth = 560
		};
		panel.Children.Add(_gamepadAssignmentTitle);
		panel.Children.Add(_gamepadAssignmentDetails);
		panel.Children.Add(portGrid);
		panel.Children.Add(commands);

		var card = new Border
		{
			CornerRadius = new CornerRadius(12),
			Background = CopperScreenAppearance.PopupSurface,
			BorderBrush = QuietBorder,
			BorderThickness = new Thickness(1),
			Padding = new Thickness(18, 16),
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center,
			Child = panel
		};

		var overlay = new Border
		{
			Background = new SolidColorBrush(Color.FromArgb(132, 3, 7, 12)),
			HorizontalAlignment = HorizontalAlignment.Stretch,
			VerticalAlignment = VerticalAlignment.Stretch,
			IsVisible = false,
			Child = card
		};
		return overlay;
	}

	private static TextBlock CreateGamepadAssignmentPortHint()
		=> new()
		{
			Foreground = CopperScreenAppearance.Text,
			TextAlignment = TextAlignment.Center,
			TextWrapping = TextWrapping.Wrap
		};

	private static Border WrapGamepadAssignmentHint(TextBlock text)
		=> new()
		{
			Background = CopperScreenAppearance.ControlSurface,
			CornerRadius = new CornerRadius(8),
			Padding = new Thickness(10, 8),
			MinWidth = 190,
			Child = text
		};

	private Border CreateSettingsNavigation()
	{
		var layout = new StackPanel
		{
			Orientation = Orientation.Vertical,
			Spacing = 3
		};

		var buttons = new List<Button>(SettingsPageTitles.Length);
		AddHeading("Amiga");
		AddNavigationButton(1, SettingsPageTitles[1]);
		AddNavigationButton(0, SettingsPageTitles[0]);
		AddHeading("Hardware");
		AddNavigationButton(2, SettingsPageTitles[2]);
		AddNavigationButton(3, SettingsPageTitles[3]);
		AddHeading("Host");
		AddNavigationButton(4, SettingsPageTitles[4]);
		AddNavigationButton(5, SettingsPageTitles[5]);
		AddNavigationButton(6, SettingsPageTitles[6]);
		AddNavigationButton(8, SettingsPageTitles[8]);
		AddNavigationButton(9, SettingsPageTitles[9]);
		AddNavigationButton(7, SettingsPageTitles[7]);
		_settingsNavigationButtons = buttons.OrderBy(button => (int)button.Tag!).ToArray();

		return new Border
		{
			Background = new SolidColorBrush(Color.FromRgb(22, 27, 34)),
			BorderBrush = new SolidColorBrush(Color.FromRgb(69, 80, 96)),
			BorderThickness = new Thickness(1),
			CornerRadius = new CornerRadius(4),
			Padding = new Thickness(8, 8, 8, 10),
			HorizontalAlignment = HorizontalAlignment.Stretch,
			VerticalAlignment = VerticalAlignment.Stretch,
			Child = layout
		};

		void AddHeading(string text)
		{
			layout.Children.Add(new TextBlock
			{
				Text = text,
				Foreground = new SolidColorBrush(Color.FromRgb(226, 232, 240)),
				FontWeight = FontWeight.SemiBold,
				FontSize = 12,
				Margin = new Thickness(2, layout.Children.Count == 0 ? 0 : 8, 0, 2)
			});
		}

		void AddNavigationButton(int pageIndex, string text)
		{
			var button = CreateSettingsNavigationButton(text, () => SelectSettingsPage(pageIndex));
			button.Tag = pageIndex;
			buttons.Add(button);
			layout.Children.Add(button);
		}
	}

	private static Button CreateSettingsNavigationButton(string text, Action action)
	{
		var button = new Button
		{
			Content = new TextBlock
			{
				Text = text,
				TextTrimming = TextTrimming.CharacterEllipsis,
				VerticalAlignment = VerticalAlignment.Center
			},
			HorizontalAlignment = HorizontalAlignment.Stretch,
			HorizontalContentAlignment = HorizontalAlignment.Stretch,
			Padding = new Thickness(8, 4),
			BorderThickness = new Thickness(1),
			Cursor = new Cursor(StandardCursorType.Hand)
		};
		button.Click += (_, _) => action();
		return button;
	}

	private void SelectSettingsPage(int pageIndex)
	{
		if ((uint)pageIndex >= (uint)_settingsPages.Length)
		{
			return;
		}

		_settingsPageIndex = pageIndex;
		_settingsPageHost.Content = _settingsPages[pageIndex];
        if (pageIndex == CopperPlayPage) RefreshCopperPlay();
        UpdateSettingsFooter();
		RefreshSettingsNavigation();
	}

	private void RefreshSettingsNavigation()
	{
		for (var i = 0; i < _settingsNavigationButtons.Length; i++)
		{
			var selected = i == _settingsPageIndex;
			var button = _settingsNavigationButtons[i];
			button.Background = new SolidColorBrush(selected ? Color.FromRgb(64, 49, 38) : Color.FromRgb(28, 34, 43));
			button.BorderBrush = new SolidColorBrush(selected ? Color.FromRgb(220, 165, 120) : Color.FromRgb(48, 58, 72));
			button.Foreground = new SolidColorBrush(selected ? Color.FromRgb(246, 251, 255) : Color.FromRgb(203, 213, 225));
			if (button.Content is TextBlock text)
			{
				text.Foreground = button.Foreground;
				text.FontWeight = selected ? FontWeight.SemiBold : FontWeight.Normal;
			}
		}
	}

	private Control CreateProfilesSettingsPage()
	{
		return CreateProfilesPage();
	}

	private Control CreateMachineSettingsPage()
	{
		return CreateSetupPage();
	}

	private Control CreateMemorySettingsPage()
	{
		var layout = CreateSettingsPageLayout();

		var chipAndPseudoFast = CreateSettingsGroupForm();
		_agnusModelBox = AddComboSetting(chipAndPseudoFast, "Agnus", ["OcsAgnus", "Agnus8372A", "Agnus8375Pal2M", "EcsAgnus", "AgaAlice"]);
		_deniseModelBox = AddComboSetting(chipAndPseudoFast, "Denise", ["OcsDenise", "EcsDenise", "AgaLisa"]);
		_chipRamBox = AddComboSetting(chipAndPseudoFast, "Chip RAM (KiB)", ["512", "1024", "2048"]);
		chipAndPseudoFast.Children.Add(SettingsNote("The selected Agnus determines the available Chip RAM sizes."));
		_agnusModelBox.SelectionChanged += (_, _) => UpdateChipRamChoices();
		_chipRamBox.SelectionChanged += (_, _) => UpdateChipRamChoices();
		_pseudoFastRamBox = AddTextSetting(chipAndPseudoFast, "Slow RAM (KiB)");
		_pseudoFastBaseBox = AddTextSetting(chipAndPseudoFast, "Slow RAM address");
		chipAndPseudoFast.Children.Add(SettingsNote("Configure the slow RAM expansion under Optional features on the Setup page."));
		var realFast = CreateSettingsGroupForm();
		_realFastRamBox = AddTextSetting(realFast, "Fast RAM (KiB)");
		_realFastBaseBox = AddTextSetting(realFast, "Autoconfig address hint");
		_rtgVramBox = AddTextSetting(realFast, "RTG VRAM MB");
		realFast.Children.Add(SettingsNote("The engine does not support RTG graphics memory."));
		_rtcEnabledBox = new CheckBox { Content = "Enabled" };
		_rtcEnabledBox.IsCheckedChanged += (_, _) => ApplyRtcEnabledSetting();
		realFast.Children.Add(CreateSettingsRow("RTC clock", _rtcEnabledBox));
		realFast.Children.Add(SettingsNote("Uses host local time. Guest clock changes last for this session."));

		foreach (var field in new[] { _pseudoFastRamBox, _pseudoFastBaseBox, _realFastBaseBox }) field.IsReadOnly = true;
		_rtgVramBox.IsEnabled = false;
		layout.Children.Add(CreateSettingsGroupPair(
			CreateSettingsGroup("Chipset and memory", chipAndPseudoFast),
			CreateSettingsGroup("Expansion memory and RTC", realFast)));
		layout.Children.Add(CreateStartupDiagnosticsGroup());
		layout.Children.Add(SettingsHelp("How do Chip RAM and Fast RAM work?", "Chip RAM follows the selected Agnus model. The 8372A supports 512 KiB of Slow RAM with either 512 KiB or 1 MiB of Chip RAM. Display chips: OCS Denise, ECS Denise or AGA Lisa. Fast RAM uses standard power-of-two sizes from 512 KiB to 8 MiB with 24-bit CPUs, or up to 1 GiB with full 68020/030/040/060 CPUs. More than 8 MiB requires Kickstart 3.x. Kickstart assigns its address; changing the size requires a restart."));

		return CreateScrollableSettingsPage(layout);
	}

	private Control CreateFloppySettingsPage()
	{
		var layout = CreateSettingsPageLayout();

		var driveOptions = CreateSettingsGroupForm();
		_floppyDriveCountBox = AddComboSetting(driveOptions, "Connected", ["1", "2", "3", "4"], markRestart: false);
		driveOptions.Children.Add(SettingsNote("Increase the connected drive count to configure more drives."));
		_floppyDriveCountBox.SelectionChanged += (_, _) => ApplyFloppyDriveCountSetting();
        for (var driveIndex = 0; driveIndex < _floppyDriveTypeBoxes.Length; driveIndex++)
        {
            var index = driveIndex;
            var typeBox = AddComboSetting(driveOptions, $"DF{driveIndex} drive", ["DD (880 KiB)", "HD (DD + 1760 KiB)"], markRestart: false);
            AutomationProperties.SetName(typeBox, $"DF{driveIndex} drive type");
            typeBox.SelectionChanged += (_, _) => {
                if (_updatingSettingsUi) return;
                _settingsDraft.FloppyDriveTypes[index] = typeBox.SelectedIndex == 1
                    ? LightweightFloppyDriveType.HighDensity : LightweightFloppyDriveType.DoubleDensity;
                MarkSettingsRestartRequired();
            };
            _floppyDriveTypeBoxes[driveIndex] = typeBox;
        }
		var configuration = new Expander { Header = "Drive configuration", Content = driveOptions,
			HorizontalAlignment = HorizontalAlignment.Stretch };

		var driveMedia = CreateSettingsGroupForm();
		for (var driveIndex = 0; driveIndex < _drivePathBoxes.Length; driveIndex++)
		{
			var driveForm = CreateSettingsGroupForm();
			_driveMediaRows[driveIndex] = driveForm;
			driveMedia.Children.Add(driveForm);
			var row = new Grid
			{
				ColumnDefinitions =
				{
					new ColumnDefinition(new GridLength(1, GridUnitType.Star)),
					new ColumnDefinition(GridLength.Auto),
					new ColumnDefinition(GridLength.Auto)
				}
			};
			var box = new TextBox
			{
				MinWidth = 0,
				HorizontalAlignment = HorizontalAlignment.Stretch,
				PlaceholderText = $"DF{driveIndex} disk image"
			};
			var index = driveIndex;
			var browse = CreatePanelButton("Browse", () => _ = PickSettingsDiskAsync(index));
			browse.Margin = new Thickness(6, 0, 0, 0);
			box.TextChanged += (_, _) => ApplyDrivePathTextSetting(index);
			var writeProtect = new CheckBox
			{
				Content = "Read-only",
				IsEnabled = true,
				VerticalAlignment = VerticalAlignment.Center,
				Margin = new Thickness(8, 0, 0, 0)
			};
			writeProtect.IsCheckedChanged += async (_, _) =>
			{
				if (_updatingSettingsUi)
				{
					return;
				}

				ClearSettingsStartupError();
				_settingsDraft.DriveWriteProtected[index] = writeProtect.IsChecked;
				if (_runtime != null && index < _latestState.Drives.Length && _latestState.Drives[index].Connected && _latestState.Drives[index].HasDisk)
				{
					var result = await _runtime.SetDriveWriteProtectedAsync(index, writeProtect.IsChecked == true).ConfigureAwait(true);
					_latestState = result.State;
					UpdateToolbarStatus();
				}
				else if (_runtime == null)
				{
					_latestState = CreateIdleState(_settingsDraft);
					UpdateToolbarStatus();
				}

				UpdateSettingsStatus();
			};
			_drivePathBoxes[driveIndex] = box;
			_driveBrowseButtons[driveIndex] = browse;
			_driveWriteProtectBoxes[driveIndex] = writeProtect;
			row.Children.Add(box);
			Grid.SetColumn(browse, 1);
			row.Children.Add(browse);
			Grid.SetColumn(writeProtect, 2);
			row.Children.Add(writeProtect);
			driveForm.Children.Add(CreateSettingsRow($"DF{driveIndex}", row));
			var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            var saveAdf = CreatePanelButton($"Save DF{driveIndex} ADF…", () => _ = SaveDiskAdfAsync(index));
            _driveSaveAdfButtons[driveIndex] = saveAdf;
            actions.Children.Add(saveAdf);
			var eject = CreatePanelButton("Eject", () => _ = EjectDriveDiskAsync(index));
			AutomationProperties.SetName(eject, $"Eject DF{driveIndex}");
			_driveEjectButtons[driveIndex] = eject;
			actions.Children.Add(eject);
			driveForm.Children.Add(CreateSettingsRow("", actions));
			driveForm.Children.Add(DisabledSettingsNote(writeProtect, "This image format is always read-only."));
			var actionNote = SettingsNote("");
			_driveActionNotes[driveIndex] = actionNote;
			driveForm.Children.Add(actionNote);
			var unsaved = SettingsNote("Unsaved changes");
			AutomationProperties.SetName(unsaved, $"DF{driveIndex} unsaved changes");
			unsaved.IsVisible = false;
			_driveUnsavedNotes[driveIndex] = unsaved;
			driveForm.Children.Add(unsaved);
			driveForm.Children.Add(SettingsWriteWarning(writeProtect, "Changes stay in memory. Save ADF to keep them.", $"DF{driveIndex} write warning", box));
		}

        driveMedia.Children.Add(SettingsHelp("Which floppy images can I use and save?", "DF0–DF3 accept ADF, ADZ, DMS, IPF and SCP files, including selected ZIP entries. Standard and modern extended ADF can be made writable. Save ADF preserves custom DD tracks in an extended ADF. HD drives accept DD and HD media. Changing the connected drive count or drive type requires a restart."));
        layout.Children.Add(CreateSettingsGroup("Disk images", driveMedia));
		layout.Children.Add(configuration);
		return CreateScrollableSettingsPage(layout);
	}

	private Control CreateDisplaySettingsPage()
	{
		var layout = CreateSettingsPageLayout();

		var display = CreateSettingsGroupForm();
		_pixelAspectModeBox = AddComboSetting(display, "Pixel aspect", ["LCD crisp (1:1 hires / 1:2 superhires)", "CRT-correct aspect"], markRestart: false);
		_pixelAspectModeBox.SelectionChanged += (_, _) => StagePresentationSettings();
		_lacedPresentationModeBox = AddComboSetting(display, "Laced display", ["CRT phosphor", "Stable weave"], markRestart: false);
		_lacedPresentationModeBox.SelectionChanged += (_, _) => StagePresentationSettings();
		display.Children.Add(SettingsHelp("How do pixel aspect and interlacing affect the picture?", "LCD crisp uses 1:1 hires and 1:2 superhires pixels. CRT-correct aspect follows the proportions of a CRT display. For interlaced video, CRT phosphor blends fields with persistence; Stable weave combines alternating fields for a steady image."));
		layout.Children.Add(CreateSettingsGroup("Video Output", display));

		return CreateScrollableSettingsPage(layout);
	}

	private Control CreateAudioSettingsPage()
	{
		return CreateAudioPage();
	}

	private Control CreateInputSettingsPage()
	{
		var layout = CreateSettingsPageLayout();

		var ports = CreateSettingsGroupForm();
		_port1ControllerBox = AddComboSetting(ports, "Port 1 · Mouse / joystick", [], markRestart: false);
		ConfigureControllerChoices(_port1ControllerBox, 1);
		_port1ControllerBox.SelectionChanged += (_, _) => StageInputSettings();
		_port2ControllerBox = AddComboSetting(ports, "Port 2 · Main joystick", [], markRestart: false);
		ConfigureControllerChoices(_port2ControllerBox, 2);
		_port2ControllerBox.SelectionChanged += (_, _) => StageInputSettings();
		ports.Children.Add(SettingsNote("Use Port 1 for a mouse. Most games expect a joystick in Port 2."));
		layout.Children.Add(CreateSettingsGroup("Input ports", ports));

		var profile = CreateSettingsGroupForm();
		_controllerProfileChooser = AddComboSetting(profile, "Edit profile", [], markRestart: false);
		ConfigureControllerChoices(_controllerProfileChooser, 0);
		_controllerProfileChooser.SelectionChanged += (_, _) => RefreshSelectedControllerProfileEditor();
		_controllerProfileNameBox = AddTextSetting(profile, "Profile name", markRestart: false);
		_controllerProfileNameBox.LostFocus += (_, _) => ApplyControllerProfileEditor();
		_controllerProfileKindBox = AddComboSetting(profile, "Profile kind", ["None", "Mouse", "KeyboardJoystick", "Gamepad"], markRestart: false);
		_controllerProfileKindBox.SelectionChanged += (_, _) => ApplyControllerProfileEditor();
		layout.Children.Add(CreateSettingsGroup("Controller Profile", profile));

		var keyboardMap = CreateSettingsGroupForm();
		var labels = CopperScreenJoystickKeyMap.Actions;
		for (var i = 0; i < labels.Length; i++)
			keyboardMap.Children.Add(CreateKeyBindingRow(labels[i], i));
		keyboardMap.Children.Add(DisabledSettingsNote(_bindingButtons[0], "Select a keyboard joystick profile to change its keys."));
		keyboardMap.Children.Add(SettingsNote("CD32 uses Fire and Second fire for red and blue. The five extra buttons apply only to CD32. Press a gamepad button to check its mapping."));
		keyboardMap.Children.Add(CreatePanelButton("Restore standard bindings", ResetControllerBindings));
		layout.Children.Add(CreateSettingsGroup("Joystick and CD32 controls", keyboardMap));

		return CreateScrollableSettingsPage(layout);
	}

	private static StackPanel CreateSettingsPageLayout()
	{
		return new StackPanel
		{
			Orientation = Orientation.Vertical,
			Spacing = 8,
			Margin = new Thickness(0, 0, 8, 0)
		};
	}

	private static StackPanel CreateSettingsGroupForm()
	{
		return new StackPanel
		{
			Orientation = Orientation.Vertical,
			Spacing = 7
		};
	}

	private static ScrollViewer CreateScrollableSettingsPage(Control content)
	{
		return new ScrollViewer
		{
			Content = content,
			HorizontalAlignment = HorizontalAlignment.Stretch,
			VerticalAlignment = VerticalAlignment.Stretch
		};
	}

	private static Border CreateSettingsGroup(string title, Control content)
	{
		var layout = new StackPanel
		{
			Orientation = Orientation.Vertical,
			Spacing = 7
		};
		layout.Children.Add(new TextBlock
		{
			Text = title,
			FontSize = 13,
			FontWeight = FontWeight.SemiBold,
			Foreground = new SolidColorBrush(Color.FromRgb(220, 165, 120)),
			Margin = new Thickness(0, 0, 0, 1)
		});
		layout.Children.Add(content);

		return new Border
		{
			Background = new SolidColorBrush(Color.FromRgb(24, 29, 36)),
			BorderBrush = new SolidColorBrush(Color.FromRgb(70, 82, 98)),
			BorderThickness = new Thickness(1),
			CornerRadius = new CornerRadius(4),
			Padding = new Thickness(10, 8),
			HorizontalAlignment = HorizontalAlignment.Stretch,
			Child = layout
		};
	}

	private static Grid CreateSettingsGroupPair(Control left, Control right)
	{
		var grid = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto"), RowSpacing = 12 };
		grid.Children.Add(left);
		Grid.SetRow(right, 1);
		grid.Children.Add(right);
		return grid;
	}

	private TextBox AddTextSetting(StackPanel layout, string label, bool markRestart = true)
	{
		var box = new TextBox
		{
			MinWidth = 0,
			HorizontalAlignment = HorizontalAlignment.Stretch
		};
		if (markRestart)
		{
			box.TextChanged += (_, _) => MarkSettingsRestartRequired();
		}

		layout.Children.Add(CreateSettingsRow(label, box));
		return box;
	}

	private ComboBox AddComboSetting(StackPanel layout, string label, string[] items, bool markRestart = true)
	{
		var combo = new ComboBox
		{
			ItemsSource = items,
			MinWidth = 0,
			HorizontalAlignment = HorizontalAlignment.Stretch
		};
		if (markRestart)
		{
			combo.SelectionChanged += (_, _) => MarkSettingsRestartRequired();
		}

		if (items.Length > 0) ConfigureChoices(combo, label);
		layout.Children.Add(CreateSettingsRow(label, combo));
		return combo;
	}

	private static Control CreateSettingsRow(string label, Control control)
	{
		var row = new Grid
		{
			ColumnDefinitions =
			{
				new ColumnDefinition(new GridLength(SettingsRowLabelWidth)),
				new ColumnDefinition(new GridLength(1, GridUnitType.Star))
			},
			MinHeight = 28
		};
		row.Children.Add(new TextBlock
		{
			Text = label,
			Foreground = new SolidColorBrush(Color.FromRgb(198, 208, 220)),
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0, 0, 12, 0),
			VerticalAlignment = VerticalAlignment.Center
		});
		AutomationProperties.SetName(control, label);
		AutomationProperties.SetLabeledBy(control, (Control)row.Children[0]);
		control.HorizontalAlignment = HorizontalAlignment.Stretch;
		Grid.SetColumn(control, 1);
		row.Children.Add(control);
		return row;
	}

	private void ToggleSettings()
	{
		if (_settingsVisible)
		{
			HideSettings();
			return;
		}

		ShowSettingsWindow();
	}

	private void ShowSettingsWindow()
	{
		if (!_settingsVisible)
		{
			_masterVolumeSlider.Value = _outputVolume;
			_masterMuteBox.IsChecked = _outputMuted;
			RefreshSettingsUi();
		}
		_settingsVisible = true;
		ReleaseInteractiveInput();
		if (!_settingsWindow.IsVisible) _settingsWindow.Show(this);
		_settingsWindow.Activate();
		UpdateSettingsStatus();
		UpdateToolbarStatus();
	}

	private void HideSettings()
	{
		_outputVolume = _masterVolumeSlider.Value;
		_outputMuted = _masterMuteBox.IsChecked == true;
		_runtime?.SetOutputVolume(_outputMuted ? 0 : (float)(_outputVolume / 100));
		RememberSettingsEdits();
		if (!TryApplySettingsFromUi(out _) && _lastAutoSavedDraft != null)
			_settingsDraft = _lastAutoSavedDraft.Clone();
		if (_runtime == null) _committedSettings = _settingsDraft.Clone();
		RefreshSettingsUi();
		if (_runtime == null) _latestState = CreateIdleState(_settingsDraft);
		CloseSettingsAfterApply();
	}

	private void MarkSettingsRestartRequired()
	{
		if (_updatingSettingsUi)
		{
			return;
		}

		ClearSettingsStartupError();
		_settingsDraft.MarkRequiresRestart();
		UpdateSettingsStatus();
	}

	private void ClearSettingsStartupError()
	{
		_settingsStartupError = null;
	}

	private void ApplyFloppyDriveCountSetting()
	{
		if (_updatingSettingsUi)
		{
			return;
		}

		ClearSettingsStartupError();
		_settingsDraft.FloppyDriveCount = ParseDriveCount(_floppyDriveCountBox.SelectedItem);
		for (var i = _settingsDraft.FloppyDriveCount; i < _settingsDraft.DriveDiskPaths.Length; i++)
		{
			_settingsDraft.DriveDiskPaths[i] = null;
			SetDrivePathTextSilently(i, string.Empty);
		}
		_settingsDraft.MarkRequiresRestart();
        UpdateDriveSettingsEnabled();
		if (_runtime == null)
		{
			_latestState = CreateIdleState(_settingsDraft);
			UpdateToolbarStatus();
		}

		UpdateSettingsStatus();
	}

	private void ApplyRtcEnabledSetting()
	{
		if (_updatingSettingsUi)
		{
			return;
		}

		_settingsDraft.RtcEnabled = _rtcEnabledBox.IsChecked == true;
		MarkSettingsRestartRequired();
	}

	private void ApplyDrivePathTextSetting(int driveIndex)
	{
		if ((uint)driveIndex >= (uint)_settingsDraft.DriveDiskPaths.Length)
		{
			return;
		}

		var previousPath = _settingsDraft.DriveDiskPaths[driveIndex];
		var text = _drivePathBoxes[driveIndex].Text;
		_settingsDraft.DriveDiskPaths[driveIndex] = string.IsNullOrWhiteSpace(text)
			? null
			: text.Trim();
		if (_updatingSettingsUi)
		{
			return;
		}

		ClearSettingsStartupError();
		if (!string.Equals(previousPath, _settingsDraft.DriveDiskPaths[driveIndex], StringComparison.OrdinalIgnoreCase))
		{
			_settingsDraft.DriveWriteProtected[driveIndex] = true;
			_driveWriteProtectBoxes[driveIndex].IsChecked = true;
		}
		_settingsDraft.MarkRequiresRestart();
		if (driveIndex == 0 && _setupDiskBox.Text != text) _setupDiskBox.Text = text;
		if (_runtime == null)
		{
			_latestState = CreateIdleState(_settingsDraft);
			UpdateToolbarStatus();
		}

		UpdateSettingsStatus();
	}

	private void ApplyFloppySoundsEnabledSetting()
	{
		if (_updatingSettingsUi)
		{
			return;
		}

		_settingsDraft.FloppyDriveAudio = _settingsDraft.FloppyDriveAudio with
		{
			Enabled = _floppySoundsEnabledBox.IsChecked == true
		};
		MarkSettingsRestartRequired();
	}

	private void UpdateDriveSettingsEnabled()
	{
		for (var driveIndex = 0; driveIndex < _drivePathBoxes.Length; driveIndex++)
		{
			var connected = driveIndex < _settingsDraft.FloppyDriveCount;
            if (_driveMediaRows[driveIndex] is { } row) row.IsVisible = connected;
            _floppyDriveTypeBoxes[driveIndex].IsEnabled = connected;
			_drivePathBoxes[driveIndex].IsEnabled = connected;
			_driveBrowseButtons[driveIndex].IsEnabled = connected;
            CopperScreenDriveState? drive = driveIndex < _latestState.Drives.Length ? _latestState.Drives[driveIndex] : null;
            var ipf = drive is { } state && IsDrivePermanentlyReadOnly(state);
            _driveWriteProtectBoxes[driveIndex].IsEnabled = connected && !ipf;
            if (_driveSaveAdfButtons[driveIndex] is { } save) save.IsEnabled = connected && drive?.CanExportAdf == true;
            if (_driveEjectButtons[driveIndex] is { } eject)
                eject.IsEnabled = connected && (drive?.HasDisk == true || drive?.IsSwapPending == true);
            if (_driveActionNotes[driveIndex] is { } actionNote)
            {
                actionNote.IsVisible = connected && drive?.CanExportAdf != true;
                actionNote.Text = drive?.IsSwapPending == true ? "Wait for the disk change before saving."
                    : drive?.HasDisk == true ? "This disk cannot be exported as an ADF."
                    : "Insert a disk to use the drive actions.";
            }
            if (_driveUnsavedNotes[driveIndex] is { } unsaved) unsaved.IsVisible = drive?.HasUnsavedChanges == true;
            if (ipf)
            {
                var wasUpdating = _updatingSettingsUi;
                _updatingSettingsUi = true;
                try { _driveWriteProtectBoxes[driveIndex].IsChecked = true; }
                finally { _updatingSettingsUi = wasUpdating; }
            }
		}
	}

	private void SetDrivePathTextSilently(int driveIndex, string path)
	{
		if ((uint)driveIndex >= (uint)_drivePathBoxes.Length)
		{
			return;
		}

		var wasUpdating = _updatingSettingsUi;
		_updatingSettingsUi = true;
		try
		{
			_drivePathBoxes[driveIndex].Text = path;
		}
		finally
		{
			_updatingSettingsUi = wasUpdating;
		}
	}

	private void RefreshSettingsUi()
	{
		_updatingSettingsUi = true;
		try
		{
			_settingsCloseButton.Content = "Close";
			var profilesDirectory = CopperScreenProfileStore.GetUserProfilesDirectory(_recentSession.DataDirectory);
			var profiles = CopperScreenProfileStore.ListProfiles(AppContext.BaseDirectory, out var profileError, _recentSession.DataDirectory);
			_settingsStartupError ??= profileError;
			_profileDirectoryText.Text = profilesDirectory;
			_profileList.ItemsSource = profiles.OrderByDescending(profile => profile.IsAvailable).ThenBy(profile => profile.DisplayName).ToArray();
			_profileList.SelectedItem = profiles.FirstOrDefault(profile => string.Equals(profile.Id, _settingsDraft.Id, StringComparison.OrdinalIgnoreCase) &&
				string.Equals(profile.Path, _settingsDraft.SourcePath, StringComparison.OrdinalIgnoreCase))
				?? profiles.FirstOrDefault(profile => string.Equals(profile.Id, _settingsDraft.Id, StringComparison.OrdinalIgnoreCase));
			_profileIdBox.Text = _settingsDraft.Id;
			_profileNameBox.Text = _settingsDraft.DisplayName;
			_profileDescriptionBox.Text = _settingsDraft.Description;
			_kickstartRomBox.Text = _settingsDraft.KickstartRomPath ?? string.Empty;
			UpdateSettingsRomControls();
			_cpuBackendBox.SelectedItem = _settingsDraft.CpuBackend.ToString();
			_cpuFastestPossibleBox.IsChecked = _settingsDraft.CpuFastestPossible;
			_engineBox.SelectedItem = _settingsDraft.Engine.ToString();
			_agnusModelBox.SelectedItem = _settingsDraft.Chipset.DmaChip.ToString();
			_deniseModelBox.SelectedItem = _settingsDraft.Chipset.DisplayChip.ToString();
			SetChipRamChoices(_settingsDraft.Chipset.DmaChip);
			_chipRamBox.SelectedItem = _settingsDraft.ChipRamKb.ToString(System.Globalization.CultureInfo.InvariantCulture);
			_pseudoFastRamBox.Text = _settingsDraft.PseudoFastRamKb.ToString(System.Globalization.CultureInfo.InvariantCulture);
			_pseudoFastBaseBox.Text = _settingsDraft.PseudoFastBase;
			_realFastRamBox.Text = _settingsDraft.RealFastRamKb.ToString(System.Globalization.CultureInfo.InvariantCulture);
			_realFastBaseBox.Text = _settingsDraft.RealFastBase;
			_rtgVramBox.Text = _settingsDraft.RtgVramMb.ToString(System.Globalization.CultureInfo.InvariantCulture);
			_rtcEnabledBox.IsChecked = _settingsDraft.RtcEnabled;
			RefreshStartupDiagnosticsControls(_settingsDraft.StartupDiagnostics);
			_floppyDriveCountBox.SelectedItem = _settingsDraft.FloppyDriveCount.ToString(System.Globalization.CultureInfo.InvariantCulture);
			for (var driveIndex = 0; driveIndex < _drivePathBoxes.Length; driveIndex++)
			{
                _floppyDriveTypeBoxes[driveIndex].SelectedIndex = _settingsDraft.FloppyDriveTypes[driveIndex] == LightweightFloppyDriveType.HighDensity ? 1 : 0;
				_drivePathBoxes[driveIndex].Text = _settingsDraft.DriveDiskPaths[driveIndex] ?? string.Empty;
				_driveWriteProtectBoxes[driveIndex].IsChecked = _settingsDraft.DriveWriteProtected[driveIndex] ?? true;
			}
			UpdateDriveSettingsEnabled();

            RefreshHardfileSettings();
            RefreshSharedFolderSettings();
            _floppySoundsEnabledBox.IsChecked = _settingsDraft.FloppyDriveAudio.Enabled;
			_floppySoundModeBox.SelectedItem = _settingsDraft.FloppyDriveAudio.Mode.ToString();
			_floppySoundPackBox.Text = _settingsDraft.FloppyDriveAudio.SoundPack;
			_floppySoundVolumeBox.Text = _settingsDraft.FloppyDriveAudio.Volume.ToString(System.Globalization.CultureInfo.InvariantCulture);
			_lacedPresentationModeBox.SelectedItem = FormatLacedPresentationMode(_settingsDraft.PresentationOptions.LacedMode);
			_pixelAspectModeBox.SelectedItem = FormatPixelAspectMode(_settingsDraft.PresentationOptions.PixelAspectMode);
			RefreshControllerSelectors();
			_setupDiskBox.Text = _settingsDraft.DriveDiskPaths[0] ?? string.Empty;
			SelectSettingsPage(Math.Clamp(_settingsPageIndex, 0, _settingsPages.Length - 1));
		}
		finally
		{
			_updatingSettingsUi = false;
		}

		UpdateSettingsStatus();
	}

	private void RefreshControllerSelectors()
	{
		var wasUpdating = _updatingSettingsUi;
		_updatingSettingsUi = true;
		try
		{
			var profiles = _settingsDraft.Input.ControllerProfiles.ToArray();
			var selectedId = (_controllerProfileChooser.SelectedItem as CopperScreenControllerProfile)?.Id;
			_port1ControllerBox.ItemsSource = profiles;
			_port2ControllerBox.ItemsSource = profiles;
			_controllerProfileChooser.ItemsSource = profiles;
			SelectControllerProfile(_port1ControllerBox, _settingsDraft.Input.Port1ProfileId);
			SelectControllerProfile(_port2ControllerBox, _settingsDraft.Input.Port2ProfileId);
			_controllerProfileChooser.SelectedItem = profiles.FirstOrDefault(profile => string.Equals(profile.Id, selectedId, StringComparison.OrdinalIgnoreCase)) ??
				profiles.FirstOrDefault(profile => profile.Kind == CopperScreenControllerKind.KeyboardJoystick) ?? profiles.FirstOrDefault();

			RefreshSelectedControllerProfileEditor();
		}
		finally
		{
			_updatingSettingsUi = wasUpdating;
		}
		RefreshQuickInputControls();
	}

	private static void SelectControllerProfile(ComboBox combo, string profileId)
	{
		if (combo.ItemsSource is not IEnumerable<CopperScreenControllerProfile> profiles)
		{
			return;
		}

		combo.SelectedItem = profiles.FirstOrDefault(profile => string.Equals(profile.Id, profileId, StringComparison.OrdinalIgnoreCase));
	}

	private void UpdateSettingsStatus()
	{
		if (_settingsStatus == null || _updatingSettingsUi) return;
		RememberSettingsEdits();
		ApplyLiveSettings();
		UpdateSettingsBootHelp();
		var valid = CanStartFromSettings(out var error);
		_settingsRevertButton.IsVisible = _runtime != null;
		CopperScreenSettingsDraft? draft = null;
		try { draft = ReadSettingsDraft(); }
		catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or InvalidOperationException or NotSupportedException or ArgumentException or FormatException or OverflowException or System.Text.Json.JsonException) { }
		var pendingSettings = draft == null || StreamingPending || draft.NeedsRestartComparedWith(_committedSettings);
		UpdateStreamingStatus(draft ?? _settingsDraft);
		UpdateRunAheadStatus(draft ?? _settingsDraft);
		_settingsRevertButton.IsEnabled = _runtime != null && pendingSettings && !_applyingSettings && !_checkingDiskChanges && !_applyingLiveMedia;
		UpdateMachineControls();
		_settingsStartButton.IsEnabled = valid && !_applyingSettings;
		_settingsStartButton.Content = _runtime == null ? "Start Amiga" : "Restart Amiga";
		var statusError = _settingsStartupError ?? _recentSession.LastError;
		_settingsStatus.Foreground = valid && statusError == null ? MutedText : new SolidColorBrush(Color.Parse("#FFBCAC"));
		if (valid && statusError == null && _runtime != null && pendingSettings)
			_settingsStatus.Foreground = new SolidColorBrush(Color.Parse("#FFC477"));
		_settingsStatus.Text = statusError ?? (!valid ? error : _runtime == null
			? "Saved · Applies on start"
			: pendingSettings
				? "Saved · Restart required: " + PendingChanges(draft ?? _settingsDraft)
				: "Saved · Changes apply immediately");
		UpdateSettingsFooter();
		UpdateWelcomeStatus(valid, error);
		UpdateRestartNotice(valid);
		UpdateShellStatus(_latestState);
	}

	private bool CanStartFromSettings(out string error)
	{
		error = string.Empty;
		if (_profileIdBox == null || _masterVolumeSlider == null) return false;
		try
		{
			var draft = ReadSettingsDraft();
			var unavailable = CopperScreenAvailability.GetUnavailableReason(draft, AppContext.BaseDirectory);
			var romError = ValidateSelectedRom(draft);
			var identity = draft.WhdLoadFull || draft.KickstartSource == CopperScreenKickstartSource.MinimalDiskBoot
                ? null : _validatedRomIdentity;
            _romValidation.Text = romError ?? identity ?? (draft.KickstartSource == CopperScreenKickstartSource.CopperStart ? "CopperStart ROM ready · experimental" : draft.KickstartSource == CopperScreenKickstartSource.MinimalDiskBoot ? "CopperStart Mini (built in)" : draft.RomVersion switch
            {
                KickstartVersion.Kickstart20 => "Kickstart 2.x detected · compatibility may vary",
                KickstartVersion.Kickstart30 => "Kickstart 3.0 detected · compatibility may vary",
                KickstartVersion.Kickstart31 => "Kickstart 3.1 detected · compatibility may vary",
                KickstartVersion.CopperStartMini => "CopperStart Mini detected",
                KickstartVersion.CopperStartFull => "CopperStart Full detected",
                _ => "Kickstart 1.3 detected · compatibility may vary"
            });
			_romValidation.Foreground = romError == null ? MutedText : new SolidColorBrush(Color.Parse("#FFBCAC"));
			if (unavailable == null && romError == null && (draft.ExternalFull || draft.KickstartSource == CopperScreenKickstartSource.CopperStart) && draft.HardDrives.Count == 1)
            {
                var startup = draft.ToStartupOptions(AppContext.BaseDirectory);
                startup.HardDrives[0].ValidateCopperStart(checkImage: true,
                    fullFileSystems: CopperScreenCopperStartRom.HasFullFileSystemsFor(draft.ExternalFull || startup.Profile.Chipset.DisplayChip == DisplayChipModel.AgaLisa));
            }
			error = unavailable ?? romError ?? string.Empty;
			return error.Length == 0;
		}
		catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or NotSupportedException or IOException or InvalidDataException or UnauthorizedAccessException or FormatException or OverflowException or System.Text.Json.JsonException)
		{ error = ex.Message; return false; }
	}

	private void LoadSelectedProfile()
	{
		if (_updatingSettingsUi)
		{
			return;
		}

		if (_profileList.SelectedItem is not CopperScreenProfileSummary { IsAvailable: true } summary)
		{
			SetSettingsError("Select a profile to load.");
			return;
		}

		if (!CopperScreenProfile.TryLoad(summary.Path, AppContext.BaseDirectory, out var profile, out var error))
		{
			SetSettingsError(error ?? "Could not load profile.");
			return;
		}

		ClearSettingsStartupError();
		var selectedEngine = _engineBox.SelectedItem is "Legacy" ? CopperScreenEngine.Legacy : CopperScreenEngine.Lightweight;
		_settingsDraft = CopperScreenSettingsDraft.FromProfile(profile);
		_settingsDraft.Engine = selectedEngine;
		_settingsDraft.MarkRequiresRestart();
		SyncGamepadControllers();
		RefreshSettingsUi();
	}

	private void SaveCurrentProfile()
	{
		if (_whdLoadLaunch != null) { SetSettingsError("Stop the temporary WHDLoad session before saving a machine profile."); return; }
		if (!TryApplySettingsFromUi(out var error))
		{
			SetSettingsError(error);
			return;
		}

		try
		{
			var path = CopperScreenProfileStore.Save(_settingsDraft, AppContext.BaseDirectory, _recentSession.DataDirectory);
			RefreshSettingsUi();
			_settingsStatus.Foreground = new SolidColorBrush(Color.FromRgb(206, 248, 213));
			_settingsStatus.Text = "Saved " + path;
		}
		catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
		{
			SetSettingsError(ex.Message);
		}
	}

	private void SaveCurrentProfileAs()
	{
		if (_whdLoadLaunch != null) { SetSettingsError("Stop the temporary WHDLoad session before saving a machine profile."); return; }
		if (!TryApplySettingsFromUi(out var error))
		{
			SetSettingsError(error);
			return;
		}

		try
		{
			var path = CopperScreenProfileStore.SaveAs(_settingsDraft, AppContext.BaseDirectory, _recentSession.DataDirectory);
			RefreshSettingsUi();
			_settingsStatus.Foreground = new SolidColorBrush(Color.FromRgb(206, 248, 213));
			_settingsStatus.Text = "Saved copy " + path;
		}
		catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
		{
			SetSettingsError(ex.Message);
		}
	}

	private async Task<bool> StartRuntimeFromSettingsAsync(CopperScreenGameEntry? game = null)
	{
		if (_applyingSettings) return false;
		if (!TryApplySettingsFromUi(out var error)) { SetSettingsError(error); return false; }
		_applyingSettings = true;
		UpdateSettingsStatus();
		try
		{
			var options = _settingsDraft.ToStartupOptions(AppContext.BaseDirectory);
            if ((game ?? _playingGame) is { Media.Kind: CopperScreenLaunchKind.Floppy } floppy)
                options.FloppyGame = floppy;
			var previous = _runtime;
			var wasPaused = previous?.CurrentState.IsPaused ?? false;
			var resumePreviousOnFailure = previous != null && !wasPaused;
			if (previous != null)
			{
				if (!await PrepareLaunchTransitionAsync(previous)) return false;
			}
			CopperScreenRuntime replacement;
            try { replacement = CopperScreenRuntime.Create(options, previous, _initialStartupOptions.LowLatencyOverride ?? _recentSession.LowLatency,
                _recentSession.Streaming, _recentSession.RunAheadFields); }
			catch
			{
				if (resumePreviousOnFailure) await previous!.TogglePausedAsync();
				throw;
			}
			_runtime = CopperScreenRuntime.CreateReplacement(previous, () => replacement);
			_activeStreaming = _recentSession.Streaming;
			if (previous != null)
			{
				previous.FramePublished -= QueueFramePresentation;
				previous.HostClipboardTextChanged -= PublishGuestClipboardText;
				previous.HostClipboardImageChanged -= PublishGuestClipboardImage;
				previous.RecordingFailed -= ShowRecordingFailure;
			}
			_settingsDraft.ClearRestartRequired();
			_committedSettings = _settingsDraft.Clone();
			StartAttachedRuntime(_runtime, wasPaused);
			RememberCurrentSession();
			CloseSettingsAfterApply();
			_ = QueueHostClipboardTextAsync();
			await _bench.RefreshAsync(_latestState.DiskPath);
			RefreshDebuggerUi(_latestState.DebugSnapshot);
			PresentNextFrame(forceStatus: true);
			return true;
		}
		catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or NotSupportedException or IOException or InvalidDataException or UnauthorizedAccessException or OverflowException)
		{ SetSettingsError(ex.Message); return false; }
		finally { _applyingSettings = false; UpdateSettingsStatus(); }
	}

	private void StartAttachedRuntime(CopperScreenRuntime runtime, bool wasPaused)
	{
		ReleaseInteractiveInput();
		DisableCrtPhosphorPresentation();
		ApplyCommittedHostSettings();
		runtime.FramePublished += QueueFramePresentation;
		runtime.HostClipboardTextChanged += PublishGuestClipboardText;
		runtime.HostClipboardImageChanged += PublishGuestClipboardImage;
		runtime.RecordingFailed += ShowRecordingFailure;
		_latestState = runtime.CurrentState;
		_lastSeenFrameNumber = 0;
		_presentedFrames = 0;
		runtime.Start(paused: wasPaused);
		_latestState = runtime.CurrentState;
	}

    private CopperScreenSettingsDraft ReadSettingsDraft()
    {
        var draft = _settingsDraft.Clone();
        ReadHardfileSettings(draft);
        ReadSharedFolderSettings(draft);
		draft.Id = _profileIdBox.Text?.Trim() ?? string.Empty;
		draft.DisplayName = _profileNameBox.Text?.Trim() ?? string.Empty;
		draft.Description = _profileDescriptionBox.Text?.Trim() ?? string.Empty;
		draft.KickstartRomPath = string.IsNullOrWhiteSpace(_kickstartRomBox.Text) ? null : _kickstartRomBox.Text.Trim();
		draft.CpuBackend = ParseCpuSelection(_cpuBackendBox.SelectedItem);
		draft.CpuFastestPossible = draft.CpuBackend == M68kBackendKind.JitM68040 && _cpuFastestPossibleBox.IsChecked == true;
		draft.Engine = _engineBox.SelectedItem switch
		{
			"Lightweight" => CopperScreenEngine.Lightweight,
			"Legacy" => CopperScreenEngine.Legacy,
			_ => throw new InvalidOperationException("Select an engine.")
		};
		draft.Chipset = draft.Chipset with { DmaChip = Enum.Parse<DmaChipModel>(_agnusModelBox.SelectedItem as string ?? throw new InvalidOperationException("Select an Agnus model.")) };
		draft.Chipset = draft.Chipset with { DisplayChip = Enum.Parse<DisplayChipModel>(_deniseModelBox.SelectedItem as string ?? throw new InvalidOperationException("Select a Denise model.")) };
		draft.ChipRamKb = ParsePositiveInt(_chipRamBox.SelectedItem as string, "Chip RAM (KiB)");
		draft.PseudoFastRamKb = ParseNonNegativeInt(_pseudoFastRamBox.Text, "Pseudo-fast RAM KB");
		draft.PseudoFastBase = _pseudoFastBaseBox.Text?.Trim() ?? "$C00000";
		draft.RealFastRamKb = ParseNonNegativeInt(_realFastRamBox.Text, "Autoconfig fast RAM KB");
		draft.RealFastBase = draft.RealFastRamKb != _settingsDraft.RealFastRamKb && draft.RealFastRamKb <= 1048576
			? CopperScreenSettingsDraft.FormatAddress(draft.RealFastRamKb == 0 ? 0x200000 : CopperScreenDefaults.GetDefaultFastRamBase(checked(draft.RealFastRamKb * 1024)))
			: _realFastBaseBox.Text?.Trim() ?? "$200000";
		draft.RtgVramMb = ParseNonNegativeInt(_rtgVramBox.Text, "RTG VRAM MB");
		if (draft.RtgVramMb > 2048)
		{
			throw new InvalidOperationException("RTG VRAM MB must be between 0 and 2048.");
		}
		draft.RtcEnabled = _rtcEnabledBox.IsChecked == true;
		draft.StartupDiagnostics = ReadStartupDiagnostics(draft.Chipset.DmaChip);
		draft.FloppyDriveCount = ParseDriveCount(_floppyDriveCountBox.SelectedItem);
		for (var driveIndex = 0; driveIndex < _drivePathBoxes.Length; driveIndex++)
		{
            draft.FloppyDriveTypes[driveIndex] = _floppyDriveTypeBoxes[driveIndex].SelectedIndex == 1
                ? LightweightFloppyDriveType.HighDensity : LightweightFloppyDriveType.DoubleDensity;
			var drivePathText = _drivePathBoxes[driveIndex].Text;
			draft.DriveDiskPaths[driveIndex] = string.IsNullOrWhiteSpace(drivePathText)
				? null
				: drivePathText.Trim();
			draft.DriveWriteProtected[driveIndex] = _driveWriteProtectBoxes[driveIndex].IsChecked;
		}

		draft.FloppyDriveAudio = new FloppyDriveAudioOptions(
			_floppySoundsEnabledBox.IsChecked == true,
			ParseFloppyAudioModeSelection(_floppySoundModeBox.SelectedItem),
			string.IsNullOrWhiteSpace(_floppySoundPackBox.Text)
				? FloppyDriveAudioOptions.DefaultSoundPack
				: _floppySoundPackBox.Text.Trim(),
			FloppyDriveAudioOptions.ClampVolume(ParseFloat(_floppySoundVolumeBox.Text, "Sound volume")));
		draft.Input = ReadInputOptionsFromUi();
		draft.PresentationOptions = ReadPresentationOptionsFromUi();
		if (string.IsNullOrWhiteSpace(draft.Id)) throw new InvalidOperationException("Profile name is required in Profiles.");
		if (string.IsNullOrWhiteSpace(draft.DisplayName)) throw new InvalidOperationException("Display name is required in Profiles.");
		return draft;
	}

	private bool TryApplySettingsFromUi(out string error)
	{
		try { _settingsDraft = ReadSettingsDraft(); error = string.Empty; return true; }
		catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or FormatException or OverflowException)
		{ error = ex.Message; return false; }
	}

	private CopperScreenInputOptions ReadInputOptionsFromUi()
	{
		var port1Profile = _port1ControllerBox.SelectedItem as CopperScreenControllerProfile;
		var port2Profile = _port2ControllerBox.SelectedItem as CopperScreenControllerProfile;
		return CopperScreenInputOptions.Create(
			port1Profile?.Id,
			port2Profile?.Id,
			_settingsDraft.Input.ControllerProfiles);
	}

	private CopperScreenPresentationOptions ReadPresentationOptionsFromUi()
	{
		return new CopperScreenPresentationOptions(
			ParseLacedPresentationModeSelection(_lacedPresentationModeBox.SelectedItem),
			ParsePixelAspectModeSelection(_pixelAspectModeBox.SelectedItem));
	}

	private void RefreshSelectedControllerProfileEditor()
	{
		if (_controllerProfileChooser.SelectedItem is not CopperScreenControllerProfile profile)
		{
			return;
		}

		var previousUpdating = _updatingSettingsUi;
		_updatingSettingsUi = true;
		try
		{
			_controllerProfileNameBox.Text = profile.DisplayName;
			_controllerProfileKindBox.SelectedItem = profile.Kind.ToString();
			RefreshKeyBindingLabels(profile);
		}
		finally
		{
			_updatingSettingsUi = previousUpdating;
		}
	}

	private void ApplyControllerProfileEditor()
	{
		if (_updatingSettingsUi || _controllerProfileChooser.SelectedItem is not CopperScreenControllerProfile profile)
		{
			return;
		}

		try
		{
			ClearSettingsStartupError();
			var updated = profile with
			{
				DisplayName = string.IsNullOrWhiteSpace(_controllerProfileNameBox.Text)
					? profile.DisplayName
					: _controllerProfileNameBox.Text.Trim(),
				Kind = ParseControllerKindSelection(_controllerProfileKindBox.SelectedItem)
			};
			var profiles = _settingsDraft.Input.ControllerProfiles
				.Select(existing => string.Equals(existing.Id, updated.Id, StringComparison.OrdinalIgnoreCase) ? updated : existing)
				.ToArray();
			_settingsDraft.Input = _settingsDraft.Input.WithControllerProfiles(profiles);
			RefreshControllerSelectors();
			_updatingSettingsUi = true;
			try
			{
				_controllerProfileChooser.SelectedItem = _settingsDraft.Input.ControllerProfiles.FirstOrDefault(item =>
					string.Equals(item.Id, updated.Id, StringComparison.OrdinalIgnoreCase));
			}
			finally
			{
				_updatingSettingsUi = false;
			}

			RefreshSelectedControllerProfileEditor();
			UpdateSettingsStatus();
		}
		catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or FormatException)
		{
			SetSettingsError(ex.Message);
		}
	}

	private void StageInputSettings()
	{
		if (_updatingSettingsUi)
		{
			return;
		}

		try
		{
			ClearSettingsStartupError();
			_settingsDraft.Input = ReadInputOptionsFromUi();
			UpdateSettingsStatus();
		}
		catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or FormatException)
		{
			SetSettingsError(ex.Message);
		}
	}

	private void StagePresentationSettings()
	{
		if (_updatingSettingsUi)
		{
			return;
		}

		try
		{
			ClearSettingsStartupError();
			_settingsDraft.PresentationOptions = ReadPresentationOptionsFromUi();
			UpdateSettingsStatus();
		}
		catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or FormatException)
		{
			SetSettingsError(ex.Message);
		}
	}

	private static CopperScreenControllerKind ParseControllerKindSelection(object? value)
		=> Enum.TryParse<CopperScreenControllerKind>(value?.ToString(), ignoreCase: true, out var kind)
			? kind
			: CopperScreenControllerKind.None;

	private async Task PickSettingsDiskAsync(int driveIndex)
	{
		var topLevel = TopLevel.GetTopLevel(_settingsWindow);
		if (topLevel == null)
		{
			return;
		}

		var path = await PickReadableMediaPathAsync(topLevel, new FilePickerOpenOptions
		{
			Title = $"Select DF{driveIndex} disk image",
			AllowMultiple = false,
			FileTypeFilter = new[]
			{
				new FilePickerFileType("Amiga disk images")
				{
					Patterns = AmigaDiskImagePickerPatterns
				}
			}
		});
		if (path == null)
		{
			return;
		}

		if (await TryAssignArchiveDiskSetAsync(path).ConfigureAwait(true))
		{
			return;
		}

		ClearSettingsStartupError();
		_settingsDraft.DriveDiskPaths[driveIndex] = path;
		SetDrivePathTextSilently(driveIndex, path);
		if (driveIndex == 0) _setupDiskBox.Text = path;
		UpdateSettingsStatus();
	}

	private async Task SaveDiskAdfAsync(int driveIndex) => await TrySaveDiskAdfAsync(driveIndex);

	private async Task<bool> TrySaveDiskAdfAsync(int driveIndex)
	{
		if (_runtime == null) { SetSettingsError("Start the Amiga before saving a mounted disk."); return false; }
        var runtime = _runtime;
		var owner = _settingsVisible ? (TopLevel)_settingsWindow : this;
		var file = await owner.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
		{
			Title = $"Save DF{driveIndex} as ADF",
			SuggestedFileName = $"DF{driveIndex}-saved.adf",
			DefaultExtension = "adf",
			ShowOverwritePrompt = true,
			FileTypeChoices = [new FilePickerFileType("Amiga disk image") { Patterns = ["*.adf"] }]
		});
		if (file?.TryGetLocalPath() is not { } path) return false;
        if (_runtime != runtime) { SetSettingsError("The session changed. Choose Save ADF again."); return false; }
		var result = await runtime.SaveAdfAsync(driveIndex, path, overwriteExisting: File.Exists(path),
            stateDirectory: runtime.StateDirectory(_recentSession.DataDirectory));
		if (_runtime != runtime) return false;
		_latestState = result.State;
		if (!result.Success) SetSettingsError(result.Message);
		ShowDiskFeedback(result.Message, result.Success);
		UpdateToolbarStatus();
		return result.Success;
	}

	private bool _allowDiscardOnClose, _checkingDiskChanges;

	private Task<bool> ConfirmDiscardOnCloseAsync(string? message = null, bool directStorage = false)
	{
		var dialog = new Window { Title = message == null ? "Unsaved floppy changes" : "Storage could not be saved", Width = 460, Height = message == null ? 185 : 290,
			CanResize = false, WindowStartupLocation = WindowStartupLocation.CenterOwner };
		var keep = new Button { Content = "Keep open" };
		var discard = new Button { Content = directStorage ? "Close despite save error" : "Discard and close" };
		keep.Click += (_, _) => dialog.Close(false);
		discard.Click += (_, _) => dialog.Close(true);
		dialog.Content = new StackPanel { Margin = new Thickness(20), Spacing = 16, Children =
		{
			new TextBlock { Text = message ?? "Floppy disks have unsaved changes. Use Save ADF in Floppy settings to keep them.", TextWrapping = TextWrapping.Wrap },
			new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Children = { keep, discard } }
		} };
		return dialog.ShowDialog<bool>(this);
	}

	private async Task<bool> TryAssignArchiveDiskSetAsync(string path)
	{
		if (!CopperScreenDiskImageArchive.TryReadDiskSet(path, out var diskSet, out var error))
		{
			return false;
		}

		if (error != null)
		{
			SetSettingsError(error);
			return true;
		}

		if (diskSet == null || diskSet.Entries.Count < 2)
		{
			return false;
		}

		var result = await ShowArchiveDiskAssignmentDialogAsync(diskSet).ConfigureAwait(true);
		if (result == null)
		{
			return true;
		}

		await ApplyArchiveDiskAssignmentsAsync(result).ConfigureAwait(true);
		return true;
	}

	private Task<ArchiveDiskAssignmentDialogResult?> ShowArchiveDiskAssignmentDialogAsync(CopperScreenArchiveDiskSet diskSet)
	{
		var defaultAssignments = diskSet.CreateDefaultAssignments();
		var choices = new List<ArchiveEntryChoice> { new("(empty)", null) };
		choices.AddRange(diskSet.Entries.Select(entry => new ArchiveEntryChoice(entry.ToString(), entry.ReferencePath)));
		var comboBoxes = new ComboBox[4];
		var rowLabels = new TextBlock[4];
		var currentDriveCount = _settingsDraft.FloppyDriveCount;
		var canConnectExtraDrives = currentDriveCount < 4;
		var connectExtraBox = canConnectExtraDrives
			? new CheckBox
			{
				Content = "Connect additional drives (requires restart)",
				IsEnabled = true,
				IsChecked = false,
				Foreground = new SolidColorBrush(Color.FromRgb(220, 226, 235)),
				Margin = new Thickness(0, 2, 0, 2)
			}
			: null;

		var dialog = new Window
		{
			Title = "Assign ZIP Disk Images",
			SizeToContent = SizeToContent.WidthAndHeight,
			CanResize = false,
			WindowStartupLocation = WindowStartupLocation.CenterOwner,
			Background = new SolidColorBrush(Color.FromRgb(14, 18, 24))
		};

		var layout = new Grid
		{
			Width = 640,
			RowDefinitions =
			{
				new RowDefinition(GridLength.Auto),
				new RowDefinition(GridLength.Auto),
				new RowDefinition(GridLength.Auto),
				new RowDefinition(GridLength.Auto)
			},
			Margin = new Thickness(14)
		};

		var title = new TextBlock
		{
			Text = $"{Path.GetFileName(diskSet.ArchivePath)} contains {diskSet.Entries.Count} disk images",
			FontSize = 17,
			FontWeight = FontWeight.SemiBold,
			Foreground = Brushes.White,
			Margin = new Thickness(0, 0, 0, 4)
		};
		Grid.SetRow(title, 0);
		layout.Children.Add(title);

		var details = new TextBlock
		{
			Text = "Assign images to DF0–DF3. Previous / Next and F12 change the disk in DF0. All disks are read-only.",
			Foreground = new SolidColorBrush(Color.FromRgb(190, 202, 218)),
			TextWrapping = TextWrapping.Wrap,
			Margin = new Thickness(0, 0, 0, 8)
		};
		Grid.SetRow(details, 1);
		layout.Children.Add(details);

		var form = CreateSettingsGroupForm();
		if (connectExtraBox != null)
		{
			form.Children.Add(connectExtraBox);
		}

		for (var driveIndex = 0; driveIndex < comboBoxes.Length; driveIndex++)
		{
			var combo = new ComboBox
			{
				ItemsSource = choices,
				MinWidth = 420,
				HorizontalAlignment = HorizontalAlignment.Stretch
			};
			var defaultPath = defaultAssignments[driveIndex].DiskPath;
			combo.SelectedItem = choices.FirstOrDefault(choice => string.Equals(choice.DiskPath, defaultPath, StringComparison.Ordinal)) ?? choices[0];
			comboBoxes[driveIndex] = combo;
			var label = new TextBlock
			{
				Text = $"DF{driveIndex}",
				Foreground = new SolidColorBrush(Color.FromRgb(198, 208, 220)),
				VerticalAlignment = VerticalAlignment.Center
			};
			rowLabels[driveIndex] = label;
			form.Children.Add(CreateSettingsRow(label, combo));
		}

		if (connectExtraBox != null)
		{
			connectExtraBox.IsCheckedChanged += (_, _) => RefreshDriveRows();
		}
		RefreshDriveRows();

		Grid.SetRow(form, 2);
		layout.Children.Add(form);

		var commands = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Spacing = 6,
			HorizontalAlignment = HorizontalAlignment.Right,
			Margin = new Thickness(0, 12, 0, 0)
		};
		commands.Children.Add(CreatePanelButton("Cancel", () => dialog.Close(null)));
		commands.Children.Add(CreatePanelButton("Assign", () =>
		{
			var assignments = new CopperScreenDriveDiskAssignment[4];
			var enabledDriveCount = GetEnabledDriveCount();
			for (var driveIndex = 0; driveIndex < assignments.Length; driveIndex++)
			{
				var selected = driveIndex < enabledDriveCount ? comboBoxes[driveIndex].SelectedItem as ArchiveEntryChoice : null;
				assignments[driveIndex] = new CopperScreenDriveDiskAssignment(driveIndex, selected?.DiskPath);
			}

			var driveCount = Math.Max(currentDriveCount, GetRequiredDriveCount(assignments));
			dialog.Close(new ArchiveDiskAssignmentDialogResult(assignments, driveCount));
		}));
		Grid.SetRow(commands, 3);
		layout.Children.Add(commands);

		dialog.Content = new Border
		{
			Background = new SolidColorBrush(Color.FromRgb(20, 24, 31)),
			BorderBrush = new SolidColorBrush(Color.FromRgb(92, 108, 132)),
			BorderThickness = new Thickness(1),
			Padding = new Thickness(0),
			Child = layout
		};

		return dialog.ShowDialog<ArchiveDiskAssignmentDialogResult?>(this);

		void RefreshDriveRows()
		{
			var driveCount = GetEnabledDriveCount();
			for (var driveIndex = 0; driveIndex < comboBoxes.Length; driveIndex++)
			{
				var enabled = driveIndex < driveCount;
				comboBoxes[driveIndex].IsEnabled = enabled;
				rowLabels[driveIndex].Foreground = new SolidColorBrush(enabled
					? Color.FromRgb(198, 208, 220)
					: Color.FromRgb(118, 129, 145));
			}
		}

		int GetEnabledDriveCount()
			=> connectExtraBox?.IsChecked == true ? 4 : currentDriveCount;
	}

	private static Grid CreateSettingsRow(TextBlock label, Control control)
	{
		var row = new Grid
		{
			ColumnDefinitions =
			{
				new ColumnDefinition(new GridLength(SettingsRowLabelWidth)),
				new ColumnDefinition(new GridLength(1, GridUnitType.Star))
			},
			MinHeight = 28
		};
		row.Children.Add(label);
		control.HorizontalAlignment = HorizontalAlignment.Stretch;
		Grid.SetColumn(control, 1);
		row.Children.Add(control);
		return row;
	}

	private async Task ApplyArchiveDiskAssignmentsAsync(ArchiveDiskAssignmentDialogResult result)
	{
		if (_settingsVisible || result.FloppyDriveCount != _settingsDraft.FloppyDriveCount)
		{
			if (!_settingsVisible) ShowSettingsWindow();
			_settingsDraft.FloppyDriveCount = result.FloppyDriveCount;
			foreach (var assignment in result.Assignments)
				_settingsDraft.DriveDiskPaths[assignment.DriveIndex] = assignment.DiskPath;
			RefreshSettingsUi();
			UpdateSettingsStatus();
		}
		else
		{
			foreach (var assignment in result.Assignments)
			{
				if (assignment.DriveIndex >= result.FloppyDriveCount) continue;
				if (assignment.DiskPath is { } path) await InsertDriveDiskAsync(assignment.DriveIndex, path);
				else if (_runtime != null) await CompleteDiskCommandAsync(_runtime.EjectDiskAsync(assignment.DriveIndex));
				else
				{
					_settingsDraft.DriveDiskPaths[assignment.DriveIndex] = null;
					_committedSettings.DriveDiskPaths[assignment.DriveIndex] = null;
					SetDrivePathTextSilently(assignment.DriveIndex, string.Empty);
				}
			}
			if (_runtime == null) { _latestState = CreateIdleState(_settingsDraft); UpdateToolbarStatus(); }
		}
	}

	private static int GetRequiredDriveCount(IReadOnlyList<CopperScreenDriveDiskAssignment> assignments)
	{
		var driveCount = 1;
		foreach (var assignment in assignments)
		{
			if (!string.IsNullOrWhiteSpace(assignment.DiskPath))
			{
				driveCount = Math.Max(driveCount, assignment.DriveIndex + 1);
			}
		}

		return Math.Clamp(driveCount, 1, 4);
	}

	private void SetSettingsError(string error)
	{
		_settingsStartupError = error;
		_settingsStatus.IsVisible = true;
		_settingsStatus.Text = error;
		_settingsStatus.Foreground = new SolidColorBrush(Color.FromRgb(255, 194, 194));
		UpdateWelcomeStatus(false, error);
	}

	private static M68kBackendKind ParseCpuSelection(object? value)
		=> value?.ToString() switch
		{
			string backend when string.Equals(backend, "JitM68040", StringComparison.OrdinalIgnoreCase) => M68kBackendKind.JitM68040,
			string backend when string.Equals(backend, "AccurateM68020", StringComparison.OrdinalIgnoreCase) => M68kBackendKind.AccurateM68020,
			string backend when string.Equals(backend, "AccurateM68010", StringComparison.OrdinalIgnoreCase) => M68kBackendKind.AccurateM68010,
			string backend when string.Equals(backend, "AccurateM68EC020", StringComparison.OrdinalIgnoreCase) => M68kBackendKind.AccurateM68EC020,
			string backend when string.Equals(backend, "AccurateM68030", StringComparison.OrdinalIgnoreCase) => M68kBackendKind.AccurateM68030,
			string backend when string.Equals(backend, "AccurateM68040", StringComparison.OrdinalIgnoreCase) => M68kBackendKind.AccurateM68040,
			string backend when string.Equals(backend, "AccurateM68060", StringComparison.OrdinalIgnoreCase) => M68kBackendKind.AccurateM68060,
			_ => M68kBackendKind.AccurateM68000
		};

	private static FloppyDriveAudioMode ParseFloppyAudioModeSelection(object? value)
		=> string.Equals(value?.ToString(), "Samples", StringComparison.OrdinalIgnoreCase)
			? FloppyDriveAudioMode.Samples
			: FloppyDriveAudioMode.Synthetic;

	private static CopperScreenLacedPresentationMode ParseLacedPresentationModeSelection(object? value)
		=> string.Equals(value?.ToString(), "CRT phosphor", StringComparison.OrdinalIgnoreCase)
			? CopperScreenLacedPresentationMode.CrtPhosphor
			: CopperScreenLacedPresentationMode.StableWeave;

	private static string FormatLacedPresentationMode(CopperScreenLacedPresentationMode mode)
		=> mode == CopperScreenLacedPresentationMode.CrtPhosphor
			? "CRT phosphor"
			: "Stable weave";

	private static CopperScreenPixelAspectMode ParsePixelAspectModeSelection(object? value)
		=> string.Equals(value?.ToString(), "CRT-correct aspect", StringComparison.OrdinalIgnoreCase)
			? CopperScreenPixelAspectMode.CrtCorrect
			: CopperScreenPixelAspectMode.Lcd;

	private static string FormatPixelAspectMode(CopperScreenPixelAspectMode mode)
		=> mode == CopperScreenPixelAspectMode.CrtCorrect
			? "CRT-correct aspect"
			: "LCD crisp (1:1 hires / 1:2 superhires)";

	private static int ParseDriveCount(object? value)
		=> int.TryParse(value?.ToString(), out var count) ? Math.Clamp(count, 1, 4) : 1;

	private static int ParsePositiveInt(string? value, string label)
	{
		if (!int.TryParse(value, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var result) ||
			result <= 0)
		{
			throw new InvalidOperationException(label + " must be positive.");
		}

		return result;
	}

	private static int ParseNonNegativeInt(string? value, string label)
	{
		if (!int.TryParse(value, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var result) ||
			result < 0)
		{
			throw new InvalidOperationException(label + " cannot be negative.");
		}

		return result;
	}

	private static float ParseFloat(string? value, string label)
	{
		if (!float.TryParse(value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var result))
		{
			throw new InvalidOperationException(label + " must be a number.");
		}

		return result;
	}

	private Border CreateCopperBenchPanel()
	{
		var panel = new Grid
		{
			RowDefinitions =
			{
				new RowDefinition(GridLength.Auto),
				new RowDefinition(GridLength.Auto),
				new RowDefinition(new GridLength(1, GridUnitType.Star)),
				new RowDefinition(GridLength.Auto)
			}
		};

		var title = new TextBlock
		{
			Text = "CopperBench",
			FontSize = 18,
			FontWeight = FontWeight.SemiBold,
			Foreground = Brushes.White,
			Margin = new Thickness(0, 0, 0, 6)
		};
		Grid.SetRow(title, 0);
		panel.Children.Add(title);

		var navigation = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Spacing = 6,
			Margin = new Thickness(0, 0, 0, 8)
		};
		navigation.Children.Add(CreatePanelButton("Up", async () =>
		{
			if (_runtime == null)
			{
				return;
			}

			await _bench.GoUpAsync(_runtime.CurrentState.DiskPath).ConfigureAwait(true);
			RefreshCopperBenchUi();
		}));
		navigation.Children.Add(CreatePanelButton("Refresh", async () =>
		{
			if (_runtime == null)
			{
				return;
			}

			await _bench.RefreshAsync(_runtime.CurrentState.DiskPath).ConfigureAwait(true);
			RefreshCopperBenchUi();
		}));
		_benchPath.Foreground = Brushes.White;
		_benchPath.VerticalAlignment = VerticalAlignment.Center;
		navigation.Children.Add(_benchPath);
		Grid.SetRow(navigation, 1);
		panel.Children.Add(navigation);

		var browserAndPreview = new Grid
		{
			ColumnDefinitions =
			{
				new ColumnDefinition(new GridLength(350)),
				new ColumnDefinition(new GridLength(1, GridUnitType.Star))
			}
		};

		var entryScroller = new Border
		{
			Background = new SolidColorBrush(Color.FromArgb(230, 8, 10, 14)),
			BorderBrush = new SolidColorBrush(Color.FromRgb(48, 58, 72)),
			BorderThickness = new Thickness(1),
			Margin = new Thickness(0, 0, 10, 0),
			Child = new ScrollViewer
			{
				VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
				HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
				Content = _entryList
			}
		};
		Grid.SetColumn(entryScroller, 0);
		browserAndPreview.Children.Add(entryScroller);

		_benchDetails.Foreground = new SolidColorBrush(Color.FromRgb(220, 226, 235));
		_benchDetails.TextWrapping = TextWrapping.Wrap;
		_benchDetails.Margin = new Thickness(10);
		var previewPane = new Border
		{
			Background = new SolidColorBrush(Color.FromArgb(215, 13, 18, 26)),
			BorderBrush = new SolidColorBrush(Color.FromRgb(48, 58, 72)),
			BorderThickness = new Thickness(1),
			Child = new ScrollViewer
			{
				VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
				HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
				Content = _benchDetails
			}
		};
		Grid.SetColumn(previewPane, 1);
		browserAndPreview.Children.Add(previewPane);
		Grid.SetRow(browserAndPreview, 2);
		panel.Children.Add(browserAndPreview);

		var commands = new StackPanel
		{
			Orientation = Orientation.Horizontal,
			Spacing = 6
		};
		commands.Children.Add(CreatePanelButton("Open/Run", () =>
		{
			_ = ActivateCopperBenchSelectedAsync();
		}));
		commands.Children.Add(CreatePanelButton("Hide", () =>
		{
			_bench.HideOverlay();
			RefreshCopperBenchUi();
		}));
		Grid.SetRow(commands, 3);
		panel.Children.Add(commands);

		return new Border
		{
			Width = 820,
			Margin = new Thickness(12, 78, 0, 12),
			Padding = new Thickness(12),
			CornerRadius = new CornerRadius(6),
			Background = new SolidColorBrush(Color.FromArgb(235, 20, 24, 31)),
			BorderBrush = new SolidColorBrush(Color.FromRgb(92, 108, 132)),
			BorderThickness = new Thickness(1),
			HorizontalAlignment = HorizontalAlignment.Left,
			VerticalAlignment = VerticalAlignment.Stretch,
			Child = panel
		};
	}

	private Border CreateDebuggerPanel()
	{
		var panel = new Grid
		{
			RowDefinitions =
			{
				new RowDefinition(GridLength.Auto),
				new RowDefinition(GridLength.Auto),
				new RowDefinition(new GridLength(1, GridUnitType.Star)),
				new RowDefinition(GridLength.Auto)
			}
		};

		_debuggerTitle.Text = "Debugger";
		_debuggerTitle.FontSize = 18;
		_debuggerTitle.FontWeight = FontWeight.SemiBold;
		_debuggerTitle.Foreground = Brushes.White;
		_debuggerTitle.Margin = new Thickness(0, 0, 0, 6);
		Grid.SetRow(_debuggerTitle, 0);
		panel.Children.Add(_debuggerTitle);

		_debuggerMessage.Foreground = new SolidColorBrush(Color.FromRgb(242, 208, 161));
		_debuggerMessage.TextWrapping = TextWrapping.Wrap;
		_debuggerMessage.Margin = new Thickness(0, 0, 0, 10);
		Grid.SetRow(_debuggerMessage, 1);
		panel.Children.Add(_debuggerMessage);

		var details = new Grid
		{
			ColumnDefinitions =
			{
				new ColumnDefinition(new GridLength(DebuggerLeftColumnWidth, GridUnitType.Star)),
				new ColumnDefinition(new GridLength(DebuggerPanelWidth - DebuggerLeftColumnWidth, GridUnitType.Star))
			},
			RowDefinitions =
			{
				new RowDefinition(new GridLength(1, GridUnitType.Star)),
				new RowDefinition(new GridLength(160))
			}
		};

		_debuggerRegisters.FontFamily = FontFamily.Parse("Consolas");
		_debuggerRegisters.FontSize = 12;
		_debuggerRegisters.Foreground = new SolidColorBrush(Color.FromRgb(224, 231, 241));
		_debuggerRegisters.TextWrapping = TextWrapping.NoWrap;
		var registerPane = CreateDebuggerPane(_debuggerRegisters);
		Grid.SetColumn(registerPane, 0);
		Grid.SetRow(registerPane, 0);
		details.Children.Add(registerPane);

		var disassemblyPane = BuildDisassemblyPane();
		disassemblyPane.Margin = new Thickness(10, 0, 0, 0);
		Grid.SetColumn(disassemblyPane, 1);
		Grid.SetRow(disassemblyPane, 0);
		details.Children.Add(disassemblyPane);

		_debuggerDevices.FontFamily = FontFamily.Parse("Consolas");
		_debuggerDevices.FontSize = 12;
		_debuggerDevices.Foreground = new SolidColorBrush(Color.FromRgb(214, 224, 238));
		_debuggerDevices.TextWrapping = TextWrapping.Wrap;
		var devicePane = CreateDebuggerPane(_debuggerDevices);
		devicePane.Margin = new Thickness(0, 10, 0, 0);
		Grid.SetColumn(devicePane, 0);
		Grid.SetRow(devicePane, 1);
		details.Children.Add(devicePane);

		_debuggerStack.FontFamily = FontFamily.Parse("Consolas");
		_debuggerStack.FontSize = 12;
		_debuggerStack.Foreground = new SolidColorBrush(Color.FromRgb(218, 223, 232));
		_debuggerStack.TextWrapping = TextWrapping.NoWrap;
		var stackPane = CreateDebuggerPane(_debuggerStack);
		stackPane.Margin = new Thickness(10, 10, 0, 0);
		Grid.SetColumn(stackPane, 1);
		Grid.SetRow(stackPane, 1);
		details.Children.Add(stackPane);

        _debuggerCpuView = details;
        Grid.SetRow(details, 2);
        panel.Children.Add(details);
        _debuggerInspector = new SelectableTextBlock { Focusable = true, FontFamily = _debuggerRegisters.FontFamily, FontSize = 13,
            Foreground = _debuggerRegisters.Foreground, TextWrapping = TextWrapping.NoWrap };
        _debuggerInspectorPane = CreateDebuggerPane(_debuggerInspector);
        _debuggerInspectorPane.IsVisible = false;
        Grid.SetRow(_debuggerInspectorPane, 2);
        panel.Children.Add(_debuggerInspectorPane);
        _debugGraphicsPane = CreateGraphicsPane();
        Grid.SetRow(_debugGraphicsPane, 2);
        panel.Children.Add(_debugGraphicsPane);

        var commands = BuildDebuggerCommands();
		Grid.SetRow(commands, 3);
		panel.Children.Add(commands);

		return new Border
		{
			MaxWidth = DebuggerPanelWidth,
			Margin = new Thickness(12, 78, 12, 12),
			Padding = new Thickness(12),
			CornerRadius = new CornerRadius(6),
			Background = new SolidColorBrush(Color.FromArgb(242, 18, 20, 25)),
			BorderBrush = new SolidColorBrush(Color.FromRgb(188, 103, 72)),
			BorderThickness = new Thickness(1),
			HorizontalAlignment = HorizontalAlignment.Stretch,
			VerticalAlignment = VerticalAlignment.Stretch,
			IsVisible = false,
			Child = panel
		};
	}

	private static Border CreateDebuggerPane(TextBlock content)
	{
		content.Margin = new Thickness(8);
		return new Border
		{
			Background = new SolidColorBrush(Color.FromArgb(230, 8, 10, 14)),
			BorderBrush = new SolidColorBrush(Color.FromRgb(56, 66, 82)),
			BorderThickness = new Thickness(1),
			Child = new ScrollViewer
			{
				VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
				HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
				Content = content
			}
		};
	}

	private void CopyDebuggerReport()
	{
		var snapshot = _visibleDebugSnapshot;
		if (snapshot == null)
		{
			return;
		}

		var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
		if (clipboard != null)
		{
			_ = clipboard.SetTextAsync(snapshot.ToReport());
		}
	}

	private static Button CreateToolbarButton(string text, Action action, string tooltip)
	{
		var button = new Button
		{
			Content = text,
			Foreground = CopperScreenAppearance.Text,
			Background = CopperScreenAppearance.ControlSurface,
			BorderThickness = new Thickness(0),
			CornerRadius = new CornerRadius(8),
			FontSize = 14,
			MinHeight = 40,
			Padding = new Thickness(10, 7),
			MinWidth = 0
		};
		AutomationProperties.SetName(button, text);
		CopperScreenAppearance.ConfigureKeyboardFocus(button);
		ToolTip.SetTip(button, tooltip);
		button.Click += (_, _) => action();
		return button;
	}

	private static TextBlock CreateToolbarTextBlock(double fontSize, TextAlignment textAlignment = TextAlignment.Left)
	{
		return new TextBlock
		{
			Foreground = CopperScreenAppearance.Text,
			FontFamily = FontFamily.Parse("Consolas"),
			FontSize = fontSize,
			TextAlignment = textAlignment,
			TextWrapping = TextWrapping.NoWrap,
			TextTrimming = TextTrimming.CharacterEllipsis,
			VerticalAlignment = VerticalAlignment.Center
		};
	}

	private static Border CreateIndicatorBox(TextBlock text, double width, string tooltip)
	{
		var border = new Border
		{
			Width = width,
			Height = 30,
			Background = ToolbarInset,
			BorderBrush = QuietBorder,
			BorderThickness = new Thickness(1),
			CornerRadius = new CornerRadius(6),
			Padding = new Thickness(4, 1),
			Child = text
		};
		ToolTip.SetTip(border, tooltip);
		return border;
	}

	private Button CreateDriveStatusButton(Border indicator, int driveIndex)
	{
		var button = new Button
		{
			Content = indicator,
			Background = Brushes.Transparent,
			BorderThickness = new Thickness(0),
			Padding = new Thickness(0),
			MinWidth = 0,
			Cursor = new Cursor(StandardCursorType.Hand)
		};
		AutomationProperties.SetName(button, $"DF{driveIndex}: insert or change disk");
		ToolTip.SetTip(button, $"DF{driveIndex}: click to insert or change disk image");
		button.Click += async (_, _) =>
		{
			await OpenDiskPickerAsync(driveIndex).ConfigureAwait(true);
		};
		return button;
	}

	private static Button CreatePanelButton(string text, Action action)
	{
		var button = new Button
		{
			Content = text,
			Foreground = CopperScreenAppearance.Text,
			Background = CopperScreenAppearance.ControlSurface,
			BorderThickness = new Thickness(0),
			CornerRadius = new CornerRadius(8),
			Padding = new Thickness(12, 6),
			MinHeight = 34
		};
		button.MinHeight = 40;
		CopperScreenAppearance.ConfigureKeyboardFocus(button);
		button.Click += (_, _) => action();
		return button;
	}

	private async void ToggleCopperBench()
	{
		if (_runtime == null)
		{
			ShowSettingsWindow();
			return;
		}

		await _bench.ToggleOverlayAsync(_runtime.CurrentState.DiskPath).ConfigureAwait(true);
		RefreshCopperBenchUi();
	}

	private async void TogglePause()
	{
		if (_runtime == null)
		{
			return;
		}

		await ToggleRuntimePauseAsync().ConfigureAwait(true);
	}

	private void ToggleFullscreen()
	{
		ReleaseMouseGrab();
		if (WindowState != WindowState.FullScreen && _bench.IsToolbarVisible) _bench.ToggleToolbar();
		WindowState = WindowState == WindowState.FullScreen
			? WindowState.Normal
			: WindowState.FullScreen;
		RefreshCopperBenchUi();
	}

	private void ApplyWindowPresentationMode()
	{
		if (_applyingShellLayout) return;
		_applyingShellLayout = true;
		try
		{
			var fullscreen = WindowState == WindowState.FullScreen;
			if (fullscreen) SizeToContent = SizeToContent.Manual;
			_toolbar.IsVisible = fullscreen ? _bench.IsToolbarVisible : _windowedControlsVisible;
			// Once sized, let the presenter fit the available area with its existing
			// uniform scaling and pixel-aspect correction.
			_root.RowDefinitions[1].Height = SizeToContent == SizeToContent.Manual || _runtime == null
				? new GridLength(1, GridUnitType.Star)
				: GridLength.Auto;
			_presenter.DevicePixelExactLayout = SizeToContent != SizeToContent.Manual;
			_presenter.HorizontalAlignment = HorizontalAlignment.Stretch;
			_presenter.VerticalAlignment = VerticalAlignment.Stretch;
			_presenter.InvalidateMeasure();

			UpdateAdaptiveControlsLayout(fullscreen);
			if (fullscreen)
			{
				Grid.SetRow(_presenter, 0);
				Grid.SetRowSpan(_presenter, 3);
				Grid.SetRow(_benchPanel, 0);
				Grid.SetRowSpan(_benchPanel, 2);
				_benchPanel.Margin = new Thickness(12, 78, 0, 12);
				Grid.SetRow(_debuggerPanel, 0);
				Grid.SetRowSpan(_debuggerPanel, 2);
				_debuggerPanel.Margin = new Thickness(12, 78, 12, 12);
				Grid.SetRow(_gamepadAssignmentOverlay, 0);
				Grid.SetRowSpan(_gamepadAssignmentOverlay, 2);
				return;
			}

			Grid.SetRow(_presenter, 1);
			Grid.SetRowSpan(_presenter, 1);
			Grid.SetRow(_benchPanel, 1);
			Grid.SetRowSpan(_benchPanel, 1);
			_benchPanel.Margin = new Thickness(12, 12, 0, 12);
			Grid.SetRow(_debuggerPanel, 1);
			Grid.SetRowSpan(_debuggerPanel, 1);
			_debuggerPanel.Margin = new Thickness(12, 12, 12, 12);
			Grid.SetRow(_gamepadAssignmentOverlay, 1);
			Grid.SetRowSpan(_gamepadAssignmentOverlay, 1);
		}
		finally { _applyingShellLayout = false; }
	}

	private void ToggleOverscan()
	{
		_showFullOverscan = !_showFullOverscan;
		ApplyPresenterViewport();
		RefreshCopperBenchUi();
	}

	private void ApplyPresenterViewport()
	{
		if (_showFullOverscan)
		{
			var viewport = _presenterGeometry.FullViewport ??
				new PixelRect(0, 0, _presenter.PixelWidth, _presenter.PixelHeight);
			_presenter.SetSourceViewport(viewport.X, viewport.Y, viewport.Width, viewport.Height);
		}
		else
		{
			var viewport = GetCroppedPresentationViewport(_presenterGeometry);
			_presenter.SetSourceViewport(viewport.X, viewport.Y, viewport.Width, viewport.Height);
		}

		ReleaseMouseGrab();
	}

	internal static PixelRect GetCroppedPresentationViewport(CopperScreenPresentationGeometry geometry)
		=> geometry.GetCroppedViewport();

	private void ApplyPresenterGeometry(CopperScreenPresentationGeometry? frameGeometry = null)
	{
		var geometry = frameGeometry ?? _runtime?.PresentationGeometry ?? _presenterGeometry;
		_presenter.HorizontalPixelAspect = geometry.GetHorizontalPixelAspect(_presentationOptions.PixelAspectMode);
		if (_presenterGeometry != geometry)
		{
			_presenterGeometry = geometry;
			ApplyPresenterViewport();
		}
	}

	private bool BeginMouseGrab(PointerEventArgs args)
	{
		if (_runtime == null || _settingsVisible || !_inputOptions.IsMousePort(0)) return false;
		if (_mouseGrabActive)
		{
			return true;
		}

		if (!TryGetPresenterCenterFramebufferPoint(out var center))
		{
			return false;
		}

		_mouseGrabActive = true;
		UpdateShellStatus(_latestState);
		_mouseGrabWaitingForCenter = true;
		_mouseGrabPointer = args.Pointer;
		_mouseGrabCenterFramebufferPoint = center;
		ResetMouseTracking();
		args.Pointer.Capture(_presenter);
		if (args.Pointer.Captured != _presenter || !RecenterMouseGrabPointer())
		{
			ReleaseInteractiveInput();
			return false;
		}

		return true;
	}

	private void PreserveMouseGrabOnButtonRelease(IPointer pointer)
	{
		if (_mouseGrabRecapturePending)
		{
			return;
		}

		// Avalonia clears mouse capture after the last button-up handler returns.
		_mouseGrabRecapturePending = true;
		Dispatcher.UIThread.Post(() =>
		{
			if (!_mouseGrabRecapturePending || _mouseGrabPointer != pointer)
			{
				return;
			}

			_mouseGrabRecapturePending = false;
			if (IsActive && _presenter.IsKeyboardFocusWithin && pointer.Captured == null)
			{
				pointer.Capture(_presenter);
			}
			if (pointer.Captured != _presenter)
			{
				ReleaseInteractiveInput();
			}
		}, DispatcherPriority.Input);
	}

	private void ReleaseMouseGrab()
	{
		// Clear ownership before releasing capture: Avalonia may synchronously
		// raise PointerCaptureLost and run the complete input-release path.
		var pointer = _mouseGrabPointer;
		_mouseGrabPointer = null;
		_mouseGrabRecapturePending = false;

		_mouseGrabActive = false;
		UpdateShellStatus(_latestState);
		_mouseGrabWaitingForCenter = false;
		_mouseGrabRecenterPending = false;
		_mouseGrabCenterFramebufferPoint = null;
		_mouseGrabCenterScreenPoint = null;
		ResetMouseTracking();
		if (pointer?.Captured == _presenter)
		{
			pointer.Capture(null);
		}
	}

	private static bool IsNearFramebufferPoint(Point left, Point right)
	{
		return Math.Abs(left.X - right.X) < 0.75 &&
			Math.Abs(left.Y - right.Y) < 0.75;
	}

	internal static bool IsMouseGrabCenterPoint(Point framebufferPoint, Point centerFramebufferPoint)
		=> IsNearFramebufferPoint(framebufferPoint, centerFramebufferPoint);

	internal static bool IsNearScreenPoint(PixelPoint left, PixelPoint right)
		=> Math.Abs(left.X - right.X) <= 1 &&
			Math.Abs(left.Y - right.Y) <= 1;

	internal static bool IsMouseGrabRecenterEcho(
		Point framebufferPoint,
		Point centerFramebufferPoint,
		PixelPoint? screenPoint,
		PixelPoint? centerScreenPoint)
	{
		if (!IsMouseGrabCenterPoint(framebufferPoint, centerFramebufferPoint))
		{
			return false;
		}

		return !centerScreenPoint.HasValue ||
			(screenPoint.HasValue &&
			screenPoint.Value.X == centerScreenPoint.Value.X &&
			screenPoint.Value.Y == centerScreenPoint.Value.Y);
	}

	private bool TryGetPresenterCenterFramebufferPoint(out Point framebufferPoint)
	{
		if (!_presenter.TryGetRenderedImageCenter(out var center))
		{
			framebufferPoint = default;
			return false;
		}

		return _presenter.TryMapPointToFramebufferUnclamped(center, out framebufferPoint);
	}

	private bool TryGetGrabbedMouseFramebufferPoint(PointerEventArgs args, out Point framebufferPoint, out PixelPoint? screenPoint)
	{
		if (OperatingSystem.IsWindows() && TryGetCursorScreenPoint(out var currentScreenPoint))
		{
			screenPoint = currentScreenPoint;
			var presenterPoint = _presenter.PointToClient(currentScreenPoint);
			return _presenter.TryMapPointToFramebufferUnclamped(presenterPoint, out framebufferPoint);
		}

		screenPoint = null;
		return _presenter.TryMapPointToFramebufferUnclamped(args.GetPosition(_presenter), out framebufferPoint);
	}

	private bool TryRecenterMousePointer()
	{
		if (!OperatingSystem.IsWindows() || _presenter.Bounds.Width <= 0 || _presenter.Bounds.Height <= 0)
		{
			return false;
		}

		try
		{
			if (!_presenter.TryGetRenderedImageCenter(out var center))
			{
				return false;
			}

			var screenPoint = _presenter.PointToScreen(center);
			if (!SetCursorPos(screenPoint.X, screenPoint.Y))
			{
				return false;
			}

			_mouseGrabCenterScreenPoint = screenPoint;
			if (_presenter.TryMapPointToFramebufferUnclamped(_presenter.PointToClient(screenPoint), out var framebufferPoint))
			{
				_mouseGrabCenterFramebufferPoint = framebufferPoint;
			}

			return true;
		}
		catch (InvalidOperationException)
		{
			return false;
		}
	}

	private bool RecenterMouseGrabPointer()
	{
		if (!TryRecenterMousePointer())
		{
			return false;
		}

		_mouseGrabRecenterPending = true;
		return true;
	}

	private void ResetMouseTracking()
	{
		_lastMouseX = null;
		_lastMouseY = null;
		_mouseDeltaRemainderX = 0;
		_mouseDeltaRemainderY = 0;
	}

	[DllImport("user32.dll")]
	private static extern bool SetCursorPos(int x, int y);

	private static bool TryGetCursorScreenPoint(out PixelPoint point)
	{
		if (GetCursorPos(out var nativePoint))
		{
			point = new PixelPoint(nativePoint.X, nativePoint.Y);
			return true;
		}

		point = default;
		return false;
	}

	[DllImport("user32.dll")]
	private static extern bool GetCursorPos(out NativePoint point);

	[StructLayout(LayoutKind.Sequential)]
	private struct NativePoint
	{
		public int X;
		public int Y;
	}

	private void ToggleNumpadMode()
	{
		ReleaseInteractiveInput();
		_numpadMode = _numpadMode == NumpadInputMode.Joystick
			? NumpadInputMode.AmigaKeys
			: NumpadInputMode.Joystick;
		RefreshCopperBenchUi();
		PresentFrame(catchUpAudio: false);
	}

	private async Task OpenDiskPickerAsync(int driveIndex)
	{
		var topLevel = TopLevel.GetTopLevel(this);
		if (topLevel == null)
		{
			return;
		}

		var path = await PickReadableMediaPathAsync(topLevel, new FilePickerOpenOptions
		{
			Title = $"Insert Amiga disk image in DF{driveIndex}",
			AllowMultiple = false,
			FileTypeFilter = new[]
			{
				new FilePickerFileType("Amiga disk images")
				{
					Patterns = AmigaDiskImagePickerPatterns
				}
			}
		});
		if (path == null)
		{
			return;
		}

		if (await TryAssignArchiveDiskSetAsync(path).ConfigureAwait(true))
		{
			return;
		}

		await InsertDriveDiskAsync(driveIndex, path).ConfigureAwait(true);
	}

	private async Task ShowCopperBenchAsync()
	{
		if (_runtime == null)
		{
			return;
		}

		await _bench.ShowOverlayAsync(_runtime.CurrentState.DiskPath).ConfigureAwait(true);
		RefreshCopperBenchUi();
	}

	private async Task ToggleRuntimePauseAsync()
	{
		if (_runtime == null)
		{
			return;
		}

		var result = await _runtime.TogglePausedAsync().ConfigureAwait(true);
		_latestState = result.State;
		_bench.SetStatusMessage(result.Message);
		RefreshCopperBenchUi();
		PresentFrame(catchUpAudio: false);
		// Session controls reflect the completed command even when the final queued
		// frame predates it and no more frames will arrive while paused.
		_latestState = result.State;
		UpdateToolbarStatus(result.State);
	}

	private async Task ResetRuntimeAsync()
	{
		if (_runtime == null || _applyingSettings || _checkingDiskChanges)
		{
			return;
		}

		_applyingSettings = true;
		UpdateToolbarStatus();
		try
		{
			var wasPaused = _runtime.CurrentState.IsPaused;
			if (!await PrepareLaunchTransitionAsync(_runtime)) return;
			var result = await _runtime.ResetAsync(paused: wasPaused).ConfigureAwait(true);
            if (result.Success) ClearDebuggerStopBaseline();
			if (result.State.IsPaused != wasPaused) result = await _runtime.TogglePausedAsync();
			_latestState = result.State;
			_bench.ResetPath();
			if (_bench.IsOverlayVisible)
			{
				await _bench.RefreshAsync(result.State.DiskPath).ConfigureAwait(true);
			}

			_bench.SetStatusMessage(result.Message);
			RefreshDebuggerUi(result.State.DebugSnapshot);
			RefreshCopperBenchUi();
			PresentFrame(catchUpAudio: false);
		}
		catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or InvalidOperationException)
		{ SetSettingsError(ex.Message + " Keep the session open and export your disk before retrying."); }
		finally { _applyingSettings = false; UpdateSettingsStatus(); UpdateToolbarStatus(); }
	}

	private Task InsertDiskAsync(string path)
		=> _runtime == null ? Task.CompletedTask : CompleteDiskCommandAsync(_runtime.InsertDiskAsync(path));

	internal async Task InsertDriveDiskAsync(int driveIndex, string path)
	{
		if ((uint)driveIndex >= (uint)_settingsDraft.FloppyDriveCount) return;
		if (_runtime == null && _welcomeCopperOs)
		{ SetSettingsError("Use Resume workspace to choose CopperOS storage, or switch to disk boot to import a disk. Your workspace is unchanged."); return; }
		if (_runtime != null) await CompleteDiskCommandAsync(_runtime.InsertDriveDiskAsync(driveIndex, path));
		else
		{
			try { _ = CopperScreenDiskImageArchive.LoadDiskImage(path); }
			catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or NotSupportedException)
			{ SetSettingsError("Could not read the selected disk: " + ex.Message + " Choose an existing supported image or a readable archive. The previous selection is unchanged."); return; }
			ClearSettingsStartupError();
			_settingsDraft.DriveDiskPaths[driveIndex] = path;
			_committedSettings.DriveDiskPaths[driveIndex] = path;
			_settingsDraft.DriveWriteProtected[driveIndex] = _committedSettings.DriveWriteProtected[driveIndex] = true;
			_driveWriteProtectBoxes[driveIndex].IsChecked = true;
			SetDrivePathTextSilently(driveIndex, path);
			if (driveIndex == 0) _setupDiskBox.Text = path;
			_latestState = CreateIdleState(_settingsDraft);
			_recentSession.RememberDisk(path);
			RememberCurrentSession();
			RefreshWelcomeRecentDisks();
			UpdateSettingsStatus();
			UpdateToolbarStatus();
		}
	}

	private Task InsertNextDiskAsync() => ChangeGameDiskAsync(1);

	private Task InsertPreviousDiskAsync() => ChangeGameDiskAsync(-1);

	private Task ChangeGameDiskAsync(int delta)
	{
		if (_runtime == null) return Task.CompletedTask;
		var next = _playingGame?.Media.Adjacent(_runtime.CurrentState.DiskPath, delta);
		return next != null ? InsertDriveDiskAsync(0, next) :
			CompleteDiskCommandAsync(delta > 0 ? _runtime.InsertNextDiskAsync() : _runtime.InsertPreviousDiskAsync());
	}

	private async Task ToggleWriteProtectAsync()
	{
		if (_runtime == null)
		{
			return;
		}

		var drive = _latestState.Drives.Length > 0
			? _latestState.Drives[0]
			: new CopperScreenDriveState(0, false, false, "No disk", null, 0, 0, false, false, false, false);
		if (!drive.Connected || !drive.HasDisk)
		{
			return;
		}

		var result = await _runtime.SetDriveWriteProtectedAsync(0, !drive.WriteProtected).ConfigureAwait(true);
		_latestState = result.State;
		_bench.SetStatusMessage(result.Message);
		RefreshCopperBenchUi();
		PresentFrame(catchUpAudio: false);
	}

	private void SyncDiskSettings(CopperScreenState state)
	{
		_bench.ResetPath();
		foreach (var drive in state.Drives)
		{
			_committedSettings.DriveDiskPaths[drive.Index] = drive.DiskPath;
			_settingsDraft.DriveDiskPaths[drive.Index] = drive.DiskPath;
			_committedSettings.DriveWriteProtected[drive.Index] = _settingsDraft.DriveWriteProtected[drive.Index] = drive.WriteProtected;
			SetDrivePathTextSilently(drive.Index, drive.DiskPath ?? string.Empty);
		}
		var wasUpdating = _updatingSettingsUi;
		_updatingSettingsUi = true;
		try { _setupDiskBox.Text = _settingsDraft.DriveDiskPaths[0] ?? string.Empty; }
		finally { _updatingSettingsUi = wasUpdating; }
	}

	private async Task CompleteDiskCommandAsync(Task<CopperScreenCommandResult> command)
	{
		if (_runtime == null)
		{
			return;
		}

		CopperScreenCommandResult result;
		try { result = await command.ConfigureAwait(true); }
		catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or NotSupportedException)
		{ ShowDiskFeedback(ex.Message, false); return; }
		_latestState = result.State;
		if (result.Success)
		{
			SyncDiskSettings(result.State);
			RememberCurrentSession();
		}
		ShowDiskFeedback(result.Message, result.Success);

		if (_bench.IsOverlayVisible)
		{
			await _bench.RefreshAsync(result.State.DiskPath).ConfigureAwait(true);
		}

		_bench.SetStatusMessage(result.Message);
		RefreshCopperBenchUi();
		PresentFrame(catchUpAudio: false);
	}

	private async Task ActivateCopperBenchSelectedAsync()
	{
		if (_runtime == null)
		{
			return;
		}

		await _bench.ActivateSelectedAsync(
			_runtime.CurrentState.DiskPath,
			path => _runtime.LaunchCopperBenchPathAsync(path)).ConfigureAwait(true);
		_latestState = _runtime.CurrentState;
		RefreshCopperBenchUi();
		PresentFrame(catchUpAudio: false);
	}

	private void RefreshCopperBenchUi()
	{
		ApplyWindowPresentationMode();
		_benchPanel.IsVisible = _bench.IsOverlayVisible && _visibleDebugSnapshot == null;
		_benchToggleButton.Content = "CopperBench — Not yet available";
		_overscanButton.Content = _showFullOverscan ? "Overscan: Full" : "Overscan: Cropped";
		_benchPath.Text = _bench.DisplayPath;
		RefreshEntryList();
		RefreshCopperBenchDetails();
		UpdateToolbarStatus();
		TryShowNextGamepadAssignmentOverlay();
	}

	private void RefreshDebuggerUi(CopperScreenDebugSnapshot? snapshot)
	{
        if (!ReferenceEquals(_visibleDebugSnapshot, snapshot) ||
            (_debugBaseline is { } baseline && baseline.Runtime != _runtime))
            UpdateDebuggerStopActions(snapshot);
		ApplyWindowPresentationMode();
		if (ReferenceEquals(_visibleDebugSnapshot, snapshot))
		{
			_debuggerPanel.IsVisible = snapshot != null;
			_benchPanel.IsVisible = _bench.IsOverlayVisible && snapshot == null;
			TryShowNextGamepadAssignmentOverlay();
			return;
		}

        var priorInstruction = _visibleDebugSnapshot?.InstructionAddresses.FirstOrDefault();
        var openingDebugger = _visibleDebugSnapshot == null && snapshot != null;
		_visibleDebugSnapshot = snapshot;
        if (openingDebugger)
        {
            RefreshCopperPlay();
            ReleaseInteractiveInput();
        }
		_debuggerPanel.IsVisible = snapshot != null;
		_benchPanel.IsVisible = _bench.IsOverlayVisible && snapshot == null;
		if (snapshot == null)
		{
            ShowGraphics(null);
            _debuggerInspector.Text = "";
			_debuggerTitle.Text = "Debugger";
			_debuggerMessage.Text = string.Empty;
			_debuggerRegisters.Text = string.Empty;
			_debuggerDisassembly.ItemsSource = null;
			_debuggerStack.Text = string.Empty;
			_debuggerDevices.Text = string.Empty;
			TryShowNextGamepadAssignmentOverlay();
			return;
		}

		_debuggerTitle.Text = "Debugger - " + snapshot.ReasonCode;
		_debuggerMessage.Text = snapshot.Message;
		_debuggerRegisters.Text = snapshot.Cpu.FormatRegisters();
		ShowDisassembly(snapshot, priorInstruction);
		_debuggerStack.Text = string.Join(Environment.NewLine, snapshot.StackWords);
		_debuggerDevices.Text = FormatDebuggerDevices(snapshot);
        UpdateDebuggerInspector(snapshot);
		TryShowNextGamepadAssignmentOverlay();
	}

	private static string FormatDebuggerDevices(CopperScreenDebugSnapshot snapshot)
	{
		var builder = new StringBuilder();
		foreach (var stop in snapshot.Diagnostics) builder.AppendLine(stop);
		if (snapshot.Diagnostics.Length > 0) builder.AppendLine();
		builder.AppendLine($"{snapshot.CpuBackendName}   Frame {snapshot.FrameNumber:N0}");
		builder.AppendLine(snapshot.ProfileName);
		if (snapshot.DiskName != snapshot.ProfileName) builder.AppendLine(snapshot.DiskName);
		foreach (var drive in snapshot.Drives)
			if (drive.Connected) builder.AppendLine(CopperScreenDebugSnapshot.FormatDrive(drive));
		if (!string.IsNullOrWhiteSpace(snapshot.DiskPath))
		{
			builder.AppendLine();
			builder.AppendLine(snapshot.DiskPath);
		}
		return builder.ToString();
	}

	private void RefreshEntryList()
	{
		_entryList.Children.Clear();
		for (var i = 0; i < _bench.Entries.Count; i++)
		{
			var entry = _bench.Entries[i];
			var index = i;
			var selected = index == _bench.SelectedIndex;
			var button = new Button
			{
				HorizontalAlignment = HorizontalAlignment.Stretch,
				HorizontalContentAlignment = HorizontalAlignment.Stretch,
				Background = selected
					? new SolidColorBrush(Color.FromRgb(54, 75, 105))
					: new SolidColorBrush(Color.FromRgb(18, 24, 33)),
				BorderBrush = selected
					? new SolidColorBrush(Color.FromRgb(110, 150, 205))
					: new SolidColorBrush(Color.FromRgb(42, 52, 66)),
				BorderThickness = new Thickness(1),
				Padding = new Thickness(8, 5),
				Content = new TextBlock
				{
					Text = entry.ToString(),
					Foreground = Brushes.White,
					TextTrimming = TextTrimming.CharacterEllipsis
				}
			};
			button.Click += (_, _) =>
			{
				_bench.SelectIndex(index);
				RefreshCopperBenchUi();
			};
			button.DoubleTapped += async (_, _) =>
			{
				_bench.SelectIndex(index);
				await ActivateCopperBenchSelectedAsync().ConfigureAwait(true);
			};
			_entryList.Children.Add(button);
		}
	}

	private void RefreshCopperBenchDetails()
	{
		_benchDetails.Text = _bench.SelectedDetails;
	}

	private void UpdateToolbarStatus()
	{
		UpdateToolbarStatus(_latestState);
	}

	private void UpdateToolbarStatus(CopperScreenState state)
	{
		_faultBanner.IsVisible = state.FaultMessage != null;
		if (state.FaultMessage is { } fault)
		{
			SetText(_faultMessage, $"Emulation stopped: {fault}\nChoose Restart to recover.");
			if (_mouseGrabActive) ReleaseMouseGrab();
		}
        var primaryDrive = state.Drives.FirstOrDefault();
        _writeProtectButton.IsEnabled = primaryDrive.CanExportAdf;
        _writeProtectButton.Content = primaryDrive.HasDisk && !primaryDrive.WriteProtected ? "DF0 writable" : "DF0 read-only";
        UpdateDriveSettingsEnabled();
		_overscanButton.Content = _showFullOverscan ? "Overscan: Full" : "Overscan: Cropped";
		SetText(_ledFilterStatus, state.AudioFilterEnabled ? "LED/F ON" : "LED/F OFF");
		StyleIndicator(
			_ledFilterBox,
			state.AudioFilterEnabled ? Color.FromRgb(28, 72, 45) : Color.FromRgb(34, 36, 40),
			state.AudioFilterEnabled ? Color.FromRgb(91, 160, 103) : Color.FromRgb(66, 70, 78),
			state.AudioFilterEnabled ? Color.FromRgb(210, 255, 218) : Color.FromRgb(148, 154, 164));
		SetText(_cpuPcStatus, $"PC {state.Cpu.ProgramCounter & 0x00FF_FFFF:X6}");
		SetText(_lastPcStatus, $"Previous PC {state.Cpu.LastInstructionProgramCounter & 0x00FF_FFFF:X6}");
		SetText(_frameStatus, $"Frame {state.FrameNumber}");
		SetText(_perfStatus, $"Audio {state.QueuedAudioBuffers} · Drop {state.DroppedFrames}");
		SetPerformanceToolTip(state);

		for (var driveIndex = 0; driveIndex < _driveStatusTexts.Length; driveIndex++)
		{
			var drive = driveIndex < state.Drives.Length
				? state.Drives[driveIndex]
				: new CopperScreenDriveState(driveIndex, false, false, "No disk", null, 0, 0, false, false, false, false);
			UpdateDriveStatus(drive, drive.IsSwapPending);
		}
		UpdateShellStatus(state);
	}

	private void SetPerformanceToolTip(CopperScreenState state)
	{
		var text =
			$"Queued audio buffers: {state.QueuedAudioBuffers}\n" +
			$"Dropped frames: {state.DroppedFrames}\n" +
			$"Skipped by presenter: {state.PresentationSkippedFrames}\n" +
			$"Dropped, no free buffer: {state.PresentationBufferDroppedFrames}\n" +
			$"Video queue: {state.PresentationQueueDepth}/{state.PresentationQueueCapacity}\n" +
			$"Video queue throttles: {state.PresentationQueueFullThrottleCount}\n" +
			$"Emulator frame: {state.LastEmulationFrameMilliseconds:F2} ms\n" +
			$"  CPU/boot: {state.LastCpuFrameMilliseconds:F2} ms\n" +
			$"  Hardware catch-up: {state.LastHardwareFrameMilliseconds:F2} ms\n" +
			$"  Display render: {state.LastDisplayFrameMilliseconds:F2} ms\n" +
			$"  Audio extract/mix: {state.LastAudioFrameMilliseconds:F2} ms\n" +
			$"Presentation buffer reserve: {state.LastPresentationBufferReserveMilliseconds:F2} ms\n" +
			$"Runtime publish: {state.LastPublishFrameMilliseconds:F2} ms\n" +
			$"Runtime publish copy: {state.LastPublishCopyMilliseconds:F2} ms\n" +
			$"Presentation callback: {_lastPresentationFrameMilliseconds:F2} ms\n" +
			$"Framebuffer upload: {_lastPresenterUpdateMilliseconds:F2} ms\n" +
			$"Framebuffer render: {_presenter.LastRenderMilliseconds:F2} ms";
		ToolTip.SetTip(_perfStatusBox, text);
		ToolTip.SetTip(_perfStatus, text);
	}

	private void UpdateDriveStatus(CopperScreenDriveState drive, bool swapping)
	{
		var text = _driveStatusTexts[drive.Index];
		var box = _driveStatusBoxes[drive.Index];
		var button = _driveStatusButtons[drive.Index];
		button.IsEnabled = drive.Connected && !_settingsVisible;
		AutomationProperties.SetName(button, drive.Connected ? $"DF{drive.Index}: change disk image" : $"DF{drive.Index}: not connected");
		button.Cursor = drive.Connected
			? new Cursor(StandardCursorType.Hand)
			: new Cursor(StandardCursorType.Arrow);
		var tooltip = BuildDriveTooltip(drive, swapping);
		ToolTip.SetTip(button, tooltip);
		ToolTip.SetTip(box, tooltip);

		if (swapping)
		{
			SetText(text, $"DF{drive.Index} swap");
			StyleIndicator(box, Color.FromRgb(74, 58, 26), Color.FromRgb(152, 118, 52), Color.FromRgb(255, 226, 162));
			return;
		}

		if (!drive.Connected)
		{
			SetText(text, $"DF{drive.Index} · Not connected");
			StyleIndicator(box, Color.FromRgb(24, 25, 27), Color.FromRgb(48, 50, 54), Color.FromRgb(106, 112, 120));
			return;
		}

		if (!drive.HasDisk)
		{
			SetText(text, $"DF{drive.Index} · Empty");
			StyleIndicator(box, Color.FromRgb(29, 33, 38), Color.FromRgb(58, 64, 72), Color.FromRgb(145, 152, 162));
			return;
		}

		var flags = string.Concat(drive.ActiveDma ? 'D' : drive.MotorOn ? 'M' : '-', drive.Selected ? 'S' : '-');
		SetText(text, $"DF{drive.Index} {drive.Cylinder:00}.{drive.Head} {flags}{(drive.WriteProtected ? "P" : "W")}");
		if (drive.ActiveDma)
		{
			StyleIndicator(box, Color.FromRgb(76, 35, 28), Color.FromRgb(182, 93, 66), Color.FromRgb(255, 220, 202));
		}
		else if (drive.MotorOn)
		{
			StyleIndicator(box, Color.FromRgb(70, 58, 25), Color.FromRgb(160, 128, 48), Color.FromRgb(255, 234, 170));
		}
		else if (drive.Selected)
		{
			StyleIndicator(box, Color.FromRgb(28, 57, 75), Color.FromRgb(72, 139, 178), Color.FromRgb(207, 239, 255));
		}
		else
		{
			StyleIndicator(box, Color.FromRgb(28, 39, 35), Color.FromRgb(62, 88, 77), Color.FromRgb(184, 218, 202));
		}
	}

	private static string BuildDriveTooltip(CopperScreenDriveState drive, bool swapping)
	{
		if (!drive.Connected)
		{
			return $"DF{drive.Index}: drive not connected";
		}

		if (swapping)
		{
			var pendingDisk = string.IsNullOrWhiteSpace(drive.DiskPath) ? drive.DiskName : drive.DiskPath;
			return $"DF{drive.Index}: changing disk\n{pendingDisk}";
		}

		if (!drive.HasDisk)
		{
			return $"DF{drive.Index}: empty\nClick to insert a disk image";
		}

		var insertedDisk = string.IsNullOrWhiteSpace(drive.DiskPath) ? drive.DiskName : drive.DiskPath;
		return $"DF{drive.Index}: {drive.DiskName} ({drive.Format})\n{insertedDisk}\nWrite protect: {(drive.WriteProtected ? "on" : "off")}" +
			(drive.HasUnsavedChanges ? "\nUnsaved changes — use Settings > Storage > Floppy drives > Save ADF" : "") + "\nClick to change disk image";
	}

	private void SetWriteProtectToolTip(string text)
	{
		ToolTip.SetTip(_writeProtectButton, new TextBlock
		{
			Text = text,
			Foreground = Brushes.White
		});
	}

	private static void SetText(TextBlock text, string value)
	{
		if (!string.Equals(text.Text, value, StringComparison.Ordinal))
		{
			text.Text = value;
		}
	}

	private static void StyleIndicator(Border box, Color background, Color border, Color foreground)
	{
		box.Background = new SolidColorBrush(background);
		box.BorderBrush = new SolidColorBrush(border);
		if (box.Child is TextBlock text)
		{
			text.Foreground = new SolidColorBrush(foreground);
		}
	}

	[Flags]
	internal enum JoystickKeys
	{
		None = 0,
		NumPad1 = 1 << 0,
		NumPad2 = 1 << 1,
		NumPad3 = 1 << 2,
		NumPad4 = 1 << 3,
		NumPad5 = 1 << 4,
		NumPad6 = 1 << 5,
		NumPad7 = 1 << 6,
		NumPad8 = 1 << 7,
		NumPad9 = 1 << 8,
		Decimal = 1 << 9,
		Delete = 1 << 10
	}

	internal static int CalculateFramesToRender(int? queuedAudioBuffers, bool catchUpAudio)
		=> CopperScreenRuntime.CalculateFramesToRender(queuedAudioBuffers, catchUpAudio);
}
