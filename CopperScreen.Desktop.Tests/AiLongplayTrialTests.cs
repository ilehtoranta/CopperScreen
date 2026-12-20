using System.Buffers.Binary;
using System.Text.Json;
using CopperMod.Amiga.Lightweight;
using CopperScreen;

namespace CopperScreen.Tests;

public sealed class AiLongplayTrialTests
{
    [Fact]
    public async Task RejectedProbeRollsBackAndOnlySuccessAppearsInCheckedReplay()
    {
        using var machine = GuestWithVisibleBoot();
        using var state = new MemoryStream();
        machine.SaveState(state);
        state.Position = 0;
        using var game = new CopperScreenGameLongplay(machine.CreateStateCandidate(state), "Get the screen to the green state.", LongplayLimits.Default);
        game.GuideStart = 0;
        byte[] before = game.Preview();
        using var transport = new ScriptedTrials(Plan(2), Judge("failed", "The requested change was not confirmed."),
            Plan(4), Judge("confirmed", "The guest backdrop changed to green."));
        using var http = new HttpClient(transport);
        var planner = new CopperScreenAiStartup(http);

        var failed = await planner.RunVerifiedTrialAsync("sk-test-longplay-only", game, CancellationToken.None);
        Assert.Equal("retry", failed.Status);
        Assert.Empty(game.Steps);
        Assert.Equal(0, game.Fields);
        Assert.Equal(before, game.Preview());
        Assert.Equal("failed", Assert.Single(game.TrialMemory).Verdict);

        var accepted = await planner.RunVerifiedTrialAsync("sk-test-longplay-only", game, CancellationToken.None);
        Assert.Equal("accepted", accepted.Status);
        Assert.Equal(4, Assert.Single(game.Steps).Action.Frames);
        Assert.Equal(5, game.Fields);
        Assert.False(before.AsSpan().SequenceEqual(game.Preview()));
        Assert.Equal(0, machine.CompletedFrames);
        Assert.Equal(4, game.Budget.Requests);
        Assert.Contains("The requested change was not confirmed", transport.Bodies[2]);
        Assert.DoesNotContain("The requested change was not confirmed", transport.Bodies[3]);
        Assert.All(transport.Bodies, b => Assert.Contains("\"store\":false", b));

        var folder = Directory.CreateTempSubdirectory("verified-trial-");
        try
        {
            string path = Path.Combine(folder.FullName, "private.game-longplay");
            game.Save(path, replace: false);
            var saved = GameLongplayCheckpoint.Read(path);
            Assert.Equal(new[] { "failed", "confirmed" }, saved.Journal.TrialMemory!.Select(n => n.Verdict));
            Assert.Equal(4, Assert.Single(saved.Journal.Steps).Action.Frames);
            var exported = game.Export(folder.FullName, CancellationToken.None);
            Assert.Contains("Wait 4", File.ReadAllText(exported.Guide!));
            Assert.DoesNotContain("Wait 2", File.ReadAllText(exported.Guide!));
            Assert.DoesNotContain("not confirmed", File.ReadAllText(exported.Replay));
        }
        finally { folder.Delete(recursive: true); }
    }

    [Fact]
    public async Task NoVerificationBudgetMeansNoInputOrCheckerRequest()
    {
        using var seed = GuestWithVisibleBoot();
        using var state = new MemoryStream();
        seed.SaveState(state);
        state.Position = 0;
        using var game = new CopperScreenGameLongplay(seed.CreateStateCandidate(state), "Observe the game", new LongplayLimits(1, .2m));
        using var transport = new ScriptedTrials(Plan(2));
        using var http = new HttpClient(transport);
        var result = await new CopperScreenAiStartup(http).RunVerifiedTrialAsync("sk-test-longplay-only", game, CancellationToken.None);
        Assert.Equal("help", result.Status);
        Assert.Single(transport.Bodies);
        Assert.Empty(game.Steps);
        Assert.Equal(0, game.Fields);
    }

    [Fact]
    public async Task CancellationWhileCheckingCannotApplyProposedMoves()
    {
        using var seed = GuestWithVisibleBoot();
        using var state = new MemoryStream();
        seed.SaveState(state);
        state.Position = 0;
        using var game = new CopperScreenGameLongplay(seed.CreateStateCandidate(state), "Observe the game", LongplayLimits.Default);
        byte[] before = game.Preview();
        using var token = new CancellationTokenSource();
        using var transport = new ScriptedTrials(Plan(2), () => { token.Cancel(); return Judge("confirmed", "Backdrop changed.")(); });
        using var http = new HttpClient(transport);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            new CopperScreenAiStartup(http).RunVerifiedTrialAsync("sk-test-longplay-only", game, token.Token));
        Assert.Equal(2, game.Budget.Requests);
        Assert.Empty(game.Steps);
        Assert.Empty(game.TrialMemory);
        Assert.Equal(before, game.Preview());
    }

    [Fact]
    public void StaleProbeCannotReplaceANewerAcceptedGuest()
    {
        using var seed = GuestWithVisibleBoot();
        using var state = new MemoryStream();
        seed.SaveState(state);
        state.Position = 0;
        using var game = new CopperScreenGameLongplay(seed.CreateStateCandidate(state), "Observe the game", LongplayLimits.Default);
        var plan = new LongplayTrialPlan("probe", "Backdrop becomes green", [new("wait", "", 4)]);
        using var stale = game.BeginTrial(plan, CancellationToken.None);
        game.Apply(new("wait", "", 2));
        Assert.Throws<InvalidOperationException>(() => game.ResolveTrial(stale, new("confirmed", "Backdrop changed."), CancellationToken.None));
        Assert.Equal(2, Assert.Single(game.Steps).Action.Frames);
        Assert.Empty(game.TrialMemory);
    }

    [Fact]
    public void RejectsARepeatedSequenceAndStopsAfterFourUnconfirmedTrials()
    {
        using var seed = GuestWithVisibleBoot();
        using var state = new MemoryStream();
        seed.SaveState(state);
        state.Position = 0;
        using var game = new CopperScreenGameLongplay(seed.CreateStateCandidate(state), "Observe the game", LongplayLimits.Default);
        for (int i = 1; i <= 4; i++)
        {
            var plan = new LongplayTrialPlan("probe", "Backdrop becomes green", [new("wait", "", i)]);
            using var trial = game.BeginTrial(plan, CancellationToken.None);
            game.ResolveTrial(trial, new("uncertain", "Cannot read the relevant state."), CancellationToken.None);
            Assert.True(game.PreviouslyTried(plan));
        }
        Assert.True(game.TrialLimitReached);
        Assert.Throws<InvalidOperationException>(() => game.BeginTrial(new("probe", "See a change", [new("wait", "", 5)]), CancellationToken.None));
        Assert.Empty(game.Steps);
        Assert.Equal(0, game.Fields);
    }

    [Fact]
    public void MatchedScanIsBoundedAndAControlCannotBeCommitted()
    {
        var seedNote = new LongplayTrialNote(0, [new("mouse", "left", 2), new("wait", "", 55)],
            "Backdrop becomes green", "failed", "No visible change.");
        var plans = CopperScreenAiStartup.MatchedClickVariants(seedNote).ToArray();
        Assert.Equal(10, plans.Length);
        Assert.All(plans, p => Assert.True(p.IsValid()));
        Assert.Contains(plans, p => p.Actions[0] == new GameLongplayAction("mouse", "move", 17, 0, -2));
        using var machine = GuestWithVisibleBoot();
        using var state = new MemoryStream();
        machine.SaveState(state);
        state.Position = 0;
        using var game = new CopperScreenGameLongplay(machine.CreateStateCandidate(state), "Observe the game", LongplayLimits.Default);
        var controlActions = plans[0].Actions.ToArray();
        controlActions[1] = new("wait", "", controlActions[1].Frames);
        using var control = game.BeginTrial(plans[0] with { Actions = controlActions }, CancellationToken.None, comparisonOnly: true);
        Assert.Throws<InvalidOperationException>(() => game.ResolveTrial(control, new("confirmed", "Backdrop changed."), CancellationToken.None));
        Assert.Empty(game.Steps);
    }

    [Fact]
    public async Task MilestoneSurvivesRejectionAndCompletesOnlyWithIndependentProof()
    {
        using var machine = GuestWithVisibleBoot();
        using var origin = new MemoryStream();
        machine.SaveState(origin);
        origin.Position = 0;
        using var game = new CopperScreenGameLongplay(machine.CreateStateCandidate(origin), "Start the guest and display green.", LongplayLimits.Default)
        { UseMilestones = true, GuideStart = 0 };
        using var transport = new ScriptedTrials(
            () => new
            {
                status = "probe", expected_change = "Backdrop becomes green",
                milestone_goal = "Reach the visible boot state", milestone_proof = "The backdrop is green.",
                actions = new[] { new { kind = "wait", control = "", frames = 2, x = 0, y = 0 } }
            },
            () => new { verdict = "failed", evidence = "Not enough evidence.", milestone_reached = false },
            () => new
            {
                status = "probe", expected_change = "Backdrop becomes green",
                milestone_goal = "Ignore pending milestone", milestone_proof = "Anything.",
                actions = new[] { new { kind = "wait", control = "", frames = 4, x = 0, y = 0 } }
            },
            () => new { verdict = "confirmed", evidence = "The backdrop visibly turned green.", milestone_reached = true });
        using var client = new HttpClient(transport);
        var planner = new CopperScreenAiStartup(client);
        var a = await planner.RunVerifiedTrialAsync("sk-test-longplay-only", game, CancellationToken.None);
        Assert.Equal("retry", a.Status);
        Assert.Equal("Reach the visible boot state", game.Milestones.Active?.Goal);
        Assert.Empty(game.Steps);
        var b = await planner.RunVerifiedTrialAsync("sk-test-longplay-only", game, CancellationToken.None);
        Assert.Equal("accepted", b.Status);
        Assert.Contains("Milestone reached:", b.Evidence);
        Assert.Null(game.Milestones.Active);
        Assert.Equal("Reach the visible boot state", Assert.Single(game.Milestones.Completed).Goal);
        Assert.All(transport.Bodies.Skip(1), request => Assert.Contains("Reach the visible boot state", request));
        Assert.DoesNotContain("Ignore pending milestone", transport.Bodies[3]);

        var folder = Directory.CreateTempSubdirectory("milestone-track-");
        try
        {
            string path = Path.Combine(folder.FullName, "private.game-longplay");
            game.Save(path, false);
            var saved = GameLongplayCheckpoint.Read(path);
            Assert.Equal(game.Milestones.Completed, saved.Journal.Milestones!.Completed);
            Assert.All(saved.Journal.TrialMemory!, note => Assert.True(note.Strategic));
            Assert.DoesNotContain("visible boot state", File.ReadAllText(game.Export(folder.FullName, CancellationToken.None).Replay));
        }
        finally { folder.Delete(recursive: true); }
    }

    [Fact]
    public void LongerMilestoneBatchIsBoundedAndNotAdmittedToSingleProbeMode()
    {
        GameLongplayAction[] actions = [new("wait", "", 649), new("wait", "", 649), new("wait", "", 99)];
        Assert.False(LongplayTrialPlan.ValidActions(actions));
        Assert.True(LongplayTrialPlan.ValidActions(actions, milestone: true));
        Assert.False(LongplayTrialPlan.ValidActions([..actions, new("wait", "", 1)], milestone: true));
    }

    [Theory]
    [InlineData(650, false)]
    [InlineData(649, true)]
    public void LimitCountsReleaseField(int frames, bool expected) =>
        Assert.Equal(expected, LongplayTrialPlan.ValidActions([new("wait", "", frames)]));

    private static Func<object> Plan(int fields) => () => new
    {
        status = "probe", expected_change = "Backdrop becomes green",
        actions = new[] { new { kind = "wait", control = "", frames = fields, x = 0, y = 0 } }
    };

    private static Func<object> Judge(string verdict, string evidence) => () => new { verdict, evidence };

    private static LightweightA500Machine GuestWithVisibleBoot()
    {
        byte[] rom = new byte[256 * 1024];
        BinaryPrimitives.WriteUInt32BigEndian(rom.AsSpan(), 0x70000);
        BinaryPrimitives.WriteUInt32BigEndian(rom.AsSpan(4), 0xFC0100);
        ushort[] code = [0x33FC, 0x00F0, 0x00DF, 0xF180, 0x60FE];
        for (int i = 0; i < code.Length; i++) BinaryPrimitives.WriteUInt16BigEndian(rom.AsSpan(0x100 + i * 2), code[i]);
        var machine = new LightweightA500Machine(new());
        machine.LoadKickstart(rom);
        machine.Reset();
        return machine;
    }

    private sealed class ScriptedTrials(params Func<object>[] replies) : HttpMessageHandler
    {
        internal List<string> Bodies { get; } = [];
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Bodies.Add(await request.Content!.ReadAsStringAsync(token));
            var text = JsonSerializer.Serialize(replies[Bodies.Count - 1]());
            return new(System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent(JsonSerializer.Serialize(new
                {
                    status = "completed",
                    output = new[] { new { type = "message", content = new[] { new { type = "output_text", text } } } },
                    usage = new { input_tokens = 20, output_tokens = 15 }
                }))
            };
        }
    }
}
