using System.Runtime.InteropServices;
using static CopperScreen.FeedbackRecording;
using Machine = CopperMod.Amiga.Lightweight.LightweightA500Machine;

namespace CopperScreen;

// All offsets are completed PAL fields. Extra title time runs on a private
// branch. The recorded menu choices still execute at their original times.
internal sealed record LongplaySequence(int Skip, int TitleAt, int TitleFields, int EndingFields, bool LotusScores = false)
{
    internal const int ScoreFields = 625;

    internal int Length(int setup, int play)
    {
        if (Skip < 0 || Skip > setup || TitleFields is < 0 or > 30000 || EndingFields is < 0 or > 30000 ||
            TitleFields > 0 && (TitleAt <= Skip || TitleAt >= setup))
            throw new InvalidDataException("Place the title wait after the opening cut and before gameplay, or set extra title time to zero.");
        return checked(setup - Skip + TitleFields + play + EndingFields + (LotusScores ? ScoreFields : 0));
    }

    internal static LongplaySequence Suggested(string edition, IEnumerable<GameLongplayAction> moves)
    {
        // Only trim the known cracktro on the exact prepared boot. Older
        // manual setups can begin anywhere, even directly on the grid.
        // The Lotus title and congratulations themes repeat after 8,454
        // and 6,528 fields respectively. Rainbow has a silent title. Let
        // its credits and score table play before the first attract demo.
        bool prepared = moves.SequenceEqual(CopperScreenGameLongplay.OpeningMoves(edition));
        if (edition == FeedbackDriver.Forest)
            return prepared ? new(4217, 4415, 8454, 6528, true) : new(0, 0, 0, 6528, true);
        return prepared ? new(0, 1822, 1100, 2620) : new(0, 0, 0, 2620);
    }
}

internal sealed partial class CopperScreenGameLongplay
{
    internal double ExportFieldRate => _machine.VideoVBlankHz;

    internal LongplaySequence SuggestedSequence =>
        LongplaySequence.Suggested(Feedback!.Edition, _steps.Select(step => step.Action));

    private void ExportOpening(LongplaySequence sequence, ILongplayFrames frames, bool native,
        FeedbackView? view, CancellationToken token)
    {
        if (sequence.Skip == Fields) return;
        using var machine = Fork(_replaySeed ?? _machine, _origin);
        if (Digest(machine) != _originPicture) throw new InvalidDataException("Replay origin did not match.");
        var movie = frames as LongplayVideo;
        int position = 0;
        movie?.Chapter("Loading and title");
        foreach (var step in _steps)
        {
            GameLongplayAction.Apply(machine, step.Action, () =>
            {
                token.ThrowIfCancellationRequested();
                Step(machine);
                position++;
                if (position <= sequence.Skip) return;
                view?.OpeningFrame(machine, position, Fields);
                Capture(machine, frames, native);
                if (position != sequence.TitleAt || sequence.TitleFields == 0) return;
                using var title = Fork(machine, Snapshot(machine));
                movie?.Chapter("Title sequence");
                ContinueScreen(title, sequence.TitleFields, frames, native, view, "Title sequence", token);
                movie?.Chapter("Game options");
            });
            if (Digest(machine) != step.Picture)
                throw new InvalidDataException("The opening no longer matches the recorded setup.");
        }
        if (position != Fields || Hash(machine) != Feedback!.Start)
            throw new InvalidDataException("Recorded setup did not reach the verified opening.");
    }

    private static void ContinueScreen(Machine machine, int count, ILongplayFrames frames, bool native,
        FeedbackView? view, string label, CancellationToken token, bool fire = false)
    {
        for (int i = 1; i <= count; i++)
        {
            token.ThrowIfCancellationRequested();
            FeedbackRecording.Apply(machine, fire && i <= 6 ? 16 : 0);
            Capture(machine, frames, native);
            view?.ExtraFrame(machine, label, i, count);
        }
    }

    private static void Capture(Machine machine, ILongplayFrames frames, bool native)
    {
        if (native) FeedbackView.CopyScreen(machine, frames.Pixels, doubleLines: true);
        else CopyPicture(machine, frames.Pixels);
        frames.Write(MemoryMarshal.AsBytes(machine.AudioSamples.Span));
    }
}
