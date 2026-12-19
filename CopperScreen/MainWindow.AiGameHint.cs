using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace CopperScreen;

internal sealed partial class MainWindow
{
    private Control CreateGameHintHelp(Window owner)
    {
        var group = CreateSettingsGroupForm();
        group.Children.Add(SettingsNote(_runtime == null
            ? "Start a game to ask for a hint."
            : "Get one spoiler-free hint from the current game picture. Add the game name or a question if it helps."));
        var question = new TextBox
        {
            PlaceholderText = "Optional: What should I try here?",
            MaxLength = CopperScreenAiGameHint.MaxQuestionLength
        };
        AutomationProperties.SetName(question, "Optional game question");
        var review = new Button { Content = "Preview game picture", IsEnabled = _runtime != null };
        question.IsEnabled = review.IsEnabled;
        var status = SettingsNote("");
        AutomationProperties.SetName(status, "Game hint status");
        review.Click += async (_, _) =>
        {
            if (!review.IsEnabled || _runtime is not { } runtime) return;
            if (CopperScreenAiGameHint.ValidateQuestion(question.Text) is not { } valid)
            {
                status.Text = "Use a short question without an API key.";
                return;
            }

            status.Text = "";
            review.IsEnabled = false;
            try
            {
                var hint = await runtime.CaptureGameHintAsync(valid);
                if (!owner.IsVisible) return;
                if (hint == null || _runtime != runtime)
                {
                    status.Text = "No game picture available. Start or resume a game and try again.";
                    return;
                }
                var models = _recentSession.AiModels;
                await OpenGameHintAsync(owner, hint, (payload, token) =>
                {
                    if (ReadAiKey(out var message) is not { } key) throw new CopperScreenAiException(message);
                    return new CopperScreenAiStartup(AiHttp.Value, models).AskGameHintAsync(key, payload, token);
                }, models.GameHint);
            }
            catch (Exception ex) when (LaunchError(ex))
            {
                status.Text = "Could not open the game picture preview.";
            }
            finally { review.IsEnabled = _runtime != null; }
        };
        group.Children.Add(question);
        group.Children.Add(review);
        group.Children.Add(status);
        return CreateSettingsGroup("Ask for a hint", group);
    }

    internal static async Task OpenGameHintAsync(Window owner, CopperScreenAiGameHint hint,
        Func<CopperScreenAiGameHint, CancellationToken, Task<CopperScreenAiGameHintAnswer>> ask,
        CopperScreenAiModel? model = null)
    {
        using var stream = hint.OpenImage();
        using var bitmap = new Bitmap(stream);
        var picture = new Image { Source = bitmap, MaxHeight = 250, Stretch = Stretch.Uniform };
        AutomationProperties.SetName(picture, "Game picture to send to OpenAI");
        await OpenAiPreviewAsync(owner, "Review game hint",
            "Review this exact game picture and optional question. Analyze with AI sends them to OpenAI using your API key and may incur charges. Do not send a picture or question that contains private information.",
            hint.Question.Length == 0 ? "[No question provided]" : hint.Question,
            "Game hint result", async token =>
            {
                var answer = await ask(hint, token);
                return answer.Declined
                    ? "This request couldn't be answered here. Try asking about your next move, a game control, or something visible on the screen."
                    : $"Visible clue: {answer.Observation}\n\nHint: {answer.Hint}";
            }, picture, "Send this game picture and optional question to OpenAI using your API key.", model: model);
    }
}
