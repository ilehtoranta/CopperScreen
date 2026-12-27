using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace CopperScreen;

// A job belongs to one exact recording, renderer and presentation. A partial
// file is never a checkpoint. Only closed files with matching receipts count.
internal sealed class LongplayEncoding : IDisposable
{
    internal sealed record Cut(int Frame, long Ticks);
    private const int Block = 1000;
    private readonly string _folder;
    private readonly FileStream _lease;
    private readonly CancellationToken _token;
    private readonly HashSet<string> _owned = [];
    private readonly List<Cut> _cuts = [];
    private FileStream? _pictures;
    private int _fields;
    internal int Reused { get; private set; }

    internal LongplayEncoding(string directory, string identity, CancellationToken token)
    {
        _token = token;
        if (identity.Length == 0 || !identity.All(char.IsAsciiLetterOrDigit))
            throw new ArgumentException("Invalid longplay identifier.", nameof(identity));
        _folder = Path.Combine(Path.GetFullPath(directory), ".longplay-" + identity + ".resume");
        CopperScreenAtomicFile.ValidateDestination(_folder);
        Directory.CreateDirectory(_folder);
        _lease = new FileStream(Item("active"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None,
            1, FileOptions.DeleteOnClose);
    }

    internal static string Identity(FeedbackRecording tape, LongplayVideoExport video, LongplayVideoInfo info, double hz,
        LongplaySequence? sequence = null, IReadOnlyList<GameLongplayStep>? setup = null, byte[]? originDigest = null) =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
        {
            Renderer = typeof(LongplayEncoding).Module.ModuleVersionId, tape, video, info, hz, sequence, setup, originDigest
        })));

    internal string Item(string name)
    {
        if (name != Path.GetFileName(name) || name is "." or "..") throw new ArgumentException(nameof(name));
        string path = Path.Combine(_folder, name);
        CopperScreenAtomicFile.ValidateDestination(path);
        _owned.Add(path);
        return path;
    }

    private byte[] Digest(string path)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(Encoding.UTF8.GetBytes(Path.GetFileName(_folder) + "/" + Path.GetFileName(path)));
        using var stream = File.OpenRead(path);
        var buffer = new byte[128 * 1024];
        int n;
        while ((n = stream.Read(buffer)) != 0)
        {
            _token.ThrowIfCancellationRequested();
            hash.AppendData(buffer.AsSpan(0, n));
        }
        return hash.GetHashAndReset();
    }

    internal bool Complete(string name)
    {
        string path = Item(name), receipt = Item(name + ".sha256");
        if (File.Exists(path) && new FileInfo(path).Length > 0 &&
            File.Exists(receipt) && new FileInfo(receipt).Length == 32 &&
            Digest(path).AsSpan().SequenceEqual(File.ReadAllBytes(receipt))) return true;
        File.Delete(receipt);
        File.Delete(path);
        return false;
    }

    internal void Seal(string name)
    {
        string path = Item(name);
        if (new FileInfo(path).Length == 0) throw new InvalidDataException("Empty encoded longplay section.");
        CopperScreenAtomicFile.Write(Item(name + ".sha256"), Digest(path), overwrite: true);
    }

    // Only the PNGs are expensive. Replay always supplies fresh PCM, cues,
    // chapters and verification. Each block can be recovered independently.
    internal void Encode(MemoryStream png, ReadOnlySpan<int> pixels, int width, int height)
    {
        _token.ThrowIfCancellationRequested();
        string name = Pictures(_fields);
        _pictures ??= Complete(name) ? File.OpenRead(Item(name)) :
            new FileStream(Item(name), FileMode.CreateNew, FileAccess.Write, FileShare.None);
        Span<byte> size = stackalloc byte[4];
        if (_pictures.CanRead)
        {
            _pictures.ReadExactly(size);
            int length = BinaryPrimitives.ReadInt32LittleEndian(size);
            if (length <= 0 || length > width * height * 4 + 4096) throw new InvalidDataException("Invalid cached picture.");
            png.SetLength(length);
            _pictures.ReadExactly(png.GetBuffer().AsSpan(0, length));
            Reused++;
        }
        else
        {
            CopperScreenPng.Encode(png, pixels, width, height);
            BinaryPrimitives.WriteInt32LittleEndian(size, (int)png.Length);
            _pictures.Write(size);
            _pictures.Write(png.GetBuffer().AsSpan(0, (int)png.Length));
        }
        if (++_fields % Block == 0) CloseBlock();
    }

    private static string Pictures(int field) => $"pictures-{field / Block:D4}.bin";

    private void CloseBlock()
    {
        if (_pictures == null) return;
        bool written = _pictures.CanWrite;
        _pictures.Dispose();
        _pictures = null;
        if (written) Seal(Pictures(_fields - 1));
    }

    // Split at chapter starts and at most every 30 seconds. The absolute
    // Matroska clock avoids accumulating rounded segment durations.
    internal void Frame(int index, long ticks, bool chapter)
    {
        if (index == 0 || chapter || ticks - _cuts[^1].Ticks >= 300_000)
            _cuts.Add(new(index, ticks));
    }

    internal Cut[] Master(int fields, Action<Stream> render)
    {
        const string movie = "master.mkv", index = "cuts.json";
        string path = Item(movie);
        if (Complete(index) && Complete(movie))
        {
            Reused = fields;
            return JsonSerializer.Deserialize<Cut[]>(File.ReadAllBytes(Item(index)))!;
        }
        File.Delete(Item(index + ".sha256"));
        File.Delete(Item(movie + ".sha256"));
        File.Delete(path);
        using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 256 * 1024))
            render(stream);
        if (_fields != fields || _cuts.Count == 0) throw new InvalidDataException("Incomplete autonomous video.");
        CloseBlock();
        Seal(movie);
        CopperScreenAtomicFile.Write(Item(index), JsonSerializer.SerializeToUtf8Bytes(_cuts), overwrite: true);
        Seal(index);
        return _cuts.ToArray();
    }

    internal void Publish(string destination, int fields, int cuts, bool mp4)
    {
        _token.ThrowIfCancellationRequested();
        CopperScreenAtomicFile.ValidateDestination(destination + ".mkv");
        CopperScreenAtomicFile.ValidateDestination(destination + ".mp4");
        File.Move(Item("master.mkv"), destination + ".mkv");
        if (mp4)
        {
            try { File.Move(Item("copy.mp4"), destination + ".mp4"); }
            catch
            {
                File.Move(destination + ".mkv", Item("master.mkv"));
                throw;
            }
        }
        // Also remove files from earlier attempts, without recursively
        // deleting the directory or any foreign content.
        for (int i = 0; i < fields; i += Block) Track(Pictures(i));
        for (int i = 0; i < cuts; i++) Track(Part(i));
        Track("framing.bin");
        Item("join.txt");
        Item("copy.mp4");
        foreach (var file in _owned)
            if (file != _lease.Name) File.Delete(file);
        _clean = true;

        void Track(string name)
        {
            Item(name);
            Item(name + ".sha256");
        }
    }

    internal static string Part(int index) => $"part-{index:D4}.mp4";
    private bool _clean;
    public void Dispose()
    {
        _pictures?.Dispose();
        _lease.Dispose();
        if (!_clean) return;
        try { Directory.Delete(_folder); }
        catch (IOException) { } // Another owner or an unrelated file remains.
    }
}
