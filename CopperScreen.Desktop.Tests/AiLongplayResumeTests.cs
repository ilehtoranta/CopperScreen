using CopperScreen;

namespace CopperScreen.Tests;

public sealed class AiLongplayResumeTests
{
    [Fact]
    public void CheckpointRoundTripsAndRetainsOutstandingReservation()
    {
        WithTemp(folder =>
        {
            string path = Path.Combine(folder, "session.longplay.json");
            var notes = new LongplayGuidance("Dig on the left.", "Use a floater.", "");
            var save = Example() with { Guidance = notes };
            using var lease = LongplaySave.Lock(path);
            Assert.Throws<IOException>(() => LongplaySave.Lock(path).Dispose());
            save.Write(path);
            var budget = new LongplayBudget(LongplaySave.Read(path));
            budget.Changed = () => (save with { Requests = budget.Requests, EstimatedUsd = budget.EstimatedUsd }).Write(path);
            budget.Begin();
            var loaded = LongplaySave.Read(path);
            Assert.Equal(1, loaded.Requests);
            Assert.Equal(.20m, loaded.EstimatedUsd);
            Assert.Equal(save.Inputs, loaded.Inputs);
            Assert.Equal(save.Marks, loaded.Marks);
            Assert.Equal(notes, loaded.Guidance);
            var restored = new LongplayBudget(loaded);
            Assert.False(restored.CanRequest);
            Assert.Throws<CopperScreenAiException>(restored.Begin);
            Assert.Single(Directory.GetFiles(folder, "*.longplay.json"));
            Assert.Empty(Directory.GetFiles(folder, "*.partial"));
        });
    }

    [Fact]
    public void BrokenCheckpointDoesNotReplaceLastGoodDecision()
    {
        WithTemp(folder =>
        {
            string path = Path.Combine(folder, "session.longplay.json");
            var save = Example();
            save.Write(path);
            Assert.Throws<InvalidDataException>(() => (save with { Version = 0 }).Write(path));
            Assert.Throws<InvalidDataException>(() => (save with { Inputs = [new(save.Field)] }).Write(path));
            Assert.Throws<InvalidDataException>(() => (save with { Marks = [] }).Write(path));
            Assert.Throws<InvalidDataException>(() =>
                (save with { Guidance = new LongplayGuidance(new string('x', 241)) }).Write(path));
            Assert.Equal(save.Digest, LongplaySave.Read(path).Digest);
        });
    }

    [Theory]
    [InlineData(0, 0, null, null)]
    [InlineData(400, 40, 160, 20)]
    [InlineData(79, 200, null, null)]
    [InlineData(80, 399, 0, 199)]
    [InlineData(720, 399, null, null)]
    public void ManualTargetUsesOnlyTheDrawnGuestArea(int x, int y, int? gameX, int? gameY)
    {
        var point = MainWindow.LongplayPreviewPoint(x, y, 800, 400);
        Assert.Equal(gameX, point?.X);
        Assert.Equal(gameY, point?.Y);
    }

    [LongplayMediaFact]
    public void CancelsDuringARequestThenResumesFromDiskAndColdExportsWithManualInput()
    {
        var media = LongplayMedia.Load(
            Environment.GetEnvironmentVariable("COPPERSCREEN_LONGPLAY_DISK1")!,
            Environment.GetEnvironmentVariable("COPPERSCREEN_LONGPLAY_DISK2")!,
            Environment.GetEnvironmentVariable("COPPERSCREEN_LONGPLAY_ROM"));
        // Route was recorded on the December 13 Full ROM. The December 20
        // ROM reaches Fun 2 one five-field readiness poll later. Keep the
        // exact schedule on both sides of that transition, including retries.
        int fun2Start = media.RomDigest switch
        {
            LongplayMedia.LegacyRomDigest => 17206,
            "F2B200780EA93E167C8524F3966B50AAAEB020026998E14F618A55C63369B2FC" => 17211,
            _ => throw new InvalidDataException("Qualify the Fun 1-3 route for this Full ROM.")
        };
        int offset = fun2Start - 17206;
        WithTemp(folder =>
        {
            string path = Path.Combine(folder, "interrupted.longplay.json");
            var budget = new LongplayBudget();
            using var stop = new CancellationTokenSource();
            Assert.ThrowsAny<OperationCanceledException>(() => new CopperScreenLemmingsLongplay(media).Run(folder, path, null,
                budget, (o, t) =>
                {
                    Assert.Equal("Original Fun 1 note", o.LevelNote);
                    budget.Begin();
                    if (o.Field == 14238)
                    {
                        stop.Cancel();
                        t.ThrowIfCancellationRequested();
                    }
                    return Task.FromResult(new[] { Route[o.Field] });
                }, _ => { }, () => false, (_, _) => throw new InvalidOperationException("Unexpected takeover."), stop.Token,
                new("Original Fun 1 note", "Floater in Fun 2", ""), new(false, 1, 3, 2, 3)));
            var saved = LongplaySave.Read(path);
            Assert.Equal(14238, saved.Field);
            Assert.Equal(2, saved.Requests);
            Assert.Equal(.40m, saved.EstimatedUsd);
            Assert.Empty(Directory.GetFiles(folder, "*.mkv"));

            var restored = new LongplayBudget(saved);
            bool savedEdit = false, manual = false, resumeAi = false, tookOver = false, restarted = false;
            // Keep the frame-correct route from the previously qualified run, but replace a
            // model wait with a manual wait and explicitly restart Fun 2 once.
            var result = new CopperScreenLemmingsLongplay(media).Run(folder, path, saved, restored, (o, _) =>
            {
                string expectedNote = o.Level switch { 1 => "Wait for the digger", 2 => "Floater in Fun 2", _ => "" };
                Assert.Equal(expectedNote, o.LevelNote);
                if (o.Level == 2 && o.Field == fun2Start && !restarted) tookOver = true;
                restored.Begin();
                using var usage = System.Text.Json.JsonDocument.Parse("""{"usage":{"input_tokens":500,"output_tokens":200}}""");
                restored.Complete(usage.RootElement);
                int routeField = o.Level == 1 ? o.Field : o.Field - offset;
                Assert.True(Route.TryGetValue(routeField, out var action),
                    $"Unexpected decision at Fun {o.Level}, field {o.Field} (route field {routeField}).");
                return Task.FromResult(new[] { action });
            }, _ => { }, () => tookOver, (p, _) =>
            {
                if (!savedEdit)
                {
                    Assert.Equal(14238, p.Observation.Field);
                    Assert.Equal("Original Fun 1 note", p.Observation.LevelNote);
                    savedEdit = true;
                    return Task.FromResult(new LongplayChoice(LevelNote: "Wait for the digger"));
                }
                if (!manual)
                {
                    Assert.Equal(14238, p.Observation.Field);
                    Assert.Equal("Wait for the digger", p.Observation.LevelNote);
                    Assert.Equal("Wait for the digger", LongplaySave.Read(path).Guidance?.Fun1);
                    Assert.True(p.CanUseAi);
                    manual = true;
                    return Task.FromResult(new LongplayChoice(new("wait", "", 0, 0, 0, 500)));
                }
                if (tookOver)
                {
                    Assert.Equal(fun2Start, p.Observation.Field);
                    tookOver = false;
                    restarted = true;
                    return Task.FromResult(new LongplayChoice(new("restart", "", 0, 0, 0, 0)));
                }
                if (restarted) Assert.Equal(1, p.Observation.Attempts);
                resumeAi = true;
                return Task.FromResult(new LongplayChoice(UseAi: true));
            }, default);
            Assert.True(manual && resumeAi && restarted);
            Assert.Equal(6, result.Checks);
            Assert.Equal(27824 + offset, result.Fields);
            Assert.Equal(19, result.Calls);
            Assert.True(new FileInfo(result.Video).Length > 1_000_000);
            Assert.True(File.Exists(result.Replay));
            Assert.NotNull(result.Guide);
            var guide = File.ReadAllText(result.Guide);
            Assert.Contains("## Fun 3", guide);
            Assert.DoesNotContain("## Fun 2", guide);
            Assert.DoesNotContain("## Fun 1", guide);
            var completed = LongplaySave.Read(path);
            Assert.Equal(result.Calls, completed.Requests);
            Assert.Equal(new LongplayAttempts(Restarts: 1), completed.VideoAttempts);
            using (var file = File.OpenRead(result.Video))
            {
                byte[] header = new byte[2048];
                file.ReadExactly(header);
                // The credit strip adds 13 rows to the 200-line Lemmings crop.
                int png = header.AsSpan().IndexOf(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
                Assert.True(png > 0);
                Assert.Equal(213, System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(header.AsSpan(png + 20)));
            }
            Assert.Equal(new LongplayGuidance("Wait for the digger", "Floater in Fun 2", ""), completed.Guidance);
            Assert.DoesNotContain("Wait for the digger", File.ReadAllText(result.Replay));
            Assert.Empty(Directory.GetFiles(folder, "*.partial"));
        });
    }

    [Fact]
    public void CheckpointsStayBoundToTheirOriginalFullFirmware()
    {
        var old = Example().Validate();
        old.CheckFirmware(LongplayMedia.LegacyRomDigest);
        Assert.Throws<InvalidDataException>(() => old.CheckFirmware(LongplayMedia.CurrentRomDigest));
        Assert.Throws<InvalidDataException>(() => (old with { RomDigest = new string('0', 64) }).Validate());
        WithTemp(folder =>
        {
            var path = Path.Combine(folder, "session.longplay.json");
            (old with { RomDigest = LongplayMedia.CurrentRomDigest }).Write(path);
            var saved = LongplaySave.Read(path);
            saved.CheckFirmware(LongplayMedia.CurrentRomDigest);
            Assert.Throws<InvalidDataException>(() => saved.CheckFirmware(LongplayMedia.LegacyRomDigest));
        });
    }

    private static LongplaySave Example()
    {
        string digest = new('A', 64);
        return new(LongplaySave.CurrentVersion, 1, 14238, digest, [new(600)], [new(13850, digest)],
            0, 160, 100, null, 121, 70, "digger", [0,0,0,0,0,0,0,1], "Digger assigned.",
            new LongplayLimits(1, .20m), 0, 0m);
    }

    private static readonly Dictionary<int, LongplayAction> Route = new()
    {
        [13850] = new("skill", "digger", 120, 68, 0, 360),
        [14738] = new("wait", "", 0, 0, 0, 1000),
        [17206] = new("skill", "floater", 55, 41, 0, 360),
        [17597] = new("wait", "", 0, 0, 0, 1500),
        [20311] = new("skill", "blocker", 157, 34, 15, 180),
        [20534] = new("wait", "", 0, 0, 0, 175),
        [20709] = new("skill", "blocker", 57, 54, 29, 250),
        [21005] = new("wait", "", 0, 0, 0, 390),
        [21395] = new("skill", "blocker", 241, 74, 0, 310),
        [21719] = new("wait", "", 0, 0, 0, 340),
        [22059] = new("skill", "blocker", 53, 114, 0, 300),
        [22376] = new("wait", "", 0, 0, 0, 175),
        [22551] = new("skill", "blocker", 177, 149, 0, 360),
        [22928] = new("wait", "", 0, 0, 0, 1200),
        [24134] = new("wait", "", 0, 0, 0, 2000),
        [26134] = new("wait", "", 0, 0, 0, 900),
        [27034] = new("finish", "", 0, 0, 0, 0)
    };

    private static void WithTemp(Action<string> test)
    {
        var folder = Directory.CreateTempSubdirectory("copperscreen-longplay-test-");
        try { test(folder.FullName); }
        finally { folder.Delete(recursive: true); }
    }

    private sealed class LongplayMediaFactAttribute : FactAttribute
    {
        public LongplayMediaFactAttribute()
        {
            if (!File.Exists(Environment.GetEnvironmentVariable("COPPERSCREEN_LONGPLAY_DISK1")) ||
                !File.Exists(Environment.GetEnvironmentVariable("COPPERSCREEN_LONGPLAY_DISK2")))
                Skip = "Qualified Lemmings ADFs and bundled or supplied CopperStart Full firmware are required.";
        }
    }
}
