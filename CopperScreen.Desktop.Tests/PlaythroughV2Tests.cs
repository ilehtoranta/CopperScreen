using System.Text.Json;

namespace CopperScreen.Tests;

public sealed class PlaythroughV2Tests
{
    private static PlaythroughV2 Example(string disk = FeedbackDriver.Forest)
    {
        var tape = new FeedbackRecording(disk, "", new byte[100], "");
        int[] chapters = Enumerable.Range(0, FeedbackDriver.Stages(disk)).Select(i => i * 3).ToArray();
        return PlaythroughV2.Create(tape, new string('A', 64), chapters,
            [new(0, [new(0, 10)], 5), new(100, [new(0xc7fffe, 2)])], 1);
    }

    [Theory]
    [InlineData(FeedbackDriver.Forest)]
    [InlineData(FeedbackDriver.Islands)]
    public void V2IsIndependentOfLocalStateAndDecodesPhysicalControls(string disk)
    {
        var folder = Directory.CreateTempSubdirectory("neutral-");
        try
        {
            string path = Path.Combine(folder.FullName, "test.copperplay");
            var data = Example(disk);
            data.Import().Save(path);
            string json = File.ReadAllText(path);
            Assert.DoesNotContain("lightweight", json);
            Assert.DoesNotContain("Tape", json);
            Assert.DoesNotContain("Start", json);
            Assert.DoesNotContain("End", json);
            var script = PortablePlaythrough.Read(path);
            Assert.Equal(2, script.Version);
            Assert.Equal(CopperScreenGameLongplay.OpeningMoves(disk), script.Opening);
            Assert.Equal(data.Inputs, script.Tape.Inputs);
            Assert.Equal(data.Chapters, script.Chapters);
            Assert.Equal(5, script.Portable!.Checks[0].MaxWait);
            File.WriteAllText(path, "{\"Version\":1," + json[1..]);
            Assert.Throws<JsonException>(() => PortablePlaythrough.Read(path));
        }
        finally { folder.Delete(true); }
    }

    [Fact]
    public void WaitsInsertOnlyNeutralFieldsAndNeverConsumeAnInput()
    {
        var data = Example() with
        {
            Inputs = [16, 8, 0],
            Checks = [new(0, [new(0, 1)], 1), new(2, [new(0, 5)], 2), new(3, [new(0, 6)])]
        };
        data.ValidateTimeline();
        var input = new List<byte>();
        var observations = new List<int>();
        data.RunTimeline(_ => (ushort)input.Count, (buttons, _) => input.Add(buttons), observations.Add, default);
        Assert.Equal(new byte[] { 0, 16, 8, 0, 0, 0 }, input);
        Assert.Equal(new[] { 0, 1, 2, 3 }, observations);
    }

    [Fact]
    public void MatchingIsImmediateBoundedAndCancellable()
    {
        var check = new FieldCheck(20, [new(0, 1), new(2, 2)], 3);
        int waits = 0;
        check.Match(address => (ushort)(address / 2 + 1), () => waits++, default);
        Assert.Equal(0, waits);
        Assert.Throws<InvalidDataException>(() => check.Match(_ => 1, () => waits++, default));
        Assert.Equal(3, waits);
        using var cancel = new CancellationTokenSource();
        Assert.Throws<OperationCanceledException>(() => check.Match(_ => 0, cancel.Cancel, cancel.Token));
    }

    [Fact]
    public void InvalidTimelineOrUnsafeAddressRejectedBeforeBoot()
    {
        var data = Example();
        FieldCheck start = data.Checks[0], end = data.Checks[1];
        PlaythroughV2[] invalid =
        [
            data with { Version = 1 },
            data with { Machine = data.Machine with { WriteProtected = false } },
            data with { Opening = [new("key.Unknown", 6)] },
            data with { Opening = [new("neutral", int.MaxValue)] },
            data with { Checks = [] },
            data with { Checks = [start, start, end] },
            data with { Checks = [start, end with { MaxWait = 1 }] },
            data with { Checks = [start with { MaxWait = 601 }, end] },
            data with { Checks = [start with { Words = [new(1, 0)] }, end] },
            data with { Checks = [start with { Words = [new(0xdff000, 0)] }, end] },
            data with { Checks = [start with { Words = [new(0, 1), new(0, 2)] }, end] },
            data with { Inputs = [3, .. data.Inputs[1..]] }
        ];
        foreach (var item in invalid) Assert.Throws<InvalidDataException>(() => item.Import());
    }
}
