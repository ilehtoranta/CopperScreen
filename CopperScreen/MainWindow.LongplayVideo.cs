using Avalonia.Automation;
using Avalonia.Controls;

namespace CopperScreen;

internal sealed partial class MainWindow
{
    // Shared by the general recorder and the Lemmings workflow. Snapshot on
    // the UI thread, before verification starts on the export worker.
    internal static Expander VideoExportSettings(LongplayVideoOptions saved, out Func<LongplayVideoExport> snapshot, bool defaults = false)
    {
        var options = saved.Normalize();
        var panel = CreateSettingsGroupForm();
        var mode = new ComboBox
        {
            ItemsSource = new[] { "AI runs only", "All longplays", "Clean export" },
            SelectedIndex = (int)options.Mode
        };
        panel.Children.Add(CreateSettingsRow("Video presentation", mode));
        var explanation = SettingsNote("");
        panel.Children.Add(explanation);

        var features = CreateSettingsGroupForm();
        panel.Children.Add(features);
        var framing = new ComboBox
        {
            ItemsSource = new[] { "Crop and centre", "Centre only", "Original frame" },
            SelectedIndex = (int)options.Framing
        };
        features.Children.Add(CreateSettingsRow("Picture framing", framing));
        var framingNote = SettingsNote("An extra replay checks the black borders so the picture stays in place throughout the video.");
        features.Children.Add(framingNote);
        var watermark = Toggle("CopperScreen watermark", options.Watermark);
        var position = new ComboBox
        {
            ItemsSource = new[] { "Below picture", "Bottom right", "Bottom left", "Top right", "Top left" },
            SelectedIndex = (int)options.Position
        };
        var opacity = Number(options.Opacity, 10, 100, 5);
        var markOptions = CreateSettingsGroupForm();
        markOptions.Children.Add(CreateSettingsRow("Watermark position", position));
        markOptions.Children.Add(CreateSettingsRow("Opacity (%)", opacity));
        features.Children.Add(markOptions);
        var intro = Toggle("Opening title card", options.TitleCard);
        var title = new TextBox { MaxLength = 80, PlaceholderText = "Optional public title" };
        var introTime = Number(options.TitleSeconds, 1, 10, 1);
        var titleOptions = CreateSettingsGroupForm();
        if (!defaults) titleOptions.Children.Add(CreateSettingsRow("Game title", title));
        titleOptions.Children.Add(CreateSettingsRow("Opening seconds", introTime));
        if (!defaults) titleOptions.Children.Add(SettingsNote("This title appears in the video only. Leave it blank for the default title."));
        features.Children.Add(titleOptions);
        var stats = Toggle("Ending statistics", options.Statistics);
        var endTime = Number(options.StatisticsSeconds, 1, 10, 1);
        var endRow = CreateSettingsRow("Ending seconds", endTime);
        features.Children.Add(endRow);
        var credit = Toggle("Show CopperPlay credit and AI request count", options.AiCredit);
        features.Children.Add(SettingsNote("Video settings are remembered after export. The game title stays in this dialog."));

        mode.SelectionChanged += (_, _) => Refresh();
        framing.SelectionChanged += (_, _) => Refresh();
        watermark.IsCheckedChanged += (_, _) => Refresh();
        intro.IsCheckedChanged += (_, _) => Refresh();
        stats.IsCheckedChanged += (_, _) => Refresh();
        Refresh();
        snapshot = () => new(new LongplayVideoOptions((LongplayVideoMode)mode.SelectedIndex,
            watermark.IsChecked == true, credit.IsChecked == true, intro.IsChecked == true, stats.IsChecked == true,
            (WatermarkPosition)position.SelectedIndex, (int)(opacity.Value ?? options.Opacity),
            (int)(introTime.Value ?? options.TitleSeconds), (int)(endTime.Value ?? options.StatisticsSeconds),
            (PictureFraming)framing.SelectedIndex).Normalize(),
            title.Text?.Trim() ?? "");
        return SettingsHelp("Video export", panel);

        void Refresh()
        {
            features.IsVisible = mode.SelectedIndex != (int)LongplayVideoMode.Clean;
            explanation.Text = (LongplayVideoMode)mode.SelectedIndex switch
            {
                LongplayVideoMode.AiOnly => "Only runs with AI requests use these settings. Manual recordings stay clean.",
                LongplayVideoMode.All => "Manual recordings also use these settings. Only AI runs receive AI credit.",
                _ => "Keep the original picture and sound without a watermark or extra cards."
            };
            framingNote.IsVisible = framing.SelectedIndex != (int)PictureFraming.Original;
            markOptions.IsVisible = watermark.IsChecked == true;
            titleOptions.IsVisible = intro.IsChecked == true;
            endRow.IsVisible = stats.IsChecked == true;
            credit.IsEnabled = markOptions.IsVisible || titleOptions.IsVisible || endRow.IsVisible;
        }

        CheckBox Toggle(string label, bool value)
        {
            var control = new CheckBox { Content = label, IsChecked = value };
            AutomationProperties.SetName(control, label);
            features.Children.Add(control);
            return control;
        }

        static NumericUpDown Number(int value, int min, int max, int step) => new()
        {
            Minimum = min, Maximum = max, Increment = step, Value = value, FormatString = "0"
        };
    }

    private string RememberVideoSettings(LongplayVideoExport? export) =>
        export == null || _recentSession.RememberLongplayVideo(export.Options)
            ? "" : " Video exported, but preferences could not be saved.";
}
