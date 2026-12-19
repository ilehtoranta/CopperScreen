using System.Net;
using System.Text;
using System.Text.Json;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using CopperScreen;

namespace CopperScreen.Tests;

public sealed class AiLongplayTests
{
    private const string Key = "sk-test-longplay-only";

    [Fact]
    public async Task AstraOnlyReceivesBoundedGuestImageAndStructuredContext()
    {
        using var handler = new Planner((request, root) =>
        {
            Assert.Equal(CopperScreenAiStartup.Endpoint, request.RequestUri);
            Assert.Equal(Key, request.Headers.Authorization?.Parameter);
            Assert.Equal(CopperScreenAiStartup.LongplayModel, root.GetProperty("model").GetString());
            Assert.False(root.GetProperty("store").GetBoolean());
            Assert.False(root.TryGetProperty("tools", out _));
            Assert.DoesNotContain(Key, root.GetRawText());
            var content = root.GetProperty("input")[0].GetProperty("content");
            Assert.Equal(2, content.GetArrayLength());
            Assert.Equal("data:image/png;base64,AQID", content[1].GetProperty("image_url").GetString());
            Assert.Contains("Fun 2", content[0].GetProperty("text").GetString());
            Assert.True(root.GetProperty("text").GetProperty("format").GetProperty("strict").GetBoolean());
            return Result("""{"actions":[{"kind":"skill","skill":"floater","x":54,"y":38,"delay":0,"fields":220}]}""");
        });
        using var http = new HttpClient(handler);
        var budget = new LongplayBudget();
        var actions = await new CopperScreenAiStartup(http).PlanLongplayAsync(Key,
            new(2, 17000, 0, 160, 100, "New level.", [1,2,3]), budget, default);
        Assert.Equal(new LongplayAction("skill", "floater", 54, 38, 0, 220), Assert.Single(actions));
        Assert.Equal(1, budget.Requests);
        Assert.Equal(.012m, budget.EstimatedUsd);
    }

    [Theory]
    [InlineData("""{"actions":[]}""")]
    [InlineData("""{"actions":[{"kind":"shell","skill":"","x":0,"y":0,"delay":0,"fields":0}]}""")]
    [InlineData("""{"actions":[{"kind":"wait","skill":"","x":0,"y":0,"delay":0,"fields":100000}]}""")]
    [InlineData("""{"actions":[{"kind":"skill","skill":"floater","x":321,"y":38,"delay":0,"fields":1}]}""")]
    [InlineData("""{"actions":[{"kind":"click","skill":"","x":5,"y":2,"delay":0,"fields":3,"path":"a"}]}""")]
    public void InvalidActionsAreRejectedAsAWhole(string text)
    {
        using var document = JsonDocument.Parse(Body(text));
        Assert.Throws<CopperScreenAiException>(() => CopperScreenAiStartup.ReadLongplayActions(document.RootElement));
    }

    [Fact]
    public async Task ForbiddenAccessStopsAfterOneCallAndKeepsReservation()
    {
        using var handler = new Planner((_, _) => new(HttpStatusCode.Forbidden));
        using var http = new HttpClient(handler);
        var budget = new LongplayBudget();
        var error = await Assert.ThrowsAsync<CopperScreenAiException>(() => new CopperScreenAiStartup(http).PlanLongplayAsync(
            Key, new(1, 13850, 0, 160, 100, "", [1]), budget, default));
        Assert.Contains("Astra", error.Message);
        Assert.Equal(1, handler.Count);
        Assert.Equal(.20m, budget.EstimatedUsd);
    }

    [Fact]
    public void ARunCannotStartMoreRequestsOnceBudgetIsReserved()
    {
        var b = new LongplayBudget();
        for (int i = 0; i < 15; i++) b.Begin();
        Assert.Throws<CopperScreenAiException>(b.Begin);
        Assert.Equal(3m, b.EstimatedUsd);
    }

    [Fact]
    public void UnknownFirmwareIsRejectedBeforeOpeningEitherAdf()
    {
        Assert.Throws<InvalidDataException>(() => LongplayMedia.ReadDisks(new byte[1048576], "missing1.adf", "missing2.adf"));
    }

    private static HttpResponseMessage Result(string text) => new(HttpStatusCode.OK)
    { Content = new StringContent(Body(text), Encoding.UTF8, "application/json") };

    private static string Body(string text) => JsonSerializer.Serialize(new
    {
        status = "completed",
        usage = new { input_tokens = 500, output_tokens = 200 },
        output = new[] { new { type = "message", content = new[] { new { type = "output_text", text } } } }
    });

    private sealed class Planner(Func<HttpRequestMessage, JsonElement, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public int Count { get; private set; }
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Count++;
            using var json = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(token));
            return respond(request, json.RootElement);
        }
    }
}

[Collection("Desktop UI")]
public sealed class AiLongplayUiTests(LaunchUiFixture ui)
{
    [Fact]
    public Task HelpOpensLongplaySetupWithoutStartingOrUsingAnApiKey() => ui.Session.Dispatch(() =>
    {
        var path = Path.Combine(Path.GetTempPath(), "copperscreen-longplay-ui-" + Guid.NewGuid().ToString("N"));
        var app = new MainWindow([], new CopperScreenRecentSession(path));
        app.Show();
        try
        {
            var helpButton = app.GetLogicalDescendants().OfType<Button>().Single(c => AutomationProperties.GetName(c) == "Help");
            helpButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var help = app.OwnedWindows.Single(w => w.Title == "CopperScreen Help");
            var launch = help.GetLogicalDescendants().OfType<Button>().Single(c =>
                Equals(c.Content, "AI longplay: Lemmings") || c.Content is TextBlock t && t.Text == "AI longplay: Lemmings");
            launch.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var dialog = help.OwnedWindows.Single(w => w.Title == "AI longplay: Lemmings");
            var run = dialog.GetLogicalDescendants().OfType<Button>().Single(c => Equals(c.Content, "Start AI longplay"));
            Assert.False(run.IsEnabled);
            var agree = Assert.Single(dialog.GetLogicalDescendants().OfType<CheckBox>());
            Assert.NotEqual(true, agree.IsChecked);
            agree.IsChecked = true;
            Assert.False(run.IsEnabled); // Still needs the selected local inputs and output.
            Assert.Contains(dialog.GetLogicalDescendants().OfType<Button>(), c => AutomationProperties.GetName(c) == "Lemmings disk 1");
            Assert.Contains(dialog.GetLogicalDescendants().OfType<Button>(), c => AutomationProperties.GetName(c) == "Lemmings disk 2");
            dialog.Close();
            help.Close();
        }
        finally
        {
            app.Close();
            if (Directory.Exists(path)) Directory.Delete(path, true);
        }
    }, CancellationToken.None);
}
