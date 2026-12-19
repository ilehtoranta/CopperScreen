using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;

namespace CopperScreen;

internal sealed partial class MainWindow
{
    private Control CreateGameGuideSearchHelp(Window owner)
    {
        var group = CreateSettingsGroupForm();
        group.Children.Add(SettingsNote("Search selected Amiga guide sites for one hint with a source. No game picture is sent."));
        var title = new TextBox { PlaceholderText = "For example: Lemmings", MaxLength = CopperScreenAiGuideQuery.MaxTitleLength };
        var question = new TextBox
        {
            PlaceholderText = "For example: How does the basher work?", MaxLength = CopperScreenAiGuideQuery.MaxQuestionLength
        };
        AutomationProperties.SetName(title, "Game name for guide search");
        AutomationProperties.SetName(question, "Guide search question");
        var status = SettingsNote("");
        AutomationProperties.SetName(status, "Guide search status");
        var open = new Button { Content = "Search game guides" };
        open.Click += async (_, _) =>
        {
            if (!open.IsEnabled) return;
            if (CopperScreenAiGuideQuery.Create(title.Text, question.Text) is not { } query)
            {
                status.Text = "Enter a game name and a short question. Do not include an API key.";
                return;
            }
            status.Text = "";
            open.IsEnabled = false;
            try
            {
                await OpenGameGuideSearchAsync(owner, query, (request, token) =>
                {
                    if (ReadAiKey(out var message) is not { } key) throw new CopperScreenAiException(message);
                    return new CopperScreenAiStartup(AiHttp.Value).SearchGameGuidesAsync(key, request, token);
                });
            }
            finally { open.IsEnabled = true; }
        };
        group.Children.Add(title);
        group.Children.Add(question);
        group.Children.Add(open);
        group.Children.Add(status);
        return CreateSettingsGroup("Game guides", group);
    }

    internal static Task OpenGameGuideSearchAsync(Window owner, CopperScreenAiGuideQuery query,
        Func<CopperScreenAiGuideQuery, CancellationToken, Task<CopperScreenAiGuideAnswer?>> search)
    {
        var output = new TextBlock { TextWrapping = TextWrapping.Wrap, IsVisible = false };
        AutomationProperties.SetName(output, "Sourced game guide hint");
        return OpenAiPreviewAsync(owner, "Review game guide search",
            "Search with AI sends only the game name and question below to OpenAI. Web search may add charges to your API account. Do not include private information.",
            query.Preview(), "Guide search result", async token =>
            {
                var answer = await search(query, token);
                if (answer == null)
                    return "No sourced hint to show. Try naming the Amiga version, level, or specific gameplay problem.";
                if (token.IsCancellationRequested) return "";
                output.Inlines!.Add(new Run(answer.Hint + " "));
                for (var i = 0; i < answer.Sources.Count; i++)
                {
                    var uri = answer.Sources[i];
                    var link = new HyperlinkButton { Content = $"[{i + 1}] {uri.Host}", NavigateUri = uri, Padding = new Thickness(4, 0) };
                    ToolTip.SetTip(link, uri.AbsoluteUri);
                    AutomationProperties.SetName(link, $"Game guide source {i + 1}: {uri.Host}");
                    output.Inlines.Add(new InlineUIContainer { Child = link });
                }
                output.IsVisible = true;
                return "";
            }, confirmationNotice: "Send the game name and question to OpenAI for a web search using your API key.",
            confirmationLabel: "Search with AI", previewName: "Game guide search to send to OpenAI", resultContent: output);
    }
}
