using System.Reflection;
using Avalonia.Controls;
using Avalonia.LogicalTree;
using CopperScreen;

namespace CopperScreen.Tests;

public sealed class A600GuestDiskFactAttribute : FactAttribute
{
    public A600GuestDiskFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("COPPERSCREEN_KICKSTART205_ROM")) ||
            string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("COPPERSCREEN_A600_IDE_PROOF")))
            Skip = "Supply COPPERSCREEN_KICKSTART205_ROM and COPPERSCREEN_A600_IDE_PROOF for the A600HD desktop boot.";
    }
}

public sealed partial class LaunchWorkflowTests
{
    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(6)]
    public void Amiga600DoesNotInheritAnIncompatibleGuestRomOrItsWorkspace(int choice)
    {
        var source = CopperScreenLaunchWorkflow.SelectStartChoice(new(), choice);
        source.KickstartRomPath = "firmware.rom";
        source.DriveDiskPaths[0] = "workspace.adf";
        source.DriveWriteProtected[0] = false;
        source.HardDrives.Add(new(0, "workspace.hdf", false, 0, AmigaHardfileMountMode.RigidDiskBlock));
        var selected = CopperScreenLaunchWorkflow.SelectStartChoice(source, 9);
        Assert.True(selected.Chipset.A600);
        Assert.Equal(CopperScreenKickstartSource.KickstartRom, selected.KickstartSource);
        Assert.Equal(KickstartVersion.Kickstart20, selected.RomVersion);
        Assert.Null(selected.KickstartRomPath);
        Assert.Empty(selected.HardDrives);
        Assert.All(selected.DriveDiskPaths, Assert.Null);
        Assert.All(selected.DriveWriteProtected, value => Assert.True(value));
        Assert.Single(source.HardDrives);
        Assert.Equal("workspace.adf", source.DriveDiskPaths[0]);
    }

    [A600GuestDiskFact]
    public Task A600HdDesktopRestartsTheSavedIdeMasterAndVerifiesGuestWrites() => UiAsync(async () =>
    {
        var path = Path.Combine(_root, "guest.hdf");
        File.Copy(Path.Combine(Environment.GetEnvironmentVariable("COPPERSCREEN_A600_IDE_PROOF")!, "boot.hdf"), path);
        var rom = Environment.GetEnvironmentVariable("COPPERSCREEN_KICKSTART205_ROM");
        foreach (var restart in new[] { false, true })
        {
            var recent = new CopperScreenRecentSession(_root);
            var window = new MainWindow([], recent);
            window.Show();
            try
            {
                if (!restart)
                {
                    LaunchSelection.Select(window, 9);
                    var draft = MenuDraft(window);
                    draft.KickstartRomPath = rom;
                    draft.HardDrives.Add(new(0, path, false, 0, AmigaHardfileMountMode.RigidDiskBlock));
                    SetMenuDraft(window, draft);
                }
                var launch = MenuDraft(window);
                Assert.True(launch.Chipset.A600);
                Assert.Equal(rom, launch.KickstartRomPath);
                Assert.All(launch.DriveDiskPaths, Assert.Null);
                var master = Assert.Single(launch.HardDrives);
                Assert.Equal(0, master.Unit);
                Assert.Equal(path, master.Path);
                Assert.False(master.ReadOnly);
                Assert.Equal(AmigaHardfileMountMode.RigidDiskBlock, master.Mode);
                var start = Button(window, "Start Amiga");
                Assert.True(start.IsEnabled);
                Assert.Equal("IDE 0 · Writable · guest.hdf", Named<TextBlock>(window, "A600 IDE master").Text);
                if (restart) Capture(window, "a600hd-restart");
                Click(start);
                CopperScreenRuntime? Runtime() =>
                    (CopperScreenRuntime?)typeof(MainWindow).GetField("_runtime", GameInstance)!.GetValue(window);
                await Until(() => Runtime()?.CurrentState.FrameNumber > 1);
                var runtime = Runtime()!;
                if (!restart)
                {
                    var save = await runtime.SaveSlotAsync(runtime.StateDirectory(recent.DataDirectory)!, 0);
                    Assert.True(save.Success, save.Message);
                }
                await Until(() => runtime.CurrentState.FrameNumber >= (restart ? 750 : 600));
                Click(Named<Button>(window, "Stop"));
                await Until(() => Runtime() == null && Button(window, "Start Amiga").IsEnabled);
            }
            finally { window.Close(); }
            Assert.True(File.Exists(path + ".copper-delta"));
            using var disk = CopperDisk.FileSystem.DiskImageSession.Open(path);
            var volume = Assert.Single(disk.Volumes);
            volume.Mount();
            var entries = volume.ReadDirectory(volume.Root);
            Assert.Contains(entries, e => e.Name == "proof.bin");
            if (!restart) Assert.DoesNotContain(entries, e => e.Name == "verified.txt");
            else
            {
                using var buffer = new MemoryStream();
                volume.CopyFileTo(Assert.Single(entries, e => e.Name == "verified.txt"), buffer);
                Assert.Equal("Second boot compared 1200 bytes through dos.library.\n"u8.ToArray(), buffer.ToArray());
            }
        }
    });

    [CopperStartFact]
    public Task SwitchingThroughCopperOsRestoresA600IdeAndRomWithoutConnectingTheSystemDisk() => Ui(() =>
    {
        var window = new MainWindow([], new CopperScreenRecentSession(_root));
        window.Show();
        try
        {
            LaunchSelection.Select(window, 3);
            var prior = MenuDraft(window);
            var system = Assert.Single(prior.HardDrives);
            Assert.Equal(CopperScreenKickstartSource.CopperStart, prior.KickstartSource);
            var models = Named<ComboBox>(window, "Amiga model");
            models.SelectedIndex = 4;
            var selected = MenuDraft(window);
            Assert.Equal(CopperScreenKickstartSource.KickstartRom, selected.KickstartSource);
            Assert.True(selected.Chipset.A600);
            Assert.Empty(selected.HardDrives);
            Assert.Null(selected.KickstartRomPath);
            var rom = DefaultRomFixture(1, "a600-ide");
            var bytes = File.ReadAllBytes(rom);
            System.Buffers.Binary.BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(14), 350);
            "scsi.device"u8.CopyTo(bytes.AsSpan(128));
            File.WriteAllBytes(rom, bytes);
            var disk = Path.Combine(_root, "a600-ide.hdf");
            File.WriteAllBytes(disk, new byte[1024 * 1024]);
            selected.KickstartRomPath = rom;
            selected.HardDrives.Add(new(0, disk, true, 0));
            SetMenuDraft(window, selected);
            LaunchSelection.Select(window, 3);
            Assert.Equal(system.Path, Assert.Single(MenuDraft(window).HardDrives).Path);
            models.SelectedIndex = 4;
            var returned = MenuDraft(window);
            Assert.Equal(rom, returned.KickstartRomPath);
            Assert.Equal(disk, Assert.Single(returned.HardDrives).Path);
            Assert.Equal("IDE 0 · Read-only · a600-ide.hdf", Named<TextBlock>(window, "A600 IDE master").Text);
            Assert.True(Button(window, "Start Amiga").IsEnabled);
        }
        finally { window.Close(); }
    });

    [Fact]
    public Task A600StorageOffersOneWholeIdeMasterAndKeepsTheReplacementProtected() => Ui(() =>
    {
        var window = new MainWindow([], new CopperScreenRecentSession(_root));
        window.Show();
        try
        {
            LaunchSelection.Select(window, 9);
            var draft = MenuDraft(window);
            Assert.Contains("No IDE disk", Named<TextBlock>(window, "A600 IDE master").Text);
            var path = Path.Combine(_root, "disk.hdf");
            File.WriteAllBytes(path, new byte[1024 * 1024]);
            draft.HardDrives.Add(new(0, path, false, 0));
            SetMenuDraft(window, draft);
            Assert.Equal("IDE 0 · Writable · disk.hdf", Named<TextBlock>(window, "A600 IDE master").Text);
            Click(Button(window, "IDE disk…"));
            var owner = SettingsField<Window>(window, "_settingsWindow");
            Assert.Equal(1, SettingsNamed<TabControl>(owner, "Storage tabs").SelectedIndex);
            owner.UpdateLayout();
            Button Find(string caption) => owner.GetLogicalDescendants().OfType<Button>().Distinct().Single(b => Equals(b.Content, caption));
            var layout = SettingsNamed<ComboBox>(owner, "Image layout");
            Assert.Equal(new[] { "Auto", "RDB" }, layout.Items.Cast<string>());
            Assert.Equal("0", SettingsNamed<TextBox>(owner, "Unit").Text);
            Assert.True(SettingsNamed<TextBox>(owner, "Unit").IsReadOnly);
            Assert.False(Find("Add existing disk…").IsEnabled);
            Assert.False(Find("Create disk image…").IsEnabled);
            Assert.Contains(owner.GetLogicalDescendants().OfType<TextBlock>(), t => t.Text?.Contains("Gayle IDE") == true);
            Capture(owner, "a600-ide");
            SettingsNamed<TextBox>(owner, "Image path").Text = path + ".replacement";
            var replacement = Assert.Single(MenuDraft(window).HardDrives);
            Assert.Equal(path + ".replacement", replacement.Path);
            Assert.True(replacement.ReadOnly);
            Assert.False(SettingsNamed<TextBlock>(owner, "Hard disk 0 write warning").IsVisible);
            Click(Find("Remove hard disk"));
            Assert.True(Find("Add existing disk…").IsEnabled);
            Assert.True(Find("Create disk image…").IsEnabled);
        }
        finally { window.Close(); }
    });

    [Theory]
    [InlineData(false, false)] [InlineData(true, false)]
    [InlineData(false, true)] [InlineData(true, true)]
    public Task DiskSetupCreatesAFormattedImageAndAddsAPartitionInACopy(bool cpx, bool vhd) => UiAsync(async () =>
    {
        var window = new MainWindow([], new CopperScreenRecentSession(_root)); window.Show();
        try
        {
            Click(Button(window, "Configure Amiga…")); SettingsCall(window, "SelectSettingsPage", 3);
            var owner = SettingsField<Window>(window, "_settingsWindow");
            SettingsNamed<TabControl>(owner, "Storage tabs").SelectedIndex = 1;
            owner.UpdateLayout();
            var actions = owner.GetLogicalDescendants().OfType<Button>().Distinct().ToArray();
            Assert.DoesNotContain(actions, b => b.Content is "Create formatted disk…");
            var createButton = actions.Single(b => b.Content is "Create disk image…");
            Assert.True(createButton.IsEffectivelyVisible); Assert.True(createButton.IsEnabled);
            Click(createButton);
            await Until(() => owner.OwnedWindows.Any(w => w.Title == "Create disk image"));
            var dialog = owner.OwnedWindows.Single(w => w.Title == "Create disk image");
            var source = Path.Combine(_root, vhd ? "formatted.vhd" : "formatted.hdf");
            var format = SettingsNamed<ComboBox>(dialog, "Image format");
            Assert.Equal("Raw HDF", format.SelectedItem);
            if (vhd) format.SelectedItem = "Dynamic VHD";
            SettingsNamed<TextBox>(dialog, "New image file").Text = source;
            Assert.Equal("FFS", SettingsNamed<ComboBox>(dialog, "Filesystem").SelectedItem);
            SettingsNamed<TextBox>(dialog, "Disk capacity").Text = "16";
            var advanced = dialog.GetLogicalDescendants().OfType<Expander>().Single(e => e.Header is "Advanced geometry");
            Assert.False(advanced.IsExpanded);
            dialog.UpdateLayout();
            Assert.False(SettingsNamed<TextBox>(dialog, "First cylinder").IsEnabled);
            dialog.GetLogicalDescendants().OfType<CheckBox>().Single(c => c.Content is "Use available space").IsChecked = false;
            SettingsNamed<TextBox>(dialog, "Partition size").Text = "0.0078125";
            SettingsNamed<ComboBox>(dialog, "Partition size unit").SelectedItem = "GiB";
            SettingsNamed<ComboBox>(dialog, "Filesystem block size").SelectedItem = "4 KiB";
            if (cpx)
            {
                SettingsNamed<ComboBox>(dialog, "Filesystem").SelectedItem = "CopperNova (CNFS)";
                Click(dialog.GetLogicalDescendants().OfType<Button>().Single(b => b.Content is "Create image"));
                Assert.False(File.Exists(source));
                dialog.GetLogicalDescendants().OfType<CheckBox>().Single(c => c.Content is "I want to create an experimental CopperNova (CNFS) volume").IsChecked = true;
            }
            if (!vhd) Capture(dialog, cpx ? "harddisk-format-cpx" : "harddisk-format-ffs");
            Click(dialog.GetLogicalDescendants().OfType<Button>().Single(b => b.Content is "Create image"));
            await Until(() => !dialog.IsVisible);
            var drive = Assert.Single(MenuDraft(window).HardDrives);
            Assert.Equal(source, drive.Path); Assert.True(drive.ReadOnly);
            Assert.Equal(AmigaHardfileMountMode.RigidDiskBlock, drive.Mode); Assert.Equal(0, drive.CreateSizeBytes);
            var before = File.ReadAllBytes(source);
            if (vhd)
            {
                Assert.Null(drive.SparseStorage);
                Assert.True(before.Length < 16 * 1048576);
                Assert.True(before.AsSpan().StartsWith("conectix"u8));
            }
            var addButton = owner.GetLogicalDescendants().OfType<Button>().Distinct().Single(b => b.Content is "Add partition and format…");
            Assert.True(addButton.IsEffectivelyVisible); Assert.True(addButton.IsEnabled);
            Click(addButton);
            await Until(() => owner.OwnedWindows.Any(w => w.Title == "Add partition and format"));
            dialog = owner.OwnedWindows.Single(w => w.Title == "Add partition and format");
            var copy = Path.Combine(_root, "partitioned.hdf");
            SettingsNamed<TextBox>(dialog, "New image file").Text = copy;
            if (vhd) SettingsNamed<ComboBox>(dialog, "Image format").SelectedItem = "Dynamic VHD";
            Assert.DoesNotContain("Unformatted", SettingsNamed<ComboBox>(dialog, "Filesystem").Items);
            Assert.False(dialog.GetLogicalDescendants().OfType<Expander>().Single(e => e.Header is "Advanced geometry").IsExpanded);
            Assert.Equal("DH1", SettingsNamed<TextBox>(dialog, "New partition device").Text);
            Assert.Equal(4096u, Assert.Single(CopperScreenHardDiskSetup.Inspect(source).Partitions).BlockSize);
            if (!vhd) Capture(dialog, "harddisk-add-partition");
            Click(dialog.GetLogicalDescendants().OfType<Button>().Single(b => b.Content is "Save partitioned copy"));
            await Until(() => !dialog.IsVisible);
            Assert.Equal(copy, Assert.Single(MenuDraft(window).HardDrives).Path);
            Assert.Equal(2, CopperScreenHardDiskSetup.Inspect(copy).Partitions.Count);
            Assert.Equal(257u, CopperScreenHardDiskSetup.Inspect(copy).Partitions.Single(p => p.DeviceName == "DH1").FirstCylinder);
            if (vhd)
            {
                using var backing = File.OpenRead(copy);
                Assert.Equal((16L * 1048576, true), CopperDisk.AmigaHardfileImage.Inspect(backing));
            }
            Assert.True(before.AsSpan().SequenceEqual(File.ReadAllBytes(source)));
        }
        finally { window.Close(); }
    });

    [Fact]
    public Task AdvancedPartitionRangeRejectsOverlapAndPreservesTheSource() => UiAsync(async () =>
    {
        var source = Path.Combine(_root, "advanced-source.hdf");
        CopperScreenHardDiskSetup.Create(source, 16 * 1048576, null, "DH0", 1, 128, CopperScreenHardDiskSetup.FileSystem.Ffs, "Work", false);
        var before = File.ReadAllBytes(source);
        var window = new MainWindow([], new CopperScreenRecentSession(_root)); window.Show();
        try
        {
            var draft = MenuDraft(window); draft.HardDrives.Add(new(0, source, true, 0, AmigaHardfileMountMode.RigidDiskBlock));
            SetMenuDraft(window, draft);
            Click(Button(window, "Configure Amiga…"));
            var owner = SettingsField<Window>(window, "_settingsWindow");
            var open = (Task)typeof(MainWindow).GetMethod("OpenHardDiskSetupAsync", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, [0])!;
            var dialog = owner.OwnedWindows.Single(w => w.Title == "Add partition and format");
            var destination = Path.Combine(_root, "advanced-copy.hdf");
            SettingsNamed<TextBox>(dialog, "New image file").Text = destination;
            var advanced = dialog.GetLogicalDescendants().OfType<Expander>().Single(e => e.Header is "Advanced geometry");
            advanced.IsExpanded = true;
            dialog.GetLogicalDescendants().OfType<CheckBox>().Single(c => c.Content is "Use explicit cylinder range").IsChecked = true;
            var first = SettingsNamed<TextBox>(dialog, "First cylinder");
            var last = SettingsNamed<TextBox>(dialog, "Last cylinder");
            Assert.True(first.IsEnabled); Assert.True(last.IsEnabled);
            Assert.False(SettingsNamed<TextBox>(dialog, "Partition size").IsEnabled);
            first.Text = "100"; last.Text = "200";
            var save = dialog.GetLogicalDescendants().OfType<Button>().Single(b => b.Content is "Save partitioned copy");
            Click(save);
            Assert.True(dialog.IsVisible); Assert.False(File.Exists(destination));
            Assert.Equal(before, File.ReadAllBytes(source));
            first.Text = "129"; last.Text = "256";
            SettingsNamed<ComboBox>(dialog, "Filesystem block size").SelectedItem = "2 KiB";
            Assert.Equal("4", SettingsNamed<TextBox>(dialog, "Partition size").Text);
            Capture(dialog, "partition-advanced-range");
            Click(save); await open;
            var added = CopperScreenHardDiskSetup.Inspect(destination).Partitions.Single(p => p.DeviceName == "DH1");
            Assert.Equal(129u, added.FirstCylinder); Assert.Equal(256u, added.LastCylinder); Assert.Equal(2048u, added.BlockSize);
            Assert.Equal(before, File.ReadAllBytes(source));
        }
        finally { window.Close(); }
    });

    [Fact]
    public Task DiskSetupRequiresAStoppedMachine() => UiAsync(async () =>
    {
        using var session = new EjectSession("disk.adf", false, true);
        using var runtime = CopperScreenRuntime.CreateForTests(session);
        var window = new MainWindow([], new CopperScreenRecentSession(_root)); window.Show();
        try
        {
            SetPrivate(window, "_runtime", runtime);
            await (Task)typeof(MainWindow).GetMethod("OpenHardDiskSetupAsync", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, [null])!;
            Assert.DoesNotContain(window.OwnedWindows, w => w.Title == "Create disk image");
            Assert.Empty(MenuDraft(window).HardDrives);
        }
        finally { SetPrivate(window, "_runtime", null); window.Close(); }
    });
}
