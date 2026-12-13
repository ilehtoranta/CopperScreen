using System.Runtime.InteropServices;
using System.Security.Cryptography;
using CopperMod.Amiga.Lightweight;

internal static class SignalProbe
{
    // One record after every completed field. Full hashes include blanking and
    // both audio channels. Additional samples identify the authored flash/tone.
    internal static void Report(LightweightA500Machine machine)
    {
        var pixels = machine.Framebuffer.Span;
        var samples = machine.AudioSamples.Span;
        int height = machine.FramebufferHeight, width = machine.FramebufferWidth;
        int bright = 0, sampled = 0;
        for (int y = height / 5; y < 4 * height / 5; y += 7)
        {
            for (int x = width / 3; x < 5 * width / 6; x += 13)
            {
                var rgb = pixels[y * width + x];
                if ((rgb & 255) > 226 && ((rgb >> 8) & 255) > 226 && ((rgb >> 16) & 255) > 226) bright++;
                sampled++;
            }
        }
        int first = -1, peak = 0;
        long energy = 0;
        for (int i = 0; i < samples.Length; i++)
        {
            int value = Math.Abs((int)samples[i]);
            energy += value * value;
            if (value > peak) peak = value;
            if (first < 0 && value > 2048) first = i / 2;
        }
        var imageHash = Convert.ToHexString(SHA256.HashData(MemoryMarshal.AsBytes(pixels)));
        var audioHash = Convert.ToHexString(SHA256.HashData(MemoryMarshal.AsBytes(samples)));
        Console.WriteLine($"SIGNAL {machine.CompletedFrames} {machine.Cycle} {width} {height} {bright * 1000 / Math.Max(1, sampled)} {samples.Length / 2} {first} {peak} {energy} {imageHash} {audioHash}");
    }
}
