using static CopperScreen.FeedbackRecording;

namespace CopperScreen;

internal sealed partial class CopperScreenGameLongplay
{
    internal bool CanSavePortable => CanExportFull &&
        _steps.Select(s => s.Action).SequenceEqual(OpeningMoves(Feedback!.Edition));

    internal void SavePortable(string path, string rom, string image, FeedbackView view, CancellationToken token, bool legacy)
    {
        if (!CanSavePortable) throw new InvalidOperationException("Use a complete run from Prepare opening.");
        var tape = Feedback!;
        string digest = PortablePlaythrough.RomHash(rom);
        using var recreated = PortablePlaythrough.Boot(rom, image, tape.Edition, digest);
        recreated.PrepareFeedback(view, token);
        using var guest = recreated.ForkForFeedback();
        view.BeginReplay(tape.Inputs.Length, 0);
        List<FieldCheck>? checks = legacy ? null : [];
        var marks = PortablePlaythrough.Verify(guest, tape, token,
            (machine, at) => view.ReplayFrame(machine, at, 0, token), checks);
        token.ThrowIfCancellationRequested();
        int requests = checked((int)VideoInfo().Requests);
        var script = checks == null ? PortablePlaythrough.Create(tape, digest, marks, requests)
            : PlaythroughV2.Create(tape, digest, marks, checks.ToArray(), requests).Import();
        script.Save(path);
    }

    // Only the private movie renderer sees this object. Imported scripts
    // have no planning grant, restore journal or connection to a live run.
    internal static string RenderPortable(PortablePlaythrough script, string rom, string image, string folder,
        LongplayVideoExport settings, bool extended, bool mp4, FeedbackView view, CancellationToken token)
    {
        using var game = script.NewGame(rom, image);
        game.PrepareFeedback(view, token, script.Portable == null ? null : script.Opening);
        game.feedbackOpening = Snapshot(game._machine);
        if (script.Portable is { } portable)
        {
            using var guest = game.ForkForFeedback();
            view.BeginReplay(portable.Inputs.Length, 0);
            game.Feedback = portable.Replay(guest, token, (machine, at) => view.ReplayFrame(machine, at, 0, token), movie: true);
        }
        else
        {
            if (Hash(game._machine) != script.Tape.Start) throw new InvalidDataException("Opening mismatch.");
            game.Feedback = script.Tape;
        }
        game.CompletedStages = script.Chapters.Length;
        game.scriptRequests = script.Requests;
        return game.ExportFull(folder, settings, mp4, view, token, extended ? game.SuggestedSequence : null);
    }

    private int? scriptRequests;
}
