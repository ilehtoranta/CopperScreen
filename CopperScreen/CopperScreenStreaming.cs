namespace CopperScreen;

internal enum StreamingHost { Unsupported, Sunshine, Wolf }
internal enum StreamingVideo { Queued, Latest, DisplaySync }

// Host preferences stay separate from the emulated machine and portable profiles.
internal readonly record struct CopperScreenStreaming(bool Enabled, int AudioFields, StreamingVideo Video)
{
    internal static StreamingHost Host => OperatingSystem.IsWindows() ? StreamingHost.Sunshine :
        OperatingSystem.IsLinux() ? StreamingHost.Wolf : StreamingHost.Unsupported;

    internal static int[] BufferChoices(StreamingHost host) => host switch
    {
        StreamingHost.Sunshine => [2, 3, 4, 10],
        StreamingHost.Wolf => [4, 5, 6, 7, 8, 9, 10],
        _ => []
    };

    internal static StreamingVideo[] VideoChoices(StreamingHost host, int fields) => (host, fields) switch
    {
        (StreamingHost.Sunshine, 2) => [StreamingVideo.Queued, StreamingVideo.Latest, StreamingVideo.DisplaySync],
        (StreamingHost.Sunshine, 3) or (StreamingHost.Wolf, _) => [StreamingVideo.Queued, StreamingVideo.Latest],
        _ => [StreamingVideo.Queued]
    };

    internal CopperScreenStreaming Normalize(StreamingHost host)
    {
        if (host == StreamingHost.Unsupported) return default;
        var fields = BufferChoices(host).Contains(AudioFields) ? AudioFields : host == StreamingHost.Sunshine ? 3 : 4;
        var video = VideoChoices(host, fields).Contains(Video) ? Video : StreamingVideo.Queued;
        return new(Enabled, fields, video);
    }
}

// A launcher-provided policy is a complete override, including when it sets only one variable.
internal readonly record struct StreamingLaunch(StreamingHost Host, string? Fields, string? Mode, bool HasOverride, bool WolfSession)
{
    internal static StreamingLaunch Read()
    {
        var wolfFields = Environment.GetEnvironmentVariable("COPPERSCREEN_WOLF_AUDIO_FIELDS");
        var wolfMode = Environment.GetEnvironmentVariable("COPPERSCREEN_WOLF_LATEST_FRAME");
        var sunshineFields = Environment.GetEnvironmentVariable("COPPERSCREEN_SUNSHINE_AUDIO_FIELDS");
        var sunshineMode = Environment.GetEnvironmentVariable("COPPERSCREEN_SUNSHINE_LATEST_FRAME");
        var host = CopperScreenStreaming.Host;
        bool wolf = host == StreamingHost.Wolf;
        return new(host, wolf ? wolfFields : sunshineFields, wolf ? wolfMode : sunshineMode,
            wolfFields != null || wolfMode != null || sunshineFields != null || sunshineMode != null,
            wolf && Environment.GetEnvironmentVariable("COPPERSCREEN_WOLF_SESSION") == "1");
    }

    internal (int AudioFields, bool LatestFrame, bool Cadence, bool Streaming) Resolve(
        CopperScreenStartupOptions options, CopperScreenStreaming saved)
    {
        var fields = Fields;
        var mode = Mode;
        if (!HasOverride && saved.Enabled && Host != StreamingHost.Unsupported)
        {
            saved = saved.Normalize(Host);
            fields = saved.AudioFields.ToString(System.Globalization.CultureInfo.InvariantCulture);
            mode = saved.Video switch { StreamingVideo.Latest => "1", StreamingVideo.DisplaySync => "2", _ => "0" };
        }
        var (reserve, latest) = Host switch
        {
            StreamingHost.Sunshine => CopperScreenRuntime.ResolveSunshineOutput(options, fields, mode),
            StreamingHost.Wolf => CopperScreenRuntime.ResolveWolfOutput(options, fields, mode),
            _ => (CopperScreenRuntime.AudioOutputBufferCount, false)
        };
        return (reserve, latest, Host == StreamingHost.Sunshine && CopperScreenRuntime.UseSunshineCadence(options, reserve, mode),
            HasOverride || WolfSession || (saved.Enabled && Host != StreamingHost.Unsupported));
    }
}
