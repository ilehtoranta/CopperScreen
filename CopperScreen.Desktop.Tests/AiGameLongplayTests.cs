using System.Text.Json;
using CopperMod.Amiga.Lightweight;
using CopperScreen;

namespace CopperScreen.Tests;

public sealed class AiGameLongplayTests
{
    [Theory]
    [InlineData("joystick", "right-fire", 30, true)]
    [InlineData("mouse", "left", 2, true)]
    [InlineData("key", "Space", 1, true)]
    [InlineData("key", "PowerShell", 1, false)]
    [InlineData("reset", "", 1, false)]
    [InlineData("mount", "C:\\a.adf", 1, false)]
    [InlineData("wait", "", 651, false)]
    public void OnlyPermitsBoundedGuestInput(string kind, string control, int fields, bool valid)
        => Assert.Equal(valid, GameLongplayAction.Valid(new(kind, control, fields)));

    [Fact]
    public void AcceptedModelGoalDoesNotReturnAnInput()
    {
        const string payload = """{"status":"goal","kind":"wait","control":"","frames":1,"x":0,"y":0,"video":false,"guide":true}""";
        using var root = JsonDocument.Parse(JsonSerializer.Serialize(new
        {
            status = "completed", output = new[] { new
            {
                type = "message", content = new[] { new { type = "output_text", text = payload } }
            } }
        }));
        var result = CopperScreenAiStartup.ReadGameLongplayDecision(root.RootElement);
        Assert.Null(result.Action);
        Assert.True(result.Guide);
    }

    [Fact]
    public void ResumesAnUnlistedGuestAfterSeparateGuideAndVideoMarksAndVerifiesReplay()
    {
        string directory = Directory.CreateTempSubdirectory("copperscreen-longplay-").FullName;
        try
        {
            var goal = "My adventure prototype: exit the courtyard";
            string path = Path.Combine(directory, "test.game-longplay");
            using var seed = new LightweightA500Machine(new());
            for (int i = 0; i < 3; i++) seed.ExecuteFrame();
            using var stream = new MemoryStream();
            seed.SaveState(stream);
            stream.Position = 0;
            using (var game = new CopperScreenGameLongplay(seed.CreateStateCandidate(stream), goal, LongplayLimits.Default))
            {
                game.VideoStart = 0;
                game.Apply(new("wait", "", 2));
                game.GuideStart = 1;
                game.Note = "The gate uses the space key.";
                game.Budget.Changed = () => game.Save(path, replace: true);
                game.Budget.Begin();
                game.Apply(new("key", "Space", 3));
                game.Save(path, replace: true);
            }
            var saved = GameLongplayCheckpoint.Read(path);
            using var savedState = new MemoryStream(saved.Origin);
            using var resumed = CopperScreenGameLongplay.Resume(seed.CreateStateCandidate(savedState), saved);
            resumed.RestoreJournal(saved.Journal.Steps, CancellationToken.None);
            Assert.Equal(3, seed.CompletedFrames);
            Assert.Equal(7, resumed.Fields);
            Assert.Equal(1, resumed.Budget.Requests);
            Assert.Equal(.20m, resumed.Budget.EstimatedUsd);
            Assert.Equal(goal, resumed.Goal);
            Assert.Equal("The gate uses the space key.", resumed.Note);
            var exported = resumed.Export(directory, CancellationToken.None);
            Assert.True(File.Exists(exported.Replay));
            Assert.True(new FileInfo(exported.Video!).Length > 0);
            string guide = File.ReadAllText(exported.Guide!);
            Assert.Contains("Hold Space", guide);
            Assert.DoesNotContain("Wait", guide);
            Assert.DoesNotContain(goal, guide);
            Assert.Empty(Directory.GetFiles(directory, "*.partial"));
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    [Fact]
    public void CurrentSnapshotCannotChangeTheOriginalMachineWhenPlaying()
    {
        using var seed = new LightweightA500Machine(new());
        seed.ExecuteFrame();
        using var state = new MemoryStream();
        seed.SaveState(state);
        state.Position = 0;
        using var run = new CopperScreenGameLongplay(seed.CreateStateCandidate(state), "Play an unknown game", LongplayLimits.Default);
        Assert.NotEmpty(run.Preview());
        run.Apply(new("joystick", "left-fire", 2));
        Assert.Equal(1, seed.CompletedFrames);
    }
    [Fact]
    public void ManuallyChosenDiskSwapReplaysFromTheOriginalMountedDisk()
    {
        string directory = Directory.CreateTempSubdirectory("copperscreen-swap-").FullName;
        try
        {
            using var seed = new LightweightA500Machine(new());
            var first = new byte[CopperScreenAdfImage.StandardAdfSize];
            var second = (byte[])first.Clone();
            second[^1] = 123;
            seed.MountDisk(0, first, "first.adf");
            using var state = new MemoryStream();
            seed.SaveState(state);
            state.Position = 0;
            using var current = new CopperScreenGameLongplay(seed.CreateStateCandidate(state), "Continue my disk game", LongplayLimits.Default);
            current.SwapFloppy(CopperScreenAdfImage.FromAdfBytes(second, "second.adf"));
            current.GuideStart = 0;
            current.Apply(new("wait", "", 4));
            string path = Path.Combine(directory, "test.game-longplay");
            current.Save(path, replace: false);
            var saved = GameLongplayCheckpoint.Read(path);
            Assert.Equal(second, Assert.Single(saved.Swaps).Value);
            using var origin = new MemoryStream(saved.Origin);
            using var restored = CopperScreenGameLongplay.Resume(seed.CreateStateCandidate(origin), saved);
            restored.RestoreJournal(saved.Journal.Steps, CancellationToken.None);
            var result = restored.Export(directory, CancellationToken.None);
            Assert.Contains("Swap DF0", File.ReadAllText(result.Guide!));
            Assert.Equal(0, seed.CompletedFrames);
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    [Fact]
    public void Cd32UsesASeparateReadOnlyDiscAndReplaysPadInput()
    {
        string directory = Directory.CreateTempSubdirectory("copperscreen-optical-").FullName;
        try
        {
            string disc = Path.Combine(directory, "test.iso");
            byte[] data = new byte[2048 * 32];
            File.WriteAllBytes(disc, data);
            using var seed = new LightweightA500Machine(LightweightA500Configuration.CreateCd32(LightweightCd32Region.Pal));
            seed.MountCd32Image(disc);
            using var source = new MemoryStream();
            seed.SaveState(source);
            source.Position = 0;
            using var session = new CopperScreenGameLongplay(seed.CreateStateCandidate(source), "Try a CD32 title", LongplayLimits.Default);
            Assert.True(session.IsCd32);
            session.GuideStart = 0;
            session.Apply(new("joystick", "green", 4));
            session.Apply(new("joystick", "right-fire", 3));
            Assert.NotNull(session.Export(directory, CancellationToken.None).Guide);
            Assert.Equal(data, File.ReadAllBytes(disc));
            Assert.Equal(0, seed.CompletedFrames);
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    [Fact]
    public async Task GenericPlannerSendsOnlyGuestContextAndAcceptsAValidatedMove()
    {
        using var machine = new LightweightA500Machine(new());
        using var source = new MemoryStream();
        machine.SaveState(source);
        source.Position = 0;
        using var session = new CopperScreenGameLongplay(machine.CreateStateCandidate(source),
            "My prototype: finish the second race", LongplayLimits.Default);
        using var handler = new MockPlanner();
        using var http = new HttpClient(handler);
        var planner = new CopperScreenAiStartup(http);
        var action = await planner.PlanGameLongplayAsync("sk-test-longplay-only", session,
            "At start lights", "At green light", CancellationToken.None);
        Assert.Equal(new GameLongplayAction("joystick", "right-fire", 12), action.Action);
        Assert.Equal(1, session.Budget.Requests);
        Assert.NotEmpty(handler.Request);
        using var document = JsonDocument.Parse(handler.Request);
        var root = document.RootElement;
        Assert.False(root.GetProperty("store").GetBoolean());
        Assert.False(root.TryGetProperty("tools", out _));
        var input = root.GetProperty("input")[0].GetProperty("content");
        Assert.Equal(2, input.GetArrayLength());
        Assert.Contains("My prototype", input[0].GetProperty("text").GetString());
        Assert.Contains("At green light", input[0].GetProperty("text").GetString());
        Assert.StartsWith("data:image/png;base64,", input[1].GetProperty("image_url").GetString());
    }

    private sealed class MockPlanner : HttpMessageHandler
    {
        internal string Request { get; private set; } = "";
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage message, CancellationToken token)
        {
            Request = await message.Content!.ReadAsStringAsync(token);
            const string response = """{"status":"move","kind":"joystick","control":"right-fire","frames":12,"x":0,"y":0,"video":false,"guide":false}""";
            return new(System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent(JsonSerializer.Serialize(new
                {
                    status = "completed", output = new[] { new
                    { type = "message", content = new[] { new { type = "output_text", text = response } } } }
                }))
            };
        }
    }

    [GameFloppyMediaFact]
    public void TwoDifferentUserSelectedGamesBootWithTheSameGenericRunner()
    {
        byte[] rom = File.ReadAllBytes(Environment.GetEnvironmentVariable("COPPERSCREEN_GENERIC_ROM")!);
        using var machine = new LightweightA500Machine(new()
        {
            FramebufferWidth = 908, AgnusModel = LightweightAgnusModel.Mos8371,
            DeniseModel = LightweightDeniseModel.Mos8362, ChipRamBytes = 524288, SlowRamBytes = 524288,
            FloppyDriveCount = 1, RtcEnabled = false, ClearChipRamOnPowerUp = true
        });
        machine.LoadKickstart(rom.AsSpan(524288));
        machine.LoadExtensionRom(rom.AsSpan(0, 524288));
        machine.Reset();
        var last = new List<string>();
        foreach (var name in new[] { "COPPERSCREEN_GENERIC_FLOPPY1", "COPPERSCREEN_GENERIC_FLOPPY2" })
        {
            using var copyState = new MemoryStream();
            machine.SaveState(copyState);
            copyState.Position = 0;
            using var copy = machine.CreateStateCandidate(copyState);
            CopperScreenAdfImage.Load(Environment.GetEnvironmentVariable(name)!).Mount(copy, 0);
            copy.Reset();
            copy.SetDriveWriteProtected(0, true);
            using var game = new CopperScreenGameLongplay(copy, "Show me the opening", LongplayLimits.Default);
            byte[] boot = game.Preview();
            for (int i = 0; i < 4; i++) game.Apply(new("wait", "", 600));
            Assert.NotEqual(boot, game.Preview());
            last.Add(game.Steps[^1].Picture);
        }
        Assert.NotEqual(last[0], last[1]);
        Assert.Equal(0, machine.CompletedFrames);
    }

    public sealed class GameFloppyMediaFactAttribute : FactAttribute
    {
        public GameFloppyMediaFactAttribute()
        {
            if (new[] { "COPPERSCREEN_GENERIC_ROM", "COPPERSCREEN_GENERIC_FLOPPY1", "COPPERSCREEN_GENERIC_FLOPPY2" }
                .Any(key => !File.Exists(Environment.GetEnvironmentVariable(key))))
                Skip = "User-provided native ROM and two media images were not configured.";
        }
    }

}
