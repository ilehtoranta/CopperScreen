using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using CopperMod.Amiga.Lightweight;

namespace CopperScreen;

internal sealed partial class MainWindow
{
    private bool _openingCopperzoidEditions;

    private async Task OpenCopperzoidEditionsAsync()
    {
        if (_runtime != null || _applyingSettings || _settingsVisible || _openingCopperzoidEditions) return;
        _openingCopperzoidEditions = true;
        try
        {
            var data = _recentSession.DataDirectory;
            var console = CopperScreenBundledCopperzoid.Disc != null;
            var models = new[] { CopperScreenMachineModel.Amiga500, CopperScreenMachineModel.Amiga500Ecs,
                CopperScreenMachineModel.Amiga1200 };
            var labels = new List<string> { "Amiga 500 (floppy)", "Amiga 500+ (floppy)", "Amiga 1200 (CopperBench)" };
            if (console) labels.Add("Amiga CD32");
            var selected = Array.IndexOf(models, CopperScreenMachinePresets.Identify(_settingsDraft));
            var model = new ComboBox { ItemsSource = labels, SelectedIndex = Math.Max(0, selected),
                HorizontalAlignment = HorizontalAlignment.Stretch };
            AutomationProperties.SetName(model, "Copperzoid machine");
            var dialog = CreateCd32Dialog("Copperzoid editions");
            var ignition = CreatePanelButton("Play Ignition", () => dialog.Close(true));
            var original = CreatePanelButton("Play existing disk", () => dialog.Close(false));
            var help = SettingsNote("");
            void Refresh()
            {
                var onCd = model.SelectedIndex == models.Length;
                original.Content = onCd ? "Play original disc" : "Play existing disk";
                original.IsEnabled = onCd ? CopperScreenBundledCopperzoid.ClassicDisc != null :
                    model.SelectedIndex >= 0 && CopperScreenCopperzoidEditions.HasPreviousDisk(models[model.SelectedIndex], data);
                ignition.IsEnabled = model.SelectedIndex >= 0;
                help.Text = onCd ? "Both discs use the same CD32 console saves." :
                    "Ignition and your existing disk keep separate high scores. Your existing disk is not replaced.";
            }
            model.SelectionChanged += (_, _) => Refresh();
            Refresh();
            MakePrimary(ignition);
            dialog.Content = new StackPanel { Margin = new Thickness(22), Spacing = 12,
                Children = { model, help, CommandGroup(ignition, original,
                    CreatePanelButton("Cancel", () => dialog.Close(null))) } };
            var edition = await dialog.ShowDialog<bool?>(this);
            if (edition == null || _runtime != null || _applyingSettings || _settingsVisible) return;
            if (model.SelectedIndex == models.Length)
            {
                var disc = edition.Value ? CopperScreenBundledCopperzoid.Disc : CopperScreenBundledCopperzoid.ClassicDisc;
                if (disc != null)
                    await OpenCd32LauncherAsync(recalled: new CopperScreenCd32Launch(
                        CopperScreenBundledCopperOs.PrepareRom(data), null, disc, LightweightCd32Region.Pal, 0));
                return;
            }
            var draft = CopperScreenCopperzoidEditions.Prepare(_settingsDraft, models[model.SelectedIndex],
                edition.Value, data);
            var previous = _settingsDraft;
            var committed = _committedSettings;
            try
            {
                SetWelcomeDraft(draft);
                await StartRuntimeFromSettingsAsync();
            }
            finally
            {
                if (_runtime == null)
                {
                    var error = _settingsStartupError;
                    SetWelcomeDraft(previous);
                    _committedSettings = committed;
                    if (error != null) SetSettingsError(error);
                }
            }
        }
        catch (Exception ex) when (LaunchError(ex)) { SetSettingsError(ex.Message); }
        finally { _openingCopperzoidEditions = false; }
    }
}
