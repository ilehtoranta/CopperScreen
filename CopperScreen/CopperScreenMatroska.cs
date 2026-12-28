using System.Buffers.Binary;
using System.Text;

namespace CopperScreen;

// A seekable Matroska segment, one independently decodable PNG per completed
// field and signed PCM stereo. All timestamps originate at the first audio
// sample. Rounding applies to absolute positions, never to a frame period.
internal sealed class CopperScreenMatroska : IDisposable
{
    private const int TicksPerSecond = 10_000;
    private readonly Stream _stream;
    private readonly int _rate;
    private readonly MemoryStream _png = new();
    private readonly List<(long Timestamp, long Position)> _cues = [];
    private readonly long _segment, _duration, _cuePointer;
    private long _samples;
    private readonly long _chapterPointer;
    private readonly List<(long Samples, string Title)> _chapters = [];
    private readonly LongplayEncoding? _encoding;
    private bool _finished;
    internal int Count { get; private set; }

    internal CopperScreenMatroska(Stream stream, int width, int height, int rate, double hz, int? displayWidth = null,
        LongplayEncoding? encoding = null)
    {
        if (!stream.CanSeek || !stream.CanWrite || rate <= 0 || hz <= 0 || width <= 0 || height <= 0 || displayWidth is <= 0)
            throw new ArgumentException("Recording requires a seekable output, a picture and stereo PCM.");
        _stream = stream;
        _rate = rate;
        var ebml = Begin(0x1A45DFA3);
        Number(0x4286, 1);
        Number(0x42F7, 1);
        Number(0x42F2, 4);
        Number(0x42F3, 8);
        Text(0x4282, "matroska");
        Number(0x4287, 4);
        Number(0x4285, 2);
        End(ebml);
        _segment = Begin(0x18538067);
        var seek = Begin(0x114D9B74);
        var infoPointer = Pointer(0x1549A966);
        var tracksPointer = Pointer(0x1654AE6B);
        _cuePointer = Pointer(0x1C53BB6B);
        _encoding = encoding;
        if (encoding != null) _chapterPointer = Pointer(0x1043A770);
        End(seek);
        Patch(infoPointer, Offset);
        var info = Begin(0x1549A966);
        Number(0x2AD7B1, 1_000_000_000 / TicksPerSecond);
        Text(0x4D80, "CopperScreen");
        Text(0x5741, "CopperScreen");
        _duration = Number(0x4489, 0);
        End(info);
        Patch(tracksPointer, Offset);
        var tracks = Begin(0x1654AE6B);
        var video = Track(1, 1, "V_MS/VFW/FOURCC");
        Number(0x23E383, (long)Math.Round(1e9 / hz));
        Span<byte> format = stackalloc byte[40];
        format.Clear();
        BinaryPrimitives.WriteInt32LittleEndian(format, 40);
        BinaryPrimitives.WriteInt32LittleEndian(format[4..], width);
        BinaryPrimitives.WriteInt32LittleEndian(format[8..], height);
        format[12] = 1;
        format[14] = 24;
        "MPNG"u8.CopyTo(format[16..]);
        BinaryPrimitives.WriteInt32LittleEndian(format[20..], checked(width * height * 3));
        Data(0x63A2, format);
        var raster = Begin(0xE0);
        Number(0xB0, width);
        Number(0xBA, height);
        // Cropped recordings can specify their pixel aspect. Full-raster
        // recordings keep all overscan samples, including AGA's extra samples.
        Number(0x54B0, displayWidth ?? (width > 2 * height ? width / 2 : width));
        Number(0x54BA, height);
        End(raster);
        End(video);
        var audio = Track(2, 2, "A_PCM/INT/LIT");
        var pcm = Begin(0xE1);
        Number(0xB5, BitConverter.DoubleToInt64Bits(rate));
        Number(0x9F, 2);
        Number(0x6264, 16);
        End(pcm);
        End(audio);
        End(tracks);
    }

    private long Offset => _stream.Position - (_segment + 8);
    private long Timestamp => checked((_samples * TicksPerSecond + _rate / 2) / _rate);

    internal void Write(ReadOnlySpan<int> pixels, int width, int height, ReadOnlySpan<byte> stereo)
    {
        if (_finished) throw new InvalidOperationException("The recording is already finalized.");
        if (stereo.Length == 0 || stereo.Length % 4 != 0) throw new InvalidDataException("Missing stereo audio for a field.");
        if (_encoding == null) CopperScreenPng.Encode(_png, pixels, width, height);
        else _encoding.Encode(_png, pixels, width, height);
        WriteEncoded(stereo);
    }

    // Encode a static longplay card once. Keep each field independently
    // seekable, with silence split at absolute sample boundaries so a
    // non-integer field rate cannot add drift to the following gameplay.
    internal void WriteStill(ReadOnlySpan<int> pixels, int width, int height, int seconds, double hz, CancellationToken token)
    {
        if (_finished) throw new InvalidOperationException("The recording is already finalized.");
        token.ThrowIfCancellationRequested();
        int fields = checked((int)Math.Round(seconds * hz));
        int samples = checked(seconds * _rate);
        if (fields < 1 || fields > samples) throw new ArgumentOutOfRangeException(nameof(hz));
        var silence = new byte[checked(4 * ((samples + fields - 1) / fields))];
        CopperScreenPng.Encode(_png, pixels, width, height);
        int previous = 0;
        for (int i = 1; i <= fields; i++)
        {
            token.ThrowIfCancellationRequested();
            int end = (int)(((long)i * samples + fields / 2) / fields);
            WriteEncoded(silence.AsSpan(0, 4 * (end - previous)));
            previous = end;
        }
    }

    private void WriteEncoded(ReadOnlySpan<byte> stereo)
    {
        var time = Timestamp;
        _encoding?.Frame(Count, time, _chapters.Count > 0 && _chapters[^1].Samples == _samples);
        _samples += stereo.Length / 4;
        if (_cues.Count == 0 || (_cues.Count < 65536 && time - _cues[^1].Timestamp >= 2 * TicksPerSecond))
            _cues.Add((time, Offset));
        var cluster = Begin(0x1F43B675);
        Number(0xE7, time);
        var group = Begin(0xA0);
        Block(0xA1, 1, 0, _png.GetBuffer().AsSpan(0, (int)_png.Length));
        Number(0x9B, Timestamp - time);
        End(group);
        Block(0xA3, 2, 0x80, stereo);
        End(cluster);
        Count++;
    }

    internal void Chapter(string title)
    {
        if (_encoding == null) return;
        if (_chapters.Count > 0 && _chapters[^1].Samples >= _samples)
            throw new InvalidDataException("Longplay chapters must advance.");
        _chapters.Add((_samples, title));
    }

    private void WriteChapters()
    {
        Patch(_chapterPointer, Offset);
        var chapters = Begin(0x1043A770);
        var edition = Begin(0x45B9);
        for (int i = 0; i < _chapters.Count; i++)
        {
            var entry = Begin(0xB6);
            Number(0x73C4, i + 1);
            Number(0x91, Nanoseconds(_chapters[i].Samples));
            Number(0x92, Nanoseconds(i + 1 < _chapters.Count ? _chapters[i + 1].Samples : _samples));
            var display = Begin(0x80);
            Text(0x85, _chapters[i].Title);
            Text(0x437C, "eng");
            End(display);
            End(entry);
        }
        End(edition);
        End(chapters);

        long Nanoseconds(long samples) => checked((samples * 1_000_000_000 + _rate / 2) / _rate);
    }

    public void Dispose()
    {
        if (_finished) return;
        _finished = true;
        _png.Dispose();
        Patch(_duration, BitConverter.DoubleToInt64Bits(Timestamp));
        if (_chapters.Count != 0) WriteChapters();
        Patch(_cuePointer, Offset);
        var cues = Begin(0x1C53BB6B);
        foreach (var (time, position) in _cues)
        {
            var point = Begin(0xBB);
            Number(0xB3, time);
            var track = Begin(0xB7);
            Number(0xF7, 1);
            Number(0xF1, position);
            End(track);
            End(point);
        }
        End(cues);
        End(_segment);
    }

    private long Track(int id, int type, string codec)
    {
        var track = Begin(0xAE);
        Number(0xD7, id);
        Number(0x73C5, id);
        Number(0x83, type);
        Number(0x9C, 0);
        Text(0x86, codec);
        return track;
    }

    private long Pointer(uint target)
    {
        var seek = Begin(0x4DBB);
        Span<byte> id = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(id, target);
        Data(0x53AB, id);
        var offset = Number(0x53AC, 0);
        End(seek);
        return offset;
    }

    private void Block(uint type, byte track, byte flags, ReadOnlySpan<byte> payload)
    {
        Id(type);
        Size(payload.Length + 4);
        _stream.Write([(byte)(0x80 | track), 0, 0, flags]);
        _stream.Write(payload);
    }

    private long Begin(uint id)
    {
        Id(id);
        var start = _stream.Position;
        Size(0);
        return start;
    }

    private void End(long start) => Patch(start, (1L << 56) | (_stream.Position - start - 8));
    private void Size(int length) => BigEndian((1L << 56) | (uint)length);
    private void Text(uint id, string value) => Data(id, Encoding.UTF8.GetBytes(value));
    private void Data(uint id, ReadOnlySpan<byte> value)
    {
        Id(id);
        Size(value.Length);
        _stream.Write(value);
    }

    private long Number(uint id, long value)
    {
        Id(id);
        _stream.WriteByte(0x88);
        var position = _stream.Position;
        BigEndian(value);
        return position;
    }

    private void Patch(long position, long value)
    {
        var saved = _stream.Position;
        _stream.Position = position;
        BigEndian(value);
        _stream.Position = saved;
    }

    private void BigEndian(long value)
    {
        Span<byte> bytes = stackalloc byte[8];
        BinaryPrimitives.WriteInt64BigEndian(bytes, value);
        _stream.Write(bytes);
    }

    private void Id(uint id)
    {
        Span<byte> bytes = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(bytes, id);
        _stream.Write(bytes[(id switch { > 0xffffff => 0, > 0xffff => 1, > 0xff => 2, _ => 3 })..]);
    }
}
