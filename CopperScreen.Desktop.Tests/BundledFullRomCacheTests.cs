using System.Security.Cryptography;

namespace CopperScreen.Tests;

public sealed class BundledFullRomCacheTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "copperscreen-full-rom-" + Guid.NewGuid().ToString("N"));
    private readonly byte[] _oldBytes = new byte[1048576];
    private string OldHash => Convert.ToHexString(SHA256.HashData(_oldBytes)).ToLowerInvariant();
    private string OldPath => Path.Combine(_root, "Firmware", "CopperStart-A1200", OldHash, "CopperStart-A1200.rom");

    [CopperStartTheory]
    [InlineData("54f466fe6c739c7b33f290f238dac70d342424c8e7e77a5b3353a13599865f4e")]
    [InlineData("f2b200780ea93e167c8524f3966b50aaaeb020026998e14f618a55c63369b2fc")]
    [InlineData("44d7b1416b138f8308572574e6258d84da5aebf5de913050f029782f3f64d4f1")]
    [InlineData("87cd41d99d40eac2d16a093ca746cd39938873d44b1059e404e52ffb38d933f5")]
    [InlineData("af5dc7944a5ac1f49bb77d1a8440d0087e4610fd529134d4b8f37ea6808804ce")]
    public void PreviousOwnedCacheResolvesToTheSameFullRomAsWhdLoad(string previousHash)
    {
        var path = Path.Combine(_root, "Firmware", "CopperStart-A1200", previousHash, "CopperStart-A1200.rom");
        var updated = CopperScreenBundledCopperOs.RefreshOwnedFloppyRom(Draft(4, path), _root);
        var bytes = File.ReadAllBytes(updated.KickstartRomPath!);
        Assert.True(CopperScreenCopperStartRom.IsQualifiedFull(bytes));
        var folder = Directory.CreateDirectory(Path.Combine(_root, "ROM", "WHDLoad"));
        File.WriteAllBytes(Path.Combine(folder.FullName, "CopperStart-Full.rom"), bytes);
        Assert.Equal(bytes, CopperScreenWhdLoadFirmware.ReadRom(_root));
    }

    [Theory]
    [InlineData(4, true)]
    [InlineData(4, false)]
    [InlineData(5, true)]
    public void RecalledFullFloppyUsesNewCacheWithoutMutatingSavedDraft(int choice, bool oldFileExists)
    {
        if (oldFileExists) WriteOld(OldPath, _oldBytes);
        var saved = Draft(choice, OldPath);
        var newPath = Path.Combine(_root, "new-cache.rom");

        var updated = CopperScreenBundledCopperOs.RefreshOwnedFloppyRom(saved, _root, OldHash, () => newPath);

        Assert.NotSame(saved, updated);
        Assert.Equal(OldPath, saved.KickstartRomPath);
        Assert.Equal(newPath, updated.KickstartRomPath);
        Assert.Equal("disk.adf", updated.DriveDiskPaths[0]);
        Assert.True(updated.DriveWriteProtected[0]);
        Assert.Equal(oldFileExists, File.Exists(OldPath));
        if (oldFileExists) Assert.Equal(_oldBytes, File.ReadAllBytes(OldPath));
    }

    [Theory]
    [InlineData("external")]
    [InlineData("modified")]
    [InlineData("wrong-size")]
    [InlineData("mini")]
    [InlineData("native")]
    [InlineData("desktop")]
    [InlineData("hard-disk")]
    public void OtherFirmwareSelectionsAreNotMigrated(string kind)
    {
        var path = kind == "external" ? Path.Combine(_root, "external.rom") : OldPath;
        var bytes = kind == "wrong-size" ? new byte[512] : (byte[])_oldBytes.Clone();
        if (kind == "modified") bytes[0] = 1;
        WriteOld(path, bytes);
        var choice = kind switch { "desktop" => 3, "mini" => 6, "native" => 0, _ => 4 };
        var saved = Draft(choice, path);
        if (kind == "hard-disk")
            saved.HardDrives.Add(CopperScreenHardfileSettings.Ffs(0, "work.hdf", false, "DH0:2:32:0:255"));

        var updated = CopperScreenBundledCopperOs.RefreshOwnedFloppyRom(
            saved, _root, OldHash, () => throw new InvalidOperationException("Unexpected cache preparation"));

        Assert.Same(saved, updated);
        Assert.Equal(path, updated.KickstartRomPath);
        Assert.Equal(bytes, File.ReadAllBytes(path));
    }

    private static CopperScreenSettingsDraft Draft(int choice, string path)
    {
        var draft = CopperScreenLaunchWorkflow.SelectStartChoice(new CopperScreenSettingsDraft(), choice);
        draft.KickstartRomPath = path;
        draft.DriveDiskPaths[0] = "disk.adf";
        draft.DriveWriteProtected[0] = true;
        return draft;
    }

    private static void WriteOld(string path, byte[] bytes)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, bytes);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }
}
