using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using CopperMod.Amiga.Lightweight;

namespace CopperScreen;

internal sealed partial class MainWindow
{
    private CopperScreenAiReport CaptureReportForSymptom(CopperScreenBootSymptom symptom)
    {
        var active = _runtime;
        var state = active?.CurrentState;
        var cd32 = active?.IsCd32 == true;
        var report = CopperScreenAiReport.Capture(active == null ? _settingsDraft : _committedSettings,
            state, cd32, _settingsStartupError != null, symptom);
        if (!cd32) return report;
        return report with
        {
            Video = _lastCd32Launch?.Region == LightweightCd32Region.Ntsc ? VideoStandard.Ntsc : VideoStandard.Pal,
            CdMediaPresent = !string.IsNullOrWhiteSpace(state?.Cd32DiscPath)
        };
    }

    private Task ShowBugReportAsync()
    {
        ReleaseInteractiveInput();
        var report = CaptureReportForSymptom(CopperScreenBootSymptom.Other);
        var dialog = new Window
        {
            Title = "Report a bug", Width = 660, Height = 620, MinWidth = 390, MinHeight = 350,
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        var body = new StackPanel { Spacing = 10, Margin = new Thickness(18) };
        body.Children.Add(SettingsNote("Prepare a Markdown draft locally, then paste it wherever you want to report the bug. Nothing is sent from CopperScreen."));
        var symptom = new ComboBox
        {
            ItemsSource = DiagnosticSymptoms.Select(s => s.Label).ToArray(),
            SelectedIndex = Array.FindIndex(DiagnosticSymptoms, s => s.Symptom == report.Symptom)
        };
        AutomationProperties.SetName(symptom, "Observed symptom");
        body.Children.Add(CreateSettingsRow("Observed symptom", symptom));
        var preview = new TextBox
        {
            Text = report.ToBugReportMarkdown(), IsReadOnly = true, AcceptsReturn = true, MaxHeight = 365,
            TextWrapping = TextWrapping.Wrap, FontFamily = FontFamily.Parse("monospace")
        };
        AutomationProperties.SetName(preview, "Bug report draft");
        body.Children.Add(preview);
        symptom.SelectionChanged += (_, _) =>
        {
            if ((uint)symptom.SelectedIndex < (uint)DiagnosticSymptoms.Length)
                preview.Text = (report with { Symptom = DiagnosticSymptoms[symptom.SelectedIndex].Symptom }).ToBugReportMarkdown();
        };

        var buttons = new WrapPanel();
        var copy = new Button { Content = "Copy bug report" };
        var close = new Button { Content = "Close" };
        buttons.Children.Add(copy);
        buttons.Children.Add(close);
        body.Children.Add(buttons);
        var status = SettingsNote("");
        AutomationProperties.SetName(status, "Bug report copy status");
        body.Children.Add(status);
        close.Click += (_, _) => dialog.Close();
        copy.Click += async (_, _) =>
        {
            const string unavailable = "Could not copy the report. You can still select and copy its text.";
            if (dialog.Clipboard is not { } clipboard || preview.Text is not { } text)
            {
                status.Text = unavailable;
                return;
            }

            try
            {
                await clipboard.SetTextAsync(text);
                status.Text = "Bug report copied.";
            }
            catch (Exception ex) when (ex is IOException or InvalidOperationException or System.Runtime.InteropServices.ExternalException)
            {
                status.Text = unavailable;
            }
        };
        dialog.Content = new ScrollViewer { Content = body };
        return dialog.ShowDialog(this);
    }
}
