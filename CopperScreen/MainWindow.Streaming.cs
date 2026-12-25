using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace CopperScreen;

internal sealed partial class MainWindow
{
    private readonly StreamingLaunch _streamingLaunch = StreamingLaunch.Read();
    private CopperScreenStreaming _activeStreaming;
    private Action _refreshStreaming = null!;
    private TextBlock _streamingStatus = null!;

    private static bool SupportsStreaming(CopperScreenSettingsDraft draft) =>
        draft.Chipset.DisplayChip == DisplayChipModel.OcsDenise && draft.CpuBackend == M68kBackendKind.AccurateM68000;

    private bool StreamingPending => !_streamingLaunch.HasOverride && _activeStreaming != _recentSession.Streaming &&
        (_activeStreaming.Enabled || _recentSession.Streaming.Enabled) && _runtime is { IsCd32: false } &&
        SupportsStreaming(_committedSettings);

    private Control CreateStreamingPage()
    {
        var host = _streamingLaunch.Host;
        var layout = CreateSettingsPageLayout();
        var form = CreateSettingsGroupForm();
        layout.Children.Add(CreateSettingsGroup("Headless streaming (experimental)", form));
        var fields = CopperScreenStreaming.BufferChoices(host);
        var profile = StreamingChoice(form, "Host profile", host switch
        {
            StreamingHost.Sunshine => ["Off", "Sunshine"],
            StreamingHost.Wolf => ["Off", "Wolf"],
            _ => ["Unavailable"]
        }, "Set up Sunshine on Windows or Wolf on Linux and pair Moonlight separately. " +
           "This profile replaces local low latency on every Amiga start, including local play.");
        var buffer = StreamingChoice(form, "Audio buffer", fields.Select(n => $"{n} fields").ToArray(),
            "Fewer fields reduce audio delay. Increase the buffer if you hear gaps or crackling.");
        var video = StreamingChoice(form, "Video mode", [],
            "Queued shows frames in order. Latest frame replaces waiting pictures to reduce delay." +
            (host == StreamingHost.Sunshine
                ? " Latest frame needs 2 or 3 fields. Display sync follows the screen refresh on NTSC with 2 fields. PAL uses queued video."
                : ""));
        _streamingStatus = new TextBlock { Foreground = CopperScreenAppearance.Accent, TextWrapping = TextWrapping.Wrap };
        form.Children.Add(_streamingStatus);

        bool updating = false;
        StreamingVideo[] modes = [];
        void Refresh()
        {
            updating = true;
            var saved = _recentSession.Streaming;
            profile.IsEnabled = host != StreamingHost.Unsupported;
            profile.SelectedIndex = saved.Enabled ? 1 : 0;
            buffer.IsEnabled = saved.Enabled;
            buffer.SelectedIndex = Array.IndexOf(fields, saved.AudioFields);
            modes = CopperScreenStreaming.VideoChoices(host, saved.AudioFields);
            video.ItemsSource = modes.Select(mode => mode switch
            {
                StreamingVideo.Latest => "Latest frame",
                StreamingVideo.DisplaySync => "Display sync (NTSC)",
                _ => "Queued"
            }).ToArray();
            video.SelectedIndex = Array.IndexOf(modes, saved.Video);
            video.IsEnabled = saved.Enabled && modes.Length > 1;
            updating = false;
        }

        void Save(CopperScreenStreaming value)
        {
            var previous = _recentSession.Streaming;
            _recentSession.Streaming = value.Normalize(host);
            _recentSession.Save(null, _recentSession.Volume, _recentSession.Muted);
            if (_recentSession.LastError is { } error)
            {
                _recentSession.Streaming = previous;
                Refresh();
                SetSettingsError(error);
                return;
            }
            Refresh();
            UpdateSettingsStatus();
        }

        _refreshStreaming = Refresh;
        Refresh();
        profile.SelectionChanged += (_, _) =>
        {
            if (!updating && profile.SelectedIndex >= 0)
                Save(_recentSession.Streaming with { Enabled = profile.SelectedIndex == 1 });
        };
        buffer.SelectionChanged += (_, _) =>
        {
            if (!updating && buffer.SelectedIndex >= 0)
                Save(_recentSession.Streaming with { AudioFields = fields[buffer.SelectedIndex] });
        };
        video.SelectionChanged += (_, _) =>
        {
            if (!updating && video.SelectedIndex >= 0)
                Save(_recentSession.Streaming with { Video = modes[video.SelectedIndex] });
        };
        return CreateScrollableSettingsPage(layout);
    }

    private void UpdateStreamingStatus(CopperScreenSettingsDraft draft)
    {
        _streamingStatus.Text = _streamingLaunch.HasOverride ? "Launcher override" :
            _recentSession.Streaming.Enabled && !SupportsStreaming(draft) ? "Requires OCS and 68000" : null;
        _streamingStatus.IsVisible = _streamingStatus.Text != null;
        ToolTip.SetTip(_streamingStatus, _streamingLaunch.HasOverride
            ? "Launcher variables take priority for this session. Your choices are saved for launches without overrides."
            : "Streaming output settings apply to OCS machines with the accurate 68000 CPU.");
    }

    private static ComboBox StreamingChoice(StackPanel form, string label, string[] items, string hint)
    {
        var choice = new ComboBox { ItemsSource = items, MinWidth = 0 };
        TextBlock Hint() => new() { Text = hint, MaxWidth = 300, TextWrapping = TextWrapping.Wrap };
        ToolTip.SetTip(choice, Hint());
        AutomationProperties.SetHelpText(choice, hint);
        var help = new Button
        {
            Content = "?", Width = 28, Height = 28, CornerRadius = new CornerRadius(14),
            Padding = new Thickness(0), HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Flyout = new Flyout { Content = Hint() }
        };
        AutomationProperties.SetName(help, label + " help");
        form.Children.Add(WithAction(CreateSettingsRow(label, choice), help));
        return choice;
    }
}
