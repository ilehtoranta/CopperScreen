using System.IO.Compression;
using CopperMod.Amiga.Lightweight;
using static CopperScreen.FeedbackDriver;

namespace CopperScreen.Tests;

public sealed class AutonomousLongplayTests
{
    private static readonly string Start = new('1', 64);
    private static readonly string End = new('2', 64);

    [Theory]
    [InlineData(Islands, 2844, "Space,F1")]
    [InlineData(Forest, 6397, "fire,fire,fire")]
    public void OpeningIsAnOrdinaryShortManualJournal(string edition, int fields, string buttons)
    {
        var actions = CopperScreenGameLongplay.OpeningMoves(edition);
        Assert.All(actions, a => Assert.True(GameLongplayAction.Valid(a)));
        Assert.True(actions.Count <= CopperScreenGameLongplay.MaxSteps);
        Assert.Equal(fields, actions.Sum(a => a.Duration));
        Assert.Equal(buttons, string.Join(",", actions.Where(a => a.Kind != "wait").Select(a => a.Control)));
        Assert.Equal("wait", actions[^1].Kind);
    }

    [Fact]
    public void UnknownGuestRetainsItsManualControlsAndDoesNotAdvance()
    {
        var machine = new LightweightA500Machine(new());
        using var game = new CopperScreenGameLongplay(machine, "", LongplayLimits.Default);
        Assert.Null(game.FeedbackEdition);
        Assert.False(game.CanPrepareFeedback);
        Assert.False(game.AtFeedbackStart);
        Assert.Throws<InvalidOperationException>(() => game.PrepareFeedback(null, default));
        Assert.Throws<OperationCanceledException>(() => game.PrepareFeedback(null, new(true)));
        Assert.Throws<InvalidOperationException>(() => game.WatchFeedback(null, default));
        Assert.Throws<NotSupportedException>(() => CopperScreenGameLongplay.OpeningMoves(Start));
        Assert.Equal(0, machine.CompletedFrames);
        Assert.Null(game.Feedback);
        Assert.Null(game.Budget.State);
        game.Apply(new("wait", "", 4));
        Assert.Equal(5, game.Fields);
    }

    [Theory]
    [InlineData(454, 313)]
    [InlineData(908, 263)]
    public void ThePalPreviewRejectsOtherDisplayProfiles(int width, int height)
    {
        using var machine = new LightweightA500Machine(new()
        {
            FramebufferWidth = width, FramebufferHeight = height, NtscFloppy = height == 263,
            AgnusModel = height == 263 ? LightweightAgnusModel.Mos8372A : LightweightAgnusModel.Mos8371
        });
        Assert.False(FeedbackView.SupportsScreen(machine));
        Assert.Throws<InvalidDataException>(() => FeedbackView.CopyScreen(machine, []));
    }

    [Fact]
    public void TheDisplayDropsOldUpdatesWithoutSharingTheWorkerBuffer()
    {
        using var machine = new LightweightA500Machine(new() { FramebufferWidth = 908 });
        Assert.True(FeedbackView.SupportsScreen(machine));
        machine.ExecuteFrame();
        var view = new FeedbackView(Islands, new LongplayBudget());
        var display = new int[FeedbackView.Width * FeedbackView.Height];
        var original = display;
        view.OpeningFrame(machine, 1, 4);
        var opening = Assert.IsType<FeedbackFrame>(view.TakeLatest(ref display, out bool picture));
        Assert.True(picture);
        Assert.NotSame(original, display);
        Assert.Equal(25, opening.Percent);
        var expected = new int[display.Length];
        FeedbackView.CopyScreen(machine, expected);
        Assert.Equal(expected, display);

        var video = new int[FeedbackView.Width * FeedbackView.VideoHeight];
        FeedbackView.CopyScreen(machine, video, doubleLines: true);
        Assert.InRange((double)FeedbackView.VideoDisplayWidth / FeedbackView.VideoHeight, 1.333, 1.335);
        for (int y = 0; y < FeedbackView.VideoHeight; y++)
            Assert.True(display.AsSpan(y / 2 * FeedbackView.Width, FeedbackView.Width)
                .SequenceEqual(video.AsSpan(y * FeedbackView.Width, FeedbackView.Width)));

        view.BeginPlay(2);
        view.Notice("guardian", 100, 240, machine);
        view.Notice("Waiting for Luna", 101, 245, null);
        var current = Assert.IsType<FeedbackFrame>(view.TakeLatest(ref display, out picture));
        Assert.True(picture);
        Assert.Same(original, display);
        Assert.Contains("Waiting for GPT-6 Luna", current.Detail);
        Assert.Equal(2, current.Verified);
        Assert.Equal(101, current.Fields);
        Assert.Equal(245, current.Simulated);
        Assert.Null(view.TakeLatest(ref display, out picture));
        Assert.False(picture);
        Assert.Same(original, display);

        view.BeginReplay(500, 2);
        view.ReplayFrame(machine, 490, 3, default);
        var checking = Assert.IsType<FeedbackFrame>(view.TakeLatest(ref display, out _));
        Assert.Contains("Round 3 of 28", checking.Detail);
        Assert.Equal(2, checking.Verified);
    }

    [Fact]
    public void APrivateCopyCanRetryOneDecoderFailureWithoutChangingTheOrigin()
    {
        using var machine = new LightweightA500Machine(new() { FramebufferWidth = 908, RtcEnabled = false });
        machine.ExecuteFrame();
        var bytes = FeedbackRecording.Snapshot(machine);
        using var interrupted = new InterruptedCopy(bytes, 1);
        using var restored = FeedbackRecording.OpenCopy(machine, interrupted);
        Assert.Equal(1, interrupted.Failures);
        Assert.Equal(FeedbackRecording.Hash(machine), FeedbackRecording.Hash(restored));

        using var persistent = new InterruptedCopy(bytes, 3);
        Assert.Throws<InvalidDataException>(() => FeedbackRecording.OpenCopy(machine, persistent));
        Assert.Equal(2, persistent.Failures);
        Assert.Equal(bytes, FeedbackRecording.Snapshot(machine));
    }

    private sealed class InterruptedCopy(byte[] snapshot, int fail) : MemoryStream(snapshot, writable: false)
    {
        internal int Failures { get; private set; }

        public override int Read(Span<byte> buffer)
        {
            if (Failures >= fail) return base.Read(buffer);
            Failures++;
            Position++;
            // Exercise the runtime decoder's actual exception, independent
            // of the UI language. The original game bytes remain intact.
            using var invalid = new MemoryStream([255, 255, 255, 255, 255, 255, 255, 255]);
            using var decoder = new BrotliStream(invalid, CompressionMode.Decompress);
            return decoder.Read(buffer);
        }
    }

    [Fact]
    public void EveryIncrementIsBoundToTheAcceptedPrefixAndBothMachineStates()
    {
        var previous = new FeedbackRecording(Islands, Start, [16, 5, 0], End);
        var next = new FeedbackRecording(Islands, Start, [16, 5, 0, 20, 0], new('3', 64));
        var section = next.Since(previous);
        Assert.Equal(End, section.Start);
        Assert.Equal(next.End, section.End);
        Assert.Equal(new byte[] { 20, 0 }, section.Inputs);
        Assert.Throws<InvalidDataException>(() => next.Since(previous with { Edition = Forest }));
        Assert.Throws<InvalidDataException>(() => next.Since(previous with { Start = End }));
        Assert.Throws<InvalidDataException>(() => next.Since(previous with { Inputs = [16, 4, 0] }));
        Assert.Throws<InvalidDataException>(() => next.Since(next));
        Assert.Throws<InvalidDataException>(() => previous.Since(next));
        Assert.Throws<InvalidDataException>(() => next.Since(previous with { Inputs = [] }));
        Assert.Equal(next.Inputs, next.Since(new(Islands, Start, [], Start)).Inputs);
    }

    private static GameLongplayJournal Journal(FeedbackRecording tape) => new("", "", "", "", null, null,
        Start, [], 28, 3m, 0, 0, Reasoning: new(Experiment: Guid.NewGuid(), Revision: 1,
            SpendingUsd: .10m, PricingModel: Model)) { Feedback = tape };

    [Fact]
    public void AnOlderCheckpointVersionCannotSilentlyDropTheAutonomousRecording()
    {
        var folder = Directory.CreateTempSubdirectory("feedback-journal-");
        try
        {
            string path = Path.Combine(folder.FullName, "private.game-longplay");
            var tape = new FeedbackRecording(Forest, Start, new byte[FeedbackRecording.MaxFields], End);
            tape.Inputs[^1] = 24;
            var journal = Journal(tape);
            GameLongplayCheckpoint.Write(path, [1], journal, new Dictionary<string, byte[]>(), false);
            var loaded = GameLongplayCheckpoint.Read(path).Journal;
            Assert.Equal(tape.Inputs, loaded.Feedback!.Inputs);
            Assert.Equal(journal.Reasoning, loaded.Reasoning);
            var data = File.ReadAllBytes(path);
            Assert.Equal(3, BitConverter.ToInt32(data));
            data[0] = 2;
            File.WriteAllBytes(path, data);
            Assert.Throws<InvalidDataException>(() => GameLongplayCheckpoint.Read(path));

            var old = journal with { Feedback = null, Reasoning = null };
            GameLongplayCheckpoint.Write(path, [1], old, new Dictionary<string, byte[]>(), true);
            data = File.ReadAllBytes(path);
            Assert.Equal(2, BitConverter.ToInt32(data));
            Assert.Null(GameLongplayCheckpoint.Read(path).Journal.Feedback);
            data[0] = 3;
            File.WriteAllBytes(path, data);
            Assert.Throws<InvalidDataException>(() => GameLongplayCheckpoint.Read(path));
        }
        finally { folder.Delete(true); }
    }

    [Fact]
    public void ACheckpointRequiresAnIsolatedLunaGrantAndAVerifiableOpening()
    {
        var folder = Directory.CreateTempSubdirectory("feedback-grant-");
        try
        {
            string path = Path.Combine(folder.FullName, "private.game-longplay");
            var tape = new FeedbackRecording(Forest, Start, [], Start);
            var journal = Journal(tape);
            void Write(GameLongplayJournal next) => GameLongplayCheckpoint.Write(path, [1], next, new Dictionary<string, byte[]>(), true);
            Write(journal);
            Assert.Empty(GameLongplayCheckpoint.Read(path).Journal.Feedback!.Inputs);
            var state = journal.Reasoning!;
            foreach (var invalid in new[] {
                journal with { Feedback = tape with { Edition = Start } },
                journal with { Feedback = tape with { End = End } },
                journal with { Feedback = tape with { Inputs = [3] } },
                journal with { Reasoning = null },
                journal with { Reasoning = state with { PricingModel = null } },
                journal with { Reasoning = state with { Experiment = Guid.Empty } },
                journal with { Reasoning = state with { Revision = 0 } },
                journal with { Reasoning = state with { SpendingUsd = 2m }, BudgetUsd = 1m },
                journal with { Practice = true },
                journal with { Learning = End },
                journal with { Direct = [new("hold", "", 5)] }
            }) Assert.Throws<InvalidDataException>(() => Write(invalid));
            Assert.Empty(GameLongplayCheckpoint.Read(path).Journal.Feedback!.Inputs);
        }
        finally { folder.Delete(true); }
    }
}
