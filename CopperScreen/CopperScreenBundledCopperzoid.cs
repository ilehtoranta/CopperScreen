namespace CopperScreen;

internal static class CopperScreenBundledCopperzoid
{
    private const int StandardAdfBytes = 80 * 2 * 11 * 512;

    internal static string? Floppy => FindMedia("Copperzoid.adf");
    internal static string? Disc => FindMedia("Copperzoid.iso");
    internal static string? ClassicDisc => FindMedia("Copperzoid-Classic.iso");
    internal static bool IsBundledDisc(string? path) => path != null &&
        (path == Disc || path == ClassicDisc);

    internal static string PersonalFloppyPath(string userData) =>
        Path.Combine(userData, "Copperzoid", "Copperzoid.adf");

    internal static string PrepareIgnitionFloppy(string seedPath, string userData) =>
        PrepareFloppyAt(seedPath, Path.Combine(userData, "Copperzoid", "Ignition", "Copperzoid.adf"));

    private static string? FindMedia(string fileName)
    {
        if (!CopperScreenBootMethods.CopperStartEnabled) return null;
        var path = Path.Combine(AppContext.BaseDirectory, "Media", fileName);
        return File.Exists(path) ? path : null;
    }

    internal static string PrepareFloppy(string seedPath, string userData) =>
        PrepareFloppyAt(seedPath, PersonalFloppyPath(userData));

    private static string PrepareFloppyAt(string seedPath, string personalDisk)
    {
        var directory = Path.GetDirectoryName(personalDisk)!;
        if (File.Exists(personalDisk)) return personalDisk;

        using var seed = File.OpenRead(seedPath);
        if (seed.Length != StandardAdfBytes)
            throw new InvalidDataException("The bundled Copperzoid floppy image has the wrong size.");
        var bytes = new byte[StandardAdfBytes];
        seed.ReadExactly(bytes);
        Directory.CreateDirectory(directory);
        try { CopperScreenAtomicFile.Write(personalDisk, bytes, overwrite: false); }
        catch (IOException) when (File.Exists(personalDisk))
        {
            // Another launch published its personal copy first.
        }
        return personalDisk;
    }
}
