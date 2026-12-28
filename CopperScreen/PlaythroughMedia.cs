using System.IO.Compression;
using System.Security.Cryptography;

namespace CopperScreen;

internal sealed record PlaythroughMedia(string? Rom, string? Disk)
{
    internal static string Summary(PortablePlaythrough script)
    {
        int fields = script.Opening.Sum(a => a.Frames + 1) + script.Tape.Inputs.Length;
        var duration = TimeSpan.FromSeconds(Math.Round(fields / 50.0));
        string unit = script.Tape.Edition == FeedbackDriver.Forest ? "courses" : "rounds";
        return $"{script.Chapters.Length} {unit} · about {duration.Minutes + 60 * duration.Hours} min {duration.Seconds:00} sec including setup · v{script.Version}";
    }

    // Only search explicit local choices. Archive members are passed to the
    // normal startup loader by reference, never extracted beside the script.
    internal static string? Find(IEnumerable<string?> paths, string digest, bool rom, CancellationToken token)
    {
        foreach (string? candidate in paths.Distinct(StringComparer.Ordinal))
        {
            token.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(candidate)) continue;
            try
            {
                string path = CopperScreenStartupOptions.ResolveOptionalPath(candidate, AppContext.BaseDirectory)!;
                if (CopperScreenDiskImageArchive.TrySplitEntryPath(path, out var archive, out _) ||
                    path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                {
                    if (string.IsNullOrEmpty(archive)) archive = path;
                    using var zip = ZipFile.OpenRead(archive);
                    foreach (var entry in zip.Entries)
                    {
                        token.ThrowIfCancellationRequested();
                        if (!(rom ? Path.GetExtension(entry.Name).ToLowerInvariant() is ".rom" or ".bin" or ".kick"
                            : entry.Name.EndsWith(".adf", StringComparison.OrdinalIgnoreCase))) continue;
                        if (!Fits(entry.Length, rom)) continue;
                        using var stream = entry.Open();
                        if (Hash(stream, entry.Length) == digest)
                            return CopperScreenDiskImageArchive.CreateEntryPath(archive, entry.FullName);
                    }
                }
                else
                {
                    var file = new FileInfo(path);
                    if (!file.Exists || !Fits(file.Length, rom)) continue;
                    using var stream = file.OpenRead();
                    if (Hash(stream, file.Length) == digest) return file.FullName;
                }
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException
                or ArgumentException or NotSupportedException or InvalidOperationException)
            {
                // A missing file or damaged archive must not hide a later match.
            }
        }
        return null;
    }

    private static bool Fits(long size, bool rom) => rom ? size is > 0 and <= 1048587
        : size == CopperScreenAdfImage.StandardAdfSize;

    private static string Hash(Stream stream, long length)
    {
        byte[] bytes = new byte[checked((int)length)];
        stream.ReadExactly(bytes);
        if (stream.ReadByte() != -1) throw new InvalidDataException("Unexpected media length.");
        return Convert.ToHexString(SHA256.HashData(bytes));
    }

    internal static string RomHash(string path)
    {
        if (CopperScreenDiskImageArchive.TrySplitEntryPath(path, out var archive, out var name))
        {
            using var zip = ZipFile.OpenRead(archive);
            var entry = zip.GetEntry(name) ?? throw new InvalidDataException("Missing ROM entry.");
            if (!Fits(entry.Length, true)) throw new InvalidDataException("Invalid ROM length.");
            using var input = entry.Open();
            return Hash(input, entry.Length);
        }
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream));
    }
}
