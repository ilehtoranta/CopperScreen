using System.Diagnostics;
using Machine = CopperMod.Amiga.Lightweight.LightweightA500Machine;

namespace CopperScreen;

internal sealed record FeedbackFrame(string Detail, int Verified, int Fields, int Simulated, int Requests,
    decimal Estimated, decimal Ceiling, int Percent);

// The worker owns all guest access. Swap two reusable pixel buffers so the
// dispatcher only sees the newest frame, even when it falls behind.
internal sealed class FeedbackView(string edition, LongplayBudget budget, bool watching = false)
{
    internal static string Name(string edition) =>
        edition == FeedbackDriver.Forest ? "Lotus 2" : "Rainbow Islands";

    private static readonly string[] Courses = ["Forest", "Night", "Fog", "Snow", "Desert", "Motorway", "Marsh", "Storm"];

    internal static string Chapter(string edition, int number) => edition == FeedbackDriver.Forest
        ? $"Course {number} - {Courses[number - 1]}"
        : $"Island {(number + 3) / 4} - Round {number}";

    internal static string Stage(string edition, int number) => edition == FeedbackDriver.Forest
        ? $"{Courses[number - 1]} · Course {number} of 8"
        : $"Island {(number + 3) / 4} · Round {number} of 28";

    // Raw PAL fields have one row per scanline. Use the same standard
    // viewport as CopperScreen's A500 presenter before vertical doubling.
    private static readonly Avalonia.PixelRect Viewport =
        CopperScreenLightweightSession.NativePresentationGeometry(0).GetCroppedViewport();
    internal static int Width => Viewport.Width;
    internal static int Height => Viewport.Height / 2;

    internal const double HorizontalPixelAspect = 8.0 / 15.0; // PAL 16:15, two samples per pixel
    internal static int VideoHeight => Height * 2;
    internal static int VideoDisplayWidth => (int)Math.Round(Width * 2 * HorizontalPixelAspect);

    // NativePresentationGeometry is defined for the double-sampled PAL
    // A500 raster. Reject other guest profiles before the UI offers play.
    internal static bool SupportsScreen(Machine guest) =>
        guest.FramebufferWidth == 908 && guest.FramebufferHeight == 313;

    internal static void CopyScreen(Machine guest, Span<int> pixels, bool doubleLines = false)
    {
        int stride = guest.FramebufferWidth;
        var source = guest.Framebuffer.Span;
        if (!SupportsScreen(guest))
            throw new InvalidDataException("This driver needs the A500 PAL display.");
        int outputStride = doubleLines ? Width * 2 : Width;
        for (int y = 0; y < Height; y++)
        {
            var row = source.Slice((Viewport.Y / 2 + y) * stride + Viewport.X, Width);
            int offset = y * outputStride;
            row.CopyTo(pixels[offset..]);
            if (doubleLines) row.CopyTo(pixels[(offset + Width)..]);
        }
    }

    private readonly object sync = new();
    private int[] buffer = new int[Width * Height];
    private bool dirty, live;
    private FeedbackFrame? pending;
    private long last, playbackStart;
    private string activity = "";
    private int verified, replayLength, simulation;

    internal FeedbackFrame? TakeLatest(ref int[] display, out bool picture)
    {
        lock (sync)
        {
            picture = dirty;
            if (dirty)
            {
                (display, buffer) = (buffer, display);
                dirty = false;
            }
            var update = pending;
            pending = null;
            return update;
        }
    }

    private bool Due => last == 0 || Stopwatch.GetElapsedTime(last).TotalMilliseconds >= 100;

    private void Publish(string detail, int fields, Machine? guest = null, int percent = 0)
    {
        lock (sync)
        {
            if (guest != null)
            {
                CopyScreen(guest, buffer);
                dirty = true;
                last = Stopwatch.GetTimestamp();
            }
            pending = new(detail, verified, fields, simulation, budget.Requests, budget.EstimatedUsd, budget.Ceiling, percent);
        }
    }

    private string Playing => Stage(edition, Math.Min(verified + 1, FeedbackDriver.Stages(edition)));

    internal void ExtraFrame(Machine guest, string label, int at, int length)
    {
        if (!Due) return;
        int percent = 100 * at / length;
        Publish($"{label} · {percent}%", at, guest, percent);
    }

    internal void OpeningFrame(Machine guest, int fields, int length)
    {
        if (!Due) return;
        int percent = 100 * fields / length;
        Publish($"Preparing {Name(edition)} locally · {percent}%", fields, guest, percent);
    }

    internal void BeginPlay(int completed)
    {
        live = true;
        verified = completed;
        activity = "Selecting controls";
        last = 0;
    }

    internal void Notice(string label, int fields, int simulated, Machine? guest)
    {
        simulation = simulated;
        activity = label switch
        {
            "Waiting for Luna" => "Waiting for GPT-6 Luna",
            "guardian" => "Approaching the guardian",
            _ when label.StartsWith("gate-") => "Checkpoint reached",
            _ when label.StartsWith("timeout-") => "Out of time · checking another approach",
            _ when label.StartsWith("transition-") || label.StartsWith("result-") || label.StartsWith("line-")
                => "Checking the result",
            _ when label.StartsWith("Plan ") || label.StartsWith("round-") || label.StartsWith("grid-")
                => "Testing controls",
            _ => label
        };
        if (label.StartsWith("Cleared ")) Publish($"{verified} verified · saved", fields, guest);
        else Publish($"{Playing} · {activity}", fields, guest);
    }

    // A long sequence of rejected candidates can leave the selected picture
    // unchanged. Keep the simulation count moving without showing a failed try.
    internal void TrialProgress(int fields, int simulated)
    {
        if (last != 0 && Stopwatch.GetElapsedTime(last).TotalSeconds < 1) return;
        simulation = simulated;
        Publish($"{Playing} · {activity}", fields);
    }

    internal void PlayFrame(Machine guest, int fields, int simulated)
    {
        if (!Due) return;
        simulation = simulated;
        Publish($"{Playing} · {activity}", fields, guest);
    }

    private string? exportPhase;
    internal void ExportProgress(string phase, int percent)
    {
        exportPhase = phase;
        Publish(phase, replayLength, percent: percent);
    }

    internal void BeginReplay(int length, int before)
    {
        replayLength = length;
        verified = before;
        last = 0;
        playbackStart = Stopwatch.GetTimestamp();
        Publish($"Checking joystick replay · {Playing}", 0);
    }

    internal void ReplayFrame(Machine guest, int at, int observed, CancellationToken token)
    {
        // Only Watch runs at game speed. Validation, restore and export
        // run unpaced. Neither path skips a single emulated field.
        if (watching)
        {
            double ahead = at / guest.VideoVBlankHz - Stopwatch.GetElapsedTime(playbackStart).TotalSeconds;
            if (ahead > .001 && token.WaitHandle.WaitOne(TimeSpan.FromSeconds(ahead)))
                token.ThrowIfCancellationRequested();
            else if (ahead < -.1)
                playbackStart += (long)(-ahead * Stopwatch.Frequency);
            verified = observed;
        }
        else if (!Due) return;
        // A live check includes the transition to the next grid. Keep
        // naming the stage under review until its final hash matches.
        int stage = Math.Min((live ? verified : observed) + 1, FeedbackDriver.Stages(edition));
        string activity = watching ? "Replay" : exportPhase ?? "Checking replay";
        int percent = 100 * at / replayLength;
        Publish($"{activity} · {Stage(edition, stage)} · {percent}%", at, guest, percent);
    }
}
