using System.IO.Compression;
using System.Security.Cryptography;
using Avalonia.Controls;
using Avalonia.LogicalTree;

namespace CopperScreen.Tests;

public sealed class PlaythroughMediaTests
{
    [Fact]
    public void SearchSkipsStalePathsAndResolvesTheMatchingMember()
    {
        var dir = Directory.CreateTempSubdirectory("media-picker-");
        try
        {
            string zip = Path.Combine(dir.FullName, "games.zip");
            string bad = Path.Combine(dir.FullName, "bad.zip");
            File.WriteAllText(bad, "invalid");
            byte[] data = new byte[CopperScreenAdfImage.StandardAdfSize];
            using (var file = ZipFile.Open(zip, ZipArchiveMode.Create))
            {
                using (var stream = file.CreateEntry("wrong.adf").Open()) stream.Write(data);
                data[1] = 31;
                using (var stream = file.CreateEntry("folder/right.adf").Open()) stream.Write(data);
                using (var stream = file.CreateEntry("test.rom").Open()) stream.Write([1, 2, 3]);
            }
            string hash = Convert.ToHexString(SHA256.HashData(data));
            string? found = PlaythroughMedia.Find([null, "missing", bad, zip], hash, false, default);
            Assert.Equal(CopperScreenDiskImageArchive.CreateEntryPath(zip, "folder/right.adf"), found);
            Assert.Equal(data, CopperScreenDiskImageArchive.LoadDiskImage(found!).Data);
            string rom = Convert.ToHexString(SHA256.HashData(new byte[] { 1, 2, 3 }));
            string? firmware = PlaythroughMedia.Find([zip], rom, true, default);
            Assert.NotNull(firmware);
            Assert.Equal(rom, PortablePlaythrough.RomHash(firmware));
            Assert.Null(PlaythroughMedia.Find([zip], rom, false, default));
            var recent = new CopperScreenRecentSession(dir.FullName);
            recent.RememberPlaythrough(new(firmware, found));
            var restored = new CopperScreenRecentSession(dir.FullName);
            Assert.Empty(restored.RecentDisks);
            Assert.Equal(found, PlaythroughMedia.Find(restored.PlaythroughDisks(), hash, false, default));
            Assert.Equal(firmware, PlaythroughMedia.Find(restored.PlaythroughRoms(), rom, true, default));
            File.WriteAllText(zip, "replaced");
            Assert.Null(PlaythroughMedia.Find(restored.PlaythroughRoms(), rom, true, default));
            File.Delete(zip);
            Assert.Null(PlaythroughMedia.Find(restored.PlaythroughDisks(), hash, false, default));
            Assert.Throws<OperationCanceledException>(() => PlaythroughMedia.Find([zip], hash, false, new(true)));
        }
        finally { dir.Delete(true); }
    }
}

public sealed partial class LaunchWorkflowTests
{
    [Theory]
    [InlineData("Rainbow Islands · 28 rounds", "Rainbow Islands")]
    [InlineData("Lotus 2 · 8 courses", "Lotus 2")]
    public Task LongplayMenuOpensSamplePlayer(string command, string game) => UiAsync(async () =>
    {
        var window = new MainWindow([], new CopperScreenRecentSession(_root));
        window.Show();
        try
        {
            Click(CopperPlayUi.Longplay(window, command));
            await Until(() => window.OwnedWindows.Count > 0);
            var dialog = Assert.Single(window.OwnedWindows);
            Assert.Equal(game + " · Playthrough", dialog.Title);
            await Until(() => dialog.GetLogicalDescendants().OfType<Button>().Any(b => Equals(b.Content, "Choose ROM…")));
            Assert.False(CopperPlayUi.Command(dialog, "Stop").IsVisible);
            dialog.Close();
        }
        finally { window.Close(); }
    });

    [Fact]
    public Task PlaythroughPickerRejectsWrongDiskWithoutStarting() => UiAsync(async () =>
    {
        string rom = Path.Combine(_root, "sample.rom");
        Directory.CreateDirectory(_root);
        File.WriteAllBytes(rom, [1, 2, 3]);
        var recent = new CopperScreenRecentSession(_root);
        recent.RememberPlaythrough(new(rom, "missing.adf"));
        string path = Path.Combine(_root, "picker.copperplay");
        var tape = new FeedbackRecording(FeedbackDriver.Forest, new string('A', 64), new byte[2000], new string('B', 64));
        PortablePlaythrough.Create(tape, PortablePlaythrough.RomHash(rom), Enumerable.Range(0, 8).ToArray(), 0).Save(path);
        await CheckPicker(recent, path, false);
    });

#if COPPERPLAY_FEEDBACK
    [AutonomousMediaTests.FloppyFact(AutonomousMediaTests.Rainbow)]
    public Task PlaythroughPickerFindsRainbowWithoutStarting() =>
        MatchedPicker(AutonomousMediaTests.Rainbow, FeedbackDriver.Islands);

    [AutonomousMediaTests.FloppyFact(AutonomousMediaTests.Lotus)]
    public Task PlaythroughPickerFindsLotusWithoutStarting() =>
        MatchedPicker(AutonomousMediaTests.Lotus, FeedbackDriver.Forest);

    private Task MatchedPicker(string media, string edition) => UiAsync(async () =>
    {
        var recent = new CopperScreenRecentSession(_root);
        string rom = Environment.GetEnvironmentVariable(AutonomousMediaTests.Rom)!;
        recent.RememberDisk(Environment.GetEnvironmentVariable(media));
        recent.RememberPlaythrough(new(rom, "missing.adf"));
        await CheckPicker(recent, Environment.GetEnvironmentVariable(media + "_SCRIPT") ??
            CreateScript(), true);

        string CreateScript()
        {
            string path = Path.Combine(_root, "example.copperplay");
            var tape = new FeedbackRecording(edition, new string('A', 64), new byte[2000], new string('B', 64));
            PortablePlaythrough.Create(tape, PortablePlaythrough.RomHash(rom), Enumerable.Range(0, FeedbackDriver.Stages(edition)).ToArray(), 0).Save(path);
            return path;
        }
    });
#endif

    private async Task CheckPicker(CopperScreenRecentSession recent, string path, bool ready)
    {
        var window = new MainWindow([], recent);
        window.Show();
        try
        {
            Click(CopperPlayUi.Longplay(window, "New longplay"));
            var run = Assert.Single(window.OwnedWindows);
            SetLongplayPicker(run, path);
            Click(CopperPlayUi.Command(run, "Open playthrough"));
            await Until(() => run.OwnedWindows.Count > 0);
            var dialog = Assert.Single(run.OwnedWindows);
            Button Action(string label) => CopperPlayUi.Command(dialog, label);
            await Until(() => dialog.GetLogicalDescendants().OfType<Button>().Any(b => Equals(b.Content, "Change ROM…")));
            Assert.Equal(ready, Action("Play").IsEnabled);
            Assert.Equal(ready, Action("Verify replay").IsEnabled);
            Assert.Equal(ready, Action("Export video").IsEnabled);
            Assert.False(Action("Stop").IsVisible);
            if (!ready)
            {
                SetLongplayPicker(dialog, path);
                Click(Action("Choose disk…"));
                await Until(() => dialog.GetLogicalDescendants().OfType<TextBlock>().Any(t => t.Text?.Contains("No matching game disk") == true));
                Assert.False(Action("Play").IsEnabled);
            }
            dialog.Close();
            await Until(() => CopperPlayUi.Command(run, "Close").IsEnabled);
            run.Close();
        }
        finally { window.Close(); }
    }
}
