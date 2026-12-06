using System.Security.Cryptography;

namespace CopperScreen;

internal static class CopperScreenWhdLoadFirmware
{
    internal const int FastRamKiB = 128 * 1024;
    internal const string UnavailableMessage = "The CopperStart Full WHDLoad bundle is missing. Stage the qualified WHDLoad bundle or select an original Kickstart ROM in System files.";
    private static readonly (string Name, int Bytes, string Sha256)[] Files =
    [
        // Universal ROM rebuilt from CopperStart main at 0a8886e (PR #22).
        ("CopperStart-Full.rom", 1048576, "AE45FB580798983F10B6CBDEDDDC64A4F2E482D16D8BE178383CFC1C003C1C57"),
        ("CopperShell", 161840, "98FEC662934A4CC9E676104E80836264CAC3B3B6E9AF30EA4E09CFA97C54B1D5"),
        ("CopperDesktop", 351548, "229C299286C6E0D48EDF0AFB9BD925FC7388A2E8DA0F784F881B33FC5B8306A0"),
    ];

    internal static bool IsAvailable(string baseDirectory) => Files.All(file => File.Exists(BundlePath(baseDirectory, file.Name)));

    internal static byte[] ReadRom(string baseDirectory) => Read(baseDirectory, Files[0]);

    internal static void StageGuestModules(string baseDirectory, string drawer)
    {
        Directory.CreateDirectory(drawer);
        foreach (var file in Files.AsSpan(1)) File.WriteAllBytes(Path.Combine(drawer, file.Name), Read(baseDirectory, file));
    }

    private static string BundlePath(string baseDirectory, string name) => Path.Combine(baseDirectory, "ROM", "WHDLoad", name);

    private static byte[] Read(string baseDirectory, (string Name, int Bytes, string Sha256) artifact)
    {
        var path = BundlePath(baseDirectory, artifact.Name);
        if (!File.Exists(path)) throw new InvalidOperationException(UnavailableMessage);
        using var stream = File.OpenRead(path);
        if (stream.Length == artifact.Bytes)
        {
            var bytes = new byte[artifact.Bytes];
            stream.ReadExactly(bytes);
            if (Convert.ToHexString(SHA256.HashData(bytes)) == artifact.Sha256) return bytes;
        }
        throw new InvalidDataException($"{artifact.Name} does not match the qualified CopperStart Full WHDLoad bundle.");
    }
}
