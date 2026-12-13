// Copyright (C) 2026 Ilkka Lehtoranta. SPDX-License-Identifier: MIT
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using CopperMod.Amiga.Lightweight;

namespace CopperScreen.Lightweight.Tests;

// A self-authored test disc has regular white flashes and 997 Hz audio pulses.
// The separate PyAV verifier compares every decoded picture and sample to
// guest output collected on the owner's existing audio submission boundary.
public sealed class NativeRecordingTests
{
    private sealed class NativeRecordingFactAttribute : FactAttribute
    {
        public NativeRecordingFactAttribute()
        {
            foreach (var name in new[] { "CD32_ROM_DIR", "FMV_VCD", "FMV_VCD_NTSC", "CAPTURE_PROOF" })
                if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("COPPERSCREEN_" + name)))
                {
                    Skip = $"Set COPPERSCREEN_{name} to capture both Video CD test patterns.";
                    return;
                }
        }
    }

    [NativeRecordingFact]
    public async Task RecordPlayerAtSixtyDisplayTicksPerSecond()
    {
        static string Input(string key) => Environment.GetEnvironmentVariable("COPPERSCREEN_" + key)!;
        var index = CopperScreenRomLibrary.Scan(Input("CD32_ROM_DIR"));
        string Rom(CopperScreenRomKind kind) => index.Images.First(x => x.Kind == kind).Path;
        var directory = Directory.CreateDirectory(Input("CAPTURE_PROOF")).FullName;
        Assert.Empty(Directory.EnumerateFileSystemEntries(directory, "live-*"));
        var timeout = TimeSpan.FromSeconds(15);
        foreach (var region in new[] { LightweightCd32Region.Pal, LightweightCd32Region.Ntsc })
        {
            var pal = region == LightweightCd32Region.Pal;
            var launch = new CopperScreenCd32Launch(Rom(CopperScreenRomKind.Cd32), Rom(CopperScreenRomKind.Cd32Extended),
                Input(pal ? "FMV_VCD" : "FMV_VCD_NTSC"), region, 0, Rom(CopperScreenRomKind.Fmv));
            var output = Path.Combine(directory, $"live-{region}");
            await using var manifest = new StreamWriter(File.Open(output + ".txt", FileMode.CreateNew, FileAccess.Write));
            var session = new CopperScreenLightweightSession(launch, CopperScreenStartupOptions.Parse([], AppContext.BaseDirectory).Input,
                AppContext.BaseDirectory, output + ".nvr");
            using var audio = new Demand(session);
            using var runtime = CopperScreenRuntime.CreateForTests(session, audio);
            string? recordingFailure = null;
            runtime.RecordingFailed += (_, reason) => Volatile.Write(ref recordingFailure, reason);
            for (var i = 0; i < (pal ? 700 : 820); i++)
                session.RenderNextFrame(session.Framebuffer);
            runtime.Start(paused: true);
            var start = await runtime.StartRecordingAsync(output + ".mkv").WaitAsync(timeout);
            Assert.True(start.Success, start.Message);
            Assert.True((await runtime.TogglePausedAsync().WaitAsync(timeout)).Success);

            // One logical 60 Hz presentation tick consumes 800 stereo pairs.
            // Suppress five presentations in each second to force skipped frames.
            long last = -1;
            var presented = 0;
            for (var tick = 0; tick < 180; tick++)
            {
                if (tick == 90)
                {
                    Assert.True((await runtime.TogglePausedAsync().WaitAsync(timeout)).State.IsPaused);
                    Assert.True(runtime.Recording, Volatile.Read(ref recordingFailure));
                    Assert.False((await runtime.TogglePausedAsync().WaitAsync(timeout)).State.IsPaused);
                }
                if (audio.Pairs < (tick + 1) * 800) audio.RequestOne(timeout);
                if (tick % 60 is >= 30 and < 35) continue;
                using var frame = runtime.TryAcquireNextPresentationFrame(ref last);
                if (frame != null) presented++;
            }
            Assert.True((await runtime.TogglePausedAsync().WaitAsync(timeout)).State.IsPaused);
            var stop = await runtime.StopRecordingAsync().WaitAsync(timeout);
            Assert.True(stop.Success, (Volatile.Read(ref recordingFailure) ?? stop.Message) + $" At field {audio.Fields.Count}.");
            Assert.InRange(audio.Pairs, 144000, 145024);
            Assert.InRange(presented, 1, audio.Fields.Count - 1);
            Assert.Null(runtime.CurrentState.FaultMessage);
            var screenshot = await runtime.SaveScreenshotAsync(output + ".png").WaitAsync(timeout);
            Assert.True(screenshot.Success, screenshot.Message);
            foreach (var row in audio.Fields) await manifest.WriteLineAsync(row);
        }
    }

    private sealed class Demand(CopperScreenLightweightSession session) : ICopperScreenAudioOutput
    {
        private readonly AutoResetEvent _available = new(false);
        private readonly AutoResetEvent _done = new(false);
        private volatile bool _requested;
        private byte[] _rgb = [];
        public readonly List<string> Fields = [];
        public int Pairs;
        public int QueuedBufferCount => CopperScreenRuntime.AudioOutputBufferCount - (_requested ? 1 : 0);
        public WaitHandle BufferAvailable => _available;

        public void RequestOne(TimeSpan timeout)
        {
            _requested = true;
            _available.Set();
            Assert.True(_done.WaitOne(timeout), "Runtime did not submit the requested field.");
        }

        public bool Submit(ReadOnlySpan<float> samples)
        {
            var pcm = session.Machine.AudioSamples.Span;
            // The desktop treats its buffer as opaque. The upper byte
            // also carries chipset information and is not a PNG channel.
            var pixels = session.Framebuffer;
            if (_rgb.Length != 3 * pixels.Length) _rgb = new byte[3 * pixels.Length];
            for (int i = 0, offset = 0; i < pixels.Length; i++)
            {
                _rgb[offset++] = (byte)(pixels[i] >> 16);
                _rgb[offset++] = (byte)(pixels[i] >> 8);
                _rgb[offset++] = (byte)pixels[i];
            }
            var imageHash = Convert.ToHexString(SHA256.HashData(_rgb));
            var audioHash = Convert.ToHexString(SHA256.HashData(MemoryMarshal.AsBytes(pcm)));
            Fields.Add($"{session.Width} {session.Height} {pcm.Length / 2} {imageHash} {audioHash}");
            Pairs += samples.Length / 2;
            _requested = false;
            _done.Set();
            return true;
        }

        public void Dispose()
        {
            _available.Dispose();
            _done.Dispose();
        }
    }
}
