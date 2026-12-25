using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using CopperMod.Amiga.Lightweight;
using CopperScreen;

namespace CopperScreen.Tests;

public sealed class CopperScreenLightweightSessionTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "copperscreen-lightweight-" + Guid.NewGuid().ToString("N"));
    private readonly string _rom;

    public CopperScreenLightweightSessionTests()
    {
        Directory.CreateDirectory(_directory);
        _rom = Path.Combine(_directory, "fixture.rom");
        var bytes = new byte[262144];
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(0), 0x70000);
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(4), 0xFC0100);
        bytes[13] = 34; // Synthetic v34-tagged ROM loop, not native boot evidence.
        bytes[0x100] = 0x60; bytes[0x101] = 0xFE;
        File.WriteAllBytes(_rom, bytes);
    }

    private CopperScreenStartupOptions Options(params string[] extra)
        => CopperScreenStartupOptions.Parse(
            new[] { "--profile", "lightweight-a500-kickstart13", "--engine", "Lightweight", "--rom", _rom }.Concat(extra).ToArray(),
            AppContext.BaseDirectory);

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, false)]
    [InlineData(2, false)]
    [InlineData(1, true)]
    public async Task RunAheadChangesOnlyThePublishedPicture(int fields, bool writable)
    {
        var rom = File.ReadAllBytes(_rom);
        // Increment the background color continuously so adjacent fields are distinct.
        Convert.FromHexString("33C000DFF180524060F6").CopyTo(rom, 0x100);
        File.WriteAllBytes(_rom, rom);
        var disk = Path.Combine(_directory, "preview.adf");
        File.WriteAllBytes(disk, new byte[901120]);
        var draft = CopperScreenSettingsDraft.FromStartupOptions(Options(disk));
        draft.DriveWriteProtected[0] = !writable;
        var options = draft.ToStartupOptions(_directory);
        using var reference = new CopperScreenLightweightSession(options);
        reference.RenderNextFrame(reference.Framebuffer);
        var live = reference.Framebuffer.ToArray();
        var cycles = reference.Machine.Cycle;
        var pcm = reference.Machine.AudioSamples.ToArray();
        for (int i = 0; i < fields && !writable; i++) reference.RenderNextFrame(reference.Framebuffer);

        var session = new CopperScreenLightweightSession(options);
        using var runtime = CopperScreenRuntime.CreateForTests(session);
        long number = -1;
        runtime.TryAcquireNextPresentationFrame(ref number)?.Dispose();
        var first = new TaskCompletionSource<(int[] Display, int[] Live, long Cycle, short[] Pcm)>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        runtime.FramePublished += () =>
        {
            if (first.Task.IsCompleted) return;
            using var frame = runtime.TryAcquireNextPresentationFrame(ref number);
            if (frame == null || frame.State.FramesRendered == 0) return;
            first.TrySetResult((frame.Framebuffer.ToArray(), session.Framebuffer.ToArray(),
                session.Machine.Cycle, session.Machine.AudioSamples.ToArray()));
        };
        runtime.SetRunAhead(fields);
        runtime.Start();
        var actual = await first.Task.WaitAsync(TimeSpan.FromSeconds(10));
        runtime.Stop();
        Assert.Equal(fields == 0 ? null : writable ? "Writable floppy" : "Active", runtime.RunAheadStatus);
        Assert.Equal(cycles, actual.Cycle);
        Assert.Equal(pcm, actual.Pcm);
        Assert.True(live.AsSpan().SequenceEqual(actual.Live));
        Assert.True(reference.Framebuffer.AsSpan().SequenceEqual(actual.Display));
        Assert.Equal(fields == 0 || writable, live.AsSpan().SequenceEqual(actual.Display));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task RunAheadTracksMouseAndTimedFireAcrossConsecutiveFields(int fields)
    {
        var rom = File.ReadAllBytes(_rom);
        // Mix JOY0DAT, CIA-A fire and a running counter into COLOR00.
        Convert.FromHexString("323900DFF00A143900BFE001B541B14133C100DFF180524060E6").CopyTo(rom, 0x100);
        File.WriteAllBytes(_rom, rom);
        var options = Options();
        const int count = 10;
        var expected = new int[count][];
        for (int n = 1; n <= count; n++)
        {
            // Each reference starts cold and holds the input at the preview boundary.
            using var reference = new CopperScreenLightweightSession(options);
            for (int i = 1; i <= n; i++)
            {
                if (i == 3) reference.MoveMousePort(23, 18);
                if (i == 6) reference.PulsePrimaryFire(2);
                reference.RenderNextFrame(reference.Framebuffer);
            }
            if (n == 6) reference.PulsePrimaryFire(fields + 1);
            for (int i = 0; i < fields; i++) reference.RenderNextFrame(reference.Framebuffer);
            expected[n - 1] = reference.Framebuffer.ToArray();
        }

        using var runtime = CopperScreenRuntime.CreateForTests(new CopperScreenLightweightSession(options));
        long number = -1;
        runtime.TryAcquireNextPresentationFrame(ref number)?.Dispose();
        var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int completed = 0;
        runtime.FramePublished += () =>
        {
            if (finished.Task.IsCompleted) return;
            using var frame = runtime.TryAcquireNextPresentationFrame(ref number);
            if (frame == null || frame.State.FramesRendered == 0) return;
            if (!frame.Framebuffer.AsSpan().SequenceEqual(expected[completed]))
            {
                finished.TrySetException(new InvalidOperationException($"Mismatch on field {completed + 1}"));
                return;
            }
            completed++;
            if (completed == 2) runtime.MoveMousePort(23, 18);
            if (completed == 5) _ = runtime.PulsePrimaryFireAsync(2);
            if (completed == count) finished.TrySetResult();
        };
        runtime.SetRunAhead(fields);
        runtime.Start();
        await finished.Task.WaitAsync(TimeSpan.FromSeconds(10));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RunAheadPreparesOneInputFieldButWaitsForAudioDemand(bool consume)
    {
        var session = new CopperScreenLightweightSession(Options());
        using var audio = new RunAheadSink(session);
        using var runtime = CopperScreenRuntime.CreateForTests(session, audio);
        long number = -1;
        runtime.TryAcquireNextPresentationFrame(ref number)?.Dispose();
        int published = 0;
        var refilled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        runtime.FramePublished += () =>
        {
            using var frame = runtime.TryAcquireNextPresentationFrame(ref number);
            if (frame == null || frame.State.FramesRendered == 0) return;
            if (++published == audio.BufferCapacity) runtime.MoveMousePort(23, 18);
            if (published == audio.BufferCapacity + 1) refilled.TrySetResult();
        };
        runtime.SetRunAhead(2);
        runtime.Start();
        await audio.Prepared.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(audio.BufferCapacity, published);
        Assert.Equal(published, audio.Submissions);
        if (consume)
        {
            audio.Consume();
            await refilled.Task.WaitAsync(TimeSpan.FromSeconds(10));
        }
        runtime.Stop();
        Assert.Equal(audio.BufferCapacity + 1L, session.Machine.CompletedFrames);
        Assert.Equal(audio.BufferCapacity + (consume ? 1 : 0), published);
        Assert.Equal(published, audio.Submissions);
        Assert.Equal(0, runtime.CurrentState.AudioSubmitFailures);
    }

    private sealed class RunAheadSink(CopperScreenLightweightSession session) : ICopperScreenAudioOutput
    {
        private readonly AutoResetEvent _available = new(false);
        private int _queued;
        public int Submissions;
        public int BufferCapacity => 4;
        public readonly TaskCompletionSource Prepared = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public WaitHandle BufferAvailable => _available;
        public int QueuedBufferCount
        {
            get
            {
                var count = Volatile.Read(ref _queued);
                if (count == BufferCapacity && session.Machine.CompletedFrames == BufferCapacity + 1)
                    Prepared.TrySetResult();
                return count;
            }
        }
        public bool Submit(ReadOnlySpan<float> samples)
        {
            Submissions++;
            return samples.Length > 0 && Interlocked.Increment(ref _queued) <= BufferCapacity;
        }
        public void Consume() { Interlocked.Decrement(ref _queued); _available.Set(); }
        public void Dispose() => _available.Dispose();
    }

    [Fact]
    public async Task RunAheadRecoversAfterWriteProtectionAndSlotRestore()
    {
        var disk = Path.Combine(_directory, "protected.adf");
        File.WriteAllBytes(disk, new byte[901120]);
        var session = new CopperScreenLightweightSession(Options(disk));
        using var runtime = CopperScreenRuntime.CreateForTests(session);
        var directory = runtime.StateDirectory(_directory)!;
        long number = -1;
        async Task CheckNextPicture(string status, CopperScreenCommandResult? command = null)
        {
            if (command.HasValue) Assert.True(command.Value.Success, command.Value.Message);
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            while (true)
            {
                using var frame = runtime.TryAcquireNextPresentationFrame(ref number);
                if (frame?.State.FramesRendered > 0 && frame.State.FrameNumber > (command?.State.FrameNumber ?? -1))
                {
                    Assert.Equal(status, runtime.RunAheadStatus);
                    return;
                }
                await Task.Delay(5, timeout.Token);
            }
        }

        runtime.SetRunAhead(1);
        runtime.Start();
        await CheckNextPicture("Active");
        Assert.True((await runtime.SaveSlotAsync(directory, 0)).Success);
        await CheckNextPicture("Writable floppy", await runtime.SetDriveWriteProtectedAsync(0, false));
        await CheckNextPicture("Active", await runtime.SetDriveWriteProtectedAsync(0, true));
        await CheckNextPicture("Active", await runtime.LoadSlotAsync(directory, 0));
    }

    [Fact]
    public void StartupDiagnosticsSurviveProfileSaveAndApplyOnStartAndReset()
    {
        var initial = CopperScreenSettingsDraft.FromStartupOptions(Options());
        using var control = new CopperScreenLightweightSession(initial.ToStartupOptions(_directory));
        Assert.Equal(0, control.Machine.Cycle);
        Assert.Equal(0u, BinaryPrimitives.ReadUInt32BigEndian(control.Machine.ChipRam.Span[0x2000..]));

        var draft = initial.Clone();
        draft.Id = "startup-diagnostics-test";
        draft.StartupDiagnostics = draft.StartupDiagnostics with { Enabled = true, CpuDelayCycles = 913 };
        Assert.True(draft.NeedsRestartComparedWith(initial));
        Assert.Contains("startup diagnostics", draft.RestartChangeSummary(initial));
        var path = CopperScreenProfileStore.Save(draft, _directory, _directory);
        Assert.True(CopperScreenProfile.TryLoad(path, _directory, out var profile, out var error), error);
        Assert.Equal(draft.StartupDiagnostics, profile.StartupDiagnostics);

        var reloaded = CopperScreenSettingsDraft.FromProfile(profile);
        control.TogglePaused();
        using var session = new CopperScreenLightweightSession(reloaded.ToStartupOptions(_directory), control);
        Assert.Equal(913, session.Machine.Cycle);
        Assert.Equal(0x3805EA2Cu, BinaryPrimitives.ReadUInt32BigEndian(session.Machine.ChipRam.Span));
        Assert.Equal(0xFC0100u, session.Machine.Cpu.ProgramCounter);
        session.RenderNextFrame(session.Framebuffer);
        Assert.True(session.Machine.Cycle > 913);
        session.Reset();
        Assert.Equal(913, session.Machine.Cycle);
        Assert.Equal(0x3805EA2Cu, BinaryPrimitives.ReadUInt32BigEndian(session.Machine.ChipRam.Span));

        reloaded.StartupDiagnostics = reloaded.StartupDiagnostics with { Enabled = false };
        Assert.False(reloaded.NeedsRestartComparedWith(initial));
    }

    [Fact]
    public void OcsPresentationAppendsTheNextAgnusLinesVisibleTail()
    {
        using var session = new CopperScreenLightweightSession(Options());
        var machine = session.Machine;
        var cycle = machine.Cpu.Cycles;
        machine.WriteWord(0xDFF180, 0x0F00, ref cycle, Copper68k.M68kBusAccessKind.CpuDataWrite);
        cycle = 45 * 454 + 12;
        machine.WriteWord(0xDFF180, 0x00F0, ref cycle, Copper68k.M68kBusAccessKind.CpuDataWrite);
        machine.Cpu.Cycles = cycle;
        session.RenderNextFrame(session.Framebuffer);

        const int red = unchecked((int)0xFFFF0000), green = unchecked((int)0xFF00FF00);
        var row = session.Framebuffer.AsSpan(88 * session.Width, session.Width);
        Assert.Equal(red, row[^31]);
        Assert.Equal(red, row[^30]);
        Assert.Equal(green, row[^1]);
        Assert.Equal(new Avalonia.PixelRect(166, 52, 742, 570), session.PresentationGeometry.FullViewport);
    }

    [Fact]
    public void ProgrammableRasterWithPalDimensionsRemainsUncropped()
    {
        var draft = CopperScreenSettingsDraft.FromStartupOptions(Options());
        draft.Chipset = new(DmaChipModel.Agnus8375Pal2M, DisplayChipModel.OcsDenise, VideoStandard.Pal);
        draft.ChipRamKb = 2048; draft.PseudoFastRamKb = 0;
        using var session = new CopperScreenLightweightSession(draft.ToStartupOptions(_directory));
        var cycle = session.Machine.Cpu.Cycles;
        session.Machine.WriteWord(0xDFF1DC, 0x80, ref cycle, Copper68k.M68kBusAccessKind.CpuDataWrite);
        session.Machine.Cpu.Cycles = cycle;
        session.RenderNextFrame(session.Framebuffer);
        Assert.Equal(908, session.Width); Assert.Equal(626, session.Height);
        Assert.Equal(new Avalonia.PixelRect(0, 0, 908, 626), session.PresentationGeometry.FullViewport);
    }

    [Fact]
    public void NativeNtscFloppyProfileSelectsThe8372ABoard()
    {
        var options = CopperScreenStartupOptions.Parse(
            ["--profile", "lightweight-a500-ntsc-kickstart13", "--kickstart", _rom],
            AppContext.BaseDirectory);
        Assert.Null(options.Error);
        using var session = new CopperScreenLightweightSession(options);
        Assert.Equal(LightweightAgnusModel.Mos8372A, session.Machine.AgnusModel);
        Assert.Equal(7_159_090, session.Machine.MotherboardClockHz);
        Assert.Null(session.Machine.Cd32Region);
        session.RenderNextFrame(session.Framebuffer);
        Assert.False(session.PresentationGeometry.IsPal);
        Assert.InRange(session.VideoVBlankHz, 59.8, 60.1);
        var draft = CopperScreenSettingsDraft.FromStartupOptions(options);
        var path = CopperScreenProfileStore.Save(draft, _directory, _directory);
        Assert.True(CopperScreenProfile.TryLoad(path, _directory, out var saved, out var error), error);
        Assert.Equal(options.Profile.Chipset, saved.Chipset);
    }

    [Fact]
    public void NtscCountersPresentTheirVisibleBorderAnd200LineStandardWindow()
    {
        var draft = CopperScreenSettingsDraft.FromStartupOptions(Options());
        draft.Chipset = new(DmaChipModel.Agnus8375Pal2M, DisplayChipModel.EcsDenise, VideoStandard.Pal);
        draft.ChipRamKb = 2048; draft.PseudoFastRamKb = 0;
        using var session = new CopperScreenLightweightSession(draft.ToStartupOptions(_directory));
        var cycle = session.Machine.Cpu.Cycles;
        session.Machine.WriteWord(0xDFF1DC, 0, ref cycle, Copper68k.M68kBusAccessKind.CpuDataWrite);
        session.Machine.Cpu.Cycles = cycle;
        session.RenderNextFrame(session.Framebuffer); session.RenderNextFrame(session.Framebuffer);
        Assert.Equal(1824, session.Width); Assert.Equal(526, session.Height);
        Assert.False(session.PresentationGeometry.IsPal);
        Assert.Equal(new Avalonia.PixelRect(392, 42, 1432, 484), session.PresentationGeometry.FullViewport);
        Assert.Equal(new Avalonia.PixelRect(516, 88, 1280, 400), session.PresentationGeometry.GetCroppedViewport());
    }

    [Fact]
    public async Task EcsModeResizePreservesAlreadyLeasedPixelsAndGeometry()
    {
        var draft = CopperScreenSettingsDraft.FromStartupOptions(Options());
        draft.Id = "ecs-display-test";
        draft.Chipset = new(DmaChipModel.Agnus8375Pal2M, DisplayChipModel.EcsDenise, VideoStandard.Pal);
        draft.ChipRamKb = 2048; draft.PseudoFastRamKb = 0;
        var path = CopperScreenProfileStore.Save(draft, _directory, _directory);
        Assert.True(CopperScreenProfile.TryLoad(path, _directory, out var profile, out var error), error);
        Assert.Equal(DisplayChipModel.EcsDenise, profile.Chipset.DisplayChip);
        var session = new CopperScreenLightweightSession(draft.ToStartupOptions(_directory));
        using var runtime = CopperScreenRuntime.CreateForTests(session);
        long seen = 0;
        using var old = runtime.TryAcquireNextPresentationFrame(ref seen, force: true);
        Assert.NotNull(old); Assert.Equal(1816, old.State.FramebufferWidth);
        var oldPixels = old.Framebuffer.ToArray();
        // Before starting the worker, the test owns this machine exclusively.
        var cycle = session.Machine.Cpu.Cycles;
        void Register(uint r, ushort value) => session.Machine.WriteWord(0xDFF000 + r, value, ref cycle, Copper68k.M68kBusAccessKind.CpuDataWrite);
        Register(0x1C0, 113); Register(0x1C8, 524); Register(0x1DC, 0x1B80);
        session.Machine.Cpu.Cycles = cycle;
        runtime.Start();
        var deadline = DateTime.UtcNow.AddSeconds(5);
        var resized = 0;
        while (resized < 4 && DateTime.UtcNow < deadline)
        {
            using var frame = runtime.TryAcquireNextPresentationFrame(ref seen);
            if (frame is null) { await Task.Delay(10); continue; }
            Assert.Null(frame.State.FaultMessage);
            Assert.Equal(frame.State.FramebufferWidth * frame.State.FramebufferHeight, frame.Framebuffer.Length);
            if (frame.State.FramebufferWidth == 912)
            {
                Assert.Equal(1050, frame.State.FramebufferHeight);
                Assert.Equal(new Avalonia.PixelRect(0, 0, 912, 1050), frame.State.PresentationGeometry.FullViewport);
                Assert.Equal(2.0, frame.State.PresentationGeometry.GetHorizontalPixelAspect(CopperScreenPixelAspectMode.Lcd));
                resized++;
            }
        }
        runtime.Stop(); Assert.Equal(4, resized);
        Assert.Equal(oldPixels, old.Framebuffer); Assert.Equal(1816, old.State.FramebufferWidth);
        Assert.Equal(626, old.State.FramebufferHeight);
        Assert.Null(runtime.CurrentState.FaultMessage);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(512)]
    [InlineData(1024)]
    [InlineData(2048)]
    [InlineData(4096)]
    [InlineData(8192)]
    public void FastRamSizeSurvivesSavedProfileAndRestart(int kib)
    {
        var original = CopperScreenSettingsDraft.FromStartupOptions(Options());
        var draft = original.Clone();
        draft.RealFastRamKb = kib;
        draft.Id = "fast-ram-test";
        Assert.Equal(kib != 0, draft.NeedsRestartComparedWith(original));
        Assert.Null(CopperScreenAvailability.GetUnavailableReason(draft, _directory));
        var path = CopperScreenProfileStore.Save(draft, _directory, _directory);
        Assert.True(CopperScreenProfile.TryLoad(path, _directory, out var profile, out var error), error);
        Assert.Equal(kib * 1024, profile.RealFastRamSize);
        var reloaded = CopperScreenSettingsDraft.FromProfile(profile);
        reloaded.KickstartRomPath = _rom;
        using var previous = new CopperScreenLightweightSession(Options());
        previous.TogglePaused();
        using var replacement = new CopperScreenLightweightSession(reloaded.ToStartupOptions(_directory), previous);
        Assert.True(previous.Machine.FastRam.IsEmpty);
        Assert.Equal(kib * 1024, replacement.Machine.FastRam.Length);
        Assert.Null(replacement.Machine.FastRamBase); // Synthetic ROM does not configure it.
        replacement.RenderNextFrame(replacement.Framebuffer);
        Assert.Null(replacement.FaultMessage);
    }

    [Theory]
    [InlineData(256, "$200000")]
    [InlineData(3072, "$200000")]
    [InlineData(16384, "$200000")]
    [InlineData(2048, "$400000")]
    public void UnsupportedFastRamRequestsRemainVisible(int kib, string address)
    {
        var draft = CopperScreenSettingsDraft.FromStartupOptions(Options());
        draft.RealFastRamKb = kib;
        draft.RealFastBase = address;
        Assert.Contains("Fast RAM", CopperScreenAvailability.GetUnavailableReason(draft, _directory));
        Assert.Throws<NotSupportedException>(() => new CopperScreenLightweightSession(draft.ToStartupOptions(_directory)));
    }

    [Theory]
    [InlineData("AccurateM68010", Copper68k.M68kCpuModel.M68010)]
    [InlineData("JitM68040", Copper68k.M68kCpuModel.M68040)]
    [InlineData("AccurateM68EC020", Copper68k.M68kCpuModel.M68EC020)]
    [InlineData("AccurateM68030", Copper68k.M68kCpuModel.M68030)]
    [InlineData("AccurateM68040", Copper68k.M68kCpuModel.M68040)]
    [InlineData("AccurateM68020", Copper68k.M68kCpuModel.M68020)]
    public void CpuSelectionSurvivesProfileSaveAndSessionReplacement(string backendName, Copper68k.M68kCpuModel model)
    {
        var backend = Enum.Parse<M68kBackendKind>(backendName);
        var originalDraft = CopperScreenSettingsDraft.FromStartupOptions(Options());
        var draft = originalDraft.Clone();
        draft.CpuBackend = backend;
        draft.Id = "cpu-option-test";
        Assert.True(draft.NeedsRestartComparedWith(originalDraft));
        Assert.Null(CopperScreenAvailability.GetUnavailableReason(draft, _directory));
        var path = CopperScreenProfileStore.Save(draft, _directory, _directory);
        Assert.True(CopperScreenProfile.TryLoad(path, _directory, out var profile, out var error), error);
        Assert.Equal(backend, profile.CpuBackend);
        var reloaded = CopperScreenSettingsDraft.FromProfile(profile);
        reloaded.KickstartRomPath = _rom;
        using var original = new CopperScreenLightweightSession(Options());
        original.TogglePaused();
        using var replacement = new CopperScreenLightweightSession(reloaded.ToStartupOptions(_directory), original);
        Assert.Equal(Copper68k.M68kCpuModel.M68000, original.Machine.CpuModel);
        Assert.Equal(model, replacement.Machine.CpuModel);
        Assert.Equal(backend == M68kBackendKind.JitM68040 ? Copper68k.M68kExecutionMode.Jit : Copper68k.M68kExecutionMode.Interpreter,
            replacement.Machine.CpuExecutionMode);
        replacement.RenderNextFrame(replacement.Framebuffer);
        Assert.Null(replacement.FaultMessage);
        Assert.Equal(1, replacement.Machine.CompletedFrames);
    }

    [Fact]
    public void LoadingAdaptiveJitSlotResumesThePartlyCompletedClockRampInAFreshSession()
    {
        var draft = CopperScreenSettingsDraft.FromStartupOptions(Options());
        draft.CpuBackend = M68kBackendKind.JitM68040;
        draft.CpuFastestPossible = true;
        var options = draft.ToStartupOptions(_directory);
        var path = Path.Combine(_directory, "clock.cps");
        byte[] expected;
        using (var original = new CopperScreenLightweightSession(options))
        {
            Assert.True(original.UsesAdaptiveCpuClock);
            // Drive the host clock with known observations, independent of host speed.
            for (var i = 0; i < 7; i++) original.AdaptCpuClock(0.5, false, false);
            var prior = State(original);
            original.SaveSlot(path);
            original.AdaptCpuClock(0.5, false, false);
            expected = State(original);
            Assert.NotEqual(prior, expected); // The fourth consecutive field raises the multiplier.
        }
        using var fresh = new CopperScreenLightweightSession(options);
        fresh.LoadSlot(path, Path.Combine(_directory, "previous.cps"));
        fresh.AdaptCpuClock(0.5, false, false);
        Assert.Equal(expected, State(fresh));

        static byte[] State(CopperScreenLightweightSession session)
        {
            using var state = new MemoryStream();
            session.Machine.SaveState(state);
            return state.ToArray();
        }
    }

    [Fact]
    public void MismatchedClockInValidSlotLeavesTheCurrentMachineAndRecoveryIntact()
    {
        var draft = CopperScreenSettingsDraft.FromStartupOptions(Options());
        draft.CpuBackend = M68kBackendKind.JitM68040;
        draft.CpuFastestPossible = true;
        var path = Path.Combine(_directory, "clock.cps");
        var recovery = Path.Combine(_directory, "previous.cps");
        using var session = new CopperScreenLightweightSession(draft.ToStartupOptions(_directory));
        session.SaveSlot(path);
        var machine = session.Machine;
        // Recreate a validly checksummed payload with the old host clock
        // and the advanced hardware clock, with no change in frame number.
        using (var stream = File.Open(path, FileMode.Open))
        {
            CopperScreenSlotPreview.Read(stream);
            stream.Position += machine.FloppyDriveCount * 2 * SHA256.HashSizeInBytes;
            var start = stream.Position;
            using var copy = machine.CreateStateCandidate(stream, out var host);
            for (var i = 0; i < 4; i++) session.AdaptCpuClock(0.5, false, false);
            stream.Position = start;
            machine.SaveState(stream, host);
            stream.SetLength(stream.Position);
        }
        session.SaveSlot(recovery);
        var previous = File.ReadAllBytes(recovery);
        var error = Assert.Throws<InvalidDataException>(() => session.LoadSlot(path, recovery));
        Assert.Contains("clock", error.Message);
        Assert.Same(machine, session.Machine);
        Assert.Equal(previous, File.ReadAllBytes(recovery));
    }

    [Fact]
    public void Cpu060SelectionIsRetainedButExplainsItsMachineAndRomRequirement()
    {
        var options = Options("--cpu", "68060");
        var draft = CopperScreenSettingsDraft.FromStartupOptions(options);
        Assert.Equal(M68kBackendKind.AccurateM68060, draft.CpuBackend);
        Assert.Equal(CopperScreenMachinePresets.Cpu68060Requirement, CopperScreenAvailability.GetUnavailableReason(draft, _directory));
        var path = CopperScreenProfileStore.Save(draft, _directory, _directory);
        Assert.True(CopperScreenProfile.TryLoad(path, _directory, out var profile, out var error), error);
        Assert.Equal(M68kBackendKind.AccurateM68060, profile.CpuBackend);
        Assert.Throws<NotSupportedException>(() => new CopperScreenLightweightSession(options));
    }

    [Fact]
    public void A1200WithKickstart31Starts68060WithFpuDisabledOnEveryReset()
    {
        var rom = new byte[524288];
        BinaryPrimitives.WriteUInt32BigEndian(rom, 0x70000);
        BinaryPrimitives.WriteUInt32BigEndian(rom.AsSpan(4), 0xF80100);
        BinaryPrimitives.WriteUInt16BigEndian(rom.AsSpan(12), 40);
        // MOVEC PCR,D0; BRA.S to the same branch.
        new byte[] { 0x4E, 0x7A, 0x08, 0x08, 0x60, 0xFE }.CopyTo(rom, 0x100);
        var path = Path.Combine(_directory, "fixture-68060.rom");
        File.WriteAllBytes(path, rom);

        var draft = CopperScreenMachinePresets.Apply(CopperScreenSettingsDraft.FromStartupOptions(Options()), CopperScreenMachineModel.Amiga1200);
        draft.KickstartRomPath = path;
        draft.RomVersion = KickstartVersion.Kickstart31;
        CopperScreenMachinePresets.SetCpu(draft, M68kBackendKind.AccurateM68060);
        using var session = new CopperScreenLightweightSession(draft.ToStartupOptions(_directory));
        Assert.Equal(Copper68k.M68kCpuModel.M68060, session.Machine.CpuModel);

        session.RenderNextFrame(session.Framebuffer);
        Assert.Equal(2u, session.Machine.Cpu.D[0] & 2u);
        session.Reset();
        session.RenderNextFrame(session.Framebuffer);
        Assert.Equal(2u, session.Machine.Cpu.D[0] & 2u);
        Assert.Null(session.FaultMessage);
    }

    [Fact]
    public async Task SelectedZipIpfSupportsEveryDriveAndRejectsSaveAndWriteEnable()
    {
        var draft = CopperScreenSettingsDraft.FromStartupOptions(Options()); draft.FloppyDriveCount = 4;
        var path = Path.Combine(_directory, "protected.zip");
        var bytes = CopperMod.Amiga.Lightweight.Tests.IpfFixture.Create(new CopperMod.Amiga.Lightweight.Tests.IpfFixture.Track(100003, new byte[12501]));
        using (var archive = System.IO.Compression.ZipFile.Open(path, System.IO.Compression.ZipArchiveMode.Create))
        {
            using (var stream = archive.CreateEntry("disk.ipf").Open()) stream.Write(bytes);
            using (var stream = archive.CreateEntry("second.adf").Open()) stream.Write(new byte[901120]);
        }
        var original = File.ReadAllBytes(path);
        var session = new CopperScreenLightweightSession(draft.ToStartupOptions(_directory)); session.TogglePaused();
        using var runtime = CopperScreenRuntime.CreateForTests(session); runtime.Start();
        for (var i = 0; i < 4; i++)
        {
            var inserted = await runtime.InsertDriveDiskAsync(i, path + "#/disk.ipf", false);
            Assert.True(inserted.Success, inserted.Message);
            Assert.Equal(LightweightFloppyFormat.Ipf, inserted.State.Drives[i].Format);
            Assert.True(inserted.State.Drives[i].WriteProtected);
            Assert.False(inserted.State.Drives[i].CanExportAdf);
            Assert.False((await runtime.SetDriveWriteProtectedAsync(i, false)).Success);
            Assert.False((await runtime.SaveAdfAsync(i, Path.Combine(_directory, $"invalid{i}.adf"))).Success);
        }
        var invalid = Path.Combine(_directory, "bad.ipf"); File.WriteAllBytes(invalid, new byte[8]);
        var failed = await runtime.InsertDriveDiskAsync(0, invalid, false);
        Assert.False(failed.Success); Assert.Equal(LightweightFloppyFormat.Ipf, failed.State.Drives[0].Format);
        Assert.Equal(original, File.ReadAllBytes(path));
    }

    [Theory]
    [InlineData("adz", LightweightFloppyFormat.Adz)]
    [InlineData("dms", LightweightFloppyFormat.Dms)]
    [InlineData("adf", LightweightFloppyFormat.ExtendedAdf)]
    [InlineData("scp", LightweightFloppyFormat.Scp)]
    public async Task AdditionalFormatsSupportDirectZipAndPendingSwaps(string extension, LightweightFloppyFormat format)
    {
        var writable = format == LightweightFloppyFormat.ExtendedAdf;
        var sectors = new byte[901120];
        var bytes = extension switch
        {
            "adz" => CopperMod.Amiga.Lightweight.Tests.DiskFormatFixture.Adz(sectors),
            "dms" => CopperMod.Amiga.Lightweight.Tests.DiskFormatFixture.Dms(sectors),
            "scp" => CopperMod.Amiga.Lightweight.Tests.DiskFormatFixture.Scp(0, 80, 160),
            _ => CopperMod.Amiga.Lightweight.Tests.DiskFormatFixture.Extended(sectors)
        };
        var path = Path.Combine(_directory, "disk." + extension); File.WriteAllBytes(path, bytes);
        Assert.Contains("*." + extension, MainWindow.AmigaDiskImagePickerPatterns);
        Assert.True(MainWindow.IsSupportedDiskDrop(path));
        Assert.Equal(format, CopperScreenAdfImage.Load(path).Format);
        var startupDraft = CopperScreenSettingsDraft.FromStartupOptions(Options());
        startupDraft.DriveDiskPaths[0] = path; startupDraft.DriveWriteProtected[0] = false;
        using (var startup = new CopperScreenLightweightSession(startupDraft.ToStartupOptions(_directory)))
            Assert.Equal(!writable, startup.Machine.IsDriveWriteProtected(0));
        var zip = Path.Combine(_directory, "disks.zip");
        using (var archive = System.IO.Compression.ZipFile.Open(zip, System.IO.Compression.ZipArchiveMode.Create))
        {
            using (var stream = archive.CreateEntry("nested/disk." + extension).Open()) stream.Write(bytes);
        }
        Assert.Equal(format, CopperScreenAdfImage.Load(zip).Format);
        var selected = zip + "#/nested/disk." + extension;
        var draft = CopperScreenSettingsDraft.FromStartupOptions(Options()); draft.FloppyDriveCount = 4;
        using var session = new CopperScreenLightweightSession(draft.ToStartupOptions(_directory));
        for (var drive = 0; drive < 4; drive++)
        {
            Assert.True(session.InsertLoadedDisk(drive, selected, CopperScreenDiskImageArchive.LoadDiskImage(selected), true));
            Assert.False(session.SetDriveWriteProtected(drive, false));
        }
        for (var i = 0; i < 26; i++) session.RenderNextFrame(session.Framebuffer);
        for (var drive = 0; drive < 4; drive++)
        {
            Assert.Equal(format, session.Machine.GetDriveFormat(drive));
            Assert.True(session.Machine.IsDriveWriteProtected(drive));
            Assert.Throws<InvalidOperationException>(() => session.ExportAdf(drive));
        }
        session.TogglePaused(); using var runtime = CopperScreenRuntime.CreateForTests(session); runtime.Start();
        var unprotected = await runtime.SetDriveWriteProtectedAsync(0, false);
        Assert.Equal(writable, unprotected.Success);
        if (writable)
        {
            Assert.False(unprotected.State.Drives[0].WriteProtected);
            Assert.True(unprotected.State.Drives[0].CanExportAdf);
            var savedPath = Path.Combine(_directory, "saved-extended.adf");
            var saved = await runtime.SaveAdfAsync(0, savedPath);
            Assert.True(saved.Success, saved.Message);
            var reopened = await runtime.InsertDriveDiskAsync(1, savedPath, false);
            Assert.True(reopened.Success, reopened.Message);
            Assert.Equal(format, reopened.State.Drives[1].Format);
            Assert.True(reopened.State.Drives[1].WriteProtected);
        }
        var invalid = Path.Combine(_directory, "invalid." + extension); File.WriteAllBytes(invalid, new byte[8]);
        var failed = await runtime.InsertDriveDiskAsync(0, invalid, false);
        Assert.False(failed.Success); Assert.Equal(format, failed.State.Drives[0].Format);
        Assert.Equal(bytes, File.ReadAllBytes(path));
    }

    [Fact]
    public async Task DirtyAdfSurvivesFailedSaveResetAndRejectedReplacementThenSavesAtomically()
    {
        var session = new CopperScreenLightweightSession(Options());
        var bytes = new byte[901120];
        var originalPath = Path.Combine(_directory, "original.zip");
        using (var archive = System.IO.Compression.ZipFile.Open(originalPath, System.IO.Compression.ZipArchiveMode.Create))
        { using var entry = archive.CreateEntry("disk.adf").Open(); entry.Write(bytes); }
        var originalArchive = File.ReadAllBytes(originalPath);
        Assert.True(session.InsertLoadedDisk(originalPath, CopperScreenDiskImageArchive.LoadDiskImage(originalPath), false));
        session.SetDriveWriteProtected(0, false);
        bytes[128] = 37; // Actual guest change; the imported archive must remain untouched.
        WriteGuestTrack(session, bytes);
        session.TogglePaused();
        using var runtime = CopperScreenRuntime.CreateForTests(session); runtime.Start();
        var destination = Path.Combine(_directory, "saved.adf"); File.WriteAllBytes(destination, [1, 2, 3]);
        var refused = await runtime.SaveAdfAsync(0, destination);
        Assert.False(refused.Success); Assert.True(refused.State.Drives[0].HasUnsavedChanges);
        Assert.Equal(new byte[] { 1, 2, 3 }, File.ReadAllBytes(destination));
        using (var locked = new FileStream(destination, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var failed = await runtime.SaveAdfAsync(0, destination, overwriteExisting: true);
            Assert.False(failed.Success); Assert.True(failed.State.Drives[0].HasUnsavedChanges);
        }
        Assert.Equal(new byte[] { 1, 2, 3 }, File.ReadAllBytes(destination));
        Assert.Empty(Directory.GetFiles(_directory, "*.tmp"));
        Assert.False((await runtime.EjectDiskAsync()).Success);
        Assert.Throws<InvalidOperationException>(() => CopperScreenRuntime.CreateReplacement(runtime, () => throw new Exception("Must not construct a replacement")));
        var reset = await runtime.ResetAsync(); Assert.True(reset.State.Drives[0].HasUnsavedChanges);
        await runtime.TogglePausedAsync();
        var saved = await runtime.SaveAdfAsync(0, destination, overwriteExisting: true);
        Assert.True(saved.Success, saved.Message); Assert.False(saved.State.Drives[0].HasUnsavedChanges);
        Assert.Equal(bytes, File.ReadAllBytes(destination)); Assert.Equal(originalPath, saved.State.DiskPath);
        Assert.Equal(originalArchive, File.ReadAllBytes(originalPath));
        using var reopened = new CopperScreenLightweightSession(Options(destination));
        Assert.Equal(bytes, reopened.ExportAdf(0));
    }

    private static void WriteGuestTrack(CopperScreenLightweightSession session, byte[] bytes)
    {
        var machine = session.Machine;
        void WriteByte(uint address, byte value) { var cycle = machine.Cpu.Cycles; machine.WriteByte(address, value, ref cycle, Copper68k.M68kBusAccessKind.CpuDataWrite); machine.Cpu.Cycles = cycle; }
        void WriteWord(uint address, ushort value) { var cycle = machine.Cpu.Cycles; machine.WriteWord(address, value, ref cycle, Copper68k.M68kBusAccessKind.CpuDataWrite); machine.Cpu.Cycles = cycle; }
        WriteByte(0xBFE001, 2); // The synthetic ROM loop leaves the reset overlay enabled.
        WriteByte(0xBFD100, 0x77); WriteByte(0xBFD300, 255);
        for (var i = 0; i < 31; i++) session.RenderNextFrame(session.Framebuffer);
        // Write a complete valid track through Paula DMA, including padding.
        var track = CopperDisk.AmigaDosTrackEncoder.EncodeTrack(CopperDisk.AmigaDiskLoader.FromAdfBytes(bytes), 0, 0);
        for (var i = 0; i < track.Length; i += 2)
            WriteWord((uint)(0x20000 + i), (ushort)((track[i] << 8) | track[i + 1]));
        WriteWord((uint)(0x20000 + track.Length), 0xAAAA);
        WriteWord(0xDFF020, 2); WriteWord(0xDFF022, 0);
        WriteWord(0xDFF096, 0x8210); WriteWord(0xDFF09E, 0x8100);
        var length = (ushort)(0xC000 | (track.Length / 2 + 1));
        WriteWord(0xDFF024, length); WriteWord(0xDFF024, length);
        for (var i = 0; i < 12; i++) session.RenderNextFrame(session.Framebuffer);
        Assert.True(machine.IsDriveDirty(0)); Assert.Equal(bytes, machine.ExportAdf());
    }

    [Fact]
    public void WorkspaceRecoveryCapturesAnInFlightTrackAndWaitsForIdleWithoutRunningTheGuest()
    {
        // Exercise the workspace owner with a test seed and a 68000 ROM
        // loop. No admission of this pair as a CopperOS launch.
        var two = CopperOsWorkspaceTests.Image(2);
        var seed = Path.Combine(_directory, "test-seed.adf");
        File.WriteAllBytes(seed, two);
        var path = CopperOsWorkspace.Prepare(_directory, "test", seed,
            new("test", Convert.ToHexString(SHA256.HashData(two)).ToLowerInvariant()));
        using var workspace = CopperOsWorkspace.Open(path);
        using var session = new CopperScreenLightweightSession(Options(path));
        var machine = session.Machine;
        session.SetDriveWriteProtected(0, false);
        var three = (byte[])two.Clone();
        three[8 * 512] = 3;
        var original = workspace.SnapshotBase(create: true);
        using var first = new MemoryStream();
        machine.SaveState(first, managedDf0Base: original);
        WriteGuestTrack(session, three);
        Assert.True(machine.DriveState.MotorOn);
        var cycle = machine.Cycle;
        var previous = Path.Combine(_directory, "previous.cps");
        File.WriteAllBytes(previous, first.ToArray());
        void Exchange() => CopperScreenAtomicFile.WriteSnapshot(previous,
            stream => machine.SaveState(stream, managedDf0Base: original),
            () => workspace.CheckpointBeforeLoad(machine));
        Assert.Throws<IOException>(Exchange);
        Assert.Equal(cycle, machine.Cycle);
        Assert.True(machine.IsDriveDirty(0));
        Assert.True(first.ToArray().AsSpan().SequenceEqual(File.ReadAllBytes(previous)));
        Assert.True(two.AsSpan().SequenceEqual(File.ReadAllBytes(path)));

        // Raise /MTR and reselect DF0 for the drive to latch motor off.
        var time = machine.Cpu.Cycles;
        foreach (byte value in new byte[] { 0xFF, 0xF7, 0xFF })
            machine.WriteByte(0xBFD100, value, ref time, Copper68k.M68kBusAccessKind.CpuDataWrite);
        machine.Cpu.Cycles = time;
        Assert.False(machine.DriveState.MotorOn);
        Exchange();
        Assert.False(machine.IsDriveDirty(0));
        Assert.True(three.AsSpan().SequenceEqual(File.ReadAllBytes(path)));
        first.Position = 0;
        using (var older = machine.CreateStateCandidate(first, out _, original))
            Assert.True(two.AsSpan().SequenceEqual(older.ExportAdf()));
        using var input = File.OpenRead(previous);
        using var recovered = machine.CreateStateCandidate(input, out _, original);
        Assert.True(three.AsSpan().SequenceEqual(recovered.ExportAdf()));
    }

    private CopperScreenStartupOptions GameOptions(string first, params string[] disks)
    {
        var options = Options(first);
        options.FloppyGame = new(first, new(CopperScreenLaunchKind.Floppy, disks));
        return options;
    }

    [Fact]
    public void QuickSlotsDistinguishSetsSharingABootImageEvenWhenTheBootContentMatches()
    {
        var boot = Path.Combine(_directory, "Boot.adf");
        var a = Path.Combine(_directory, "First.adf");
        var b = Path.Combine(_directory, "Second.adf");
        foreach (var disk in new[] { boot, a, b }) File.WriteAllBytes(disk, new byte[901120]);
        var first = Save(boot, 1, boot, a);
        var second = Save(boot, 3, boot, b);
        Assert.NotEqual(first, second);
        Assert.NotEqual(first, Save(boot, 2, boot));
        Assert.NotEqual(first, Save(boot, 4, boot, a, a));

        using var session = new CopperScreenLightweightSession(GameOptions(a, a, boot));
        Assert.Equal(first, session.StateKey);
        session.LoadSlot(Path.Combine(_directory, first + ".cps"), Path.Combine(_directory, "previous.cps"));
        Assert.Equal(1, session.Machine.CompletedFrames);
        Assert.Equal(boot, session.DiskPath);

        string Save(string source, int frames, params string[] media)
        {
            using var running = new CopperScreenLightweightSession(GameOptions(source, media));
            for (var i = 0; i < frames; i++) running.RenderNextFrame(running.Framebuffer);
            running.SaveSlot(Path.Combine(_directory, running.StateKey + ".cps"));
            return running.StateKey;
        }
    }

    [Fact]
    public void RelocatingASetRetainsQuickSlotsAndPublishedFloppyHistoryAcrossRestarts()
    {
        var a = Path.Combine(_directory, "A.adf");
        var b = Path.Combine(_directory, "B.adf");
        var newA = Path.Combine(_directory, "Moved-A.adf");
        var newB = Path.Combine(_directory, "Moved-B.adf");
        var level2 = new byte[901120];
        var level3 = new byte[901120];
        level2[732] = 2;
        level3[732] = 3;
        File.WriteAllBytes(a, new byte[901120]);
        File.WriteAllBytes(b, level2);
        string directory;
        using (var running = new CopperScreenLightweightSession(GameOptions(a, a, b)))
        {
            directory = Path.Combine(_directory, "States", running.StateKey);
            Assert.True(running.InsertLoadedDisk(b, CopperScreenDiskImageArchive.LoadDiskImage(b), false));
            running.SaveSlot(CopperScreenRuntime.SlotPath(directory, 0));
            running.ExportDisk(0, b, level3, true, directory);
        }

        File.Move(a, newA);
        File.Move(b, newB);
        var library = new CopperScreenGameLibrary(_directory);
        var moved = new CopperScreenGameEntry(a,
            new(CopperScreenLaunchKind.Floppy, [newA, newB], OriginalItems: [a, b]));
        library.Remember(moved, CopperScreenSettingsDraft.FromStartupOptions(Options(newA)));
        var fresh = Options(newA);
        fresh.FloppyGame = new CopperScreenGameLibrary(_directory).FindFloppySet([newB, newA])!.Value.Entry;
        using var session = new CopperScreenLightweightSession(fresh);
        Assert.Equal(directory, Path.Combine(_directory, "States", session.StateKey));
        var previous = CopperScreenRuntime.SlotPath(directory, -1);
        session.LoadSlot(CopperScreenRuntime.SlotPath(directory, 0), previous);
        Assert.Equal(newB, session.DiskPath);
        Assert.Equal(level2, session.ExportAdf(0));
        Assert.Equal(level3, File.ReadAllBytes(newB));
        Assert.Throws<IOException>(() => session.ExportDisk(0, newA, level2, true, directory));
        Assert.Equal(new byte[901120], File.ReadAllBytes(newA));
        var export = Path.Combine(_directory, "Private.adf");
        session.ExportDisk(0, export, level2, false, directory);
        Assert.Equal(level2, File.ReadAllBytes(export));
        session.LoadSlot(previous, previous);
        Assert.Equal(newA, session.DiskPath);
        Assert.False(File.Exists(a) || File.Exists(b));
    }

    [Fact]
    public void SlotsSwitchOnlyBetweenApprovedDisksAndKeepPreviousIncludingEmptyDrive()
    {
        var a = Path.Combine(_directory, "A.adf");
        var b = Path.Combine(_directory, "B.adf");
        var diskA = new byte[901120];
        var diskB = new byte[901120];
        diskB[100] = 2;
        File.WriteAllBytes(a, diskA);
        File.WriteAllBytes(b, diskB);
        var quick = Path.Combine(_directory, "quick.cps");
        var previous = Path.Combine(_directory, "previous.cps");
        using (var running = new CopperScreenLightweightSession(Options(a)))
        {
            Assert.True(running.InsertLoadedDisk(b, CopperScreenDiskImageArchive.LoadDiskImage(b), false));
            running.SaveSlot(quick);
        }
        using (var single = new CopperScreenLightweightSession(GameOptions(a, a)))
            Assert.Throws<InvalidDataException>(() => single.LoadSlot(quick, previous));
        Assert.False(File.Exists(previous));
        using var session = new CopperScreenLightweightSession(GameOptions(a, a, b));
        File.WriteAllBytes(b, diskA);
        Assert.Throws<InvalidDataException>(() => session.LoadSlot(quick, previous));
        Assert.False(File.Exists(previous));
        Assert.Equal(a, session.DiskPath);
        Assert.Equal(diskA, session.ExportAdf(0));

        File.WriteAllBytes(b, diskB);
        session.LoadSlot(quick, previous);
        Assert.Equal(b, session.DiskPath);
        Assert.Equal(diskB, session.ExportAdf(0));
        Assert.True(session.Machine.IsDriveWriteProtected(0));
        session.LoadSlot(previous, previous);
        Assert.Equal(a, session.DiskPath);
        Assert.Equal(diskA, session.ExportAdf(0));
        Assert.True(session.EjectDisk(0));
        session.LoadSlot(quick, previous);
        Assert.Equal(b, session.DiskPath);
        session.LoadSlot(previous, previous);
        Assert.Null(session.DiskPath);
        Assert.False(session.Machine.IsDriveMounted(0));
    }

    [Fact]
    public void ASlotCannotSelectAnUnapprovedDiskWithTheSameBytes()
    {
        var a = Path.Combine(_directory, "A.adf");
        var b = Path.Combine(_directory, "B.adf");
        File.WriteAllBytes(a, new byte[901120]);
        File.Copy(a, b);
        var quick = Path.Combine(_directory, "quick.cps");
        var previous = Path.Combine(_directory, "previous.cps");
        using (var first = new CopperScreenLightweightSession(Options(b))) first.SaveSlot(quick);
        using var session = new CopperScreenLightweightSession(GameOptions(a, a));
        Assert.Throws<InvalidDataException>(() => session.LoadSlot(quick, previous));
        Assert.False(File.Exists(previous));
        Assert.Equal(a, session.DiskPath);
    }

    [Fact]
    public void SlotsMatchTheExactZipMemberAndFailClosedOnReplacedMember()
    {
        var zip = Path.Combine(_directory, "Set.zip");
        var a = CopperScreenDiskImageArchive.CreateEntryPath(zip, "Disk.adf");
        var b = CopperScreenDiskImageArchive.CreateEntryPath(zip, "disk.adf");
        void Repack(int first, int second)
        {
            using var stream = File.Create(zip);
            using var archive = new System.IO.Compression.ZipArchive(stream, System.IO.Compression.ZipArchiveMode.Create);
            foreach (var (name, value) in new[] { ("Disk.adf", first), ("disk.adf", second) })
            {
                var bytes = new byte[901120];
                bytes[700] = (byte)value;
                using var output = archive.CreateEntry(name).Open();
                output.Write(bytes);
            }
        }
        var quick = Path.Combine(_directory, "quick.cps");
        var previous = Path.Combine(_directory, "previous.cps");
        Repack(1, 2);
        using (var first = new CopperScreenLightweightSession(Options(a)))
        using (var second = new CopperScreenLightweightSession(Options(b)))
            Assert.NotEqual(first.StateKey, second.StateKey);
        using (var session = new CopperScreenLightweightSession(Options()))
        {
            Assert.True(session.InsertLoadedDisk(b, CopperScreenDiskImageArchive.LoadDiskImage(b), false));
            session.SaveSlot(quick);
            var original = File.ReadAllBytes(quick);
            Repack(1, 3);
            Assert.Throws<InvalidDataException>(() => session.SaveSlot(quick));
            Assert.Equal(original, File.ReadAllBytes(quick));
        }
        using (var session = new CopperScreenLightweightSession(GameOptions(a, a, b)))
        {
            Assert.True(session.InsertLoadedDisk(a, CopperScreenDiskImageArchive.LoadDiskImage(a), false));
            Assert.Throws<InvalidDataException>(() => session.LoadSlot(quick, previous));
            Assert.Equal(a, session.DiskPath);
            Assert.False(File.Exists(previous));
        }
        Repack(7, 2);
        using var fresh = new CopperScreenLightweightSession(GameOptions(a, a, b));
        Assert.True(fresh.InsertLoadedDisk(a, CopperScreenDiskImageArchive.LoadDiskImage(a), false));
        fresh.LoadSlot(quick, previous);
        Assert.Equal(b, fresh.DiskPath);
        Assert.Equal(2, fresh.ExportAdf(0)[700]);
        fresh.LoadSlot(previous, previous);
        Assert.Equal(a, fresh.DiskPath);
        Assert.Equal(7, fresh.ExportAdf(0)[700]);
    }

    [Fact]
    public async Task ReplacingTheOriginalAdfRetainsEarlierSlotsAndRejectsAnExternalChange()
    {
        var disk = Path.Combine(_directory, "game.adf");
        var two = new byte[901120];
        two[128] = 2;
        File.WriteAllBytes(disk, two);
        var three = (byte[])two.Clone();
        three[128] = 3;
        var session = new CopperScreenLightweightSession(Options(disk));
        session.SetDriveWriteProtected(0, false);
        var slots = Path.Combine(_directory, "States", session.StateKey);
        session.SaveSlot(CopperScreenRuntime.SlotPath(slots, 0));
        WriteGuestTrack(session, three);
        session.TogglePaused();
        using (var live = CopperScreenRuntime.CreateForTests(session))
        {
            live.Start();
            var write = await live.SaveAdfAsync(0, disk, overwriteExisting: true);
            Assert.True(write.Success, write.Message);
            Assert.Equal(three, File.ReadAllBytes(disk));
            var original = Assert.Single(Directory.GetFiles(Path.Combine(_directory, "States", "Floppies"),
                "*.adf", SearchOption.AllDirectories));
            Assert.Equal(two, File.ReadAllBytes(original));
            File.WriteAllBytes(original, three);
            Assert.False((await live.SaveSlotAsync(slots, 1)).Success);
            Assert.False(File.Exists(CopperScreenRuntime.SlotPath(slots, 1)));
            File.WriteAllBytes(original, two);
            Assert.True((await live.SaveSlotAsync(slots, 1)).Success);
        }

        var fresh = new CopperScreenLightweightSession(Options(disk));
        fresh.TogglePaused();
        using (var restored = CopperScreenRuntime.CreateForTests(fresh))
        {
            restored.Start();
            var load = await restored.LoadSlotAsync(slots, 0);
            Assert.True(load.Success, load.Message);
            Assert.Equal(two, fresh.ExportAdf(0));
            Assert.False((await restored.SaveAdfAsync(0, disk, overwriteExisting: true)).Success);
            Assert.Equal(three, File.ReadAllBytes(disk));
            Assert.True((await restored.LoadSlotAsync(slots, -1)).Success);
            Assert.Equal(three, fresh.ExportAdf(0));
            Assert.True((await restored.LoadSlotAsync(slots, 1)).Success);
            Assert.Equal(three, fresh.ExportAdf(0));
            Assert.True((await restored.LoadSlotAsync(slots, 0)).Success);
            Assert.Equal(two, fresh.ExportAdf(0));
        }

        using var last = new CopperScreenLightweightSession(Options(disk));
        Assert.Equal(three, last.ExportAdf(0));
        var old = last.Machine;
        var slot = CopperScreenRuntime.SlotPath(slots, 0);
        var contents = File.ReadAllBytes(slot);
        var altered = (byte[])three.Clone();
        altered[256] = 10;
        File.WriteAllBytes(disk, altered);
        Assert.Throws<InvalidDataException>(() => last.SaveSlot(slot));
        Assert.Equal(contents, File.ReadAllBytes(slot));
        Assert.Throws<InvalidDataException>(() => last.LoadSlot(slot, CopperScreenRuntime.SlotPath(slots, -1)));
        Assert.Same(old, last.Machine);
        using var external = new CopperScreenLightweightSession(Options(disk));
        Assert.Throws<InvalidDataException>(() => external.LoadSlot(slot, CopperScreenRuntime.SlotPath(slots, -1)));
        Assert.Equal(altered, external.ExportAdf(0));
    }

    [Fact]
    public void DefaultIsLightweightAndExplicitLegacyReportsUnavailable()
    {
        Assert.Equal(CopperScreenEngine.Lightweight, CopperScreenStartupOptions.Parse([], AppContext.BaseDirectory).Engine);
        var defaults = CopperScreenStartupOptions.Default(AppContext.BaseDirectory);
        Assert.Equal(CopperScreenEngine.Lightweight, defaults.Engine);
        Assert.Equal("lightweight-a500-kickstart13", defaults.Profile.Id);
        Assert.True(defaults.HardwareSpecialization);
        var options = Options("--engine", "Legacy");
        var error = Assert.Throws<NotSupportedException>(() => CopperScreenSession.Create(options));
        Assert.Contains("Legacy support is not included", error.Message);
        var roundtrip = CopperScreenSettingsDraft.FromStartupOptions(options).ToStartupOptions(AppContext.BaseDirectory);
        Assert.Equal(CopperScreenEngine.Legacy, roundtrip.Engine);
    }

    [Fact]
    public void RomOnlyStartupCreatesLightweightWithoutChangingDefaultHardware()
    {
        var options = CopperScreenStartupOptions.Parse(["--rom", _rom], AppContext.BaseDirectory);
        Assert.Null(options.Error);
        Assert.False(options.HasExplicitProfile);
        Assert.Equal("lightweight-a500-kickstart13", options.Profile.Id);
        Assert.False(options.Profile.RtcEnabled);
        Assert.Equal(1, options.Profile.FloppyDriveCount);
        using var session = CopperScreenSession.Create(options);
        Assert.IsType<CopperScreenLightweightSession>(session);
    }

    [Theory]
    [InlineData("expanded-copperstart")]
    [InlineData("expanded-m68040-jit-kickstart31-rtg")]
    public void UnsupportedProfilesKeepTheirHardwareAndNeverSelectLegacyAutomatically(string id)
    {
        var options = CopperScreenStartupOptions.Parse(["--profile", id, "--rom", _rom], AppContext.BaseDirectory);
        Assert.Equal(id, options.Profile.Id);
        Assert.Equal(CopperScreenEngine.Lightweight, options.Engine);
        var roundtrip = CopperScreenSettingsDraft.FromStartupOptions(options).ToStartupOptions(AppContext.BaseDirectory);
        Assert.Equal(options.Profile.CpuBackend, roundtrip.Profile.CpuBackend);
        Assert.Equal(options.Profile.Chipset, roundtrip.Profile.Chipset);
        Assert.Equal(options.Profile.KickstartVersion, roundtrip.Profile.KickstartVersion);
        Assert.Equal(options.Profile.RtcEnabled, roundtrip.Profile.RtcEnabled);
        Assert.Equal(options.Profile.FloppyDriveCount, roundtrip.Profile.FloppyDriveCount);
        var error = Assert.Throws<NotSupportedException>(() => CopperScreenSession.Create(roundtrip));
        Assert.Contains("No automatic Legacy fallback", error.Message);
        Assert.Contains("Check the selected boot method", error.Message);
    }

    [Fact]
    public void MissingRomExplainsHowToConfigureItWithoutStartingLegacy()
    {
        var options = CopperScreenStartupOptions.Default(AppContext.BaseDirectory);
        var error = Assert.Throws<NotSupportedException>(() => CopperScreenSession.Create(options));
        Assert.Contains("--kickstart <path>", error.Message);
        Assert.Contains("Settings > Setup", error.Message);
    }

    [Theory]
    [InlineData("EcsAgnus", "EcsDenise", "Pal")]
    [InlineData("AgaAlice", "AgaLisa", "Pal")]
    [InlineData("OcsAgnus", "OcsDenise", "Ntsc")]
    public void SettingsAndSavePreserveUnsupportedChipsets(string dma, string display, string video)
    {
        var draft = CopperScreenSettingsDraft.FromStartupOptions(Options());
        draft.Chipset = new AmigaChipset(Enum.Parse<DmaChipModel>(dma), Enum.Parse<DisplayChipModel>(display), Enum.Parse<VideoStandard>(video));
        draft.KickstartSource = CopperScreenKickstartSource.KickstartRom;
        draft.RomVersion = KickstartVersion.Kickstart31;
        draft.Id = "unsupported-" + dma + "-" + video;
        var options = draft.ToStartupOptions(_directory);
        Assert.Equal(draft.Chipset, options.Profile.Chipset);
        Assert.Equal(KickstartVersion.Kickstart31, options.Profile.KickstartVersion);
        Assert.Throws<NotSupportedException>(() => CopperScreenSession.Create(options));
        var path = CopperScreenProfileStore.Save(draft, _directory, _directory);
        Assert.True(CopperScreenProfile.TryLoad(path, _directory, out var reloaded, out var error), error);
        Assert.Equal(draft.Chipset, reloaded.Chipset);
        Assert.Equal(KickstartVersion.Kickstart31, reloaded.KickstartVersion);
    }

    [Fact]
    public void NewDraftAndFallbackProfileUseNativeA500Defaults()
    {
        var draft = new CopperScreenSettingsDraft();
        Assert.Equal(CopperScreenEngine.Lightweight, draft.Engine);
        Assert.False(draft.RtcEnabled);
        Assert.Equal(1, draft.FloppyDriveCount);
        Assert.Equal(CopperScreenKickstartSource.Kickstart13Rom, draft.KickstartSource);
        var fallback = CopperScreenProfile.LoadDefault(_directory, out var error);
        Assert.NotNull(error); // Missing profile file is not silently declared successful.
        Assert.Equal("lightweight-a500-kickstart13", fallback.Id);
        Assert.False(fallback.RtcEnabled);
        Assert.Equal(1, fallback.FloppyDriveCount);
        Assert.Equal(CopperScreenKickstartSource.Kickstart13Rom, fallback.KickstartSource);
        Assert.Equal(fallback.Id, CopperScreenProfile.NormalizeProfileId("default"));
    }

    [Theory]
    [InlineData("KickstartRom")]
    [InlineData("Kickstart13Rom")]
    public void UnknownRomVersionIsNotDowngradedBySettings(string source)
    {
        var draft = CopperScreenSettingsDraft.FromStartupOptions(Options());
        draft.KickstartSource = Enum.Parse<CopperScreenKickstartSource>(source);
        var unknownVersion = (KickstartVersion)999;
        draft.RomVersion = unknownVersion;
        var options = draft.ToStartupOptions(_directory);
        Assert.Equal(unknownVersion, options.Profile.KickstartVersion);
        Assert.Throws<NotSupportedException>(() => CopperScreenSession.Create(options));
    }

    [Fact]
    public void ExplicitSelectionCreatesOnlyLightweightAndSurvivesSettingsRoundtrip()
    {
        var options = Options();
        var roundtrip = CopperScreenSettingsDraft.FromStartupOptions(options).ToStartupOptions(AppContext.BaseDirectory);
        Assert.Equal(CopperScreenEngine.Lightweight, roundtrip.Engine);
        using var session = CopperScreenSession.Create(roundtrip);
        Assert.IsType<CopperScreenLightweightSession>(session);
        Assert.Equal(48000, session.AudioSampleRate);
        Assert.Null(typeof(CopperScreenSession).Assembly.GetType("CopperScreen.CopperScreenEmulator"));
    }

    [Theory]
    [InlineData("--profile", "expanded-copperstart")]
    [InlineData("--cpu", "jit-m68000")]
    [InlineData("--agnus-slot-kernel", "")]
    [InlineData("--cpu-deferred-bus-batch", "")]
    [InlineData("--engine", "typo")]
    public void UnsupportedExplicitRequestsNeverFallBack(string option, string value)
    {
        Assert.ThrowsAny<Exception>(() => CopperScreenSession.Create(Options(option, value)));
    }

    [Fact]
    public void WritableDriveConfigurationIsAppliedAtMachineCreation()
    {
        var draft = CopperScreenSettingsDraft.FromStartupOptions(Options());
        draft.DriveWriteProtected[0] = false;
        using var session = new CopperScreenLightweightSession(draft.ToStartupOptions(AppContext.BaseDirectory));
        Assert.False(session.Machine.IsDriveWriteProtected(0));
    }

    [Fact]
    public void SessionCopiesAllPixelsAndExactVariableLengthPcmWithoutExtraClockAdvance()
    {
        using var session = new CopperScreenLightweightSession(Options());
        var destination = new int[session.Width * session.Height];
        var audio = new float[session.AudioFramesPerAppFrame(48000) * 2];
        for (var frame = 0; frame < 4; frame++)
        {
            session.RenderNextFrame(destination);
            var cycle = session.Machine.Cycle;
            var native = session.Machine.Framebuffer.Span;
            for (var row = 0; row < 313; row++)
            {
                Assert.True(native.Slice(row * 908, 908).SequenceEqual(destination.AsSpan(row * 1816, 908)));
                Assert.True(native.Slice(row * 908, 908).SequenceEqual(destination.AsSpan(row * 1816 + 908, 908)));
            }
            var count = session.RenderAudio(audio, 48000, 2);
            Assert.Equal(session.Machine.AudioSamples.Length / 2, count);
            for (var i = 0; i < count * 2; i++)
                Assert.Equal(session.Machine.AudioSamples.Span[i] / 32768f, audio[i]);
            Assert.Equal(0, session.RenderAudio(audio, 48000, 2));
            Assert.Equal(cycle, session.Machine.Cycle);
        }
        Assert.Throws<NotSupportedException>(() => session.RenderAudio(audio, 44100, 2));
    }

    [Fact]
    public void MissingSyncUsesAdvertisedAudioCapacityAndKeepsSessionResponsive()
    {
        using var session = new CopperScreenLightweightSession(Options());
        var audio = new float[session.AudioFramesPerAppFrame(48000) * 2];
        var cycle = session.Machine.Cycle;
        session.Machine.WriteWord(0xDFF100, 2, ref cycle, Copper68k.M68kBusAccessKind.CpuDataWrite);
        for (var i = 0; i < 3; i++)
        {
            session.RenderNextFrame(session.Framebuffer);
            var count = session.RenderAudio(audio, 48000, 2);
            Assert.False(session.Machine.BeamSyncRunning);
            Assert.InRange(count, 1010, audio.Length / 2);
            Assert.False(session.IsPaused);
        }
        cycle = session.Machine.Cycle;
        session.Machine.WriteWord(0xDFF100, 0, ref cycle, Copper68k.M68kBusAccessKind.CpuDataWrite);
        for (var i = 0; i < 3; i++)
        {
            session.RenderNextFrame(session.Framebuffer);
            Assert.InRange(session.RenderAudio(audio, 48000, 2), 0, audio.Length / 2);
        }
        Assert.True(session.Machine.BeamSyncRunning);
    }

    [Fact]
    public void InputCommandsDoNotReplayMouseDeltasOnFollowingFrames()
    {
        using var session = new CopperScreenLightweightSession(Options());
        session.MoveMousePort(5, -3);
        var input = session.Machine.Input;
        session.SetMousePresentationPosition(200, 100);
        session.SetMousePortPosition(100, 50);
        Assert.Equal(input, session.Machine.Input); // Absolute host hints must not double relative motion.
        session.SetMouseButtons(true, false);
        Assert.Equal((short)0, session.Machine.Input.MouseDeltaX);
        Assert.Equal((byte)1, session.Machine.Input.MouseButtons);
        session.RenderNextFrame(session.Framebuffer);
        Assert.Equal((short)0, session.Machine.Input.MouseDeltaX);
        session.SetJoystickPort(1, true, false, false, true, true, false);
        Assert.Equal((byte)25, session.Machine.Input.JoystickPort1);
        session.Reset();
        Assert.False(session.IsPrimaryFirePressed);
        Assert.Equal(0, session.Machine.CompletedFrames);
    }

    [Fact]
    public void ReadOnlyMediaEjectRemountAndRejectedReplacementPreserveOwnership()
    {
        using var session = new CopperScreenLightweightSession(Options());
        var disk = CopperScreenAdfImage.FromAdfBytes(new byte[901120], "blank.adf");
        Assert.True(session.InsertLoadedDisk("blank.adf", disk, false));
        Assert.True(session.Machine.IsAdfMounted);
        Assert.True(session.SetDriveWriteProtected(0, false));
        var bad = CopperScreenAdfImage.FromAdfBytes(new byte[901120], "not-adf.ipf");
        Assert.Throws<NotSupportedException>(() => session.InsertLoadedDisk("bad.ipf", bad, true));
        Assert.True(session.Machine.IsAdfMounted);
        Assert.True(session.EjectDisk(0));
        Assert.False(session.Machine.IsAdfMounted);
        Assert.True(session.InsertLoadedDisk("blank.adf", disk, false));
        session.Reset();
        Assert.True(session.Machine.IsAdfMounted);
        Assert.False(session.InsertLoadedDisk(1, "blank.adf", disk, false));
        session.InsertLoadedDisk("blank.adf", disk, true);
        for (var frame = 0; frame < 25; frame++) session.RenderNextFrame(session.Framebuffer);
        Assert.False(session.Machine.IsAdfMounted);
        session.RenderNextFrame(session.Framebuffer);
        Assert.True(session.Machine.IsAdfMounted);
        Assert.False(session.IsDiskSwapPending);
    }

    [Fact]
    public void SteadyAdapterExecutionDoesNotAllocate()
    {
        using var session = new CopperScreenLightweightSession(Options());
        var audio = new float[1924];
        for (var frame = 0; frame < 20; frame++)
        { session.RenderNextFrame(session.Framebuffer); session.RenderAudio(audio, 48000, 2); }
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var frame = 0; frame < 10; frame++)
        { session.RenderNextFrame(session.Framebuffer); session.RenderAudio(audio, 48000, 2); }
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [Fact]
    public void UnsupportedExecutionStopsWithoutFallbackAndRequiresReset()
    {
        using var session = new CopperScreenLightweightSession(Options());
        session.CaptureFatalException(new NotSupportedException("unsupported test edge"));
        Assert.True(session.TogglePaused());
        session.SetStatusText("must not hide fault");
        Assert.Contains("unsupported test edge", session.StatusText);
        Assert.Equal("unsupported test edge", session.FaultMessage);
        var cycle = session.Machine.Cycle;
        session.RenderNextFrame(session.Framebuffer);
        Assert.Equal(cycle, session.Machine.Cycle);
        session.Reset();
        Assert.False(session.IsPaused);
        Assert.Null(session.FaultMessage);
    }

    [Fact]
    public async Task FaultReasonSurvivesRuntimePublicationUntilReset()
    {
        var session = new CopperScreenLightweightSession(Options());
        session.CaptureFatalException(new NotSupportedException("clocked CIA serial output transmission"));
        using var runtime = CopperScreenRuntime.CreateForTests(session, null);
        runtime.Start();
        var paused = await runtime.TogglePausedAsync();
        Assert.True(paused.State.IsPaused);
        Assert.Equal("clocked CIA serial output transmission", paused.State.FaultMessage);
        Assert.Null((await runtime.ResetAsync()).State.FaultMessage);
    }

    [Fact]
    public async Task RuntimeUsesLightweightAudioRateAndSerializesCommands()
    {
        var session = new CopperScreenLightweightSession(Options());
        using var audio = new AudioSink();
        using var runtime = CopperScreenRuntime.CreateForTests(session, audio);
        runtime.Start();
        var limit = DateTime.UtcNow.AddSeconds(5);
        while (Volatile.Read(ref audio.Submissions) == 0 && DateTime.UtcNow < limit) await Task.Delay(10);
        Assert.True(Volatile.Read(ref audio.Submissions) > 0);
        // This PAL OCS ROM stays in short fields. At 48 kHz, rounding the
        // cumulative sample clock gives 958 or 959 stereo frames per field.
        Assert.InRange(audio.LastSampleCount, 1916, 1918);
        Assert.True((await runtime.TogglePausedAsync()).State.IsPaused);
        Assert.Equal(1, audio.DiscardCount);
        Assert.True((await runtime.EjectDiskAsync()).Success);
        Assert.True((await runtime.ResetAsync()).Success);
        Assert.Equal(2, audio.DiscardCount);
        Assert.Equal(Options().Profile.DisplayName, runtime.CurrentState.ProfileName);
        Assert.DoesNotContain("48 kHz stereo required", runtime.CurrentState.StatusText);
    }

    [Fact]
    public void FourDriveStartupAndIndependentPendingSwapsRetainCorrectPaths()
    {
        var draft = CopperScreenSettingsDraft.FromStartupOptions(Options());
        draft.FloppyDriveCount = 4;
        for (var i = 0; i < 4; i++)
        {
            var path = Path.Combine(_directory, $"disk{i}.adf");
            File.WriteAllBytes(path, new byte[901120]);
            draft.DriveDiskPaths[i] = path;
        }
        using var session = new CopperScreenLightweightSession(draft.ToStartupOptions(_directory));
        var states = new CopperScreenDriveState[4];
        session.CaptureDriveStates(states);
        for (var i = 0; i < 4; i++)
        {
            Assert.True(states[i].Connected && states[i].HasDisk && states[i].WriteProtected);
            Assert.Equal(draft.DriveDiskPaths[i], states[i].DiskPath);
            Assert.True(session.SetDriveWriteProtected(i, false));
        }
        var disk = CopperScreenAdfImage.FromAdfBytes(new byte[901120], "replacement.adf");
        Assert.True(session.InsertLoadedDisk(1, "one.adf", disk, true));
        Assert.True(session.InsertLoadedDisk(2, "two.adf", disk, true));
        Assert.True(session.InsertLoadedDisk(3, "three.adf", disk, true));
        Assert.True(session.EjectDisk(2)); // Cancel only DF2's pending insertion.
        session.CaptureDriveStates(states);
        Assert.False(states[0].IsSwapPending);
        Assert.True(states[1].IsSwapPending);
        Assert.False(states[2].IsSwapPending);
        Assert.True(states[3].IsSwapPending);
        Assert.Equal(draft.DriveDiskPaths[0], session.DiskPath);
        var invalid = CopperScreenAdfImage.FromAdfBytes(new byte[901120], "bad.ipf");
        Assert.Throws<NotSupportedException>(() => session.InsertLoadedDisk(3, "bad.ipf", invalid, true));
        for (var frame = 0; frame < 25; frame++) session.RenderNextFrame(session.Framebuffer);
        Assert.False(session.Machine.IsDriveMounted(1));
        Assert.False(session.Machine.IsDriveMounted(3));
        session.RenderNextFrame(session.Framebuffer);
        Assert.False(session.IsDiskSwapPending);
        session.CaptureDriveStates(states);
        Assert.True(states[0].HasDisk && states[1].HasDisk && states[3].HasDisk);
        Assert.False(states[2].HasDisk);
        Assert.Equal("three.adf", states[3].DiskPath);
        Assert.True(session.InsertLoadedDisk(2, "reset.adf", disk, true));
        session.Reset();
        for (var i = 0; i < 4; i++) Assert.True(session.Machine.IsDriveMounted(i));
        Assert.False(session.IsDiskSwapPending);
        Assert.False(session.EjectDisk(-1));
        Assert.False(session.InsertLoadedDisk(4, "invalid.adf", disk, false));
    }

    [Fact]
    public void DisconnectedDriveMediaIsRejectedAndDriveCountSurvivesProfileSave()
    {
        var draft = CopperScreenSettingsDraft.FromStartupOptions(Options());
        draft.DriveDiskPaths[3] = "missing.adf";
        Assert.Throws<NotSupportedException>(() => CopperScreenLightweightSession.Validate(draft.ToStartupOptions(_directory)));
        draft.FloppyDriveCount = 4;
        CopperScreenLightweightSession.Validate(draft.ToStartupOptions(_directory));
        draft.DriveDiskPaths[3] = null;
        draft.Id = "four-drive-test";
        var path = CopperScreenProfileStore.Save(draft, _directory, _directory);
        Assert.True(CopperScreenProfile.TryLoad(path, _directory, out var loaded, out var error), error);
        Assert.Equal(4, loaded.FloppyDriveCount);
    }

    [Fact]
    public async Task RuntimeRoutesExternalDriveCommandsToTheirOwnPublishedState()
    {
        var draft = CopperScreenSettingsDraft.FromStartupOptions(Options());
        draft.FloppyDriveCount = 4;
        var session = new CopperScreenLightweightSession(draft.ToStartupOptions(_directory));
        using var runtime = CopperScreenRuntime.CreateForTests(session, null);
        runtime.Start();
        await runtime.TogglePausedAsync();
        var path = Path.Combine(_directory, "external.adf");
        File.WriteAllBytes(path, new byte[901120]);
        for (var i = 1; i < 4; i++)
        {
            var result = await runtime.InsertDriveDiskAsync(i, path, markChanged: false);
            Assert.True(result.Success);
            Assert.True(result.State.Drives[i].HasDisk);
            Assert.Equal(path, result.State.Drives[i].DiskPath);
            Assert.Null(result.State.DiskPath);
        }
        var ejected = await runtime.EjectDiskAsync(2);
        Assert.True(ejected.Success);
        Assert.True(ejected.State.Drives[1].HasDisk && ejected.State.Drives[3].HasDisk);
        Assert.False(ejected.State.Drives[2].HasDisk);
    }

    [Fact]
    public async Task NewMediaNeverInheritsWritePermissionAndCannotReplaceAnotherMountedOriginal()
    {
        var first = Path.Combine(_directory, "first.adf"); var second = Path.Combine(_directory, "second.adf");
        File.WriteAllBytes(first, new byte[901120]); var secondBytes = new byte[901120]; secondBytes[42] = 37; File.WriteAllBytes(second, secondBytes);
        var draft = CopperScreenSettingsDraft.FromStartupOptions(Options()); draft.FloppyDriveCount = 2;
        var session = new CopperScreenLightweightSession(draft.ToStartupOptions(_directory));
        Assert.True(session.InsertLoadedDisk(0, first, CopperScreenAdfImage.Load(first), false));
        Assert.True(session.SetDriveWriteProtected(0, false));
        Assert.True(session.InsertLoadedDisk(0, second, CopperScreenAdfImage.Load(second), true));
        Assert.True(session.Machine.IsDriveWriteProtected(0)); Assert.False(session.SetDriveWriteProtected(0, false));
        for (var i = 0; i < 27; i++) session.RenderNextFrame(session.Framebuffer);
        Assert.True(session.Machine.IsDriveWriteProtected(0)); Assert.True(session.SetDriveWriteProtected(0, false));
        Assert.True(session.InsertLoadedDisk(1, first, CopperScreenAdfImage.Load(first), false));
        session.TogglePaused(); using var runtime = CopperScreenRuntime.CreateForTests(session); runtime.Start();
        var result = await runtime.SaveAdfAsync(0, first, overwriteExisting: true);
        Assert.False(result.Success); Assert.Contains("another mounted disk", result.Message);
        Assert.Equal(new byte[901120], File.ReadAllBytes(first)); Assert.Equal(secondBytes, File.ReadAllBytes(second));
    }

    private sealed class AudioSink : ICopperScreenAudioOutput
    {
        public int Submissions, LastSampleCount, DiscardCount;
        public int QueuedBufferCount => Math.Min(10, Volatile.Read(ref Submissions));
        public bool Submit(ReadOnlySpan<float> samples)
        { LastSampleCount = samples.Length; Interlocked.Increment(ref Submissions); return true; }
        public void Dispose() { }
        public void DiscardQueuedSamples() => Interlocked.Increment(ref DiscardCount);
    }

    [Fact]
    public async Task RuntimeExportsAdfAndReportsSaveErrorsWithoutChangingMountedSource()
    {
        var session = new CopperScreenLightweightSession(Options());
        var bytes = new byte[901120];
        bytes[20] = 0xA5;
        session.InsertLoadedDisk("original.zip", CopperScreenAdfImage.FromAdfBytes(bytes, "original.adf"), false);
        session.TogglePaused();
        using var runtime = CopperScreenRuntime.CreateForTests(session);
        runtime.Start();
        var savedPath = Path.Combine(_directory, "saved.adf");
        var result = await runtime.SaveAdfAsync(0, savedPath);
        Assert.True(result.Success);
        Assert.Equal(bytes, File.ReadAllBytes(savedPath));
        Assert.Equal("original.zip", result.State.DiskPath);
        var wrongExtension = await runtime.SaveAdfAsync(0, Path.Combine(_directory, "wrong.zip"));
        Assert.False(wrongExtension.Success);
        Assert.True(wrongExtension.State.Drives[0].HasDisk);
        var absent = await runtime.SaveAdfAsync(0, Path.Combine(_directory, "missing", "saved.adf"));
        Assert.False(absent.Success);
        Assert.Equal(bytes, File.ReadAllBytes(savedPath));
    }

    [Fact]
    public async Task InvalidReplacementKeepsTheRunningSessionUsable()
    {
        var session = new CopperScreenLightweightSession(Options());
        session.TogglePaused();
        using var current = CopperScreenRuntime.CreateForTests(session);
        current.Start();
        var invalid = Options("--cpu", "68060");
        Assert.Throws<NotSupportedException>(() => CopperScreenRuntime.CreateReplacement(current,
            () => CopperScreenRuntime.CreateForTests(CopperScreenSession.Create(invalid))));
        Assert.True(current.CurrentState.IsPaused);
        Assert.True((await current.EjectDiskAsync()).Success);
        Assert.True((await current.ResetAsync()).Success);
    }

    [Fact]
    public async Task SuccessfulReplacementStopsOldOwnerBeforeNewWorkerStarts()
    {
        using var current = CopperScreenRuntime.CreateForTests(new CopperScreenLightweightSession(Options()));
        current.Start();
        using var next = CopperScreenRuntime.CreateReplacement(current,
            () => CopperScreenRuntime.CreateForTests(new CopperScreenLightweightSession(Options())));
        Assert.Throws<ObjectDisposedException>(() => current.Start());
        Assert.Equal(0, next.CurrentState.FramesRendered);
        next.Start();
        Assert.True((await next.EjectDiskAsync()).Success);
    }

    [Fact]
    public void RomPickerValidationUsesTheSameFormatChecksAsStartup()
    {
        Assert.Equal(File.ReadAllBytes(_rom), CopperScreenKickstartRomArchive.ReadNativeRom(_rom,
            CopperScreenKickstartSource.Kickstart13Rom, KickstartVersion.Kickstart13));
        var wrong = Path.Combine(_directory, "wrong.rom");
        File.WriteAllBytes(wrong, new byte[1024]);
        Assert.Throws<NotSupportedException>(() => CopperScreenKickstartRomArchive.ReadNativeRom(wrong,
            CopperScreenKickstartSource.Kickstart13Rom, KickstartVersion.Kickstart13));
        var bytes = File.ReadAllBytes(_rom);
        bytes[13] = 40;
        File.WriteAllBytes(wrong, bytes);
        Assert.Throws<NotSupportedException>(() => CopperScreenKickstartRomArchive.ReadNativeRom(wrong,
            CopperScreenKickstartSource.Kickstart13Rom, KickstartVersion.Kickstart13));
    }

    [NativeLightweightFact]
    public void NativeGameplayThroughHostAdapterPreservesValidatedCpuAndOutput()
        => RunNativeReplay(keyboard: false);

    [NativeLightweightFact]
    public void NativeKeyboardPowerUpCapsLockAndA500ResetAreAcknowledged()
    {
        var rom = Environment.GetEnvironmentVariable("COPPERSCREEN_LIGHTWEIGHT_NATIVE_ROM")!;
        var options = CopperScreenStartupOptions.Parse(["--rom", rom], AppContext.BaseDirectory);
        using var session = new CopperScreenLightweightSession(options);
        void Run(int fields)
        {
            for (var i = 0; i < fields; i++) session.RenderNextFrame(session.Framebuffer);
            Assert.False(session.IsPaused);
            Assert.Null(session.Machine.UnsupportedActiveFeature);
        }
        void AssertAcknowledged()
        {
            var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            Assert.Equal(long.MaxValue, typeof(LightweightA500Machine).GetProperty("KeyboardNextCycle", flags)!.GetValue(session.Machine));
        }
        Run(600);
        AssertAcknowledged();
        session.KeyDown(AmigaRawKey.CapsLock);
        session.KeyDown(AmigaRawKey.CapsLock); // Host repeat must be suppressed.
        session.KeyUp(AmigaRawKey.CapsLock);
        Run(20);
        Assert.True(session.Machine.KeyboardCapsLockOn);
        AssertAcknowledged();
        session.KeyDown(AmigaRawKey.CapsLock);
        session.KeyUp(AmigaRawKey.CapsLock);
        Run(20);
        Assert.False(session.Machine.KeyboardCapsLockOn);
        AssertAcknowledged();
        var cycle = session.Machine.Cycle;
        session.KeyDown(AmigaRawKey.Control);
        session.KeyDown(AmigaRawKey.LeftAmiga);
        session.KeyDown(AmigaRawKey.RightAmiga);
        Assert.Equal(cycle, session.Machine.Cycle);
        Assert.Equal(0x2700, session.Machine.Cpu.StatusRegister);
        Assert.True(session.Machine.RomOverlayEnabled);
        session.KeyUp(AmigaRawKey.RightAmiga);
        session.KeyUp(AmigaRawKey.LeftAmiga);
        session.KeyUp(AmigaRawKey.Control);
        Run(600);
        Assert.True(session.Machine.Cycle > cycle);
        AssertAcknowledged();
    }

    [NativeLightweightFact]
    public void NativeKeyboardPressAndReleaseAreAcknowledgedAndGameplayContinues()
        => RunNativeReplay(keyboard: true);

    private void RunNativeReplay(bool keyboard)
    {
        var rom = Environment.GetEnvironmentVariable("COPPERSCREEN_LIGHTWEIGHT_NATIVE_ROM")!;
        var disk = Environment.GetEnvironmentVariable("COPPERSCREEN_LIGHTWEIGHT_NATIVE_ADF")!;
        var script = Environment.GetEnvironmentVariable("COPPERSCREEN_LIGHTWEIGHT_NATIVE_SCRIPT")!;
        using var json = System.Text.Json.JsonDocument.Parse(File.ReadAllText(script));
        var entries = json.RootElement.EnumerateArray().ToArray();
        var protocol = Environment.GetEnvironmentVariable("COPPERSCREEN_LIGHTWEIGHT_NATIVE_PROTOCOL");
        Assert.True(protocol is null or "" or "control-2026-12-13",
            "Use control-2026-12-13 for the current correctness check or unset the protocol for the September reference.");
        using var pictures = protocol == "control-2026-12-13"
            ? IncrementalHash.CreateHash(HashAlgorithmName.SHA256) : null;
        // Use lemmings-cpu-bus-timing-v1.json: the independently validated
        // four-clock CPU bus correction needs the later disk/menu input sequence.
        // Reject the old 3,600-field click before replaying its stale expectations.
        Assert.True(entries.Length == 19 && entries[2].GetProperty("frame").GetInt32() == 7200,
            "Native replay requires Workloads/lemmings-cpu-bus-timing-v1.json.");
        const int warmupFields = 14520;
        const int measuredFields = 3600;
        // Exercise the application default route, not a directly constructed adapter.
        var options = CopperScreenStartupOptions.Parse(["--rom", rom, disk], AppContext.BaseDirectory);
        using var created = CopperScreenSession.Create(options);
        var session = Assert.IsType<CopperScreenLightweightSession>(created);
        var audio = new float[session.AudioFramesPerAppFrame(48000) * 2];
        var output = 1469598103934665603UL;
        const ulong prime = 1099511628211UL;
        var next = 0;
        var activeFields = 0;
        for (var frame = 0; frame < warmupFields + measuredFields; frame++)
        {
            if (keyboard && frame == 11500) session.KeyDown((AmigaRawKey)0x44);
            if (keyboard && frame == 11506) session.KeyUp((AmigaRawKey)0x44);
            while (next < entries.Length && entries[next].GetProperty("frame").GetInt32() == frame)
            {
                var entry = entries[next++];
                if (entry.TryGetProperty("ejectAdf", out var eject) && eject.GetBoolean()) session.EjectDisk(0);
                if (entry.TryGetProperty("adfPath", out var mount))
                {
                    var path = Path.GetFullPath(mount.GetString()!, Path.GetDirectoryName(script)!);
                    session.InsertLoadedDisk(path, CopperScreenDiskImageArchive.LoadDiskImage(path), false);
                }
                if (entry.TryGetProperty("mouseButtons", out var buttons))
                    session.SetMouseButtons((buttons.GetInt32() & 1) != 0, (buttons.GetInt32() & 2) != 0);
                var dx = entry.TryGetProperty("mouseDeltaX", out var x) ? x.GetInt32() : 0;
                var dy = entry.TryGetProperty("mouseDeltaY", out var y) ? y.GetInt32() : 0;
                session.MoveMousePort(dx, dy);
            }
            session.RenderNextFrame(session.Framebuffer);
            var frames = session.RenderAudio(audio, 48000, 2);
            Assert.False(session.IsPaused);
            Assert.False(session.IsInterlaced); // This frozen workload is progressive.
            if (keyboard && frame == 11515)
            {
                // Test-only inspection keeps serial internals out of the host API.
                var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                Assert.Equal(false, typeof(LightweightA500Machine).GetProperty("KeyboardWaitingForHandshake", flags)!.GetValue(session.Machine));
                Assert.Equal(long.MaxValue, typeof(LightweightA500Machine).GetProperty("KeyboardNextCycle", flags)!.GetValue(session.Machine));
            }
            // Hash complete native pictures at fields 12,000, 12,500, …, 18,000 and 18,120.
            if (pictures != null && ((frame >= 11999 && frame % 500 == 499) || frame == warmupFields + measuredFields - 1))
                pictures.AppendData(MemoryMarshal.AsBytes(session.Machine.Framebuffer.Span));
            if (frame < warmupFields) continue;
            var active = false;
            for (var i = 0; i < frames * 2; i++) if (audio[i] != 0) active = true;
            if (active) activeFields++;
            output = (output ^ 284204u) * prime;
            output = (output ^ (uint)(frames * 2)) * prime;
            var pixel = ((frame - warmupFields) * 131) % 284204;
            for (var i = 0; i < 257; i++)
            {
                // Consume the adapter's output, mapped back from host doubled rows.
                output = (output ^ (uint)session.Framebuffer[(pixel / 908) * 1816 + pixel % 908]) * prime;
                pixel = (pixel + 557) % 284204;
            }
            var sample = ((frame - warmupFields) * 17) % (frames * 2);
            for (var i = 0; i < 61; i++)
            {
                output = (output ^ (ushort)(short)(audio[sample] * 32768f)) * prime;
                sample = (sample + 31) % (frames * 2);
            }
        }
        var cpu = session.Machine.Cpu;
        var cpuHash = (1469598103934665603UL ^ cpu.ProgramCounter) * prime;
        cpuHash = (cpuHash ^ cpu.StatusRegister) * prime;
        cpuHash = (cpuHash ^ (ulong)cpu.Cycles) * prime;
        foreach (var value in cpu.D) cpuHash = (cpuHash ^ value) * prime;
        foreach (var value in cpu.A) cpuHash = (cpuHash ^ value) * prime;
        if (pictures != null)
        {
            // Frozen December checkout, current engine and scalar control agree
            // on both keyboard paths. This check is independent of throughput.
            Assert.Equal(2574710472, session.Machine.Cycle);
            Assert.Equal(0x312A90F58D6D1165UL, cpuHash);
            Assert.Equal(0x653AA21AF4FB35A9UL, output);
            Assert.Equal(measuredFields, activeFields);
            Assert.Equal("60E1E227298ABADD71348625113F4E90C27D53D2E9FDD3596A6074E53313E566",
                Convert.ToHexString(pictures.GetHashAndReset()));
        }
        else
        {
            // These identities were validated before timing on 2026-09-25, with
            // scalar controls and level-one captures, for the corrected CPU bus
            // spacing. See docs/engine/LOTUS_III_PERFORMANCE_2026-09-25.md.
            // Earlier scripts, output identities and frozen protocols remain historical.
            Assert.Equal(2574756850, session.Machine.Cycle);
            if (!keyboard) Assert.Equal(0x505451D28DF1C053UL, cpuHash);
            Assert.Equal(0x9DE548805866DC63UL, output);
        }
        Assert.True(activeFields > 0);
        Assert.Equal(entries.Length, next);
        Assert.Null(session.Machine.UnsupportedActiveFeature);
    }

    public sealed class NativeLightweightFactAttribute : FactAttribute
    {
        public NativeLightweightFactAttribute()
        {
            if (new[] { "ROM", "ADF", "SCRIPT" }.Any(suffix =>
                string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("COPPERSCREEN_LIGHTWEIGHT_NATIVE_" + suffix))))
                Skip = "Set COPPERSCREEN_LIGHTWEIGHT_NATIVE_ROM, _ADF and _SCRIPT for native adapter replay (not a throughput gate).";
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task InteractiveSlotUsesPresentButtonsAndNeverLeavesControlStuck(bool savedButtons)
    {
        var session = new CopperScreenLightweightSession(Options());
        session.KeyDown(AmigaRawKey.Control);
        session.KeyDown(AmigaRawKey.CapsLock);
        session.KeyUp(AmigaRawKey.CapsLock);
        session.SetMouseButtons(savedButtons, false);
        session.SetJoystickActions(1, savedButtons ? CopperScreenJoystickActions.Fire : CopperScreenJoystickActions.None);
        session.TogglePaused();
        using var runtime = CopperScreenRuntime.CreateForTests(session);
        var directory = runtime.StateDirectory(_directory)!;
        runtime.Start();
        Assert.True((await runtime.DebugAsync("set d1 3131")).Success);
        Assert.True((await runtime.SaveSlotAsync(directory, 0)).Success);
        runtime.KeyUp(AmigaRawKey.Control);
        runtime.SetMouseButtons(!savedButtons, false);
        runtime.SetJoystickActions(1, !savedButtons ? CopperScreenJoystickActions.Fire : CopperScreenJoystickActions.None);
        var load = await runtime.LoadSlotAsync(directory, 0);
        Assert.True(load.Success, load.Message);
        Assert.True(session.Machine.KeyboardCapsLockOn);
        Assert.Equal(!savedButtons, load.State.IsPrimaryFirePressed);
        runtime.KeyDown(AmigaRawKey.LeftAmiga);
        runtime.KeyDown(AmigaRawKey.RightAmiga);
        var after = await runtime.DebugAsync("pause");
        // A Ctrl held only when saving would reset the machine here.
        Assert.Equal(0x3131u, after.State.DebugSnapshot!.Cpu.DataRegisters[1]);
        using var raw = new CopperScreenLightweightSession(Options());
        raw.LoadSlot(CopperScreenRuntime.SlotPath(directory, 0), Path.Combine(directory, "raw-prev.cps"));
        Assert.Equal(savedButtons, raw.IsPrimaryFirePressed);
    }

    [Fact]
    public async Task SlotsRestoreOnOwnerPreserveTheOutgoingBranchAndRejectDamagedStates()
    {
        var session = new CopperScreenLightweightSession(Options());
        session.RenderNextFrame(session.Framebuffer);
        session.TogglePaused();
        using var runtime = CopperScreenRuntime.CreateForTests(session);
        var directory = runtime.StateDirectory(_directory)!;
        runtime.Start();
        Assert.True((await runtime.DebugAsync("set d1 2222")).Success);
        Assert.True((await runtime.SaveSlotAsync(directory, 0)).Success);
        var path = CopperScreenRuntime.SlotPath(directory, 0);
        using (var stream = File.OpenRead(path))
        {
            var preview = CopperScreenSlotPreview.Read(stream);
            Assert.Equal(1, preview.Field);
            Assert.Equal(176 * 110, preview.Pixels.Length);
        }
        Assert.True((await runtime.DebugAsync("set d1 3333")).Success);
        Assert.True((await runtime.DebugAsync("frame")).Success);
        Assert.True((await runtime.LoadSlotAsync(directory, 0)).Success);
        Assert.True(session.IsPaused);
        Assert.Equal(0x2222u, session.Machine.Cpu.D[1]);
        Assert.Equal(1, session.Machine.CompletedFrames);
        Assert.True((await runtime.LoadSlotAsync(directory, -1)).Success);
        Assert.Equal(0x3333u, session.Machine.Cpu.D[1]);
        Assert.Equal(2, session.Machine.CompletedFrames);
        var bytes = File.ReadAllBytes(path);
        bytes[^7] ^= 128;
        File.WriteAllBytes(path, bytes);
        var live = session.Machine;
        Assert.False((await runtime.LoadSlotAsync(directory, 0)).Success);
        Assert.Same(live, session.Machine);
        Assert.Equal(0x3333u, session.Machine.Cpu.D[1]);
        Assert.True((await runtime.LoadSlotAsync(directory, -1)).Success);
        Assert.Equal(0x2222u, session.Machine.Cpu.D[1]);
    }

    [Fact]
    public void AtomicSlotSurvivesFailedReplacementAndReopensInANewSession()
    {
        var path = Path.Combine(_directory, "quick.cps");
        using (var first = new CopperScreenLightweightSession(Options()))
        {
            first.RenderNextFrame(first.Framebuffer);
            first.SaveSlot(path);
        }
        Assert.Throws<IOException>(() => CopperScreenAtomicFile.WriteSnapshot(path, stream =>
        {
            stream.Write([1, 2, 3]);
            throw new IOException("out of space");
        }));
        Assert.Empty(Directory.GetFiles(_directory, ".slot-*.tmp"));
        using var fresh = new CopperScreenLightweightSession(Options());
        fresh.LoadSlot(path, Path.Combine(_directory, "previous.cps"));
        Assert.Equal(1, fresh.Machine.CompletedFrames);
        fresh.RenderNextFrame(fresh.Framebuffer);
        Assert.Equal(2, fresh.Machine.CompletedFrames);
    }

    [Fact]
    public void DebuggerReportsLiveBankedPointersAndFullAddresses()
    {
        using var session = new CopperScreenLightweightSession(Options());
        Assert.True(session.Debug("set a7 12345678", out _));
        var state = session.DebugSnapshot!.Cpu;
        Assert.Equal(0x12345678u, state.SupervisorStackPointer);
        Assert.Contains("SSP=$12345678", state.FormatRegisters());
        session.Machine.Cpu.StatusRegister = 0;
        Assert.True(session.Debug("set a7 7fff0", out _));
        state = session.DebugSnapshot!.Cpu;
        Assert.Equal(0x7fff0u, state.UserStackPointer);
        Assert.Equal(0x12345678u, state.SupervisorStackPointer);
        var expanded = state with
        {
            ProgramCounter = 0x08012344, LastInstructionProgramCounter = 0x08012342,
            M68020StateEnabled = true, MasterStackPointer = 0x08876540
        };
        var text = expanded.FormatRegisters();
        Assert.Contains("PC=$08012344", text);
        Assert.Contains("LastPC=$08012342", text);
        Assert.Contains("MSP=$08876540", text);
    }

    [Fact]
    public void DebuggerTogglesAliasedInstructionAddressesAndValidatesCommandsBeforeRunning()
    {
        using var session = new CopperScreenLightweightSession(Options());
        Assert.True(session.Debug("break fffc0100", out _));
        Assert.Single(session.DebugSnapshot!.Diagnostics);
        Assert.True(session.Debug("break fffc0100", out _));
        Assert.Empty(session.DebugSnapshot!.Diagnostics);
        var clock = session.Machine.Cycle;
        foreach (var command in new[] { "break 1001", "run now", "step bad", "frame 1000", "close all", "trace off", "d 123" })
        {
            Assert.False(session.Debug(command, out _), command);
            Assert.True(session.IsPaused);
            Assert.Equal(clock, session.Machine.Cycle);
            Assert.NotNull(session.DebugSnapshot);
        }
        Assert.True(session.Debug("break\t$fc0100", out _));
        Assert.Single(session.DebugSnapshot!.Diagnostics);
        Assert.True(session.Debug("d fffc0100", out _));
        Assert.StartsWith(">● 00FC0100", session.DebugSnapshot!.Disassembly[0]);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void DebuggerRunsToAnInstructionOnceAndKeepsAnyExistingBreakpoint(bool persistent)
    {
        var rom = File.ReadAllBytes(_rom);
        // MOVE.L #$12345678,D0 · NOP · BRA.B back to the first instruction.
        new byte[] { 0x20, 0x3c, 0x12, 0x34, 0x56, 0x78, 0x4e, 0x71, 0x60, 0xf6 }.CopyTo(rom, 0x100);
        File.WriteAllBytes(_rom, rom);
        using var session = new CopperScreenLightweightSession(Options());
        Assert.True(session.Debug("d 100", out _));
        if (persistent) Assert.True(session.Debug("break fc0106", out _));
        Assert.False(session.Debug("until fc0107", out _));
        Assert.False(session.Debug("until fc0106 1", out _));
        Assert.True(session.IsPaused);
        Assert.True(session.Debug("until $fffc0106", out var message), message);
        Assert.False(session.IsPaused);
        Assert.Null(session.DebugSnapshot);
        session.RenderNextFrame(session.Framebuffer);
        var stop = Assert.IsType<CopperScreenDebugSnapshot>(session.DebugSnapshot);
        Assert.True(session.IsPaused);
        Assert.Equal(0xfc0106u, stop.Cpu.ProgramCounter);
        Assert.Equal(0x12345678u, stop.Cpu.DataRegisters[0]);
        Assert.Contains("00FC0106", stop.Disassembly[0]);
        Assert.Equal(persistent ? 1 : 0, stop.Diagnostics.Length);
        Assert.True(session.Debug("run", out _));
        session.RenderNextFrame(session.Framebuffer);
        Assert.Equal(persistent, session.IsPaused);
        Assert.Equal(persistent ? 0 : 1, session.Machine.CompletedFrames);
    }

    [Theory]
    [InlineData("pause")]
    [InlineData("toggle")]
    [InlineData("break")]
    [InlineData("reset")]
    public void DebuggerDropsARunToStopOnAnEarlierPauseOrReset(string interrupt)
    {
        using var session = new CopperScreenLightweightSession(Options());
        if (interrupt == "break") Assert.True(session.Debug("break fc0100", out _));
        Assert.True(session.Debug("until fc0200", out var message), message);
        if (interrupt == "reset") session.Reset();
        if (interrupt == "toggle") session.TogglePaused();
        if (interrupt == "break")
        {
            session.RenderNextFrame(session.Framebuffer);
            Assert.True(session.IsPaused);
            Assert.Contains("00FC0100", Assert.Single(session.DebugSnapshot!.Diagnostics));
        }
        else
        {
            Assert.True(session.Debug("pause", out _));
            Assert.Empty(session.DebugSnapshot!.Diagnostics);
        }
    }

    [Fact]
    public void DebuggerContinuesCpuTraceWithoutAnUnrelatedBreakpoint()
    {
        using var session = new CopperScreenLightweightSession(Options());
        Assert.True(session.Debug("trace", out _));
        Assert.True(session.Debug("run", out _));
        session.RenderNextFrame(session.Framebuffer);
        Assert.True(session.Debug("pause", out _));
        var trace = session.DebugSnapshot!.Inspector["CPU trace"];
        Assert.Contains("00FC0100  60FE", trace);
        Assert.Equal(1, session.Machine.CompletedFrames);
        Assert.True(session.Debug("trace", out _));
        Assert.Contains("Choose Trace", session.DebugSnapshot!.Inspector["CPU trace"]);
    }

    [Fact]
    public void DebuggerTogglesSignExtendedWatchAndMemoryAddressesOnThe24BitBus()
    {
        using var session = new CopperScreenLightweightSession(Options());
        Assert.True(session.Debug("watch w ffdff180 2", out var message), message);
        Assert.Contains("00DFF180", Assert.Single(session.DebugSnapshot!.Diagnostics));
        Assert.True(session.Debug("watch w dff180 2", out _));
        Assert.Empty(session.DebugSnapshot!.Diagnostics);
        Assert.True(session.Debug("m fffc0101", out _));
        Assert.StartsWith("00FC0100  60FE", session.DebugSnapshot!.Inspector["Memory"]);
        Assert.False(session.Debug("watch rw ffffffff 2", out _));
    }

    [Fact]
    public void DebuggerTimesSwapsAndPulsesByGuestFieldsAcrossRepeatedStops()
    {
        using var session = new CopperScreenLightweightSession(Options());
        var disk = CopperScreenAdfImage.FromAdfBytes(new byte[901120], "blank.adf");
        Assert.True(session.InsertLoadedDisk("blank.adf", disk, true));
        session.PulsePrimaryFire(2);
        Assert.True(session.Debug("break fc0100", out _));
        for (var i = 0; i < 30; i++)
        {
            Assert.True(session.Debug("run", out _));
            session.RenderNextFrame(session.Framebuffer);
            Assert.Equal("Breakpoint", session.DebugSnapshot!.ReasonCode);
        }
        Assert.Equal(0, session.Machine.CompletedFrames);
        Assert.False(session.Machine.IsAdfMounted);
        Assert.True(session.Debug("clear", out _));
        for (var i = 1; i <= 26; i++)
        {
            Assert.True(session.Debug("frame", out _));
            Assert.Equal(i, session.Machine.CompletedFrames);
            Assert.Equal(i < 2, session.IsPrimaryFirePressed);
            Assert.Equal(i > 25, session.Machine.IsAdfMounted);
        }
        Assert.False(session.IsDiskSwapPending);
    }

    [Theory]
    [InlineData("over")]
    [InlineData("out")]
    public async Task DebuggerRecordsEveryCompletedFieldBeforeTheSubroutineReturns(string command)
    {
        var bytes = File.ReadAllBytes(_rom);
        // BSR +4, BRA *, NOP, MOVE.W #40000,D0, DBF D0,*, RTS
        Convert.FromHexString("610460FE4E71303C9C4051C8FFFE4E75").CopyTo(bytes, 0x100);
        File.WriteAllBytes(_rom, bytes);
        var session = new CopperScreenLightweightSession(Options());
        var m = session.Machine;
        long cycle = m.Cycle;
        m.WriteByte(0xbfe201, 3, ref cycle, Copper68k.M68kBusAccessKind.CpuDataWrite);
        m.WriteByte(0xbfe001, 2, ref cycle, Copper68k.M68kBusAccessKind.CpuDataWrite);
        m.Cpu.Cycles = m.Cycle;
        session.TogglePaused();
        session.PulsePrimaryFire(2);
        using var runtime = CopperScreenRuntime.CreateForTests(session);
        runtime.Start();
        var movie = Path.Combine(_directory, command + ".mkv");
        Assert.True((await runtime.StartRecordingAsync(movie)).Success);
        if (command == "out") Assert.True((await runtime.DebugAsync("step")).Success);
        var stop = await runtime.DebugAsync(command);
        Assert.True(stop.Success, stop.Message);
        var snapshot = stop.State.DebugSnapshot!;
        Assert.Equal("Step", snapshot.ReasonCode);
        Assert.Equal(0xfc0102u, snapshot.Cpu.ProgramCounter);
        Assert.InRange(snapshot.FrameNumber, 2, 8);
        var next = await runtime.DebugAsync("frame");
        Assert.Equal(snapshot.FrameNumber + 1, next.State.DebugSnapshot!.FrameNumber);
        var result = await runtime.StopRecordingAsync();
        Assert.True(result.Success, result.Message);
        Assert.Contains($"Saved {snapshot.FrameNumber + 1} fields", result.Message);
        Assert.False(stop.State.IsPrimaryFirePressed);
        var file = File.ReadAllBytes(movie);
        var duration = file.AsSpan().IndexOf(new byte[] { 0x44, 0x89, 0x88 });
        var seconds = BinaryPrimitives.ReadDoubleBigEndian(file.AsSpan(duration + 3)) / 10000;
        Assert.InRange(Math.Abs(seconds - (snapshot.FrameNumber + 1) / 50d), 0, 0.001);
    }

    [Theory]
    [InlineData("OcsAgnus", 312)]
    [InlineData("Agnus8372A", 312)]
    [InlineData("Agnus8375Pal2M", 313)]
    [InlineData("AgaAlice", 313)]
    public void StartupDelayMustFinishInsideTheActualFirstRomField(string dma, int lines)
    {
        var chip = Enum.Parse<DmaChipModel>(dma);
        var draft = CopperScreenSettingsDraft.FromStartupOptions(Options());
        draft.Chipset = draft.Chipset with { DmaChip = chip };
        if (chip == DmaChipModel.Agnus8375Pal2M)
        {
            draft.ChipRamKb = 2048;
            draft.PseudoFastRamKb = 0;
        }
        if (chip == DmaChipModel.AgaAlice)
        {
            var rom = new byte[524288];
            BinaryPrimitives.WriteUInt32BigEndian(rom, 0x70000);
            BinaryPrimitives.WriteUInt32BigEndian(rom.AsSpan(4), 0xF80100);
            BinaryPrimitives.WriteUInt16BigEndian(rom.AsSpan(12), 40);
            BinaryPrimitives.WriteUInt16BigEndian(rom.AsSpan(0x100), 0x60FE);
            File.WriteAllBytes(_rom, rom);
            draft = CopperScreenMachinePresets.Apply(draft, CopperScreenMachineModel.Amiga1200);
            draft.KickstartRomPath = _rom;
            draft.RomVersion = KickstartVersion.Kickstart31;
        }
        var end = lines * 454;
        draft.StartupDiagnostics = draft.StartupDiagnostics with { Enabled = true, CpuDelayCycles = end - 1 };
        using var session = new CopperScreenLightweightSession(draft.ToStartupOptions(_directory));
        Assert.Equal(end - 1, session.Machine.Cycle);
        session.RenderNextFrame(session.Framebuffer);
        Assert.Equal(1, session.Machine.CompletedFrames);
        session.Reset();
        Assert.Equal(end - 1, session.Machine.Cycle);
        draft.StartupDiagnostics = draft.StartupDiagnostics with { CpuDelayCycles = end };
        var error = Assert.Throws<InvalidOperationException>(() => draft.ToStartupOptions(_directory));
        Assert.Contains((end - 1).ToString(), error.Message);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WatchpointRecordsOnlyWhenTheIssuingInstructionCompletesAField(bool crossing)
    {
        var bytes = File.ReadAllBytes(_rom);
        // MOVE.W #$1234,$DFF180, then BRA *.
        Convert.FromHexString("33FC123400DFF18060FE").CopyTo(bytes, 0x100);
        File.WriteAllBytes(_rom, bytes);
        var draft = CopperScreenSettingsDraft.FromStartupOptions(Options());
        draft.StartupDiagnostics = draft.StartupDiagnostics with
        {
            Enabled = crossing,
            CpuDelayCycles = 312 * 454 - 1
        };
        var session = new CopperScreenLightweightSession(draft.ToStartupOptions(_directory));
        session.TogglePaused();
        session.PulsePrimaryFire(1);
        using var runtime = CopperScreenRuntime.CreateForTests(session);
        runtime.Start();
        Assert.True((await runtime.DebugAsync("watch w ffdff180 2")).Success);
        Assert.True((await runtime.StartRecordingAsync(Path.Combine(_directory, "stop.mkv"))).Success);
        Assert.True((await runtime.DebugAsync("run")).Success);
        long lastSeen = -1;
        for (var n = 0; n < 200 && runtime.CurrentState.DebugSnapshot?.ReasonCode != "Watchpoint"; n++)
        {
            runtime.TryAcquireNextPresentationFrame(ref lastSeen)?.Dispose();
            await Task.Delay(5);
        }
        var state = runtime.CurrentState;
        var stop = Assert.IsType<CopperScreenDebugSnapshot>(state.DebugSnapshot);
        Assert.Equal("Watchpoint", stop.ReasonCode);
        Assert.Equal(crossing ? 1 : 0, stop.FrameNumber);
        Assert.Equal(!crossing, state.IsPrimaryFirePressed);
        var next = await runtime.DebugAsync("frame");
        Assert.True(next.Success, next.Message);
        var movie = await runtime.StopRecordingAsync();
        Assert.True(movie.Success, movie.Message);
        Assert.Contains(crossing ? "Saved 2 fields" : "Saved 1 fields", movie.Message);
    }

    [Fact]
    public void DebuggerDoesNotReuseTheFirstFieldOfAPreviousBoot()
    {
        using var session = new CopperScreenLightweightSession(Options());
        Assert.True(session.Debug("trace", out _));
        Assert.True(session.Debug("frame", out _));
        var first = Assert.IsType<CopperScreenDebugField>(session.DebugSnapshot!.Graphics!.Field);
        session.Reset();
        Assert.True(session.Debug("pause", out _));
        Assert.Null(session.DebugSnapshot!.Graphics!.Field);
        Assert.True(session.Debug("frame", out _));
        var fresh = Assert.IsType<CopperScreenDebugField>(session.DebugSnapshot!.Graphics!.Field);
        Assert.Equal(first.Number, fresh.Number);
        Assert.NotSame(first, fresh);
    }

    [Fact]
    public async Task DebuggerRunsOnOwnerAndRefreshesViewsOnlyAtStops()
    {
        var session = new CopperScreenLightweightSession(Options());
        session.TogglePaused();
        using var runtime = CopperScreenRuntime.CreateForTests(session);
        runtime.Start();
        var opened = await runtime.DebugAsync();
        Assert.True(opened.Success);
        var snapshot = Assert.IsType<CopperScreenDebugSnapshot>(opened.State.DebugSnapshot);
        Assert.True(opened.State.IsPaused);
        Assert.Contains("BRA.B", snapshot.Disassembly[0]);
        Assert.Contains("DMACON", snapshot.Inspector["Chipset"]);
        Assert.Contains("COP1LC", snapshot.Inspector["Copper RAM"]);
        Assert.Contains("AUD3", snapshot.Inspector["Paula"]);
        Assert.Contains("60FE", (await runtime.DebugAsync("m fc0100")).State.DebugSnapshot!.Inspector["Memory"]);
        Assert.False((await runtime.DebugAsync("watch w ffffffff 2")).Success);
        Assert.True((await runtime.DebugAsync("break fc0100")).Success);
        Assert.True((await runtime.DebugAsync("set d1 1234")).Success);
        var traced = await runtime.DebugAsync("trace");
        Assert.Contains("Trace on", traced.State.DebugSnapshot!.Message);
        var run = await runtime.DebugAsync("run");
        Assert.Null(run.State.DebugSnapshot);
        long lastSeen = -1;
        for (var n = 0; n < 200 && runtime.CurrentState.DebugSnapshot?.ReasonCode != "Breakpoint"; n++)
        {
            runtime.TryAcquireNextPresentationFrame(ref lastSeen)?.Dispose();
            await Task.Delay(5);
        }
        Assert.True(runtime.CurrentState.IsPaused, runtime.CurrentState.ToString());
        var stopped = Assert.IsType<CopperScreenDebugSnapshot>(runtime.CurrentState.DebugSnapshot);
        Assert.Equal("Breakpoint", stopped.ReasonCode);
        Assert.Equal(0x1234u, stopped.Cpu.DataRegisters[1]);
        Assert.Equal(0u, snapshot.Cpu.DataRegisters[1]);
        var step = await runtime.DebugAsync("step");
        Assert.True(step.State.DebugSnapshot!.Cpu.Cycles > stopped.Cpu.Cycles);
        Assert.Contains("60FE", step.State.DebugSnapshot.Inspector["CPU trace"]);
        Assert.True((await runtime.DebugAsync("clear")).Success);
        var frame = await runtime.DebugAsync("frame");
        Assert.Equal(snapshot.FrameNumber + 1, frame.State.DebugSnapshot!.FrameNumber);
        Assert.True(frame.State.IsPaused);
        var graphics = frame.State.DebugSnapshot.Graphics!;
        Assert.True(graphics.Recording);
        Assert.NotEmpty(graphics.Levels);
        var field = Assert.IsType<CopperScreenDebugField>(graphics.Field);
        Assert.Equal(snapshot.FrameNumber, field.Number);
        Assert.Equal(field.Width * field.Height, field.Pixels.Length);
        Assert.Equal(227, field.ClocksPerLine);
        Assert.Same(field, (await runtime.DebugAsync("step")).State.DebugSnapshot!.Graphics!.Field);
        var off = (await runtime.DebugAsync("trace")).State.DebugSnapshot!.Graphics!;
        Assert.False(off.Recording);
        Assert.Empty(off.Levels);
        Assert.Null(off.Field);
        var release = await runtime.DebugAsync("close");
        Assert.True(release.Success);
        Assert.Null(release.State.DebugSnapshot);
        Assert.False(release.State.IsPaused);
    }

    private sealed class NativeIdeFactAttribute : FactAttribute
    {
        public NativeIdeFactAttribute()
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("COPPERSCREEN_KICKSTART205_ROM")) ||
                string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("COPPERSCREEN_A600_IDE_PROOF")))
                Skip = "Set COPPERSCREEN_KICKSTART205_ROM and COPPERSCREEN_A600_IDE_PROOF for the A600HD guest write.";
        }
    }

    [NativeIdeFact]
    public void NativeA600HdSlotResumesMidWriteAndPreservesTheNewerGuestFilesOnClose()
    {
        var path = Path.Combine(_directory, "master.hdf");
        var fixture = Environment.GetEnvironmentVariable("COPPERSCREEN_A600_IDE_PROOF")!;
        File.Copy(Path.Combine(fixture, "boot.hdf"), path);
        var original = Digest(path);
        var quick = Path.Combine(_directory, "quick.cps");
        var previous = Path.Combine(_directory, "previous.cps");
        var draft = CopperScreenMachinePresets.Apply(CopperScreenSettingsDraft.FromStartupOptions(Options()),
            CopperScreenMachineModel.Amiga600);
        draft.KickstartSource = CopperScreenKickstartSource.KickstartRom;
        draft.KickstartRomPath = Environment.GetEnvironmentVariable("COPPERSCREEN_KICKSTART205_ROM");
        draft.RomVersion = KickstartVersion.Kickstart20;
        draft.HardDrives.Add(new(0, path, false, 0));
        var options = draft.ToStartupOptions(_directory);
        byte[] expected;
        using (var live = new CopperScreenLightweightSession(options))
        {
            Step(live, 1);
            live.SaveSlot(quick);
            Step(live, 234);
            // Stop the guest in the data phase. The subsequent field end
            // already has the whole sector buffered and BSY asserted.
            Assert.True(live.Debug("watch w da2000 2", out _));
            Assert.True(live.Debug("run", out _));
            Step(live, 1);
            Assert.True(live.IsPaused, $"Did not catch data write at {live.Machine.Cycle}");
            Assert.Equal(235, live.Machine.CompletedFrames);
            live.SaveSlot(quick);
            var active = State(live);
            Assert.True(live.Debug("m da2000", out _));
            var board = live.DebugSnapshot!.Inspector["Chipset"];
            Assert.Contains("ATA master  writable  command 30  status 58", board);
            Assert.Contains("PIO ", board);
            Assert.DoesNotContain("PIO 0/", board);
            Assert.True(live.Debug("close", out _));
            Assert.Equal(active, State(live));
            Step(live, 1);
            Assert.True(live.Debug("m da201c", out _));
            var busy = live.DebugSnapshot!.Inspector["Chipset"];
            Assert.Contains("ATA master  writable  command 30  status 80", busy);
            Assert.Contains("Buffered write 512 bytes", busy);
            Assert.Contains("Next drive cycle", busy);
            Assert.True(live.Debug("close", out _));
            Step(live, 364);
            expected = State(live);
        }
        CheckFiles(verified: false);
        // The shipped A600 profile must see the same IDE sector journal as the desktop.
        var fromCommand = CopperScreenStartupOptions.Parse(
            ["--profile", "a600-ecs-pal", "--kickstart", draft.KickstartRomPath!, "--hdf-rdb-writable", path],
            AppContext.BaseDirectory, userDataDirectory: _directory);
        Assert.Null(fromCommand.Error);
        using (var secondBoot = new CopperScreenLightweightSession(fromCommand)) Step(secondBoot, 750);
        CheckFiles(verified: true);
        var journal = Digest(path + ".copper-delta");
        using (var restored = new CopperScreenLightweightSession(options))
        {
            restored.LoadSlot(quick, previous, interactive: true);
            Assert.Equal(235, restored.Machine.CompletedFrames);
            Step(restored, 365);
            Assert.Equal(expected, State(restored));
            restored.SaveSlot(Path.Combine(_directory, "fork.cps"));
        }
        Assert.Equal(journal, Digest(path + ".copper-delta"));
        Assert.Equal(original, Digest(path));
        CheckFiles(verified: true);

        static byte[] Digest(string file)
        {
            using var source = File.OpenRead(file);
            return SHA256.HashData(source);
        }
        static void Step(CopperScreenLightweightSession session, int fields)
        {
            for (var i = 0; i < fields; i++) session.RenderNextFrame(session.Framebuffer);
        }
        static byte[] State(CopperScreenLightweightSession session)
        {
            using var state = new MemoryStream();
            session.Machine.SaveState(state);
            return SHA256.HashData(state.GetBuffer().AsSpan(0, (int)state.Length));
        }
        void CheckFiles(bool verified)
        {
            using var disk = CopperDisk.FileSystem.DiskImageSession.Open(path);
            var volume = Assert.Single(disk.Volumes);
            volume.Mount();
            var entries = volume.ReadDirectory(volume.Root);
            byte[] Read(string name)
            {
                using var buffer = new MemoryStream();
                volume.CopyFileTo(Assert.Single(entries, e => e.Name == name), buffer);
                return buffer.ToArray();
            }
            Assert.Equal(Enumerable.Range(0, 1200).Select(n => (byte)(n * 17 + (n >> 5))), Read("proof.bin"));
            if (verified)
                Assert.Equal("Second boot compared 1200 bytes through dos.library.\n"u8.ToArray(), Read("verified.txt"));
            else Assert.DoesNotContain(entries, e => e.Name == "verified.txt");
        }
    }

    [Theory]
    [InlineData(false, 1024)]
    [InlineData(true, 2048)]
    public void A600PersistsAsDistinctEcsMotherboardAndRestartsWithWritableIde(bool hd, int chip)
    {
        var current = CopperScreenSettingsDraft.FromStartupOptions(Options());
        var model = CopperScreenMachineModel.Amiga600;
        var draft = CopperScreenLaunchWorkflow.SelectStartChoice(current,
            CopperScreenBootMethods.Choice(model, CopperScreenBootMethod.KickstartRom));
        Assert.Equal(model, CopperScreenMachinePresets.Identify(draft));
        Assert.Equal(9, CopperScreenLaunchWorkflow.StartChoice(draft));
        Assert.Equal(["AccurateM68000"], CopperScreenMachinePresets.CpuChoices(draft));
        Assert.Equal(CopperScreenBundledMiniRom.Included, CopperScreenMachinePresets.CanUseMinimalBoot(draft));
        var rom = new byte[524288];
        BinaryPrimitives.WriteUInt32BigEndian(rom.AsSpan(), 0x70000);
        BinaryPrimitives.WriteUInt32BigEndian(rom.AsSpan(4), 0xf80100);
        BinaryPrimitives.WriteUInt16BigEndian(rom.AsSpan(12), 37);
        BinaryPrimitives.WriteUInt16BigEndian(rom.AsSpan(14), 350);
        "scsi.device"u8.CopyTo(rom.AsSpan(128));
        rom[256] = 0x60; rom[257] = 0xfe;
        var path = Path.Combine(_directory, "k205.rom");
        File.WriteAllBytes(path, rom);
        draft.KickstartRomPath = path;
        draft.ChipRamKb = chip;
        if (hd)
        {
            var image = Path.Combine(_directory, "master.hdf");
            File.WriteAllBytes(image, new byte[1024 * 1024]);
            draft.HardDrives.Add(new(0, image, false, 0));
        }
        var config = CopperScreenProfileStore.Save(draft, _directory, _directory);
        Assert.True(CopperScreenProfile.TryLoad(config, _directory, out var profile, out var error), error);
        var reloaded = CopperScreenSettingsDraft.FromProfile(profile);
        Assert.Equal(model, CopperScreenMachinePresets.Identify(reloaded));
        var options = reloaded.ToStartupOptions(_directory);
        using var session = new CopperScreenLightweightSession(options);
        Assert.True(session.Machine.IsA600);
        Assert.Equal(chip * 1024, session.Machine.ChipRam.Length);
        Assert.Contains(hd ? "600HD" : "600", session.ProfileName);
        Assert.True(session.Debug("m da201c", out _));
        var panels = session.DebugSnapshot!.Inspector;
        Assert.Contains("Gayle", panels["Chipset"]);
        Assert.Contains(hd ? "ATA master" : "IDE empty", panels["Chipset"]);
        Assert.Contains("PRA", panels["Chipset"]);
        Assert.Contains(hd ? "00DA201C  50FF" : "00DA201C  FFFF", panels["Memory"]);
        Assert.True(session.Debug("close", out _));
        session.RenderNextFrame(session.Framebuffer);
        session.TogglePaused();
        using (var replacement = new CopperScreenLightweightSession(options, session))
        {
            replacement.RenderNextFrame(replacement.Framebuffer);
            Assert.True(replacement.Machine.IsA600);
        }
        if (!hd) return;
        BinaryPrimitives.WriteUInt16BigEndian(rom.AsSpan(14), 299);
        File.WriteAllBytes(path, rom);
        Assert.Contains("37.350", Assert.Throws<NotSupportedException>(() =>
            new CopperScreenLightweightSession(options, session)).Message);
        session.TogglePaused();
        session.RenderNextFrame(session.Framebuffer);
        Assert.Null(session.FaultMessage);
    }

    public void Dispose() => Directory.Delete(_directory, recursive: true);
}
