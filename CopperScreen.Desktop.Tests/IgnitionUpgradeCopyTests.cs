using System.Security.Cryptography;
using CopperScreen;
namespace CopperScreen.Tests;
public sealed class IgnitionUpgradeCopyTests
{
    [CopperStartFact]
    public void FreshSeedsContainIgnitionAndExistingBuyerDisksAreNotReplaced()
    {
        var root=Path.Combine(Path.GetTempPath(),"ignition-upgrade-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try {
            var fixtures=Environment.GetEnvironmentVariable("CS_IGNITION_MEDIA_TEST")!;
            string prior=Path.Combine(fixtures,"prior");
            string fresh=Path.Combine(root,"fresh"), existing=Path.Combine(root,"existing");
            string adfSeed=Path.Combine(fixtures,"new","Copperzoid.adf");
            var freshFloppy=CopperScreenBundledCopperzoid.PrepareFloppy(adfSeed,fresh);
            Assert.Equal(Hash(adfSeed), Hash(freshFloppy));
            var newDraft=CopperScreenBundledCopperOs.Prepare(CopperScreenLaunchWorkflow.SelectStartChoice(new(),3),fresh);
            Assert.Equal("F07156BC7B07C001A3321F35D61F29DF8B3063A8AE80F9395217476942340FDD",Hash(newDraft.HardDrives.Single().Path));

            var oldFloppy=Path.Combine(existing,"Copperzoid","Copperzoid.adf");
            Directory.CreateDirectory(Path.GetDirectoryName(oldFloppy)!);
            File.Copy(Path.Combine(prior,"Copperzoid.adf"),oldFloppy);
            var oldWorkspace=Path.Combine(existing,"CopperOS","A1200-Desktop");
            Directory.CreateDirectory(oldWorkspace);
            var oldHdf=Path.Combine(oldWorkspace,"CopperOS.hdf");
            File.Copy(Path.Combine(prior,"CopperOS.hdf"),oldHdf);
            var marker=Path.Combine(oldWorkspace,"seed.json");
            var markerText="""{"SeedId":"copperbench-copperzoid-itch-rc2","Bytes":8388608,"Sha256":"aa6f7c315018a4841c0739a7d1f9ece310f3442d4c61bc123ee017f444107f61"}""";
            File.WriteAllText(marker,markerText);
            // Change disposable copies so replacing with either seed would fail.
            foreach(var file in new [] {oldFloppy,oldHdf}){
                using var f=File.OpenWrite(file);f.Position=f.Length-1;f.WriteByte(0x5a);
            }
            var adfHash=Hash(oldFloppy);var hdfHash=Hash(oldHdf);
            Assert.Equal(oldFloppy,CopperScreenBundledCopperzoid.PrepareFloppy(adfSeed,existing));
            var existingDraft=CopperScreenBundledCopperOs.Prepare(CopperScreenLaunchWorkflow.SelectStartChoice(new(),3),existing);
            var resumed=CopperScreenBundledCopperOs.PrepareForLaunch(existingDraft,existing);
            Assert.Equal(oldHdf,resumed.HardDrives.Single().Path);
            Assert.Equal(hdfHash,Hash(oldHdf));
            Assert.Equal(adfHash,Hash(oldFloppy));
            Assert.Equal(markerText, File.ReadAllText(marker));
        } finally {Directory.Delete(root,true);}
    }
    private static string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
}
