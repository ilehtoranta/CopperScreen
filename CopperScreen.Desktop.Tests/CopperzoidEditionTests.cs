using System.Security.Cryptography;
using Avalonia.Controls;
using Avalonia.LogicalTree;
using CopperScreen;

namespace CopperScreen.Tests;

public sealed partial class LaunchWorkflowTests
{
    private static string EditionHash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));

    private void StageOldEditionDisks()
    {
        var fixtures = Environment.GetEnvironmentVariable("CS_IGNITION_MEDIA_TEST")!;
        var floppy = CopperScreenBundledCopperzoid.PersonalFloppyPath(_root);
        var hdf = Path.Combine(_root, "CopperOS", "A1200-Desktop", "CopperOS.hdf");
        Directory.CreateDirectory(Path.GetDirectoryName(floppy)!);
        Directory.CreateDirectory(Path.GetDirectoryName(hdf)!);
        File.Copy(Path.Combine(fixtures, "prior", "Copperzoid.adf"), floppy);
        File.Copy(Path.Combine(fixtures, "prior", "CopperOS.hdf"), hdf);
        File.WriteAllText(Path.Combine(Path.GetDirectoryName(hdf)!, "seed.json"),
            """{"SeedId":"copperbench-copperzoid-itch-rc2","Bytes":8388608,"Sha256":"aa6f7c315018a4841c0739a7d1f9ece310f3442d4c61bc123ee017f444107f61"}""");
        foreach (var path in new[] { floppy, hdf })
        {
            using var stream = File.OpenWrite(path); stream.Position = stream.Length - 1; stream.WriteByte(0x5a);
        }
    }

    [CopperStartFact]
    public void CopperzoidEditionsRetainBothUserDisksAndRememberedDefault()
    {
        StageOldEditionDisks();
        Assert.True(CopperScreenCopperzoidEditions.Available);
        var originalDraft = CopperScreenLaunchWorkflow.SelectStartChoice(new(), 3);
        var defaultDraft = CopperScreenBundledCopperOs.Prepare(originalDraft, _root);
        var recent = new CopperScreenRecentSession(_root);
        recent.RememberConfiguration(defaultDraft, AppContext.BaseDirectory);
        foreach (var m in new [] { CopperScreenMachineModel.Amiga500, CopperScreenMachineModel.Amiga500Ecs, CopperScreenMachineModel.Amiga1200 })
        {
            var original = CopperScreenCopperzoidEditions.Prepare(originalDraft, m, false, _root);
            var prior = m == CopperScreenMachineModel.Amiga1200 ? original.HardDrives.Single().Path : original.DriveDiskPaths[0]!;
            var before = EditionHash(prior);
            var ignition = CopperScreenCopperzoidEditions.Prepare(original, m, true, _root);
            var next = m == CopperScreenMachineModel.Amiga1200 ? ignition.HardDrives.Single().Path : ignition.DriveDiskPaths[0]!;
            Assert.NotEqual(prior, next);
            Assert.Equal(m == CopperScreenMachineModel.Amiga1200
                ? "F07156BC7B07C001A3321F35D61F29DF8B3063A8AE80F9395217476942340FDD"
                : "BC2AD552809EBFC44ACD28FDB03AC52782F2D6E226F23295EA59FBE0F62C9298", EditionHash(next));
            Assert.Equal(before, EditionHash(prior));
            if (m == CopperScreenMachineModel.Amiga1200)
            {
                recent.Save(ignition, 65, false, AppContext.BaseDirectory);
                Assert.Equal(prior, recent.RestoreConfiguration(originalDraft, AppContext.BaseDirectory).HardDrives.Single().Path);
                Assert.Equal(next, recent.LoadMachine(AppContext.BaseDirectory)!.HardDrives.Single().Path);
            }
        }
        Assert.Equal("426C0306B631A253069E0D8A019F73D012CE81238FFB3CDD2762ADC2F52146FD",
            EditionHash(CopperScreenBundledCopperzoid.ClassicDisc!));
    }

    [CopperStartFact]
    public Task ReturningBuyerCanLaunchIgnitionFromEditionPicker() => UiAsync(async () =>
    {
        StageOldEditionDisks();
        var originalHdf = CopperScreenBundledCopperOs.PreviousIgnitionDesktopPath(_root)!;
        var before = EditionHash(originalHdf);
        var window = new MainWindow([], new CopperScreenRecentSession(_root)); window.Show();
        try
        {
            Click(Button(window, "Copperzoid editions."));
            var dialog = Assert.Single(window.OwnedWindows);
            Assert.Equal("Copperzoid editions", dialog.Title);
            Button Find(string label) => dialog.GetLogicalDescendants().OfType<Button>().Single(b => b.Content is string s && s == label);
            var machine = Named<ComboBox>(dialog, "Copperzoid machine");
            machine.SelectedIndex = 3;
            Assert.True(Find("Play original disc").IsEnabled);
            machine.SelectedIndex = 2;
            Assert.True(Find("Play existing disk").IsEnabled);
            Click(Find("Play Ignition"));
            await Until(() => !window.OwnedWindows.Any() && Named<Button>(window, "Pause").IsEnabled);
            var draft = MenuDraft(window);
            Assert.Equal("Copperzoid Ignition", draft.DisplayName);
            Assert.Contains("A1200-Desktop-Ignition", draft.HardDrives.Single().Path);
            Assert.Equal(before, EditionHash(originalHdf));
            Click(Named<Button>(window, "Stop"));
            await Until(() => Button(window, "Copperzoid editions.").IsEffectivelyVisible);
            Click(Button(window, "Copperzoid editions."));
            var priorDialog = Assert.Single(window.OwnedWindows);
            Named<ComboBox>(priorDialog, "Copperzoid machine").SelectedIndex = 2;
            Click(priorDialog.GetLogicalDescendants().OfType<Button>().Single(b => b.Content is "Play existing disk"));
            await Until(() => !window.OwnedWindows.Any() && Named<Button>(window, "Pause").IsEnabled);
            Assert.Equal(originalHdf, MenuDraft(window).HardDrives.Single().Path);
            Click(Named<Button>(window, "Stop"));
            await Until(() => Button(window, "Copperzoid editions.").IsEffectivelyVisible);
            Assert.Equal(before, EditionHash(originalHdf));
        }
        finally { foreach (var dialog in window.OwnedWindows.ToArray()) dialog.Close(); window.Close(); }
    });
}
