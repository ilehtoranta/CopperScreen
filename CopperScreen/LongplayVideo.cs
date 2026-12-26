using System.Globalization;

namespace CopperScreen;

// Operates only on the export crop. No drawing or extra guest fields on
// the emulation path. PCM samples remain the clock for both tracks.
internal sealed class LongplayVideo : IDisposable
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

    internal int[] Pixels { get; }
    internal int Fields { get; private set; }

    internal LongplayVideo(Stream stream, int width, int height, double hz, LongplayVideoExport? export,
        LongplayVideoInfo info, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        _width = width;
        _height = height;
        _hz = hz;
        _token = token;
        _info = info;
        var options = export?.Options.Normalize() ?? new();
        _options = options.Applies(info.Requests) ? options : options with
            { Watermark = false, TitleCard = false, Statistics = false };
        _title = export?.Title.Trim() is { Length: > 0 } title && CopperScreenGameLongplay.ValidText(title, 80)
            ? title : info.Game;
        // The 640 x 200 Lemmings crop has half-width display pixels.
        int footer = _options.Watermark && _options.Position == WatermarkPosition.BelowPicture ? height * 26 / 400 : 0;
        _outputHeight = height + footer;
        Pixels = new int[width * _outputHeight];
        if (_options.Watermark)
        {
            _mark = LongplayVideoArt.Watermark(width, height, _outputHeight, _options, Credited);
            if (footer > 0)
            {
                Stamp();
                _mark = []; // The footer is outside the area rewritten by CopyPicture.
            }
        }
        _movie = new(stream, width, _outputHeight, Rate, hz);
    }

    private bool Credited => _options.AiCredit && _info.Requests > 0;

    private void Stamp()
    {
        foreach (var mark in _mark)
            Pixels[mark.Index] = mark.Blend(Pixels[mark.Index]);
    }

    internal void Write(ReadOnlySpan<byte> stereo)
    {
        _token.ThrowIfCancellationRequested();
        if (Fields == 0 && _options.TitleCard)
            Card(_options.TitleSeconds, null);
        if (_mark.Length > 0) Stamp();
        _movie.Write(Pixels, _width, _outputHeight, stereo);
        _samples += stereo.Length / 4;
        Fields++;
    }

    internal void Finish(int checks, int runFields)
    {
        if (Fields == 0) throw new InvalidDataException("There are no gameplay fields after the video mark.");
        if (!_options.Statistics) return;
        var attempts = _info.Attempts;
        var stats = new List<(string, string)> { ("Play time", Duration(_samples / (double)Rate)) };
        if (runFields != Fields)
            stats.Add(("Full run", Duration(runFields / _hz)));
        if (attempts.DiscardedFields > 0)
            stats.Add(("With retries", Duration((runFields + attempts.DiscardedFields) / _hz)));
        if (attempts.Restarts > 0) stats.Add(("Checkpoint restarts", Count(attempts.Restarts)));
        if (attempts.Rejected > 0) stats.Add(("Discarded trials", Count(attempts.Rejected)));
        if (Credited) stats.Add(("AI requests", Count(_info.Requests)));
        stats.Add(("Replay checks", Count(checks)));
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
