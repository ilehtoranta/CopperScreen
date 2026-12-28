using Machine = CopperMod.Amiga.Lightweight.LightweightA500Machine;

namespace CopperScreen;

// Wire types use only Amiga bus addresses, field counts and physical controls.
// A decoder needs neither this emulator's profile names nor its state serializer.
internal sealed record AmigaSetup(string Model, string Cpu, string Video, string Chipset,
    int ChipKiB, int SlowKiB, int SlowBase, bool Rtc, int Drives, bool WriteProtected)
{
    internal static readonly AmigaSetup Pal = new("A500", "68000", "PAL", "OCS",
        512, 512, 0xc00000, false, 1, true);
}

internal sealed record SetupHold(string Input, int Fields)
{
    internal GameLongplayAction Decode()
    {
        GameLongplayAction move = Input switch
        {
            "neutral" => new("wait", "", Fields),
            "key.Space" or "key.F1" => new("key", Input[4..], Fields),
            "joy1.fire" => new("joystick", "fire", Fields),
            _ => throw new InvalidDataException("Unknown setup control.")
        };
        if (!GameLongplayAction.Valid(move)) throw new InvalidDataException("Invalid hold duration.");
        return move;
    }

    internal static SetupHold From(GameLongplayAction move) => new(move.Kind switch
    {
        "wait" => "neutral",
        "key" => "key." + move.Control,
        "joystick" => "joy1." + move.Control,
        _ => throw new InvalidDataException("Unsupported setup input.")
    }, move.Frames);
}

internal sealed record RamWord(int Address, ushort Value)
{
    internal void Validate()
    {
        if ((Address & 1) != 0 || Address is < 0 or >= 0x80000 and < 0xc00000 or >= 0xc80000)
            throw new InvalidDataException("Expected an aligned word in A500 RAM.");
    }

    internal static ushort Read(Machine guest, int address) =>
        guest.TryInspectCodeWord((uint)address, out ushort word) ? word :
            throw new InvalidDataException("Cannot inspect playthrough RAM.");
}

internal sealed record FieldCheck(int Field, RamWord[] Words, int MaxWait = 0)
{
    internal void Validate()
    {
        if (Words is not { Length: >= 1 and <= 16 } || MaxWait is < 0 or > 600 ||
            Words.Any(w => w == null) || Words.DistinctBy(w => w.Address).Count() != Words.Length)
            throw new InvalidDataException("Invalid field verification.");
        foreach (var word in Words) word.Validate();
    }

    // Test before advancing. Even a timed-out wait never consumes a recorded input.
    internal void Match(Func<int, ushort> read, Action neutral, CancellationToken token)
    {
        for (int waited = 0; ; waited++)
        {
            token.ThrowIfCancellationRequested();
            var mismatch = Words.FirstOrDefault(w => read(w.Address) != w.Value);
            if (mismatch == null) return;
            if (waited == MaxWait)
                throw new InvalidDataException($"Field {Field} failed verification at ${mismatch.Address:X6} after {waited} extra fields.");
            neutral();
        }
    }

    internal static FieldCheck Capture(Machine guest, string edition, int field)
    {
        int[] addresses = edition == FeedbackDriver.Forest
            ? [0xc0adb8, 0xc0b03e, 0xc0b04c, 0xc0b066, 0xc0b05e, 0xc0b058, 0xc0b0fc]
            : [0x1364];
        if (edition == FeedbackDriver.Islands)
        {
            int actor = 0xc00000 + FeedbackDriver.Player(guest);
            if (actor < 0xc00000) throw new InvalidDataException("Missing player at chapter.");
            addresses = [0x1364, actor, actor + 4, actor - 18, actor - 20, actor + 56];
        }
        return new(field, addresses.Select(a => new RamWord(a, RamWord.Read(guest, a))).ToArray(), 150);
    }

    // Sample the same slots at completion and after the ending, even when
    // the game has already released or repurposed the player object.
    internal FieldCheck CaptureResult(Machine guest, int field) =>
        new(field, Words.Select(w => new RamWord(w.Address, RamWord.Read(guest, w.Address))).ToArray());
}

internal sealed record PlaythroughV2(int Version, AmigaSetup Machine, string RomSha256, string DiskSha256,
    SetupHold[] Opening, byte[] Inputs, int[] Chapters, FieldCheck[] Checks, int Requests = 0)
{
    internal static PlaythroughV2 Create(FeedbackRecording tape, string rom, int[] chapters,
        FieldCheck[] checks, int requests) => new(2, AmigaSetup.Pal, rom, tape.Edition,
            CopperScreenGameLongplay.OpeningMoves(tape.Edition).Select(SetupHold.From).ToArray(),
            tape.Inputs, chapters, checks, requests);

    internal PortablePlaythrough Import()
    {
        if (Version != 2 || Machine != AmigaSetup.Pal ||
            DiskSha256 is not (FeedbackDriver.Forest or FeedbackDriver.Islands))
            throw new InvalidDataException("Unsupported machine or disk edition.");
        if (Opening is not { Length: >= 1 and <= CopperScreenGameLongplay.MaxSteps } || Opening.Any(x => x == null))
            throw new InvalidDataException("Invalid setup sequence.");
        var moves = Opening.Select(x => x.Decode()).ToArray();
        if (moves.Sum(x => x.Frames + 1) > CopperScreenGameLongplay.MaxFields)
            throw new InvalidDataException("Setup is too long.");
        var script = new PortablePlaythrough(2, PortablePlaythrough.Pal, RomSha256, moves,
            new(DiskSha256, "", Inputs, ""), Chapters, Requests) { Portable = this };
        script.Validate();
        return script;
    }

    internal void ValidateTimeline()
    {
        if (Inputs is not { Length: > 0 and <= FeedbackRecording.MaxFields } ||
            Inputs.Any(input => !FeedbackRecording.ValidButtons(input)) ||
            Checks is not { Length: >= 2 and <= 256 } || Checks.Any(c => c == null) ||
            Checks[0].Field != 0 || Checks[^1].Field != Inputs.Length || Checks[^1].MaxWait != 0)
            throw new InvalidDataException("Missing or invalid portable verification.");
        int last = -1;
        foreach (var check in Checks)
        {
            check.Validate();
            if (check.Field <= last) throw new InvalidDataException("Unordered verification points.");
            last = check.Field;
        }
        if (Checks.Sum(c => c.MaxWait) > 12000)
            throw new InvalidDataException("Excessive synchronization budget.");
    }

    internal void RunTimeline(Func<int, ushort> read, Action<byte, int> advance, Action<int> observe,
        CancellationToken token)
    {
        int check = 0;
        for (int at = 0; at <= Inputs.Length; at++)
        {
            token.ThrowIfCancellationRequested();
            if (at > 0) advance(Inputs[at - 1], at);
            if (check < Checks.Length && Checks[check].Field == at)
                Checks[check++].Match(read, () => advance(0, at), token);
            observe(at);
        }
    }

    // Logical fields index the input tape. Inserted neutral fields advance only
    // the guest clock. A movie needs the actual input sequence, including waits.
    internal FeedbackRecording? Replay(Machine guest, CancellationToken token, Action<Machine, int> frame, bool movie = false)
    {
        string start = movie ? FeedbackRecording.Hash(guest) : "";
        List<byte>? actual = movie ? new(Inputs.Length) : null;
        int elapsed = 0;
        bool racing = DiskSha256 == FeedbackDriver.Forest;
        var proof = new FeedbackDriver.Progress(racing, 0);
        int chapter = 0;
        RunTimeline(a => RamWord.Read(guest, a), Advance, at =>
        {
            proof.Observe(guest, at);
            if (chapter < Chapters.Length && Chapters[chapter] == at)
            {
                if (proof.Count != chapter || !FeedbackDriver.Ready(guest, DiskSha256, chapter))
                    throw new InvalidDataException($"Unexpected chapter at field {at}.");
                chapter++;
            }
        }, token);
        int tail = racing ? FeedbackDriver.EndingFields : FeedbackDriver.FinalRainbowFields;
        if (proof.Count != Chapters.Length || Inputs.Length - proof.Last < tail ||
            Inputs.AsSpan(^tail).ContainsAnyExcept((byte)0))
            throw new InvalidDataException("Missing stage or incomplete ending.");
        return actual == null ? null : new(DiskSha256, start, actual.ToArray(), FeedbackRecording.Hash(guest));

        void Advance(byte buttons, int at)
        {
            if (++elapsed > FeedbackRecording.MaxFields) throw new InvalidDataException("Replay too long.");
            FeedbackRecording.Apply(guest, buttons);
            actual?.Add(buttons);
            frame(guest, at);
        }
    }
}
