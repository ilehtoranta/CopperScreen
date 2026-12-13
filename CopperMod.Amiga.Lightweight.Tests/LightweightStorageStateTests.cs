using Copper68k;
using CopperDisk;
using Xunit;

namespace CopperMod.Amiga.Lightweight.Tests;

public sealed class LightweightStorageStateTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("CopperStorageTests-");
    private string DiskPath => Path.Combine(_root.FullName, "game.hdf");
    public void Dispose() => _root.Delete(true);

    private byte[] ReadBase()
    {
        using var file = new FileStream(DiskPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        var bytes = new byte[file.Length];
        file.ReadExactly(bytes);
        return bytes;
    }

    private static byte[] Capture(LightweightA500Machine machine)
    {
        using var buffer = new MemoryStream();
        machine.SaveState(buffer);
        return buffer.ToArray();
    }

    private static LightweightA500Machine Load(LightweightA500Machine machine, byte[] snapshot)
    {
        using var buffer = new MemoryStream(snapshot);
        return machine.CreateStateCandidate(buffer);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ExternalSharedFolderEditOrDeletionRejectsLoadWithoutTouchingLiveFiles(bool delete)
    {
        var path = Path.Combine(_root.FullName, "note");
        File.WriteAllText(path, "old");
        var config = new LightweightA500Configuration
        {
            HostDirectories = [new("SHARED", "Documents", _root.FullName, ReadOnly: false)]
        };
        using var machine = new LightweightA500Machine(config);
        var original = Capture(machine);
        if (delete) File.Delete(path);
        else File.WriteAllText(path, "new");
        var current = Capture(machine);
        var failure = Assert.Throws<InvalidDataException>(() => Load(machine, original));
        Assert.Contains(_root.FullName, failure.Message);
        Assert.Equal(current, Capture(machine));
        if (delete) Assert.False(File.Exists(path));
        else Assert.Equal("new", File.ReadAllText(path));
        machine.ExecuteFrame();
        Assert.Equal(1, machine.CompletedFrames);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void GuestVisibleDateChangeInSharedFolderRejectsLoad(bool drawer, bool root)
    {
        var path = root ? _root.FullName : Path.Combine(_root.FullName, "entry");
        if (drawer) Directory.CreateDirectory(path);
        else File.WriteAllText(path, "same bytes");
        void SetDate(DateTime value)
        {
            if (drawer) Directory.SetLastWriteTimeUtc(path, value);
            else File.SetLastWriteTimeUtc(path, value);
        }
        var instant = new DateTime(1994, 3, 5, 6, 30, 0, DateTimeKind.Utc);
        SetDate(instant);
        var config = new LightweightA500Configuration
        {
            HostDirectories = [new("SHARED", "Documents", _root.FullName, ReadOnly: true)]
        };
        using var machine = new LightweightA500Machine(config);
        var original = Capture(machine);
        SetDate(instant.AddMinutes(2));
        var error = Assert.Throws<InvalidDataException>(() => Load(machine, original));
        Assert.Contains(_root.FullName, error.Message);
        Assert.Equal(instant.AddMinutes(2), drawer ? Directory.GetLastWriteTimeUtc(path) : File.GetLastWriteTimeUtc(path));
        SetDate(instant);
        using var valid = Load(machine, original);
        Assert.Equal(original, Capture(valid));
    }

    [Fact]
    public void PrivateVolumeRestoresItsOriginalRootDateWithoutTouchingTheLiveDrawer()
    {
        var instant = new DateTime(1994, 3, 5, 6, 30, 0, DateTimeKind.Utc);
        using var machine = new LightweightA500Machine(new()
        {
            HostDirectories = [new("SAVE0", "WHDSaves", _root.FullName, ReadOnly: false) { SnapshotOnRestore = true }]
        });
        Directory.SetLastWriteTimeUtc(_root.FullName, instant);
        var original = Capture(machine);
        Directory.SetLastWriteTimeUtc(_root.FullName, instant.AddDays(1));
        Assert.False(original.AsSpan().SequenceEqual(Capture(machine)));
        using var earlier = Load(machine, original);
        Assert.Equal(original, Capture(earlier));
        Assert.Equal(instant.AddDays(1), Directory.GetLastWriteTimeUtc(_root.FullName));
    }

    [Fact]
    public void PrivateSaveDrawerPreservesContentsAndNewerProgressAcrossCloseAndReopen()
    {
        var drawer = Directory.CreateDirectory(Path.Combine(_root.FullName, "Game"));
        var path = Path.Combine(drawer.FullName, "progress");
        var config = new LightweightA500Configuration
        {
            HostDirectories = [new("SAVE0", "WHDSaves", _root.FullName, ReadOnly: false) { SnapshotOnRestore = true }]
        };
        byte[] two, three;
        using (var machine = new LightweightA500Machine(config))
        {
            File.WriteAllText(path, "level two");
            two = Capture(machine);
            File.WriteAllText(path, "level three");
            three = Capture(machine);
            Assert.False(two.AsSpan().SequenceEqual(three));
        }
        using (var fresh = new LightweightA500Machine(config))
        {
            using var earlier = Load(fresh, two);
            Assert.Equal(two, Capture(earlier));
            using var later = Load(earlier, three);
            Assert.Equal(three, Capture(later));
            Assert.Equal(two, Capture(earlier));
            Assert.Equal(three, Capture(fresh));
        }
        Assert.Equal("level three", File.ReadAllText(path));
    }

    [Fact]
    public void GeneratedGameDiskRestoresAgainstPrivateBaseWhileShutdownExportSeesNewerProgress()
    {
        var bases = Path.Combine(_root.FullName, "private-bases");
        LightweightA500Configuration Config(string name, int capacity) => new()
        {
            Hardfiles = [new(0, Path.Combine(_root.FullName, name), createSizeBytes: capacity)
                { StateBaseDirectory = bases }]
        };
        static AmigaHardfile Disk(LightweightA500Machine m) => m.HardfileBus!.CopperHdf.Hardfiles[0];
        static byte Level(LightweightA500Machine m) => Disk(m).ReadBlock(28)[0];
        var first = Config("one.hdf", 1024 * 1024);
        byte[] two, three;
        using (var live = new LightweightA500Machine(first))
        {
            Disk(live).Write(28 * 512, [2]);
            two = Capture(live);
            Disk(live).Write(28 * 512, [3]);
            three = Capture(live);
            using var restored = Load(live, two);
            Disk(restored).Write(28 * 512, [4]);
            Assert.Equal(4, Level(restored));
            Assert.Equal(3, Level(live));
        }
        Assert.Single(Directory.GetFiles(bases));
        using (var export = AmigaHardfileImage.OpenRead(first.Hardfiles[0].Path))
        {
            export.Position = 28 * 512;
            Assert.Equal(3, export.ReadByte());
        }
        using var recreated = new LightweightA500Machine(Config("two.hdf", 2 * 1024 * 1024));
        Disk(recreated).Write(28 * 512, [5]);
        using (var restored = Load(recreated, two))
        {
            Assert.Equal(2, Level(restored));
            Assert.Equal(1024 * 1024, Disk(restored).Length);
            using var later = Load(restored, three);
            Assert.Equal(3, Level(later));
            Assert.Equal(5, Level(recreated));
        }
        File.Delete(Directory.GetFiles(bases).Single());
        Assert.Throws<InvalidDataException>(() => Load(recreated, two));
        Assert.Equal(5, Level(recreated));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ResetKeepsPrivateWritesButAReplacementMachineUsesOnlyLiveStorage(bool generated)
    {
        var config = new LightweightA500Configuration
        {
            Hardfiles = [new(0, DiskPath, createSizeBytes: 2 * 1024 * 1024)
                { StateBaseDirectory = generated ? Path.Combine(_root.FullName, "bases") : null }]
        };
        static AmigaHardfile Disk(LightweightA500Machine m) => m.HardfileBus!.CopperHdf.Hardfiles[0];
        static byte Level(LightweightA500Machine m) => Disk(m).ReadBlock(28)[0];
        using var machine = new LightweightA500Machine(config);
        Disk(machine).Write(28 * 512, [2]);
        var old = Capture(machine);
        Disk(machine).Write(28 * 512, [3]);
        using var restored = Load(machine, old);
        Disk(restored).Write(28 * 512, [4]);
        restored.Reset();
        Assert.Equal(4, Level(restored));
        using var replacement = restored.CreateRestartCandidate(config);
        Assert.Equal(3, Level(replacement));
        Disk(replacement).Write(28 * 512, [5]);
        Assert.Equal(4, Level(restored));
        Assert.Equal(5, Level(machine));
        using var again = Load(restored, old);
        Assert.Equal(2, Level(again));
    }

    [Fact]
    public void EarlierDiskStateForksPrivatelyAndLaterProgressSurvivesProcessRestart()
    {
        var config = new LightweightA500Configuration
        {
            Hardfiles = [new(0, DiskPath, createSizeBytes: 2 * 1024 * 1024)]
        };
        static AmigaHardfile Disk(LightweightA500Machine m) => m.HardfileBus!.CopperHdf.Hardfiles[0];
        static byte[] Read(LightweightA500Machine m)
        {
            var bytes = new byte[4];
            Disk(m).Read(512 * 32 - 2, bytes);
            return bytes;
        }
        byte[] two, three, fork;
        using (var live = new LightweightA500Machine(config))
        {
            Disk(live).Write(512 * 32 - 2, [2, 2, 2, 2]);
            two = Capture(live);
            Assert.Null(Disk(live).RawTransferStream);
            Disk(live).Write(512 * 32 - 2, [3, 3, 3, 3]);
            three = Capture(live);
            using var restored = Load(live, two);
            Assert.Equal(new byte[] { 2, 2, 2, 2 }, Read(restored));
            Disk(restored).Write(512 * 32 - 1, [9, 9]);
            fork = Capture(restored);
            Assert.Equal(new byte[] { 2, 9, 9, 2 }, Read(restored));
            Assert.Equal(new byte[] { 3, 3, 3, 3 }, Read(live));
        }
        Assert.Equal(2, ReadBase()[512 * 32]);
        using (var fresh = new LightweightA500Machine(config))
        {
            Assert.Equal(new byte[] { 3, 3, 3, 3 }, Read(fresh));
            using var earlier = Load(fresh, two);
            using var later = Load(fresh, three);
            using var independent = Load(fresh, fork);
            Assert.Equal(new byte[] { 2, 2, 2, 2 }, Read(earlier));
            Assert.Equal(new byte[] { 3, 3, 3, 3 }, Read(later));
            Assert.Equal(new byte[] { 2, 9, 9, 2 }, Read(independent));
        }
        using (var stream = File.OpenWrite(DiskPath)) stream.WriteByte(42);
        Assert.Throws<InvalidDataException>(() => new LightweightA500Machine(config));
    }

    [Fact]
    public void RepeatedSaveValidatesOrRecreatesTheGeneratedBootDiskBase()
    {
        var bases = Path.Combine(_root.FullName, "managed");
        var config = new LightweightA500Configuration
        {
            Hardfiles = [new(0, DiskPath, createSizeBytes: 1024 * 1024) { StateBaseDirectory = bases }]
        };
        using var live = new LightweightA500Machine(config);
        var disk = live.HardfileBus!.CopperHdf.Hardfiles[0];
        disk.Write(512, [2]);
        var old = Capture(live);
        var basis = Assert.Single(Directory.GetFiles(bases));
        disk.Write(512, [3]);
        File.WriteAllBytes(basis, [4, 5, 6]);
        Assert.Throws<InvalidDataException>(() => Capture(live));
        Assert.Equal(3, disk.ReadBlock(1)[0]);
        Assert.Equal(new byte[] { 4, 5, 6 }, File.ReadAllBytes(basis));
        File.Delete(basis);
        var newer = Capture(live);
        Assert.True(File.Exists(basis));
        using var two = Load(live, old);
        using var three = Load(live, newer);
        Assert.Equal(2, two.HardfileBus!.CopperHdf.Hardfiles[0].ReadBlock(1)[0]);
        Assert.Equal(3, three.HardfileBus!.CopperHdf.Hardfiles[0].ReadBlock(1)[0]);
        Assert.Single(Directory.GetFiles(bases));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void RestoreReopensOnlyTheCurrentlyInsertedHardfileEvenWhenEjected(bool ejected)
    {
        var config = new LightweightA500Configuration
        {
            Hardfiles = [new(0, DiskPath, createSizeBytes: 2 * 1024 * 1024)]
        };
        var alternate = Path.Combine(_root.FullName, "alternate.hdf");
        using var machine = new LightweightA500Machine(config);
        machine.InsertHardfileMedia(new(0, alternate, createSizeBytes: 1024 * 1024));
        File.Delete(DiskPath);
        var disk = machine.HardfileBus!.CopperHdf.Hardfiles[0];
        disk.Write(512, [2]);
        if (ejected) machine.EjectHardfileMedia(0);
        var previous = Capture(machine);
        disk.Write(512, [3]);
        using var older = Load(machine, previous);
        Assert.False(File.Exists(DiskPath));
        Assert.Equal(!ejected, older.HardfileBus!.CopperHdf.MediaPresent(0));
        Assert.Equal(machine.HardfileBus.CopperHdf.ChangeCount(0), older.HardfileBus.CopperHdf.ChangeCount(0));
        if (ejected) older.InsertHardfileMedia(new(0, alternate));
        Assert.Equal(2, older.HardfileBus.CopperHdf.Hardfiles[0].ReadBlock(1)[0]);
        Assert.Equal(3, disk.ReadBlock(1)[0]);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void RestoredHotSwapsNeverPublishToEitherDiskAndRetainEachPrivateView(bool journal)
    {
        var other = Path.Combine(_root.FullName, "other.hdf");
        var secondary = new LightweightA500Configuration
        {
            Hardfiles = [new(0, other, createSizeBytes: 1024 * 1024)]
        };
        static AmigaHardfile Disk(LightweightA500Machine m) => m.HardfileBus!.CopperHdf.Hardfiles[0];
        using (var seed = new LightweightA500Machine(secondary))
        {
            if (journal) _ = Capture(seed);
            Disk(seed).Write(512, [7]);
        }
        var config = new LightweightA500Configuration
        {
            Hardfiles = [new(0, DiskPath, createSizeBytes: 1024 * 1024)]
        };
        using (var machine = new LightweightA500Machine(config))
        {
            Disk(machine).Write(512, [2]);
            var state = Capture(machine);
            Disk(machine).Write(512, [3]);
            using var branch = Load(machine, state);
            machine.Dispose();
            Disk(branch).Write(512, [4]);
            branch.InsertHardfileMedia(new(0, other));
            Assert.Equal(7, Disk(branch).ReadBlock(1)[0]);
            Disk(branch).Write(513, [8]);
            branch.InsertHardfileMedia(new(0, DiskPath));
            using (var actual = new LightweightA500Machine(secondary with { Hardfiles = [new(0, other, readOnly: true)] }))
                Assert.Equal(0, Disk(actual).ReadBlock(1)[1]);
            Assert.Equal(4, Disk(branch).ReadBlock(1)[0]);
            branch.InsertHardfileMedia(new(0, other));
            Assert.Equal(8, Disk(branch).ReadBlock(1)[1]);
            var fork = Capture(branch);
            using var resumed = Load(branch, fork);
            Assert.Equal(7, Disk(resumed).ReadBlock(1)[0]);
            Assert.Equal(8, Disk(resumed).ReadBlock(1)[1]);
            resumed.InsertHardfileMedia(new(0, DiskPath));
            Assert.Equal(4, Disk(resumed).ReadBlock(1)[0]);
        }
        using var freshA = new LightweightA500Machine(config);
        using var freshB = new LightweightA500Machine(secondary);
        Assert.Equal(3, Disk(freshA).ReadBlock(1)[0]);
        Assert.Equal(7, Disk(freshB).ReadBlock(1)[0]);
        Assert.Equal(0, Disk(freshB).ReadBlock(1)[1]);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SubsequentLiveWritesToNewMediaPreserveThePrivateGenerationAcrossRestarts(bool ejected)
    {
        static AmigaHardfile Disk(LightweightA500Machine m) => m.HardfileBus!.CopperHdf.Hardfiles[0];
        var boot = new LightweightA500Configuration
        {
            Hardfiles = [new(0, DiskPath, createSizeBytes: 1024 * 1024)]
        };
        var other = Path.Combine(_root.FullName, "other.hdf");
        File.WriteAllBytes(other, new byte[1024 * 1024]);
        var swapped = boot with { Hardfiles = [new(0, other)] };
        byte[] fork;
        using (var live = new LightweightA500Machine(boot))
        using (var branch = Load(live, Capture(live)))
        {
            live.Dispose();
            branch.InsertHardfileMedia(new(0, other));
            Disk(branch).Write(512, [4]);
            if (ejected) branch.InsertHardfileMedia(new(0, DiskPath));
            fork = Capture(branch);
            using var fresh = branch.CreateRestartCandidate(swapped);
            Assert.Equal(0, Disk(fresh).ReadBlock(1)[0]);
            Disk(fresh).Write(512, [7]);
        }
        using var current = new LightweightA500Machine(ejected ? boot : swapped);
        using var old = Load(current, fork);
        if (ejected) old.InsertHardfileMedia(new(0, other));
        Assert.Equal(4, Disk(old).ReadBlock(1)[0]);
        old.Dispose();
        if (ejected) current.InsertHardfileMedia(new(0, other));
        Assert.Equal(7, Disk(current).ReadBlock(1)[0]);
    }

    [Fact]
    public void FailedReinsertionOfAnEditedBaseKeepsTheDriveAndPrivateChangesIntact()
    {
        static AmigaHardfile Disk(LightweightA500Machine m) => m.HardfileBus!.CopperHdf.Hardfiles[0];
        var boot = new LightweightA500Configuration
        {
            Hardfiles = [new(0, DiskPath, createSizeBytes: 1024 * 1024)]
        };
        var other = Path.Combine(_root.FullName, "other.hdf");
        var data = new byte[1024 * 1024];
        File.WriteAllBytes(other, data);
        using var live = new LightweightA500Machine(boot);
        using var branch = Load(live, Capture(live));
        live.Dispose();
        branch.InsertHardfileMedia(new(0, other));
        Disk(branch).Write(512, [4]);
        branch.InsertHardfileMedia(new(0, DiskPath));
        Disk(branch).Write(512, [5]);
        var changes = branch.HardfileBus!.CopperHdf.ChangeCount(0);
        var original = Disk(branch);
        using (var writer = File.OpenWrite(other)) writer.WriteByte(9);
        Assert.Throws<InvalidDataException>(() => branch.InsertHardfileMedia(new(0, other)));
        File.Delete(other);
        Assert.Throws<FileNotFoundException>(() => branch.InsertHardfileMedia(new(0, other, createSizeBytes: data.Length)));
        Assert.False(File.Exists(other));
        Assert.Same(original, Disk(branch));
        Assert.True(branch.HardfileBus.CopperHdf.MediaPresent(0));
        Assert.Equal(changes, branch.HardfileBus.CopperHdf.ChangeCount(0));
        Assert.Equal(5, Disk(branch).ReadBlock(1)[0]);
        File.WriteAllBytes(other, data);
        branch.InsertHardfileMedia(new(0, other));
        Assert.Equal(4, Disk(branch).ReadBlock(1)[0]);
    }

    [Fact]
    public void RemountingReadOnlyMediaWritableInARestoredMachineIsPrivate()
    {
        File.WriteAllBytes(DiskPath, new byte[1024 * 1024]);
        var config = new LightweightA500Configuration { Hardfiles = [new(0, DiskPath, readOnly: true)] };
        using (var machine = new LightweightA500Machine(config))
        using (var older = Load(machine, Capture(machine)))
        {
            older.InsertHardfileMedia(new(0, DiskPath));
            older.HardfileBus!.CopperHdf.Hardfiles[0].Write(512, [5]);
            older.FlushPersistentStorage();
            Assert.Equal(5, older.HardfileBus.CopperHdf.Hardfiles[0].ReadBlock(1)[0]);
        }
        Assert.Equal(0, File.ReadAllBytes(DiskPath)[512]);
    }

    [Fact]
    public void RestoringAMountedRdbWhileItsLivePartitionTableIsBeingRewrittenKeepsTheOldTable()
    {
        var bytes = new byte[1024 * 1024];
        CopperHdfControllerTests.CreateRdb(uint.MaxValue).CopyTo(bytes, 0);
        File.WriteAllBytes(DiskPath, bytes);
        var config = new LightweightA500Configuration
        {
            Hardfiles = [new(0, DiskPath, mountMode: AmigaHardfileMountMode.RigidDiskBlock)]
        };
        using var machine = new LightweightA500Machine(config);
        var disk = machine.HardfileBus!.CopperHdf.Hardfiles[0];
        var old = Capture(machine);
        disk.Write(0, new byte[512]);
        Assert.False(disk.HasRigidDiskBlock);
        Assert.Throws<InvalidDataException>(() => machine.CreateRestartCandidate(config));
        using var older = Load(machine, old);
        Assert.True(older.HardfileBus!.CopperHdf.Hardfiles[0].HasRigidDiskBlock);
        Assert.False(disk.HasRigidDiskBlock);
    }

    [Fact]
    public void RewritingTheSameSectorsCompactsAtLastCloseAndRetainsHistoricalSlots()
    {
        var config = new LightweightA500Configuration
        {
            Hardfiles = [new(0, DiskPath, createSizeBytes: 2 * 1024 * 1024)]
        };
        var journal = DiskPath + ".copper-delta";
        static AmigaHardfile Disk(LightweightA500Machine m) => m.HardfileBus!.CopperHdf.Hardfiles[0];
        byte[] checkpoint;
        using (var live = new LightweightA500Machine(config))
        {
            _ = Capture(live);
            Disk(live).Write(512 * 32 - 2, [1, 2, 3, 4]);
            checkpoint = Capture(live);
            var pair = new byte[4];
            for (var n = 0; n < 3000; n++)
            {
                System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(pair, n);
                Disk(live).Write(512 * 32 - 2, pair);
            }
            Disk(live).Flush();
            using (var candidate = live.CreateRestartCandidate(config)) Assert.Equal(0xB7, Disk(candidate).ReadBlock(32)[1]);
            Assert.True(new FileInfo(journal).Length > 3_000_000);
        }
        Assert.True(new FileInfo(journal).Length < 2048);
        Assert.Empty(Directory.GetFiles(_root.FullName, "*.tmp"));
        using var fresh = new LightweightA500Machine(config);
        var bytes = new byte[4];
        Disk(fresh).Read(512 * 32 - 2, bytes);
        Assert.Equal(2999, System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(bytes));
        using var old = Load(fresh, checkpoint);
        Disk(old).Read(512 * 32 - 2, bytes);
        Assert.Equal(new byte[] { 1, 2, 3, 4 }, bytes);
    }

    [Fact]
    public void FailedSaveLeavesLiveBackingAndCurrentDiskUntouched()
    {
        var config = new LightweightA500Configuration
        {
            Hardfiles = [new(0, DiskPath, createSizeBytes: 2 * 1024 * 1024)]
        };
        using var live = new LightweightA500Machine(config);
        var disk = live.HardfileBus!.CopperHdf.Hardfiles[0];
        disk.Write(512, [2]);
        using var shortStream = new MemoryStream(new byte[24], writable: true);
        Assert.Throws<NotSupportedException>(() => live.SaveState(shortStream));
        Assert.False(File.Exists(DiskPath + ".copper-delta"));
        disk.Write(512, [3]);
        disk.Flush();
        Assert.Equal(3, ReadBase()[512]);
    }

    [Fact]
    public void A600IdeResumesHalfWrittenSectorAndKeepsTheNewerBranchOnReopen()
    {
        var config = LightweightA500Configuration.CreateA600(ideMaster:
            new(new(0, DiskPath, createSizeBytes: 1024 * 1024) { ExposeBootNode = false }));
        const M68kBusAccessKind read = M68kBusAccessKind.CpuDataRead, write = M68kBusAccessKind.CpuDataWrite;

        static void Wait(LightweightA500Machine m)
        {
            var cycle = m.Cycle;
            for (var i = 0; i < 16 && (m.ReadByte(0xda3018, ref cycle, read) & 0x80) != 0; i++)
            {
                Assert.NotEqual(long.MaxValue, m.NextStorageCycle);
                m.AdvanceHardwareTo(m.NextStorageCycle);
            }
        }
        static void Issue(LightweightA500Machine m, byte command)
        {
            var cycle = m.Cycle;
            void W(uint addr, byte value) => m.WriteByte(addr, value, ref cycle, write);
            W(0xda2018, 0xe0); W(0xda2008, 1); W(0xda200c, 20); W(0xda2010, 0); W(0xda2014, 0);
            W(0xda201c, command);
            Wait(m);
        }
        static void Words(LightweightA500Machine m, ushort word)
        {
            var cycle = m.Cycle;
            for (var i = 0; i < 128; i++) m.WriteWord(0xda2000, word, ref cycle, write);
        }
        static void Verify(LightweightA500Machine m, ushort second)
        {
            Wait(m);
            Issue(m, 0x20);
            var cycle = m.Cycle;
            for (var i = 0; i < 256; i++)
                Assert.Equal(i < 128 ? (ushort)2 : second, m.ReadWord(0xda2000, ref cycle, read));
        }
        byte[] checkpoint;
        using (var live = new LightweightA500Machine(config))
        {
            Issue(live, 0x30);
            Words(live, 2);
            checkpoint = Capture(live);
            Words(live, 3);
            Verify(live, 3);
            using var restored = Load(live, checkpoint);
            Words(restored, 4);
            Verify(restored, 4);
            restored.Reset();
            Verify(restored, 4);
            using var replacement = restored.CreateRestartCandidate(config);
            Verify(replacement, 3);
        }
        using var reopened = new LightweightA500Machine(config);
        Verify(reopened, 3);
        using var earlier = Load(reopened, checkpoint);
        Words(earlier, 5);
        Verify(earlier, 5);
        Assert.True(ReadBase().AsSpan(20 * 512, 512).IndexOfAnyExcept((byte)0) < 0);
    }
}
