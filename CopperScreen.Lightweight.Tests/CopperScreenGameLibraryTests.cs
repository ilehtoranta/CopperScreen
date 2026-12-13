using System.Buffers.Binary;
using System.IO.Compression;
using CopperMod.Amiga.Lightweight;

namespace CopperScreen.Lightweight.Tests;

public sealed class CopperScreenGameLibraryTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("CopperScreen-Library-");

    private string Fixture(string relative, byte[]? content = null)
    {
        var path = Path.GetFullPath(relative, _root.FullName);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, content ?? new byte[901120]);
        return path;
    }

    private static CopperScreenSettingsDraft Initial() =>
        CopperScreenSettingsDraft.FromStartupOptions(CopperScreenStartupOptions.Parse([], AppContext.BaseDirectory));

    [Fact]
    public void LooseAndZippedSetsShareAnOrderAndAmbiguousNamesKeepTheirDropOrder()
    {
        var one = Fixture("Sleep (Disk 1 of 2).adf");
        var two = Fixture("Sleep (Disk 2 of 2).adf");
        var set = CopperScreenLaunchMedia.Inspect([two, one]);
        Assert.Equal([one, two], set.Items);
        Assert.False(set.NeedsOrdering);
        Assert.Equal(two, set.Adjacent(one, 1));
        Assert.Equal(one, set.Adjacent(two, -1));
        Assert.Null(set.Adjacent(two, 1));
        var loose = CopperScreenLaunchMedia.Inspect([Fixture("Boot.adf"), Fixture("Another.adf")]);
        Assert.True(loose.NeedsOrdering);
        Assert.EndsWith("Boot.adf", loose.Items[0]);
        var file = Path.Combine(_root.FullName, "packed.zip");
        using (var zip = ZipFile.Open(file, ZipArchiveMode.Create))
            foreach (var path in new[] { two, one }) zip.CreateEntryFromFile(path, "folder/" + Path.GetFileName(path));
        var packed = CopperScreenLaunchMedia.Inspect([file]);
        Assert.Equal("Sleep (Disk 1 of 2).adf", CopperScreenDiskImageArchive.GetDisplayName(packed.Items[0]));
        Assert.All(packed.Items, item => Assert.True(CopperScreenDiskImageArchive.DiskPathExists(item)));
        Assert.Equal(CopperScreenLaunchKind.CompactDisc, CopperScreenLaunchMedia.Inspect([Fixture("disc.iso")]).Kind);
        Assert.Equal(CopperScreenLaunchKind.WhdLoad, CopperScreenLaunchMedia.Inspect([Fixture("game.lha")]).Kind);
        Assert.Equal(CopperScreenLaunchKind.WhdLoad, CopperScreenLaunchMedia.Inspect([Fixture("game.slave")]).Kind);
        Assert.Throws<InvalidDataException>(() => CopperScreenLaunchMedia.Inspect([two, Fixture("disc.cue")]));
    }

    [Fact]
    public void ArchivedDiscNamesIncludeTheTitleAndTheSelectedMember()
    {
        CopperScreenGameEntry Archive(string name, bool several)
        {
            var path = Path.Combine(_root.FullName, name + ".zip");
            using (var file = ZipFile.Open(path, ZipArchiveMode.Create))
            {
                file.CreateEntry("edition1/data.cue");
                file.CreateEntry("edition1/data.iso");
                if (several) file.CreateEntry("edition2/data.cue");
            }
            var media = CopperScreenLaunchMedia.Inspect([path]);
            if (several)
            {
                Assert.True(media.NeedsOrdering);
                Assert.Throws<InvalidDataException>(() => CopperScreenCd32Launch.DiscReference(path));
            }
            else Assert.Equal(Assert.Single(media.Items), CopperScreenCd32Launch.DiscReference(path));
            return new(media.Items[0], media);
        }
        var a = Archive("Game 1", false);
        var b = Archive("Game 2", false);
        Assert.NotEqual(a.ToString(), b.ToString());
        Assert.Contains("Game 1", a.ToString());
        Assert.Contains("data.cue", a.ToString());
        var multi = Archive("Game 3", true);
        var entries = multi.Media.Items;
        var choices = entries.Select(e => new CopperScreenGameEntry(e, new(CopperScreenLaunchKind.CompactDisc, [e])).ToString()).ToArray();
        Assert.Equal(2, choices.Distinct().Count());
        Assert.Contains("edition2", choices[1]);
    }

    [Fact]
    public void RestartRestoresIndependentRomInputAndDiskOrderWithoutOverwritingManualProfile()
    {
        var source = Fixture("disk.adf");
        var swap = Fixture("second.adf");
        var game = new CopperScreenGameEntry(source, new(CopperScreenLaunchKind.Floppy, [source, swap]));
        var rom = Fixture("a500.rom", []);
        var draft = CopperScreenMachinePresets.Apply(Initial(), CopperScreenMachineModel.Amiga500);
        draft.DriveDiskPaths[0] = source;
        draft.DriveWriteProtected[0] = true;
        draft.KickstartSource = CopperScreenKickstartSource.KickstartRom;
        draft.KickstartRomPath = rom;
        draft.SourcePath = Fixture("manual.json", "{}"u8.ToArray());
        var library = new CopperScreenGameLibrary(_root.FullName);
        library.Remember(game, draft);
        var other = CopperScreenMachinePresets.Apply(draft, CopperScreenMachineModel.Amiga1200);
        other.DriveDiskPaths[0] = swap;
        other.RomVersion = KickstartVersion.Kickstart31;
        other.KickstartRomPath = Fixture("a1200.rom", []);
        other.Input = other.Input.WithPortAssignment(2, "wasd-joystick");
        library.Remember(new(swap, new(CopperScreenLaunchKind.Floppy, [swap])), other);

        var reopened = new CopperScreenGameLibrary(_root.FullName);
        var first = reopened.Find(source)!.Value;
        var second = reopened.Find(swap)!.Value;
        Assert.Equal(2, reopened.Recent().Count());
        Assert.Equal(rom, first.Settings.KickstartRomPath);
        Assert.True(first.Settings.DriveWriteProtected[0]);
        Assert.Equal([source, swap], first.Entry.Media.Items);
        Assert.Equal(other.KickstartRomPath, second.Settings.KickstartRomPath);
        Assert.Equal(CopperScreenMachineModel.Amiga1200, CopperScreenMachinePresets.Identify(second.Settings));
        Assert.Equal("wasd-joystick", second.Settings.Input.Port2ProfileId);
        Assert.Equal("{}", File.ReadAllText(draft.SourcePath));
        File.Delete(swap);
        Assert.Throws<FileNotFoundException>(() => CopperScreenLaunchMedia.Inspect(first.Entry.Media.Items));
        Assert.Equal(2, reopened.Recent().Count());
    }

    [Fact]
    public void SetsSharingABootDiskKeepTheirProfilesWhenReorderedOrReopenedAfterOtherGames()
    {
        var boot = Fixture("boot.adf");
        var dataA = Fixture("one.adf");
        var dataB = Fixture("two.adf");
        var library = new CopperScreenGameLibrary(_root.FullName);
        var draft = Initial();
        draft.DriveDiskPaths[0] = boot;
        var firstInput = draft.Input.WithPortAssignment(2, "wasd-joystick");
        draft.Input = firstInput;
        library.Remember(new(boot, new(CopperScreenLaunchKind.Floppy, [boot, dataA])), draft);
        draft.Input = draft.Input.WithPortAssignment(2, "numpad-joystick");
        library.Remember(new(boot, new(CopperScreenLaunchKind.Floppy, [boot, dataB])), draft);
        library = new CopperScreenGameLibrary(_root.FullName);
        Assert.Equal(2, library.Recent().Count());
        Assert.Equal(2, library.Recent().Select(entry => entry.ToString()).Distinct().Count());
        Assert.Null(library.Find(boot));
        Assert.Equal("wasd-joystick", library.FindFloppySet([dataA, boot])!.Value.Settings.Input.Port2ProfileId);
        Assert.Equal("numpad-joystick", library.FindFloppySet([boot, dataB])!.Value.Settings.Input.Port2ProfileId);

        library.Remember(new(boot, new(CopperScreenLaunchKind.Floppy, [boot])), draft);
        Assert.Single(library.Find(boot)!.Value.Entry.Media.Items);
        Assert.Equal(3, library.Recent().Count());
        for (var i = 0; i < 21; i++)
        {
            var disk = Fixture($"another-{i}.adf", []);
            library.Remember(new(disk, new(CopperScreenLaunchKind.Floppy, [disk])), draft);
        }
        Assert.Equal(20, library.Recent().Count());
        Assert.Equal("wasd-joystick", library.FindFloppySet([boot, dataA])!.Value.Settings.Input.Port2ProfileId);
        Assert.Equal("numpad-joystick", library.FindFloppySet([dataB, boot])!.Value.Settings.Input.Port2ProfileId);
        Assert.Null(library.FindFloppySet([boot, dataA, dataA]));
    }

    [Fact]
    public void RelocatedSetKeepsItsProfileWhenReopenedByTheNewPaths()
    {
        var renamed = Fixture("Moved/new.adf");
        var data = Fixture("Moved/data.adf");
        var library = new CopperScreenGameLibrary(_root.FullName);
        var original = Path.Combine(_root.FullName, "old.adf");
        var draft = Initial();
        draft.DriveDiskPaths[0] = renamed;
        draft.Input = draft.Input.WithPortAssignment(2, "wasd-joystick");
        library.Remember(new(original, new(CopperScreenLaunchKind.Floppy, [renamed, data])), draft);

        var reopened = new CopperScreenGameLibrary(_root.FullName);
        var loaded = reopened.FindFloppySet([data, renamed]);
        Assert.True(loaded.HasValue);
        Assert.Equal("wasd-joystick", loaded.Value.Settings.Input.Port2ProfileId);
        Assert.Equal([renamed, data], loaded.Value.Entry.Media.Items);
        Assert.Null(reopened.FindFloppySet([Fixture("Another/new.adf"), data]));
        Assert.Null(reopened.FindFloppySet([data]));
        reopened.Remember(loaded.Value.Entry, loaded.Value.Settings);
        Assert.Single(reopened.Recent());
    }

    [Fact]
    public void CaseDistinctMembersOfTheSameArchiveRetainSeparateGames()
    {
        var path = Path.Combine(_root.FullName, "packed.zip");
        using (var zip = ZipFile.Open(path, ZipArchiveMode.Create))
            foreach (var member in new[] { "Foo.adf", "foo.adf" })
                using (var file = zip.CreateEntry(member).Open()) file.Write(new byte[901120]);
        var upper = CopperScreenDiskImageArchive.CreateEntryPath(path, "Foo.adf");
        var lower = CopperScreenDiskImageArchive.CreateEntryPath(path, "foo.adf");
        var library = new CopperScreenGameLibrary(_root.FullName);
        library.Remember(new(upper, new(CopperScreenLaunchKind.Floppy, [upper])), Initial());
        library.Remember(new(lower, new(CopperScreenLaunchKind.Floppy, [lower])), Initial());
        Assert.False(CopperScreenGameLibrary.SamePath(upper, lower));
        Assert.Equal(2, library.Recent().Count());
        Assert.Equal(upper, library.Find(upper)!.Value.Entry.Source);
        Assert.Equal(lower, library.Find(lower)!.Value.Entry.Source);
    }

    [Fact]
    public void BothConfigurationFormatsProduceEquivalentReadOnlyPreviewsAndDoNotModifyLaunchSettings()
    {
        var one = Fixture("Disks/Disk 1.adf");
        var two = Fixture("Disks/Disk 2.adf");
        var swap = Fixture("Disks/Disk 3.adf");
        var rom = Fixture("Firmware/boot.rom", []);
        var uae = Fixture("Win.uae", """
            quickstart=A1200,1
            cpu_model=68020
            chipmem_size=2
            chipmem_size=4
            bogomem_size=0
            fastmem_size=4
            kickstart_rom_file=Firmware\boot.rom
            floppy0=Disks\Disk 1.adf
            floppy1=Disks/Disk 2.adf
            diskimage7=Disks/Disk 3.adf
            diskimage1=Disks/Disk 1.adf
            floppy0writeprotected=false
            filesystem2=rw,DH0:host:.,0
            """u8.ToArray());
        var fs = Fixture("FS.fs-uae", """
            [fs-uae]
            amiga_model = A1200
            chip_memory = 2048
            slow_memory = 0
            fast_memory = 4096
            kickstart_file = "Firmware/boot.rom"
            floppy_drive_0 = Disks/Disk 1.adf
            floppy_drive_1 = Disks/Disk 2.adf
            floppy_image_0 = Disks\Disk 3.adf
            hard_drive_0 = .
            """u8.ToArray());
        var original = Initial();
        var before = CopperScreenProfileStore.Serialize(original);
        foreach (var path in new[] { uae, fs })
        {
            var preview = CopperScreenConfigurationImport.Read(path, original);
            Assert.Empty(preview.Errors);
            Assert.NotEmpty(preview.Warnings);
            Assert.Equal(rom, preview.Draft.KickstartRomPath);
            Assert.Equal(2048, preview.Draft.ChipRamKb);
            Assert.Equal(4096, preview.Draft.RealFastRamKb);
            Assert.Equal(0, preview.Draft.PseudoFastRamKb);
            Assert.Equal(2, preview.Draft.FloppyDriveCount);
            Assert.Equal([one, two, swap], preview.Media.Items);
            Assert.All(preview.Draft.DriveWriteProtected, flag => Assert.True(flag));
            Assert.Empty(preview.Draft.HostDirectories);
            Assert.Empty(preview.Draft.HardDrives);
            Assert.Equal(before, CopperScreenProfileStore.Serialize(original));
        }
        var invalid = CopperScreenConfigurationImport.Read(Fixture("Bad.uae",
            "quickstart=B2000\nfloppy0=gone.adf\nfastmem_size=abc\n"u8.ToArray()), original);
        Assert.Equal(3, invalid.Errors.Length);
    }

    [Theory]
    [InlineData("disks.uae", "floppy0=Images\\\\set.zip\\\\side\\\\Boot.adf\ndiskimage2=Images/set.zip#/side/Next.adf")]
    [InlineData("disks.fs-uae", "floppy_drive_0=$config/Images/set.zip/side/Boot.adf\nfloppy_image_2=$config\\\\Images\\\\set.zip#/side/Next.adf")]
    public void SetupImportsAnExactMemberWithEitherSlashStyle(string config, string values)
    {
        var disk = Fixture("disk.adf");
        var archive = Fixture("Images/set.zip", []);
        using (var zip = ZipFile.Open(archive, ZipArchiveMode.Update))
            foreach (var name in new[] { "side/Boot.adf", "side/Next.adf" })
                zip.CreateEntryFromFile(disk, name);
        var path = Fixture(config, System.Text.Encoding.UTF8.GetBytes(values));
        var preview = CopperScreenConfigurationImport.Read(path, Initial());
        Assert.Empty(preview.Errors);
        Assert.Equal([archive + "#/side/Boot.adf", archive + "#/side/Next.adf"], preview.Media.Items);
        Assert.Equal(preview.Media.Items[0], preview.Draft.DriveDiskPaths[0]);
        Assert.All(preview.Media.Items, entry => Assert.True(CopperScreenDiskImageArchive.DiskPathExists(entry)));
    }

    [Fact]
    public void SetupReportsMissingOrAmbiguousMembersBeforeLaunchAndUsesOrdinaryZipNamedDirectories()
    {
        var plain = Fixture("directory.zip/game.adf");
        using (var zip = ZipFile.Open(Path.Combine(_root.FullName, "set.zip"), ZipArchiveMode.Create))
            foreach (var name in new[] { "first.adf", "second.adf" }) zip.CreateEntryFromFile(plain, name);
        var path = Fixture("broken.uae", """
            floppy0=directory.zip/game.adf
            floppy1=set.zip#/First.adf
            diskimage4=set.zip
            kickstart_rom_file=set.zip#/missing.rom
            """u8.ToArray());
        var preview = CopperScreenConfigurationImport.Read(path, Initial());
        Assert.Equal(plain, preview.Draft.DriveDiskPaths[0]);
        Assert.Contains(preview.Errors, x => x.Contains("First.adf"));
        Assert.Contains(preview.Errors, x => x.Contains("missing.rom"));
        Assert.Contains(preview.Errors, x => x.Contains("set.zip") && x.Contains("multiple"));
    }

    [Fact]
    public void SetupKeepsExplicitDriveCountAndConvertsTheSmallZorroBoardSize()
    {
        var disk = Fixture("boot.adf");
        var other = Fixture("swap.adf");
        var file = Fixture("one.uae", """
            quickstart=A500,0
            chipset=ecs_agnus
            chipmem_size=2
            bogomem_size=0
            fastmem_size_k=512
            nr_floppies=1
            floppy0=boot.adf
            floppy1=swap.adf
            diskimage3=swap.adf
            """u8.ToArray());
        var preview = CopperScreenConfigurationImport.Read(file, Initial());
        Assert.Empty(preview.Errors);
        Assert.Equal([disk, other], preview.Media.Items);
        Assert.Equal(1, preview.Draft.FloppyDriveCount);
        Assert.Null(preview.Draft.DriveDiskPaths[1]);
        Assert.Equal(512, preview.Draft.RealFastRamKb);
        Assert.Equal(DmaChipModel.Agnus8372A, preview.Draft.Chipset.DmaChip);
        Assert.Equal(DisplayChipModel.OcsDenise, preview.Draft.Chipset.DisplayChip);
        Assert.Contains(preview.Warnings, x => x.Contains("DF1"));
    }

    [Theory]
    [InlineData("amiga_model=A1200\nchip_memory=1024")]
    [InlineData("amiga_model=A600\nslow_memory=512")]
    [InlineData("amiga_model=A500+\nfast_memory=3072")]
    public void SetupReportsUnsupportedMemoryBeforeLaunch(string settings)
    {
        Fixture("boot.adf");
        var path = Fixture("ram.fs-uae", System.Text.Encoding.UTF8.GetBytes(settings + "\nfloppy_drive_0=boot.adf"));
        var preview = CopperScreenConfigurationImport.Read(path, Initial());
        Assert.Contains(preview.Errors, x => x.Contains("RAM"));
    }

    [Fact]
    public void AnExplicitEmptyBootDriveDoesNotDuplicateTheSecondDrive()
    {
        var path = Fixture("data.adf");
        var setup = Fixture("two.uae", "floppy0=\nfloppy1=data.adf\n"u8.ToArray());
        var preview = CopperScreenConfigurationImport.Read(setup, Initial());
        Assert.Empty(preview.Errors);
        Assert.Equal(2, preview.Draft.FloppyDriveCount);
        Assert.Null(preview.Draft.DriveDiskPaths[0]);
        Assert.Equal(path, preview.Draft.DriveDiskPaths[1]);
        Assert.Equal(path, Assert.Single(preview.Media.Items));
    }

    [Fact]
    public void AListOnlyImportUsesItsFirstEntryIncludingAnUnambiguousZip()
    {
        var disk = Fixture("disk.adf");
        var archive = Path.Combine(_root.FullName, "set.zip");
        using (var zip = ZipFile.Open(archive, ZipArchiveMode.Create)) zip.CreateEntryFromFile(disk, "only.adf");
        var path = Fixture("list.fs-uae", "floppy_image_1=$config/set.zip\n"u8.ToArray());
        var preview = CopperScreenConfigurationImport.Read(path, Initial());
        Assert.Empty(preview.Errors);
        Assert.Equal(archive + "#/only.adf", preview.Draft.DriveDiskPaths[0]);
        Assert.Contains(preview.Warnings, x => x.Contains("DF0"));
    }

    [Fact]
    public void AmigaForeverZipUsesOnlyTheExternalKeyAndDoesNotExtractFiles()
    {
        byte[] key = [0x31, 0x27, 0x56];
        byte[] expected = [1, 2, 3, 4, 5, 6, 7];
        var zip = Path.Combine(_root.FullName, "firmware.zip");
        using (var archive = ZipFile.Open(zip, ZipArchiveMode.Create))
        {
            using (var contents = archive.CreateEntry("rom.key").Open()) contents.Write(key);
            using var image = archive.CreateEntry("Amiga/board.rom").Open();
            image.Write("AMIROMTYPE1"u8);
            for (int i = 0; i < expected.Length; i++) image.WriteByte((byte)(expected[i] ^ key[i % key.Length]));
        }
        byte[] Read() => CopperScreenKickstartRomArchive.ReadRomImage(zip + "#/Amiga/board.rom",
            CopperScreenKickstartSource.KickstartRom, KickstartVersion.Kickstart31);
        Assert.Contains("rom.key", Assert.Throws<InvalidDataException>(Read).Message);
        var path = Fixture("rom.key", []);
        Assert.Contains("empty", Assert.Throws<InvalidDataException>(Read).Message);
        File.WriteAllBytes(path, key);
        Assert.Equal(expected, Read());
        Assert.Equal(2, _root.GetFileSystemInfos().Length);
        Assert.Equal(key, File.ReadAllBytes(path));
    }

    [Fact]
    public void RomScanIdentifiesIndividualZipMembersAndReportsMissingKeysWithoutCopyingFirmware()
    {
        var bytes = new byte[262144];
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(12), 0x00220005);
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(20), ~0x00220005u);
        var packed = Path.Combine(_root.FullName, "firmware.zip");
        using (var archive = ZipFile.Open(packed, ZipArchiveMode.Create))
            foreach (var name in new[] { "one.rom", "folder/two.rom" })
            {
                using var output = archive.CreateEntry(name).Open();
                output.Write(bytes);
            }
        var encoded = bytes.Select(x => (byte)(x ^ 0x55)).ToArray();
        Fixture("encoded.rom", [.. "AMIROMTYPE1"u8.ToArray(), .. encoded]);
        var index = CopperScreenRomLibrary.Scan(_root.FullName);
        Assert.Equal(2, index.Images.Length);
        Assert.Contains("rom.key", Assert.Single(index.Warnings));
        Fixture("rom.key", [0x55]);
        index = CopperScreenRomLibrary.Scan(_root.FullName);
        Assert.Equal(3, index.Images.Length);
        Assert.Empty(index.Warnings);
        index.Save(_root.FullName);
        foreach (var rom in CopperScreenRomLibrary.Load(_root.FullName).Images)
        {
            Assert.Equal(34, rom.Major);
            Assert.Equal(5, rom.Revision);
            Assert.False(rom.Fits(CopperScreenMachineModel.Amiga1200));
            Assert.Equal(bytes, CopperScreenKickstartRomArchive.ReadNativeRom(rom.Path, rom.Version));
        }
    }

    [Fact]
    public void SlaveSpecificDependenciesAreDetectedBeforeCreatingWritableStorage()
    {
        var setup = new CopperScreenWhdLoadSetup("", "", "", _root.FullName, true);
        var slave = new byte[128];
        "WHDLOADS"u8.CopyTo(slave.AsSpan(4));
        slave[13] = 16;
        slave[43] = 80;
        "kick34005.A500"u8.CopyTo(slave.AsSpan(80));
        var missing = CopperScreenWhdLoadLaunch.MissingFiles(setup, slave);
        Assert.Equal(5, missing.Length);
        Assert.Contains("Devs/Kickstarts/kick34005.A500.RTB", missing);
        Fixture("KICK34005.A500.RTB", []);
        Fixture("kick34005.a500", []);
        Assert.Equal(3, CopperScreenWhdLoadLaunch.MissingFiles(setup, slave).Length);
        Assert.False(Directory.Exists(Path.Combine(_root.FullName, "WHDLoad")));
    }

    [Theory]
    [InlineData("A600", ".fs-uae")]
    [InlineData("A600HD", ".uae")]
    [InlineData("600", ".uae")]
    public void A600ImportKeepsTheMotherboardWithStorageDisabled(string model, string extension)
    {
        Fixture("floppy.adf");
        var contents = extension == ".uae"
            ? $"quickstart={model},0\nfloppy0=floppy.adf\nhardfile2=rw,system.hdf"
            : $"amiga_model={model}\nfloppy_drive_0=floppy.adf\nhard_drive_0=system.hdf";
        var preview = CopperScreenConfigurationImport.Read(Fixture("import" + extension,
            System.Text.Encoding.UTF8.GetBytes(contents)), Initial());
        Assert.Empty(preview.Errors);
        Assert.True(preview.Draft.Chipset.A600);
        Assert.Empty(preview.Draft.HardDrives);
        Assert.Single(preview.Warnings);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MissingCompanionInLooseOrArchivedCueIsReportedBeforeImport(bool zip)
    {
        Fixture("boot.rom", []);
        var data = Fixture("data track.bin", new byte[2048]);
        var sheet = Fixture("title.cue", """
            FILE "data track.bin" BINARY
              TRACK 01 MODE1/2048
                INDEX 01 00:00:00
            FILE "Sounds\music track.wav" WAVE
              TRACK 02 AUDIO
                INDEX 01 00:00:00
            """u8.ToArray());
        var path = Path.Combine(_root.FullName, "set.zip");
        if (zip)
        {
            using var archive = ZipFile.Open(path, ZipArchiveMode.Create);
            archive.CreateEntryFromFile(sheet, "CD/title.cue");
            archive.CreateEntryFromFile(data, "CD/data track.bin");
        }
        var image = zip ? "set.zip#/CD/title.cue" : "title.cue";
        var config = Fixture("disc.fs-uae", System.Text.Encoding.UTF8.GetBytes(
            $"amiga_model=CD32\nkickstart_file=boot.rom\ncdrom_drive_0=$config/{image}\n"));
        Assert.Contains(CopperScreenConfigurationImport.Read(config, Initial()).Errors, e => e.Contains("music track.wav"));
        var music = Fixture("Sounds/music track.wav", []);
        if (zip)
        {
            using var archive = ZipFile.Open(path, ZipArchiveMode.Update);
            archive.CreateEntryFromFile(music, "CD/Sounds/Music Track.wav");
        }
        Assert.Empty(CopperScreenConfigurationImport.Read(config, Initial()).Errors);
    }

    [Theory]
    [InlineData("cd32fmv_rom_file=option.rom")]
    [InlineData("cd32fmv=true\ncart_file=option.rom")]
    public void UaeConsoleExpansionAndCompanionTracksSurviveLibraryRestart(string board)
    {
        var rom = Fixture("boot.rom", []);
        var extension = Fixture("extension.rom", []);
        var cartridge = Fixture("option.rom", []);
        Fixture("data.bin", new byte[2048]);
        var cue = Fixture("title, PAL.cue",
            "FILE \"data.bin\" BINARY\n TRACK 01 MODE1/2048\n  INDEX 01 00:00:00\n"u8.ToArray());
        var file = Fixture("console.uae", System.Text.Encoding.UTF8.GetBytes($"""
            chipset_compatible=CD32
            chipset=aga
            kickstart_rom_file=boot.rom
            kickstart_ext_rom_file=extension.rom
            {board}
            cdimage0=title, PAL.cue,image
            """));
        var preview = CopperScreenConfigurationImport.Read(file, Initial());
        Assert.Empty(preview.Errors);
        Assert.Empty(preview.Warnings);
        var expected = new CopperScreenCd32Launch(rom, extension, cue, LightweightCd32Region.Pal, 0, cartridge);
        Assert.Equal(expected, preview.Cd32);
        var library = new CopperScreenGameLibrary(_root.FullName);
        library.Remember(new(cue, preview.Media, preview.Cd32), preview.Draft);
        Assert.Equal(expected, new CopperScreenGameLibrary(_root.FullName).Find(cue)!.Value.Entry.Cd32);
    }

    [Fact]
    public void FmvIndexDecodesTheExpansionIdentityAndRejectsAnUnrelatedProduct()
    {
        var bytes = new byte[262144];
        byte[] header = [0xD5, 0x6A, 0xC0, 0, 2, 2, 0, 40, 0, 30, 0, 128];
        for (var i = 0; i < header.Length; i++)
        {
            var value = i == 0 ? header[i] : ~header[i];
            bytes[i * 4] = (byte)(value & 0xF0);
            bytes[i * 4 + 2] = (byte)(value << 4);
        }
        var entry = CopperScreenRomLibrary.Identify("option", bytes);
        Assert.Equal((CopperScreenRomKind.Fmv, 40, 30), (entry.Kind, entry.Major, entry.Revision));
        bytes[16] = 0;
        Assert.Throws<InvalidDataException>(() => CopperScreenRomLibrary.Identify("option", bytes));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RestoredCd32SlotKeepsTheLaterEepromWriteEvenWhenClosedDuringTheBusyPeriod(bool exchangePrevious)
    {
        // A two-bank test ROM with the CD32 expansion signature and a
        // reset loop. No commercial firmware, disc or desktop required.
        var reset = new byte[512 * 1024];
        BinaryPrimitives.WriteUInt32BigEndian(reset, 0x18000);
        BinaryPrimitives.WriteUInt32BigEndian(reset.AsSpan(4), 0xF80008);
        BinaryPrimitives.WriteUInt16BigEndian(reset.AsSpan(8), 0x60FE);
        var ext = new byte[512 * 1024];
        "CSEE"u8.CopyTo(ext);
        "CD32"u8.CopyTo(ext.AsSpan(16));
        BinaryPrimitives.WriteUInt32BigEndian(ext.AsSpan(12), 0xE00010);
        foreach (var offset in new[] { 4, 8, 20, 24, 28 })
            BinaryPrimitives.WriteUInt32BigEndian(ext.AsSpan(offset), 0xE00020);
        var rom = Fixture("test.rom", reset);
        var extension = Fixture("extension.rom", ext);
        var launch = new CopperScreenCd32Launch(rom, extension, null, LightweightCd32Region.Pal, 0);
        var seed = new byte[1024];
        seed[73] = 2;
        var data = Fixture("console/save.nvr", seed);
        var recovery = Path.Combine(_root.FullName, "previous.cps");
        var slot = exchangePrevious ? recovery : Path.Combine(_root.FullName, "old.cps");
        CopperScreenLightweightSession Start() => new(launch, Initial().Input, AppContext.BaseDirectory, data);

        using (var session = Start())
        {
            session.SaveSlot(slot);
            WriteEeprom(session.Machine, 73, 3);
            Assert.Equal(2, session.Machine.Cd32Nvram.Span[73]);
            var before = File.ReadAllBytes(slot);
            var active = session.Machine;
            var parent = Path.GetDirectoryName(data)!;
            Directory.Move(parent, parent + ".saved");
            try
            {
                // Outgoing EEPROM cannot be published, after validating the
                // restore. Previous may itself be the slot we are loading.
                File.WriteAllText(parent, "occupied");
                Assert.Throws<IOException>(() => session.LoadSlot(slot, recovery));
                Assert.Same(active, session.Machine);
                Assert.False(session.IsRestoredSlot);
                if (!exchangePrevious) Assert.False(File.Exists(recovery));
                Assert.True(before.AsSpan().SequenceEqual(File.ReadAllBytes(slot)));
                Assert.Empty(Directory.GetFiles(_root.FullName, ".slot-*.tmp"));
            }
            finally
            {
                File.Delete(parent);
                Directory.Move(parent + ".saved", parent);
            }
            session.LoadSlot(slot, recovery);
            Assert.Equal(3, File.ReadAllBytes(data)[73]);
            Assert.Equal(2, session.Machine.Cd32Nvram.Span[73]);
            WriteEeprom(session.Machine, 73, 4);
        }
        using (var reopened = Start())
        {
            Assert.Equal(3, reopened.Machine.Cd32Nvram.Span[73]);
            // The recovery state captured the outgoing write in flight.
            reopened.LoadSlot(recovery, recovery);
            Assert.Equal(2, reopened.Machine.Cd32Nvram.Span[73]);
            reopened.RenderNextFrame(reopened.Framebuffer);
            Assert.Null(reopened.FaultMessage);
            Assert.Equal(3, reopened.Machine.Cd32Nvram.Span[73]);
        }
        Assert.Equal(3, File.ReadAllBytes(data)[73]);

        static void WriteEeprom(LightweightA500Machine machine, byte address, byte value)
        {
            long cycle = machine.Cycle;
            void Pins(int bits) => machine.WriteByte(0xB80030, (byte)bits, ref cycle, Copper68k.M68kBusAccessKind.CpuDataWrite);
            void Direction(byte bits) => machine.WriteByte(0xB80032, bits, ref cycle, Copper68k.M68kBusAccessKind.CpuDataWrite);
            Direction(0xC0);
            Pins(0xC0); Pins(0x80); Pins(0);
            foreach (var data in new byte[] { 0xA0, address, value })
            {
                for (int i = 7; i >= 0; i--)
                {
                    int bit = (data >> i & 1) << 6;
                    Pins(bit); Pins(bit | 0x80); Pins(bit);
                }
                Direction(0x80);
                Pins(0xC0);
                Assert.Equal(0, machine.ReadByte(0xB80030, ref cycle, Copper68k.M68kBusAccessKind.CpuDataRead) & 0x40);
                Pins(0x40);
                Direction(0xC0);
            }
            Pins(0); Pins(0x80); Pins(0xC0);
        }
    }

    [NativeCd32LibraryFact]
    public void IndexedConsoleAndCartridgeBootTheNativePlayerInADesktopSession()
    {
        var index = CopperScreenRomLibrary.Scan(Environment.GetEnvironmentVariable("COPPERSCREEN_CD32_ROM_DIR")!);
        string Rom(CopperScreenRomKind kind) => index.Images.First(x => x.Kind == kind).Path;
        var cue = Environment.GetEnvironmentVariable("COPPERSCREEN_FMV_VCD")!;
        var launch = new CopperScreenCd32Launch(Rom(CopperScreenRomKind.Cd32), Rom(CopperScreenRomKind.Cd32Extended),
            cue, LightweightCd32Region.Pal, 0, Rom(CopperScreenRomKind.Fmv));
        using var session = new CopperScreenLightweightSession(launch, Initial().Input, AppContext.BaseDirectory,
            Path.Combine(_root.FullName, "private.nvr"));
        Assert.Equal(cue, session.Cd32DiscPath);
        for (var i = 0; i < 950; i++) session.RenderNextFrame(session.Framebuffer);
        Assert.Null(session.FaultMessage);
        var board = session.Machine.InspectCd32()!.Fmv!;
        Assert.Equal("Playing", board.State);
        Assert.True(board.Picture > 1);
        Assert.Equal(0x200000u, board.Address);
        byte[] Capture()
        {
            using var stream = new MemoryStream();
            session.Machine.SaveState(stream);
            return System.Security.Cryptography.SHA256.HashData(stream.GetBuffer().AsSpan(0, (int)stream.Length));
        }
        var original = Capture();
        Assert.True(session.Debug("pause", out _));
        var first = session.DebugSnapshot!.Inspector["CD32"];
        Assert.Contains("Akiko", first);
        Assert.Contains("24C08", first);
        Assert.Contains("Port 1  JOY0", first);
        Assert.Contains("Port 2  JOY1", first);
        Assert.Contains("CL450", first);
        Assert.Contains("L64111", first);
        Assert.Contains("352 × 288", first);
        Assert.Contains("Playing", first);
        Assert.Contains("200000", first);
        Assert.True(session.Debug("m 250008", out _)); // first L64111 status register
        Assert.Equal(first, session.DebugSnapshot!.Inspector["CD32"]);
        Assert.True(session.Debug("close", out _));
        Assert.Equal(original, Capture());
        session.EjectCd32Disc();
        Assert.Null(session.Cd32DiscPath);
        Assert.True(session.Debug("pause", out _));
        Assert.Contains("No disc", session.DebugSnapshot!.Inspector["CD32"]);
    }

    public sealed class NativeCd32LibraryFactAttribute : FactAttribute
    {
        public NativeCd32LibraryFactAttribute()
        {
            if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("COPPERSCREEN_CD32_ROM_DIR")) ||
                string.IsNullOrEmpty(Environment.GetEnvironmentVariable("COPPERSCREEN_FMV_VCD")))
                Skip = "Set COPPERSCREEN_CD32_ROM_DIR and COPPERSCREEN_FMV_VCD to qualify native cartridge playback.";
        }
    }

    public void Dispose() => _root.Delete(recursive: true);
}
