#if COPPERSCREEN_LIVE_PROBE
using System.Security.Cryptography;
using System.Text.Json;
using CopperMod.Amiga.Lightweight;
using Machine = CopperMod.Amiga.Lightweight.LightweightA500Machine;

namespace CopperScreen;

// Diagnostic desktop build only. A fixed journal bounds one loopback session.
internal sealed class LivePrediction : IDisposable
{
    // Consumption thresholds in interleaved stereo values at 48 kHz.
    internal static int RefillOffset => Guarded ? 120 * 2 : 240 * 2;
    internal static volatile bool Guarded;
    internal static int PublishedFrames, PresentedFrames;
    private readonly bool requestGuard;
    internal readonly PalRefillGuard Reserve = new();
    internal bool RefillNow() => Guarded && Reserve.RefillNow(commands.Count != 0);

    internal static volatile bool PalRefill;
    private readonly bool requestRefill;
    internal static long MissingSamples;

    private sealed record Field(LightweightInputState[] Commands, LightweightInputState Held,
                                bool Toggle, Signature Truth, int Hits, int Alternate, int Edges, int EarlyPresses);
    private sealed class Lane(int cpu, int size)
    {
        internal readonly int Cpu = cpu;
        internal readonly int[] Pixels = new int[size];
        internal readonly AutoResetEvent Wake = new(false);
        internal Thread? Thread;
        internal Signature Parent;
        internal int Published = -1, Confirmed, Built, Restores, Matched;
    }

    private readonly Machine owner;
    private readonly LightweightA500Configuration configuration;
    private readonly byte[] disk, rom;
    private readonly string path, mode;
    private readonly Lane[] lanes;
    private readonly Field[] journal = new Field[65536];
    private readonly List<LightweightInputState> commands = new();
    private readonly WindowedPlanner planner;
    private readonly int[] copy;
    private readonly Timer timer;
    private byte[]? origin;
    private LightweightInputState held;
    private int earlyPresses;
    private int dispatched = -1;
    private int count, hits, alternate, edges, latest = -1;
    private bool early, disposed;
    private volatile bool stop;
    private volatile string? error;

    internal static LivePrediction? Create(CopperScreenStartupOptions options,
        LightweightA500Configuration config, byte[] rom, Machine machine)
    {
        var path = Environment.GetEnvironmentVariable("COPPERSCREEN_PROBE_REPORT");
        if (string.IsNullOrEmpty(path)) return null;
        string? mode = Environment.GetEnvironmentVariable("COPPERSCREEN_PROBE_MODE");
        if (mode is not ("ordinary" or "parallel") || config.RtcEnabled || config.FloppyDriveCount != 1 ||
            config.FramebufferWidth != 908 || config.CpuClockMultiplier != 1 ||
            options.HardDrives.Any() || options.HostDirectories.Any() || !machine.IsDriveWriteProtected(0) ||
            options.DriveDiskPaths[0] is not string file || File.Exists(path))
            throw new InvalidOperationException("Expected a fresh read-only signal probe.");
        var disk = File.ReadAllBytes(file);
        if (Convert.ToHexString(SHA256.HashData(disk)) != "C3115C95397AEF09C9E1C19AEC133E316D81B387C1BBD9FFC0FD6429BFB8A696")
            throw new InvalidDataException("Expected stream.adf.");
        var ids = Environment.GetEnvironmentVariable("COPPERSCREEN_PROBE_CPUS")!.Split(',').Select(int.Parse).ToArray();
        if (ids.Length is not (3 or 4)) throw new ArgumentException("Expected owner and two or three workers.");
        Replay.VerifyPhysicalCores(ids);
        return new(machine, config, rom, disk, path, mode, ids);
    }

    private readonly int[] cpus;
    private LivePrediction(Machine machine, LightweightA500Configuration config, byte[] rom,
        byte[] disk, string path, string mode, int[] ids)
    {
        (owner, configuration, this.rom, this.disk, this.path, this.mode, cpus) =
            (machine, config, rom, disk, path, mode, ids);
        requestRefill = config.FramebufferHeight == 313 && ids.Length == 4 &&
            Environment.GetEnvironmentVariable("COPPERSCREEN_PAL_REFILL") == "1";
        requestGuard = requestRefill && mode == "parallel" &&
            Environment.GetEnvironmentVariable("COPPERSCREEN_PAL_GUARD") == "1";
        // Allow up to 160 ms of press jitter only in the PAL 60 Hz experiment.
        planner = new(Environment.GetEnvironmentVariable("COPPERSCREEN_PAL_RESPONSIVE") == "1"
            && config.FramebufferHeight == 313 && ids.Length == 4 ? 8 : 2);
        int size = owner.Framebuffer.Length;
        copy = new int[size * 2];
        lanes = mode == "parallel" ? ids.Skip(1).Select(cpu => new Lane(cpu, size)).ToArray() : [];
        timer = new Timer(_ => Report(), null, 250, 250);
    }

    internal void RejectKeyboard() => error = "Unexpected keyboard input";

    internal void Input(LightweightInputState input)
    {
        held = input with { MouseDeltaX = 0, MouseDeltaY = 0 };
        if (origin != null && error == null) commands.Add(input);
    }

    internal bool Begin(CopperScreenLightweightSession session, int[]? destination)
    {
        early = false;
        if (error != null || origin == null) return false;
        Replay.VerifyCpu(cpus[0]);
        if (session.Machine != owner || owner.InterlaceEnabled || session.Framebuffer.Length != copy.Length ||
            count >= journal.Length || held.JoystickPort0 != 0 || held.JoystickPort1 != 0 || held.MouseButtons > 1)
        {
            error = "Unexpected machine, input or trial length";
            return false;
        }
        bool changed = held != journal[count - 1].Held;
        if (changed) edges++;
        early = destination != null && lanes.Length > 0 && Select(destination, changed, session);
        // Release the next slot only after selection has finished reading pixels.
        if (cpus.Length == 4 && error == null)
        {
            journal[count] = Snapshot(default);
            Volatile.Write(ref dispatched, count);
            foreach (var worker in lanes) worker.Wake.Set();
        }
        return early;
    }

    private Field Snapshot(Signature truth) => new(commands.ToArray(), held,
        planner.Observe(held).Contains(held.MouseButtons ^ 1), truth, hits, alternate, edges, earlyPresses);

    private bool Select(int[] destination, bool changed, CopperScreenLightweightSession session)
    {
        // A button command and no command are distinct machine inputs.
        // Motion and multi-event batches always use the canonical picture.
        int index = changed ? 1 : 0;
        if (commands.Count != index || (changed && commands[0] != held)) return false;
        var lane = lanes[changed ? 1 + count % (lanes.Length - 1) : 0];
        if (Volatile.Read(ref lane.Published) != count) return false;
        if (lane.Parent != journal[count - 1].Truth)
        {
            error = "Prediction parent mismatch";
            return false;
        }
        int width = owner.FramebufferWidth, height = owner.FramebufferHeight, offset = session.ProbeOverscan;
        for (int y = 0; y < height; y++)
        {
            var line = copy.AsSpan(y * width * 2, width);
            lane.Pixels.AsSpan(y * width + offset, width - offset).CopyTo(line);
            lane.Pixels.AsSpan((y + 1) % height * width, offset).CopyTo(line[(width - offset)..]);
            line.CopyTo(copy.AsSpan((2*y+1)*width, width));
        }
        copy.CopyTo(destination, 0);
        return true;
    }

    internal void Confirm(CopperScreenLightweightSession session)
    {
        if (error != null || owner.CompletedFrames < 300) return;
        if (origin == null)
        {
            Replay.Pin(cpus[0]);
            origin = Replay.Save(owner);
            foreach (var lane in lanes)
            {
                lane.Thread = new Thread(() => Work(lane)) { IsBackground = true, Name = $"Signal LP {lane.Cpu}" };
                lane.Thread.Start();
            }
        }
        // Preserve the full reserve during boot, JIT and worker startup.
        if (requestRefill && count == 100)
        {
            Guarded = requestGuard;
            PalRefill = true;
        }
        if (early)
        {
            if (!copy.AsSpan().SequenceEqual(session.Framebuffer))
            {
                error = "Published picture differs";
                return;
            }
            hits++;
            if (commands.Count != 0)
            {
                alternate++;
                if (held.MouseButtons == 1) earlyPresses++;
            }
        }
        var truth = Signature.Read(owner);
        if (cpus.Length == 4 && count > 0)
        {
            var input = journal[count];
            if (!commands.SequenceEqual(input.Commands)) { error = "Input changed during execution"; return; }
            journal[count] = input with { Truth = truth, Hits = hits, Alternate = alternate, EarlyPresses = earlyPresses };
        }
        else journal[count] = Snapshot(truth);
        commands.Clear();
        Volatile.Write(ref latest, count);
        Volatile.Write(ref dispatched, count++);
        foreach (var lane in lanes) lane.Wake.Set();
    }

    private void Work(Lane lane)
    {
        Machine? machine = null;
        try
        {
            Replay.Pin(lane.Cpu);
            using (var seed = new Machine(configuration))
            {
                seed.LoadKickstart(rom);
                seed.MountAdf(disk);
                seed.SetDriveWriteProtected(0, true);
                machine = Replay.Restore(seed, origin!);
            }
            using var checkpoint = new MemoryStream();
            int saved = -1;
            bool built = false, warming = false, alternateLane = lane != lanes[0];
            Signature previous = default;
            void Execute(int j)
            {
                foreach (var command in journal[j].Commands) machine.SubmitInput(command);
                machine.ExecuteFrame();
                if (j < Volatile.Read(ref dispatched)) journal[j].Truth.Check(machine, j);
            }
            for (int i = 0; !stop; i++)
            {
                while (!stop && Volatile.Read(ref dispatched) < i) lane.Wake.WaitOne();
                if (stop) break;
                Replay.VerifyCpu(lane.Cpu);
                // Dispatch i follows confirmation of i-1. Compare before advancing.
                if (i > 0)
                {
                    if (previous != journal[i-1].Truth) throw new InvalidDataException($"Replay mismatch at {i-1}");
                    Volatile.Write(ref lane.Confirmed, i);
                }
                var field = journal[i];
                bool match = built && (alternateLane && !warming
                    ? field.Commands.Length == 1 && field.Commands[0] == Toggle(journal[i-1].Held)
                    : field.Commands.Length == 0);
                if (!match && i != 0)
                {
                    if (built)
                    {
                        checkpoint.Position = 0;
                        var next = machine.CreateStateCandidate(checkpoint);
                        machine.Dispose();
                        machine = next;
                        lane.Restores++;
                        for (int j = saved + 1; j < i; j++) Execute(j);
                    }
                    Execute(i);
                }
                if (match && !warming) lane.Matched++;
                previous = Signature.Read(machine);
                built = false;
                if (Volatile.Read(ref dispatched) != i) continue;
                // Keep idle staggered lanes one hold ahead. A hit removes one
                // entire execution from the following button deadline. Never
                // publish a warm-up as a toggle or count it as a button match.
                warming = alternateLane && (!field.Toggle || lane != lanes[1 + (i+1) % (lanes.Length-1)]);
                if (warming && cpus.Length == 3) continue;
                if ((alternateLane && !warming) || saved < 0 || i - saved >= 4)
                {
                    checkpoint.SetLength(0);
                    machine.SaveState(checkpoint);
                    saved = i;
                }
                if (alternateLane && !warming) machine.SubmitInput(Toggle(field.Held));
                machine.ExecuteFrame();
                built = true;
                if (warming) continue;
                machine.Framebuffer.Span.CopyTo(lane.Pixels);
                lane.Parent = previous;
                lane.Built++;
                Volatile.Write(ref lane.Published, i + 1);
            }
        }
        catch (Exception ex) { error = ex.Message; }
        finally { machine?.Dispose(); }
    }

    private static LightweightInputState Toggle(LightweightInputState input) =>
        input with { MouseButtons = (byte)(input.MouseButtons ^ 1) };

    private void Report()
    {
        lock (lanes)
        {
            try
            {
                int last = Volatile.Read(ref latest);
                Field? field = last >= 0 ? journal[last] : null;
                var report = new { mode, cpus, guarded = Guarded,
                    publishedFrames = Volatile.Read(ref PublishedFrames), presentedFrames = Volatile.Read(ref PresentedFrames),
                    protectedFields = Reserve.ProtectedFields, inputRefills = Reserve.InputRefills, palRefill = PalRefill, missingSamples = Interlocked.Read(ref MissingSamples), pid = Environment.ProcessId, fields = last + 1,
                    earlyPresses = field?.EarlyPresses ?? 0, hits = field?.Hits ?? 0, alternate = field?.Alternate ?? 0, edges = field?.Edges ?? 0,
                    error, workers = lanes.Select(l => new { l.Cpu, Confirmed = Volatile.Read(ref l.Confirmed),
                        l.Built, l.Restores, l.Matched }) };
                File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(report));
                File.Move(path + ".tmp", path, true);
            }
            catch (IOException) { /* The next heartbeat retries a busy report. */ }
        }
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = stop = true;
        if (requestRefill) Guarded = PalRefill = false;
        timer.Dispose();
        foreach (var lane in lanes) { lane.Wake.Set(); lane.Thread?.Join(); lane.Wake.Dispose(); }
        Report();
    }
}
#endif
