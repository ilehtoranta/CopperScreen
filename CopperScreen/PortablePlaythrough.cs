using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Machine = CopperMod.Amiga.Lightweight.LightweightA500Machine;

namespace CopperScreen;

// Version one specifies the stock PAL A500, Kickstart 1.3, a write-protected
// DF0 and the prepared opening. Never deserialize guest snapshots or paths.
internal sealed record PortablePlaythrough(int Version, string Profile, string RomSha256,
    GameLongplayAction[] Opening, FeedbackRecording Tape, int[] Chapters, int Requests)
{
    [JsonIgnore] internal PlaythroughV2? Portable { get; init; }
    internal const string Pal = "lightweight-a500-kickstart13";
    private static readonly JsonSerializerOptions Json = new()
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, MaxDepth = 8, AllowDuplicateProperties = false
    };

    private static readonly JsonSerializerOptions Wire = new(Json) { RespectRequiredConstructorParameters = true };

    internal static PortablePlaythrough Create(FeedbackRecording tape, string rom, int[] chapters, int requests) =>
        new(1, Pal, rom, CopperScreenGameLongplay.OpeningMoves(tape.Edition).ToArray(), tape, chapters, requests);

    internal static string RomHash(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream));
    }

    internal void Validate()
    {
        if (Version != (Portable == null ? 1 : 2) || Profile != Pal || Tape == null || RomSha256 is not { Length: 64 } ||
            !RomSha256.All(char.IsAsciiHexDigitUpper) || Requests < 0 ||
            Tape.Edition is not (FeedbackDriver.Forest or FeedbackDriver.Islands) ||
            Opening == null || Portable == null && !Opening.SequenceEqual(CopperScreenGameLongplay.OpeningMoves(Tape.Edition)))
            throw new InvalidDataException("Unsupported playthrough or opening.");
        if (Portable == null) Tape.Validate();
        else Portable.ValidateTimeline();
        if (Chapters == null || Chapters.Length != FeedbackDriver.Stages(Tape.Edition) || Chapters[0] != 0)
            throw new InvalidDataException("Missing playthrough chapters.");
        for (int i = 1; i < Chapters.Length; i++)
            if (Chapters[i] <= Chapters[i - 1] || Chapters[i] >= Tape.Inputs.Length)
                throw new InvalidDataException("Invalid chapter order.");
    }

    internal void Save(string file)
    {
        Validate();
        var bytes = Portable == null
            ? JsonSerializer.SerializeToUtf8Bytes(this, Json)
            : JsonSerializer.SerializeToUtf8Bytes(Portable, Json);
        if (bytes.Length > 800000) throw new InvalidDataException("Oversized playthrough.");
        CopperScreenAtomicFile.Write(file, bytes);
    }

    internal static PortablePlaythrough Read(string file)
    {
        using var stream = File.OpenRead(file);
        if (stream.Length > 800000) throw new InvalidDataException("Oversized playthrough.");
        using var document = JsonDocument.Parse(stream, new() { MaxDepth = 8, AllowDuplicateProperties = false });
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("Version", out var tag) ||
            tag.ValueKind != JsonValueKind.Number || !tag.TryGetInt32(out int version) || version is not (1 or 2))
            throw new InvalidDataException("Unsupported playthrough version.");
        if (version == 2)
            return root.Deserialize<PlaythroughV2>(Wire)!.Import();
        var script = root.Deserialize<PortablePlaythrough>(Json)
            ?? throw new InvalidDataException("Empty playthrough.");
        script.Validate();
        return script;
    }

    internal CopperScreenGameLongplay NewGame(string rom, string image)
    {
        Validate();
        return Boot(rom, image, Tape.Edition, RomSha256);
    }

    internal static CopperScreenGameLongplay Boot(string rom, string image, string edition, string romSha256)
    {
        if (RomHash(rom) != romSha256)
            throw new InvalidDataException("Select the original Kickstart 1.3 ROM.");
        var disk = CopperScreenDiskImageArchive.LoadDiskImage(image);
        if (FeedbackDriver.IdentifyDisk(disk.Data) != edition)
            throw new InvalidDataException("This playthrough needs a different floppy edition.");
        var options = CopperScreenStartupOptions.Parse(["--profile", Pal, "--kickstart", rom,
            "--floppy-sounds", "off", image], AppContext.BaseDirectory);
        if (options.Error != null) throw new InvalidDataException(options.Error);
        using var session = new CopperScreenLightweightSession(options);
        return session.CreateGameLongplay("", disk, LongplayLimits.Default);
    }

    internal static int[] Verify(Machine guest, FeedbackRecording tape, CancellationToken token,
        Action<Machine, int>? frame = null, List<FieldCheck>? checks = null)
    {
        bool racing = tape.Edition == FeedbackDriver.Forest;
        int stages = FeedbackDriver.Stages(tape.Edition), completed = 0;
        List<int> starts = [0];
        checks?.Add(FieldCheck.Capture(guest, tape.Edition, 0));
        var proof = FeedbackDriver.Verify(guest, tape, token, 0, (stage, at) =>
        {
            completed = stage;
            if (stage == stages && checks != null)
                checks.Add(checks[^1].CaptureResult(guest, at));
            if (!racing && stage < stages) starts.Add(at);
        }, (machine, at) =>
        {
            if (racing && completed == starts.Count && completed < stages &&
                FeedbackDriver.Car.Read(machine) is { Grid: true } car && car.Course == completed + 1)
                starts.Add(at);
            if (at == starts[^1])
                checks?.Add(FieldCheck.Capture(machine, tape.Edition, at));
            else if (at == tape.Inputs.Length && checks != null)
                checks.Add(checks[^1].CaptureResult(machine, at));
            frame?.Invoke(machine, at);
        });
        int tail = racing ? FeedbackDriver.EndingFields : FeedbackDriver.FinalRainbowFields;
        if (proof.Count != stages || starts.Count != stages || tape.Inputs.Length - proof.Last < tail ||
            tape.Inputs.AsSpan(^tail).ContainsAnyExcept((byte)0))
            throw new InvalidDataException("The playthrough did not complete every stage and ending.");
        return starts.ToArray();
    }
}

internal sealed class PlaythroughPlayer
{
    internal volatile bool Paused, TakeControl;
    internal volatile int Buttons, Speed = 1;
    private int seek = -1;
    internal void Seek(int field) => Interlocked.Exchange(ref seek, field);
    internal Action<Machine, int, string>? Present;
    private sealed class Rewind : Exception { }

    internal void Run(PortablePlaythrough script, string rom, string image, CancellationToken token,
        ICopperScreenAudioOutput? audio = null, string? upgradePath = null)
    {
        using var game = script.NewGame(rom, image);
        using var boot = game.ForkForFeedback();
        int target = -1, setup = 0;
        var clock = Stopwatch.StartNew();
        double due = 0;
        foreach (var action in script.Opening)
            GameLongplayAction.Apply(boot, action, () =>
            {
                token.ThrowIfCancellationRequested();
                boot.ExecuteFrame();
                if (boot.UnsupportedActiveFeature != null) throw new InvalidDataException("Unsupported opening.");
                Frame(boot, --setup, "Loading");
            });
        var opening = FeedbackRecording.Snapshot(boot);
        while (true)
        {
            using var guest = FeedbackRecording.Fork(boot, opening);
            try
            {
                if (script.Portable is { } portable)
                {
                    portable.Replay(guest, token, (machine, at) => Frame(machine, at, "Replay"));
                    return;
                }
                List<FieldCheck>? checks = upgradePath == null ? null : [];
                var chapters = PortablePlaythrough.Verify(guest, script.Tape, token,
                    (machine, at) => Frame(machine, at, "Replay"), checks);
                if (!chapters.SequenceEqual(script.Chapters)) throw new InvalidDataException("Chapters changed.");
                token.ThrowIfCancellationRequested();
                if (checks != null)
                    PlaythroughV2.Create(script.Tape, script.RomSha256, chapters, checks.ToArray(), script.Requests)
                        .Import().Save(upgradePath!);
                return;
            }
            catch (Rewind) { audio?.DiscardQueuedSamples(); }
        }

        void Frame(Machine machine, int at, string label)
        {
            token.ThrowIfCancellationRequested();
            int requested = Interlocked.Exchange(ref seek, -1);
            if (requested >= 0)
            {
                target = requested;
                audio?.DiscardQueuedSamples();
                if (requested < at) throw new Rewind();
            }
            if (at < target && target >= 0)
            {
                if (at % 50 == 0) Present?.Invoke(machine, at, "Seeking");
                return;
            }
            target = -1;
            if (Paused)
            {
                audio?.SetPaused(true);
                while (Paused && seek < 0 && !TakeControl) { token.ThrowIfCancellationRequested(); Thread.Sleep(10); }
                audio?.SetPaused(false);
                due = clock.Elapsed.TotalSeconds;
            }
            if (TakeControl && at > 0)
            {
                using var branch = FeedbackRecording.Fork(machine, FeedbackRecording.Snapshot(machine));
                while (TakeControl)
                {
                    token.ThrowIfCancellationRequested();
                    FeedbackRecording.Apply(branch, Buttons);
                    Pace(branch, at, "Manual");
                }
            }
            Pace(machine, at, label);
        }

        void Pace(Machine machine, int at, string label)
        {
            int speed = Speed;
            if (speed == 0) { Present?.Invoke(machine, at, label); return; }
            due += (speed < 0 ? 2 : 1.0 / speed) / machine.VideoVBlankHz;
            double wait = due - clock.Elapsed.TotalSeconds;
            if (wait > .001 && token.WaitHandle.WaitOne(TimeSpan.FromSeconds(wait))) token.ThrowIfCancellationRequested();
            if (wait < -.1) due = clock.Elapsed.TotalSeconds;
            if (speed == 1 && audio != null)
            {
                var samples = machine.AudioSamples.Span;
                Span<float> pcm = stackalloc float[samples.Length];
                for (int i = 0; i < samples.Length; i++) pcm[i] = samples[i] / 32768f;
                audio.Submit(pcm);
                audio.RecoverIfStalled();
            }
            Present?.Invoke(machine, at, label);
        }
    }
}
