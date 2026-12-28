using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CopperMod.Amiga.Lightweight;

namespace CopperScreen;

internal sealed partial record GameLongplayAction(string Kind, string Control, int Frames, int X = 0, int Y = 0)
{
    internal static readonly string[] Keys = Enum.GetNames<AmigaRawKey>().Where(k =>
        k is not ("LeftAmiga" or "RightAmiga" or "CapsLock")).ToArray();
    private static readonly string[] Stick = ["up", "down", "left", "right", "up-left", "up-right",
        "down-left", "down-right", "fire", "second-fire", "left-fire", "right-fire", "up-fire", "down-fire"];
    private static readonly string[] Pad = [..Stick, "green", "yellow", "play", "reverse", "forward"];
    // Structural validation accepts both historical formats. New decisions
    // must also fit the current device, including remembered actions.
    internal static string[] DirectionsFor(bool cd32)=>cd32 ? Pad : Stick;
    internal bool Supported(bool cd32)=>Kind!="joystick" || DirectionsFor(cd32).Contains(Control);
    internal static bool Valid(GameLongplayAction a) => a.Frames > 0 && (a.Kind switch
    {
        "wait" => a.Control == "" && a.Frames <= 650 && a.X == 0 && a.Y == 0,
        "key" => Keys.Contains(a.Control) && a.Frames <= 120 && a.X == 0 && a.Y == 0,
        "joystick" => Pad.Contains(a.Control) && a.Frames <= 240 && a.X == 0 && a.Y == 0,
        "mouse" => a.Control is "move" or "left" or "right" && a.Frames <= 120 &&
            a.X is >= -100 and <= 100 && a.Y is >= -100 and <= 100,
        _ => false
    });

    internal static void Apply(LightweightA500Machine m, GameLongplayAction a, Action field)
    {
        if(a.Kind=="hold") { ApplyHeld(m,a,field); return; }
        if (!Valid(a)) throw new InvalidDataException("Invalid guest input.");
        byte joystick = 0, mouse = 0;
        AmigaRawKey? key = null;
        switch (a.Kind)
        {
            case "joystick":
                foreach (string part in a.Control.Split('-'))
                    joystick |= (byte)(part switch { "up" => 1, "down" => 2, "left" => 4, "right" => 8,
                        "fire" => 16, _ => 0 });
                if (a.Control == "second-fire") joystick = 32;
                break;
            case "mouse": mouse = (byte)(a.Control == "left" ? 1 : a.Control == "right" ? 2 : 0); break;
            case "key": key = Enum.Parse<AmigaRawKey>(a.Control); break;
        }
        if (m.Cd32Region != null)
        {
            var pad = a.Kind == "joystick" ? a.Control switch
            {
                "green" => LightweightCd32Buttons.Green, "yellow" => LightweightCd32Buttons.Yellow,
                "play" => LightweightCd32Buttons.Play, "reverse" => LightweightCd32Buttons.Reverse,
                "forward" => LightweightCd32Buttons.Forward,
                _ => (joystick & 16) != 0 ? LightweightCd32Buttons.Red :
                    joystick == 32 ? LightweightCd32Buttons.Blue : LightweightCd32Buttons.None
            } : LightweightCd32Buttons.None;
            m.SetCd32PadButtons(1, pad);
        }
        m.SubmitInput(new(0, joystick, mouse, (short)a.X, (short)a.Y, 0));
        if (key is { } down) m.SetKeyState((byte)down, true);
        for (int i = 0; i < a.Frames; i++) field();
        if (key is { } up) m.SetKeyState((byte)up, false);
        if (m.Cd32Region != null) m.SetCd32PadButtons(1, LightweightCd32Buttons.None);
        m.SubmitInput(default);
        field(); // A deterministic release is part of every move.
    }

    internal string Describe() => Kind switch
    {
        "hold" => $"Held [{Control}], mouse delta ({X}, {Y}), {Frames} fields.",
        "key" => $"Hold {Control} for {Frames} fields.",
        "joystick" => $"Hold joystick {Control} for {Frames} fields.",
        "mouse" => $"Move mouse by ({X}, {Y}), {Control}, for {Frames} fields.",
        _ => $"Wait {Frames} fields."
    };
}

internal sealed record GameLongplayStep(GameLongplayAction Action, string Picture, string? Swap = null);
internal sealed record GameLongplayExport(string Replay, string? Guide, string? Video);

// The isolated machine and journal are operated by one caller at a time. No production runtime
// or media paths are exposed here. Every new action is validated and every export is replayed.
internal sealed partial class CopperScreenGameLongplay : IDisposable
{
    internal const int Width = 640, Height = 400, MaxFields = 30_000, MaxSteps = 256;
    internal const int MaxOriginBytes = 96 * 1024 * 1024;
    private LightweightA500Machine _machine;
    private readonly byte[] _origin;
    private readonly string _originPicture;
    private LightweightA500Machine? _replaySeed;
    private readonly Dictionary<string, byte[]> _swapImages = new(StringComparer.Ordinal);
    private readonly List<GameLongplayStep> _steps = [];
    internal IReadOnlyList<GameLongplayStep> Steps => _steps;
    internal bool IsCd32 => _machine.Cd32Region != null;
    internal int Fields { get; private set; }
    internal bool Faulted { get; private set; }
    private LongplayAttempts _videoAttempts = new();
    internal int? VideoStart { get; set; }
    internal int? GuideStart { get; set; }
    internal LongplayBudget Budget { get; }
    internal string? Learning { get; set; }
#if COPPERPLAY_SCOPED_MEMORY
    internal string MemoryScope { get; }
    internal string? ProcedureScope { get; }
#endif
    internal bool Practice { get; set; }
    internal string Goal { get; private set; }
    internal string Note { get; set; } = "";
    internal string VideoCue { get; set; } = "";
    internal string GuideCue { get; set; } = "";

#if COPPERPLAY_SCOPED_MEMORY
    internal CopperScreenGameLongplay(LightweightA500Machine machine, string goal, LongplayLimits limits, string? memoryScope=null,string? procedureScope=null)
#else
    internal CopperScreenGameLongplay(LightweightA500Machine machine, string goal, LongplayLimits limits)
#endif
    {
        _machine = machine;
        Goal = goal;
        Budget = new(limits);
        using var buffer = new MemoryStream();
        machine.SaveLongplayState(buffer);
        if (buffer.Length > MaxOriginBytes) throw new InvalidDataException("The private machine copy exceeds the longplay limit.");
        _origin = buffer.ToArray();
#if COPPERPLAY_SCOPED_MEMORY
        MemoryScope = memoryScope??CopperPlay.GameMemoryScope.Fingerprint("origin-snapshot",_origin);
        ProcedureScope=procedureScope;
        if(!CopperPlay.GameMemoryScope.Valid(MemoryScope) || ProcedureScope!=null && !CopperPlay.GameMemoryScope.Valid(ProcedureScope)) throw new InvalidDataException("Invalid game skill scope.");
#endif
        _originPicture = Digest(machine);
    }

    private CopperScreenGameLongplay(LightweightA500Machine machine, GameLongplayCheckpoint saved)
    {
        _machine = machine;
        _origin = saved.Origin;
        var journal = saved.Journal;
#if COPPERPLAY_SCOPED_MEMORY
        MemoryScope = journal.MemoryScope??CopperPlay.GameMemoryScope.Fingerprint("origin-snapshot",_origin);
        ProcedureScope=journal.ProcedureScope;
        if(!CopperPlay.GameMemoryScope.Valid(MemoryScope) || ProcedureScope!=null && !CopperPlay.GameMemoryScope.Valid(ProcedureScope)) throw new InvalidDataException("Invalid game skill scope.");
#endif
        Goal = journal.Goal;
        Note = journal.Note;
        VideoCue = journal.VideoCue;
        GuideCue = journal.GuideCue;
        Context = journal.Context ?? LongplayContext.Empty;
        _trialMemory.AddRange(journal.TrialMemory ?? []);
        controlMemory.AddRange(journal.Controls ?? []);
        Milestones = journal.Milestones ?? LongplayMilestoneTrack.Empty;
        foreach (var image in saved.Swaps) _swapImages.Add(image.Key, image.Value);
        VideoStart = journal.VideoStart;
        _videoAttempts = journal.VideoAttempts ?? new(Partial: true);
        GuideStart = journal.GuideStart;
        _originPicture = journal.OriginPicture;
        Budget = new(new LongplayLimits(journal.MaxRequests, journal.BudgetUsd), journal.Requests, journal.EstimatedUsd);
        // Some offline Direct openings predate durable experiment IDs. A
        // pristine, unspent one has no ledger to attach until the first opt-in.
        Budget.State = journal.Direct is { Length: 0 } && journal.Requests == 0 &&
            journal.EstimatedUsd == 0 && journal.Usage == null && journal.Feedback == null &&
            journal.Reasoning == new ReasoningState(SpendingUsd: journal.BudgetUsd) ? null : journal.Reasoning;
        Feedback = journal.Feedback;
        Budget.Usage=journal.Requests==0 && journal.Reasoning==null ? null : journal.Usage;
        Direct=journal.Direct;
        Knowledge=journal.Knowledge;
        Learning = journal.Learning;
        Practice = journal.Practice;
        if (Digest(machine) != _originPicture) throw new InvalidDataException("The private starting point does not match.");
    }

    internal static CopperScreenGameLongplay Resume(LightweightA500Machine machine, GameLongplayCheckpoint saved)
        => new(machine, saved);

    internal void RestoreJournal(IReadOnlyList<GameLongplayStep> steps, CancellationToken token,bool trackCourse=false, FeedbackView? feedbackView=null)
    {
        _restoring = true;
        try
        {
            int setupLength = feedbackView == null ? 0 : steps.Sum(step => step.Action.Duration);
            RestoreContextView();
            if(trackCourse) TrackRecording(null);
            for (int i = 0; i < steps.Count; i++)
            {
                var recorded = steps[i];
                token.ThrowIfCancellationRequested();
                bool boundary=Knowledge?.Section?.Boundary==i+1 ||
                    Knowledge?.SetupAttempts!=null && Knowledge.TrajectoryStart==i+1;
                if (i == steps.Count - 1 || boundary) _beforeMove = ContextPreview();
                if (recorded.Swap is { } digest)
                    ApplySwap(_swapImages[digest], digest);
                else ApplyMove(recorded.Action, token, feedbackView, setupLength);
                if (_steps[^1] != recorded) throw new InvalidDataException("The saved gameplay does not match this configuration.");
                if(boundary) CaptureBoundary();
                else if(Knowledge?.TrajectoryStart==i+1) ResetTransitions();
                if(trackCourse) TrackRecording(recorded.Action);
                RestoreContextView();
            }
        }
        finally { _restoring = false; }
        if (Feedback != null) RestoreFeedback(token, feedbackView);
    }

    internal void Save(string path, bool replace)
    {
        if (Faulted) throw new InvalidOperationException("Keep the last valid checkpoint and reopen it.");
        var journal = new GameLongplayJournal(Goal, Note, VideoCue, GuideCue, VideoStart, GuideStart, _originPicture,
            _steps.ToArray(), Budget.Limits.MaxRequests, Budget.Limits.BudgetUsd, Budget.Requests, Budget.EstimatedUsd,
#if COPPERPLAY_SCOPED_MEMORY
            Context, _trialMemory.ToArray(), Milestones, controlMemory.ToArray(), Budget.State, Learning, Practice, Direct, Knowledge, Budget.Usage, MemoryScope, ProcedureScope)
#else
            Context, _trialMemory.ToArray(), Milestones, controlMemory.ToArray(), Budget.State, Learning, Practice, Direct, Knowledge, Budget.Usage)
#endif
        { Feedback = Feedback, VideoAttempts = _videoAttempts };
        GameLongplayCheckpoint.Write(path, _origin, journal, _swapImages, replace);
    }

    internal static bool ValidText(string value, int limit, bool empty = false) =>
        value.Length <= limit && (empty || !string.IsNullOrWhiteSpace(value)) &&
        !value.Any(c => char.IsControl(c) && c is not ('\r' or '\n' or '\t')) &&
        !System.Text.RegularExpressions.Regex.IsMatch(value, @"(?<![A-Za-z0-9])sk-(?:proj-|svcacct-)?[A-Za-z0-9_-]{12,}",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    internal byte[] Preview() => Preview(_machine);

    internal static byte[] Preview(LightweightA500Machine machine)
    {
        using var buffer = new MemoryStream();
        CopperScreenPng.Encode(buffer, Picture(machine, Width, Height), Width, Height);
        if (buffer.Length > 512 * 1024)
        {
            buffer.SetLength(0);
            CopperScreenPng.Encode(buffer, Picture(machine, 440, 275), 440, 275);
        }
        return buffer.ToArray();
    }

    internal void Apply(GameLongplayAction action) => ApplyMove(action, default, null, 0);

    private void ApplyMove(GameLongplayAction action, CancellationToken token, FeedbackView? view, int setupLength)
    {
        if (!_restoring && Feedback != null) throw new InvalidOperationException("Autonomous recording is locked.");
        if (!_restoring && Budget.Paused) throw new InvalidOperationException("Reasoning budget paused.");
        if(action.Kind=="hold" && _restoring && Direct!=null)
        {
            AdvanceHeld(action, token);
            token.ThrowIfCancellationRequested();
            view?.OpeningFrame(_machine, Fields, setupLength);
            return;
        }
        if (Faulted || (!_restoring && (Direct!=null || !action.Supported(IsCd32))) || !GameLongplayAction.Valid(action) || _steps.Count >= MaxSteps || Fields + action.Frames + 1 > MaxFields)
            throw new InvalidDataException("This input would exceed the move or run limit.");
        if (!_restoring) _beforeMove = ContextPreview();
        GameLongplayAction.Apply(_machine, action, () =>
        {
            token.ThrowIfCancellationRequested();
            Step(_machine);
            Fields++;
            view?.OpeningFrame(_machine, Fields, setupLength);
        });
        _steps.Add(new(action, Digest(_machine)));
    }

    internal void SwapFloppy(CopperScreenAdfImage disk)
    {
        if (Feedback != null) throw new InvalidOperationException("Autonomous recording is locked.");
        if (IsCd32) throw new NotSupportedException("A CD32 session has no floppy drive.");
        if (disk.Format != LightweightFloppyFormat.Adf ||
            disk.Data.Length is not (CopperScreenAdfImage.StandardAdfSize or CopperScreenAdfImage.StandardAdfSize * 2))
            throw new NotSupportedException("For an in-run swap, select a complete .adf image.");
        string digest = Convert.ToHexString(SHA256.HashData(disk.Data));
        if (!_swapImages.ContainsKey(digest) && _swapImages.Count >= GameLongplayCheckpoint.MaxSwaps)
            throw new InvalidOperationException("This session has reached the distinct disk limit.");
        _beforeMove = ContextPreview();
        ApplySwap(disk.Data, digest);
        _swapImages.TryAdd(digest, disk.Data);
    }

    private static readonly GameLongplayAction SwapWait = new("wait", "", 25);

    private void ApplySwap(byte[] data, string digest)
    {
        if (Faulted || IsCd32 || _machine.FloppyDriveCount == 0 || _steps.Count >= MaxSteps || Fields + 26 > MaxFields)
            throw new InvalidOperationException("No DF0 drive is available or the run reached its limit.");
        // Preserve the exact initial mounted media for deterministic replay, even after DF0 changes.
        if (_replaySeed == null)
        {
            using var source = new MemoryStream(_origin, writable: false);
            _replaySeed = _machine.CreateStateCandidate(source);
        }
        try
        {
            Swap(_machine, data, () => { Step(_machine); Fields++; });
            _steps.Add(new(SwapWait, Digest(_machine), digest));
        }
        catch { Faulted = true; throw; }
    }

    private static void Swap(LightweightA500Machine machine, byte[] data, Action field)
    {
        var image = CopperScreenAdfImage.FromAdfBytes(data, "disk.adf");
        machine.EjectAdf(0);
        for (int i = 0; i < SwapWait.Frames; i++) field();
        image.Mount(machine, 0);
        machine.SetDriveWriteProtected(0, true);
        field();
    }

    private static void Step(LightweightA500Machine machine)
    {
        machine.ExecuteFrame();
        if (machine.UnsupportedActiveFeature is not null)
            throw new InvalidOperationException("The isolated guest reached an unsupported emulation mode.");
    }

    private static int[] Picture(LightweightA500Machine m, int width, int height)
    {
        int[] pixels = new int[width * height];
        CopyPicture(m, pixels, width, height);
        return pixels;
    }

    private static void CopyPicture(LightweightA500Machine m, Span<int> pixels, int width = Width, int height = Height)
    {
        var raster = m.Framebuffer.Span;
        int w = m.FramebufferWidth, h = m.FramebufferHeight;
        for (int y = 0; y < height; y++)
        {
            int row = y * h / height * w;
            for (int x = 0; x < width; x++) pixels[y * width + x] = raster[row + x * w / width];
        }
    }

    private static string Digest(LightweightA500Machine m)
    {
        // Check the full native raster, not just the downsampled AI view.
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        Span<int> size = stackalloc int[] { m.FramebufferWidth, m.FramebufferHeight };
        hash.AppendData(MemoryMarshal.AsBytes(size));
        hash.AppendData(MemoryMarshal.AsBytes(m.Framebuffer.Span));
        return Convert.ToHexString(hash.GetHashAndReset());
    }

    internal bool CanExport => !Faulted &&
        (Feedback == null
            ? _steps.Count != 0 && (VideoStart != null || GuideStart != null) &&
                !(VideoStart >= _steps.Count || GuideStart >= _steps.Count)
            : HasFeedbackInputs && !(VideoStart > _steps.Count || GuideStart > _steps.Count)) &&
        !(VideoStart < 0 || GuideStart < 0);

    internal GameLongplayExport Export(string directory, CancellationToken token, LongplayVideoExport? video = null,
        FeedbackView? feedbackView = null)
    {
        if (!CanExport)
            throw new InvalidOperationException(Feedback == null ? "Mark at least one output start before the last move." :
                "Complete a round or course before exporting.");
        string name = Path.Combine(directory, "Longplay-" + Guid.NewGuid().ToString("N"));
        string replayPath = name + ".input.json", guidePath = name + "-guide.md", videoPath = name + ".mkv";
        string pendingVideo = videoPath + ".partial";
        CopperScreenAtomicFile.ValidateDestination(pendingVideo);
        var published = new List<string>();
        try
        {
            var checkpoints = new List<(int Stage, int Field)>();
            var info = VideoInfo();
            bool native = Feedback != null && video?.Options.Applies(info.Requests) != true;
            using (var stream = VideoStart is null ? null : new FileStream(pendingVideo, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                LongplayVideo.Export(stream, native ? FeedbackView.Width : Width, native ? FeedbackView.VideoHeight : Height,
                    video, info, token, Fields + (Feedback?.Inputs.Length ?? 0), Origin, Verify,
                    native ? FeedbackView.VideoDisplayWidth : null);

            LightweightA500Machine Origin()
            {
                using var source = new MemoryStream(_origin, writable: false);
                return (_replaySeed ?? _machine).CreateStateCandidate(source);
            }

            int Verify(LightweightA500Machine replay, ILongplayFrames? movie)
            {
                if (Digest(replay) != _originPicture) throw new InvalidDataException("Replay origin did not match.");
                checkpoints.Clear();
                int setupField = 0;
                void WriteVideo(int step)
                {
                    if (movie is null || step < VideoStart) return;
                    if (native) FeedbackView.CopyScreen(replay, movie.Pixels, doubleLines: true);
                    else CopyPicture(replay, movie.Pixels);
                    movie.Write(MemoryMarshal.AsBytes(replay.AudioSamples.Span));
                }
                for (int i = 0; i < _steps.Count; i++)
                {
                    var recorded = _steps[i];
                    void CaptureField()
                    {
                        token.ThrowIfCancellationRequested();
                        Step(replay);
                        feedbackView?.OpeningFrame(replay, ++setupField, Fields);
                        WriteVideo(i);
                    }
                    if (recorded.Swap is { } digest) Swap(replay, _swapImages[digest], CaptureField);
                    else GameLongplayAction.Apply(replay, recorded.Action, CaptureField);
                    if (Digest(replay) != recorded.Picture)
                        throw new InvalidDataException($"Replay differed after move {i + 1}. Nothing was exported.");
                }
                if (Feedback is not { } recording) return _steps.Count;
                (movie as LongplayFraming)?.BeginGameplay();
                if (ReplayStages(replay, recording, 0, feedbackView, token, (_, _) => WriteVideo(_steps.Count),
                    (stage, at) =>
                    {
                        checkpoints.Add((stage, at));
                        if (stage == FeedbackDriver.Stages(recording.Edition))
                            (movie as LongplayFraming)?.EndGameplay();
                    }) != CompletedStages)
                    throw new InvalidDataException("Replay did not reach all the saved stages. Nothing was exported.");
                return CompletedStages;
            }
            token.ThrowIfCancellationRequested();
            Publish(name + ".origin", _origin);
            string origin = Path.GetFileName(name + ".origin");
            object input = Feedback == null
                ? new { version = 1, origin, originPicture = _originPicture, steps = _steps }
                : new { version = 2, origin, originPicture = _originPicture, steps = _steps, feedback = Feedback };
            Publish(replayPath, JsonSerializer.SerializeToUtf8Bytes(input, new JsonSerializerOptions { WriteIndented = true }));
            if (GuideStart is int first)
            {
                var guide = new StringBuilder("# Replay-verified gameplay guide\n\n");
                for (int i = first; i < _steps.Count; i++)
                    guide.AppendLine($"{i - first + 1}. " + (_steps[i].Swap == null
                        ? _steps[i].Action.Describe() : $"Swap DF0 (image SHA-256: {_steps[i].Swap})."));
                if (Feedback is { } tape) AppendFeedbackGuide(guide, tape, checkpoints);
                Publish(guidePath, Encoding.UTF8.GetBytes(guide.ToString()));
            }
            if (VideoStart is not null)
            {
                CopperScreenAtomicFile.ValidateDestination(videoPath);
                File.Move(pendingVideo, videoPath);
                published.Add(videoPath);
            }
            return new(replayPath, GuideStart is null ? null : guidePath, VideoStart is null ? null : videoPath);
        }
        catch
        {
            foreach (string path in published) File.Delete(path);
            throw;
        }
        finally { if (File.Exists(pendingVideo)) File.Delete(pendingVideo); }

        void Publish(string path, byte[] contents)
        {
            CopperScreenAtomicFile.Write(path, contents, overwrite: false);
            published.Add(path);
        }
    }

    public void Dispose()
    {
        _replaySeed?.Dispose();
        _machine.Dispose();
    }
}
