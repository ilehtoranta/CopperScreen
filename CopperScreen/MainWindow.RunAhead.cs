using Avalonia.Controls;
using Avalonia.Media;

namespace CopperScreen;

internal sealed partial class MainWindow
{
    private TextBlock _runAheadStatus = null!;

    private Control CreateRunAheadPage()
    {
        var layout = CreateSettingsPageLayout();
        var form = CreateSettingsGroupForm();
        layout.Children.Add(CreateSettingsGroup("Run-ahead (experimental)", form));
        var lead = new ComboBox
        {
            ItemsSource = new[] { "Off", "1 field", "2 fields" },
            SelectedIndex = _recentSession.RunAheadFields, MinWidth = 0
        };
        form.Children.Add(CreateSettingsRow("Video lead", WithPopupHint(lead, "Video lead",
            "Preview video with the current input to reduce lag. Audio and recordings stay live. " +
            "Try 1 field first. Turn off if playback stutters.\n\n" +
            "Requires progressive OCS video, a 68000 and write-protected floppies. Disable RTC, hard drives and shared folders.")));
        _runAheadStatus = new TextBlock { Foreground = CopperScreenAppearance.Accent, TextWrapping = TextWrapping.Wrap, IsVisible = false };
        form.Children.Add(_runAheadStatus);
        lead.SelectionChanged += (_, _) =>
        {
            var previous = _recentSession.RunAheadFields;
            if (lead.SelectedIndex < 0 || lead.SelectedIndex == previous) return;
            var previousError = _recentSession.LastError;
            _recentSession.RunAheadFields = lead.SelectedIndex;
            _recentSession.Save(null, _recentSession.Volume, _recentSession.Muted);
            if (_recentSession.LastError is { } error)
            {
                _recentSession.RunAheadFields = previous;
                lead.SelectedIndex = previous;
                SetSettingsError(error);
                return;
            }
            if (previousError != null && previousError == _settingsStartupError) ClearSettingsStartupError();
            _runtime?.SetRunAhead(lead.SelectedIndex);
            UpdateSettingsStatus();
        };
        return CreateScrollableSettingsPage(layout);
    }

    private void UpdateRunAheadStatus(CopperScreenSettingsDraft draft)
    {
        var status = _recentSession.RunAheadFields == 0 ? null :
            _runtime is { IsCd32: true } ? "Unavailable on CD32" :
            _runtime != null ? _runtime.RunAheadStatus :
            draft.Chipset.DisplayChip != DisplayChipModel.OcsDenise || draft.CpuBackend != M68kBackendKind.AccurateM68000
                ? "Requires OCS and 68000" :
            draft.RtcEnabled ? "RTC enabled" :
            draft.HardDrives.Count != 0 || draft.HostDirectories.Count != 0 ? "Floppy only" :
            Enumerable.Range(0, draft.FloppyDriveCount).Any(i => draft.DriveDiskPaths[i] != null && draft.DriveWriteProtected[i] == false)
                ? "Writable floppy" : null;
        _runAheadStatus.Text = status;
        _runAheadStatus.IsVisible = status != null;
    }
}
