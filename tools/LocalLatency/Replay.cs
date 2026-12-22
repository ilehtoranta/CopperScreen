using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using CopperMod.Amiga.Lightweight;
using Machine = CopperMod.Amiga.Lightweight.LightweightA500Machine;

internal static class Replay
{
    [DllImport("kernel32", SetLastError = true)]
    private static extern bool GetLogicalProcessorInformationEx(int relationship, byte[]? data, ref uint length);

    // RelationProcessorCore records on x64. Reject multiple processor groups
    // even for standalone runs that bypass the monitored PowerShell wrapper.
    internal static void VerifyPhysicalCores(int[] cpus)
    {
        if (!OperatingSystem.IsWindows() || IntPtr.Size != 8 || cpus.Any(c => c is < 0 or > 62))
            throw new ArgumentException("Expected Windows x64 logical processors 0 through 62.");
        uint length = 0;
        GetLogicalProcessorInformationEx(0, null, ref length);
        var buffer = new byte[length];
        if (length == 0 || !GetLogicalProcessorInformationEx(0, buffer, ref length))
            throw new InvalidOperationException("Cannot verify physical CPU topology.");
        int found = 0;
        for (int p = 0; p < length;)
        {
            int size = BitConverter.ToInt32(buffer, p + 4);
            if (size < 48 || size > length - p || BitConverter.ToUInt16(buffer, p + 30) != 1 ||
                BitConverter.ToUInt16(buffer, p + 40) != 0)
                throw new InvalidOperationException("Expected one processor group.");
            ulong mask = BitConverter.ToUInt64(buffer, p + 32);
            int selected = cpus.Count(cpu => (mask & (1UL << cpu)) != 0);
            if (selected > 1) throw new ArgumentException("Each execution thread requires a distinct physical core.");
            found += selected;
            p += size;
        }
        if (found != cpus.Length) throw new ArgumentException("Missing requested CPU.");
    }

    [DllImport("kernel32")]
    private static extern nuint SetThreadAffinityMask(nint thread, nuint mask);

    internal static void Pin(int cpu)
    {
        // Windows current-thread pseudo handle.
        if (SetThreadAffinityMask(-2, (nuint)1 << cpu) == 0)
            throw new InvalidOperationException("Thread pinning failed.");
        VerifyCpu(cpu);
    }

    internal static void VerifyCpu(int? cpu)
    {
        if (cpu.HasValue && Thread.GetCurrentProcessorId() != cpu.Value)
            throw new InvalidOperationException("Unexpected processor.");
    }

    internal static byte[] Save(Machine machine)
    {
        using var buffer = new MemoryStream();
        machine.SaveState(buffer);
        return buffer.ToArray();
    }

    internal static Machine Restore(Machine seed, byte[] snapshot)
    {
        using var input = new MemoryStream(snapshot, writable: false);
        return seed.CreateStateCandidate(input);
    }

}

internal readonly record struct Signature(long Cycle, long Fields, uint Pc, ushort Sr, string Video, string Audio)
{
    internal static Signature Read(Machine m) => Read(m.Cycle, m.CompletedFrames, m.Cpu.ProgramCounter,
        m.Cpu.StatusRegister, m.Framebuffer.Span, m.AudioSamples.Span);

    internal static Signature Read(long cycle, long fields, uint pc, ushort sr, ReadOnlySpan<int> pixels, ReadOnlySpan<short> audio) =>
        new(cycle, fields, pc, sr, Convert.ToHexString(SHA256.HashData(MemoryMarshal.AsBytes(pixels))),
            Convert.ToHexString(SHA256.HashData(MemoryMarshal.AsBytes(audio))));

    internal void Check(Machine m, int i)
    {
        if (this != Read(m)) throw new InvalidDataException($"Replay mismatch at field {i}.");
    }
}
