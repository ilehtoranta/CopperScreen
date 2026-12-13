using System.Buffers.Binary;
using System.Security.Cryptography;
using PLMpegSharp;
using Xunit;

namespace CopperMod.Amiga.Lightweight.Tests;

// Compare the elementary streams separately from the native player's timing.
// The game resets the device at lead-out with some pictures still buffered.
public sealed class LightweightCd32MpegReferenceTests
{
    private static FileStream Open(string file) =>
        File.OpenRead(Path.Combine(Environment.GetEnvironmentVariable(MpegReferenceFactAttribute.Variable)!, file));

    private static FileStream Stream(string name, string hash)
    {
        var file = Open(name);
        try
        {
            Assert.Equal(hash, Convert.ToHexString(SHA256.HashData(file)));
            file.Position = 0;
            return file;
        }
        catch
        {
            file.Dispose();
            throw;
        }
    }

    [MpegReferenceFact]
    public void EveryVideoPlaneMatchesTheIndependentDecodeAcrossThreeSequences()
    {
        using var encoded = Stream("video.m1v", "EC3CB43382C3BE7A25EE9EED86CCA201A1BD167E43B120C13728EB11EF8AE239");
        using var decoded = Open("video.yuv");
        var chunk = new byte[65536];
        var expected = new byte[352 * 288];
        int pictures = 0, worst = 0;
        long error = 0;
        foreach (var (end, count) in new[] { (11583820, 1963), (20762516, 3518), (24444120, 4142) })
        {
            var bits = DataBuffer.CreateWithCapacity(65536 + 16, encoded.Position);
            var decoder = new VideoDecoder(bits);
            while (true)
            {
                int n = (int)Math.Min(end - encoded.Position, chunk.Length - (int)bits.Remaining);
                if (n != 0)
                {
                    encoded.ReadExactly(chunk.AsSpan(0, n));
                    bits.Write(chunk.AsSpan(0, n));
                }
                if (encoded.Position == end) bits.SignalEnd();
                var frame = decoder.Decode();
                if (frame == null)
                {
                    Assert.True(bits.HasEnded && decoder.Drained);
                    break;
                }
                Assert.Equal((352, 288), (frame.Width, frame.Height));
                pictures++;
                Check(frame.Y.Data);
                Check(frame.CB.Data);
                Check(frame.CR.Data);
            }
            Assert.Equal(count, pictures);
        }
        Assert.Equal(encoded.Length, encoded.Position);
        Assert.Equal(decoded.Length, decoded.Position);
        Assert.InRange(worst, 0, 8);
        Assert.InRange(error / (double)decoded.Length, 0, 0.25);

        void Check(byte[] plane)
        {
            decoded.ReadExactly(expected.AsSpan(0, plane.Length));
            for (int i = 0; i < plane.Length; i++)
            {
                int delta = Math.Abs(plane[i] - expected[i]);
                worst = Math.Max(worst, delta);
                error += delta;
            }
        }
    }

    [MpegReferenceFact]
    public void AllLayerTwoFramesMatchTheStereoReference()
    {
        using var encoded = Stream("sound.mp2", "B1DB6F2F706BCF214C2359FB2971A35C0BB63EEADB0A2A685608670DE23B0CCA");
        using var decoded = Open("sound.s16");
        var bits = DataBuffer.CreateWithCapacity(2048);
        var decoder = new AudioDecoder(bits);
        byte[] frame = new byte[2048], expected = new byte[4 * 1152];
        int worst = 0;
        long error = 0;
        for (int pcm = 0; pcm < 6358; pcm++)
        {
            encoded.ReadExactly(frame.AsSpan(0, 4));
            // The pinned track carries 192 kbit/s MP2 stereo at 44.1 kHz.
            int bytes = 144000 * 192 / 44100 + ((frame[2] >> 1) & 1);
            encoded.ReadExactly(frame.AsSpan(4, bytes - 4));
            bits.ReplaceFrame(frame.AsSpan(0, bytes));
            Assert.True(decoder.Preparse());
            var offsets = (decoder.ProtectedEnd, decoder.AncillaryStart);
            bits.ReplaceFrame(frame.AsSpan(0, bytes));
            var samples = decoder.Decode();
            Assert.NotNull(samples);
            Assert.Equal(offsets, (decoder.ProtectedEnd, decoder.AncillaryStart));
            decoded.ReadExactly(expected);
            for (int i = 0; i < 1152; i++)
            {
                Check(samples.Left[i], 4 * i);
                Check(samples.Right[i], 4 * i + 2);
            }
        }
        Assert.Equal(encoded.Length, encoded.Position);
        Assert.Equal(decoded.Length, decoded.Position);
        Assert.InRange(worst, 0, 16);
        Assert.InRange(error * 2.0 / decoded.Length, 0, 2);

        void Check(float sample, int position)
        {
            int value = Math.Clamp((int)MathF.Round(sample * 32768), -32768, 32767);
            int delta = Math.Abs(value - BinaryPrimitives.ReadInt16LittleEndian(expected.AsSpan(position)));
            worst = Math.Max(worst, delta);
            error += delta;
        }
    }
}

public sealed class MpegReferenceFactAttribute : FactAttribute
{
    internal const string Variable = "COPPERSCREEN_MPEG_REFERENCE";

    public MpegReferenceFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(Variable)))
            Skip = $"Set {Variable} to the directory prepared by verify-cannon-mpeg.py.";
    }
}
