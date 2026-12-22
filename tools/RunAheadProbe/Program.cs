// Copyright (C) 2026 Ilkka Lehtoranta. SPDX-License-Identifier: MIT
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using CopperMod.Amiga.Lightweight;
using Machine = CopperMod.Amiga.Lightweight.LightweightA500Machine;
using static Replay;

bool full = args.FirstOrDefault() == "--economy-full";
bool economy = full || args.FirstOrDefault() is "--economy" or "--economy-stall";
bool parallel = economy || args.FirstOrDefault() is "--parallel" or "--parallel-stall";
bool branches = parallel || args.FirstOrDefault() is "--branches" or "--branches-stall";
bool compare = branches || args.FirstOrDefault() is "--compare" or "--compare-stall";
bool stall = args.FirstOrDefault() is "--stall" or "--compare-stall" or "--branches-stall" or "--parallel-stall" or "--economy-stall";
bool paced = stall || args.FirstOrDefault() == "--paced";
if (paced || compare) args = args[1..];
if (args.Length is not (3 or 5) || (parallel && args.Length != 5) || args[0] is not ("pal" or "ntsc") ||
    !int.TryParse(args[1], out int count) || count is < 1 or > 10000)
{
    Console.Error.WriteLine("Usage: RunAheadProbe [--paced|--stall|--compare|--compare-stall|--branches|--branches-stall|--parallel|--parallel-stall|--economy|--economy-stall|--economy-full] pal|ntsc count new-report.json [ownerCpu workerCpu(s)]");
    return 2;
}
int? ownerCpu = args.Length == 5 ? int.Parse(args[3]) : null;
int[] workerCpus = args.Length == 5 ? args[4].Split(',').Select(int.Parse).ToArray() : [];
if (parallel ? workerCpus.Length is not (2 or 4) : workerCpus.Length > 1)
    throw new ArgumentException("Parallel mode requires two or four comma-separated worker CPUs.");
int? workerCpu = workerCpus.Length > 0 ? workerCpus[0] : null;
if (ownerCpu is int cpu && workerCpu is int other)
{
    if (!OperatingSystem.IsWindows() || cpu == other || cpu is < 0 or > 62 || other is < 0 or > 62)
        throw new ArgumentException("Expected two distinct Windows logical processors.");
    using var process = Process.GetCurrentProcess();
    process.PriorityClass = ProcessPriorityClass.Normal;
    if (parallel) VerifyPhysicalCores([cpu, .. workerCpus]);
    process.ProcessorAffinity = (nint)workerCpus.Aggregate(1L << cpu, (mask, id) => mask | (1L << id));
    Pin(cpu);
}
if (File.Exists(args[2])) throw new IOException("Report exists.");
var rom = File.ReadAllBytes(Environment.GetEnvironmentVariable("COPPERSCREEN_WOLF_ROM") ??
                           throw new ArgumentException("Supply a local Kickstart 1.3 ROM."));
var disk = File.ReadAllBytes(Environment.GetEnvironmentVariable("COPPERSCREEN_WOLF_ADF") ??
                            throw new ArgumentException("Generate stream.adf with probe.py."));
var digest = Convert.ToHexString(SHA256.HashData(disk));
if (digest != "C3115C95397AEF09C9E1C19AEC133E316D81B387C1BBD9FFC0FD6429BFB8A696")
    throw new InvalidDataException("Expected the generated stream.adf.");
bool ntsc = args[0] == "ntsc";
var config = new LightweightA500Configuration
{
    NtscFloppy = ntsc, FramebufferWidth = 908, FramebufferHeight = ntsc ? 263 : 313,
    AgnusModel = ntsc ? LightweightAgnusModel.Mos8372A : LightweightAgnusModel.Mos8371
};
Machine Seed()
{
    var m = new Machine(config);
    try
    {
        m.LoadKickstart(rom);
        m.MountAdf(disk);
        m.SetDriveWriteProtected(0, true);
        return m;
    }
    catch { m.Dispose(); throw; }
}

var started = DateTimeOffset.UtcNow;
const int warmup = 16;
int fields = warmup + count;
var reference = new Signature[fields + 1];
var rows = new Sample[fields];
byte[] origin, end;
double budget;
int boot = 0;
using (var m = Seed())
{
    int previous = -1;
    while (true)
    {
        if (++boot > 1200) throw new InvalidDataException("Probe did not boot.");
        m.ExecuteFrame();
        int id = Marker(m);
        if (previous >= 0 && id == ((previous + 1) & 255)) break;
        previous = id;
    }
    budget = 1000 / m.VideoVBlankHz;
    origin = Save(m);
    for (int i = 0; i <= fields; i++)
    {
        VerifyCpu(ownerCpu);
        var start = Stamp.Now();
        Advance(m, i);
        var elapsed = start.Stop();
        if (i < fields) rows[i].Baseline = elapsed;
        if (Marker(m) != ((previous + 2 + i) & 255) ||
            White(m, 11) != (Input(i).MouseButtons != 0) || White(m, 12) != (Input(i).JoystickPort1 != 0))
            throw new InvalidDataException($"Invalid probe marker at field {i}.");
        reference[i] = Signature.Read(m);
    }
    end = Save(m);
}

Machine Resume() => FromCheckpoint(origin);
Machine FromCheckpoint(byte[] checkpoint)
{
    using var seed = Seed();
    return Restore(seed, checkpoint);
}

// A deliberately wrong prediction must affect only its own output.
using (var wrong = Resume())
{
    wrong.SubmitInput(Input(0) with { MouseButtons = 1 });
    wrong.ExecuteFrame();
    if (!White(wrong, 11) || Signature.Read(wrong).Video == reference[0].Video)
        throw new InvalidDataException("Divergent-input control failed.");
}

if (compare)
{
    var runs = new List<object>();
    foreach (bool irregular in new[] { false, true })
    {
        var trace = Enumerable.Range(0, fields + 1).Select(i =>
        {
            if (!irregular || i < 320) return Input(i);
            // Change both phase and duration after five regular periods.
            int period = i / 64, t = i % 64;
            int mouse = 3 + period * 7 % 13, fire = 29 + period * 5 % 11;
            return Input(i) with {
                MouseButtons = (byte)(t >= mouse && t < mouse + 3 + period % 9 ? 1 : 0),
                JoystickPort1 = (byte)(t >= fire && t < fire + 6 + period % 12 ? 16 : 0)
            };
        }).ToArray();
        var confirmed = new Signature[trace.Length];
        byte[] final;
        using (var machine = Resume())
        {
            for (int i = 0; i < trace.Length; i++)
            {
                machine.SubmitInput(trace[i]);
                machine.ExecuteFrame();
                if (White(machine, 11) != (trace[i].MouseButtons != 0) ||
                    White(machine, 12) != (trace[i].JoystickPort1 != 0))
                    throw new InvalidDataException($"Incorrect button markers at {i}.");
                confirmed[i] = Signature.Read(machine);
            }
            final = Save(machine);
            if (!irregular && (!confirmed.SequenceEqual(reference) || !final.AsSpan().SequenceEqual(end)))
                throw new InvalidDataException("Regular reference differs.");
        }
        if (parallel)
        {
            string[] plans = economy ? ["Adaptive", "Windowed"] : ["Quad", "Adaptive"];
            int[] widths = economy ? [2, 4] : [1, 2, 4];
            var cases = (from policy in plans
                         from workers in widths
                         where workers <= workerCpus.Length
                         select (policy, workers)).ToArray();
            if (irregular) Array.Reverse(cases);
            foreach (var (policy, workers) in cases)
            {
                var trial = Branches.Run(Resume, confirmed, final, trace, policy, warmup,
                    budget, ownerCpu, workerCpu, stall, workerCpus[..workers], economy, full);
                runs.Add(new {
                    Trace = irregular ? "Changed" : "Regular", Policy = policy, Workers = workers,
                    FinalCycle = confirmed[^1].Cycle, FinalStateSha256 = Convert.ToHexString(SHA256.HashData(final)),
                    Trial = trial
                });
            }
            continue;
        }
        if (branches)
        {
            string[] policies = ["Single", "Dual", "Quad", "Adaptive"];
            if (irregular) Array.Reverse(policies);
            foreach (var policy in policies)
            {
                var trial = Branches.Run(Resume, confirmed, final, trace, policy, warmup,
                    budget, ownerCpu, workerCpu, stall);
                runs.Add(new {
                    Trace = irregular ? "Changed" : "Regular", Policy = policy,
                    FinalCycle = confirmed[^1].Cycle, FinalStateSha256 = Convert.ToHexString(SHA256.HashData(final)),
                    Trial = trial
                });
            }
            continue;
        }
        // Reverse the order for the second trace.
        foreach (bool adaptive in new[] { irregular, !irregular })
        {
            var oracle = confirmed[1..];
            var model = new ButtonPredictor(adaptive);
            using (var truth = Resume())
            {
                for (int i = 0; i < fields; i++)
                {
                    truth.SubmitInput(trace[i]);
                    truth.ExecuteFrame();
                    var guess = model.Next(trace[i]);
                    if (guess == trace[i + 1]) continue;
                    using var alternate = FromCheckpoint(Save(truth));
                    alternate.SubmitInput(guess);
                    alternate.ExecuteFrame();
                    oracle[i] = Signature.Read(alternate);
                    if (oracle[i].Video == confirmed[i + 1].Video)
                        throw new InvalidDataException($"Incorrect prediction invisible at {i}.");
                }
            }
            var trial = Paced.Run(Resume, confirmed, oracle, final, warmup, budget,
                ownerCpu, workerCpu, stall, trace, adaptive);
            runs.Add(new {
                Trace = irregular ? "Changed" : "Regular", Policy = adaptive ? "Adaptive" : "Hold",
                FinalCycle = confirmed[^1].Cycle, FinalStateSha256 = Convert.ToHexString(SHA256.HashData(final)),
                Paced = trial
            });
        }
    }
    using var file = new FileStream(args[2], FileMode.CreateNew);
    JsonSerializer.Serialize(file, new {
        Protocol = economy ? "CopperScreen.RunAhead/7" : parallel ? "CopperScreen.RunAhead/6" : branches ? "CopperScreen.RunAhead/5" : "CopperScreen.RunAhead/4",
        Standard = args[0], StartedUtc = started, ownerCpu, workerCpu, workerCpus,
        Runtime = RuntimeInformation.FrameworkDescription, RuntimeInformation.OSDescription,
        Engine = typeof(Machine).Assembly.ManifestModule.ModuleVersionId,
        DiskSha256 = digest, RomSha256 = Convert.ToHexString(SHA256.HashData(rom)),
        BootFields = boot, Warmup = warmup, Count = count, FieldBudgetMs = budget,
        ReplayVerified = true, Runs = runs
    });
    Console.WriteLine($"{args[0]} verified {runs.Count} {count}-field runs.");
    return 0;
}

if (paced)
{
    var result = Paced.Run(Resume, reference, PredictionOracle(), end, warmup, budget, ownerCpu, workerCpu, stall);
    using var file = new FileStream(args[2], FileMode.CreateNew);
    JsonSerializer.Serialize(file, new {
        Protocol = "CopperScreen.RunAhead/3", Standard = args[0], StartedUtc = started, ownerCpu, workerCpu,
        Runtime = RuntimeInformation.FrameworkDescription, RuntimeInformation.OSDescription,
        Engine = typeof(Machine).Assembly.ManifestModule.ModuleVersionId,
        DiskSha256 = digest, RomSha256 = Convert.ToHexString(SHA256.HashData(rom)),
        BootFields = boot, Warmup = warmup, Count = count, FieldBudgetMs = budget,
        ReplayVerified = true, FinalCycle = reference[^1].Cycle,
        FinalStateSha256 = Convert.ToHexString(SHA256.HashData(end)), Paced = result
    });
    Console.WriteLine($"{args[0]} verified {count} paced fields.");
    return 0;
}

// Serial round trip. Candidates replace their stopped parent before any execution.
var serial = Resume();
try
{
    using var stream = new MemoryStream(origin.Length * 2);
    for (int i = 0; i < fields; i++)
    {
        VerifyCpu(ownerCpu);
        stream.SetLength(0);
        var start = Stamp.Now();
        serial.SaveState(stream);
        rows[i].Save = start.Stop();
        rows[i].Bytes = stream.Length;
        stream.Position = 0;
        var load = Stamp.Now();
        var next = serial.CreateStateCandidate(stream);
        rows[i].Restore = load.Stop();
        serial.Dispose();
        serial = next;
        rows[i].SerialClone = start.Stop();
        Advance(serial, i);
        reference[i].Check(serial, i);
    }
    Advance(serial, fields);
    CheckEnd(serial, end);
}
finally { serial.Dispose(); }

// One immutable request at a time. This barrier measures completion latency,
// never a mechanism for blocking the production owner.
using (var owner = Resume())
using (var worker = new BranchWorker(Seed, workerCpu))
using (var stream = new MemoryStream(origin.Length * 2))
{
    for (int i = 0; i < fields; i++)
    {
        ref var row = ref rows[i];
        VerifyCpu(ownerCpu);
        stream.SetLength(0);
        var start = Stamp.Now();
        owner.SaveState(stream);
        var copy = Stamp.Now();
        byte[] snapshot = stream.ToArray();
        row.Copy = copy.Stop();
        worker.Send(snapshot, Input(i), Input(i + 1));
        row.OwnerCheckpoint = start.Stop();
        Advance(owner, i);
        row.OwnerField = start.Stop();
        worker.Receive();
        row.RoundTripMs = start.Stop().Ms;
        row.WorkerRestore = worker.RestoreCost;
        row.WorkerFields = worker.FieldsCost;
        row.FrameCopy = worker.CopyCost;
        row.BranchReadyMs = Stopwatch.GetElapsedTime(start.Tick, worker.ReadyTick).TotalMilliseconds;
        reference[i].Check(owner, i);
        if (reference[i + 1] != worker.Output())
            throw new InvalidDataException($"Speculative field {i + 1} differs.");
    }
    Advance(owner, fields);
    CheckEnd(owner, end);
    if (!worker.Finish().AsSpan().SequenceEqual(end))
        throw new InvalidDataException("Worker final checkpoint differs.");
}

// Build an independent oracle for the pictures that will be rejected.
Signature[] PredictionOracle()
{
    var expected = reference[1..];
    using var truth = Resume();
    for (int i = 0; i < fields; i++)
    {
        Advance(truth, i);
        if (Input(i) == Input(i + 1)) continue;
        using var alternate = FromCheckpoint(Save(truth));
        Advance(alternate, i);
        expected[i] = Signature.Read(alternate);
        if (expected[i].Video == reference[i + 1].Video)
            throw new InvalidDataException($"Missing divergent picture at {i + 1}.");
    }
    return expected;
}

var expected = PredictionOracle();
var trials = new PersistentSample[fields];
bool finalRepair;
using (var owner = Resume())
using (var worker = new BranchWorker(Seed, workerCpu))
using (var stream = new MemoryStream(origin.Length * 2))
{
    LightweightInputState? pending = null;
    for (int i = 0; i < fields; i++)
    {
        VerifyCpu(ownerCpu);
        var actual = Input(i);
        var start = Stamp.Now();
        bool restore = pending != actual;
        byte[]? checkpoint = null;
        Cost save = default;
        if (restore)
        {
            stream.SetLength(0);
            owner.SaveState(stream);
            checkpoint = stream.ToArray();
            save = start.Stop();
        }
        pending = actual; // Hold the last confirmed buttons for one more field.
        worker.Send(checkpoint, actual, pending);
        var dispatch = start.Stop();
        owner.SubmitInput(actual);
        owner.ExecuteFrame();
        var ownerField = start.Stop();
        worker.Receive();
        var roundTrip = start.Stop().Ms;
        var ready = Stopwatch.GetElapsedTime(start.Tick, worker.ReadyTick).TotalMilliseconds;
        reference[i].Check(owner, i);
        if (worker.Output() != expected[i] || restore != (i == 0 || trials[i - 1].Rejected))
            throw new InvalidDataException($"Persistent replay mismatch at {i + 1}.");
        trials[i] = new(i, restore, pending != Input(i + 1), save, dispatch, ownerField,
            worker.RestoreCost, worker.FieldsCost, worker.CopyCost, ready, roundTrip);
    }
    // Resolve the final outstanding prediction without issuing a new one.
    finalRepair = pending != Input(fields);
    if (finalRepair)
    {
        worker.Send(Save(owner), Input(fields), null);
        worker.Receive();
        if (worker.Output() != reference[^1]) throw new InvalidDataException("Terminal repair failed.");
    }
    Advance(owner, fields);
    CheckEnd(owner, end);
    if (!worker.Finish().AsSpan().SequenceEqual(end))
        throw new InvalidDataException("Persistent worker final checkpoint differs.");
}

var persistent = trials[warmup..];
var groups = persistent.GroupBy(r => r.Restored ? "Recovery" : "Reuse").ToDictionary(g => g.Key, g => new
{
    Count = g.Count(), OwnerLate = g.Count(r => r.OwnerField.Ms > budget),
    WorkerLate = g.Count(r => r.BranchReadyMs > budget),
    ReadyMs = Stats(g.Select(r => r.BranchReadyMs)), OwnerMs = Stats(g.Select(r => r.OwnerField.Ms)),
    SaveCopyMs = Stats(g.Select(r => r.SaveCopy.Ms)), RestoreMs = Stats(g.Select(r => r.WorkerRestore.Ms)),
    FieldsMs = Stats(g.Select(r => r.WorkerFields.Ms)),
    OwnerAllocated = Stats(g.Select(r => (double)r.OwnerField.Allocated)),
    WorkerAllocated = Stats(g.Select(r => (double)(r.WorkerRestore.Allocated + r.WorkerFields.Allocated + r.FrameCopy.Allocated)))
});
var measured = rows[warmup..];
var summary = typeof(Sample).GetProperties().ToDictionary(p => p.Name, p =>
{
    var values = measured.Select(row => p.GetValue(row)).ToArray();
    return p.PropertyType == typeof(Cost)
        ? new { Ms = Stats(values.Cast<Cost>().Select(c => c.Ms)), Allocated = Stats(values.Cast<Cost>().Select(c => (double)c.Allocated)) }
        : (object)Stats(values.Select(Convert.ToDouble));
});
var report = new
{
    Protocol = "CopperScreen.RunAhead/2", Standard = args[0], StartedUtc = started, ownerCpu, workerCpu,
    Persistent = new {
        Groups = groups, Rejected = persistent.Count(r => r.Rejected),
        CorrectAndReady = persistent.Count(r => !r.Rejected && r.BranchReadyMs <= budget),
        TerminalRepair = finalRepair, Samples = persistent
    },
    Timing = "Requires external host-load validation; standalone timings are diagnostic only.",
    Runtime = RuntimeInformation.FrameworkDescription, RuntimeInformation.OSDescription,
    Environment.ProcessorCount, Engine = typeof(Machine).Assembly.ManifestModule.ModuleVersionId,
    DiskSha256 = digest, RomSha256 = Convert.ToHexString(SHA256.HashData(rom)),
    BootFields = boot, Warmup = warmup, Count = count, FieldBudgetMs = budget,
    OwnerOverBudget = measured.Count(r => r.OwnerField.Ms > budget),
    BranchOverBudget = measured.Count(r => r.BranchReadyMs > budget),
    ReplayVerified = true, FinalCycle = reference[^1].Cycle,
    FinalStateSha256 = Convert.ToHexString(SHA256.HashData(end)), Summary = summary, Samples = measured
};
using var output = new FileStream(args[2], FileMode.CreateNew);
JsonSerializer.Serialize(output, report, new JsonSerializerOptions { WriteIndented = true });
Console.WriteLine($"{args[0]} verified {count} pairs. Persistent correct and on time {report.Persistent.CorrectAndReady}/{count}");
return 0;

static object Stats(IEnumerable<double> source)
{
    var a = source.Order().ToArray();
    return new { Median = (a[(a.Length - 1) / 2] + a[a.Length / 2]) / 2,
                 P95 = a[(int)Math.Ceiling(a.Length * .95) - 1], Max = a[^1] };
}

static bool White(Machine m, int band) =>
    (m.Framebuffer.Span[(65 + 10 * band) * m.FramebufferWidth + m.FramebufferWidth / 2] & 255) > 128;
static int Marker(Machine m)
{
    if (!White(m, 0) || White(m, 1) || White(m, 14) || !White(m, 15)) return -1;
    int id = 0;
    for (int bit = 0; bit < 8; bit++) if (White(m, bit + 2)) id |= 1 << bit;
    return White(m, 10) == ((int.PopCount(id) & 1) != 0) && White(m, 13) == (id % 64 < 5) ? id : -1;
}
static void CheckEnd(Machine machine, byte[] expected)
{
    if (!Save(machine).AsSpan().SequenceEqual(expected))
        throw new InvalidDataException("End checkpoint differs from uninterrupted execution.");
}

internal readonly record struct PersistentSample(int Index, bool Restored, bool Rejected,
    Cost SaveCopy, Cost Dispatch, Cost OwnerField, Cost WorkerRestore, Cost WorkerFields,
    Cost FrameCopy, double BranchReadyMs, double RoundTripMs);
