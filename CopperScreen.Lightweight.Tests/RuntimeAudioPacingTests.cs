using Copper68k;
using CopperScreen;

namespace CopperScreen.Tests;

public sealed class RuntimeAudioPacingTests
{
    [Fact]
    public void AdaptiveCpuClockRequiresSustainedHeadroomAndBacksOffOnAudioPressure()
    {
        var clock = new CopperScreenAdaptiveCpuClock();
        for (var field = 0; field < 12; field++)
            Assert.Null(clock.ObserveField(0.25, audioLow: false, cpuIdle: true));
        for (var field = 0; field < 3; field++)
            Assert.Null(clock.ObserveField(0.55, audioLow: false, cpuIdle: false));
        Assert.Null(clock.ObserveField(0.55, audioLow: true, cpuIdle: false));
        for (var field = 0; field < 3; field++)
            Assert.Null(clock.ObserveField(0.55, audioLow: false, cpuIdle: false));
        Assert.Equal(10, clock.ObserveField(0.55, audioLow: false, cpuIdle: false));
        Assert.Equal(9, clock.ObserveField(0.85, audioLow: true, cpuIdle: false));
        Assert.Equal(4, clock.ObserveField(1.7, audioLow: false, cpuIdle: false));
        Assert.Equal(2, clock.ObserveField(6.0, audioLow: false, cpuIdle: false));
        Assert.Null(clock.ObserveField(6.0, audioLow: false, cpuIdle: false));
        clock.Reset();
        Assert.Equal(4, clock.ObserveField(1.5, audioLow: false, cpuIdle: false));
    }

    [Theory]
    [InlineData(true, 10, 10)]
    [InlineData(false, 10, null)]
    [InlineData(true, 11, null)]
    public void AdaptiveCpuClockUsesTheShortRampOnlyForCompiledWorkWithAudioReserve(
        bool audioReserveHealthy, int fallbackPerField, int? expectedMultiplier)
    {
        var clock = new CopperScreenAdaptiveCpuClock();
        for (var field = 1; field <= 2; field++)
        {
            var jit = new M68kJitStatistics(1, 90 * field, fallbackPerField * field, 0);
            Assert.Equal(field == 1 ? null : expectedMultiplier,
                clock.ObserveField(0.55, audioLow: false, cpuIdle: false, audioReserveHealthy, jit));
        }
    }

    [Fact]
    public void AdaptiveCpuClockRebasesTheShortRampOnTheReceivingCore()
    {
        var clock = new CopperScreenAdaptiveCpuClock();
        Assert.Null(clock.ObserveField(0.55, false, false, true, new M68kJitStatistics(1, 900, 100, 0)));
        using var buffer = new MemoryStream();
        clock.Capture().Write(new BinaryWriter(buffer));
        buffer.Position = 0;
        var state = CopperScreenAdaptiveCpuClock.Checkpoint.Read(new BinaryReader(buffer), 8, hasProgress: true);
        var restored = new CopperScreenAdaptiveCpuClock();
        restored.Restore(state, new M68kJitStatistics(1, 3, 110, 0));
        Assert.Equal(10, restored.ObserveField(0.55, false, false, true, new M68kJitStatistics(1, 93, 120, 0)));
    }

    [Fact]
    public void AdaptiveCpuClockAcceptsOlderCheckpointsWithoutProgress()
    {
        using var buffer = new MemoryStream([10, 0, 0, 0, 42]);
        var state = CopperScreenAdaptiveCpuClock.Checkpoint.Read(new BinaryReader(buffer), 10, hasProgress: false);
        Assert.Equal(new CopperScreenAdaptiveCpuClock.Checkpoint(10, 0, 0, false), state);
        Assert.Equal(42, buffer.ReadByte());
    }

    [Theory]
    [InlineData(0, 1, 0, 0)]
    [InlineData(1, 1, 0, 0)]
    [InlineData(16385, 1, 0, 0)]
    [InlineData(8, 4, 0, 0)]
    [InlineData(8, 2, 2, 0)]
    [InlineData(8, 0, 1, 0)]
    [InlineData(8, 0, 0, 2)]
    public void AdaptiveCpuClockRejectsInvalidCheckpoints(int multiplier, byte headroom, byte compiled, byte expired)
    {
        using var buffer = new MemoryStream();
        using var writer = new BinaryWriter(buffer);
        writer.Write(multiplier);
        writer.Write(headroom);
        writer.Write(compiled);
        writer.Write(expired);
        buffer.Position = 0;
        Assert.Throws<InvalidDataException>(() =>
            CopperScreenAdaptiveCpuClock.Checkpoint.Read(new BinaryReader(buffer), multiplier, hasProgress: true));
    }

    [Fact]
    public void AdaptiveCpuClockDropsCompiledHeadroomOnAnOverBudgetField()
    {
        var clock = new CopperScreenAdaptiveCpuClock();
        Assert.Null(Observe(0.55, 1));
        Assert.Null(Observe(0.80, 2));
        Assert.Null(Observe(0.55, 3));
        Assert.Equal(10, Observe(0.55, 4));
        Assert.Equal(8, clock.ObserveField(0.95, audioLow: true, cpuIdle: false));

        int? Observe(double workFraction, int field) => clock.ObserveField(workFraction,
            audioLow: false, cpuIdle: false, audioReserveHealthy: true, new M68kJitStatistics(1, 90 * field, 0, 0));
    }

    [Fact]
    public void AdaptiveCpuClockStopsIncreasingAtTheBoostCeiling()
    {
        var clock = new CopperScreenAdaptiveCpuClock();
        var multiplier = CopperScreenAdaptiveCpuClock.InitialMultiplier;
        for (var field = 1; field <= 100; field++)
        {
            var jit = new M68kJitStatistics(1, 90 * field, 0, 0);
            multiplier = clock.ObserveField(0.55, audioLow: false, cpuIdle: false, audioReserveHealthy: true, jit) ?? multiplier;
        }
        Assert.Equal(16384, multiplier);
    }

    [Theory]
    [InlineData(50, 20.0)]
    [InlineData(60, 16.666667)]
    public void PresentationUsesTheEmulatedFieldInterval(double hz, double expectedMilliseconds)
    {
        using var runtime = CopperScreenRuntime.CreateForTests(new ControlledSession(hz));
        Assert.Equal(expectedMilliseconds, runtime.CurrentState.FieldMilliseconds, 5);
    }

    [Fact]
    public async Task PausePublishesStateWhenPresentationAndAudioQueuesAreFull()
    {
        using var sink = new ControlledSink();
        var session = new ControlledSession(50);
        using var runtime = CopperScreenRuntime.CreateForTests(session, sink);
        runtime.Start();
        Assert.True(sink.Full.Wait(TimeSpan.FromSeconds(5)));
        Assert.Equal(2, runtime.CurrentState.PresentationQueueDepth);
        var result = await runtime.TogglePausedAsync().WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(result.Success);
        Assert.True(result.State.IsPaused);
        Assert.True(SpinWait.SpinUntil(() => runtime.CurrentState.IsPaused, TimeSpan.FromSeconds(5)),
            "A full video queue stranded the pause snapshot with no further guest frame to publish it.");
        Assert.Equal(Reserve, session.Fields);
        Assert.Equal(Reserve, sink.QueuedBufferCount);
    }

    private static int Reserve => (int)typeof(CopperScreenRuntime).GetField("AudioOutputBufferCount",
        System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.GetRawConstantValue()!;
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RunningCommandPublicationCannotHoldPcmRefill(bool lockAfterCopy)
    {
        using var sink = new ControlledSink();
        using var copied = new ManualResetEventSlim();
        using var proceed = new ManualResetEventSlim();
        var session = new ControlledSession(50);
        using var runtime = CopperScreenRuntime.CreateForTests(session, sink);
        var gate = typeof(CopperScreenRuntime).GetField("_presentationSync",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(runtime)!;
        try
        {
            runtime.Start();
            Assert.True(sink.Full.Wait(TimeSpan.FromSeconds(5)));
            long seen = 0;
            while (runtime.TryAcquireNextPresentationFrame(ref seen) is { } lease) lease.Dispose();
            Task<CopperScreenCommandResult>? command = null;
            if (lockAfterCopy)
            {
                var captures = 0;
                session.BeforeCapture = () =>
                {
                    if (Interlocked.Increment(ref captures) != 2) return;
                    copied.Set(); Assert.True(proceed.Wait(TimeSpan.FromSeconds(5)));
                };
                command = runtime.PulsePrimaryFireAsync();
                Assert.True(copied.Wait(TimeSpan.FromSeconds(5)));
            }
            lock (gate)
            {
                command ??= runtime.PulsePrimaryFireAsync();
                Assert.True(SpinWait.SpinUntil(() => command.IsCompleted, TimeSpan.FromSeconds(5)));
                Assert.True(command.IsCompletedSuccessfully);
                sink.Full.Reset(); proceed.Set(); sink.ConsumeFourBuffers();
                Assert.True(sink.Full.Wait(TimeSpan.FromSeconds(3)), "Running command publication held PCM behind the UI lock.");
                Assert.Equal(Reserve + 4, session.Fields);
            }
            runtime.Stop();
            Assert.Equal(Enumerable.Range(5, 4).SelectMany(n => Enumerable.Repeat((float)n, 4)), sink.ConsumeFourBuffers());
        }
        finally { proceed.Set(); runtime.Stop(); }
    }
    [Fact]
    public void BlockedUiDispatcherCannotStrandPcmProducer()
    {
        var dispatcher = Avalonia.Threading.Dispatcher.CurrentDispatcher;
        var gate = typeof(Avalonia.Threading.Dispatcher).GetProperty("InstanceLock",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(dispatcher)!;
        Action post = () => dispatcher.Post(() => { }, Avalonia.Threading.DispatcherPriority.Background);
        var type = typeof(CopperScreenRuntime).Assembly.GetType("CopperScreen.CopperScreenFrameNotification");
        object? notifier = null;
        Action signal = post; // Retained pre-fix package posts directly on the PCM owner.
        if (type != null)
        {
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
            notifier = type.GetConstructor(flags, null, [typeof(Action)], null)!.Invoke([post]);
            signal = type.GetMethod("Signal", flags)!.CreateDelegate<Action>(notifier);
        }
        using var sink = new ControlledSink();
        var session = new ControlledSession(50);
        using var runtime = CopperScreenRuntime.CreateForTests(session, sink);
        runtime.FramePublished += signal;
        try
        {
            lock (gate)
            {
                runtime.Start();
                Assert.True(sink.Full.Wait(TimeSpan.FromSeconds(3)), "UI dispatch held the PCM producer before its reserve could fill.");
                Assert.Equal(Reserve, session.Fields);
            }
            runtime.Stop();
            Assert.Equal(Enumerable.Range(1, 4).SelectMany(n => Enumerable.Repeat((float)n, 4)), sink.ConsumeFourBuffers());
        }
        finally { runtime.Stop(); (notifier as IDisposable)?.Dispose(); dispatcher.RunJobs(); }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void UiPresentationLockCannotHoldAudioProducer(bool lockDuringPublication)
    {
        using var sink = new ControlledSink();
        using var rendering = new ManualResetEventSlim();
        using var proceed = new ManualResetEventSlim();
        var session = new ControlledSession(50);
        if (lockDuringPublication) session.BeforeRender = () => { rendering.Set(); Assert.True(proceed.Wait(TimeSpan.FromSeconds(5))); };
        using var runtime = CopperScreenRuntime.CreateForTests(session, sink);
        var gate = typeof(CopperScreenRuntime).GetField("_presentationSync",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(runtime)!;
        try
        {
            runtime.Start();
            if (lockDuringPublication) Assert.True(rendering.Wait(TimeSpan.FromSeconds(5)));
            else Assert.True(sink.Full.Wait(TimeSpan.FromSeconds(5)));
            lock (gate)
            {
                sink.Full.Reset();
                if (lockDuringPublication) proceed.Set();
                else sink.ConsumeFourBuffers();
                Assert.True(sink.Full.Wait(TimeSpan.FromSeconds(3)), "A UI-owned presentation lock stopped PCM refill.");
                Assert.Equal(lockDuringPublication ? Reserve : Reserve + 4, session.Fields);
                Assert.Equal(session.Fields, session.Framebuffer[0]); // Complete pixel work still runs.
            }
            runtime.Stop();
            var first = lockDuringPublication ? 1 : 5;
            Assert.Equal(Enumerable.Range(first, 4).SelectMany(n => Enumerable.Repeat((float)n, 4)), sink.ConsumeFourBuffers());
        }
        finally { proceed.Set(); runtime.Stop(); }
    }
#if COPPERSCREEN_INSTALLED_TESTS
    [Fact]
    public async Task TimelineExportLeavesOwnerAvailableForNormalShutdownSave()
    {
        using var sink = new ControlledSink();
        using var runtime = CopperScreenRuntime.CreateForTests(new ControlledSession(50), sink);
        var path = Path.Combine(Path.GetTempPath(), "copperscreen-timeline-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            runtime.Start();
            Assert.True(sink.Full.Wait(TimeSpan.FromSeconds(5)));
            Assert.True((await runtime.TogglePausedAsync().WaitAsync(TimeSpan.FromSeconds(5))).Success);
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
            var export = typeof(CopperScreenRuntime).GetMethod("DiagnosticWriteAudioTimelineAsync", flags);
            if (export != null) await ((Task)export.Invoke(runtime, [path])!).WaitAsync(TimeSpan.FromSeconds(5));
            else typeof(CopperScreenRuntime).GetMethod("DiagnosticWriteAudioTimeline", flags)!.Invoke(runtime, [path]);
            Assert.True(File.Exists(path));
            // The normal close path still requires commands on this owner after export.
            Assert.True((await runtime.TogglePausedAsync().WaitAsync(TimeSpan.FromSeconds(3))).Success);
            Assert.Null(runtime.CurrentState.FaultMessage);
        }
        finally { runtime.Stop(); File.Delete(path); }
    }
#endif
    [Theory]
    [InlineData("default", null, 10)]
    [InlineData("a1200-aga-pal", "2", 10)]
    [InlineData("a1200-aga-pal", "3", 10)]
    [InlineData("default", "2", 10)]
    [InlineData("lightweight-a500-ntsc-kickstart13", "2", 10)]
    [InlineData("default", "3", 10)]
    [InlineData("default", "04", 10)]
    [InlineData("default", "11", 10)]
    [InlineData("default", "4", 4)]
    [InlineData("lightweight-a500-ntsc-kickstart13", "9", 9)]
    [InlineData("a1200-aga-pal", "4", 10)]
    public void WolfReserveIsRestrictedToFixedClockA500(string profile, string? fields, int expected)
    {
        var options = CopperScreenStartupOptions.Parse(["--profile", profile], AppContext.BaseDirectory);
        Assert.Equal((expected, false), CopperScreenRuntime.ResolveWolfOutput(options, fields, null));
        Assert.Equal((fields is "2" or "3" or "4" && profile != "a1200-aga-pal" ? fields[0] - '0' : 10, false),
            CopperScreenRuntime.ResolveSunshineOutput(options, fields));
        var reserve = CopperScreenRuntime.ResolveSunshineOutput(options, fields).AudioFields;
        Assert.Equal((reserve, reserve is 2 or 3), CopperScreenRuntime.ResolveSunshineOutput(options, fields, "1"));
        Assert.Equal((reserve, false), CopperScreenRuntime.ResolveSunshineOutput(options, fields, "01"));
        Assert.Equal((reserve, false), CopperScreenRuntime.ResolveSunshineOutput(options, fields, "2"));
        Assert.Equal(profile == "lightweight-a500-ntsc-kickstart13" && fields == "2",
            CopperScreenRuntime.UseSunshineCadence(options, reserve, "2"));
        Assert.False(CopperScreenRuntime.UseSunshineCadence(options, reserve, "1"));
        Assert.Equal((expected, profile != "a1200-aga-pal"), CopperScreenRuntime.ResolveWolfOutput(options, fields, "1"));
    }

    [Theory]
    [InlineData(10)]
    [InlineData(2)]
    [InlineData(4)]
    public void NewNativeSinkReceivesItsCompleteReserveBeforePlaybackStarts(int capacity)
    {
        using var sink = new ControlledSink(capacity) { ClockRunning = false, Prefilling = true };
        var session = new ControlledSession(50);
        using var runtime = CopperScreenRuntime.CreateForTests(session, sink);
        runtime.Start();
        Assert.True(sink.Primed.Wait(TimeSpan.FromSeconds(5)), "A ready native device could not prime before its first callback.");
        runtime.Stop();
        Assert.Equal(Enumerable.Range(1, capacity).SelectMany(n => Enumerable.Repeat((float)n, 4)), sink.PrimedSamples);
        Assert.Equal(0, runtime.CurrentState.AudioSubmitFailures);
        Assert.Null(runtime.CurrentState.FaultMessage);
    }

    [Fact]
    public async Task StoppedSinkDemandIsServicedWithoutBlockingCommandsOrChangingGuestOrder()
    {
        using var sink = new ControlledSink();
        var session = new ControlledSession();
        using var runtime = CopperScreenRuntime.CreateForTests(session, sink);
        runtime.Start();
        Assert.True(sink.Full.Wait(TimeSpan.FromSeconds(5)));
        Assert.True((await runtime.TogglePausedAsync().WaitAsync(TimeSpan.FromSeconds(5))).Success);
        Assert.True((await runtime.TogglePausedAsync().WaitAsync(TimeSpan.FromSeconds(5))).Success);
        sink.RequestRecovery(); // No callback/event arrives to wake the full sink.
        Assert.True(sink.RecoveryHandled.Wait(TimeSpan.FromSeconds(5)), "A full stopped sink stranded the runtime without servicing recovery.");
        Assert.True(sink.Full.Wait(TimeSpan.FromSeconds(5)));
        runtime.Stop();
        Assert.NotEqual(Environment.CurrentManagedThreadId, sink.RecoveryThreadId);
        Assert.Equal(new float[16], sink.RecoveredSamples); // Pause retired all pre-pause PCM.
        Assert.Equal(2 * Reserve, session.Fields);
        Assert.Equal(Enumerable.Range(Reserve + 1, 4).SelectMany(n => Enumerable.Repeat((float)n, 4)), sink.ConsumeFourBuffers());
        Assert.Equal(0, runtime.CurrentState.AudioSubmitFailures);
        runtime.Stop();
        Assert.Null(runtime.CurrentState.FaultMessage);
    }

    [Theory]
    [InlineData(10)]
    [InlineData(2)]
    [InlineData(4)]
    public async Task SinkConsumptionRefillsTheExistingReserveWithoutAVideoDeadline(int capacity)
    {
        // Artificial slow video clock makes an independent video gate observable
        // without a tight wall-time performance assertion. The sink owns demand.
        using var sink = new ControlledSink(capacity);
        var session = new ControlledSession();
        using var runtime = CopperScreenRuntime.CreateForTests(session, sink);
        runtime.Start();
        Assert.True(sink.Full.Wait(TimeSpan.FromSeconds(5)), "Initial audio reserve never filled.");
        Assert.Equal(capacity, sink.QueuedBufferCount);
        Assert.Equal(capacity, session.Fields);

        var received = new List<float>();
        for (var i = 0; i < 4; i++)
        {
            sink.Full.Reset();
            received.AddRange(sink.ConsumeBuffers(Math.Min(capacity, 4)));
            Assert.True(sink.Full.Wait(TimeSpan.FromSeconds(5)), "Sink demand was gated by the video clock.");
            Assert.Equal(capacity, sink.QueuedBufferCount);
        }
        // Complete generated PCM stays in sequence; no repeated/stretched samples.
        Assert.Equal(Enumerable.Range(1, 4 * Math.Min(capacity, 4)).SelectMany(n => Enumerable.Repeat((float)n, 4)), received);
        Assert.Equal(capacity + 4 * Math.Min(capacity, 4), session.Fields);
        Assert.Equal(0, runtime.CurrentState.AudioSubmitFailures);
        Assert.True((await runtime.TogglePausedAsync().WaitAsync(TimeSpan.FromSeconds(5))).Success);
        runtime.Stop(); // A full audio sink must not prevent command/stop wakeup.
        Assert.Null(runtime.CurrentState.FaultMessage);
    }

    [Theory]
    [InlineData(10, false)]
    [InlineData(4, true)]
    public async Task UnavailableAudioClockDoesNotFreezeGuestAndRecoveryDropsStaleAudio(int capacity, bool latest)
    {
        using var sink = new ControlledSink(capacity);
        var session = new ControlledSession(50);
        using var runtime = CopperScreenRuntime.CreateForTests(session, sink, latestFrameOnly: latest);
        runtime.Start();
        Assert.True(sink.Full.Wait(TimeSpan.FromSeconds(5)));
        sink.ClockRunning = false; // Full queue; device cannot deliver any callback.
        Assert.True(SpinWait.SpinUntil(() => Volatile.Read(ref session.Fields) >= capacity + 4, TimeSpan.FromSeconds(5)),
            "An absent audio endpoint froze the guest behind its full PCM queue.");
        Assert.True((await runtime.TogglePausedAsync().WaitAsync(TimeSpan.FromSeconds(5))).Success);
        var pausedAt = Volatile.Read(ref session.Fields);
        await Task.Delay(100);
        Assert.Equal(pausedAt, Volatile.Read(ref session.Fields));
        Assert.True(runtime.CurrentState.IsPaused);
        Assert.Equal(0, runtime.CurrentState.AudioSubmitFailures);
        sink.Full.Reset();
        // A returning consumer releases discarded pre-outage slots; no stale PCM plays.
        Assert.Equal(new float[16], sink.ConsumeFourBuffers());
        sink.ClockRunning = true;
        Assert.True((await runtime.TogglePausedAsync().WaitAsync(TimeSpan.FromSeconds(5))).Success);
        Assert.True(sink.Full.Wait(TimeSpan.FromSeconds(5)));
        Assert.All(sink.ConsumeFourBuffers(), sample => Assert.True(sample > pausedAt));
        runtime.Stop();
        Assert.Null(runtime.CurrentState.FaultMessage);
    }
    [Fact]
    public async Task PausedStartRecordsEveryGuestFieldAcrossAnAudioRefillAndPresentationDrops()
    {
        var directory = Directory.CreateTempSubdirectory("record-refill-");
        try
        {
            using var sink = new ControlledSink();
            var session = new ControlledSession(50);
            using var runtime = CopperScreenRuntime.CreateForTests(session, sink);
            runtime.Start(paused: true);
            var timeout = TimeSpan.FromSeconds(10);
            var path = Path.Combine(directory.FullName, "full.mkv");
            Assert.False((await runtime.StartRecordingAsync(path + ".avi").WaitAsync(timeout)).Success);
            Assert.False(runtime.Recording);
            Assert.True((await runtime.StartRecordingAsync(path).WaitAsync(timeout)).Success);
            Assert.True((await runtime.TogglePausedAsync().WaitAsync(timeout)).Success);
            Assert.True(sink.Full.Wait(timeout));
            Assert.True((await runtime.TogglePausedAsync().WaitAsync(timeout)).State.IsPaused);
            Assert.Equal(Reserve, session.Fields);
            Assert.True(runtime.Recording);
            var result = await runtime.StopRecordingAsync().WaitAsync(timeout);
            Assert.True(result.Success, result.Message);
            Assert.False(runtime.Recording);
            Assert.True(runtime.CurrentState.PresentationQueueDepth < Reserve);
            CheckAllPictures(await File.ReadAllBytesAsync(path));
            Assert.True((await runtime.SaveScreenshotAsync(Path.ChangeExtension(path, ".png")).WaitAsync(timeout)).Success);
            Assert.Null(runtime.CurrentState.FaultMessage);
        }
        finally { directory.Delete(recursive: true); }

        static void CheckAllPictures(ReadOnlySpan<byte> movie)
        {
            // Presentation retains only two fields. Match all ten complete PNGs in order.
            using var picture = new MemoryStream();
            for (var field = 1; field <= Reserve; field++)
            {
                CopperScreenPng.Encode(picture, [field], 1, 1);
                var png = picture.GetBuffer().AsSpan(0, (int)picture.Length);
                var index = movie.IndexOf(png);
                Assert.True(index >= 0, $"Lost guest field {field}");
                movie = movie[(index + png.Length)..];
            }
            Assert.Equal(-1, movie.IndexOf("IHDR"u8));
        }
    }

    [Fact]
    public async Task EncoderFailureReportsOnceAndLeavesSessionUsable()
    {
        var directory = Directory.CreateTempSubdirectory("record-failure-");
        try
        {
            using var sink = new ControlledSink();
            // The muxer discovers an unsupported clock when encoding its first picture.
            using var runtime = CopperScreenRuntime.CreateForTests(new ControlledSession(0), sink);
            var timeout = TimeSpan.FromSeconds(10);
            var reported = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            var count = 0;
            runtime.RecordingFailed += (source, message) =>
            {
                if (source != runtime) return;
                Interlocked.Increment(ref count);
                reported.TrySetResult(message);
            };
            runtime.Start(paused: true);
            var path = Path.Combine(directory.FullName, "failed.mkv");
            Assert.True((await runtime.StartRecordingAsync(path).WaitAsync(timeout)).Success);
            Assert.True((await runtime.TogglePausedAsync().WaitAsync(timeout)).Success);
            Assert.True(sink.Full.Wait(timeout));
            Assert.True((await runtime.TogglePausedAsync().WaitAsync(timeout)).State.IsPaused);
            var reason = await reported.Task.WaitAsync(timeout);
            Assert.Contains("Video capture failed", reason);
            Assert.False(runtime.Recording);
            var stopped = await runtime.StopRecordingAsync().WaitAsync(timeout);
            Assert.False(stopped.Success);
            Assert.Equal(reason, stopped.Message);
            Assert.Equal("No recording is active.", (await runtime.StopRecordingAsync().WaitAsync(timeout)).Message);
            Assert.False(File.Exists(path));
            Assert.True((await runtime.SaveScreenshotAsync(Path.ChangeExtension(path, ".png")).WaitAsync(timeout)).Success);
            Assert.Null(runtime.CurrentState.FaultMessage);
            Assert.Equal(1, count);
        }
        finally { directory.Delete(recursive: true); }
    }

    [Theory]
    [InlineData(4, false, 1)]
    [InlineData(3, true, 11)]
    [InlineData(2, true, 10)]
    [InlineData(4, true, 12)]
    [InlineData(10, true, 18)]
    public void DelayedPresentationWithSteadyAudioDemand(int capacity, bool latest, int firstVisible)
    {
        using var sink = new ControlledSink(capacity);
        var session = new ControlledSession(50);
        using var runtime = CopperScreenRuntime.CreateForTests(session, sink, latestFrameOnly: latest);
        long seen = 0;
        using var held = runtime.TryAcquireNextPresentationFrame(ref seen);
        Assert.NotNull(held);
        runtime.Start();
        Assert.True(sink.Full.Wait(TimeSpan.FromSeconds(5)));
        for (int i = 1; i <= 8; i++)
        {
            sink.Full.Reset();
            Assert.Equal(Enumerable.Repeat((float)i, 4), sink.ConsumeBuffers(1));
            Assert.True(sink.Full.Wait(TimeSpan.FromSeconds(5)));
        }
        runtime.Stop();
        Assert.Equal(capacity + 8, session.Fields);
        Assert.Equal(0, held.Framebuffer[0]);
        using var resumed = runtime.TryAcquireNextPresentationFrame(ref seen);
        Assert.NotNull(resumed);
        Assert.Equal(firstVisible, resumed.Framebuffer[0]);
        Assert.Equal(latest ? 0 : 1, resumed.State.PresentationQueueDepth);
        Assert.Equal(20, resumed.State.FieldMilliseconds);
        Assert.Equal(0, resumed.State.AudioSubmitFailures);
        Assert.Equal(Enumerable.Range(9, capacity).SelectMany(n => Enumerable.Repeat((float)n, 4)), sink.ConsumeBuffers(capacity));
    }

    private sealed class ControlledSink(int capacity = CopperScreenRuntime.AudioOutputBufferCount) : ICopperScreenAudioOutput
    {
        public int BufferCapacity { get; } = capacity;
        private readonly MiniaudioSampleQueue _queue = new(4, capacity);
        private readonly AutoResetEvent _available = new(false);
        public readonly ManualResetEventSlim Full = new();
        public readonly ManualResetEventSlim RecoveryHandled = new();
        public readonly ManualResetEventSlim Primed = new();
        public bool Prefilling;
        public bool NeedsPrefill => Prefilling;
        public float[]? PrimedSamples;
        private int _recoveryRequested;
        public volatile bool ClockRunning = true;
        public bool IsClockRunning => ClockRunning;
        public void DiscardQueuedSamples() => _queue.DiscardQueuedSamples();
        public int RecoveryThreadId;
        public float[]? RecoveredSamples;
        public void RequestRecovery() { Full.Reset(); Volatile.Write(ref _recoveryRequested, 1); }
        public void RecoverIfStalled()
        {
            if (Prefilling && _queue.QueuedBufferCount == BufferCapacity)
            {
                PrimedSamples = new float[BufferCapacity * 4];
                _queue.Dequeue(PrimedSamples);
                Prefilling = false;
                ClockRunning = true;
                Primed.Set();
            }
            if (Interlocked.Exchange(ref _recoveryRequested, 0) == 0) return;
            RecoveryThreadId = Environment.CurrentManagedThreadId;
            RecoveredSamples = ConsumeFourBuffers();
            RecoveryHandled.Set();
        }
        public WaitHandle BufferAvailable => _available;
        public int QueuedBufferCount => _queue.QueuedBufferCount;
        public bool Submit(ReadOnlySpan<float> samples)
        {
            var accepted = _queue.TryEnqueue(samples);
            if (QueuedBufferCount == BufferCapacity) Full.Set();
            return accepted;
        }
        public float[] ConsumeFourBuffers() => ConsumeBuffers(4);
        public float[] ConsumeBuffers(int count)
        {
            var samples = new float[count * 4];
            _queue.Dequeue(samples);
            _available.Set();
            return samples;
        }
        public void Dispose() { _available.Dispose(); Full.Dispose(); RecoveryHandled.Dispose(); Primed.Dispose(); }
    }

    private sealed class ControlledSession(double videoHz = 1d / 60) : ICopperScreenSession
    {
        public int Fields;
        public Action? BeforeRender;
        public Action? BeforeCapture;
        public int Width => 1;
        public int Height => 1;
        public int[] Framebuffer { get; } = new int[1];
        public double VideoVBlankHz => videoHz;
        public CopperScreenPresentationGeometry PresentationGeometry => default;
        public CopperScreenEmulatorFrameTiming LastFrameTiming => default;
        public bool IsInterlaced => false;
        public int CompletedInterlaceField => 0;
        public string ProfileName => "Controlled audio pacing";
        public string DiskName => "None";
        public string? DiskPath => null;
        public string BaseDirectory => AppContext.BaseDirectory;
        public FloppyDriveAudioOptions FloppyDriveAudioOptions => default;
        public CopperScreenCpuState CpuState => default;
        public CopperScreenDebugSnapshot? DebugSnapshot => null;
        public string StatusText => "";
        public bool IsPaused { get; private set; }
        public bool IsWorkbenchHandoffPending => false;
        public bool IsDiskSwapPending => false;
        public bool IsPrimaryFirePressed => false;
        public bool AudioFilterEnabled => false;
        public int AudioFramesPerAppFrame(int sampleRate) => 2;
        public void RenderNextFrame(int[] destination) { BeforeRender?.Invoke(); Fields++; destination[0] = Fields; }
        public int RenderAudio(Span<float> destination, int sampleRate, int channels) { destination.Fill(Fields); return 2; }
        public void CaptureDriveStates(Span<CopperScreenDriveState> destination) { BeforeCapture?.Invoke(); destination.Clear(); }
        public void SetStatusText(string message) { }
        public void CaptureFatalException(Exception exception) => throw exception;
        public void Reset() { }
        public bool TogglePaused() => IsPaused = !IsPaused;
        public void PulsePrimaryFire(int frames) { }
        public void KeyDown(AmigaRawKey key) { }
        public void KeyUp(AmigaRawKey key) { }
        public void MoveMousePort(int x, int y) { }
        public void SetMousePortPosition(int x, int y) { }
        public void SetMousePresentationPosition(int x, int y) { }
        public void SetMouseButtons(bool primary, bool secondary) { }
        public void SetJoystickPort(bool up, bool down, bool left, bool right, bool primary, bool secondary) { }
        public void SetJoystickPort(int port, bool up, bool down, bool left, bool right, bool primary, bool secondary) { }
        public void SetInputOptions(CopperScreenInputOptions options) { }
        public void SetPresentationOptions(CopperScreenPresentationOptions options) { }
        public bool InsertLoadedDisk(string path, CopperScreenAdfImage disk, bool markChanged) => false;
        public bool InsertLoadedDisk(int drive, string path, CopperScreenAdfImage disk, bool markChanged) => false;
        public bool SetDriveWriteProtected(int drive, bool writeProtected) => false;
        public bool ConsumeCopperBenchRequest() => false;
        public bool LaunchCopperBenchPath(string path, out string message) { message = ""; return false; }
        public void QueueHostClipboardText(string text) { }
        public void QueueHostClipboardImage(ClipboardImage image) { }
        public bool TryTakeHostClipboardText(out string text) { text = ""; return false; }
        public bool TryTakeHostClipboardImage(out ClipboardImage? image) { image = null; return false; }
        public void Dispose() { }
    }
}
