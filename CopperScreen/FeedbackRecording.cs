using System.Security.Cryptography;
using System.Text.Json;
using Machine = CopperMod.Amiga.Lightweight.LightweightA500Machine;

namespace CopperScreen;

// A compact input-only recording for runs that outlast the interactive
// longplay journal. Store neither private machine states nor AI responses.
internal sealed record FeedbackRecording(string Edition, string Start, byte[] Inputs, string End)
{
    internal const int MaxFields = 500_000;
    private static readonly JsonSerializerOptions Json = JsonSerializerOptions.Web;

    internal static FeedbackRecording Read(string file, string expectedEdition, string start)
    {
        using var source = File.OpenRead(file);
        if (source.Length > MaxFields * 2) throw new InvalidDataException("Recording too large.");
        var saved = JsonSerializer.Deserialize<FeedbackRecording>(source, Json);
        if (saved == null || saved.Edition != expectedEdition || saved.Start != start)
            throw new InvalidDataException("Recording does not match the opening.");
        saved.Validate();
        return saved;
    }

    internal void Validate(bool allowOpening = false)
    {
        if (Inputs is not { Length: <= MaxFields } || Inputs.Length == 0 && (!allowOpening || Start != End))
            throw new InvalidDataException("Invalid route size.");
        if (!Digest(Edition) || !Digest(Start) || !Digest(End))
            throw new InvalidDataException("Invalid recording fingerprint.");
        if (Inputs.Any(buttons => !ValidButtons(buttons)))
            throw new InvalidDataException("Illegal joystick state.");

        static bool Digest(string? value) => value is { Length: 64 } && value.All(char.IsAsciiHexDigitUpper);
    }

    // Only the newly planned portion is replayed when promoting a stage.
    // The prefix must be byte-for-byte identical to the last verified one.
    internal FeedbackRecording Since(FeedbackRecording previous)
    {
        Validate();
        previous.Validate(allowOpening: true);
        if (Edition != previous.Edition || Start != previous.Start ||
            Inputs.Length <= previous.Inputs.Length || !Inputs.AsSpan().StartsWith(previous.Inputs))
            throw new InvalidDataException("The driver changed an accepted input.");
        return new(Edition, previous.End, Inputs[previous.Inputs.Length..], End);
    }

    internal void Write(string file)
    {
        Validate();
        CopperScreenAtomicFile.Write(file, JsonSerializer.SerializeToUtf8Bytes(this, Json), overwrite: true);
    }

    // Only the caller's private copy advances. The final state is computed
    // from inputs alone. An optional observer can audit game milestones.
    internal void Replay(Machine guest, CancellationToken token, Action<Machine, int>? observe = null)
    {
        Validate();
        token.ThrowIfCancellationRequested();
        if (Hash(guest) != Start) throw new InvalidDataException("Different replay origin.");
        observe?.Invoke(guest, 0);
        for (int i = 0; i < Inputs.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            Apply(guest, Inputs[i]);
            observe?.Invoke(guest, i + 1);
        }
        if (Hash(guest) != End) throw new InvalidDataException("Replay diverged.");
    }

    internal static bool ValidButtons(int input) =>
        (uint)input < 32 && (input & 3) != 3 && (input & 12) != 12;

    internal static void Apply(Machine guest, int input)
    {
        if (!ValidButtons(input)) throw new InvalidDataException("Illegal joystick state.");
        guest.SubmitInput(new(0, (byte)input, 0, 0, 0, 0));
        guest.ExecuteFrame();
        if (guest.UnsupportedActiveFeature != null) throw new InvalidOperationException("Unsupported guest mode.");
    }

    internal static string Hash(Machine guest) => Convert.ToHexString(SHA256.HashData(Snapshot(guest)));

    internal static byte[] Snapshot(Machine guest)
    {
        using var stream = new MemoryStream();
        guest.SaveState(stream);
        return stream.ToArray();
    }

    internal static Machine Fork(Machine seed, byte[] state)
    {
        using var stream = new MemoryStream(state, writable: false);
        return OpenCopy(seed, stream);
    }

    // Only private in-memory forks use this path. A transient decoder
    // failure can occur after checksum validation. Reopen the same bytes
    // once with a fresh decoder, including every normal state check. Never
    // rerun planning, resend an API request or reuse a partial machine.
    internal static Machine OpenCopy(Machine seed, MemoryStream snapshot)
    {
        long start = snapshot.Position;
        for (int attempt = 0; ; attempt++)
        {
            try { return seed.CreateStateCandidate(snapshot); }
            catch (InvalidOperationException error) when (
                error.Source == typeof(System.IO.Compression.BrotliStream).Assembly.GetName().Name)
            {
                if (attempt != 0)
                    throw new InvalidDataException("Unable to decode a private game copy. Retry from the last saved position.", error);
                snapshot.Position = start;
            }
        }
    }
}
