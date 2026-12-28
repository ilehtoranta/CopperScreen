using System.Globalization;
using CopperMod.Amiga.Lightweight;

namespace CopperScreen;

// Presentation is confined to private replays. PCM samples remain the clock for both tracks.
internal sealed class LongplayVideo : ILongplayFrames, IDisposable
{
    private const int Rate = 48_000;
    private readonly CopperScreenMatroska _movie;
    private readonly LongplayVideoOptions _options;
    private readonly LongplayVideoInfo _info;
    private readonly string _title;
    private readonly int _width, _height, _outputHeight;
    private readonly double _hz;
    private readonly CancellationToken _token;
    private readonly LongplayVideoArt.Mark[] _mark = [];
    private long _samples;

    private readonly int[]? _map;
    private readonly LongplayFraming.Viewport _viewport;
    private readonly int[] _output;
    public int[] Pixels { get; }
    internal int Fields { get; private set; }

    // Replay once to measure, then again to encode. No unbounded frame cache
    // or intermediate video on disk. Only the encoded pass contributes totals.
    internal static int Export(Stream? stream, int width, int height, LongplayVideoExport? export,
        LongplayVideoInfo info, CancellationToken token, int fields, Func<LightweightA500Machine> origin,
        Func<LightweightA500Machine, ILongplayFrames?, int> verify, int? displayWidth = null)
    {
        token.ThrowIfCancellationRequested();
        var options = export?.Options.Normalize();
        int[]? map = null;
        if (stream != null && options != null && options.Applies(info.Requests) && options.Framing != PictureFraming.Original)
        {
            using var scan = origin();
            var framing = new LongplayFraming(width, height, options.Framing);
            verify(scan, framing);
            token.ThrowIfCancellationRequested();
            map = framing.BuildMap();
        }

        using var replay = origin();
        using var movie = stream == null ? null : new LongplayVideo(stream, width, height, replay.VideoVBlankHz,
            export, info, token, map, displayWidth);
        int checks = verify(replay, movie);
        movie?.Finish(checks, fields);
        return checks;
    }

    internal LongplayVideo(Stream stream, int width, int height, double hz, LongplayVideoExport? export,
        LongplayVideoInfo info, CancellationToken token, int[]? map = null, int? displayWidth = null,
        LongplayEncoding? encoding = null)
    {
        token.ThrowIfCancellationRequested();
        _width = width;
        _height = height;
        _hz = hz;
        _token = token;
        _info = info;
        var options = export?.Options.Normalize() ?? new(LongplayVideoMode.Clean);
        _options = options.Applies(info.Requests) ? options : options with
            { Watermark = false, TitleCard = false, Statistics = false };
        _title = export?.Title.Trim() is { Length: > 0 } title && CopperScreenGameLongplay.ValidText(title, 80)
            ? title : info.Game;
        // The 640 x 200 Lemmings crop has half-width display pixels.
        int footer = _options.Watermark && _options.Position == WatermarkPosition.BelowPicture ? height * 26 / 400 : 0;
        _outputHeight = height + footer;
        _map = map;
        if (map != null) _viewport = LongplayFraming.Viewport.FromMap(map);
        _output = new int[width * _outputHeight];
        Pixels = map == null ? _output : new int[width * height];
        if (_options.Watermark)
        {
            _mark = LongplayVideoArt.Watermark(width, height, _outputHeight, _options, Credited);
            if (footer > 0)
            {
                Stamp();
                _mark = []; // The footer is outside the area rewritten by CopyPicture.
            }
        }
        _movie = new(stream, width, _outputHeight, Rate, hz, displayWidth, encoding);
    }

    private bool Credited => _options.AiCredit && _info.Requests > 0;

    private void Stamp()
    {
        foreach (var mark in _mark)
            _output[mark.Index] = mark.Blend(_output[mark.Index]);
    }

    private string? _nextChapter;
    internal void Chapter(string title) => _nextChapter = title;

    public void Write(ReadOnlySpan<byte> stereo)
    {
        _token.ThrowIfCancellationRequested();
        if (Fields == 0 && _options.TitleCard)
        {
            _movie.Chapter("Title");
            Card(_options.TitleSeconds, null);
        }
        if (_nextChapter != null)
        {
            _movie.Chapter(_nextChapter);
            _nextChapter = null;
        }
        if (_map != null && !_viewport.Fits(Pixels, _width))
            Pixels.CopyTo(_output, 0);
        else if (_map != null)
            for (int i = 0; i < _map.Length; i++)
                _output[i] = _map[i] < 0 ? 0 : Pixels[_map[i]];
        if (_mark.Length > 0) Stamp();
        _movie.Write(_output, _width, _outputHeight, stereo);
        _samples += stereo.Length / 4;
        Fields++;
    }

    internal long Samples => _samples;

    internal void Finish(int checks, int runFields, long? playSamples = null)
    {
        if (Fields == 0) throw new InvalidDataException("There are no gameplay fields after the video mark.");
        if (!_options.Statistics) return;
        var attempts = _info.Attempts;
        var stats = new List<(string, string)> { ("Play time", Duration((playSamples ?? _samples) / (double)Rate)) };
        if (runFields != Fields)
            stats.Add(("Full run", Duration(runFields / _hz)));
        if (attempts.DiscardedFields > 0)
            stats.Add(("With retries", Duration((runFields + attempts.DiscardedFields) / _hz)));
        if (attempts.Restarts > 0) stats.Add(("Checkpoint restarts", Count(attempts.Restarts)));
        if (attempts.Rejected > 0) stats.Add(("Discarded trials", Count(attempts.Rejected)));
        if (Credited) stats.Add(("AI requests", Count(_info.Requests)));
        stats.Add(("Replay checks", Count(checks)));
        _movie.Chapter("Replay verified");
        Card(_options.StatisticsSeconds, stats);

        static string Count(long value) => value.ToString("N0", CultureInfo.InvariantCulture);
        static string Duration(double seconds)
        {
            var time = TimeSpan.FromSeconds(seconds);
            return time.TotalHours >= 1
                ? FormattableString.Invariant($"{(long)time.TotalHours}:{time.Minutes:D2}:{time.Seconds:D2}")
                : time.ToString(@"mm\:ss\.ff", CultureInfo.InvariantCulture);
        }
    }

    private void Card(int seconds, List<(string, string)>? stats)
    {
        _token.ThrowIfCancellationRequested();
        var pixels = LongplayVideoArt.Card(_width, _height, _outputHeight, _title, _info, Credited, stats);
        _movie.WriteStill(pixels, _width, _outputHeight, seconds, _hz, _token);
    }

    public void Dispose() => _movie.Dispose();
}
