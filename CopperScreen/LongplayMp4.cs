using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace CopperScreen;

internal static class LongplayMp4
{
    internal static string FindEncoder()
    {
        string? configured = Environment.GetEnvironmentVariable("COPPERSCREEN_FFMPEG");
        if (!string.IsNullOrWhiteSpace(configured))
        {
            if (Path.IsPathFullyQualified(configured) && File.Exists(configured)) return configured;
            throw new InvalidOperationException("Set COPPERSCREEN_FFMPEG to the full path of FFmpeg.");
        }
        foreach (string entry in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator))
        {
            if (!Path.IsPathFullyQualified(entry)) continue;
            string file = Path.Combine(entry, OperatingSystem.IsWindows() ? "ffmpeg.exe" : "ffmpeg");
            if (File.Exists(file)) return file;
        }
        throw new InvalidOperationException("For an MP4 copy, install FFmpeg 7 with libx264 on PATH or set COPPERSCREEN_FFMPEG. MKV works without FFmpeg.");
    }

    internal static void Encode(string encoder, LongplayEncoding job, LongplayEncoding.Cut[] cuts,
        Action<string, int>? progress, CancellationToken token)
    {
        var list = new StringBuilder("ffconcat version 1.0\n");
        string master = job.Item("master.mkv");
        for (int i = 0; i < cuts.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            string name = LongplayEncoding.Part(i);
            long start = cuts[i].Ticks;
            list.Append("file ").Append(name).Append('\n');
            if (i + 1 < cuts.Length) list.Append("duration ").Append(Seconds(cuts[i + 1].Ticks - start)).Append('\n');
            if (job.Complete(name)) continue;
            progress?.Invoke($"Encoding MP4 · section {i + 1} of {cuts.Length}", 100 * i / cuts.Length);
            List<string> args = ["-ss", Seconds(start), "-threads", "3", "-i", master, "-map", "0:v:0",
                "-map_chapters", "-1", "-an", "-filter_threads", "1",
                "-vf", "scale=trunc(iw*sar+0.5)*2:ih*2:flags=neighbor:out_color_matrix=bt709,setsar=1,format=yuv420p",
                "-c:v", "libx264", "-threads:v", "4", "-crf", "15", "-preset", "veryfast", "-g", "100", "-bf", "0",
                "-color_primaries", "bt709", "-colorspace", "bt709", "-color_trc", "bt709",
                "-fps_mode", "passthrough", "-enc_time_base:v", "demux", "-video_track_timescale", "10000"];
            if (i + 1 < cuts.Length)
                args.AddRange(["-frames:v", (cuts[i + 1].Frame - cuts[i].Frame).ToString(CultureInfo.InvariantCulture)]);
            args.Add(job.Item(name));
            Run(encoder, args, token);
            job.Seal(name);
        }

        // AAC is encoded once, continuously from the original PCM track.
        // Never introduce encoder priming at a chapter or resume boundary.
        progress?.Invoke("Adding game audio and chapters", 99);
        string join = job.Item("join.txt"), output = job.Item("copy.mp4");
        CopperScreenAtomicFile.Write(join, Encoding.UTF8.GetBytes(list.ToString()), overwrite: true);
        File.Delete(output);
        Run(encoder, ["-f", "concat", "-safe", "1", "-i", join, "-i", master,
            "-map", "0:v:0", "-map", "1:a:0", "-map_chapters", "1", "-c:v", "copy",
            "-c:a", "aac", "-b:a", "320k", "-movflags", "+faststart", output], token);

        static string Seconds(long ticks) => (ticks / 10000m).ToString("F4", CultureInfo.InvariantCulture);
    }

    private static void Run(string encoder, IEnumerable<string> args, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var start = new ProcessStartInfo(encoder)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true
        };
        foreach (string arg in new[] { "-nostdin", "-v", "error", "-n", "-xerror" }.Concat(args))
            start.ArgumentList.Add(arg);
        using var child = new Process { StartInfo = start };
        try { child.Start(); }
        catch (System.ComponentModel.Win32Exception error)
        {
            throw new InvalidOperationException("Unable to start FFmpeg. Check COPPERSCREEN_FFMPEG.", error);
        }
        using var cancel = token.Register(() =>
        {
            try { if (!child.HasExited) child.Kill(entireProcessTree: true); }
            catch (InvalidOperationException) { }
            catch (System.ComponentModel.Win32Exception) { }
        });
        string last = "";
        while (child.StandardError.ReadLine() is { } line)
            if (!string.IsNullOrWhiteSpace(line)) last = line;
        child.WaitForExit();
        token.ThrowIfCancellationRequested();
        if (child.ExitCode != 0)
            throw new InvalidOperationException($"FFmpeg failed. Export again to resume. {last}");
    }
}
