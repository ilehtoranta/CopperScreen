using System.Buffers.Binary;
using SharpCompress.Archives;
using SharpCompress.Archives.Zip;
using SharpCompress.Common;
using SharpCompress.Crypto;
using Microsoft.Win32.SafeHandles;
using NLayer;

namespace CopperMod.Amiga.Lightweight;

// One sector in flight. Only the execution owner consumes results and advances
// the guest. The worker has no machine access.
internal sealed partial class LightweightCd32DiscImage : IDisposable
{
    internal readonly record struct Track(int Number, int StartLba, int IndexZeroLba, bool Audio, bool Mode2 = false);
    private readonly record struct CueTrack(int Start, int First, int Pregap, int SectorBytes, bool Audio, bool Mode2);
    private readonly record struct TrackSource(SafeFileHandle? Handle, long Offset, int FirstLba, int SectorBytes,
        MpegFile? Mp3 = null);

    internal const int RawSectorBytes = 2352;
    private const int UserSectorBytes = 2048;
    private const int XaSectorBytes = 2336;
    private const int MaxSectors = 449850;
    private const long MaxZipDiscBytes = (long)MaxSectors * RawSectorBytes + 64 * 1024 * 1024;
    private const int MaxZipCueBytes = 1024 * 1024;
    private const int SectorsPerSecond = 75;
    private const int AudioFramesPerSector = RawSectorBytes / (2 * sizeof(short));
    private const int MaxMp3FramesPerSector = 48000 / SectorsPerSecond;
    private readonly IDisposable[] _files;
    private readonly TrackSource[] _sources;
    private readonly byte[] _sector = new byte[RawSectorBytes];
    private readonly AutoResetEvent _request = new(false);
    private readonly ManualResetEventSlim _ready = new(true);
    private readonly Thread _worker;
    private volatile bool _closing;
    private int _requestedLba = -1;
    private bool _readOk;

    private readonly Track[] _tracks;

    private LightweightCd32DiscImage(IDisposable[] files, TrackSource[] sources, int sectorCount, Track[] tracks)
    {
        _files = files;
        _sources = sources;
        SectorCount = sectorCount;
        _tracks = tracks;
        _worker = new Thread(ReadSectors) { IsBackground = true, Name = "CopperScreen CD image" };
        _worker.Start();
    }

    internal int SectorCount { get; }
    internal ReadOnlySpan<Track> Tracks => _tracks;

    internal Track GetTrack(int lba) => _tracks[GetTrackIndex(lba)];

    private int GetTrackIndex(int lba)
    {
        var index = _tracks.Length - 1;
        while (index > 0 && _tracks[index].IndexZeroLba > lba) index--;
        return index;
    }

    internal bool IsAudio(int lba) => (uint)lba < (uint)SectorCount && GetTrack(lba).Audio;
    internal bool IsData(int lba) => (uint)lba < (uint)SectorCount && !GetTrack(lba).Audio;

    internal static LightweightCd32DiscImage Open(string path)
    {
        var container = GetContainerPath(path);
        var fullPath = Path.GetFullPath(container) + path[container.Length..];
        var disc = OpenCore(fullPath);
        disc._sourcePath = fullPath;
        return disc;
    }

    private static LightweightCd32DiscImage OpenCore(string path)
    {
        var container = GetContainerPath(path);
        if (container.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            return ReadZip(container, files => OpenZip(files, ZipSelector(container, path)));

        var extension = Path.GetExtension(path);
        if (!extension.Equals(".cue", StringComparison.OrdinalIgnoreCase))
            return OpenDataImage(extension, () => OpenFile(path));

        var directory = Path.GetDirectoryName(Path.GetFullPath(path))!;
        return OpenCue(File.ReadLines(path), file => OpenFile(ResolveCueCompanion(CuePath(file, directory))));
    }

    internal static string GetContainerPath(string path)
    {
        var marker = path.IndexOf(".zip#/", StringComparison.OrdinalIgnoreCase);
        return marker < 0 ? path : path[..(marker + 4)];
    }

    private static FileStream OpenFile(string path)
        => new(path, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 4096, FileOptions.RandomAccess);

    private static int DataSectorBytes(string extension) => extension.ToUpperInvariant() switch
    {
        ".ISO" => UserSectorBytes,
        ".BIN" or ".IMG" => RawSectorBytes,
        _ => 0
    };

    private static LightweightCd32DiscImage OpenDataImage(string extension, Func<FileStream> open)
    {
        var sectorBytes = DataSectorBytes(extension);
        if (sectorBytes == 0)
            throw new ArgumentException("Use an ISO, raw Mode 1 or Mode 2 BIN/IMG, CUE, or ZIP disc image.");
        var file = open();
        try
        {
            var handle = file.SafeFileHandle;
            var sectors = GetSectorCount(file.Length, sectorBytes);
            var mode2 = sectorBytes == RawSectorBytes && ValidateDataTrack(handle, 0, sectorBytes, null);
            return new([file], [new(handle, 0, 0, sectorBytes)], sectors, [new(1, 0, 0, false, mode2)]);
        }
        catch
        {
            file.Dispose();
            throw;
        }
    }

    private static string? ZipSelector(string container, string path)
        => container.Length == path.Length ? null : path[(container.Length + 2)..];

    private static T ReadZip<T>(string container, Func<IArchiveEntry[], T> read)
    {
        try
        {
            // Operate on this one stream. Never resolve a volume or extract a
            // file using a name supplied by the archive.
            using var file = OpenFile(container);
            using var archive = ZipArchive.OpenArchive(file);
            return read(archive.Entries.Where(e => !e.IsDirectory).ToArray());
        }
        catch (SharpCompressException ex)
        {
            throw new InvalidDataException($"Cannot read CD32 ZIP {Path.GetFileName(container)}. {ex.Message}", ex);
        }
    }

    private static void CopyZipEntry(IArchiveEntry entry, Stream destination, byte[] buffer)
    {
        if (entry.IsEncrypted) throw new InvalidDataException($"Encrypted CD32 track '{entry.Key}' requires extraction.");
        // Opening an entry switches the reader to its local header. Keep
        // the size and CRC originally advertised in the central directory.
        var remaining = entry.Size;
        var crc = entry.Crc;
        using var input = entry.OpenEntryStream();
        using var output = new Crc32Stream(destination);
        while (remaining > 0)
        {
            var n = input.Read(buffer, 0, (int)Math.Min(remaining, buffer.Length));
            if (n == 0) throw new InvalidDataException($"Truncated ZIP entry '{entry.Key}'.");
            output.Write(buffer, 0, n);
            remaining -= n;
        }
        if (input.ReadByte() != -1) throw new InvalidDataException($"ZIP entry '{entry.Key}' exceeds its declared size.");
        if (output.Crc != crc) throw new InvalidDataException($"ZIP checksum failed for '{entry.Key}'.");
    }

    private static StreamReader ReadZipCue(IArchiveEntry entry, byte[] buffer)
    {
        if (entry.Size is < 0 or > MaxZipCueBytes)
            throw new InvalidDataException("A ZIP CUE sheet must be at most 1 MiB.");
        var cue = new MemoryStream((int)entry.Size);
        CopyZipEntry(entry, cue, buffer);
        cue.Position = 0;
        return new StreamReader(cue);
    }

    private static LightweightCd32DiscImage OpenZip(IArchiveEntry[] files, string? selector)
    {
        var selected = SelectZipDisc(files, selector);
        var selectedName = EntryName(selected);
        var extension = Path.GetExtension(selectedName);
        var buffer = new byte[64 * 1024];
        long totalBytes = 0;
        if (!extension.Equals(".cue", StringComparison.OrdinalIgnoreCase))
            return OpenDataImage(extension, () => StageEntry(selected));

        using var cue = ReadZipCue(selected, buffer);
        totalBytes += cue.BaseStream.Length;
        var directory = selectedName[..(selectedName.LastIndexOf('/') + 1)];
        return OpenCue(ReadLines(cue), file => StageEntry(FindZipEntry(files, NormalizeZipPath(file, directory))));

        FileStream StageEntry(IArchiveEntry entry)
        {
            if (entry.Size < 0 || entry.Size > MaxZipDiscBytes - totalBytes)
                throw new InvalidDataException("The unpacked ZIP disc exceeds the supported size.");

            // Compressed streams do not support random access. The drive owns
            // anonymous temporary backing for the lifetime of the mounted disc.
            var tempPath = Path.Combine(Path.GetTempPath(), $"copperscreen-cd32-{Guid.NewGuid():N}.tmp");
            var temp = new FileStream(tempPath, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None,
                bufferSize: 4096, FileOptions.DeleteOnClose | FileOptions.RandomAccess);
            try
            {
                if (!OperatingSystem.IsWindows()) File.Delete(tempPath);
                CopyZipEntry(entry, temp, buffer);
                temp.Position = 0;
                totalBytes += temp.Length;
                return temp;
            }
            catch
            {
                temp.Dispose();
                throw;
            }
        }
    }

    private static IArchiveEntry SelectZipDisc(IArchiveEntry[] files, string? selector)
    {
        if (selector != null) return FindZipEntry(files, NormalizeZipPath(selector));
        var candidates = ListZipDiscs(files);
        if (candidates.Length != 1)
            throw new InvalidDataException("Select one CD32 disc with archive.zip#/path/to/disc.cue.");
        return candidates[0];
    }

    private static IArchiveEntry FindZipEntry(IArchiveEntry[] files, string name)
    {
        var matching = files.Where(e => EntryName(e).Equals(name, StringComparison.OrdinalIgnoreCase)).ToArray();
        var exact = matching.Where(e => EntryName(e).Equals(name, StringComparison.Ordinal)).ToArray();
        if (exact.Length == 1) return exact[0];
        if (matching.Length == 1) return matching[0];
        if (matching.Length == 0) throw new InvalidDataException($"The ZIP archive is missing '{name}'.");
        throw new InvalidDataException($"The ZIP entry name is ambiguous: '{name}'.");
    }

    private static IEnumerable<string> ReadLines(TextReader cue)
    {
        while (cue.ReadLine() is { } line) yield return line;
    }

    private static string CueFileName(string line, string[] fields, out bool wave, out bool mp3)
    {
        wave = fields[^1].Equals("WAVE", StringComparison.OrdinalIgnoreCase);
        mp3 = fields[^1].Equals("MP3", StringComparison.OrdinalIgnoreCase);
        if (fields.Length < 3 || (!wave && !mp3 && !fields[^1].Equals("BINARY", StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("Supported CUE file types are BINARY, WAVE and MP3.");
        var description = line.Trim().AsSpan();
        var file = description[fields[0].Length..^fields[^1].Length].Trim();
        if (file.Length >= 2 && file[0] == '"' && file[^1] == '"') file = file[1..^1];
        if (file.IsEmpty) throw new InvalidDataException("Missing CUE track filename.");
        return file.ToString();
    }

    private static string CuePath(string file, string directory)
        => Path.GetFullPath(file.Replace('\\', Path.DirectorySeparatorChar), directory);

    // Launcher preflight. Read only the CUE and directory entries. Mounting
    // remains responsible for validating sectors and decoding audio headers.
    internal static void CheckReferences(string path)
    {
        var container = GetContainerPath(path);
        if (!File.Exists(container)) throw new FileNotFoundException($"Missing CD image — {container}", container);
        if (container.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            ReadZip(container, files =>
            {
                var selected = SelectZipDisc(files, ZipSelector(container, path));
                var name = EntryName(selected);
                if (!name.EndsWith(".cue", StringComparison.OrdinalIgnoreCase)) return true;
                using var reader = ReadZipCue(selected, new byte[4096]);
                var directory = name[..(name.LastIndexOf('/') + 1)];
                foreach (var file in Companions(ReadLines(reader)))
                    _ = FindZipEntry(files, NormalizeZipPath(file, directory));
                return true;
            });
        }
        else if (container.EndsWith(".cue", StringComparison.OrdinalIgnoreCase))
        {
            var directory = Path.GetDirectoryName(Path.GetFullPath(container))!;
            foreach (var file in Companions(File.ReadLines(container)))
            {
                var full = CuePath(file, directory);
                if (full.StartsWith(@"\\", StringComparison.Ordinal))
                    throw new InvalidDataException("Choose local CD tracks for this game.");
                var track = ResolveCueCompanion(full);
                if (!File.Exists(track)) throw new FileNotFoundException($"Missing CUE track — {track}", track);
            }
        }

        static IEnumerable<string> Companions(IEnumerable<string> lines)
        {
            var count = 0;
            foreach (var line in lines)
            {
                var fields = line.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
                if (fields.Length == 0 || !fields[0].Equals("FILE", StringComparison.OrdinalIgnoreCase)) continue;
                if (++count > 99) throw new InvalidDataException("A CD can contain at most 99 tracks.");
                yield return CueFileName(line, fields, out _, out _);
            }
            if (count == 0) throw new InvalidDataException("This CUE sheet has no track files.");
        }
    }

    internal static string[] ListZipDiscNames(string path)
        => ReadZip(path, files => ListZipDiscs(files).Select(EntryName).ToArray());

    private static IArchiveEntry[] ListZipDiscs(IArchiveEntry[] files)
    {
        var cues = files.Where(e => Path.GetExtension(EntryName(e)).Equals(".cue", StringComparison.OrdinalIgnoreCase)).ToArray();
        return cues.Length != 0 ? cues : files.Where(e => DataSectorBytes(Path.GetExtension(EntryName(e))) != 0).ToArray();
    }

    private static string EntryName(IArchiveEntry entry) => (entry.Key ?? "").Replace('\\', '/');

    private static string NormalizeZipPath(string file, string directory = "")
    {
        file = file.Replace('\\', '/');
        if (file.Length == 0 || file.StartsWith('/') || file.Contains(':'))
            throw new InvalidDataException("CD32 ZIP entry names must be relative to the archive.");
        var parts = new List<string>();
        foreach (var part in (directory + file).Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            if (part == ".") continue;
            if (part == "..")
            {
                if (parts.Count == 0) throw new InvalidDataException("A CD32 ZIP path leaves the archive.");
                parts.RemoveAt(parts.Count - 1);
            }
            else parts.Add(part);
        }
        return string.Join('/', parts);
    }

    private static LightweightCd32DiscImage OpenCue(IEnumerable<string> lines, Func<string, FileStream> open)
    {
        var files = new List<IDisposable>();
        var sources = new List<TrackSource>();
        var tracks = new List<Track>();
        var fileTracks = new List<CueTrack>();
        string? path = null;
        var wave = false;
        var mp3 = false;
        var sectorCount = 0;
        var number = 0;
        var sectorBytes = 0;
        var audio = false;
        var mode2 = false;
        int? indexZero = null;
        int? pregap = null;
        try
        {
            foreach (var line in lines)
            {
                var fields = line.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
                var complete = number == tracks.Count + fileTracks.Count;
                switch (fields.FirstOrDefault()?.ToUpperInvariant())
                {
                    case null or "REM" or "TITLE" or "PERFORMER" or "SONGWRITER" or "CATALOG" or "ISRC":
                        continue;
                    case "FILE":
                        if (path is not null) FinishFile();
                        path = CueFileName(line, fields, out wave, out mp3);
                        break;
                    case "TRACK":
                        if (path is null || !complete || fields.Length != 3 ||
                            !int.TryParse(fields[1], out var next) || next != number + 1 || next > 99)
                            throw new InvalidDataException("CUE track numbers must be consecutive and each track needs INDEX 01.");
                        number = next;
                        var mode = fields[2].ToUpperInvariant();
                        audio = mode == "AUDIO";
                        mode2 = mode is "MODE2/2336" or "MODE2/2352";
                        sectorBytes = mode switch
                        {
                            "AUDIO" or "MODE1/2352" or "MODE2/2352" => RawSectorBytes,
                            "MODE2/2336" => XaSectorBytes,
                            "MODE1/2048" => UserSectorBytes,
                            _ => throw new InvalidDataException("Supported CUE tracks are MODE1/2048, MODE1/2352, MODE2/2336, MODE2/2352 and AUDIO.")
                        };
                        if (((wave || mp3) && !audio) || (fileTracks.Count != 0 && sectorBytes != fileTracks[0].SectorBytes))
                            throw new InvalidDataException("Tracks sharing a CUE file must have the same sector size. WAVE and MP3 files hold only audio.");
                        indexZero = pregap = null;
                        break;
                    case "FLAGS" when !complete && fields.Length > 1 &&
                        fields.Skip(1).All(flag => flag.Equals("DCP", StringComparison.OrdinalIgnoreCase)):
                        // Digital copy permission has no bearing on the drive's sector layout.
                        break;
                    case "PREGAP" when !complete && fields.Length == 2 && !pregap.HasValue:
                        pregap = ParseMsf(fields[1]);
                        break;
                    case "INDEX" when !complete && fields.Length == 3 && fields[1] == "00" && !indexZero.HasValue:
                        indexZero = ParseMsf(fields[2]);
                        break;
                    case "INDEX" when !complete && fields.Length == 3 && fields[1] == "01":
                        var start = ParseMsf(fields[2]);
                        var first = indexZero ?? start;
                        if (first > start || (fileTracks.Count == 0 ? first != 0 : first <= fileTracks[^1].Start) ||
                            (number == 1 && (start != 0 || pregap.GetValueOrDefault() != 0)))
                            throw new InvalidDataException("CUE indexes must start at zero for each file and increase within it.");
                        fileTracks.Add(new(start, first, pregap.GetValueOrDefault(), sectorBytes, audio, mode2));
                        break;
                    default:
                        throw new InvalidDataException($"Unsupported or misplaced CUE entry: {line.Trim()}.");
                }
            }
            FinishFile();
            return new(files.ToArray(), sources.ToArray(), sectorCount, tracks.ToArray());
        }
        catch
        {
            foreach (var file in files) file.Dispose();
            throw;
        }

        void FinishFile()
        {
            if (path is null || fileTracks.Count == 0 || number != tracks.Count + fileTracks.Count)
                throw new InvalidDataException("Each CUE file needs a complete track layout.");

            var input = open(path);
            files.Add(input);
            SafeFileHandle? handle = null;
            MpegFile? decoder = null;
            long offset = 0;
            var bytes = fileTracks[0].SectorBytes;
            int sectors;
            if (mp3)
            {
                decoder = new MpegFile(input);
                if (decoder.SampleRate is not (44100 or 48000) || decoder.Channels is < 1 or > 2)
                    throw new InvalidDataException("CD audio MP3 files require 44.1 or 48 kHz mono or stereo audio.");
                var framesPerSector = decoder.SampleRate / SectorsPerSecond;
                var frames = decoder.Length / (sizeof(float) * decoder.Channels);
                if (frames <= 0 || frames > (long)MaxSectors * framesPerSector)
                    throw new InvalidDataException("The decoded MP3 length is outside the supported CD size.");
                sectors = (int)((frames + framesPerSector - 1) / framesPerSector);
            }
            else
            {
                handle = input.SafeFileHandle;
                var length = input.Length;
                if (wave)
                {
                    (offset, length) = ReadWaveData(handle, length);
                    // WinUAE counts complete CD sectors in PCM tracks when building the TOC.
                    length -= length % RawSectorBytes;
                }
                sectors = GetSectorCount(length, bytes);
            }
            if (fileTracks[^1].Start >= sectors)
                throw new InvalidDataException("A CUE track starts past the end of its file.");

            foreach (var track in fileTracks)
            {
                var firstLba = sectorCount + track.First;
                sectorCount += track.Pregap;
                var fileOffset = offset + (long)track.First * bytes;
                if (!track.Audio && bytes != UserSectorBytes)
                    ValidateDataTrack(handle!, offset + (long)track.Start * bytes, bytes, track.Mode2);
                sources.Add(new(handle, fileOffset, firstLba + track.Pregap, bytes, decoder));
                tracks.Add(new(tracks.Count + 1, sectorCount + track.Start, firstLba, track.Audio, track.Mode2));
            }
            sectorCount += sectors;
            if (sectorCount > MaxSectors) throw new InvalidDataException("The CUE disc exceeds the supported CD size.");
            fileTracks.Clear();
        }
    }

    private static string ResolveCueCompanion(string path)
    {
        if (File.Exists(path)) return path;
        var directory = Path.GetDirectoryName(path)!;
        if (!Directory.Exists(directory)) return path;
        var name = Path.GetFileName(path);
        string? matched = null;
        foreach (var file in Directory.EnumerateFiles(directory))
        {
            if (!Path.GetFileName(file).Equals(name, StringComparison.OrdinalIgnoreCase)) continue;
            if (matched is not null)
                throw new InvalidDataException($"CUE companion name is ambiguous: {name}.");
            matched = file;
        }
        return matched ?? path;
    }

    private static int GetSectorCount(long length, int sectorBytes)
    {
        if (length < sectorBytes || length % sectorBytes != 0 || length / sectorBytes > MaxSectors)
            throw new InvalidDataException("The image size does not match the CD sector format.");
        return (int)(length / sectorBytes);
    }

    private static (long Offset, long Length) ReadWaveData(SafeFileHandle handle, long length)
    {
        Span<byte> header = stackalloc byte[16];
        ReadExactly(handle, header[..12], 0);
        var end = 8L + BinaryPrimitives.ReadUInt32LittleEndian(header[4..]);
        if (!header[..4].SequenceEqual("RIFF"u8) || !header[8..12].SequenceEqual("WAVE"u8) || end > length)
            throw new InvalidDataException("Invalid RIFF WAVE file.");

        var pcm = false;
        for (long offset = 12; offset <= end - 8;)
        {
            ReadExactly(handle, header[..8], offset);
            var size = BinaryPrimitives.ReadUInt32LittleEndian(header[4..]);
            offset += 8;
            if (size + (size & 1L) > end - offset)
                throw new InvalidDataException("A WAVE chunk extends beyond the RIFF data.");
            if (header[..4].SequenceEqual("fmt "u8) && size >= 16)
            {
                ReadExactly(handle, header, offset);
                pcm = BinaryPrimitives.ReadUInt16LittleEndian(header) == 1 &&
                      BinaryPrimitives.ReadUInt16LittleEndian(header[2..]) == 2 &&
                      BinaryPrimitives.ReadUInt32LittleEndian(header[4..]) == 44100 &&
                      BinaryPrimitives.ReadUInt16LittleEndian(header[12..]) == 4 &&
                      BinaryPrimitives.ReadUInt16LittleEndian(header[14..]) == 16;
            }
            else if (header[..4].SequenceEqual("data"u8) && pcm)
            {
                if (size % 4 != 0)
                    throw new InvalidDataException("CD audio WAVE data ends inside a stereo sample frame.");
                return (offset, size);
            }
            offset += size + (size & 1L);
        }
        throw new InvalidDataException("CD audio WAVE files require 44.1 kHz stereo 16-bit PCM.");
    }

    private static int ParseMsf(string text)
    {
        var fields = text.Split(':');
        if (fields.Length != 3 || !uint.TryParse(fields[0], out var minutes) || minutes > 99 ||
            !uint.TryParse(fields[1], out var seconds) || seconds > 59 ||
            !uint.TryParse(fields[2], out var frames) || frames > 74)
            throw new InvalidDataException("Invalid MSF field in CUE sheet.");
        return (int)((minutes * 60 + seconds) * 75 + frames);
    }

    internal bool Request(int lba)
    {
        if ((uint)lba >= (uint)SectorCount) return false;
        if (_requestedLba == lba) return true;
        _ready.Wait();
        _requestedLba = lba;
        _ready.Reset();
        _request.Set();
        return true;
    }

    internal bool CopyRequestedSector(Span<byte> destination)
    {
        _ready.Wait();
        if (!_readOk) return false;
        _sector.CopyTo(destination);
        return true;
    }

    private void ReadSectors()
    {
        while (true)
        {
            _request.WaitOne();
            if (_closing) break;
            try
            {
                var track = GetTrackIndex(_requestedLba);
                var source = _sources[track];
                var relativeLba = _requestedLba - source.FirstLba;
                var offset = source.Offset + (long)relativeLba * source.SectorBytes;
                if (relativeLba < 0)
                {
                    // PREGAP sectors are generated by the drive and have no file bytes.
                    _sector.AsSpan().Clear();
                    if (_tracks[track].Mode2) EncodeXaGap(_sector, _requestedLba);
                    else if (!_tracks[track].Audio) EncodeMode1(_sector, _requestedLba);
                }
                else if (source.Mp3 is { } decoder)
                {
                    ReadMp3Sector(decoder, offset / RawSectorBytes);
                }
                else if (source.SectorBytes == RawSectorBytes)
                {
                    ReadExactly(source.Handle!, _sector, offset);
                    if (!_tracks[track].Audio) ValidateRawDataHeader(_sector, _tracks[track].Mode2);
                }
                else if (source.SectorBytes == XaSectorBytes)
                {
                    ReadExactly(source.Handle!, _sector.AsSpan(16), offset);
                    MakeHeader(_sector, _requestedLba, 2);
                    ValidateXa(_sector);
                }
                else
                {
                    ReadExactly(source.Handle!, _sector.AsSpan(16, UserSectorBytes), offset);
                    EncodeMode1(_sector, _requestedLba);
                }
                _readOk = true;
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException) { _readOk = false; }
            finally { _ready.Set(); }
        }
    }

    private void ReadMp3Sector(MpegFile decoder, long sector)
    {
        var channels = decoder.Channels;
        var sourceFrames = decoder.SampleRate / SectorsPerSecond;
        var sampleCount = sourceFrames * channels;
        var position = sector * sampleCount * sizeof(float);
        Span<float> samples = stackalloc float[MaxMp3FramesPerSector * 2];
        if (decoder.Position != position)
        {
            // The MP3 bit reservoir, synthesis history and gapless trim affect
            // the PCM even at exact frame boundaries. NLayer's random seek
            // primes only one frame. Rewind backwards seeks and decode forward
            // on this image worker, just as on uninterrupted playback.
            if (decoder.Position > position)
            {
                try { decoder.Position = 0; }
                catch (ArgumentOutOfRangeException ex)
                {
                    throw new InvalidDataException("The MP3 could not be rewound.", ex);
                }
            }
            while (decoder.Position < position)
            {
                var skip = (int)Math.Min((position - decoder.Position) / sizeof(float), samples.Length);
                if (decoder.ReadSamples(samples[..skip]) == 0)
                    throw new EndOfStreamException("The MP3 ended before the requested CD sector.");
            }
        }
        var decodedFrames = decoder.ReadSamples(samples[..sampleCount]) / channels;
        var frames = (decodedFrames * AudioFramesPerSector + sourceFrames - 1) / sourceFrames;
        for (var frame = 0; frame < frames; frame++)
        {
            // The supported input rates have a whole number of samples per CD sector.
            var sourceFrame = Math.DivRem(frame * sourceFrames, AudioFramesPerSector, out var fraction);
            var first = sourceFrame * channels;
            var next = Math.Min(sourceFrame + 1, decodedFrames - 1) * channels;
            var weight = (float)fraction / AudioFramesPerSector;
            var left = samples[first] + (samples[next] - samples[first]) * weight;
            var right = samples[first + channels - 1] +
                        (samples[next + channels - 1] - samples[first + channels - 1]) * weight;
            BinaryPrimitives.WriteInt16LittleEndian(_sector.AsSpan(frame * 4), ToPcm16(left));
            BinaryPrimitives.WriteInt16LittleEndian(_sector.AsSpan(frame * 4 + 2), ToPcm16(right));
        }
        _sector.AsSpan(frames * 4).Clear();
    }

    private static short ToPcm16(float sample)
        => (short)Math.Clamp(sample * 32768f, short.MinValue, short.MaxValue);

    private static bool ValidateDataTrack(SafeFileHandle handle, long offset, int sectorBytes, bool? mode2)
    {
        Span<byte> sector = stackalloc byte[RawSectorBytes];
        ReadExactly(handle, sector[(RawSectorBytes - sectorBytes)..], offset);
        if (sectorBytes == XaSectorBytes) MakeHeader(sector, 0, 2);
        var xa = mode2 ?? sector[15] == 2;
        ValidateRawDataHeader(sector, xa);
        return xa;
    }

    private static void ValidateRawDataHeader(ReadOnlySpan<byte> sector, bool mode2)
    {
        if (sector[0] != 0 || sector[1..11].ContainsAnyExcept((byte)0xFF) ||
            sector[11] != 0 || sector[15] != (mode2 ? 2 : 1))
            throw new InvalidDataException("Raw CD-ROM sync pattern or sector mode mismatch.");
        if (mode2) ValidateXa(sector);
    }

    private static void ValidateXa(ReadOnlySpan<byte> sector)
    {
        if (!sector[16..20].SequenceEqual(sector[20..24]))
            throw new InvalidDataException("The XA subheader copies differ.");
        var form2 = (sector[18] & 0x20) != 0;
        var end = form2 ? 2348 : 2072;
        var expected = BinaryPrimitives.ReadUInt32LittleEndian(sector[end..]);
        // The last four bytes of Form 2 can be unused. In Form 1 a zero
        // EDC is still a checksum and must match the subheader and data.
        if ((!form2 || expected != 0) && Edc(sector[16..end]) != expected)
            throw new InvalidDataException("XA sector checksum mismatch.");
    }

    private static void ReadExactly(SafeFileHandle handle, Span<byte> buffer, long offset)
    {
        while (!buffer.IsEmpty)
        {
            var read = RandomAccess.Read(handle, buffer, offset);
            if (read == 0) throw new EndOfStreamException("The CD image ended inside a sector.");
            buffer = buffer[read..];
            offset += read;
        }
    }

    private static void MakeHeader(Span<byte> sector, int lba, byte mode)
    {
        sector[0] = sector[11] = 0;
        sector[1..11].Fill(0xFF);
        WriteMsf(sector[12..15], lba + 150);
        sector[15] = mode;
    }

    private static uint Edc(ReadOnlySpan<byte> bytes)
    {
        uint edc = 0;
        foreach (var data in bytes)
        {
            edc ^= data;
            for (var bit = 0; bit < 8; bit++)
                edc = (edc >> 1) ^ ((edc & 1) == 0 ? 0 : 0xD8018001);
        }
        return edc;
    }

    private static void EncodeXaGap(Span<byte> sector, int lba)
    {
        // Blank Form 2 sectors have no P/Q parity.
        MakeHeader(sector, lba, 2);
        sector[18] = sector[22] = 0x20;
        BinaryPrimitives.WriteUInt32LittleEndian(sector[2348..], Edc(sector[16..2348]));
    }

    private static void EncodeMode1(Span<byte> sector, int lba)
    {
        MakeHeader(sector, lba, 1);
        var edc = Edc(sector[..2064]);
        BinaryPrimitives.WriteUInt32LittleEndian(sector[2064..], edc);
        sector[2068..2076].Clear();
        WriteParity(sector[12..2076], sector[2076..2248], 86, 24, 2, 86);
        WriteParity(sector[12..2248], sector[2248..], 52, 43, 86, 88);
    }

    // ECMA-130 Annex A. P codewords traverse columns. Q codewords traverse
    // diagonals and include the completed P parity bytes.
    private static void WriteParity(ReadOnlySpan<byte> data, Span<byte> parity,
        int words, int symbols, int firstStride, int step)
    {
        for (var word = 0; word < words; word++)
        {
            var source = word / 2 * firstStride + (word & 1);
            byte weighted = 0;
            byte total = 0;
            for (var symbol = 0; symbol < symbols; symbol++)
            {
                var value = data[source];
                total ^= value;
                weighted = MultiplyByTwo((byte)(weighted ^ value));
                source += step;
                if (source >= data.Length) source -= data.Length;
            }
            // In GF(256), the inverse of (1 + alpha) is 0xF4.
            var p = Multiply((byte)(MultiplyByTwo(weighted) ^ total), 0xF4);
            parity[word] = p;
            parity[words + word] = (byte)(p ^ total);
        }
    }

    private static byte MultiplyByTwo(byte value) => (byte)((value << 1) ^ ((value & 0x80) != 0 ? 0x11D : 0));

    private static byte Multiply(byte value, int multiplier)
    {
        byte result = 0;
        while (multiplier != 0)
        {
            if ((multiplier & 1) != 0) result ^= value;
            value = MultiplyByTwo(value);
            multiplier >>= 1;
        }
        return result;
    }

    internal static byte ToBcd(int value) => (byte)((value / 10 << 4) | (value % 10));
    internal static void WriteMsf(Span<byte> destination, int sectors)
    {
        destination[0] = ToBcd(sectors / (60 * 75));
        destination[1] = ToBcd(sectors / 75 % 60);
        destination[2] = ToBcd(sectors % 75);
    }

    public void Dispose()
    {
        _closing = true;
        _request.Set();
        _worker.Join();
        _request.Dispose();
        _ready.Dispose();
        foreach (var file in _files) file.Dispose();
    }
}
