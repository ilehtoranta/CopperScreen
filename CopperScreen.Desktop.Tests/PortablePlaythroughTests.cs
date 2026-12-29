namespace CopperScreen.Tests;

public sealed class PortablePlaythroughTests
{
    [Fact]
    public void PlayerKeepsLowHudRowsAcrossFadesAndIgnoresOpaqueBlack()
    {
        var pixels = new int[640 * 256];
        Array.Fill(pixels, unchecked((int)0xFF000000));
        Assert.Equal(200, MainWindow.PlaythroughHeight(pixels, 640, 200));
        pixels[640 * 210] = 1;
        int height = MainWindow.PlaythroughHeight(pixels, 640, 200);
        Assert.Equal(211, height);
        Array.Clear(pixels);
        Assert.Equal(height, MainWindow.PlaythroughHeight(pixels, 640, height));
        pixels[^1] = 0xFF0000;
        Assert.Equal(256, MainWindow.PlaythroughHeight(pixels, 640, height));
    }

    [Theory]
    [InlineData("Rainbow-Islands", FeedbackDriver.Islands, 28, 69882)]
    [InlineData("Lotus-2", FeedbackDriver.Forest, 8, 108999)]
    public void BundledSamplesImportWithoutMedia(string name, string edition, int chapters, int fields)
    {
        var script = PortablePlaythrough.Read(Path.Combine(AppContext.BaseDirectory, "Samples", name + ".copperplay"));
        Assert.Equal(2, script.Version);
        Assert.Equal(edition, script.Tape.Edition);
        Assert.Equal(chapters, script.Chapters.Length);
        Assert.Equal(fields, script.Tape.Inputs.Length);
    }

    private static PortablePlaythrough Sample(string edition = FeedbackDriver.Forest)
    {
        var tape = new FeedbackRecording(edition, new string('A', 64), new byte[2000], new string('B', 64));
        int[] chapters = Enumerable.Range(0, FeedbackDriver.Stages(edition)).Select(i => i * 10).ToArray();
        return PortablePlaythrough.Create(tape, new string('C', 64), chapters, 44);
    }

    [Theory]
    [InlineData(FeedbackDriver.Forest)]
    [InlineData(FeedbackDriver.Islands)]
    public void ScriptsRoundTripWithoutLocalState(string edition)
    {
        var folder = Directory.CreateTempSubdirectory("playthrough-");
        try
        {
            string file = Path.Combine(folder.FullName, "run.copperplay");
            var script = Sample(edition);
            script.Save(file);
            var copy = PortablePlaythrough.Read(file);
            Assert.Equal(script.Chapters, copy.Chapters);
            Assert.Equal(script.Opening, copy.Opening);
            Assert.Equal(script.Tape.Inputs, copy.Tape.Inputs);
            Assert.Equal(edition, copy.Tape.Edition);
            string json = File.ReadAllText(file);
            Assert.DoesNotContain(folder.FullName, json);
            Assert.DoesNotContain("Budget", json);
            Assert.DoesNotContain("Snapshot", json);
            Assert.Throws<InvalidDataException>(() => copy.NewGame(file, "missing.adf"));
            File.WriteAllText(file, "{\"Path\":\"disk.adf\"," + json[1..]);
            Assert.Throws<System.Text.Json.JsonException>(() => PortablePlaythrough.Read(file));
            File.WriteAllBytes(file, new byte[800001]);
            Assert.Throws<InvalidDataException>(() => PortablePlaythrough.Read(file));
        }
        finally { folder.Delete(true); }
    }

    [Fact]
    public void RejectsUnknownSetupAndBadInputsBeforeBoot()
    {
        var script = Sample();
        PortablePlaythrough[] invalid =
        [
            script with { Version = 2 },
            script with { Profile = "other" },
            script with { Requests = -1 },
            script with { RomSha256 = "unknown" },
            script with { Opening = script.Opening[1..] },
            script with { Chapters = [] },
            script with { Chapters = new int[8] },
            script with { Chapters = [.. script.Chapters[..7], script.Tape.Inputs.Length] },
            script with { Tape = script.Tape with { Edition = new string('D', 64) } }
        ];
        foreach (var item in invalid) Assert.Throws<InvalidDataException>(item.Validate);
        script.Tape.Inputs[^1] = 3;
        Assert.Throws<InvalidDataException>(script.Validate);
    }

#if COPPERPLAY_FEEDBACK
    public sealed class ScriptFactAttribute : FactAttribute
    {
        public ScriptFactAttribute(string media)
        {
            foreach (string key in new[] { AutonomousMediaTests.Rom, media, media + "_SCRIPT" })
                if (!File.Exists(Environment.GetEnvironmentVariable(key))) Skip = $"Set {key} for playthrough tests.";
        }
    }

    [ScriptFact(AutonomousMediaTests.Rainbow)]
    public void RainbowControls() => CheckControls(AutonomousMediaTests.Rainbow);

    [ScriptFact(AutonomousMediaTests.Lotus)]
    public void LotusControls() => CheckControls(AutonomousMediaTests.Lotus);

    private sealed class Audio : ICopperScreenAudioOutput
    {
        public int QueuedBufferCount => 0;
        public int Blocks { get; private set; }
        public bool Submit(ReadOnlySpan<float> samples)
        {
            Assert.InRange(samples.Length, 2, 2048);
            Blocks++;
            return true;
        }
        public void Dispose() { }
    }

    private static void CheckControls(string media)
    {
        string PathFor(string key) => Environment.GetEnvironmentVariable(key)!;
        var script = PortablePlaythrough.Read(PathFor(media + "_SCRIPT"));
        using var cancel = new CancellationTokenSource();
        using var audio = new Audio();
        var player = new PlaythroughPlayer { Speed = 0 };
        string? first = null;
        int manual = 0;
        bool returned = false, rewound = false;
        player.Present = (machine, at, label) =>
        {
            if (at < 0 || label == "Seeking") return;
            if (label == "Manual")
            {
                if (++manual == 5) player.TakeControl = false;
                return;
            }
            if (first == null)
            {
                Assert.Equal(1, at);
                first = FeedbackRecording.Hash(machine);
                player.Buttons = 24;
                player.TakeControl = true;
                player.Speed = 1;
            }
            else if (!returned)
            {
                Assert.Equal(2, at);
                Assert.Equal(5, manual);
                Assert.Equal(6, audio.Blocks);
                returned = true;
                player.Seek(100);
            }
            else if (!rewound)
            {
                Assert.Equal(100, at);
                rewound = true;
                player.Seek(0);
            }
            else
            {
                Assert.Equal(1, at);
                Assert.Equal(first, FeedbackRecording.Hash(machine));
                cancel.Cancel();
            }
        };
        Assert.Throws<OperationCanceledException>(() =>
            player.Run(script, PathFor(AutonomousMediaTests.Rom), PathFor(media), cancel.Token, audio));
        Assert.True(rewound);
    }
#endif
}
