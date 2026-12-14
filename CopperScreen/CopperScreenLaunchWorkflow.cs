namespace CopperScreen;

// Desktop setup only. ROM execution and workspace writes remain on Lightweight.
internal static class CopperScreenLaunchWorkflow
{
    public static readonly string[] StartChoices = ["Amiga 500", "Amiga 500+", "Amiga 1200", "Amiga 1200 with CopperOS HDF", "Amiga 500 with CopperStart", "Amiga 500+ with CopperStart", "Amiga 500 with CopperStart Mini", "Amiga 500+ with CopperStart Mini", "Amiga 1200 with CopperStart Mini", "Amiga 600 / 600HD"];

    // A user-selected image stays file-backed, independent of bundled Mini and CopperOS.
    internal static CopperScreenSettingsDraft SelectCopperStart(CopperScreenSettingsDraft current, CopperScreenRomEntry image)
    {
        if (!image.IsCopperStart) throw new ArgumentException("Expected a CopperStart image.", nameof(image));
        var model = image.PreferredModel(CopperScreenMachinePresets.Identify(current));
        var draft = CopperScreenMachinePresets.Apply(current, model);
        draft.SourcePath = null;
        draft.WhdLoadFull = false;
        draft.KickstartSource = CopperScreenKickstartSource.KickstartRom;
        draft.KickstartRomPath = image.Path;
        draft.RomVersion = image.Version;
        draft.RtcEnabled = false;
        draft.HostDirectories.Clear();
        if (image.Kind == CopperScreenRomKind.CopperStartFull)
        {
            draft.FloppyDriveCount = 1;
            Array.Clear(draft.DriveDiskPaths, 1, draft.DriveDiskPaths.Length - 1);
            if (draft.HardDrives.Count > 1 || current.Chipset.A600) draft.HardDrives.Clear();
        }
        else draft.HardDrives.Clear();
        return draft;
    }

    public static void UseDefaultRom(CopperScreenSettingsDraft draft)
    {
        if (CopperScreenBootMethods.Method(draft) != CopperScreenBootMethod.KickstartRom ||
            draft.KickstartSource == CopperScreenKickstartSource.DiagRom ||
            !string.IsNullOrWhiteSpace(draft.KickstartRomPath) ||
            !CopperScreenMachinePresets.CanUseMinimalBoot(draft)) return;
        draft.KickstartSource = CopperScreenKickstartSource.MinimalDiskBoot;
        draft.RomVersion = KickstartVersion.CopperStartMini;
    }

    public static int StartChoice(CopperScreenSettingsDraft draft)
    {
        var model = CopperScreenMachinePresets.Identify(draft);
        if (model == CopperScreenMachineModel.Amiga600) return 9;
        if (draft.KickstartSource == CopperScreenKickstartSource.CopperStart)
            return model == CopperScreenMachineModel.Amiga1200 ? 3 : (int)model + 4;
        if (draft.KickstartSource == CopperScreenKickstartSource.MinimalDiskBoot) return 6 + (int)model;
        if (draft.KickstartSource == CopperScreenKickstartSource.DiagRom) return -1;
        return (int)model;
    }

    public static CopperScreenSettingsDraft SelectStartChoice(CopperScreenSettingsDraft current, int choice)
    {
        if (choice < 0 || choice >= StartChoices.Length) throw new ArgumentOutOfRangeException(nameof(choice));
        if (choice == 9)
        {
            var a600 = CopperScreenMachinePresets.Apply(current, CopperScreenMachineModel.Amiga600);
            a600.Id = "my-a600";
            a600.SourcePath = null;
            a600.DisplayName = StartChoices[choice];
            // The launcher has no CopperStart or Mini variant for this model.
            // Request a native ROM without transferring the prior system disk.
            var native = CopperScreenBootMethods.Method(current) == CopperScreenBootMethod.KickstartRom && !current.ExternalFull && !current.ExternalMini;
            a600.KickstartSource = CopperScreenKickstartSource.KickstartRom;
            a600.WhdLoadFull = false;
            if (!native)
            {
                a600.RomVersion = KickstartVersion.Kickstart20;
                a600.KickstartRomPath = null;
                Array.Clear(a600.DriveDiskPaths);
                Array.Fill(a600.DriveWriteProtected, true);
            }
            if (!native || !current.Chipset.A600)
            {
                a600.HardDrives.Clear();
                a600.HostDirectories.Clear();
            }
            return a600;
        }
        var model = choice >= 6 ? choice - 6 : choice >= 4 ? choice - 4 : Math.Min(choice, 2);
        var draft = CopperScreenMachinePresets.Apply(current, (CopperScreenMachineModel)model);
        var hasSelectedNativeRom = (!current.ExternalFull || model == (int)CopperScreenMachineModel.Amiga1200) && current.KickstartSource is (CopperScreenKickstartSource.KickstartRom or CopperScreenKickstartSource.Kickstart13Rom or CopperScreenKickstartSource.Kickstart31Rom) &&
            !string.IsNullOrWhiteSpace(current.KickstartRomPath);
        draft.Id = choice >= 6 ? "my-" + new[] { "a500", "a500-plus", "a1200" }[model] + "-minimal" : choice >= 3 ? "my-" + new[] { "a500", "a500-plus", "a1200" }[model] + "-copperos" : "my-" + new[] { "a500", "a500-plus", "a1200" }[choice];
        draft.DisplayName = StartChoices[choice];
        draft.SourcePath = null;
        draft.RomVersion = choice >= 6 ? KickstartVersion.CopperStartMini
            : hasSelectedNativeRom ? current.RomVersion : CopperScreenMachinePresets.RecommendedKickstartVersion((CopperScreenMachineModel)model);
        draft.KickstartSource = choice switch { >= 6 => CopperScreenKickstartSource.MinimalDiskBoot, >= 3 => CopperScreenKickstartSource.CopperStart, _ => CopperScreenKickstartSource.KickstartRom };
        draft.KickstartRomPath = choice < 3 && hasSelectedNativeRom ? current.KickstartRomPath : null;
        draft.HardDrives.Clear();
        draft.HostDirectories.Clear();
        if (choice >= 3 || current.KickstartSource == CopperScreenKickstartSource.CopperStart)
        {
            Array.Clear(draft.DriveDiskPaths);
            Array.Fill(draft.DriveWriteProtected, true);
        }
        if (choice >= 3)
        {
            draft.RtcEnabled = false;
            draft.FloppyDriveCount = 1;
            draft.Input = draft.Input.WithPortAssignment(1, CopperScreenControllerProfile.Mouse.Id)
                .WithPortAssignment(2, CopperScreenControllerProfile.None.Id);
        }
        return draft;
    }

    public static string RomGuidance(CopperScreenSettingsDraft draft) => draft.KickstartSource == CopperScreenKickstartSource.CopperStart
        ? !CopperScreenBootMethods.CopperStartEnabled ? "CopperStart is not enabled in this build. Choose a Kickstart ROM."
        : draft.Chipset.DisplayChip == DisplayChipModel.AgaLisa
            ? "Licensed CopperStart ROM and CopperOS system disk included with this edition."
            : "Licensed CopperStart ROM included with this edition. A500/A500+ compatibility is experimental."
        : draft.ExternalFull ? "CopperStart Full uses a PAL A1200 with 2 MiB Chip RAM and one floppy drive."
        : draft.ExternalMini ? "CopperStart Mini boots floppy disks on a PAL A500, A500+ or A1200."
        : draft.KickstartSource == CopperScreenKickstartSource.MinimalDiskBoot
            ? CopperScreenBundledMiniRom.Included ? "" : CopperScreenBundledMiniRom.UnavailableMessage
        : CopperScreenMachinePresets.Identify(draft) switch
        {
            CopperScreenMachineModel.Amiga500 => "Recommended for Amiga 500: Kickstart 1.3. Other supported versions are accepted; compatibility varies.",
            CopperScreenMachineModel.Amiga600 => "Choose Kickstart 2.05 revision 37.350 for native IDE. Attach a whole hard disk on unit 0 in Storage to start an Amiga 600HD.",
            CopperScreenMachineModel.Amiga500Ecs => "Recommended for Amiga 500+: Kickstart 2.04. Other supported versions are accepted; compatibility varies.",
            _ => "Recommended for Amiga 1200: Kickstart 3.1. Other supported versions are accepted; compatibility varies."
        };

    public static CopperScreenSettingsDraft SelectCopperOsHdf(CopperScreenSettingsDraft current, string path)
    {
        // This simple launcher uses the qualified CopperOS image geometry. Other
        // partition layouts remain configurable through the hard-disk settings.
        using var file = File.OpenRead(path);
        Span<byte> signature = stackalloc byte[4];
        file.ReadExactly(signature);
        if (file.Length != 8 * 1024 * 1024 || !signature.SequenceEqual("DOS\u0001"u8))
            throw new InvalidDataException("Choose the CopperOS 8 MiB FFS HDF. For other hard-disk layouts, use Configure Amiga.");
        var draft = current.Clone();
        draft.HardDrives.Clear();
        draft.HardDrives.Add(CopperScreenHardfileSettings.Ffs(0, path, true, "DH0:2:32:0:255"));
        return draft;
    }
    public const string ContentGuidance = "Choose your Amiga. Native Amiga options need your own Kickstart ROM; floppy disks are optional. CopperOS includes everything needed to start.";
    public const string CopperOsGuidance = "Choose the matching CopperStart ROM first, then create a workspace from the qualified CopperOS system image. Your original stays unchanged. Resume a workspace to keep its files and settings. Uninstalling removes app data; use Export workspace to keep a copy elsewhere.";
    public const string GuestHelp = "CopperOS HDF opens its desktop after around 25 seconds. Choose Files, Editor or About; Tab/arrows select and Enter opens. Older CopperOS floppy previews start at a Shell prompt, where Demo runs the demonstration. Click the display to type; F10 releases captured input. Pause, Restart and Stop are above the display.";

    public static CopperScreenSettingsDraft CopperStart(CopperScreenSettingsDraft current)
    {
        var draft = CopperScreenMachinePresets.Apply(current, CopperScreenMachineModel.Amiga500);
        draft.Id = "my-copperstart";
        draft.DisplayName = "My CopperStart preview";
        draft.SourcePath = null;
        draft.KickstartSource = CopperScreenKickstartSource.CopperStart;
        draft.RomVersion = KickstartVersion.Kickstart13;
        draft.FloppyDriveCount = 1;
        draft.HardDrives.Clear(); draft.HostDirectories.Clear();
        Array.Clear(draft.DriveDiskPaths);
        Array.Fill(draft.DriveWriteProtected, true);
        if (current.KickstartSource != CopperScreenKickstartSource.CopperStart) draft.KickstartRomPath = null;
        return draft;
    }

    public static CopperScreenSettingsDraft Workspace(CopperScreenSettingsDraft current, string userData, string id, string? seed)
    {
        // Validate firmware before creating user data. Never use an alternate ROM or fallback.
        _ = CopperScreenCopperStartRom.Read(current.KickstartRomPath);
        var image = CopperOsWorkspace.Prepare(userData, id, seed);
        CopperOsWorkspace.ValidateOwnership(image);
        using (CopperOsWorkspace.Open(image)) { } // Check readability, integrity and exclusive ownership now.
        var draft = CopperStart(current);
        draft.Id = "copperos-" + id;
        draft.DisplayName = "CopperOS · " + id;
        draft.DriveDiskPaths[0] = image;
        draft.DriveWriteProtected[0] = false;
        // A game profile's WASD bindings must not swallow Shell command text.
        draft.Input = draft.Input.WithPortAssignment(1, CopperScreenControllerProfile.Mouse.Id)
            .WithPortAssignment(2, CopperScreenControllerProfile.None.Id);
        return draft;
    }

    public static string[] Workspaces(string userData)
    {
        var root = Path.Combine(userData, "CopperOS", "Workspaces");
        return Directory.Exists(root) ? Directory.EnumerateDirectories(root)
            .Select(Path.GetFileName).OfType<string>().Where(n => !n.StartsWith('.'))
            .Order(StringComparer.OrdinalIgnoreCase).ToArray() : [];
    }

    public static string? DiagnosticRom(string baseDirectory)
    {
#if COPPERSCREEN_INSTALLED_TESTS
        var path = Path.Combine(baseDirectory, "Diagnostics", "GuestProof", "CopperStart-DiskBoot.rom");
        return File.Exists(path) ? path : null;
#else
        return null; // Shipping admission is explicit; never discover arbitrary local proof assets.
#endif
    }
    public static bool IsWorkspacePath(string? path, string userData)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;
        var root = Path.GetFullPath(Path.Combine(userData, "CopperOS", "Workspaces")) + Path.DirectorySeparatorChar;
        return Path.GetFullPath(path).StartsWith(root, StringComparison.OrdinalIgnoreCase)
            && Path.GetFileName(path).Equals("System.adf", StringComparison.OrdinalIgnoreCase);
    }
    public static string? DiagnosticSeed(string baseDirectory)
    {
#if COPPERSCREEN_INSTALLED_TESTS
        var path = Path.Combine(baseDirectory, "Diagnostics", "GuestProof", "System.adf");
        return File.Exists(path) ? path : null;
#else
        return null;
#endif
    }
}
