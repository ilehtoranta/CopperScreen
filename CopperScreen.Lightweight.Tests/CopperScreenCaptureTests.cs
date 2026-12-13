using System.Buffers.Binary;
using System.IO.Compression;
using CopperMod.Amiga.Lightweight;

namespace CopperScreen.Lightweight.Tests;

public sealed class CopperScreenCaptureTests
{
    [Fact]
    public void ScreenshotKeepsNativeChannelsAndRepeatedLines()
    {
        using var buffer = new MemoryStream();
        CopperScreenPng.Encode(buffer, [0x112233, 0xabcdef, 0x112233, 0xabcdef, 0x010203, 0x040506], 2, 3);
        var bytes = buffer.ToArray();
        Assert.Equal(2, BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(16)));
        Assert.Equal(3, BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(20)));
        var length = BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(33));
        using var compressed = new MemoryStream(bytes, 41, length);
        using var deflater = new ZLibStream(compressed, CompressionMode.Decompress);
        Span<byte> data = stackalloc byte[21];
        deflater.ReadExactly(data);
        Assert.True(data.SequenceEqual(new byte[] { 0, 0x11, 0x22, 0x33, 0xab, 0xcd, 0xef, 2, 0, 0, 0, 0, 0, 0, 0, 1, 2, 3, 4, 5, 6 }));
    }

    [Theory]
    [InlineData(LightweightCd32Region.Pal)]
    [InlineData(LightweightCd32Region.Ntsc)]
    public void FieldAndAudioCuesUseAbsoluteMotherboardTime(LightweightCd32Region region)
    {
        using var machine = new LightweightA500Machine(LightweightA500Configuration.CreateCd32(region));
        using var buffer = new MemoryStream();
        const int fields = 1001, rate = 48000;
        var pixels = new int[24 * 16];
        var pcm = new byte[4 * 1024];
        var hz = machine.VideoVBlankHz;
        long samples = 0;
        using (var movie = new CopperScreenMatroska(buffer, 24, 16, rate, hz))
        {
            for (var field = 0; field < fields; field++)
            {
                Array.Fill(pixels, field | 0x900000);
                var end = (long)Math.Floor((field + 1) * rate / hz);
                var frames = checked((int)(end - samples));
                BinaryPrimitives.WriteInt16LittleEndian(pcm, (short)(field + 1));
                BinaryPrimitives.WriteInt16LittleEndian(pcm.AsSpan(2), (short)(-1 - field));
                movie.Write(pixels, 24, 16, pcm.AsSpan(0, frames * 4));
                samples = end;
            }
            Assert.Equal(fields, movie.Count);
        }
        var span = buffer.GetBuffer().AsSpan(0, (int)buffer.Length);
        Assert.True(span.StartsWith(new byte[] { 0x1a, 0x45, 0xdf, 0xa3 }));
        var duration = span.IndexOf(new byte[] { 0x44, 0x89, 0x88 });
        Assert.InRange(Math.Abs(BinaryPrimitives.ReadDoubleBigEndian(span[(duration + 3)..]) / 10000 - samples / 48000d), 0, 0.00005);
        if (Environment.GetEnvironmentVariable("COPPERSCREEN_CAPTURE_PROOF") is { Length: > 0 } dir)
        {
            using var output = File.Open(Path.Combine(dir, $"cue-{region}.mkv"), FileMode.CreateNew, FileAccess.Write);
            output.Write(span);
        }
    }

    [Fact]
    public async Task BackloggedEncoderAndFailedPublicationKeepPriorFilesAndReleaseAllBuffers()
    {
        var dir = Directory.CreateTempSubdirectory("CopperScreen-Capture-");
        try
        {
            var path = Path.Combine(dir.FullName, "test.mkv");
            var duringWrite = new CopperScreenRecording(path, 48000, 50);
            var sound = new float[1920];
            duringWrite.Submit([1], 1, 1, sound);
            await File.WriteAllTextAsync(path, "other file"); // Occupied since the picker opened.
            Assert.Equal(0, await duringWrite.FinishAsync());
            Assert.Contains("capture failed", duringWrite.Error, StringComparison.OrdinalIgnoreCase);
            Assert.Equal("other file", await File.ReadAllTextAsync(path));

            var stalled = new CopperScreenRecording(path, 48000, 50, replace: true);
            var noisy = new int[512 * 512];
            new Random(123).NextBytes(System.Runtime.InteropServices.MemoryMarshal.AsBytes(noisy.AsSpan()));
            for (var i = 0; i < 128 && stalled.Error == null; i++)
                stalled.Submit(noisy, 512, 512, sound);
            Assert.Equal(0, await stalled.FinishAsync());
            Assert.Contains("could not keep up", stalled.Error);
            Assert.Equal("other file", await File.ReadAllTextAsync(path));
            Assert.Single(dir.GetFiles());
            var retry = new CopperScreenRecording(path, 48000, 50, replace: true);
            retry.Submit([2], 1, 1, sound);
            Assert.Equal(1, await retry.FinishAsync());
            Assert.Null(retry.Error);
            Assert.Single(dir.GetFiles());
        }
        finally { dir.Delete(recursive: true); }
    }

    [Fact]
    public async Task EmptyOrFailedCaptureKeepsPreviousFileAndNextRecordingWorks()
    {
        var dir = Directory.CreateTempSubdirectory("CopperScreen-Capture-");
        try
        {
            var path = Path.Combine(dir.FullName, "session.mkv");
            Assert.Throws<NotSupportedException>(() => new CopperScreenRecording(path + ".avi", 48000, 50));
            await File.WriteAllTextAsync(path, "previous");
            var idle = new CopperScreenRecording(path, 48000, 50, replace: true);
            Assert.Equal(0, await idle.FinishAsync());
            Assert.NotNull(idle.Error);
            var rejected = new CopperScreenRecording(path, 48000, 50, replace: true);
            rejected.Submit([1], 0, 1, []);
            Assert.Equal(0, await rejected.FinishAsync());
            Assert.NotNull(rejected.Error);
            Assert.Equal("previous", await File.ReadAllTextAsync(path));
            var movie = new CopperScreenRecording(path, 48000, 50, replace: true);
            for (var i = 0; i < 6; i++) movie.Submit([i, i], 2, 1, new float[1920]);
            Assert.Equal(6, await movie.FinishAsync());
            Assert.Null(movie.Error);
            Assert.Single(dir.GetFiles());
            Assert.True(new FileInfo(path).Length > 6 * 3840);
        }
        finally { dir.Delete(recursive: true); }
    }
}
