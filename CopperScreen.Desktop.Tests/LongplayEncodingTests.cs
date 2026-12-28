using System.Buffers.Binary;
using System.Text;

namespace CopperScreen.Tests;

public sealed class LongplayEncodingTests
{
    private static readonly LongplayVideoInfo Info = new("Rainbow Islands", "Amiga", 64, "GPT-6 Luna", new());
    private static readonly LongplayVideoExport Settings = new(new(TitleSeconds: 1, StatisticsSeconds: 1));

    [Fact]
    public void FullSequenceUsesThePreparedBootOnlyForKnownMenuTimings()
    {
        string lotus = FeedbackDriver.Forest, rainbow = FeedbackDriver.Islands;
        var moves = CopperScreenGameLongplay.OpeningMoves(lotus);
        var recording = LongplaySequence.Suggested(lotus, moves);
        Assert.Equal(4217, recording.Skip);
        Assert.Equal(4415, recording.TitleAt);
        Assert.Equal(8454, recording.TitleFields);
        Assert.Equal(6397 - 4217 + 8454 + 109559 + 6528 + 625, recording.Length(6397, 109559));
        var other = LongplaySequence.Suggested(rainbow, CopperScreenGameLongplay.OpeningMoves(rainbow));
        Assert.Equal(0, other.Skip);
        Assert.Equal(1822, other.TitleAt);
        Assert.Equal(1100, other.TitleFields);
        Assert.True(recording.LotusScores);
        Assert.False(other.LotusScores);
        Assert.Equal(2620, other.EndingFields);
        Assert.Equal(new LongplaySequence(0, 0, 0, 6528, true), LongplaySequence.Suggested(lotus, moves.Skip(1)));
        Assert.Throws<InvalidDataException>(() => (recording with { Skip = 4415 }).Length(6397, 10));
        Assert.Throws<InvalidDataException>(() => (recording with { EndingFields = -1 }).Length(6397, 10));
        Assert.Throws<InvalidDataException>(() => recording.Length(4415, 10));
        var tape = new FeedbackRecording(lotus, new('1', 64), [1, 0], new('2', 64));
        Assert.NotEqual(LongplayEncoding.Identity(tape, Settings, Info, 50, recording),
            LongplayEncoding.Identity(tape, Settings, Info, 50, recording with { EndingFields = 0 }));
    }

    [Fact]
    public void ExtendedFootageDoesNotInflateVerifiedPlayTime()
    {
        static byte[] LastCard(bool extended)
        {
            using var output = new MemoryStream();
            using (var movie = new LongplayVideo(output, 640, 400, 50, Settings, Info, default))
            {
                if (extended) movie.Write(Audio(961));
                long start = movie.Samples;
                movie.Write(Audio(962));
                long duration = movie.Samples - start;
                if (extended) movie.Write(Audio(961));
                movie.Finish(28, movie.Fields, duration);
            }
            var data = output.ToArray().AsSpan();
            int last = data.LastIndexOf(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
            return data.Slice(last, data[last..].IndexOf("IEND"u8)).ToArray();
        }
        Assert.Equal(LastCard(false), LastCard(true));
    }

    [Fact]
    public void IdentityChangesWithInputsPresentationAndClock()
    {
        var tape = new FeedbackRecording(FeedbackDriver.Forest, new('1', 64), [1, 0], new('2', 64));
        string key = LongplayEncoding.Identity(tape, Settings, Info, 50);
        Assert.NotEqual(key, LongplayEncoding.Identity(tape with { Inputs = [0, 0] }, Settings, Info, 50));
        Assert.NotEqual(key, LongplayEncoding.Identity(tape, Settings with { Title = "Public title" }, Info, 50));
        Assert.NotEqual(key, LongplayEncoding.Identity(tape, Settings, Info, 49.92));
        Assert.NotEqual(key, LongplayEncoding.Identity(tape, Settings, Info with { Requests = 1 }, 50));
        Assert.Equal("Course 8 - Storm", FeedbackView.Chapter(FeedbackDriver.Forest, 8));
        Assert.Equal("Island 7 - Round 28", FeedbackView.Chapter(FeedbackDriver.Islands, 28));
    }

    [Fact]
    public void OnlyIntactClosedBlocksSurviveCancellation()
    {
        var folder = Directory.CreateTempSubdirectory("longplay-encoding-");
        try
        {
            using var cancel = new CancellationTokenSource();
            using (var job = new LongplayEncoding(folder.FullName, "test", cancel.Token))
            {
                Assert.Throws<IOException>(() => new LongplayEncoding(folder.FullName, "test", default));
                Assert.Throws<OperationCanceledException>(() => Render(job, cancel));
            }
            Assert.Empty(folder.GetFiles("*.mkv"));
            using (var job = new LongplayEncoding(folder.FullName, "test", default))
            {
                File.WriteAllBytes(job.Item("pictures-0000.bin"), [1, 2]);
                Render(job, null);
                Assert.Equal(1000, job.Reused);
            }
            string destination = Path.Combine(folder.FullName, "movie");
            using (var job = new LongplayEncoding(folder.FullName, "test", default))
            {
                var cuts = job.Master(2002, _ => throw new InvalidOperationException("Replayed a finished master."));
                Assert.Equal(2, cuts.Length);
                Assert.Equal(new LongplayEncoding.Cut(1500, 300000), cuts[1]);
                job.Publish(destination, 2002, cuts.Length, false);
            }
            Assert.Empty(folder.GetDirectories());
            using (var fresh = new LongplayEncoding(folder.FullName, "fresh", default))
            {
                Render(fresh, null);
                Assert.Equal(File.ReadAllBytes(destination + ".mkv"), File.ReadAllBytes(fresh.Item("master.mkv")));
            }
        }
        finally { folder.Delete(true); }

        static void Render(LongplayEncoding job, CancellationTokenSource? cancel) => job.Master(2002, stream =>
        {
            using var movie = new CopperScreenMatroska(stream, 4, 4, 48000, 50, encoding: job);
            movie.Chapter("Opening");
            var audio = new byte[3840];
            var pixels = new int[16];
            for (int i = 0; i < 2002; i++)
            {
                pixels[0] = i;
                audio[1] = (byte)i;
                if (i == 2001) cancel?.Cancel();
                movie.Write(pixels, 4, 4, audio);
            }
        });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ChaptersUseAudioPositionsAndOnlyEnabledCards(bool cards)
    {
        var folder = Directory.CreateTempSubdirectory("longplay-chapters-");
        try
        {
            using var job = new LongplayEncoding(folder.FullName, "chapters", default);
            var cuts = Sample(job, cards);
            var bytes = File.ReadAllBytes(job.Item("master.mkv"));
            string data = Encoding.ASCII.GetString(bytes);
            Assert.Equal(cards, data.Contains("Replay verified"));
            Assert.Equal(cards, data.Contains("Title"));
            Assert.Contains("Island 1 - Round 1", data);
            Assert.Contains("Ending", data);
            Assert.Equal(cards ? 4 : 2, cuts.Length);
            Assert.Equal(cards ? 10000 : 0, cuts[cards ? 1 : 0].Ticks);
            Assert.Equal((cards ? 10000 : 0) + 401, cuts[cards ? 2 : 1].Ticks);
            int label = data.IndexOf("Ending", StringComparison.Ordinal);
            int time = bytes.AsSpan(0, label).LastIndexOf(new byte[] { 0x91, 0x88 });
            Assert.Equal((cards ? 1_000_000_000 : 0) + 40_062_500, BinaryPrimitives.ReadInt64BigEndian(bytes.AsSpan(time + 2)));
            Assert.True(bytes.AsSpan().IndexOf(Audio(962)) > 0);
        }
        finally { folder.Delete(true); }
    }

    private static byte[] Audio(int samples) => Enumerable.Range(0, samples * 4).Select(n => (byte)(n + samples)).ToArray();

    private static LongplayEncoding.Cut[] Sample(LongplayEncoding job, bool cards) => job.Master(4, stream =>
    {
        var video = Settings with { Options = Settings.Options with { TitleCard = cards, Statistics = cards } };
        using var movie = new LongplayVideo(stream, 640, 400, 49.92, video, Info, default, encoding: job);
        movie.Chapter("Island 1 - Round 1");
        movie.Write(Audio(961));
        movie.Write(Audio(962));
        movie.Chapter("Ending");
        movie.Write(Audio(961));
        movie.Write(Audio(961));
        movie.Finish(28, 4);
    });

    public sealed class EncoderFactAttribute : FactAttribute
    {
        public EncoderFactAttribute()
        {
            if (!File.Exists(Environment.GetEnvironmentVariable("COPPERSCREEN_FFMPEG")))
                Skip = "Set COPPERSCREEN_FFMPEG to run the local MP4 integration test.";
        }
    }

    [EncoderFact]
    public void InterruptedMp4ResumesWithoutRenderingTheMasterOrFinishedVideoAgain()
    {
        var folder = Directory.CreateTempSubdirectory("longplay mp4 ");
        try
        {
            string encoder = LongplayMp4.FindEncoder();
            using var cancel = new CancellationTokenSource();
            using (var job = new LongplayEncoding(folder.FullName, "test", cancel.Token))
            {
                var cuts = Sample(job, true);
                Assert.Throws<OperationCanceledException>(() => LongplayMp4.Encode(encoder, job, cuts,
                    (_, percent) => { if (percent > 0) cancel.Cancel(); }, cancel.Token));
            }
            using (var job = new LongplayEncoding(folder.FullName, "test", default))
            {
                var cuts = job.Master(4, _ => throw new InvalidOperationException());
                Assert.True(job.Complete(LongplayEncoding.Part(0)));
                LongplayMp4.Encode(encoder, job, cuts, (_, percent) => Assert.True(percent > 0), default);
                job.Publish(Path.Combine(folder.FullName, "done"), 4, cuts.Length, true);
            }
            Assert.Empty(folder.GetDirectories());
            var data = Encoding.ASCII.GetString(File.ReadAllBytes(Path.Combine(folder.FullName, "done.mp4")));
            foreach (string label in new[] { "avc1", "mp4a", "Title", "Island 1 - Round 1", "Ending", "Replay verified" })
                Assert.Contains(label, data);
        }
        finally { folder.Delete(true); }
    }
}
