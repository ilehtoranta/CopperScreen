using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using CopperMod.Amiga.Lightweight;

namespace CopperScreen;

internal enum CopperScreenLaunchKind { Floppy, CompactDisc, WhdLoad, Configuration }

internal sealed record CopperScreenLaunchMedia(CopperScreenLaunchKind Kind, string[] Items, bool NeedsOrdering = false,
    string[]? OriginalItems = null)
{
    // Locate disk changes where we open the image. Keep the original label for
    // slot selectors and floppy history. A slot never supplies a path to open.
    internal string IdentityFor(string path)
    {
        if (OriginalItems == null) return path;
        var index = Array.FindIndex(Items, item => CopperScreenGameLibrary.SamePath(item, path));
        return index < 0 ? path : OriginalItems[index];
    }

    internal static bool Supports(string path) => MainWindow.IsSupportedDiskDrop(path) ||
        CopperScreenWhdLoadLaunch.IsGame(path) || Path.GetExtension(path).ToLowerInvariant() is
            ".iso" or ".cue" or ".uae" or ".fs-uae";

    internal static CopperScreenLaunchMedia Inspect(IReadOnlyList<string> paths)
    {
        if (paths.Count is < 1 or > 256)
            throw new InvalidDataException("Choose a game, a configuration or up to 256 disks.");
        var disks = new List<string>();
        var discs = new List<string>();
        foreach (var source in paths)
        {
            var path = CopperScreenDiskImageArchive.NormalizeDiskPath(source);
            var container = CopperScreenDiskImageArchive.TrySplitEntryPath(path, out var archive, out _) ? archive : path;
            if (!File.Exists(container)) throw new FileNotFoundException($"Media moved or missing. Locate {container} again.", container);
            var extension = Path.GetExtension(path).ToLowerInvariant();
            if (paths.Count == 1)
            {
                if (CopperScreenWhdLoadLaunch.IsGame(path)) return new(CopperScreenLaunchKind.WhdLoad, [path]);
                if (extension is ".uae" or ".fs-uae") return new(CopperScreenLaunchKind.Configuration, [path]);
            }
            if (extension is ".iso" or ".cue") discs.Add(path);
            else if (CopperScreenDiskImageArchive.TryReadDiskSet(path, out var set, out var error))
            {
                if (error != null) throw new InvalidDataException(error);
                if (set?.Entries.Count > 0) disks.AddRange(set.Entries.Select(e => e.ReferencePath));
                else
                {
                    var choices = LightweightA500Machine.ListCd32ArchiveDiscs(path);
                    if (choices.Count == 0) throw new InvalidDataException($"No supported floppy or CD image in {path}.");
                    discs.AddRange(choices.Select(name => CopperScreenDiskImageArchive.CreateEntryPath(path, name)));
                }
            }
            else if (CopperScreenAdfImage.IsSupported(path)) disks.Add(path);
            else throw new InvalidDataException("Choose one game or a single set of floppy disks.");
        }
        if (discs.Count > 0 && disks.Count > 0) throw new InvalidDataException("Drop floppy disks and CDs separately.");
        if (discs.Count > 0) return new(CopperScreenLaunchKind.CompactDisc, [.. discs], discs.Count > 1);
        if (disks.Count is < 1 or > 256) throw new InvalidDataException("A disk list must contain 1 to 256 images.");
        var numbered = disks.Select(path =>
        {
            var name = CopperScreenDiskImageArchive.GetDisplayName(path);
            var known = CopperScreenDiskImageArchive.TryParseDiskNumber(name, out var number, out var total);
            return (path, number, total, known);
        }).ToArray();
        var ordered = numbered.All(n => n.known && n.number > 0 && (n.total == null || n.total == disks.Count)) &&
            numbered.Select(n => n.number).Order().SequenceEqual(Enumerable.Range(1, disks.Count));
        return new(CopperScreenLaunchKind.Floppy, ordered ? numbered.OrderBy(n => n.number).Select(n => n.path).ToArray()
            : [.. disks], disks.Count > 1 && !ordered);
    }

    internal string? Adjacent(string? path, int delta)
    {
        if (Kind != CopperScreenLaunchKind.Floppy || path == null) return null;
        var index = Array.FindIndex(Items, x => CopperScreenGameLibrary.SamePath(x, path));
        return index >= 0 && (uint)(index + delta) < (uint)Items.Length ? Items[index + delta] : null;
    }
}

internal sealed record CopperScreenGameEntry(string Source, CopperScreenLaunchMedia Media,
    CopperScreenCd32Launch? Cd32 = null, CopperScreenWhdLoadSetup? WhdLoad = null)
{
    internal string? SetKey() => Media.Kind == CopperScreenLaunchKind.Floppy && Media.Items.Length > 1
        ? CopperScreenGameLibrary.SetKey(Media.OriginalItems ?? Media.Items) : null;

    public override string ToString()
    {
        if (Media.Kind == CopperScreenLaunchKind.CompactDisc &&
            CopperScreenDiskImageArchive.TrySplitEntryPath(Media.Items[0], out var archive, out var member))
            return Path.GetFileNameWithoutExtension(archive) + " · " + member;
        var title = CopperScreenDiskImageArchive.GetDisplayName(Media.Items[0]);
        if (Media.Items.Length == 1) return title;
        return title + " + " + CopperScreenDiskImageArchive.GetDisplayName(Media.Items[1]) +
            (Media.Items.Length == 2 ? "" : $" + {Media.Items.Length - 2} more");
    }
}

// A game record contains one normal profile and its launch metadata in the
// same atomic write. The settings file originally selected by the user stays intact.
internal sealed class CopperScreenGameLibrary(string userData)
{
    private string DirectoryPath => Path.Combine(userData, "Games");
    internal static string Canonical(string path)
    {
        var full = CopperScreenDiskImageArchive.NormalizeDiskPath(path);
        if (!OperatingSystem.IsWindows()) return full;
        // The container is a Windows path. ZIP members use ordinal names.
        return CopperScreenDiskImageArchive.TrySplitEntryPath(full, out var archive, out var entry)
            ? CopperScreenDiskImageArchive.CreateEntryPath(archive.ToUpperInvariant(), entry)
            : full.ToUpperInvariant();
    }
    internal static bool SamePath(string a, string b) => Canonical(a) == Canonical(b);

    internal static byte[] PathDigest(string source) => SHA256.HashData(Encoding.UTF8.GetBytes(Canonical(source)));
    private string PathFor(string source) => Path.Combine(DirectoryPath,
        Convert.ToHexStringLower(PathDigest(source)) + ".json");

    // A boot disk can belong to several independent games. Sort the original
    // names so a reordered drop and a relocated set keep the same slots. Each
    // digest is fixed width and repeated disks count separately.
    internal static string SetKey(string[] paths)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var name in paths.Select(Canonical).Order(StringComparer.Ordinal))
            hash.AppendData(SHA256.HashData(Encoding.UTF8.GetBytes(name)));
        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }

    private string SetPath(string key) => Path.Combine(DirectoryPath, "set-" + key + ".json");

    private string PathFor(CopperScreenGameEntry entry)
        => entry.SetKey() is { } key ? SetPath(key) : PathFor(entry.Source);

    internal void Remember(CopperScreenGameEntry entry, CopperScreenSettingsDraft draft)
    {
        var game = draft.Clone();
        game.SourcePath = null;
        // A drop never silently grants a game access to attached host storage.
        game.HardDrives.Clear();
        game.HostDirectories.Clear();
        game.WhdLoadFull = false;
        if (entry.Cd32 != null || entry.WhdLoad != null)
        {
            game = CopperScreenSettingsDraft.FromStartupOptions(CopperScreenStartupOptions.Parse([], AppContext.BaseDirectory));
            game.Input = draft.Input;
        }
        var json = JsonNode.Parse(CopperScreenProfileStore.Serialize(game, AppContext.BaseDirectory))!.AsObject();
        json["Game"] = JsonSerializer.SerializeToNode(entry);
        CopperScreenUserData.WriteAtomically(PathFor(entry), json.ToJsonString());
    }

    private static CopperScreenGameEntry? ReadEntry(string path)
    {
        if (!File.Exists(path) || new FileInfo(path).Length > 4 * 1024 * 1024) return null;
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        var entry = document.RootElement.GetProperty("Game").Deserialize<CopperScreenGameEntry>();
        return entry is { Source.Length: > 0, Media.Items.Length: > 0 and <= 256 } &&
            !entry.Media.Items.Any(string.IsNullOrWhiteSpace) && Enum.IsDefined(entry.Media.Kind) &&
            (entry.Media.OriginalItems is not { } original ||
                (original.Length == entry.Media.Items.Length && !original.Any(string.IsNullOrWhiteSpace))) ? entry : null;
    }

    internal (CopperScreenGameEntry Entry, CopperScreenSettingsDraft Settings)? Find(string source)
    {
        var path = PathFor(source);
        if (ReadEntry(path) is { } direct && SamePath(direct.Source, source)) return Load(path, direct);
        var matches = Entries().Where(e =>
            (e.Media.Kind == CopperScreenLaunchKind.Floppy && SamePath(e.Source, source)) ||
            (e.Cd32?.DiscPath is { } disc && SamePath(disc, source))).Take(2).ToArray();
        return matches.Length == 1 ? FindSaved(matches[0]) : null;
    }

    internal (CopperScreenGameEntry Entry, CopperScreenSettingsDraft Settings)? FindSaved(CopperScreenGameEntry game)
    {
        var path = PathFor(game);
        if (ReadEntry(path) is not { } entry || !SamePath(entry.Source, game.Source)) return null;
        return Load(path, entry);
    }

    private static (CopperScreenGameEntry Entry, CopperScreenSettingsDraft Settings) Load(string path,
        CopperScreenGameEntry entry)
    {
        if (!CopperScreenProfile.TryLoad(path, AppContext.BaseDirectory, out var profile, out var error))
            throw new InvalidDataException(error);
        var draft = CopperScreenSettingsDraft.FromProfile(profile);
        draft.SourcePath = null;
        draft.HardDrives.Clear();
        draft.HostDirectories.Clear();
        return (entry, draft);
    }

    internal (CopperScreenGameEntry Entry, CopperScreenSettingsDraft Settings)? FindFloppySet(string[] paths)
    {
        if (paths.Length == 0) return null;
        var path = paths.Length == 1 ? PathFor(paths[0]) : SetPath(SetKey(paths));
        var expected = paths.Select(Canonical).Order(StringComparer.Ordinal).ToArray();
        bool Matches(CopperScreenGameEntry entry)
            => entry.Media.Kind == CopperScreenLaunchKind.Floppy && entry.Media.Items.Length == paths.Length &&
                expected.SequenceEqual(entry.Media.Items.Select(Canonical).Order(StringComparer.Ordinal));
        if (ReadEntry(path) is { } direct && Matches(direct)) return Load(path, direct);

        // A relocation keeps the old identity. Include games older than the
        // recent list, and only accept an unambiguous exact match.
        var moved = Entries().Where(Matches).Take(2).ToArray();
        return moved.Length == 1 ? FindSaved(moved[0]) : null;
    }

    internal CopperScreenGameEntry[] GamesStartingWith(string boot) => Entries()
        .Where(e => e.Media.Kind == CopperScreenLaunchKind.Floppy && SamePath(e.Media.Items[0], boot))
        .ToArray();

    internal IEnumerable<CopperScreenGameEntry> Recent() => Entries().Take(20);

    private IEnumerable<CopperScreenGameEntry> Entries()
    {
        if (!Directory.Exists(DirectoryPath)) yield break;
        foreach (var path in Directory.EnumerateFiles(DirectoryPath, "*.json").OrderByDescending(File.GetLastWriteTimeUtc))
        {
            CopperScreenGameEntry? entry;
            try
            {
                entry = ReadEntry(path);
                if (entry == null || !SamePath(path, PathFor(entry))) continue;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or
                KeyNotFoundException or InvalidOperationException or ArgumentException or NotSupportedException)
            { continue; }
            yield return entry;
        }
    }
}
