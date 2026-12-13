using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.IO.Compression;
using System.Net.Http;
using CopperDisk.FileSystem;

namespace CopperScreen;

internal sealed record CopperScreenWhdLoadSetup(string Rom, string Workbench, string Loader, string Kickstarts,
    bool UseOriginalKickstart = false, string? Game = null, string? Data = null, string? Slave = null)
{
    private static string SettingsPath(string userData) => Path.Combine(userData, "WHDLoad", "setup.json");

    internal static CopperScreenWhdLoadSetup? Load(string userData)
    {
        var path = SettingsPath(userData);
        if (!File.Exists(path)) return null;
        try { return JsonSerializer.Deserialize<CopperScreenWhdLoadSetup>(File.ReadAllText(path)); }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException) { return null; }
    }

    internal void Save(string userData) => CopperScreenUserData.WriteAtomically(SettingsPath(userData), JsonSerializer.Serialize(this));
}

// Offline guest setup for the fixed WHDLoad machine.
internal sealed class CopperScreenWhdLoadLaunch : IDisposable
{
    private static readonly HttpClient DownloadClient = new() { Timeout = TimeSpan.FromSeconds(60) };
    private static readonly Uri OfficialUserPackage = new("https://www.whdload.de/whdload/WHDLoad_usr_small.lha");
    private const int MaximumDownloadedPackageBytes = 16 * 1024 * 1024;
    private readonly DirectoryInfo _staging = Directory.CreateTempSubdirectory("CopperScreen-WHDLoad-");
    private FileStream? _saveLease;
    private (string Image, string Folder, byte[] Initial)? _fullSaves;
    internal sealed record SaveRecovery(string Message, string Path);
    internal SaveRecovery? Recovery { get; private set; }
    private bool _disposed;
    private string _gameRoot = null!;
    private string _inputPath = null!;
    internal IReadOnlyList<string> Slaves { get; private set; } = [];

    internal static bool IsGame(string? path) => path != null &&
        (Path.GetExtension(path).Equals(".slave", StringComparison.OrdinalIgnoreCase) || IsLha(path));

    private static bool IsLha(string path) => Path.GetExtension(path).Equals(".lha", StringComparison.OrdinalIgnoreCase);

    internal static async Task<string> DownloadOfficialLoaderAsync(string userData, CancellationToken cancellation = default)
    {
        using var response = await DownloadClient.GetAsync(OfficialUserPackage, HttpCompletionOption.ResponseHeadersRead, cancellation).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        if (response.RequestMessage?.RequestUri?.Scheme != Uri.UriSchemeHttps)
            throw new InvalidDataException("The WHDLoad download did not remain on a secure connection.");
        if (response.Content.Headers.ContentLength is > MaximumDownloadedPackageBytes)
            throw new InvalidDataException("The WHDLoad package download is larger than expected.");

        await using var input = await response.Content.ReadAsStreamAsync(cancellation).ConfigureAwait(false);
        using var buffer = new MemoryStream();
        var chunk = new byte[65536];
        int read;
        while ((read = await input.ReadAsync(chunk, cancellation).ConfigureAwait(false)) != 0)
        {
            if (buffer.Length > MaximumDownloadedPackageBytes - read)
                throw new InvalidDataException("The WHDLoad package download is larger than expected.");
            await buffer.WriteAsync(chunk.AsMemory(0, read), cancellation).ConfigureAwait(false);
        }
        var package = buffer.ToArray();
        if (package.Length < 7 || package[6] != (byte)'-' || !package.AsSpan(2, 3).SequenceEqual("-lh"u8))
            throw new InvalidDataException("The official WHDLoad download is not a valid LhA package.");

        var destination = Path.Combine(CopperScreenUserData.GetDirectory(userData), "WHDLoad", "WHDLoad_usr_small.lha");
        var destinationDirectory = Path.GetDirectoryName(destination)!;
        CopperScreenAtomicFile.ValidateDestination(destinationDirectory);
        Directory.CreateDirectory(destinationDirectory);
        CopperScreenAtomicFile.Write(destination, package, overwrite: true);
        return destination;
    }

    internal static async Task<CopperScreenWhdLoadLaunch> OpenAsync(string path, CancellationToken cancellation = default)
    {
        path = Path.GetFullPath(path);
        if (!IsGame(path)) throw new ArgumentException("Choose an installed .slave or a .lha archive containing the game.");
        var launch = new CopperScreenWhdLoadLaunch { _inputPath = path };
        try
        {
            launch._gameRoot = Path.GetDirectoryName(path)!;
            if (IsLha(path))
            {
                launch._gameRoot = Path.Combine(launch._staging.FullName, "Game");
                var files = await CopperScreenLhaArchive.ExtractAsync(path, launch._gameRoot, cancellation).ConfigureAwait(false);
                launch.Slaves = files
                    .Where(file => Path.GetExtension(file).Equals(".slave", StringComparison.OrdinalIgnoreCase))
                    .Order(StringComparer.OrdinalIgnoreCase).Select(launch.RelativeName).ToArray();
            }
            else launch.Slaves = [launch.RelativeName(path)];
            if (launch.Slaves.Count == 0) throw new InvalidDataException("The LhA archive contains no WHDLoad slave.");
            return launch;
        }
        catch { launch.Dispose(); throw; }
    }

    internal static string[] MissingFiles(CopperScreenWhdLoadSetup setup, ReadOnlySpan<byte> slave = default)
    {
        var missing = new List<string>();
        if (setup.UseOriginalKickstart && !File.Exists(
            CopperScreenDiskImageArchive.TrySplitEntryPath(setup.Rom, out var archive, out _) ? archive : setup.Rom))
            missing.Add("A1200 Kickstart 3.0 or 3.1");
        if (!File.Exists(setup.Workbench) && !Directory.Exists(setup.Workbench)) missing.Add("Workbench system ADF");
        if (!File.Exists(setup.Loader)) missing.Add("WHDLoad executable or user package");
        if (!string.IsNullOrWhiteSpace(setup.Kickstarts) && !Directory.Exists(setup.Kickstarts))
            missing.Add("Devs/Kickstarts directory");

        // WHDLoad v16 adds a slave-relative pointer to the KickEmu name.
        // v17+ also supports a list of alternatives. Leave the choice to WHDLoad.
        var start = slave.IndexOf("WHDLOADS"u8) - 4;
        if (start >= 0 && slave.Length - start >= 50)
        {
            var header = slave[start..];
            var version = System.Buffers.Binary.BinaryPrimitives.ReadUInt16BigEndian(header[12..]);
            var offset = System.Buffers.Binary.BinaryPrimitives.ReadUInt16BigEndian(header[42..]);
            if (version >= 16 && offset is >= 50 and < 0xffff && offset < header.Length)
            {
                var value = header[offset..];
                var end = value.IndexOf((byte)0);
                if (end is > 0 and <= 107)
                {
                    var kick = Encoding.Latin1.GetString(value[..end]);
                    if (!kick.Any(c => c < 32 || c is '/' or '\\' or ':'))
                    {
                        if (FindChild(setup.Kickstarts, kick) == null) missing.Add("Devs/Kickstarts/" + kick);
                        if (FindChild(setup.Kickstarts, kick + ".RTB") == null) missing.Add("Devs/Kickstarts/" + kick + ".RTB");
                    }
                }
            }
        }
        return [.. missing];
    }

    private static void Preflight(CopperScreenWhdLoadSetup setup, string slave)
    {
        using var input = File.OpenRead(slave);
        var header = new byte[Math.Min(input.Length, 66048)];
        input.ReadExactly(header);
        var missing = MissingFiles(setup, header);
        if (missing.Length > 0)
            throw new InvalidDataException("WHDLoad needs " + string.Join(", ", missing) + ". Check System files.");
    }

    internal async Task<CopperScreenSettingsDraft> PrepareAsync(CopperScreenSettingsDraft current, CopperScreenWhdLoadSetup setup,
        string selectedSlave, string? dataDrawer, string userData, CancellationToken cancellation = default)
    {
        cancellation.ThrowIfCancellationRequested();
        if (!Slaves.Contains(selectedSlave, StringComparer.Ordinal)) throw new ArgumentException("Choose a slave from the selected game.");
        var slave = Path.Combine(_gameRoot, selectedSlave);
        var game = Path.GetDirectoryName(slave)!;
        var name = Path.GetFileName(slave);
        CopperScreenLhaArchive.ValidateGuestName(name);
        var slaveArg = ShellArgument(name);
        RequireHunk(slave, isSlave: true);
        Preflight(setup, slave);
        var dataArg = ResolveDataDrawer(game, dataDrawer);
        var full = !setup.UseOriginalKickstart;
        var version = KickstartVersion.Kickstart31;
        if (full) _ = CopperScreenWhdLoadFirmware.ReadRom(AppContext.BaseDirectory);
        else
        {
            var rom = CopperScreenKickstartRomArchive.ReadNativeRom(setup.Rom, version);
            version = CopperScreenKickstartRomArchive.IdentifyNativeVersion(rom);
            if (version is not (KickstartVersion.Kickstart30 or KickstartVersion.Kickstart31))
                throw new NotSupportedException("Choose an original Amiga 1200 Kickstart 3.0 or 3.1 ROM for WHDLoad.");
        }

        var system = Path.Combine(_staging.FullName, "System");
        StageWorkbench(setup.Workbench, system, cancellation);
        await StageLoaderAsync(setup.Loader, system, cancellation).ConfigureAwait(false);
        if (!string.IsNullOrWhiteSpace(setup.Kickstarts)) StageKickstarts(setup.Kickstarts, system, cancellation);
        if (full) CopperScreenWhdLoadFirmware.StageGuestModules(AppContext.BaseDirectory, FindChild(system, "L") ?? Path.Combine(system, "L"));

        cancellation.ThrowIfCancellationRequested();
        var saves = Path.Combine(userData, "WHDLoad", "Saves");
        CopperScreenAtomicFile.ValidateDestination(saves);
        Directory.CreateDirectory(saves);
        var identity = OperatingSystem.IsWindows() ? _inputPath.ToUpperInvariant() : _inputPath;
        var key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(identity + "\n" + selectedSlave)));
        var saveFolder = Path.Combine(saves, key);
        var lockPath = saveFolder + ".lock";
        CopperScreenAtomicFile.ValidateDestination(saveFolder);
        CopperScreenAtomicFile.ValidateDestination(lockPath);
        _saveLease = new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        Directory.CreateDirectory(saveFolder);

        var initial = full ? SaveContents(saveFolder, cancellation) : null;
        var dataOption = dataArg == null ? "" : " Data=" + dataArg;
        var setupPatches = !full && FindChild(FindChild(system, "C")!, "SetPatch") != null ? "C:SetPatch QUIET\n" : "";
        var gameDrawer = full ? "SYS:Game" : "GAME0:";
        var saveDrawer = full ? "SYS:Saves" : "SAVE0:";
        var startup = setupPatches + "FailAt 21\nMakeDir RAM:ENV\nMakeDir RAM:T\nAssign ENV: RAM:ENV\nAssign T: RAM:T\n" +
            $"Stack 16384\nCD {gameDrawer}\n" +
            $"SYS:C/WHDLoad Slave={slaveArg}{dataOption} SavePath={saveDrawer} SaveDir=Game Preload NoNetwork NoReq NoWriteCache QuitKey=88\n" +
            "If WARN\nEcho \"WHDLoad returned an error. Check the message above.\"\nEndIf\n";
        var scripts = FindChild(system, "S") ?? Directory.CreateDirectory(Path.Combine(system, "S")).FullName;
        var startupPath = FindChild(scripts, "Startup-Sequence") ?? Path.Combine(scripts, "Startup-Sequence");
        File.WriteAllText(startupPath, startup, Encoding.Latin1);

        var hardfile = Path.Combine(_staging.FullName, "System.hdf");
        var capacity = 16L * 1024 * 1024;
        if (full)
        {
            Directory.CreateDirectory(Path.Combine(system, "Game"));
            Directory.CreateDirectory(Path.Combine(system, "Saves"));
            var enumeration = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint };
            foreach (var folder in new[] { game, saveFolder })
                foreach (var file in new DirectoryInfo(folder).EnumerateFiles("*", enumeration))
                {
                    cancellation.ThrowIfCancellationRequested();
                    capacity = checked(capacity + file.Length + file.Length / 32 + 8192);
                }
        }
        capacity = CopperScreenHardDiskSetup.AlignNewCapacity(checked(capacity + 32767));
        CopperScreenHardDiskSetup.Create(hardfile, capacity, null, "DH0", null, null,
            CopperScreenHardDiskSetup.FileSystem.Ffs, "WHDSystem", bootable: true, cancellation: cancellation);
        using (var image = DiskImageSession.Open(hardfile))
        {
            var volume = image.Volumes.Single();
            volume.Mount(cancellation);
            image.Import(volume, volume.Root, Directory.GetFileSystemEntries(system), cancellation);
            if (full)
            {
                ImportDrawer(image, "Game", game, cancellation);
                ImportDrawer(image, "Saves", saveFolder, cancellation, HostNameInterpretation.RestoreEncoded);
            }
        }

        var draft = CopperScreenMachinePresets.Apply(current, CopperScreenMachineModel.Amiga1200);
        draft.Id = "whdload-game";
        draft.DisplayName = Path.GetFileNameWithoutExtension(name);
        draft.Description = string.Empty;
        draft.SourcePath = null;
        draft.KickstartSource = CopperScreenKickstartSource.KickstartRom;
        draft.KickstartRomPath = setup.Rom;
        draft.RomVersion = version;
        CopperScreenMachinePresets.SetCpu(draft, M68kBackendKind.AccurateM68040);
        CopperScreenMachinePresets.SetFastRam(draft, CopperScreenWhdLoadFirmware.FastRamKiB);
        if (full)
        {
            draft.WhdLoadFull = true;
            draft.KickstartSource = CopperScreenKickstartSource.CopperStart;
            draft.KickstartRomPath = null;
        }
        draft.FloppyDriveCount = 1;
        Array.Clear(draft.DriveDiskPaths);
        Array.Fill(draft.DriveWriteProtected, true);
        draft.HardDrives.Clear();
        draft.HardDrives.Add(new(0, hardfile, false, 0, AmigaHardfileMountMode.RigidDiskBlock)
        {
            StateBaseDirectory = Path.Combine(userData, "WHDLoad", "StateBases", key)
        });
        draft.HostDirectories.Clear();
        if (!full)
        {
            draft.HostDirectories.Add(new("GAME0", "WHDGame", game, ReadOnly: true));
            draft.HostDirectories.Add(new("SAVE0", "WHDSaves", saveFolder, ReadOnly: false) { SnapshotOnRestore = true });
        }
        cancellation.ThrowIfCancellationRequested();
        CopperScreenLightweightSession.Validate(draft.ToStartupOptions(AppContext.BaseDirectory));
        if (initial != null)
        {
            if (!initial.AsSpan().SequenceEqual(SaveContents(saveFolder, cancellation)))
                throw new IOException("WHDLoad saves changed during startup. Retry to include the latest files.");
            _fullSaves = (hardfile, saveFolder, initial);
        }
        return draft;
    }

    private static void ImportDrawer(DiskImageSession image, string name, string source, CancellationToken cancellation,
        HostNameInterpretation names = HostNameInterpretation.Literal)
    {
        var files = Directory.GetFileSystemEntries(source);
        if (files.Length == 0) return;
        var volume = image.Volumes.Single();
        volume.Mount(cancellation);
        var drawer = volume.ReadDirectory(volume.Root, cancellation).Single(entry => entry.Name == name);
        image.Import(volume, drawer, files, cancellation, names: names);
    }

    // Compare names and bytes, not timestamps. A round trip through FFS
    // changes timestamp precision and external edits can keep the same date.
    private static byte[] SaveContents(string folder, CancellationToken cancellation = default)
    {
        CopperScreenAtomicFile.ValidateDestination(folder);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        Visit(new DirectoryInfo(folder));
        return hash.GetHashAndReset();

        void Visit(DirectoryInfo directory)
        {
            foreach (var item in directory.EnumerateFileSystemInfos().OrderBy(i => i.Name, StringComparer.Ordinal))
            {
                cancellation.ThrowIfCancellationRequested();
                if ((item.Attributes & FileAttributes.ReparsePoint) != 0)
                    throw new IOException($"WHDLoad saves cannot contain links. Check {item.FullName}.");
                hash.AppendData(SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetRelativePath(folder, item.FullName))));
                if (item is DirectoryInfo subdirectory)
                {
                    hash.AppendData([0]);
                    Visit(subdirectory);
                }
                else
                {
                    hash.AppendData([1]);
                    using var file = File.OpenRead(item.FullName);
                    hash.AppendData(SHA256.HashData(file));
                }
            }
        }
    }

    private static SaveRecovery? SaveDrawer(string hardfile, string saveFolder, byte[] initial)
    {
        using var image = DiskImageSession.Open(hardfile);
        var volume = image.Volumes.Single();
        volume.Mount();
        var drawer = volume.ReadDirectory(volume.Root).Single(entry => entry.Name == "Saves");
        var entries = volume.ReadDirectory(drawer);
        CopperScreenAtomicFile.ValidateDestination(saveFolder);
        var pending = saveFolder + ".new-" + Guid.NewGuid().ToString("N");
        var backup = pending + ".old";
        Directory.CreateDirectory(pending);
        try
        {
            if (entries.Count > 0) DiskTransfer.Extract(volume, entries, pending);
            // A private restore never publishes its own writes. The live
            // HDF may still contain progress made before that restore.
            var changed = SaveContents(pending);
            if (initial.AsSpan().SequenceEqual(changed)) return null;
            CopperScreenAtomicFile.ValidateDestination(saveFolder);
            if (!Directory.Exists(saveFolder)) return Recover();
            var current = SaveContents(saveFolder);
            if (current.AsSpan().SequenceEqual(changed)) return null;
            if (!initial.AsSpan().SequenceEqual(current)) return Recover();

            Directory.Move(saveFolder, backup);
            try
            {
                // Check the actual directory taken out of circulation as well.
                if (!initial.AsSpan().SequenceEqual(SaveContents(backup)))
                {
                    Directory.Move(backup, saveFolder);
                    return Recover();
                }
                Directory.Move(pending, saveFolder);
            }
            catch
            {
                if (Directory.Exists(backup) && !Path.Exists(saveFolder)) Directory.Move(backup, saveFolder);
                throw;
            }
            Directory.Delete(backup, recursive: true);
            return null;

            SaveRecovery Recover()
            {
                var other = saveFolder + ".recovered-" + Guid.NewGuid().ToString("N");
                Directory.Move(pending, other);
                return new("The host save folder changed while the game was running. CopperScreen left it untouched and saved the guest files separately.", other);
            }
        }
        finally { if (Directory.Exists(pending)) Directory.Delete(pending, recursive: true); }
    }

    private string RelativeName(string path) => Path.GetRelativePath(_gameRoot, path);

    private static string? ResolveDataDrawer(string game, string? drawer)
    {
        if (string.IsNullOrWhiteSpace(drawer)) return null;
        var path = game;
        var parts = drawer.Replace('\\', '/').Split('/');
        foreach (var part in parts)
        {
            CopperScreenLhaArchive.ValidateGuestName(part);
            path = FindChild(path, part) ?? throw new DirectoryNotFoundException($"Data drawer '{drawer}' was not found beside the slave.");
            if ((File.GetAttributes(path) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != FileAttributes.Directory)
                throw new IOException("Choose an ordinary game data drawer beside the slave.");
        }
        return ShellArgument(string.Join('/', parts));
    }

    private static string ShellArgument(string value)
    {
        // AmigaDOS expands variables and backtick commands even in quoted arguments.
        if (value.Length == 0 || value.Any(c => c < 32 || c > 255 || c is '"' or '*' or '$' or '`' or ':' or ';' or ','))
            throw new InvalidDataException("Choose a slave and data drawer with names that can be passed safely to the Amiga Shell.");
        return '"' + value + '"';
    }

    private static void StageWorkbench(string path, string system, CancellationToken cancellation)
    {
        if (Path.GetExtension(path).Equals(".zip", StringComparison.OrdinalIgnoreCase))
        {
            using var archive = ZipFile.OpenRead(path);
            var archiveEntries = archive.Entries.Where(entry => !string.IsNullOrEmpty(entry.Name) &&
                Path.GetExtension(entry.Name).Equals(".adf", StringComparison.OrdinalIgnoreCase)).ToArray();
            if (archiveEntries.Length != 1)
                throw new InvalidDataException("Choose a ZIP containing exactly one Workbench ADF.");
            if (archiveEntries[0].Length is not (901120 or 1802240))
                throw new InvalidDataException("The Workbench ADF in the ZIP must be a standard 880 KiB or 1760 KiB image.");
            var extracted = Path.Combine(Path.GetDirectoryName(system)!, "Workbench.adf");
            using (var input = archiveEntries[0].Open())
            using (var output = File.Create(extracted))
                input.CopyTo(output);
            path = extracted;
        }
        else if (Path.GetExtension(path).ToLowerInvariant() is ".gz" or ".adz")
        {
            using var input = File.OpenRead(path);
            using var gzip = new GZipStream(input, CompressionMode.Decompress);
            var expanded = new byte[2 * CopperScreenAdfImage.StandardAdfSize + 1];
            var length = gzip.ReadAtLeast(expanded, expanded.Length, throwOnEndOfStream: false);
            if (length is not (CopperScreenAdfImage.StandardAdfSize or 2 * CopperScreenAdfImage.StandardAdfSize))
                throw new InvalidDataException("The compressed Workbench ADF must be a standard 880 KiB or 1760 KiB image.");
            path = Path.Combine(Path.GetDirectoryName(system)!, "Workbench.adf");
            using var output = File.Create(path);
            output.Write(expanded.AsSpan(0, length));
        }
        if (!Path.GetExtension(path).Equals(".adf", StringComparison.OrdinalIgnoreCase) || new FileInfo(path).Length is not (901120 or 1802240))
            throw new InvalidDataException("Choose the Workbench system disk as a standard ADF.");
        Directory.CreateDirectory(system);
        using var image = DiskImageSession.Open(path);
        if (image.Volumes.Count != 1) throw new InvalidDataException("Choose the Workbench system floppy.");
        var volume = image.Volumes[0];
        volume.Mount(cancellation);
        var entries = volume.ReadDirectory(volume.Root, cancellation);
        DiskTransfer.Extract(volume, entries, system, cancellationToken: cancellation);
        var commands = FindChild(system, "C");
        if (commands == null || new[] { "Assign", "MakeDir", "LoadWB" }.Any(command => FindChild(commands, command) == null))
            throw new InvalidDataException("The ADF does not contain the Workbench startup commands. Choose the Workbench system disk.");
    }

    private async Task StageLoaderAsync(string path, string system, CancellationToken cancellation)
    {
        if (IsLha(path))
        {
            var files = await CopperScreenLhaArchive.ExtractAsync(path, Path.Combine(_staging.FullName, "Loader"), cancellation).ConfigureAwait(false);
            var candidates = files.Where(file => Path.GetFileName(file).Equals("WHDLoad", StringComparison.OrdinalIgnoreCase)).ToArray();
            if (candidates.Length != 1) throw new InvalidDataException("Choose an official WHDLoad user package containing one WHDLoad executable.");
            path = candidates[0];
        }
        RequireHunk(path, isSlave: false);
        var commands = FindChild(system, "C")!;
        File.Copy(path, FindChild(commands, "WHDLoad") ?? Path.Combine(commands, "WHDLoad"), overwrite: true);
        var vfs = FindChild(Path.GetDirectoryName(path)!, "WHDLoad.VFS");
        if (vfs != null && File.Exists(vfs))
            File.Copy(vfs, FindChild(commands, "WHDLoad.VFS") ?? Path.Combine(commands, "WHDLoad.VFS"), overwrite: true);
    }

    private static void StageKickstarts(string path, string system, CancellationToken cancellation)
    {
        var devs = FindChild(system, "Devs") ?? Directory.CreateDirectory(Path.Combine(system, "Devs")).FullName;
        var kickstarts = FindChild(devs, "Kickstarts") ?? Directory.CreateDirectory(Path.Combine(devs, "Kickstarts")).FullName;
        foreach (var file in new DirectoryInfo(path).EnumerateFiles())
        {
            cancellation.ThrowIfCancellationRequested();
            if (!file.Name.StartsWith("kick", StringComparison.OrdinalIgnoreCase)) continue;
            CopperScreenLhaArchive.ValidateGuestName(file.Name);
            if ((file.Attributes & FileAttributes.ReparsePoint) != 0 || file.Length > 2 * 1024 * 1024)
                throw new InvalidDataException("Choose ordinary Kickstart image and relocation files in the Kickstarts drawer.");
            File.Copy(file.FullName, FindChild(kickstarts, file.Name) ?? Path.Combine(kickstarts, file.Name), overwrite: true);
        }
    }

    private static string? FindChild(string folder, string name) => Directory.Exists(folder)
        ? Directory.EnumerateFileSystemEntries(folder).SingleOrDefault(path => Path.GetFileName(path).Equals(name, StringComparison.OrdinalIgnoreCase))
        : null;

    private static void RequireHunk(string path, bool isSlave)
    {
        using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        Span<byte> prefix = stackalloc byte[512];
        var bytes = prefix[..input.ReadAtLeast(prefix, prefix.Length, false)];
        if (!bytes.StartsWith(new byte[] { 0, 0, 3, 0xf3 }) || isSlave && bytes.IndexOf("WHDLOADS"u8) < 0)
            throw new InvalidDataException(isSlave ? "The selected file is not a WHDLoad slave executable." : "Choose the Amiga WHDLoad executable or its user package.");
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try
        {
            if (_fullSaves is { } saves) Recovery = SaveDrawer(saves.Image, saves.Folder, saves.Initial);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or NotSupportedException)
        {
            Recovery = new("Could not export WHDLoad saves. Keep the system disk and any adjacent journal together. " + ex.Message,
                _fullSaves!.Value.Image);
            System.Diagnostics.Trace.WriteLine($"{Recovery.Message} {Recovery.Path}");
            return;
        }
        finally { _saveLease?.Dispose(); _fullSaves = null; }
        try { _staging.Delete(recursive: true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        { System.Diagnostics.Trace.WriteLine($"Could not remove the temporary WHDLoad session: {ex.Message}"); }
    }
}
