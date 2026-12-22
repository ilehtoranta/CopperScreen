using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace CopperScreen.Tests;

// Check the source signal before a compositor or codec can change it.
public sealed class WolfSignalTests
{
    private sealed class SignalTheoryAttribute : TheoryAttribute
    {
        public SignalTheoryAttribute()
        {
            if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("COPPERSCREEN_WOLF_ADF")) ||
                string.IsNullOrEmpty(Environment.GetEnvironmentVariable("COPPERSCREEN_WOLF_ROM")))
                Skip = "Set COPPERSCREEN_WOLF_ADF and COPPERSCREEN_WOLF_ROM for the native streaming signal check.";
        }
    }

    [SignalTheory]
    [InlineData("default", true)]
    [InlineData("lightweight-a500-ntsc-kickstart13", false)]
    public void NativeBootProducesSequentialFieldsStereoAndButtonEdges(string profile, bool pal)
    {
        var options = CopperScreenStartupOptions.Parse(
            ["--profile", profile, "--floppy-sounds", "off", "--kickstart", Environment.GetEnvironmentVariable("COPPERSCREEN_WOLF_ROM")!,
                Environment.GetEnvironmentVariable("COPPERSCREEN_WOLF_ADF")!], AppContext.BaseDirectory);
        using var session = new CopperScreenLightweightSession(options);
        using var output = Environment.GetEnvironmentVariable("COPPERSCREEN_WOLF_REFERENCE") is { Length: > 0 } dir
            ? new FileStream(Path.Combine(dir, profile + ".mkv"), FileMode.CreateNew) : null;
        using var movie = output == null ? null : new CopperScreenMatroska(output, 320, 240, 48000, session.VideoVBlankHz);
        var pixels = new int[320 * 240];
        bool White(int band) => (session.Framebuffer[(65 + 10 * band) * 2 * session.Width + session.Width / 2] & 255) > 128;
        var reference = new List<Field>();
        var audio = new float[session.AudioFramesPerAppFrame(session.AudioSampleRate) * 2];
        int previous = -1, seen = 0, tones = 0, bootFields = 0;
        for (int i = 0; i < 1200 && seen < 260; i++)
        {
            bool mouse = seen is >= 30 and < 44, fire = seen is >= 76 and < 96;
            SetButtons(session, seen);
            session.RenderNextFrame(session.Framebuffer);
            Assert.Null(session.FaultMessage);
            if (seen == 0 && !(White(0) && !White(1) && !White(14) && White(15)))
            {
                bootFields++;
                continue;
            }
            Assert.Equal(pal, session.PresentationGeometry.IsPal);
            int id = 0;
            for (int bit = 0; bit < 8; bit++)
                if (White(bit + 2)) id |= 1 << bit;
            if (seen > 0) Assert.Equal((previous + 1) & 255, id);
            previous = id;
            Assert.Equal((int.PopCount(id) & 1) != 0, White(10));
            Assert.Equal(mouse, White(11));
            Assert.Equal(fire, White(12));
            Assert.Equal(id % 64 < 5, White(13));
            if (movie != null)
            {
                for (int y = 0; y < 240; y++)
                    session.Framebuffer.AsSpan(y * 2 * session.Width + session.Width / 2 - 160, 320)
                        .CopyTo(pixels.AsSpan(y * 320));
                movie.Write(pixels, 320, 240, MemoryMarshal.AsBytes(session.Machine.AudioSamples.Span));
            }
            if (id % 64 == 2)
            {
                var samples = session.Machine.AudioSamples.Span;
                long left = 0, right = 0;
                for (int n = 0; n < samples.Length; n += 2)
                {
                    left += Math.Abs((int)samples[n]);
                    right += Math.Abs((int)samples[n + 1]);
                }
                Assert.True((id & 64) == 0 ? left > right : right > left, $"Field {id}, L {left}, R {right}");
                tones++;
            }
            int pairs = session.RenderAudio(audio, session.AudioSampleRate, 2);
            reference.Add(Capture(session, audio.AsSpan(0, pairs * 2)));
            seen++;
        }
        Assert.Equal(260, seen);
        Assert.True(tones >= 4);

        // Repeat the same inputs through the real owner with no UI draining video.
        // Keep the comparison on the test side of the existing Submit boundary.
        var (reserve, latest) = CopperScreenRuntime.ResolveWolfOutput(options, "4", "1");
        Assert.Equal((4, true), (reserve, latest));
        var replay = new CopperScreenLightweightSession(options);
        using var sink = new ReplaySink(replay, reserve, reference.Count);
        using var runtime = CopperScreenRuntime.CreateForTests(replay, sink, latestFrameOnly: latest);
        for (int i = 0; i < bootFields; i++)
        {
            SetButtons(replay, 0);
            replay.RenderNextFrame(replay.Framebuffer);
        }
        SetButtons(replay, 0);
        runtime.Start();
        Assert.True(sink.Done.Wait(TimeSpan.FromSeconds(60)), "Streaming replay stalled.");
        runtime.Stop();
        Assert.Null(runtime.CurrentState.FaultMessage);
        Assert.Equal(0, runtime.CurrentState.AudioSubmitFailures);
        Assert.Equal(reference, sink.Fields);
        long last = 0;
        using var visible = runtime.TryAcquireNextPresentationFrame(ref last);
        Assert.NotNull(visible);
        Assert.Equal(reference[^1].Pixels, PixelHash(visible.Framebuffer));
        Assert.False(runtime.HasPendingPresentationFrames);
    }

    private static void SetButtons(CopperScreenLightweightSession session, int field)
    {
        session.SetMouseButtons(field is >= 30 and < 44, false);
        session.SetJoystickPort(1, false, false, false, false, field is >= 76 and < 96, false);
    }

    private sealed record Field(long Cycle, string Pixels, int SampleCount, string Audio);
    private static string PixelHash(int[] pixels)
        => Convert.ToHexString(SHA256.HashData(MemoryMarshal.AsBytes(pixels.AsSpan())));
    private static Field Capture(CopperScreenLightweightSession session, ReadOnlySpan<float> samples)
        => new(session.Machine.Cycle, PixelHash(session.Framebuffer), samples.Length,
            Convert.ToHexString(SHA256.HashData(MemoryMarshal.AsBytes(samples))));

    // Simulate one completed slot of demand after each full refill. All guest
    // access, including the next field's inputs, stays on the runtime owner.
    private sealed class ReplaySink(CopperScreenLightweightSession session, int capacity, int count) : ICopperScreenAudioOutput
    {
        public readonly ManualResetEventSlim Done = new();
        public readonly List<Field> Fields = [];
        public int BufferCapacity => capacity;
        public int QueuedBufferCount => Fields.Count == count ? capacity : Math.Min(Fields.Count, capacity - 1);
        public bool Submit(ReadOnlySpan<float> samples)
        {
            Fields.Add(Capture(session, samples));
            if (Fields.Count == count) Done.Set();
            else SetButtons(session, Fields.Count);
            return true;
        }
        public void Dispose() => Done.Dispose();
    }
}
