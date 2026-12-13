using System.Globalization;
using Avalonia.Controls;
using CopperMod.Amiga.Lightweight;

namespace CopperScreen;

internal sealed partial class MainWindow
{
    private static readonly (StartupRamPattern Pattern, string Label)[] StartupRamPatterns =
    [
        (StartupRamPattern.Default, "Normal contents"),
        (StartupRamPattern.Zero, "Zero fill"),
        (StartupRamPattern.Ones, "FF fill"),
        (StartupRamPattern.Checkerboard, "Alternating AA / 55"),
        (StartupRamPattern.Seeded, "Seeded pattern")
    ];

    private CheckBox _startupDiagnosticsEnabledBox = null!;
    private ComboBox _startupRamPatternBox = null!;
    private TextBox _startupRamSeedBox = null!;
    private TextBox _startupCpuDelayBox = null!;

    private Control CreateStartupDiagnosticsGroup()
    {
        var form = CreateSettingsGroupForm();
        _startupDiagnosticsEnabledBox = new CheckBox { Content = "Enable startup diagnostics" };
        form.Children.Add(_startupDiagnosticsEnabledBox);
        _startupRamPatternBox = AddComboSetting(form, "Initial RAM pattern", StartupRamPatterns.Select(choice => choice.Label).ToArray(), markRestart: false);
        _startupRamSeedBox = AddTextSetting(form, "RAM seed");
        _startupCpuDelayBox = AddTextSetting(form, "CPU boot delay (cycles)");
        _startupDiagnosticsEnabledBox.IsCheckedChanged += (_, _) => StartupDiagnosticSelectionChanged();
        _startupRamPatternBox.SelectionChanged += (_, _) => StartupDiagnosticSelectionChanged();
        form.Children.Add(SettingsNote("Applies on start and reset. The boot delay uses motherboard cycles and must end within the first field."));
        return CreateSettingsGroup("Startup diagnostics", form);
    }

    private void RefreshStartupDiagnosticsControls(CopperScreenStartupDiagnostics settings)
    {
        _startupDiagnosticsEnabledBox.IsChecked = settings.Enabled;
        _startupRamPatternBox.SelectedIndex = Array.FindIndex(StartupRamPatterns, choice => choice.Pattern == settings.RamPattern);
        _startupRamSeedBox.Text = settings.RamSeed.ToString(CultureInfo.InvariantCulture);
        _startupCpuDelayBox.Text = settings.CpuDelayCycles.ToString(CultureInfo.InvariantCulture);
        UpdateStartupDiagnosticsEnabled();
    }

    private void StartupDiagnosticSelectionChanged()
    {
        if (_updatingSettingsUi) return;
        UpdateStartupDiagnosticsEnabled();
        MarkSettingsRestartRequired();
    }

    private void UpdateStartupDiagnosticsEnabled()
    {
        var enabled = _startupDiagnosticsEnabledBox.IsChecked == true;
        _startupRamPatternBox.IsEnabled = _startupCpuDelayBox.IsEnabled = enabled;
        var selected = _startupRamPatternBox.SelectedIndex;
        _startupRamSeedBox.IsEnabled = enabled && selected >= 0 && StartupRamPatterns[selected].Pattern == StartupRamPattern.Seeded;
    }

    private CopperScreenStartupDiagnostics ReadStartupDiagnostics(DmaChipModel chip)
    {
        var saved = _lastAutoSavedDraft?.StartupDiagnostics ?? _settingsDraft.StartupDiagnostics;
        var enabled = _startupDiagnosticsEnabledBox.IsChecked == true;

        var selected = _startupRamPatternBox.SelectedIndex;
        var pattern = selected < 0 ? saved.RamPattern : StartupRamPatterns[selected].Pattern;
        if (!uint.TryParse(_startupRamSeedBox.Text?.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var seed))
        {
            if (enabled && pattern == StartupRamPattern.Seeded)
                throw new InvalidOperationException("RAM seed must be a decimal number from 0 to 4294967295.");
            seed = saved.RamSeed;
        }
        var max = CopperScreenStartupDiagnostics.MaxCpuDelayCycles(chip, enabled);
        if (!int.TryParse(_startupCpuDelayBox.Text?.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var delay) ||
            delay > max)
        {
            if (enabled)
                throw new InvalidOperationException($"CPU boot delay must be between 0 and {max} motherboard cycles.");
            delay = saved.CpuDelayCycles;
        }
        return new CopperScreenStartupDiagnostics(enabled, pattern, seed, delay);
    }
}
