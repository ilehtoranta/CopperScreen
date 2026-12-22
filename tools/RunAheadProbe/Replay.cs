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

    internal static LightweightInputState Input(int i) =>
        new(0, (byte)(i % 64 is >= 33 and < 44 ? 16 : 0), (byte)(i % 64 is >= 6 and < 15 ? 1 : 0), 0, 0, 0);

    internal static void Advance(Machine machine, int field)
    {
        machine.SubmitInput(Input(field));
        machine.ExecuteFrame();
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

internal readonly record struct Cost(double Ms, long Allocated);
internal readonly record struct Stamp(long Tick, long Allocated)
{
    internal static Stamp Now() => new(Stopwatch.GetTimestamp(), GC.GetAllocatedBytesForCurrentThread());
    internal Cost Stop() => new(Stopwatch.GetElapsedTime(Tick).TotalMilliseconds, GC.GetAllocatedBytesForCurrentThread() - Allocated);
}

internal struct Sample
{
    public long Bytes { get; set; }
    public Cost Baseline { get; set; }
    public Cost Save { get; set; }
    public Cost Restore { get; set; }
    public Cost SerialClone { get; set; }
    public Cost Copy { get; set; }
    public Cost OwnerCheckpoint { get; set; }
    public Cost OwnerField { get; set; }
    public Cost WorkerRestore { get; set; }
    public Cost WorkerFields { get; set; }
    public Cost FrameCopy { get; set; }
    public double BranchReadyMs { get; set; }
    public double RoundTripMs { get; set; }
}

// Each machine is constructed, accessed and disposed only by its execution owner.
// The two events transfer exclusive access to request and result buffers.
internal sealed class BranchWorker : IDisposable
{
    private readonly AutoResetEvent request = new(false), done = new(false);
    private readonly Thread thread;
    private byte[]? snapshot;
    private LightweightInputState actual;
    private LightweightInputState? prediction;
    private Exception? error;
    private int[] pixels = [];
    private readonly short[] audio = new short[4096];
    private int length;
    private long cycle, fields;
    private uint pc;
    private ushort sr;
    private byte[]? final;
    private bool stopping;
    internal Cost RestoreCost, FieldsCost, CopyCost;
    internal long ReadyTick;

    internal BranchWorker(Func<Machine> seed, int? cpu)
    {
        thread = new Thread(() => Run(seed, cpu)) { Name = "RunAheadProbe", IsBackground = true };
        thread.Start();
    }

    internal void Send(byte[]? checkpoint, LightweightInputState confirmed, LightweightInputState? predicted)
    {
        snapshot = checkpoint;
        actual = confirmed;
        prediction = predicted;
        request.Set();
    }

    internal void Receive()
    {
        if (!done.WaitOne(TimeSpan.FromSeconds(30))) throw new TimeoutException("Worker stalled.");
        if (error != null) throw new InvalidOperationException("Worker failed.", error);
    }

    internal Signature Output() => Signature.Read(cycle, fields, pc, sr, pixels, audio.AsSpan(0, length));

    internal byte[] Finish()
    {
        stopping = true;
        request.Set();
        Receive();
        return final!;
    }

    private void Run(Func<Machine> seed, int? cpu)
    {
        Machine? branch = null;
        try
        {
            if (cpu.HasValue) Replay.Pin(cpu.Value);
            branch = seed();
            while (true)
            {
                request.WaitOne();
                Replay.VerifyCpu(cpu);
                if (stopping)
                {
                    final = Replay.Save(branch);
                    break;
                }
                RestoreCost = default;
                bool replace = snapshot != null;
                if (replace)
                {
                    var load = Stamp.Now();
                    var replacement = Replay.Restore(branch, snapshot!);
                    snapshot = null;
                    branch.Dispose();
                    branch = replacement;
                    RestoreCost = load.Stop();
                }
                var start = Stamp.Now();
                // On a hit the machine already executed the confirmed field.
                if (replace)
                {
                    branch.SubmitInput(actual);
                    branch.ExecuteFrame();
                }
                if (prediction is { } next)
                {
                    branch.SubmitInput(next);
                    branch.ExecuteFrame();
                }
                FieldsCost = start.Stop();
                start = Stamp.Now();
                if (pixels.Length != branch.Framebuffer.Length) pixels = new int[branch.Framebuffer.Length];
                branch.Framebuffer.Span.CopyTo(pixels);
                CopyCost = start.Stop();
                ReadyTick = Stopwatch.GetTimestamp();
                // Private evidence only. No PCM is submitted to a device.
                length = branch.AudioSamples.Length;
                branch.AudioSamples.Span.CopyTo(audio);
                cycle = branch.Cycle;
                fields = branch.CompletedFrames;
                pc = branch.Cpu.ProgramCounter;
                sr = branch.Cpu.StatusRegister;
                done.Set();
            }
        }
        catch (Exception ex) { error = ex; }
        finally
        {
            branch?.Dispose();
            done.Set();
        }
    }

    public void Dispose()
    {
        stopping = true;
        request.Set();
        thread.Join();
        request.Dispose();
        done.Dispose();
    }
}
