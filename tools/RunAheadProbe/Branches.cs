// Copyright (C) 2026 Ilkka Lehtoranta. SPDX-License-Identifier: MIT
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using CopperMod.Amiga.Lightweight;
using Machine = CopperMod.Amiga.Lightweight.LightweightA500Machine;
using static Replay;

internal static class Branches
{
    private static int Mask(LightweightInputState s) => s.MouseButtons | s.JoystickPort1;

    // Bounded expansion of unique actions. Only the confirmed prefix is visible.
    private sealed class Planner(string policy)
    {
        private readonly ButtonPredictor rhythm = new(true);
        private int last, recent = 16, quiet;

        internal int[] Observe(LightweightInputState input)
        {
            int current = Mask(input), change = current ^ last;
            last = current;
            if (change != 0) { recent = change; quiet = 0; }
            else quiet++;
            if (policy == "Single") return [current];
            if (policy == "Dual") return [current, current ^ 16];
            if (policy == "Quad") return [current, current ^ 16, current ^ 1, current ^ 17];
            int first = Mask(rhythm.Next(input));
            int width = quiet < 3 ? 4 : quiet < 12 ? 3 : 2;
            return new[] { first, current, current ^ recent, current ^ 16, current ^ 1, current ^ 17 }
                .Distinct().Take(width).ToArray();
        }
    }

    private sealed class Lane
    {
        public int Built { get; set; }
        public int Adopted { get; set; } = -1;
        public double SwitchMs { get; set; }
        public Cost Checkpoint { get; set; }
        public double RestoreMs { get; set; }
        public int Restores { get; set; }
        public long RestoreBytes { get; set; }
        public int Replayed { get; set; }
        public int CheckpointIndex { get; set; } = -1;
        public long WorkerBytes { get; set; }
        public long FirstStart { get; set; }
        public long FirstFinish { get; set; }
    }

    private sealed class Sample(int workers)
    {
        public int Index { get; set; }
        public int Actual { get; set; }
        public int[] Plan { get; set; } = [];
        public Lane[] Lanes { get; } = Enumerable.Range(0, workers).Select(_ => new Lane()).ToArray();
        internal int Published;
        public int BuiltMask => Published;
        public int ReadyMask { get; set; }
        public int Built => int.PopCount(BuiltMask);
        public int Available => int.PopCount(ReadyMask);
        public int Selected { get; set; }
        public int Adopted => Lanes.Max(l => l.Adopted);
        public double InputToPictureMs { get; set; }
        public double OwnerMs { get; set; }
        public double StartSlipMs { get; set; }
        public double SwitchMs => Lanes.Max(l => l.SwitchMs);
        public Cost Checkpoint => Lanes[0].Checkpoint;
        public double RestoreMs => Lanes.Sum(l => l.RestoreMs);
        public int Restores => Lanes.Sum(l => l.Restores);
        public long WorkerBytes => Lanes.Sum(l => l.WorkerBytes);
    }

    internal static object Run(Func<Machine> resume, Signature[] truth, byte[] end,
        LightweightInputState[] trace, string policy, int warmup, double budget,
        int? ownerCpu, int? workerCpu, bool stall, int[]? parallelCpus = null, bool economy = false, bool full = false)
    {
        int n = trace.Length - 1;
        using var owner = resume();
        int workers = parallelCpus?.Length ?? 1;
        var wakes = Enumerable.Range(0, workers).Select(_ => new AutoResetEvent(false)).ToArray();
        using var initialized = new CountdownEvent(workers);
        using var gate = new ManualResetEventSlim(!stall);
        using var process = Process.GetCurrentProcess();
        var inputs = new LightweightInputState[n + 1];
        var rows = Enumerable.Range(0, n + 1).Select(i => new Sample(workers) { Index = i }).ToArray();
        var planner = new Planner(policy);
        var windowed = policy == "Windowed" ? new WindowedPlanner() : null;
        int width = policy == "Single" ? 1 : policy == "Dual" ? 2 : 4;
        int size = owner.Framebuffer.Length;
        var pictures = Enumerable.Range(0, width).Select(_ => new int[size]).ToArray();
        var chosen = new int[size];
        int latest = -1;
        bool cancel = false;
        Exception? error = null;
        long epoch = 0;
        long Tick(int i) => epoch + (long)Math.Round(i * budget * Stopwatch.Frequency / 1000);

        void Worker(int lane)
        {
            var machines = new Machine[(width + workers - 1 - lane) / workers];
            int? pin = parallelCpus?[lane] ?? workerCpu;
            bool started = false;
            try
            {
                if (pin.HasValue) Pin(pin.Value);
                for (int k = 0; k < machines.Length; k++) machines[k] = resume();
                using var buffer = new MemoryStream();
                int checkpoint = -1;
                started = true;
                initialized.Signal();
                for (int i = 0; i <= n; i++)
                {
                    while (Volatile.Read(ref latest) < i && !Volatile.Read(ref cancel)) wakes[lane].WaitOne();
                    if (Volatile.Read(ref cancel)) return;
                    VerifyCpu(pin);
                    var row = rows[i].Lanes[lane];
                    long allocated = GC.GetAllocatedBytesForCurrentThread();
                    void RestoreSlot(int slot, Lane costs)
                    {
                        var start = Stamp.Now();
                        buffer.Position = 0;
                        var next = machines[slot].CreateStateCandidate(buffer);
                        machines[slot].Dispose();
                        machines[slot] = next;
                        var cost = start.Stop();
                        costs.Restores++;
                        costs.RestoreMs += cost.Ms;
                        costs.RestoreBytes += cost.Allocated;
                    }

                    // A late match can save replay work, never change the owner's choice.
                    long switchStart = Stopwatch.GetTimestamp();
                    for (int slot = 0; slot < row.Built; slot++)
                    {
                        int rank = lane + slot * workers;
                        if (rows[i].Plan[rank] == Mask(inputs[i])) row.Adopted = rank;
                    }
                    if (row.Adopted >= 0)
                    {
                        int k = row.Adopted / workers;
                        (machines[0], machines[k]) = (machines[k], machines[0]);
                    }
                    else
                    {
                        if (row.Built > 0)
                        {
                            RestoreSlot(0, row);
                            // The checkpoint is after its indexed confirmed
                            // field. Reapply the intervening confirmed prefix.
                            if (checkpoint < 0 || checkpoint >= i || i - checkpoint > 4)
                                throw new InvalidDataException("Invalid checkpoint distance.");
                            for (int j = checkpoint + 1; j < i; j++)
                            {
                                machines[0].SubmitInput(inputs[j]);
                                machines[0].ExecuteFrame();
                                truth[j].Check(machines[0], j);
                                row.Replayed++;
                            }
                        }
                        machines[0].SubmitInput(inputs[i]);
                        machines[0].ExecuteFrame();
                    }
                    row.SwitchMs = Stopwatch.GetElapsedTime(switchStart).TotalMilliseconds;
                    truth[i].Check(machines[0], i);
                    // Attribute confirmation and speculation to the same target.
                    if (economy) row.WorkerBytes += GC.GetAllocatedBytesForCurrentThread() - allocated;
                    if (i == n) break;
                    if (stall && i == warmup) gate.Wait();
                    var target = rows[i + 1].Lanes[lane];
                    var plan = rows[i + 1].Plan;
                    if (economy) allocated = GC.GetAllocatedBytesForCurrentThread();
                    if (lane < plan.Length && Volatile.Read(ref latest) == i)
                    {
                        // Only the first worker with a single assigned guess
                        // can reuse an older checkpoint. Extra slots must fork
                        // from the exact current boundary.
                        if (windowed == null || lane != 0 || plan.Length > workers ||
                            checkpoint < 0 || i - checkpoint >= 4)
                        {
                            var save = Stamp.Now();
                            buffer.SetLength(0);
                            machines[0].SaveState(buffer);
                            target.Checkpoint = save.Stop();
                            checkpoint = i;
                        }
                        target.CheckpointIndex = checkpoint;
                        // Ranks are striped across private workers. No machine,
                        // checkpoint or mutable media crosses a thread boundary.
                        for (int rank = lane; rank < plan.Length && Volatile.Read(ref latest) == i; rank += workers)
                        {
                            int k = rank / workers;
                            if (k > 0) RestoreSlot(k, target);
                            int mask = plan[rank];
                            var m = machines[k];
                            if (k == 0) target.FirstStart = Stopwatch.GetTimestamp();
                            m.SubmitInput(inputs[i] with { MouseButtons = (byte)(mask & 1), JoystickPort1 = (byte)(mask & 16) });
                            m.ExecuteFrame();
                            if (k == 0) target.FirstFinish = Stopwatch.GetTimestamp();
                            m.Framebuffer.Span.CopyTo(pictures[rank]);
                            bool White(int band) => (pictures[rank][(65 + 10 * band) * m.FramebufferWidth + m.FramebufferWidth / 2] & 255) > 128;
                            if (White(11) != ((mask & 1) != 0) || White(12) != ((mask & 16) != 0))
                                throw new InvalidDataException("Candidate marker differs.");
                            target.Built++;
                            Interlocked.Or(ref rows[i + 1].Published, 1 << rank);
                        }
                    }
                    target.WorkerBytes = GC.GetAllocatedBytesForCurrentThread() - allocated;
                }
                if (!Save(machines[0]).AsSpan().SequenceEqual(end))
                    throw new InvalidDataException("Branch worker state differs.");
            }
            catch (Exception ex) { Interlocked.CompareExchange(ref error, ex, null); }
            finally { foreach (var m in machines) m?.Dispose(); if (!started) initialized.Signal(); }
        }

        var threads = Enumerable.Range(0, workers).Select(lane =>
            new Thread(() => Worker(lane)) { IsBackground = true, Name = $"Scenario worker {lane}" }).ToArray();
        var cpu = TimeSpan.Zero;
        long start = 0, finish = 0;
        int running = 0;
        try
        {
            foreach (var thread in threads) { thread.Start(); running++; }
            initialized.Wait();
            if (error != null) throw new InvalidOperationException("Startup failed.", error);
            epoch = Stopwatch.GetTimestamp();
            for (int i = 0; i <= n; i++)
            {
                VerifyCpu(ownerCpu);
                if (i == warmup) cpu = process.TotalProcessorTime;
                // Standalone accounting control only. Remove scheduling and
                // cancellation as causes of lower allocation counts.
                if (full)
                {
                    int all = (1 << rows[i].Plan.Length) - 1;
                    if (!SpinWait.SpinUntil(() => Volatile.Read(ref rows[i].Published) == all ||
                        Volatile.Read(ref error) != null, TimeSpan.FromSeconds(30)))
                        throw new TimeoutException("Incomplete accounting control.");
                    if (error != null) throw new InvalidOperationException("Worker failed.", error);
                }
                else while (Stopwatch.GetTimestamp() < Tick(i)) Thread.SpinWait(64);
                var now = Stopwatch.GetTimestamp();
                if (i == warmup) start = now;
                var row = rows[i];
                row.StartSlipMs = Stopwatch.GetElapsedTime(Tick(i), now).TotalMilliseconds;
                // A later rank may finish first. Freeze all ready bits in one
                // read before sampling input and before releasing any worker.
                row.ReadyMask = Volatile.Read(ref row.Published);
                inputs[i] = trace[i];
                row.Actual = Mask(inputs[i]);
                int match = Array.IndexOf(row.Plan, row.Actual);
                row.Selected = match >= 0 && (row.ReadyMask & (1 << match)) != 0 ? match : -1;
                if (row.Selected >= 0)
                {
                    pictures[row.Selected].CopyTo(chosen, 0);
                    row.InputToPictureMs = Stopwatch.GetElapsedTime(now).TotalMilliseconds;
                }
                if (i < n) rows[i + 1].Plan = windowed?.Observe(inputs[i]) ?? planner.Observe(inputs[i]);
                Volatile.Write(ref latest, i);
                foreach (var wake in wakes) wake.Set();
                owner.SubmitInput(inputs[i]);
                owner.ExecuteFrame();
                row.OwnerMs = Stopwatch.GetElapsedTime(now).TotalMilliseconds;
                if (row.Selected < 0)
                {
                    owner.Framebuffer.Span.CopyTo(chosen);
                    row.InputToPictureMs = Stopwatch.GetElapsedTime(now).TotalMilliseconds;
                }
                if (i == warmup + 3) gate.Set();
                truth[i].Check(owner, i);
                if (Convert.ToHexString(SHA256.HashData(MemoryMarshal.AsBytes(chosen))) != truth[i].Video)
                    throw new InvalidDataException($"Incorrect selected picture at {i}.");
            }
            finish = Stopwatch.GetTimestamp();
            cpu = process.TotalProcessorTime - cpu;
            if (!Save(owner).AsSpan().SequenceEqual(end)) throw new InvalidDataException("Owner state differs.");
        }
        finally
        {
            if (Volatile.Read(ref latest) < n) Volatile.Write(ref cancel, true);
            gate.Set();
            foreach (var wake in wakes) wake.Set();
            for (int i = 0; i < running; i++) threads[i].Join();
            foreach (var wake in wakes) wake.Dispose();
        }
        if (error != null) throw new InvalidOperationException("Branch trial failed.", error);
        var samples = rows[(warmup + 1)..];
        if (stall && samples.Take(3).Any(r => r.Selected >= 0))
            throw new InvalidDataException("Blocked worker produced a selection.");
        return new {
            WorkerCpus = parallelCpus, Stopwatch.Frequency, FullPlanControl = full,
            ForcedStall = stall, Samples = samples,
            TopCorrect = samples.Count(r => r.Plan[0] == r.Actual),
            Covered = samples.Count(r => r.Plan.Contains(r.Actual)),
            Hits = samples.Count(r => r.Selected >= 0),
            AlternateHits = samples.Count(r => r.Selected > 0),
            OwnerLate = samples.Count(r => r.StartSlipMs + r.OwnerMs > budget),
            CpuCorePercent = 100 * cpu.TotalSeconds / Stopwatch.GetElapsedTime(start, finish).TotalSeconds
        };
    }
}
