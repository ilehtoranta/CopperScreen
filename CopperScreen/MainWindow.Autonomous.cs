using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;

namespace CopperScreen;

internal sealed partial class MainWindow
{
    // All choices are local until an explicit, consented Play command.
    private sealed class AutonomousPanel
    {
        internal readonly StackPanel Content = CreateSettingsGroupForm();
        internal readonly NumericUpDown Grant = new()
        {
            Minimum = .01m, Increment = .01m, FormatString = "F2", MinWidth = 94, ClipValueToMinMax = true
        };
        internal readonly Button Prepare = new() { Content = "Prepare opening" };
        internal readonly Button Watch = new() { Content = "Watch verified replay" };
        private readonly TextBlock heading = new() { FontSize = 17, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
        private readonly ProgressBar bar = new() { Minimum = 0, Height = 6 };
        private readonly TextBlock hint = SettingsNote("");
        private readonly Control spending;
        private readonly decimal cap;

        internal AutonomousPanel(decimal cap)
        {
            this.cap = cap;
            Grant.Maximum = cap;
            Grant.Value = Math.Min(.10m, cap);
            AutomationProperties.SetName(heading, "Autonomous game");
            AutomationProperties.SetName(bar, "Verified stages");
            AutomationProperties.SetName(hint, "Autonomous instructions");
            ToolTip.SetTip(Watch, "Replay the verified joystick inputs on a private copy. No AI requests.");
            ToolTip.SetTip(Prepare, "Use ordinary menu inputs on a copy. No AI requests.");
            spending = CreateSettingsRow("Run limit (USD)", WithPopupHint(Grant, "Autonomous spending limit",
                "Estimated spending limit, including failed attempts. Resume keeps this limit. Renewal authorizes an additional amount."));
            Content.Children.Add(heading);
            Content.Children.Add(bar);
            Content.Children.Add(hint);
            Content.Children.Add(Prepare);
            Content.Children.Add(spending);
            Content.Children.Add(Watch);
        }

        internal decimal Amount => Grant.Value ?? 0;
        internal bool ValidGrant => Amount >= Grant.Minimum && Amount <= Grant.Maximum && decimal.Round(Amount, 2) == Amount;

        internal void SetLimit(CopperScreenGameLongplay current)
        {
            Grant.Maximum = Math.Min(cap, current.Budget.Limits.BudgetUsd);
            Grant.Value = Math.Min(current.Feedback == null ? .10m : current.Budget.Ceiling, Grant.Maximum);
        }

        internal static string Title(string edition, int completed)
        {
            string unit = edition == FeedbackDriver.Forest ? "courses" : "rounds";
            return $"{FeedbackView.Name(edition)}   ·   {completed} of {FeedbackDriver.Stages(edition)} {unit} verified";
        }

        private void ShowProgress(string edition, int completed)
        {
            bar.Maximum = FeedbackDriver.Stages(edition);
            bar.Value = completed;
            heading.Text = Title(edition, completed);
        }

        internal bool Update(CopperScreenGameLongplay current, bool configured, bool idle)
        {
            string? edition = current.FeedbackEdition;
            bool available = current.Feedback != null || current.FreshForFeedback;
            bool ready = available && edition != null && current.AtFeedbackStart;
            bool complete = edition != null && current.CompletedStages == FeedbackDriver.Stages(edition);
            bool start = current.Feedback == null;
            bool renew = current.Budget.Paused && !current.Budget.StorageFailed;
            bar.IsVisible = edition != null;
            if (edition != null) ShowProgress(edition, current.CompletedStages);
            else heading.Text = "Autonomous play";
            Watch.IsVisible = current.HasFeedbackInputs;
            Watch.IsEnabled = idle && Watch.IsVisible;
            Prepare.IsVisible = !ready && current.CanPrepareFeedback;
            Prepare.IsEnabled = idle && Prepare.IsVisible;
            spending.IsVisible = configured && !complete && ((start && ready) || renew);
            Grant.IsEnabled = spending.IsVisible && idle;
            hint.Text = edition == null
                ? "Choose the supported Rainbow Islands or Lotus 2 floppy in DF0. Use the PAL A500 Kickstart 1.3 profile and a single ADF or a ZIP containing one floppy."
                : !available ? "Use a fresh private game without other AI moves, practice data or disk swaps."
                : complete ? "All stages verified. Watch or export the replay offline."
                : !configured ? (current.HasFeedbackInputs ? "Replay is available offline. " : "") +
                    "Configure a key in Settings → CopperPlay to continue playing."
                : Prepare.IsVisible ? "Prepare the first playable screen locally, then allow planning to start GPT-6 Luna."
                : !ready ? edition == FeedbackDriver.Forest
                    ? "Use Manual to reach the Forest grid. Choose one player, manual gears and Fire to accelerate."
                    : "Use Manual to reach round 1. Stop as soon as the player is active."
                : $"{FeedbackView.Stage(edition, current.CompletedStages + 1)}. Pause keeps verified stages and charges. The current stage restarts.";
            return ready;
        }
    }

    private enum AutonomousActivity { Play, Prepare, Restore, Watch, Export }

    // The active view replaces the scrollable form. The footer (including
    // Pause) stays in reach even on small displays.
    private sealed class AutonomousDisplay : Grid, IDisposable
    {
        private readonly FramebufferPresenter screen = CreateScreen();
        internal static FramebufferPresenter CreateScreen() => new(FeedbackView.Width, FeedbackView.Height)
        {
            HorizontalPixelAspect = FeedbackView.HorizontalPixelAspect
        };
        private readonly TextBlock heading = new()
        {
            FontSize = 17, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap
        };
        private readonly ProgressBar bar = new() { Minimum = 0, Height = 6 };
        private readonly string edition;
        private readonly bool live;
        private int[] pixels = new int[FeedbackView.Width * FeedbackView.Height];
        private long lastStatus;

        internal AutonomousDisplay(string edition, AutonomousActivity activity)
        {
            this.edition = edition;
            live = activity == AutonomousActivity.Play;
            Margin = new Thickness(18, 12);
            RowDefinitions = new RowDefinitions("Auto,Auto,*");
            RowSpacing = 9;
            bar.Maximum = live ? FeedbackDriver.Stages(edition) : 100;
            string description = activity switch
            {
                AutonomousActivity.Play => "GPT-6 Luna",
                AutonomousActivity.Prepare => "Preparing opening",
                AutonomousActivity.Restore => "Restoring checkpoint",
                AutonomousActivity.Watch => "Verified replay",
                AutonomousActivity.Export => "Exporting replay",
                _ => throw new ArgumentOutOfRangeException(nameof(activity))
            };
            heading.Text = $"{FeedbackView.Name(edition)}   ·   {description}";
            AutomationProperties.SetName(screen, "Autonomous game picture");
            AutomationProperties.SetName(bar, "Autonomous progress");
            SetRow(bar, 1);
            SetRow(screen, 2);
            Children.Add(heading);
            Children.Add(bar);
            Children.Add(screen);
        }

        internal void DisplayLatest(FeedbackView view, TextBlock status)
        {
            if (view.TakeLatest(ref pixels, out bool picture) is not { } update) return;
            if (picture) screen.Update(pixels);
            if (lastStatus != 0 && System.Diagnostics.Stopwatch.GetElapsedTime(lastStatus).TotalMilliseconds < 150 &&
                (!live || update.Verified == bar.Value) && picture) return;
            lastStatus = System.Diagnostics.Stopwatch.GetTimestamp();
            bar.Value = live ? update.Verified : update.Percent;
            if (live) heading.Text = AutonomousPanel.Title(edition, update.Verified);
            string simulation = update.Simulated == 0 ? "" : $" · {update.Simulated:N0} simulated";
            string cost = !live ? " · No AI requests" :
                $" · {update.Requests} requests · USD {update.Estimated:F6} / {update.Ceiling:F2}";
            status.Text = $"{update.Detail}\n{update.Fields:N0} fields{simulation}{cost}";
        }

        public void Dispose() => screen.Dispose();
    }

    private static bool IsLongplayOptical(string path, bool cd32)
    {
        // CD32 still accepts its original ZIP workflow. A single-floppy
        // archive on an Amiga uses the same loader as a loose ADF.
        return Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".iso" or ".cue" => true,
            ".zip" => cd32,
            _ => false
        };
    }
}
