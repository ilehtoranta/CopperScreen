using CopperDisk;
using Xunit;

namespace CopperMod.Amiga.Lightweight.Tests;

public sealed class LightweightLongplayStorageTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("CopperLongplayDisk-");
    public void Dispose() => _root.Delete(recursive: true);

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void PrivateBaseRetainsCurrentViewButNeverFollowsLaterGuestWrites(bool generated, bool hasDelta)
    {
        string original = Path.Combine(_root.FullName, "original.hdf");
        string mirrors = Path.Combine(_root.FullName, "private");
        string bases = Path.Combine(_root.FullName, "normal-state-bases");
        var config = new LightweightA500Configuration
        {
            Hardfiles = [new(0, original, createSizeBytes: 1024 * 1024)
                { StateBaseDirectory = generated ? bases : null }]
        };
        byte[] starting;
        using (var live = new LightweightA500Machine(config))
        {
            Disk(live).Write(512, [2]);
            if (hasDelta)
            {
                using var ordinary = new MemoryStream();
                live.SaveState(ordinary);
                Disk(live).Write(512, [3]);
            }
            starting = Capture(live);
            using var state = new MemoryStream(starting);
            using var privateRun = live.CreateLongplayStorageCandidate(state, mirrors, resume: false, CancellationToken.None);
            Assert.Equal(hasDelta, File.Exists(original + ".copper-delta"));
            Assert.Equal(generated && hasDelta, Directory.Exists(bases));
            Assert.Equal(hasDelta ? 3 : 2, Disk(privateRun).ReadBlock(1)[0]);
            Disk(live).Write(512, [4]);
            Disk(privateRun).Write(512, [5]);
            Assert.Equal(4, Disk(live).ReadBlock(1)[0]);
            Assert.Equal(5, Disk(privateRun).ReadBlock(1)[0]);
            using var replaySeed = new MemoryStream(starting);
            using var replay = privateRun.CreateStateCandidate(replaySeed);
            Assert.Equal(hasDelta ? 3 : 2, Disk(replay).ReadBlock(1)[0]);
            Assert.Equal(4, Disk(live).ReadBlock(1)[0]);
            Assert.Equal(5, Disk(privateRun).ReadBlock(1)[0]);
            Assert.False(File.Exists(Path.Combine(mirrors, "unit-0.hdf.copper-delta")));
        }
        using var later = new LightweightA500Machine(config);
        using var saved = new MemoryStream(starting);
        using var resumed = later.CreateLongplayStorageCandidate(saved, mirrors, resume: true, CancellationToken.None);
        Assert.Equal(hasDelta ? 3 : 2, Disk(resumed).ReadBlock(1)[0]);
        Assert.Equal(4, Disk(later).ReadBlock(1)[0]);
    }

    [Fact]
    public void WhdReadOnlyGameAndWritableSaveDrawerRestoreWithoutLiveChanges()
    {
        string media = Path.Combine(_root.FullName, "copy");
        string game = Directory.CreateDirectory(Path.Combine(_root.FullName, "game")).FullName;
        string save = Directory.CreateDirectory(Path.Combine(_root.FullName, "save")).FullName;
        var source = Path.Combine(game, "example");
        var progress = Path.Combine(save, "progress");
        File.WriteAllText(source, "original game");
        File.WriteAllText(progress, "old save");
        var machine = new LightweightA500Machine(new()
        {
            Hardfiles = [new(0, Path.Combine(_root.FullName, "install.hdf"), createSizeBytes: 1 << 20)],
            HostDirectories = [
                new("GAME0", "WHDGame", game, ReadOnly: true),
                new("SAVE0", "WHDSaves", save, ReadOnly: false) { SnapshotOnRestore = true }
            ]
        });
        using (machine)
        {
            byte[] origin = Capture(machine);
            using var first = new MemoryStream(origin);
            using (var branch = machine.CreateLongplayStorageCandidate(first, media, resume: false, CancellationToken.None))
                Assert.Equal(origin, Capture(branch));
            File.WriteAllText(source, "updated game");
            File.WriteAllText(progress, "updated save");
            using var later = new MemoryStream(origin);
            using (var branch = machine.CreateLongplayStorageCandidate(later, media, resume: true, CancellationToken.None))
                Assert.Equal(origin, Capture(branch));
            Assert.Equal("original game", File.ReadAllText(Path.Combine(media, "volume-0", "example")));
            Assert.Equal("updated save", File.ReadAllText(progress));
        }
    }

    private static AmigaHardfile Disk(LightweightA500Machine machine) => machine.HardfileBus!.CopperHdf.Hardfiles[0];

    private static byte[] Capture(LightweightA500Machine machine)
    {
        using var buffer = new MemoryStream();
        machine.SaveLongplayState(buffer);
        return buffer.ToArray();
    }
}
