using CopperMod.Amiga.Lightweight;

namespace CopperScreen;

internal sealed record CopperScreenCd32Launch(
    string KickstartPath, string? ExtendedRomPath, string? DiscPath, LightweightCd32Region Region, int FastRamKiB,
    string? FmvRomPath = null)
{
    // A one-disc ZIP can enter through a file picker, an imported setup,
    // a dropped archive or a typed path. Store the same disc reference.
    internal static string DiscReference(string path)
    {
        if (!path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) ||
            CopperScreenDiskImageArchive.TrySplitEntryPath(path, out _, out _)) return path;
        var entries = LightweightA500Machine.ListCd32ArchiveDiscs(path);
        if (entries.Count == 0) throw new InvalidDataException("The ZIP contains no supported CD32 disc image.");
        if (entries.Count != 1) throw new InvalidDataException("Use Browse to choose a disc inside this ZIP.");
        return CopperScreenDiskImageArchive.CreateEntryPath(path, entries[0]);
    }

    internal string? CheckFiles()
    {
        foreach (var rom in new[] { KickstartPath, ExtendedRomPath, FmvRomPath })
            if (rom != null && !CopperScreenDiskImageArchive.DiskPathExists(rom))
                return $"Missing ROM — {rom}";
        return DiscPath != null ? CheckDisc(DiscPath) : null;
    }

    internal static string? CheckDisc(string path)
    {
        try { LightweightCd32DiscImage.CheckReferences(path); }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or
            ArgumentException or NotSupportedException or OverflowException) { return ex.Message; }
        return null;
    }
}
