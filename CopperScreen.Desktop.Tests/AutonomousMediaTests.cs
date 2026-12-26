#if COPPERPLAY_FEEDBACK
using System.Text.Json;

namespace CopperScreen.Tests;

// Optional real-media coverage. The transport is local in every test,
// including when the user has configured a real CopperPlay key.
public sealed class AutonomousMediaTests
{
    internal const string Rom = "COPPERSCREEN_FEEDBACK_ROM";
    internal const string Rainbow = "COPPERSCREEN_FEEDBACK_RAINBOW";
    internal const string Lotus = "COPPERSCREEN_FEEDBACK_LOTUS";

    public sealed class FloppyFactAttribute : FactAttribute
    {
        public FloppyFactAttribute(string media)
        {
            if (!File.Exists(Environment.GetEnvironmentVariable(Rom)) || !File.Exists(Environment.GetEnvironmentVariable(media)))
                Skip = $"Set {Rom} and {media} for the local A500 opening and replay test.";
        }
    }

    [FloppyFact(Rainbow)]
    public Task RoundOne() => Check(Rainbow, FeedbackDriver.Islands);

    [FloppyFact(Lotus)]
    public Task ForestCourse() => Check(Lotus, FeedbackDriver.Forest);

    private static async Task Check(string media, string edition)
    {
        string rom = Environment.GetEnvironmentVariable(Rom)!;
        string image = Environment.GetEnvironmentVariable(media)!;
        var folder = Directory.CreateTempSubdirectory("feedback-media-");
        try
        {
            string path = Path.Combine(folder.FullName, "private.game-longplay");
            string ledger = Path.Combine(folder.FullName, "ledger");
            var options = CopperScreenStartupOptions.Parse(["--profile", "lightweight-a500-kickstart13",
                "--kickstart", rom, "--floppy-sounds", "off", image], AppContext.BaseDirectory,
                CopperScreenEngine.Lightweight, folder.FullName);
            Assert.Null(options.Error);
            using var session = new CopperScreenLightweightSession(options);
            var disk = CopperScreenDiskImageArchive.LoadDiskImage(image);
            using var pause = new CancellationTokenSource();
            using var responder = new LocalPolicy(edition, pause);
            using var http = new HttpClient(responder);
            const string testKey = "sk-test-transport-only";
            using (var game = session.CreateGameLongplay("", disk, LongplayLimits.Default))
            {
                Assert.Equal(edition, game.FeedbackEdition);
                Assert.True(game.CanPrepareFeedback);
                var view = new FeedbackView(edition, game.Budget);
                game.PrepareFeedback(view, default);
                Assert.True(game.AtFeedbackStart);
                Assert.False(game.CanPrepareFeedback);
                Assert.Equal(0, game.Budget.Requests);
                Assert.Null(game.Feedback);
                game.GuideStart = game.Steps.Count;
                game.Save(path, false);
                game.Budget.Changed = () => game.Save(path, true);

                await Assert.ThrowsAnyAsync<OperationCanceledException>(() => game.PlayFeedbackAsync(
                    http, testKey, ledger, .10m, true, view, pause.Token));
                Assert.Equal(1, game.Budget.Requests);
                Assert.True(game.Budget.EstimatedUsd > 0);
                Assert.Null(game.Budget.State!.Outstanding);
                Assert.False(game.Budget.Paused);
                Assert.False(game.HasFeedbackInputs);
                Assert.False(game.CanExport);
                Assert.Throws<InvalidOperationException>(() => game.Apply(new("wait", "", 3)));
            }

            var opening = GameLongplayCheckpoint.Read(path);
            Assert.Equal(1, opening.Journal.Requests);
            Assert.Empty(opening.Journal.Feedback!.Inputs);
            using (var game = session.CreateGameLongplay("", disk, LongplayLimits.Default, opening))
            {
                game.RestoreJournal(opening.Journal.Steps, default);
                Assert.True(game.AtFeedbackStart);
                game.Budget.Changed = () => game.Save(path, true);
                Assert.Equal(1, await game.PlayFeedbackAsync(http, testKey, ledger, 3m, false,
                    new FeedbackView(edition, game.Budget), default));
                Assert.Equal(.10m, game.Budget.Ceiling);
                Assert.True(game.AtFeedbackStart);
                Assert.True(game.CanExport);
                Assert.True(game.HasFeedbackInputs);
            }

            int sent = responder.Count;
            var saved = GameLongplayCheckpoint.Read(path);
            Assert.Equal(sent, saved.Journal.Requests);
            using var resumed = session.CreateGameLongplay("", disk, LongplayLimits.Default, saved);
            resumed.Budget.AttachLedger(ledger);
            resumed.RestoreJournal(saved.Journal.Steps, default);
            Assert.Equal(1, resumed.CompletedStages);
            using var before = resumed.ForkForFeedback();
            Assert.Equal(resumed.Feedback!.End, FeedbackRecording.Hash(before));
            var result = resumed.Export(folder.FullName, default);
            Assert.True(File.Exists(result.Replay));
            Assert.Contains(FeedbackView.Stage(edition, 1), File.ReadAllText(result.Guide!));
            Assert.Equal(sent, responder.Count);
        }
        finally { folder.Delete(true); }
    }

    private sealed class LocalPolicy(string edition, CancellationTokenSource pause) : HttpMessageHandler
    {
        internal int Count { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(token));
            Assert.Equal(FeedbackDriver.Model, body.RootElement.GetProperty("model").GetString());
            Assert.False(body.RootElement.GetProperty("store").GetBoolean());
            if (++Count == 1) pause.Cancel();
            object plan = edition == FeedbackDriver.Forest
                ? new { lane = 0, compensation = 7, lookAhead = 14, deadband = 12, upshift = 6000, downshift = 3000,
                    offset = 110, lead = 72, lift = 16, sharp = 9, cut = 85, intent = "Forest test" }
                : new { left = 108, right = 182, direction = "right", intent = "Climb test",
                    moves = new[] { (0, 0), (0, 12), (-1, 0), (4, 3), (0, 19), (0, 6) }
                        .Select(p => new { jumpAt = p.Item1, fireAt = p.Item2, period = 10 }) };
            return new(System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent(JsonSerializer.Serialize(new
                {
                    id = $"offline-{Count}", status = "completed",
                    output = new[] { new { type = "message", content = new[] { new
                    {
                        type = "output_text", text = JsonSerializer.Serialize(plan)
                    } } } },
                    usage = new { input_tokens = 20, output_tokens = 15 }
                }))
            };
        }
    }
}
#endif
