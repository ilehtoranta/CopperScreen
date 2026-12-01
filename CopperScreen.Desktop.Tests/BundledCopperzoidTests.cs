namespace CopperScreen.Tests;

public sealed class BundledCopperzoidTests
{
    [Fact]
    public void PersonalFloppySurvivesAReplacementSeed()
    {
        var root = Path.Combine(Path.GetTempPath(), "copperscreen-copperzoid-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var seed = Path.Combine(root, "seed.adf");
            var bytes = new byte[80 * 2 * 11 * 512];
            File.WriteAllBytes(seed, bytes);
            var directory = Path.Combine(root, "user-data");
            var personal = CopperScreenBundledCopperzoid.PrepareFloppy(seed, directory);
            Assert.Equal(bytes, File.ReadAllBytes(personal));

            bytes[512] = 71;
            File.WriteAllBytes(personal, bytes);
            bytes[512] = 0;
            bytes[0] = 42;
            File.WriteAllBytes(seed, bytes);

            Assert.Equal(personal, CopperScreenBundledCopperzoid.PrepareFloppy(seed, directory));
            var reopened = File.ReadAllBytes(personal);
            Assert.Equal(0, reopened[0]);
            Assert.Equal(71, reopened[512]);
        }
        finally { Directory.Delete(root, recursive: true); }
    }
}
