using CopperMod.Amiga.Lightweight;
using static CopperScreen.FeedbackRecording;

namespace CopperScreen.Tests;

public sealed class FeedbackRecordingTests
{
    private static readonly string Edition = new('A', 64);

    [Fact]
    public void ReadAndReplayBindInputsToBothFullStatesAndMedia()
    {
        var folder = Directory.CreateTempSubdirectory("feedback-");
        try
        {
            string path = Path.Combine(folder.FullName, "route.json");
            using var seed = new LightweightA500Machine(new());
            string start = Hash(seed);
            using var driver = Fork(seed, Snapshot(seed));
            byte[] inputs = [0, 25, 16, 6, 0];
            foreach (byte value in inputs) Apply(driver, value);
            var expected = new FeedbackRecording(Edition, start, inputs, Hash(driver));
            expected.Write(path);
            Assert.Throws<InvalidDataException>(() => Read(path, new string('B', 64), start));
            Assert.Throws<InvalidDataException>(() => Read(path, Edition, expected.End));
            var actual = Read(path, Edition, start);
            Assert.Equal(inputs, actual.Inputs);
            Assert.Throws<InvalidDataException>(() => actual.Replay(driver, default));
            using var wrong = Fork(seed, Snapshot(seed));
            Assert.Throws<InvalidDataException>(() => (actual with { End = start }).Replay(wrong, default));
            Assert.Equal(start, Hash(seed));
            actual.Replay(seed, default);
            Assert.Equal(expected.End, Hash(seed));
        }
        finally { folder.Delete(true); }
    }

    [Theory]
    [InlineData(3)]
    [InlineData(12)]
    [InlineData(31)]
    [InlineData(32)]
    [InlineData(255)]
    public void InvalidButtonsAnywhereRejectBeforeRunning(int invalid)
    {
        using var machine = new LightweightA500Machine(new());
        string start = Hash(machine);
        var recording = new FeedbackRecording(Edition, start, [16, (byte)invalid], start);
        Assert.Throws<InvalidDataException>(() => recording.Replay(machine, default));
        Assert.Equal(start, Hash(machine));
    }

    [Fact]
    public void EmptyOversizedAndCancelledRecordingsDoNotAdvance()
    {
        using var guest = new LightweightA500Machine(new());
        string start = Hash(guest);
        var recording = new FeedbackRecording(Edition, start, [], start);
        Assert.Throws<InvalidDataException>(() => recording.Replay(guest, default));
        Assert.Throws<InvalidDataException>(() =>
            (recording with { Inputs = new byte[MaxFields + 1] }).Replay(guest, default));
        Assert.Throws<OperationCanceledException>(() =>
            (recording with { Inputs = [0] }).Replay(guest, new CancellationToken(true)));
        Assert.Equal(start, Hash(guest));
    }
}
