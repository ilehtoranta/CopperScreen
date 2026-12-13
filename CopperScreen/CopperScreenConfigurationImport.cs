using System.Globalization;
using System.Text.RegularExpressions;
using CopperMod.Amiga.Lightweight;

namespace CopperScreen;

internal sealed record CopperScreenConfigurationImport(CopperScreenSettingsDraft Draft, CopperScreenLaunchMedia Media,
    string[] Warnings, string[] Errors, CopperScreenCd32Launch? Cd32)
{
    internal static CopperScreenConfigurationImport Read(string file, CopperScreenSettingsDraft current)
    {
        file = Path.GetFullPath(file);
        var directory = Path.GetDirectoryName(file)!;
        if (new FileInfo(file).Length > 4 * 1024 * 1024) throw new InvalidDataException("The UAE configuration exceeds 4 MiB.");
        var fs = Path.GetExtension(file).Equals(".fs-uae", StringComparison.OrdinalIgnoreCase);
        var fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var warnings = new List<string>();
        var errors = new List<string>();
        var section = true;
        foreach (var raw in File.ReadLines(file))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line[0] is ';' or '#') continue;
            if (line[0] == '[' && line[^1] == ']')
            {
                section = line.Equals("[fs-uae]", StringComparison.OrdinalIgnoreCase);
                if (!section) warnings.Add("Skipped section " + line);
                continue;
            }
            if (!section) continue;
            var separator = line.IndexOf('=');
            if (separator <= 0) { warnings.Add("Unrecognized line in setup."); continue; }
            var key = line[..separator].Trim().ToLowerInvariant();
            var value = line[(separator + 1)..].Trim();
            if (value.Length >= 2 && value[0] == '"' && value[^1] == '"') value = value[1..^1];
            if (fields.ContainsKey(key)) warnings.Add($"Repeated {key}. The last value is used.");
            fields[key] = value;
        }

        string? Take(string key) => fields.Remove(key, out var value) && !string.IsNullOrWhiteSpace(value) ? value : null;
        int? Number(string key, int scale = 1)
        {
            var text = Take(key);
            if (text == null) return null;
            if (int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) &&
                n >= 0 && n <= int.MaxValue / scale) return n * scale;
            errors.Add($"Invalid {key} value {text}.");
            return null;
        }

        string? MediaPath(string? text)
        {
            if (text == null) return null;
            var slash = Path.DirectorySeparatorChar;
            var name = text.Replace('\\', slash).Replace('/', slash);
            if (fs && name.StartsWith("$config" + slash, StringComparison.OrdinalIgnoreCase))
                name = name[8..].TrimStart(slash);
            if (name.Length == 0 || name.StartsWith(new string(slash, 2), StringComparison.Ordinal) ||
                text.Contains("://", StringComparison.Ordinal) || name.StartsWith('$') || name.StartsWith('%') ||
                (!OperatingSystem.IsWindows() && name.Length > 1 && name[1] == ':'))
            {
                errors.Add($"Choose a local path for {text}.");
                return null;
            }
            // Accept both literal and doubled separators from setup files.
            name = name.Replace(new string(slash, 2), slash.ToString(), StringComparison.Ordinal);
            var inZip = CopperScreenDiskImageArchive.TrySplitEntryPathRaw(name, out var archive, out var entry);
            var path = Path.GetFullPath(inZip ? archive : name, directory);
            if (inZip) path = CopperScreenDiskImageArchive.CreateEntryPath(path, entry);
            else
            {
                // Some setups use the archive as a directory. Only interpret
                // this spelling when the prefix names an actual ZIP file.
                for (var start = 0; ; )
                {
                    var index = path.IndexOf(".zip" + slash, start, StringComparison.OrdinalIgnoreCase);
                    if (index < 0) break;
                    start = index + 4;
                    if (!File.Exists(path[..start])) continue;
                    path = CopperScreenDiskImageArchive.CreateEntryPath(path[..start], path[(start + 1)..]);
                    break;
                }
            }
            if (!CopperScreenDiskImageArchive.DiskPathExists(path)) errors.Add("Missing file — " + path);
            return path;
        }

        string? FloppyPath(string? value)
        {
            var path = MediaPath(value);
            if (path == null || !File.Exists(path) ||
                !CopperScreenDiskImageArchive.TryReadDiskSet(path, out var set, out var error)) return path;
            if (error != null) errors.Add(error);
            else if (set?.Entries.Count == 1) return set.Entries[0].ReferencePath;
            else if (set?.Entries.Count > 1) errors.Add($"ZIP has multiple floppy images. Specify the member in {path}.");
            else errors.Add("No floppy images in " + path);
            return path;
        }

        var profile = Take(fs ? "amiga_model" : "quickstart") ?? Take("model");
        var compatibility = fs ? null : Take("chipset_compatible");
        var requested = (profile ?? compatibility)?.Split(',')[0].Trim().ToUpperInvariant();
        if (profile != null && compatibility != null && !string.Equals(requested, compatibility, StringComparison.OrdinalIgnoreCase))
            warnings.Add($"Using {requested} instead of chipset compatibility {compatibility}.");
        var chipset = Take("chipset")?.ToLowerInvariant();
        var cpu = Take("cpu_model");
        var cd = requested == "CD32";
        CopperScreenMachineModel? knownMachine = requested switch
        {
            "A500" or "500" => CopperScreenMachineModel.Amiga500,
            "A600" or "A600HD" or "600" => CopperScreenMachineModel.Amiga600,
            "A500+" or "A500PLUS" or "500+" => CopperScreenMachineModel.Amiga500Ecs,
            "CD32" or "1200" or "A1200" => CopperScreenMachineModel.Amiga1200,
            _ => null
        };
        var machine = knownMachine ?? (chipset switch
        {
            "aga" => CopperScreenMachineModel.Amiga1200,
            "ecs" or "ecs_denise" => CopperScreenMachineModel.Amiga500Ecs,
            _ => CopperScreenMachineModel.Amiga500
        });
        if (requested != null && knownMachine == null)
            errors.Add($"Unsupported machine {requested}.");
        if (chipset != null && chipset is not ("aga" or "ecs" or "ecs_agnus" or "ecs_denise" or "ocs"))
            warnings.Add("Unsupported chipset " + chipset);
        var draft = CopperScreenMachinePresets.Apply(current, machine);
        draft.Id = "imported-game";
        draft.DisplayName = Path.GetFileNameWithoutExtension(file);
        draft.SourcePath = null;
        draft.HardDrives.Clear();
        draft.HostDirectories.Clear();
        draft.WhdLoadFull = false;
        Array.Clear(draft.DriveDiskPaths);
        Array.Fill(draft.DriveWriteProtected, true);
        Array.Clear(draft.FloppyDriveTypes);
        if (cpu != null && (machine == CopperScreenMachineModel.Amiga1200 ? cpu != "68020" : cpu != "68000"))
            warnings.Add($"CPU {cpu} ignored. Using the machine's standard processor.");
        draft.ChipRamKb = Number(fs ? "chip_memory" : "chipmem_size", fs ? 1 : 512) switch
        {
            0 when !fs => 256,
            { } chip => chip,
            _ => draft.ChipRamKb
        };
        draft.PseudoFastRamKb = Number(fs ? "slow_memory" : "bogomem_size", fs ? 1 : 256) ?? draft.PseudoFastRamKb;
        var fast = Number(fs ? "fast_memory" : "fastmem_size", fs ? 1 : 1024);
        if (!fs && Number("fastmem_size_k") is { } kib)
        {
            if (fast > 0) warnings.Add("Both Fast RAM sizes are set. Using fastmem_size_k.");
            fast = kib;
        }
        draft.RealFastRamKb = fast ?? draft.RealFastRamKb;
        if (machine == CopperScreenMachineModel.Amiga500 &&
            (chipset == "ecs_agnus" || (chipset == null && draft.ChipRamKb == 1024)))
            draft.Chipset = draft.Chipset with { DmaChip = DmaChipModel.Agnus8372A };
        try
        {
            LightweightAgnus.ValidateMemory(CopperScreenLightweightSession.GetAgnusModel(draft.Chipset.DmaChip),
                checked(draft.ChipRamKb * 1024), checked(draft.PseudoFastRamKb * 1024));
            if (draft.RealFastRamKb > CopperScreenMachinePresets.MaximumFastRamKb(draft.CpuBackend) ||
                !LightweightA500Configuration.IsSupportedFastRamSize(checked(draft.RealFastRamKb * 1024)))
                errors.Add($"Unsupported Fast RAM size for this machine ({draft.RealFastRamKb} KiB).");
        }
        catch (ArgumentException ex) { errors.Add(ex.Message); }
        catch (OverflowException) { errors.Add("The requested RAM size is too large."); }
        var rom = MediaPath(Take(fs ? "kickstart_file" : "kickstart_rom_file"));
        if (rom != null)
        {
            draft.KickstartSource = CopperScreenKickstartSource.KickstartRom;
            draft.KickstartRomPath = rom;
            draft.RomVersion = CopperScreenMachinePresets.RecommendedKickstartVersion(machine);
        }

        CopperScreenCd32Launch? console = null;
        var images = new List<string>();
        if (cd)
        {
            var image = Take(fs ? "cdrom_drive_0" : "cdimage0");
            if (!fs && image != null && image.LastIndexOf(',') is var suffix && suffix > image.LastIndexOf('.'))
            {
                var mode = image[(suffix + 1)..];
                if (mode.Length > 0 && !mode.Equals("image", StringComparison.OrdinalIgnoreCase))
                    warnings.Add($"Ignoring CD drive option {mode}.");
                image = image[..suffix].Trim('"');
            }
            var disc = MediaPath(image);
            var ext = MediaPath(Take(fs ? "kickstart_ext_file" : "kickstart_ext_rom_file"));
            var enabled = Take(fs ? "uae_cd32fmv" : "cd32fmv")?.ToLowerInvariant();
            var board = Take(fs ? "uae_cd32fmv_rom_file" : "cd32fmv_rom_file");
            if (enabled is "1" or "yes" or "true")
            {
                board ??= Take(fs ? "uae_cart_file" : "cart_file");
                if (board == null) warnings.Add("The FMV board needs a cartridge ROM. Choose one before playback.");
            }
            else if (enabled is "0" or "no" or "false") board = null;
            else if (enabled != null) warnings.Add($"Unrecognized FMV option {enabled}.");
            var fmv = MediaPath(board);
            if (fmv != null && draft.RealFastRamKb > 4096) errors.Add("CD32 FMV supports up to 4 MiB Fast RAM.");
            if (disc != null)
            {
                images.Add(disc);
                if (CopperScreenDiskImageArchive.DiskPathExists(disc) &&
                    CopperScreenCd32Launch.CheckDisc(disc) is { } problem) errors.Add(problem);
            }
            if (rom == null) errors.Add("CD32 requires a system ROM.");
            if (disc == null) errors.Add("Choose a CD32 image.");
            var ntsc = Take("ntsc")?.ToLowerInvariant() is "true" or "1" or "yes";
            console = new(rom ?? "", ext, disc, ntsc ? LightweightCd32Region.Ntsc : LightweightCd32Region.Pal, draft.RealFastRamKb, fmv);
        }
        else
        {
            var count = Number(fs ? "floppy_drive_count" : "nr_floppies");
            if (count is < 1 or > 4) errors.Add("Use one to four floppy drives.");
            draft.FloppyDriveCount = count is >= 1 and <= 4 ? count.Value : 1;
            for (var drive = 0; drive < 4; drive++)
            {
                var path = FloppyPath(Take(fs ? $"floppy_drive_{drive}" : $"floppy{drive}"));
                if (path == null) continue;
                if (drive >= count)
                {
                    warnings.Add($"DF{drive} is disabled. Keeping its disk in the swap list.");
                    images.Add(path);
                    continue;
                }
                draft.FloppyDriveCount = Math.Max(draft.FloppyDriveCount, drive + 1);
                draft.DriveDiskPaths[drive] = path;
                images.Add(path);
            }
            var pattern = fs ? @"^floppy_image_([0-9]{1,3})$" : @"^diskimage([0-9]{1,3})$";
            var swaps = fields.Keys.Select(key => Regex.Match(key, pattern, RegexOptions.CultureInvariant))
                .Where(m => m.Success).OrderBy(m => int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture)).ToArray();
            var known = images.Select(CopperScreenGameLibrary.Canonical).ToHashSet(StringComparer.Ordinal);
            foreach (var match in swaps)
                if (FloppyPath(Take(match.Value)) is { } path && known.Add(CopperScreenGameLibrary.Canonical(path)))
                    images.Add(path);
            if (images.Count == 0) errors.Add("The configuration has no boot disk.");
            else if (!draft.DriveDiskPaths.Any(path => path != null))
            {
                draft.DriveDiskPaths[0] = images[0];
                warnings.Add("No disk is mounted. Starting with the first swap disk in DF0.");
            }
            if (images.Count > 256) errors.Add("At most 256 images can be imported.");
            foreach (var path in images)
                if (!MainWindow.IsSupportedDiskDrop(path)) errors.Add("Unsupported disk image — " + path);
        }
        foreach (var key in fields.Keys) warnings.Add("Not imported — " + key);
        return new(draft, new(cd ? CopperScreenLaunchKind.CompactDisc : CopperScreenLaunchKind.Floppy, [.. images]),
            [.. warnings], [.. errors], console);
    }
}
