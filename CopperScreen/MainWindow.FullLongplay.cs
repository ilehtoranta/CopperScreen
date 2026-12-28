using Avalonia.Controls;

namespace CopperScreen;

internal sealed partial class MainWindow
{
    internal sealed class FullLongplaySettings
    {
        internal readonly CheckBox Include = new() { Content = "Include loading, title, menus and extended ending" };
        private readonly NumericUpDown skip = Number(30000);
        private readonly NumericUpDown titleAt = Number(30000);
        private readonly NumericUpDown title = Number(600, true);
        private readonly NumericUpDown ending = Number(600, true);
        private readonly CheckBox scores = new() { Content = "Press Fire to show Lotus high scores after the ending" };
        private readonly StackPanel options = CreateSettingsGroupForm();
        private double rate;
        private CopperScreenGameLongplay? current;

        internal FullLongplaySettings()
        {
            options.Children.Add(CreateSettingsRow("Extra title time (seconds)", title));
            options.Children.Add(CreateSettingsRow("Extra ending time (seconds)", ending));
            options.Children.Add(scores);
            options.Children.Add(SettingsNote("The game runs with its original sound. The title may show demos before cutting back to your recorded choices. Set either time to zero to keep the recorded timing."));
            var trim = CreateSettingsGroupForm();
            trim.Children.Add(CreateSettingsRow("Skip opening fields", skip));
            trim.Children.Add(CreateSettingsRow("Wait after field", titleAt));
            trim.Children.Add(SettingsNote("Count from the start of the recording, about 50 fields per second. Adjust the opening cut to skip an intro. The title wait uses the original field number."));
            options.Children.Add(SettingsHelp("Opening cut and title position", trim));
            options.IsVisible = false;
            Include.IsCheckedChanged += (_, _) => options.IsVisible = Include.IsChecked == true;
        }

        internal Control Options => options;

        internal void Load(CopperScreenGameLongplay game)
        {
            if (current == game) return;
            current = game;
            var timing = game.SuggestedSequence;
            scores.IsVisible = timing.LotusScores;
            scores.IsChecked = timing.LotusScores;
            rate = game.ExportFieldRate;
            skip.Maximum = titleAt.Maximum = game.Fields;
            skip.Value = timing.Skip;
            titleAt.Value = timing.TitleAt;
            title.Value = (decimal)Math.Round(timing.TitleFields / rate, 2);
            ending.Value = (decimal)Math.Round(timing.EndingFields / rate, 2);
        }

        internal LongplaySequence? Read() => Include.IsChecked != true ? null :
            new((int)(skip.Value ?? 0), (int)(titleAt.Value ?? 0), Fields(title), Fields(ending), scores.IsChecked == true);

        private int Fields(NumericUpDown value) => (int)Math.Round((double)(value.Value ?? 0) * rate);

        private static NumericUpDown Number(int max, bool seconds = false) => new()
        {
            Minimum = 0, Maximum = max, Increment = 1, FormatString = seconds ? "0.00" : "0"
        };
    }
}
