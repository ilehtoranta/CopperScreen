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

    [Fact]
    public async Task CurrentLevelNoteIsUserContextAndCannotExtendTheActionSchema()
    {
        const string note = "Käytä blokkereita. Viisi pelastunutta riittää.";
        using var handler = new Planner((request, root) =>
        {
            var content = root.GetProperty("input")[0].GetProperty("content");
            Assert.Equal(3, content.GetArrayLength());
            Assert.Contains("Fun 3", content[0].GetProperty("text").GetString());
            Assert.EndsWith(note, content[1].GetProperty("text").GetString());
            Assert.Equal("input_image", content[2].GetProperty("type").GetString());
            Assert.DoesNotContain(note, root.GetProperty("instructions").GetString());
            Assert.Equal(CopperScreenAiStartup.Endpoint, request.RequestUri);
            Assert.False(root.TryGetProperty("tools", out _));
            return Result("""{"actions":[{"kind":"wait","skill":"","x":0,"y":0,"delay":0,"fields":10}]}""");
        });
        using var http = new HttpClient(handler);
        var ai = new CopperScreenAiStartup(http);
        var budget = new LongplayBudget();
        var input = new LongplayObservation(3, 20311, 0, 160, 100, "", [1], note);
        await ai.PlanLongplayAsync(Key, input, budget, default);
        await Assert.ThrowsAsync<InvalidDataException>(() =>
            ai.PlanLongplayAsync(Key, input with { LevelNote = new string('x', 241) }, budget, default));
        Assert.Equal(1, handler.Count);
        Assert.Equal(1, budget.Requests);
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

    [Theory]
    [InlineData(1, 3.00)]
    [InlineData(8, 0.20)]
    public async Task ConfiguredLimitsStopBeforeASecondRequest(int maxRequests, double usd)
    {
        using var handler = new Planner((_, _) =>
            Result("""{"actions":[{"kind":"wait","skill":"","x":0,"y":0,"delay":0,"fields":10}]}"""));
        using var http = new HttpClient(handler);
        var ai = new CopperScreenAiStartup(http);
        var budget = new LongplayBudget(new LongplayLimits(maxRequests, (decimal)usd));
        var input = new LongplayObservation(1, 13850, 0, 160, 100, "", [1]);
        await ai.PlanLongplayAsync(Key, input, budget, default);
        await Assert.ThrowsAsync<CopperScreenAiException>(() => ai.PlanLongplayAsync(Key, input, budget, default));
        Assert.Equal(1, handler.Count);
        Assert.Equal(.012m, budget.EstimatedUsd);
    }

    [Fact]
    public async Task AlreadyCancelledPlanningDoesNotReserveOrSend()
    {
        using var handler = new Planner((_, _) => throw new InvalidOperationException("Request was sent after cancel."));
        using var http = new HttpClient(handler);
        var budget = new LongplayBudget();
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new CopperScreenAiStartup(http).PlanLongplayAsync(
            Key, new(1, 13850, 0, 160, 100, "", [1]), budget, cancel.Token));
        Assert.Equal(0, handler.Count);
        Assert.Equal(0, budget.Requests);
    }

    [Fact]
    public void MissingValuesKeepExistingDefaultsAndTamperedValuesStayBounded()
    {
        Assert.Equal(new LongplayLimits(28, 3m), LongplayLimits.Normalize(null, null));
        Assert.Equal(new LongplayLimits(1, 3m), LongplayLimits.Normalize(-5, 400m));
        Assert.Equal(new LongplayLimits(28, .20m), LongplayLimits.Normalize(1000, -1m));
        Assert.Equal(new LongplayLimits(8, .25m), LongplayLimits.Normalize(8, .259m));
    }

    [Fact]
    public void SupportedFullFirmwareIsAcceptedBeforeCheckingTheDisks()
    {
        Assert.True(LongplayMedia.SupportsFirmware(LongplayMedia.LegacyRomDigest));
        Assert.True(LongplayMedia.SupportsFirmware(LongplayMedia.CurrentRomDigest));
        using var bundled = typeof(LongplayMedia).Assembly.GetManifestResourceStream(LongplayMedia.RomResource);
        if (bundled == null) return;
        var folder = Directory.CreateTempSubdirectory("longplay-rom-");
        try
        {
            var path = Path.Combine(folder.FullName, "full.rom");
            using (var file = File.Create(path)) bundled.CopyTo(file);
            var missing = Path.Combine(folder.FullName, "missing.adf");
            foreach (var source in new string?[] { null, path })
                Assert.Throws<FileNotFoundException>(() => LongplayMedia.Load(missing, missing, source));
            File.WriteAllBytes(path, new byte[1048576]);
            Assert.Throws<InvalidDataException>(() => LongplayMedia.Load(missing, missing, path));
        }
        finally { folder.Delete(true); }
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
    public Task SettingsSaveLimitsAndLongplayDisplaysTheSavedRequestCap() => ui.Session.Dispatch(() =>
    {
        var path = Path.Combine(Path.GetTempPath(), "copperscreen-usage-limit-ui-" + Guid.NewGuid().ToString("N"));
        var session = new CopperScreenRecentSession(path);
        var app = new MainWindow([], session);
        app.Show();
        try
        {
            const System.Reflection.BindingFlags f = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            typeof(MainWindow).GetMethod("ShowSettingsWindow", f)!.Invoke(app, null);
            var settings = (Window)typeof(MainWindow).GetField("_settingsWindow", f)!.GetValue(app)!;
            Button Find(Window w, string caption) => w.GetLogicalDescendants().OfType<Button>().Single(c =>
                Equals(c.Content, caption) || c.Content is TextBlock t && t.Text == caption);
            void Click(Button b) => b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Click(Find(settings, "AI"));
            var expander = settings.GetLogicalDescendants().OfType<Expander>().Single(c => Equals(c.Header, "Usage limits"));
            expander.IsExpanded = true;
            var fields = settings.GetLogicalDescendants().OfType<NumericUpDown>().ToArray();
            Assert.Equal(28m, fields.Single(c => AutomationProperties.GetName(c) == "Maximum longplay requests").Value);
            fields.Single(c => AutomationProperties.GetName(c) == "Maximum longplay requests").Value = 7m;
            fields.Single(c => AutomationProperties.GetName(c) == "Estimated longplay budget in USD").Value = .45m;
            Click(Find(settings, "Save usage limits"));
            Assert.Equal(new LongplayLimits(7, .45m), new CopperScreenRecentSession(path).AiLongplayLimits);
            settings.Close();
            var helpButton = app.GetLogicalDescendants().OfType<Button>().Single(c => AutomationProperties.GetName(c) == "Help");
            Click(helpButton);
            var help = app.OwnedWindows.Single(w => w.Title == "CopperScreen Help");
            Click(Find(help, "AI longplay: Lemmings"));
            var dialog = help.OwnedWindows.Single(w => w.Title == "AI longplay: Lemmings");
            var note = dialog.GetLogicalDescendants().OfType<TextBlock>().Single(c => AutomationProperties.GetName(c) == "Longplay run limits");
            Assert.Contains("7 planning requests", note.Text);
            Assert.Contains(.45m.ToString("F2"), note.Text);
            Assert.False(Find(dialog, "Start AI longplay").IsEnabled);
            dialog.Close();
            help.Close();
        }
        finally
        {
            app.Close();
            if (Directory.Exists(path)) Directory.Delete(path, true);
        }
    }, CancellationToken.None);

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
            var notes = dialog.GetLogicalDescendants().OfType<Expander>().Single(c => Equals(c.Header, "Level notes"));
            notes.IsExpanded = true;
            var inputs = Assert.IsAssignableFrom<Control>(notes.Content).GetLogicalDescendants().OfType<TextBox>().ToArray();
            Assert.Equal(new[] { "Fun 1", "Fun 2", "Fun 3" },
                inputs.Select(AutomationProperties.GetName));
            Assert.All(inputs, input => Assert.Equal(240, input.MaxLength));
            var prompt = dialog.GetLogicalDescendants().OfType<TextBox>()
                .Single(c => AutomationProperties.GetName(c) == "Longplay launch prompt");
            var plan = dialog.GetLogicalDescendants().OfType<TextBlock>()
                .Single(c => AutomationProperties.GetName(c) == "Longplay plan preview");
            prompt.Text = "Lemmings Fun 1–3, video from Fun 2 and guide from Fun 3";
            Assert.Contains("Video from Fun 2", plan.Text);
            Assert.Contains("Written guide from Fun 3", plan.Text);
            prompt.Text = "Continue Lemmings Fun 2–3";
            Assert.Contains("Start Lemmings first", plan.Text);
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
    [Fact]
    public Task HelpOpensGameIndependentSetupAndDoesNotEnableAiByDefault() => ui.Session.Dispatch(() =>
    {
        var path = Path.Combine(Path.GetTempPath(), "copperscreen-generic-longplay-ui-" + Guid.NewGuid().ToString("N"));
        var app = new MainWindow([], new CopperScreenRecentSession(path));
        app.Show();
        try
        {
            var helpButton = app.GetLogicalDescendants().OfType<Button>().Single(c => AutomationProperties.GetName(c) == "Help");
            helpButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var help = app.OwnedWindows.Single(w => w.Title == "CopperScreen Help");
            help.GetLogicalDescendants().OfType<Button>().Single(c => Equals(c.Content, "AI longplay"))
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var setup = help.OwnedWindows.Single(w => w.Title == "AI longplay");
            var objective = setup.GetLogicalDescendants().OfType<TextBox>()
                .Single(c => AutomationProperties.GetName(c) == "Gameplay objective");
            objective.Text = "Play my own new game until the tutorial is over.";
            Assert.Contains(setup.GetLogicalDescendants().OfType<Button>(), c => Equals(c.Content, "Select game media"));
            Assert.Contains(setup.GetLogicalDescendants().OfType<TextBox>(), c => AutomationProperties.GetName(c) == "Guide start cue");
            Assert.Contains(setup.GetLogicalDescendants().OfType<TextBox>(), c => AutomationProperties.GetName(c) == "Video start cue");
            Assert.False(setup.GetLogicalDescendants().OfType<Button>().Single(c => Equals(c.Content, "Play with AI")).IsEnabled);
            setup.Close();
            help.Close();
        }
        finally
        {
            app.Close();
            if (Directory.Exists(path)) Directory.Delete(path, true);
        }
    }, CancellationToken.None);

}
