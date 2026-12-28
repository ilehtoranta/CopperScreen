using System.Runtime.InteropServices;
using static CopperScreen.FeedbackRecording;

namespace CopperScreen;

internal sealed partial class CopperScreenGameLongplay
{
    internal bool CanExportFull => !Faulted && Feedback is { Inputs.Length: > 0 } tape &&
        feedbackOpening != null && CompletedStages == FeedbackDriver.Stages(tape.Edition);

    private LongplayVideoInfo VideoInfo()
    {
        var info = LongplayVideoInfo.Create("Longplay", IsCd32 ? "Amiga CD32" : "Amiga", Budget, _videoAttempts);
        return Feedback == null ? info : info with
        {
            Game = Feedback.Edition == FeedbackDriver.Forest ? "Lotus Turbo Challenge 2" : "Rainbow Islands",
            Model = "GPT-6 Luna", Requests = scriptRequests ?? info.Requests, Attempts = new()
        };
    }

    // Full movies never change recording marks or publish the private origin.
    internal string ExportFull(string directory, LongplayVideoExport video, bool mp4, FeedbackView? view,
        CancellationToken token, LongplaySequence? sequence = null)
    {
        token.ThrowIfCancellationRequested();
        if (!CanExportFull) throw new InvalidOperationException("Complete every round or course before exporting the full longplay.");
        var tape = Feedback!;
        string? encoder = mp4 ? LongplayMp4.FindEncoder() : null;
        var info = VideoInfo();
        video = video with { Options = video.Options.Normalize(), Title = video.Title.Trim() };
        bool native = !video.Options.Applies(info.Requests);
        int width = native ? FeedbackView.Width : Width, height = native ? FeedbackView.VideoHeight : Height;
        double hz = _machine.VideoVBlankHz;
        int length = sequence?.Length(Fields, tape.Inputs.Length) ?? tape.Inputs.Length;
        if (sequence is { LotusScores: true } && tape.Edition != FeedbackDriver.Forest)
            throw new InvalidDataException("Only Lotus needs Fire to show the scores.");
        string identity = LongplayEncoding.Identity(tape, video, info, hz, sequence,
            sequence == null ? null : _steps, sequence == null ? null : System.Security.Cryptography.SHA256.HashData(_origin));
        using var job = new LongplayEncoding(directory, identity, token);
        view?.ExportProgress("Checking saved encoding", 0);
        var cuts = job.Master(length, stream =>
        {
            int[]? map = null;
            if (!native && video.Options.Framing != PictureFraming.Original)
            {
                const string file = "framing.bin";
                if (job.Complete(file))
                {
                    var bytes = File.ReadAllBytes(job.Item(file));
                    if (bytes.Length != 1) map = MemoryMarshal.Cast<byte, int>(bytes).ToArray();
                }
                else
                {
                    var framing = new LongplayFraming(width, height, video.Options.Framing);
                    Replay(framing);
                    map = framing.BuildMap();
                    CopperScreenAtomicFile.Write(job.Item(file), map == null ? [0] : MemoryMarshal.AsBytes(map.AsSpan()));
                    job.Seal(file);
                }
            }

            using var movie = new LongplayVideo(stream, width, height, hz, video, info, token, map,
                native ? FeedbackView.VideoDisplayWidth : null, job);
            long playSamples = Replay(movie);
            movie.Finish(CompletedStages, length, playSamples);
        });
        if (encoder != null)
            LongplayMp4.Encode(encoder, job, cuts, (label, percent) => view?.ExportProgress(label, percent), token);
        string name = FeedbackView.Name(tape.Edition).Replace(' ', '-');
        string destination = Path.Combine(directory, $"{name}-Longplay-{Guid.NewGuid():N}");
        job.Publish(destination, length, cuts.Length, mp4);
        return destination + ".mkv";

        long Replay(ILongplayFrames frames)
        {
            var movie = frames as LongplayVideo;
            if (sequence != null) ExportOpening(sequence, frames, native, view, token);
            (frames as LongplayFraming)?.BeginGameplay();
            long start = movie?.Samples ?? 0;
            using var guest = Fork(_machine, feedbackOpening!);
            bool racing = tape.Edition == FeedbackDriver.Forest;
            int started = 1, finished = 0;
            movie?.Chapter(FeedbackView.Chapter(tape.Edition, 1));
            view?.ExportProgress(movie == null ? "Measuring picture" : "Encoding MKV", 0);
            int checkedStages = ReplayStages(guest, tape, 0, view, token, (machine, at) =>
            {
                if (movie != null && racing && started == finished && started < CompletedStages &&
                    FeedbackDriver.Car.Read(machine) is { Grid: true } car && car.Course == started + 1)
                    movie.Chapter(FeedbackView.Chapter(tape.Edition, ++started));
                Capture(machine, frames, native);
            }, (stage, _) =>
            {
                finished = stage;
                if (stage == CompletedStages)
                {
                    (frames as LongplayFraming)?.EndGameplay();
                    movie?.Chapter("Ending");
                }
                else if (!racing) movie?.Chapter(FeedbackView.Chapter(tape.Edition, ++started));
            });
            if (checkedStages != CompletedStages || movie != null && started != CompletedStages)
                throw new InvalidDataException("Replay did not confirm every chapter.");
            long samples = (movie?.Samples ?? 0) - start;
            if (sequence is { EndingFields: > 0 })
                ContinueScreen(guest, sequence.EndingFields, frames, native, view, "Ending", token);
            if (sequence is { LotusScores: true })
            {
                movie?.Chapter("High scores");
                ContinueScreen(guest, LongplaySequence.ScoreFields, frames, native, view, "High scores", token, fire: true);
            }
            return samples;
        }
    }
}
