// Copyright (C) 2026 Ilkka Lehtoranta. SPDX-License-Identifier: MIT
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using CopperMod.Amiga.Lightweight;
using Machine = CopperMod.Amiga.Lightweight.LightweightA500Machine;
using static Replay;

internal static class Paced
{
    private sealed class Picture(int size)
    {
        internal readonly int[] Pixels = new int[size];
        internal int Index = -1;
        internal long Ready;
    }

    private struct Row
    {
        public int Index { get; set; }
        public bool Edge { get; set; }
        public bool Restored { get; set; }
        public Cost Restore { get; set; }
        public Cost Checkpoint { get; set; }
        public double? ReadyMs { get; set; }
        public Cost Owner { get; set; }
        public double StartSlipMs { get; set; }
        public double DecisionSlipMs { get; set; }
        public int Received { get; set; }
        public string Choice { get; set; }
        public bool WrongPicture { get; set; }
        public int Actual { get; set; }
        public int Forecast { get; set; }
        public bool WrongForecast { get; set; }
        public int Presented { get; set; }
        public int Step { get; set; }
    }

    internal static object Run(Func<Machine> resume, Signature[] truth, Signature[] predictions,
        byte[] end, int warmup, double budget, int? ownerCpu, int? workerCpu, bool stall,
        LightweightInputState[]? trace = null, bool adaptive = false)
    {
        int n = predictions.Length;
        var predictor = new ButtonPredictor(adaptive);
        var forecasts = new LightweightInputState[n];
        LightweightInputState Read(int i) => trace == null ? Input(i) : trace[i];
        static int Mask(LightweightInputState s) => s.MouseButtons | s.JoystickPort1;
        using var owner = resume();
        using var work = new AutoResetEvent(false);
        using var initialized = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim(!stall);
        var inputs = new LightweightInputState[n + 1];
        var rows = new Row[n];
        int latest = -1;
        bool cancel = false;
        Exception? error = null;
        int size = owner.Framebuffer.Length;
        // Three exclusive buffers. Neither side reads the mailbox until it
        // has exchanged its private buffer for the one in the mailbox.
        var mailbox = new Picture(size);
        var front = new Picture(size);
        long epoch = 0;
        long Tick(int i) => epoch + (long)Math.Round(i * budget * Stopwatch.Frequency / 1000);
        void Worker()
        {
            Machine? m = null;
            try
            {
                if (workerCpu.HasValue) Pin(workerCpu.Value);
                m = resume();
                var back = new Picture(size);
                using var buffer = new MemoryStream();
                bool predicted = false;
                initialized.Set();
                for (int i = 0; i <= n; i++)
                {
                    while (Volatile.Read(ref latest) < i && !Volatile.Read(ref cancel)) work.WaitOne();
                    if (Volatile.Read(ref cancel)) return;
                    VerifyCpu(workerCpu);
                    if (predicted && inputs[i] != forecasts[i - 1])
                    {
                        var start = Stamp.Now();
                        buffer.Position = 0;
                        var next = m.CreateStateCandidate(buffer);
                        m.Dispose();
                        m = next;
                        if (i < n)
                        {
                            rows[i].Restore = start.Stop();
                            rows[i].Restored = true;
                        }
                        predicted = false;
                    }
                    if (!predicted)
                    {
                        m.SubmitInput(inputs[i]);
                        m.ExecuteFrame();
                    }
                    truth[i].Check(m, i);
                    if (i == n) break;
                    // Replay all confirmed inputs. Never build a queue of
                    // predictions for presentation instants already passed.
                    predicted = false;
                    if (stall && i == warmup) release.Wait();
                    if (Volatile.Read(ref latest) > i) continue;
                    var save = Stamp.Now();
                    buffer.SetLength(0);
                    m.SaveState(buffer);
                    rows[i].Checkpoint = save.Stop();
                    m.SubmitInput(forecasts[i]);
                    m.ExecuteFrame();
                    predicted = true;
                    m.Framebuffer.Span.CopyTo(back.Pixels);
                    back.Index = i;
                    back.Ready = Stopwatch.GetTimestamp();
                    rows[i].ReadyMs = Stopwatch.GetElapsedTime(Tick(i), back.Ready).TotalMilliseconds;
                    back = Interlocked.Exchange(ref mailbox, back);
                    predictions[i].Check(m, i + 1);
                }
                if (!Save(m).AsSpan().SequenceEqual(end))
                    throw new InvalidDataException("Paced worker final checkpoint differs.");
            }
            catch (Exception ex) { error = ex; }
            finally { m?.Dispose(); initialized.Set(); }
        }

        var thread = new Thread(Worker) { IsBackground = true, Name = "Paced prediction" };
        thread.Start();
        try
        {
            initialized.Wait();
            if (error != null) throw new InvalidOperationException("Worker initialization failed.", error);
            epoch = Stopwatch.GetTimestamp();
            for (int i = 0; i < n; i++)
            {
                VerifyCpu(ownerCpu);
                ref var row = ref rows[i];
                row.Index = i;
                var start = Stamp.Now();
                row.StartSlipMs = Stopwatch.GetElapsedTime(Tick(i), start.Tick).TotalMilliseconds;
                inputs[i] = Read(i);
                forecasts[i] = predictor.Next(inputs[i]);
                row.Actual = Mask(inputs[i]);
                row.Forecast = Mask(forecasts[i]);
                row.Edge = i > 0 && inputs[i] != inputs[i - 1];
                bool correction = i > 0 && inputs[i] != forecasts[i - 1];
                Volatile.Write(ref latest, i);
                work.Set();
                owner.SubmitInput(inputs[i]);
                owner.ExecuteFrame();
                row.Owner = start.Stop();
                long deadline = Tick(i + 1);
                // Only the presentation clock paces the owner. Never poll
                // for a result or wait for worker progress.
                while (Stopwatch.GetTimestamp() < deadline) Thread.SpinWait(64);
                front.Index = -1;
                front = Interlocked.Exchange(ref mailbox, front);
                row.Received = front.Index;
                row.Choice = correction ? (adaptive ? "Correction" : "Edge") : front.Index < 0 ? "Missing" :
                    front.Index != i ? "Stale" : front.Ready > deadline ? "Late" : "Predicted";
                bool use = row.Choice == "Predicted";
                ReadOnlySpan<int> selected = use ? front.Pixels : owner.Framebuffer.Span;
                row.DecisionSlipMs = Stopwatch.GetElapsedTime(deadline).TotalMilliseconds;
                if (stall && i == warmup + 2) release.Set();
                // Verification after selection. Future input never selects a picture.
                row.WrongForecast = forecasts[i] != Read(i + 1);
                row.WrongPicture = use && row.WrongForecast;
                row.Presented = i + (use ? 1 : 0);
                row.Step = i == 0 ? 1 : row.Presented - rows[i - 1].Presented;
                truth[i].Check(owner, i);
                if (Convert.ToHexString(SHA256.HashData(MemoryMarshal.AsBytes(selected))) !=
                    (use ? predictions[i] : truth[i]).Video)
                    throw new InvalidDataException($"Selected picture mismatch at {i}.");
            }
            release.Set();
            inputs[n] = Read(n);
            Volatile.Write(ref latest, n);
            work.Set();
            owner.SubmitInput(inputs[n]);
            owner.ExecuteFrame();
            if (!Save(owner).AsSpan().SequenceEqual(end))
                throw new InvalidDataException("Paced owner final checkpoint differs.");
        }
        finally
        {
            if (Volatile.Read(ref latest) < n) Volatile.Write(ref cancel, true);
            release.Set();
            work.Set();
            thread.Join();
        }
        if (error != null) throw new InvalidOperationException("Paced worker failed.", error);
        var samples = rows[warmup..];
        if (stall && samples.Take(3).Any(r => r.Choice == "Predicted"))
            throw new InvalidDataException("Forced stall did not fall back.");
        for (int i = warmup; i < n; i++)
            if (rows[i].Restored != (rows[i - 1].WrongForecast && rows[i - 1].ReadyMs.HasValue))
                throw new InvalidDataException($"Unexpected recovery at {i}.");
        return new {
            ForcedStall = stall, Samples = samples,
            PreviousPresented = rows[warmup - 1].Presented,
            PreviousForecast = rows[warmup - 1].Forecast,
            PreviousBuilt = rows[warmup - 1].ReadyMs.HasValue,
            ForecastErrors = samples.Count(r => r.WrongForecast),
            Repeated = samples.Count(r => r.Step == 0),
            Skipped = samples.Count(r => r.Step == 2),
            Fallbacks = samples.Count(r => r.Choice != "Predicted"),
            Incorrect = samples.Count(r => r.WrongPicture),
            OwnerLate = samples.Count(r => r.StartSlipMs + r.Owner.Ms > budget),
            Restores = samples.Count(r => r.Restored),
            Stale = samples.Count(r => r.Received >= 0 && r.Received != r.Index)
        };
    }
}
