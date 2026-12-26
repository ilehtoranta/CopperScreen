using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using CopperMod.Amiga.Lightweight;

namespace CopperScreen;

internal sealed record LongplayMedia(byte[] Rom, byte[] First, byte[] Second)
{
    // Checkpoints written before firmware tracking could only use this Full build.
    internal const string LegacyRomDigest = "87CD41D99D40EAC2D16A093CA746CD39938873D44B1059E404E52FFB38D933F5";
    internal static string CurrentRomDigest => CopperScreenCopperStartRom.Sha256For(true).ToUpperInvariant();
    internal string RomDigest { get; } = Digest(Rom);
    internal const string FirstDigest = "A4FDBA69017F1A760BBA3BB06C55F7E434226C498C9D22C1F627212B08D24F91";
    internal const string SecondDigest = "1526000B96D196EFECAB9C63AA72C0CE6257649A4993141B00EAD8738FD97A65";
    internal const string RomResource = "CopperScreen.Bundled.CopperStart-A1200.rom";

    internal static LongplayMedia Load(string first, string second, string? externalRom)
    {
        if (externalRom != null)
            return ReadDisks(Read(externalRom, null, 1048576, "CopperStart Full ROM"), first, second);
        using var bundled = typeof(LongplayMedia).Assembly.GetManifestResourceStream(RomResource)
            ?? throw new InvalidDataException("This experiment requires the CopperScreen edition with the qualified CopperStart ROM.");
        using var rom = new MemoryStream(1048576);
        bundled.CopyTo(rom);
        return ReadDisks(rom.ToArray(), first, second);
    }

    internal static LongplayMedia ReadDisks(byte[] rom, string first, string second)
    {
        if (rom.Length != 1048576 || !SupportsFirmware(Digest(rom)))
            throw new InvalidDataException("This experiment requires the qualified CopperStart ROM.");
        return new(rom, Read(first, FirstDigest, 901120, "Lemmings disk 1"), Read(second, SecondDigest, 901120, "Lemmings disk 2"));
    }

    internal static bool SupportsFirmware(string digest) => digest == LegacyRomDigest || digest == CurrentRomDigest;

    private static byte[] Read(string path, string? checksum, int size, string name)
    {
        using var file = File.OpenRead(path);
        if (file.Length != size)
            throw new InvalidDataException($"{name} has an unexpected file size. Select the supported, uncompressed revision.");
        var bytes = new byte[size];
        file.ReadExactly(bytes);
        if (checksum != null && Digest(bytes) != checksum)
            throw new InvalidDataException($"{name} is not the supported revision. No data was sent.");
        return bytes;
    }

    private static string Digest(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));
}

internal sealed record LongplayInput(int Frame, int MouseDeltaX = 0, int MouseDeltaY = 0, int MouseButtons = 0,
    bool EjectAdf = false, string? AdfPath = null);
internal sealed record LongplayAction(string Kind, string Skill, int X, int Y, int Delay, int Fields);
internal sealed record LongplayObservation(int Level, int Field, int Attempts, int CursorX, int CursorY,
    string Prior, byte[] Png, string LevelNote = "");
internal sealed record LongplayProgress(int Level, int Calls, string Message, byte[]? Png = null, bool Exporting = false);
internal sealed record LongplayResult(string Video, string Replay, int Fields, int Checks, int Calls, string? Guide = null);

internal sealed class CopperScreenLemmingsLongplay(LongplayMedia media)
{
    private const int BootField = 13850, VideoStart = 13200;
    private const int MaxFieldsPerAttempt = 9000;
    private const int Width = 640, Height = 200, FullWidth = 908;
    private const int StartX = 258, StartY = 44;
    private const int MouseY = 188;
    private static readonly string[] Skills = ["climber", "floater", "bomber", "blocker", "builder", "basher", "miner", "digger"];
    private static readonly string[] ResultDigits =
    [
        "F12C7BA0624612AB21B19EAF03F231286301F3047B1DB3D3386746A001E9071B",
        "7426BA52545B010197CCB1D03696AB6E50F6860201EF5E2955751DFD2286CCAD",
        "43CBADE8A9830EFF1C97901D3B9A77759C3807DF6FC6D0EC6C21A42EE242A5A3"
    ];
    private readonly List<LongplayInput> _events = [];
    private readonly List<LongplayMark> _checks = [];
    private readonly List<LongplayGuideStep> _guide = [];
    private int _originField;
    private LongplayOrigin? _origin;
    private LongplayPlan _plan = LongplayPlan.Default;
    private int _x = 160, _y = 100;
    private string? _selectedSkill;
    private LightweightA500Machine _machine = null!;
    private CancellationToken _token;

    internal static bool Valid(LongplayAction a) =>
        a.Delay is >= 0 and <= 2400 && a.Fields is >= 0 and <= 4800 &&
        (a.Kind switch
        {
            "skill" => Skills.Contains(a.Skill, StringComparer.Ordinal) && a.X is >= 0 and < 320 && a.Y is >= 0 and < 160,
            "click" => a.Skill == "" && a.X is >= 0 and < 320 && a.Y is >= 0 and < 200,
            "wait" => a.Skill == "" && a.Fields > 0,
            "finish" or "restart" => a.Skill == "",
            _ => false
        });

    internal LongplayResult Run(string output, string checkpointPath, LongplaySave? resume, LongplayBudget budget,
        Func<LongplayObservation, CancellationToken, Task<LongplayAction[]>>? decide,
        Action<LongplayProgress> progress, Func<bool> manualRequested,
        Func<LongplayIntervention, CancellationToken, Task<LongplayChoice>> intervene, CancellationToken token,
        LongplayGuidance? levelNotes = null, LongplayPlan? requested = null, LongplayOrigin? liveOrigin = null,
        LongplayVideoExport? video = null)
    {
        resume?.CheckFirmware(media.RomDigest);
        var videoAttempts = resume?.VideoAttempts ?? new LongplayAttempts(Partial: resume != null);
        _plan = resume?.Plan ?? requested ?? LongplayPlan.Default;
        if (!_plan.Valid) throw new InvalidDataException("This play plan is not supported.");
        var notes = levelNotes ?? resume?.Guidance ?? new LongplayGuidance();
        if (!notes.Valid) throw new InvalidDataException("A level note is too long or contains unsupported control characters.");
        _token = token;
        _origin = _plan.Current ? (resume == null ? liveOrigin :
            LongplayOrigin.Read(checkpointPath, resume.OriginDigest!, resume.OriginX, resume.OriginY)) : null;
        if (_plan.Current && _origin is not { Valid: true })
            throw new InvalidDataException("Capture the active Lemmings game before starting this plan.");
        _machine = NewOriginMachine();
        _originField = checked((int)_machine.CompletedFrames);
        bool automatic = decide != null && resume == null;
        string? guidance = resume == null ? null : "Checkpoint restored.";
        try
        {
            if (resume == null && _origin != null)
            {
                if (!Gameplay(_machine)) throw new InvalidDataException("Pause inside a playable Lemmings Fun level before taking a copy.");
                _origin.Write(checkpointPath);
                (_x, _y) = (_origin.X, _origin.Y);
            }
            if (resume == null && !_plan.Current)
            {
                progress(new(1, budget.Requests, "Booting a separate read-only PAL Amiga and loading Fun 1."));
                var boot = BootInputs();
                ReplayInputs(_machine, boot, BootField, (_, _) => { });
                _events.AddRange(boot);
                if (!Gameplay(_machine)) throw new InvalidDataException("The qualified Lemmings starting screen was not found.");
            }

            for (int level = resume?.Level ?? _plan.FirstLevel; level <= _plan.LastLevel; level++)
            {
                int mark = 2 * (level - _plan.FirstLevel);
                using var start = new MemoryStream();
                int startField, startInputs, attempts;
                (int X, int Y, string? Skill) origin;
                int[] used;
                string prior;
                if (resume is { } saved)
                {
                    var boot = _plan.Current ? [] : BootInputs();
                    if (!saved.Inputs.Take(boot.Length).SequenceEqual(boot) ||
                        saved.Inputs.Skip(boot.Length).Any(e => e.EjectAdf || e.AdfPath != null))
                        throw new InvalidDataException("The checkpoint does not contain the supported disk boot sequence.");
                    progress(new(level, budget.Requests, "Restoring from the recording origin and checking the saved frames."));
                    startField = saved.Marks[mark].Field;
                    startInputs = saved.Inputs.Count(e => e.Frame < startField);
                    int matched = 0;
                    void VerifyField(LightweightA500Machine m, int n)
                    {
                        if (matched < saved.Marks.Length && n == saved.Marks[matched].Field)
                        {
                            if (FrameDigest(m) != saved.Marks[matched++].Digest)
                                throw new InvalidDataException("The checkpoint did not replay on this build. No data was sent.");
                        }
                        if (n == startField) m.SaveState(start);
                    }
                    if (_plan.Current) VerifyField(_machine, 0);
                    ReplayInputs(_machine, saved.Inputs, saved.Field, VerifyField);
                    if (matched != saved.Marks.Length || FrameDigest(_machine) != saved.Digest ||
                        (saved.Marks.Length == mark + 2 && !Passed(_machine, level)))
                        throw new InvalidDataException("The checkpoint did not replay on this build. No data was sent.");
                    _events.AddRange(saved.Inputs);
                    _checks.AddRange(saved.Marks);
                    if (saved.GuideSteps != null) _guide.AddRange(saved.GuideSteps);
                    (_x, _y, _selectedSkill) = (saved.X, saved.Y, saved.SelectedSkill);
                    origin = (saved.StartX, saved.StartY, saved.StartSkill);
                    (attempts, used, prior) = (saved.Attempts, saved.Used.ToArray(), saved.Prior);
                    resume = null;
                }
                else
                {
                    if (level != _plan.FirstLevel) NextLevel(level - 1);
                    Checkpoint();
                    _machine.SaveState(start);
                    (startField, startInputs, attempts) = (Field, _events.Count, 0);
                    origin = (_x, _y, _selectedSkill);
                    used = new int[Skills.Length];
                    prior = _plan.Current && level == _plan.FirstLevel
                        ? "Continuing from the player's current game. Earlier moves are not recorded."
                        : "New level. No skills assigned yet.";
                }

                Save();
                while (!Passed(_machine, level))
                {
                    token.ThrowIfCancellationRequested();
                    bool lost = Field - startField > MaxFieldsPerAttempt || !Gameplay(_machine);
                    if (manualRequested()) automatic = false;
                    if (lost && automatic && attempts < 2)
                    {
                        Retry();
                        Save();
                        continue;
                    }
                    if (lost || decide == null || !budget.CanRequest) automatic = false;
                    byte[] picture = Preview(_machine);
                    var observation = new LongplayObservation(level, Field, attempts, _x, _y, prior, picture, notes.ForLevel(level));
                    LongplayAction[] actions;
                    bool local;
                    if (!automatic)
                    {
                        string reason = guidance ?? (lost ? "This attempt ended. Restart the level to take another route." :
                            decide == null ? "Manual mode." :
                            !budget.CanRequest ? "The AI limit is reached. You can finish the level by hand." :
                            "The game is paused. Choose a move or hand control back to AI.");
                        var choice = intervene(new(observation, reason, !lost && decide != null && budget.CanRequest, lost,
                            _plan.Current && level == _plan.FirstLevel), token)
                            .GetAwaiter().GetResult();
                        token.ThrowIfCancellationRequested();
                        guidance = null;
                        if (choice.LevelNote is { } updated)
                        {
                            if (!LongplayGuidance.ValidNote(updated))
                                throw new InvalidDataException("The level note is too long or contains unsupported control characters.");
                            notes = notes.WithLevel(level, updated.Trim());
                            Save();
                            if (!choice.UseAi && choice.Action == null)
                            {
                                guidance = "Level note saved.";
                                continue;
                            }
                        }
                        if (choice.UseAi && !lost && decide != null && budget.CanRequest)
                        {
                            automatic = true;
                            continue;
                        }
                        if (choice.Action is not { } action || !Valid(action) || (lost && action.Kind != "restart"))
                            throw new InvalidDataException("Choose a supported manual move.");
                        actions = [action];
                        local = true;
                    }
                    else
                    {
                        progress(new(level, budget.Requests + 1,
                            $"Planning Fun {level} (request {budget.Requests + 1}/{budget.Limits.MaxRequests}). The guest is paused.", picture));
                        var position = Capture();
                        budget.Changed = () => (position with { Requests = budget.Requests, EstimatedUsd = budget.EstimatedUsd, Usage=budget.Usage }).Write(checkpointPath);
                        try
                        {
                            actions = decide!(observation, token).GetAwaiter().GetResult();
                            token.ThrowIfCancellationRequested();
                            if (actions.Length is < 1 or > 3 || actions.Any(a => !Valid(a)))
                                throw new InvalidDataException("The model returned an invalid game action.");
                        }
                        catch (Exception ex) when (ex is HttpRequestException or CopperScreenAiException or InvalidDataException ||
                            ex is OperationCanceledException && !token.IsCancellationRequested)
                        {
                            automatic = false;
                            guidance = "AI could not provide a usable move. No move was applied. You can continue by hand.";
                            continue;
                        }
                        finally { budget.Changed = null; }
                        local = false;
                        if (manualRequested()) { automatic = false; continue; }
                    }

                    foreach (var action in actions)
                    {
                        if (action.Kind == "restart")
                        {
                            if (local && attempts == 2) attempts = 0;
                            if (attempts == 2)
                            {
                                automatic = false;
                                guidance = "AI ran out of retries. Try your own move or restart the level.";
                            }
                            else Retry();
                            break;
                        }
                        int skillIndex = action.Kind == "skill" ? Array.IndexOf(Skills, action.Skill) : -1;
                        int moveField = Field;
                        bool applied = Perform(action, local);
                        if (skillIndex >= 0 && applied) used[skillIndex]++;
                        if (_plan.GuideFrom is int guideFrom && level >= guideFrom && (skillIndex < 0 || applied))
                            _guide.Add(new(level, moveField, action.Kind, action.Skill, _x, _y, action.Delay,
                                skillIndex < 0 ? action.Fields : Math.Min(action.Fields, 360)));
                        // Allow the result screen to finish drawing before deciding the attempt ended.
                        for (int settling = 0; settling < 650 && !Passed(_machine, level) && !Gameplay(_machine); settling += 10)
                            Advance(10);
                        string counts = string.Join(", ", Skills.Select((name, i) => (name, count: used[i]))
                            .Where(skill => skill.count != 0).Select(skill => $"{skill.name} {skill.count}"));
                        string note = skillIndex < 0 ? "" : applied ? " Stock decreased." : " No stock decrease.";
                        prior = $"{(local ? "Manual: " : "")}{action.Kind} {action.Skill} ({action.X},{action.Y}), field {Field}.{note} Confirmed skill uses: {(counts.Length == 0 ? "none" : counts)}.";
                        if (Passed(_machine, level) || !Gameplay(_machine) ||
                            Field - startField > MaxFieldsPerAttempt || manualRequested()) break;
                    }
                    if (!Passed(_machine, level)) Save();
                }
                if (_checks.Count < mark + 2) Checkpoint();
                Save();
                progress(new(level, budget.Requests, $"The game confirmed Fun {level} passed.", Preview(_machine)));

                LongplaySave Capture() => new(LongplaySave.CurrentVersion, level, Field, FrameDigest(_machine),
                    _events.ToArray(), _checks.ToArray(), attempts, origin.X, origin.Y, origin.Skill,
                    _x, _y, _selectedSkill, used.ToArray(), prior, budget.Limits, budget.Requests, budget.EstimatedUsd, notes,
                    _plan, _origin?.Digest, _origin?.X ?? 0, _origin?.Y ?? 0, _guide.ToArray(),budget.Usage, media.RomDigest)
                    { VideoAttempts = videoAttempts };

                void Save() => Capture().Write(checkpointPath);

                void Retry()
                {
                    attempts++;
                    start.Position = 0;
                    var restored = _machine.CreateStateCandidate(start);
                    videoAttempts = videoAttempts.Restart(Field - startField);
                    _machine.Dispose();
                    _machine = restored;
                    _events.RemoveRange(startInputs, _events.Count - startInputs);
                    _guide.RemoveAll(step => step.Level == level);
                    (_x, _y, _selectedSkill) = origin;
                    Array.Clear(used);
                    prior = _plan.Current && level == _plan.FirstLevel
                        ? "Starting game copy restored. Try a different timing or route."
                        : "Original level state restored. Try a different timing or route.";
                }
            }

            Advance(65); // Keep the final score on screen.
            progress(new(_plan.LastLevel, budget.Requests,
                _plan.Current ? "Replaying the local copy." : "Replaying from power-on.",
                Exporting: true));
            return Export(output, budget, videoAttempts, video);
        }
        finally { _machine.Dispose(); }
    }

    private int Field => checked((int)_machine.CompletedFrames) - _originField;
    private void Checkpoint() => _checks.Add(new(Field, FrameDigest(_machine)));

    private void NextLevel(int previous)
    {
        // The score glyphs are sometimes visible before the game accepts a
        // continue click. Retry ONLY while the prior success picture remains.
        // Never send a speculative click to the next briefing or playfield.
        Move(12, 12);
        int deadline = Field + 2800;
        int nextPress = Field + 120;
        while (!BriefingReady() && Field < deadline)
        {
            if (Field >= nextPress && Passed(_machine, previous))
            {
                Press();
                nextPress = Field + 160;
            }
            else Advance(5);
        }
        if (!BriefingReady())
            throw new InvalidOperationException("The next level briefing did not become ready.");
        Press();
        Advance(240);
        Until(() => Gameplay(_machine), 850, "The next Fun level did not start.");
        (_x, _y) = (160, 100); // This version centers the guest cursor when a new level opens.
        _selectedSkill = null;
    }

    private bool BriefingReady() =>
        Area(_machine, 100, 129, 120, 14) == "FADE1C7F905F51A02F2B56BC833A4F084E2E2CFCD53EA2397198C6BB5AC589B3" &&
        Area(_machine, 77, 194, 138, 5) == "55D9EC385737B1F440B4A89388AB12DB195D4364327AE304303AD052553D5586";

    private void Until(Func<bool> done, int limit, string failure)
    {
        int deadline = Field + limit;
        while (!done() && Field < deadline) Advance(5);
        if (!done()) throw new InvalidOperationException(failure);
    }

    private bool Perform(LongplayAction a, bool local)
    {
        if (a.Kind == "wait")
        {
            // Keep the pointer clear of the result/HUD glyphs during long waits.
            if (a.Fields >= 120 && _y >= 118) Move(12, 12);
            Advance(a.Fields);
            return false;
        }
        if (a.Kind == "skill" && a.Skill != _selectedSkill)
        {
            Move(40 + 16 * Array.IndexOf(Skills, a.Skill), MouseY);
            Press();
            _selectedSkill = a.Skill;
        }
        if (a.Kind == "finish")
        {
            Move(184, MouseY);
            Press(); Advance(3); Press();
            Advance(Math.Max(700, a.Fields));
            return false;
        }
        Move(a.X, a.Y);
        Advance(a.Delay);
        if (a.Kind == "skill")
        {
            // Resolve small observation-to-click motion on the qualified title.
            // Sample only the rendered silhouette, not guest objects or RAM.
            // If the target left the neighborhood, ask again instead of
            // clicking the terrain and blindly running a long wait.
            if (!local)
            {
                if (NearestBody(_machine, a.X, a.Y) is not { } target) return false;
                Move(target.X, target.Y);
            }
            int digitX = 35 + 16 * Array.IndexOf(Skills, a.Skill);
            string before = Area(_machine, digitX, 176, 10, 10);
            Press();
            // The HUD may redraw on the following simulation tick.
            Advance(12);
            bool applied = Gameplay(_machine) && before != Area(_machine, digitX, 176, 10, 10);
            Advance(Math.Max(0, Math.Min(a.Fields, 360) - 12));
            return applied;
        }
        else
        {
            if (a.Y >= 176) _selectedSkill = null;
            Press();
            Advance(a.Fields);
            return false;
        }
    }

    private static (int X, int Y)? NearestBody(LightweightA500Machine m, int x, int y)
    {
        var raster = m.Framebuffer.Span;
        (int X, int Y)? best = null;
        int distance = int.MaxValue;
        for (int row = Math.Max(0, y - 6); row < Math.Min(160, y + 7); row++)
        for (int col = Math.Max(1, x - 7); col < Math.Min(319, x + 8); col++)
        {
            int idx = (StartY + row) * FullWidth + StartX + 2 * col;
            if ((raster[idx] & 0xFFFFFF) != 0x4444EE) continue;
            bool face = false;
            for (int off = -2; off <= 2; off += 2)
                face |= (raster[idx + off] & 0xFFFFFF) == 0xFFDDDD;
            if (!face && row > 0) face = (raster[idx - FullWidth] & 0xFFFFFF) == 0xFFDDDD;
            if (!face) continue;
            int d = 2 * Math.Abs(col - x) + Math.Abs(row - y);
            if (d >= distance) continue;
            distance = d;
            best = (col, row);
        }
        return best;
    }

    private void Move(int x, int y)
    {
        while ((_x, _y) != (x, y))
        {
            int dx = Math.Clamp(x - _x, -100, 100), dy = Math.Clamp(y - _y, -100, 100);
            Apply(new(Field, dx, dy));
            Advance(3);
            _x += dx; _y += dy;
        }
    }

    private void Press()
    {
        Apply(new(Field, MouseButtons: 1));
        Advance(5);
        Apply(new(Field));
        Advance(3);
    }

    private void Apply(LongplayInput e)
    {
        _events.Add(e);
        Apply(_machine, e);
    }

    private void Advance(int count)
    {
        for (int i = 0; i < count; i++) Step(_machine);
    }

    private void Step(LightweightA500Machine m)
    {
        _token.ThrowIfCancellationRequested();
        m.ExecuteFrame();
        if (m.UnsupportedActiveFeature is not null || m.FramebufferWidth != FullWidth || m.FramebufferHeight < StartY + Height)
            throw new InvalidOperationException("The isolated guest left the supported video or emulation mode.");
    }

    internal static (byte[] State, byte[] Preview) CaptureOrigin(LightweightA500Machine machine)
    {
        if (machine.FramebufferWidth != FullWidth || machine.FramebufferHeight < StartY + Height ||
            machine.FloppyDriveCount != 1 || !Gameplay(machine) || machine.IsDriveDirty(0))
            throw new InvalidDataException("The current game is not a supported clean PAL A500 Lemmings playfield with one drive.");
        using var buffer = new MemoryStream();
        machine.SaveState(buffer);
        if (buffer.Length > LongplayOrigin.MaxBytes) throw new InvalidDataException("The current machine copy is too large.");
        return (buffer.ToArray(), Preview(machine));
    }

    private LightweightA500Machine NewOriginMachine()
    {
        if (_origin == null) return NewMachine();
        foreach (bool clear in new[] { false, true })
        {
            using var seed = NewMachine(clear);
            seed.MountDisk(0, media.Second, "lemmings2.adf");
            seed.SetDriveWriteProtected(0, true);
            using var source = new MemoryStream(_origin.State, writable: false);
            try
            {
                var copy = seed.CreateStateCandidate(source);
                copy.SetDriveWriteProtected(0, true);
                return copy;
            }
            catch (InvalidDataException) when (!clear) { }
        }
        throw new InvalidDataException("Current game requires the supported PAL A500 configuration, CopperStart Full and Lemmings disk 2.");
    }

    private LightweightA500Machine NewMachine(bool clear = false)
    {
        var m = new LightweightA500Machine(new()
        {
            FramebufferWidth = FullWidth, AgnusModel = LightweightAgnusModel.Mos8371,
            DeniseModel = LightweightDeniseModel.Mos8362, ChipRamBytes = 524288, SlowRamBytes = 524288,
            FloppyDriveCount = 1, RtcEnabled = false, ClearChipRamOnPowerUp = clear
        });
        try
        {
            m.LoadKickstart(media.Rom.AsSpan(524288));
            m.LoadExtensionRom(media.Rom.AsSpan(0, 524288));
            m.Reset();
            m.MountDisk(0, media.First, "lemmings1.adf");
            m.SetDriveWriteProtected(0, true);
            return m;
        }
        catch { m.Dispose(); throw; }
    }

    private void Apply(LightweightA500Machine m, LongplayInput e)
    {
        if (e.EjectAdf) m.EjectAdf(0);
        if (e.AdfPath is not null)
        {
            if (e.AdfPath != "lemmings2.adf") throw new InvalidDataException("Unexpected replay media.");
            m.MountDisk(0, media.Second, "lemmings2.adf");
            m.SetDriveWriteProtected(0, true);
        }
        m.SubmitInput(new(0, 0, (byte)e.MouseButtons, (short)e.MouseDeltaX, (short)e.MouseDeltaY, 0));
    }

    private void ReplayInputs(LightweightA500Machine m, IReadOnlyList<LongplayInput> events, int last,
        Action<LightweightA500Machine, int> onField)
    {
        int next = 0;
        for (int field = 0; field < last; field++)
        {
            while (next < events.Count && events[next].Frame == field) Apply(m, events[next++]);
            Step(m);
            onField(m, field + 1);
        }
        if (next != events.Count || m.IsDriveDirty(0))
            throw new InvalidDataException("The replay contained out-of-order input or modified the isolated disk.");
    }

    private static LongplayInput[] BootInputs() =>
    [
        new(600, MouseButtons: 1), new(606), new(7200, MouseButtons: 1), new(7206),
        new(8400, EjectAdf: true), new(8460, AdfPath: "lemmings2.adf"), new(8520, MouseButtons: 1), new(8526),
        new(11600,-100,-100), new(11604,-100,-100), new(11608,-100,-100), new(11612,-100,-100), new(11616,-100,-100),
        new(11620,35,75), new(11624,0,75), new(11630, MouseButtons: 1), new(11636), new(13600, MouseButtons: 1), new(13606)
    ];

    private LongplayResult Export(string output, LongplayBudget budget, LongplayAttempts attempts, LongplayVideoExport? options)
    {
        _token.ThrowIfCancellationRequested();
        string tag = "Lemmings-Fun-" + _plan.FirstLevel + "-" + _plan.LastLevel + "-" + Guid.NewGuid().ToString("N")[..8];
        string video = _plan.VideoFrom != null ? Path.Combine(output, tag + ".mkv") : "";
        string script = Path.Combine(output, tag + (_plan.Current ? ".relative-input.json" : ".input.json"));
        string? guide = _plan.GuideFrom != null ? Path.Combine(output, tag + "-guide.md") : null;
        string? stagedVideo = video.Length != 0 ? video + ".partial" : null;
        string? stagedGuide = guide == null ? null : guide + ".partial";
        string stagedScript = script + ".partial";
        var published = new List<string>();
        try
        {
            int matched;
            using (var stream = stagedVideo == null ? null : new FileStream(stagedVideo, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                matched = LongplayVideo.Export(stream, Width, Height, options,
                    LongplayVideoInfo.Create("Lemmings", "Amiga 500", budget, attempts), _token, Field, NewOriginMachine, Verify);

            int Verify(LightweightA500Machine replay, ILongplayFrames? writer)
            {
                int matched = 0;
                int videoStart = _plan.VideoFrom switch
                {
                    null => int.MaxValue,
                    1 when !_plan.Current => VideoStart,
                    int level => _checks[2 * (level - _plan.FirstLevel)].Field
                };
                void VerifyAndWrite(LightweightA500Machine m, int n)
                {
                    if (matched < _checks.Count && n == _checks[matched].Field)
                    {
                        if (FrameDigest(m) != _checks[matched].Digest)
                            throw new InvalidDataException("Replay did not match the successful play. Nothing was exported.");
                        matched++;
                    }
                    if (writer == null || n < videoStart) return;
                    CopyPicture(m, writer.Pixels);
                    writer.Write(MemoryMarshal.AsBytes(m.AudioSamples.Span));
                }
                if (_plan.Current)
                {
                    if (_checks[0] != new LongplayMark(0, FrameDigest(replay)))
                        throw new InvalidDataException("The saved game origin does not match the successful play.");
                    matched++;
                }
                ReplayInputs(replay, _events, Field, VerifyAndWrite);
                if (matched != _checks.Count) throw new InvalidDataException("Replay did not reach all checkpoints.");
                return matched;
            }
            _token.ThrowIfCancellationRequested();
            using (var json = new FileStream(stagedScript, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                JsonSerializer.Serialize(json, _events, new JsonSerializerOptions
                {
                    PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true,
                    DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault
                });
            if (stagedGuide != null)
            {
                var lines = new List<string> { "# Lemmings Fun walkthrough", "",
                    _plan.Current ? "Starts from the saved copy of the running game. Earlier moves are not included." :
                        "Moves from the completed, replay-verified run. Timing uses PAL video fields.", "" };
                for (int level = _plan.GuideFrom!.Value; level <= _plan.LastLevel; level++)
                {
                    int first = _checks[2 * (level - _plan.FirstLevel)].Field;
                    lines.Add($"## Fun {level}");
                    lines.Add("");
                    lines.AddRange(_guide.Where(s => s.Level == level).Select(s => s.Describe(first)));
                    lines.Add("");
                }
                using var markdown = new FileStream(stagedGuide, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                using var text = new StreamWriter(markdown);
                foreach (var line in lines) text.WriteLine(line);
            }

            _token.ThrowIfCancellationRequested();
            Publish(stagedScript, script);
            if (stagedGuide != null) Publish(stagedGuide, guide!);
            if (stagedVideo != null) Publish(stagedVideo, video);
            return new(video, script, Field, matched, budget.Requests, guide);
        }
        catch
        {
            foreach (string path in published) File.Delete(path);
            throw;
        }
        finally
        {
            if (stagedVideo != null) File.Delete(stagedVideo);
            if (stagedGuide != null) File.Delete(stagedGuide);
            File.Delete(stagedScript);
        }

        void Publish(string staged, string target)
        {
            File.Move(staged, target);
            published.Add(target);
        }
    }


    private static bool Gameplay(LightweightA500Machine m) =>
        Area(m, 111, 160, 25, 15) == "2609ECAEA6E9F166F025D20CB5BD513AAD532EC6B008521BF72483FB5C5B3D8C";

    private static bool Passed(LightweightA500Machine m, int level) =>
        Area(m, 100, 129, 120, 14) == "EC6F678B38D2F1E2BF83D12CAB1C9C8F159756F41957C0D7E8CA839CA7609712" &&
        Area(m, 263, 129, 12, 15) == ResultDigits[level - 1];

    // Hash only small fixed glyph areas in this exact media revision, not the
    // whole picture (score, cursor and animations can vary between solutions).
    private static string Area(LightweightA500Machine m, int x, int y, int width, int height)
    {
        Span<byte> bytes = stackalloc byte[width * height * 3];
        var pixels = m.Framebuffer.Span;
        int n = 0;
        for (int row = y; row < y + height; row++)
        for (int col = x; col < x + width; col++)
        {
            int c = pixels[(StartY + row) * FullWidth + StartX + 2 * col];
            bytes[n++] = (byte)c; bytes[n++] = (byte)(c >> 8); bytes[n++] = (byte)(c >> 16);
        }
        return Convert.ToHexString(SHA256.HashData(bytes));
    }

    private static string FrameDigest(LightweightA500Machine m) =>
        Convert.ToHexString(SHA256.HashData(MemoryMarshal.AsBytes(m.Framebuffer.Span)));

    private static void CopyPicture(LightweightA500Machine m, Span<int> crop)
    {
        var pixels = m.Framebuffer.Span;
        for (int y = 0; y < Height; y++)
            pixels.Slice((StartY + y) * FullWidth + StartX, Width).CopyTo(crop.Slice(y * Width, Width));
    }

    private static byte[] Preview(LightweightA500Machine m)
    {
        var crop = new int[Width * Height * 2];
        var pixels = m.Framebuffer.Span;
        for (int y = 0; y < Height * 2; y++)
            pixels.Slice((StartY + y / 2) * FullWidth + StartX, Width).CopyTo(crop.AsSpan(y * Width, Width));
        using var png = new MemoryStream();
        CopperScreenPng.Encode(png, crop, Width, Height * 2);
        return png.ToArray();
    }
}
