using System.Buffers.Binary;
using System.IO.Compression;
using System.Text.Json;

namespace CopperScreen;

internal enum CopperScreenRomKind { Kickstart, Cd32, Cd32Extended, Cd32Combined, Fmv, CopperStartMini, CopperStartFull }

internal enum KickstartTarget { Unspecified, A1200, A4000, A500Family }

internal sealed record CopperScreenRomEntry(string Path, CopperScreenRomKind Kind, KickstartVersion Version,
    int Major, int Revision, string? Identity = null, bool KnownDump = false,
    KickstartTarget Target = KickstartTarget.Unspecified)
{
    public override string ToString() => $"{Identity ?? $"{Kind} {Major}.{Revision}"}   {CopperScreenDiskImageArchive.GetDisplayName(Path)}";

    internal bool IsCopperStart => Kind is CopperScreenRomKind.CopperStartMini or CopperScreenRomKind.CopperStartFull;

    internal CopperScreenMachineModel PreferredModel(CopperScreenMachineModel current) =>
        Kind == CopperScreenRomKind.CopperStartFull ? CopperScreenMachineModel.Amiga1200 :
        Kind == CopperScreenRomKind.CopperStartMini && current == CopperScreenMachineModel.Amiga600
            ? CopperScreenMachineModel.Amiga500 : current;

    internal bool Fits(CopperScreenMachineModel machine)
    {
        if (IsCopperStart) return machine == PreferredModel(machine);
        if (Kind != CopperScreenRomKind.Kickstart || Target == KickstartTarget.A4000) return false;
        if (Target == KickstartTarget.A1200) return machine == CopperScreenMachineModel.Amiga1200;
        if (Target == KickstartTarget.A500Family) return machine != CopperScreenMachineModel.Amiga1200;
        return machine switch
        {
            CopperScreenMachineModel.Amiga600 => (Major == 37 && Revision >= 299) || Major is 39 or 40,
            CopperScreenMachineModel.Amiga1200 => Version is KickstartVersion.Kickstart30 or KickstartVersion.Kickstart31,
            _ => Version is KickstartVersion.Kickstart13 or KickstartVersion.Kickstart20 or KickstartVersion.Kickstart31
        };
    }
}

internal sealed record CopperScreenRomLibrary(string Root, CopperScreenRomEntry[] Images, string[] Warnings)
{
    internal static CopperScreenRomLibrary Empty { get; } = new("", [], []);

    internal void Save(string userData)
        => CopperScreenUserData.WriteAtomically(Path.Combine(userData, "rom-index.json"), JsonSerializer.Serialize(this));

    internal static CopperScreenRomLibrary Load(string userData)
    {
        var path = Path.Combine(userData, "rom-index.json");
        if (!File.Exists(path)) return Empty;
        try
        {
            var index = JsonSerializer.Deserialize<CopperScreenRomLibrary>(File.ReadAllText(path));
            return index is { Images: not null, Warnings: not null } &&
                index.Images.All(x => !string.IsNullOrWhiteSpace(x?.Path)) ? index : Empty;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { return Empty; }
    }

    private static bool Candidate(string name, long length) =>
        length is 262144 or 524288 or 1048576 or 262155 or 524299 or 1048587 &&
        Path.GetExtension(name).ToLowerInvariant() is ".rom" or ".bin" or ".kick";

    internal static CopperScreenRomLibrary Scan(string directory, CancellationToken cancellation = default)
    {
        var images = new List<CopperScreenRomEntry>();
        var warnings = new List<string>();
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint,
            IgnoreInaccessible = true, MaxRecursionDepth = 32
        };
        foreach (var file in new DirectoryInfo(directory).EnumerateFiles("*", options))
        {
            cancellation.ThrowIfCancellationRequested();
            try
            {
                if (Candidate(file.Name, file.Length)) Probe(file.FullName);
                else if (file.Extension.Equals(".zip", StringComparison.OrdinalIgnoreCase))
                {
                    using var archive = ZipFile.OpenRead(file.FullName);
                    foreach (var entry in archive.Entries)
                    {
                        cancellation.ThrowIfCancellationRequested();
                        if (Candidate(entry.Name, entry.Length))
                            Probe(CopperScreenDiskImageArchive.CreateEntryPath(file.FullName, entry.FullName));
                    }
                }
            }
            catch (Exception ex) when (IsReadError(ex)) { warnings.Add($"{file.Name} — {ex.Message}"); }
        }
        return new(Path.GetFullPath(directory), images.OrderBy(i => i.Path, StringComparer.OrdinalIgnoreCase).ToArray(), [.. warnings]);

        void Probe(string path)
        {
            try
            {
                var bytes = CopperScreenKickstartRomArchive.ReadRomImage(path,
                    CopperScreenKickstartSource.KickstartRom, KickstartVersion.Kickstart31);
                images.Add(Identify(path, bytes));
            }
            catch (Exception ex) when (IsReadError(ex))
            { warnings.Add($"{CopperScreenDiskImageArchive.GetDisplayName(path)} — {ex.Message}"); }
        }
    }

    private static bool IsReadError(Exception ex) => ex is IOException or UnauthorizedAccessException or
        InvalidDataException or InvalidOperationException or NotSupportedException or ArgumentException;

    internal static CopperScreenRomEntry Identify(string path, ReadOnlySpan<byte> rom)
    {
        if (CopperScreenRomIdentity.IdentifyFirmware(path, rom) is { } identified) return identified;
        if (rom.Length == 262144 && rom[..8].SequenceEqual(new byte[] { 0xd0, 0, 0x50, 0, 0x90, 0, 0x50, 0 }))
        {
            static int Header(ReadOnlySpan<byte> image, int pos) =>
                255 ^ ((image[pos] & 0xF0) | (image[pos + 2] >> 4));
            if (Header(rom, 8) != 0xC0 || Header(rom, 16) != 2 || Header(rom, 20) != 2 ||
                Header(rom, 40) != 0 || Header(rom, 44) != 128)
                throw new InvalidDataException("Invalid CD32 FMV expansion header.");
            return new(path, CopperScreenRomKind.Fmv, KickstartVersion.Kickstart31,
                Header(rom, 24) * 256 + Header(rom, 28), Header(rom, 32) * 256 + Header(rom, 36));
        }
        if (rom.Length == 1048576 && Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(rom)) ==
            "816CE6C5077875850C7D43452230A9BA3A2902DB")
            return new(path, CopperScreenRomKind.Cd32Combined, KickstartVersion.Kickstart31, 40, 60);
        if (rom.Length == 1048576 && Checksum(rom[..524288]) && Checksum(rom[524288..]) &&
            rom[12..16].SequenceEqual(rom[(524288 + 12)..(524288 + 16)]) &&
            BinaryPrimitives.ReadUInt32BigEndian(rom[12..]) == 0x0028003C)
            return new(path, CopperScreenRomKind.Cd32Combined, KickstartVersion.Kickstart31, 40, 60);
        var version = CopperScreenRomIdentity.IdentifyHeaderVersion(rom);
        if (!Checksum(rom))
            throw new InvalidDataException("Kickstart checksum mismatch. Check the image or its rom.key.");
        var major = BinaryPrimitives.ReadUInt16BigEndian(rom[12..]);
        var revision = BinaryPrimitives.ReadUInt16BigEndian(rom[14..]);
        var kind = major == 40 && revision == 60
            ? BinaryPrimitives.ReadUInt32BigEndian(rom[4..]) == 0x00F80002
                ? CopperScreenRomKind.Cd32Extended : CopperScreenRomKind.Cd32
            : CopperScreenRomKind.Kickstart;
        return new(path, kind, version, major, revision);
    }

    private static bool Checksum(ReadOnlySpan<byte> rom)
    {
        ulong sum = 0;
        for (var i = 0; i < rom.Length; i += 4) sum += BinaryPrimitives.ReadUInt32BigEndian(rom[i..]);
        sum = (uint)sum + (sum >> 32);
        return (uint)sum + (sum >> 32) == uint.MaxValue;
    }
}
