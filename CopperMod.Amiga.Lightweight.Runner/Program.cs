using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Reflection;
using CopperMod.Amiga.Lightweight;
using CopperDisk;
using Copper68k;

if (args.Contains("--help"))
{
    Console.WriteLine("""
        Lightweight runner: --rom <ROM> [--frames <count>] [--disk <ADF/IPF/SCP>]
          ROM may be a standard reset image or a 1 MiB CopperStart pair (E00000 bank, then F80000 bank).
          Amiga Forever ROMs use the matching rom.key beside the ROM or ZIP.
        --rom-sha256 <ROM>
          Print the decoded SHA-256 without starting a machine. Select ZIP entries with archive.zip#/entry.
        --inspect-field <N> <new JSON file>
          Record DMA and executed Copper instructions for one absolute field (1-based, after warmup).
        --load-state <file> --save-state <new file>
          Resume at a field boundary against the same ROMs and media. Script field numbers stay absolute.
          --frames counts additional fields. Save files are created after measurement and must not exist.
        --writable-drive <drive> --export-adf <drive> <path>
          Explicit ADF export after execution. Restored sessions require a new destination.
        --cd32 [--video-standard <pal|ntsc>] --rom <stock CD32 or CopperStart Full ROM>
          Experimental CD32. For split ROMs add --extended-rom <path>. --fast-ram-kib adds optional Zorro II Fast RAM.
          Use --nvram <path> for persistent saves. Restoring a state keeps the EEPROM private.
          --export-nvram <new file> saves a separate copy, including after restore.
          --cd-trace samples the CD32 command queues after each field.
          --signal-probe prints per-field A/V checks for cue and resume comparisons.
          --fmv-rom <path> fits the CD32 FMV cartridge. --fmv-trace logs bounded device events.
          --cd <image> mounts ISO or Mode 1/2 BIN/IMG, CUE, or ZIP containing a disc and its tracks.
          Use archive.zip#/path/to/disc.cue when a ZIP contains multiple discs. --cd-turbo accelerates data reads.
        --hdf-ffs <existing-image> <DEVICE:HEADS:BLOCKS-PER-TRACK:FIRST-CYLINDER:LAST-CYLINDER>
          One explicit FFS/DOS1 partition, 512-byte blocks, inclusive cylinders; TD64 supports offsets above 4 GiB.
          Read-only by default. Use --hdf-ffs-writable to allow direct backing-file writes.
          Example: --hdf-ffs disk.hdf DH0:2:32:4:58
        --hdf <image> / --hdf-ro <image>: attach a raw HDF or VHD with automatic RDB/OFS detection for native Kickstart.
          The legacy --hdf runner option permits writes; --hdf-ro protects the image.
        --hdf-rdb <existing-image>: require the image's RDB partition table; read-only by default.
          Use --hdf-rdb-writable to allow direct writes. The Full CopperStart pair mounts OFS/FFS and SFS partitions
          using TD64 offsets above 4 GiB and selects the highest signed boot priority stored in the RDB.
        --drives <1..4> --drive-type <0..3> <DD|HD>
        --floppy-timing-seed <0..3> <uint32> varies spindle phase and READY delay reproducibly.
        --floppy-phase-ccks <0..3> <count> sets the starting color clocks since index.
        --floppy-ready-cycles <0..3> <count> sets the READY delay in motherboard CPU cycles.
          Explicit values override their corresponding seeded value independently.
        --a600 [--chip-ram-kib 1024|2048] [--ide <HDF> | --ide-writable <HDF>] [--ide-cf] [--ata-trace]
        --agnus 8372a --chip-ram-kib 1024 --slow-ram-kib 512
          PAL 8372A with 1 MiB Chip RAM and a separate 512 KiB Slow RAM bank at $C00000.
        --robocop3-dongle fits the original dongle to controller port 2.
        --cpu 68040 --jit --cpu-clock-multiplier <power-of-two>
          Optional accelerated CPU clock and zero-wait Fast RAM and ROM with the original motherboard clock.
        --boot-probe <directory> --boot-probe-extended --boot-probe-storage
        --boot-probe-interval <n> --boot-probe-fields <additional field numbers separated by commas>
          Optional diagnostic backing-file snapshots before disposal; observing storage does not flush it.
        --startup-diagnostic --rom <ROM>
          Optionally set --startup-ram <default|zero|ff|aa55|uint32 seed> for Chip, Slow and Fast RAM.
          --startup-delay-cycles <count> delays the first CPU instruction within the first motherboard field.
          --startup-input-delay-fields <count> shifts all --input-script entries to later fields.
        See docs/COPPERSTART_APP.md for the qualified CopperStart ROM and machine settings.
        """);
    return;
}

if (args is ["--rom-sha256", var imagePath])
{
    try
    {
        Console.WriteLine(Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(ReadRom(imagePath))));
    }
    catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or
        ArgumentException or NotSupportedException)
    {
        Console.Error.WriteLine(ex.Message);
        Environment.ExitCode = 1;
    }
    return;
}

var frames = 10;
var warmup = 0;
var romPath = (string?)null;
var cd32 = false;
bool? cd32Ntsc = null;
LightweightA500Configuration? cd32Configuration = null;
string? extendedRomPath = null;
string? nvramPath = null, exportNvramPath = null;
string? fmvRomPath = null;
int inspectField = -1;
string? inspectPath = null;
bool traceFmv = false, signalProbe = false, cdTrace = false;
string? loadStatePath = null, saveStatePath = null;
string? cdPath = null;
var cdTurbo = false;
var adfPath = (string?)null;
var extraAdfPaths = new string?[3];
var driveCount = 1;
var driveTypes = new Dictionary<int, LightweightFloppyDriveType>();
var floppyTimings = new Dictionary<int, LightweightFloppyTiming>();
var hardfiles = new List<AmigaHardfileConfiguration>();
var hostDirectories = new List<LightweightHostDirectoryConfiguration>();
var hostBootPriorities = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
var writableDrives = new List<int>();
var exportDisks = new List<(int Drive, string Path)>();
var scalarCpu = false;
var cpuModel = M68kCpuModel.M68000;
var cpuExecutionMode = M68kExecutionMode.Interpreter;
var cpuClockMultiplier = 1;
LightweightA500Configuration? acceleratedCpu = null;
var fastRamKiB = 0;
var rtcEnabled = false;
var deniseModel = LightweightDeniseModel.Mos8362;
var agnusModel = LightweightAgnusModel.Mos8371;
var a600 = false;
var ideCf = false;
var traceAta = false;
AmigaHardfileConfiguration? ideMaster = null;
var chipRamKiB = 512;
int? slowRamKiB = null;
var syntheticRomLoop = false;
var syntheticRomStop = false;
var syntheticCiaTimer = false;
var syntheticCopper = false;
var syntheticBitplanes = false;
var syntheticDisplayDma = false;
var syntheticBlitter = false;
var syntheticBlitterFill = false;
var syntheticBlitterLine = false;
var syntheticSprites = false;
var syntheticSpriteDma = false;
var syntheticPaulaManual = false;
var syntheticPaulaDma = false;
var audioDmaOff = false;
var diskSerial = false;
var diskDma = false;
var ciaTod = false;
var inputReplay = false;
var roboCop3Dongle = false;
var wideOutput = false;
var hires = false;
string? bootProbeDirectory = null;
string? inputScriptPath = null;
var probeContinueUnsupported = false;
var bootProbeInterval = 60;
HashSet<long>? bootProbeFields = null;
var bootProbeExtended = false;
var bootProbeStorage = false;
var startupDiagnostic = false;
string? startupRam = null;
uint startupRamSeed = 0;
int? startupDelayCycles = null;
int? startupInputDelayFields = null;
var syntheticRom = false;
try
{
for (var i = 0; i < args.Length; i++)
{
    if (args[i] == "--frames" && i + 1 < args.Length && int.TryParse(args[++i], out var parsed)) frames = parsed;
    else if (args[i] == "--load-state" && i + 1 < args.Length) loadStatePath = Path.GetFullPath(args[++i]);
    else if (args[i] == "--save-state" && i + 1 < args.Length) saveStatePath = Path.GetFullPath(args[++i]);
    else if (args[i] == "--warmup" && i + 1 < args.Length && int.TryParse(args[++i], out var warmupFrames)) warmup = warmupFrames;
    else if (args[i] == "--rom" && i + 1 < args.Length) romPath = args[++i];
    else if (args[i] == "--cd32") cd32 = true;
    else if (args[i] == "--robocop3-dongle") roboCop3Dongle = true;
    else if (args[i] == "--cd-turbo") cdTurbo = true;
    else if (args[i] == "--video-standard")
    {
        cd32Ntsc = ++i < args.Length ? args[i].ToLowerInvariant() switch
        {
            "pal" => false,
            "ntsc" => true,
            _ => throw new ArgumentException("--video-standard requires pal or ntsc.")
        } : throw new ArgumentException("--video-standard requires pal or ntsc.");
    }
    else if (args[i] == "--cd-trace") cdTrace = true;
    else if (args[i] == "--inspect-field")
    {
        if (inspectPath != null || i + 2 >= args.Length || !int.TryParse(args[++i], out inspectField) || inspectField < 1)
            throw new ArgumentException("Specify --inspect-field once with an absolute field number and a new JSON path.");
        inspectPath = args[++i];
    }
    else if (args[i] == "--signal-probe") signalProbe = true;
    else if (args[i] == "--fmv-trace") traceFmv = true;
    else if (args[i] is "--extended-rom" or "--nvram" or "--export-nvram" or "--cd" or "--fmv-rom")
    {
        var option = args[i];
        if (++i >= args.Length || args[i].StartsWith("--", StringComparison.Ordinal))
            throw new ArgumentException(option + " requires a file path.");
        if (option == "--extended-rom") extendedRomPath = args[i];
        else if (option == "--fmv-rom") fmvRomPath = args[i];
        else if (option == "--nvram") nvramPath = Path.GetFullPath(args[i]);
        else if (option == "--export-nvram") exportNvramPath = Path.GetFullPath(args[i]);
        else cdPath = args[i];
    }
    else if (args[i] is "--adf" or "--ipf" or "--disk" && i + 1 < args.Length) adfPath = args[++i];
    else if (args[i] is "--adf1" or "--adf2" or "--adf3" or "--ipf1" or "--ipf2" or "--ipf3" or "--disk1" or "--disk2" or "--disk3" && i + 1 < args.Length)
    {
        var drive = args[i][^1] - '1';
        extraAdfPaths[drive] = args[++i];
    }
    else if (args[i] == "--a600") a600 = true;
    else if (args[i] == "--ata-trace") traceAta = true;
    else if (args[i] == "--ide-cf") ideCf = true;
    else if (args[i] is "--ide" or "--ide-writable")
    {
        if (ideMaster != null) throw new ArgumentException("Only one Gayle IDE master is supported.");
        var protect = args[i] == "--ide";
        if (++i >= args.Length || !File.Exists(args[i])) throw new ArgumentException("Select an existing IDE image.");
        ideMaster = new(0, Path.GetFullPath(args[i]), readOnly: protect);
    }
    else if (args[i] is "--hdf-rdb" or "--hdf-rdb-writable")
    {
        var readOnly = args[i] == "--hdf-rdb";
        if (++i >= args.Length || args[i].StartsWith("--", StringComparison.Ordinal))
            throw new ArgumentException("--hdf-rdb requires an existing RDB image path.");
        var path = args[i];
        AmigaRdbImage.Validate(path);
        hardfiles.Add(new(hardfiles.Count, path, readOnly, mountMode: AmigaHardfileMountMode.RigidDiskBlock));
    }
    else if (args[i] is "--hdf-ffs" or "--hdf-ffs-writable")
    {
        var readOnly = args[i] == "--hdf-ffs";
        if (i + 2 >= args.Length) throw new ArgumentException("--hdf-ffs requires an image path and DEVICE:HEADS:BLOCKS-PER-TRACK:FIRST-CYLINDER:LAST-CYLINDER.");
        var path = args[++i];
        var partition = AmigaFfsPartition.ParseGeometry(args[++i]);
        var (start, length) = AmigaFfsPartition.GetByteRange(partition);
        var image = new FileInfo(path);
        if (!image.Exists) throw new FileNotFoundException("Choose an existing formatted FFS image.", path);
        if (image.Length % 512 != 0 || image.Length < start + length) throw new ArgumentException("The image must contain the entire configured FFS partition and have a size divisible by 512 bytes.");
        hardfiles.Add(new(hardfiles.Count, path, readOnly, mountMode: AmigaHardfileMountMode.Partition, partition: partition));
    }
    else if (args[i] is "--hdf" or "--hdf-ro" && i + 1 < args.Length)
    {
        var readOnly = args[i] == "--hdf-ro";
        hardfiles.Add(new(hardfiles.Count, args[++i], readOnly));
    }
    else if (args[i] is "--host-dir" or "--host-dir-rw")
    {
        var readOnly = args[i] == "--host-dir";
        if (i + 3 >= args.Length) throw new ArgumentException("--host-dir requires device, volume and folder path.");
        hostDirectories.Add(new(args[++i], args[++i], args[++i], readOnly));
    }
    else if (args[i] == "--host-dir-boot-priority")
    {
        if (i + 2 >= args.Length) throw new ArgumentException("--host-dir-boot-priority requires device and priority.");
        var device = args[++i];
        if (!int.TryParse(args[++i], out var priority) || priority is < -127 or > 127) throw new ArgumentException("Shared-folder boot priority must be from -127 to 127.");
        hostBootPriorities[device] = priority;
    }
    else if (args[i] == "--drives")
    {
        if (++i >= args.Length || !int.TryParse(args[i], out driveCount) || driveCount is < 1 or > 4)
            throw new ArgumentException("--drives requires a count from 1 to 4.");
    }
    else if (args[i] is "--floppy-timing-seed" or "--floppy-phase-ccks" or "--floppy-ready-cycles")
    {
        var option = args[i];
        if (i + 2 >= args.Length || !int.TryParse(args[++i], out var unit) || unit is < 0 or > 3 ||
            !uint.TryParse(args[++i], out var value) || (option != "--floppy-timing-seed" && value > int.MaxValue))
            throw new ArgumentException($"{option} requires a drive number from 0 to 3 and a nonnegative integer in range.");
        var timing = floppyTimings.GetValueOrDefault(unit);
        floppyTimings[unit] = option switch
        {
            "--floppy-timing-seed" => timing with { Seed = value },
            "--floppy-phase-ccks" => timing with { SpindlePhaseCcks = (int)value },
            _ => timing with { MotorReadyDelayCycles = (int)value }
        };
    }
    else if (args[i] == "--drive-type")
    {
        if (i + 2 >= args.Length || !int.TryParse(args[++i], out var unit) || unit is < 0 or > 3)
            throw new ArgumentException("--drive-type requires a drive number from 0 to 3 and DD or HD.");
        driveTypes[unit] = args[++i].ToLowerInvariant() switch {
            "dd" => LightweightFloppyDriveType.DoubleDensity,
            "hd" => LightweightFloppyDriveType.HighDensity,
            _ => throw new ArgumentException("--drive-type requires DD or HD.")
        };
    }
    else if (args[i] == "--scalar-cpu") scalarCpu = true;
    else if (args[i] == "--rtc") rtcEnabled = true;
    else if (args[i] == "--denise")
    {
        if (++i >= args.Length) throw new ArgumentException("--denise requires 8362, 8373 or lisa.");
        deniseModel = args[i].ToLowerInvariant() switch
        {
            "8362" or "ocs" => LightweightDeniseModel.Mos8362,
            "8373" or "ecs" => LightweightDeniseModel.Mos8373,
            "lisa" or "4203" => LightweightDeniseModel.Lisa4203,
            _ => throw new ArgumentException("--denise requires 8362, 8373 or lisa.")
        };
    }
    else if (args[i] == "--agnus")
    {
        if (++i >= args.Length) throw new ArgumentException("--agnus requires 8371, 8372a, 8375-318069-10 or alice.");
        agnusModel = args[i].ToLowerInvariant() switch
        {
            "8371" => LightweightAgnusModel.Mos8371,
            "8372a" => LightweightAgnusModel.Mos8372A,
            "8375-318069-10" => LightweightAgnusModel.Mos8375Pal2M,
            "alice" or "8374" => LightweightAgnusModel.Mos8374Alice,
            _ => throw new ArgumentException("--agnus requires 8371, 8372a, 8375-318069-10 or alice.")
        };
    }
    else if (args[i] == "--chip-ram-kib")
    {
        if (++i >= args.Length || !int.TryParse(args[i], out chipRamKiB) || chipRamKiB is not (512 or 1024 or 2048))
            throw new ArgumentException("--chip-ram-kib requires 512, 1024 or 2048; the Agnus model must support it.");
    }
    else if (args[i] == "--slow-ram-kib")
    {
        if (++i >= args.Length || !int.TryParse(args[i], out var parsedSlow) || parsedSlow is not (0 or 512))
            throw new ArgumentException("--slow-ram-kib requires 0 or 512.");
        slowRamKiB = parsedSlow;
    }
    else if (args[i] == "--fast-ram-kib")
    {
        if (++i >= args.Length || !int.TryParse(args[i], out fastRamKiB) ||
            fastRamKiB < 0 || fastRamKiB > 1048576 || !LightweightA500Configuration.IsSupportedFastRamSize(fastRamKiB * 1024))
            throw new ArgumentException("--fast-ram-kib requires 0 or a standard bank from 512 KiB to 1 GiB; CPU address-width limits also apply.");
    }
    else if (args[i] == "--cpu")
    {
        if (++i >= args.Length) throw new ArgumentException("--cpu requires 68000, 68010, 68ec020, 68020, 68030, 68040 or 68060.");
        cpuModel = args[i].ToLowerInvariant() switch
        {
            "68000" or "m68000" => M68kCpuModel.M68000,
            "68010" or "m68010" => M68kCpuModel.M68010,
            "68ec020" or "m68ec020" => M68kCpuModel.M68EC020,
            "68020" or "m68020" => M68kCpuModel.M68020,
            "68030" or "m68030" => M68kCpuModel.M68030,
            "68040" or "m68040" => M68kCpuModel.M68040,
            "68060" or "m68060" => M68kCpuModel.M68060,
            _ => throw new ArgumentException("--cpu requires 68000, 68010, 68ec020, 68020, 68030, 68040 or 68060.")
        };
    }
    else if (args[i] == "--jit") cpuExecutionMode = M68kExecutionMode.Jit;
    else if (args[i] == "--cpu-clock-multiplier")
    {
        if (++i >= args.Length || !int.TryParse(args[i], out cpuClockMultiplier))
            throw new ArgumentException("--cpu-clock-multiplier requires a positive power of two.");
    }
    else if (args[i] == "--writable-drive" && i + 1 < args.Length)
        writableDrives.Add(int.Parse(args[++i]));
    else if (args[i] == "--export-adf" && i + 2 < args.Length)
        exportDisks.Add((int.Parse(args[++i]), args[++i]));
    else if (args[i] == "--synthetic-rom-loop") syntheticRomLoop = true;
    else if (args[i] == "--synthetic-rom-stop") syntheticRomStop = true;
    else if (args[i] == "--synthetic-cia-timer") syntheticCiaTimer = true;
    else if (args[i] == "--synthetic-copper") syntheticCopper = true;
    else if (args[i] == "--synthetic-bitplanes") syntheticBitplanes = true;
    else if (args[i] == "--synthetic-display-dma") syntheticDisplayDma = true;
    else if (args[i] == "--synthetic-blitter") syntheticBlitter = true;
    else if (args[i] == "--synthetic-blitter-fill") syntheticBlitterFill = true;
    else if (args[i] == "--synthetic-blitter-line") syntheticBlitterLine = true;
    else if (args[i] == "--synthetic-sprites") syntheticSprites = true;
    else if (args[i] == "--synthetic-sprite-dma") syntheticSpriteDma = true;
    else if (args[i] == "--synthetic-paula-manual") syntheticPaulaManual = true;
    else if (args[i] == "--synthetic-paula-dma") syntheticPaulaDma = true;
    else if (args[i] == "--audio-dma-off") audioDmaOff = true;
    else if (args[i] == "--disk-serial") diskSerial = true;
    else if (args[i] == "--disk-dma") diskDma = diskSerial = true;
    else if (args[i] == "--cia-tod") ciaTod = true;
    else if (args[i] == "--input-replay") inputReplay = true;
    else if (args[i] == "--wide-output") wideOutput = true;
    else if (args[i] == "--hires") hires = wideOutput = true;
    else if (args[i] == "--boot-probe" && i + 1 < args.Length) bootProbeDirectory = args[++i];
    else if (args[i] == "--boot-probe-interval")
    {
        if (++i >= args.Length || !int.TryParse(args[i], out bootProbeInterval) || bootProbeInterval <= 0)
            throw new ArgumentException("--boot-probe-interval requires a positive field count.");
    }
    else if (args[i] == "--boot-probe-fields")
    {
        if (++i >= args.Length) throw new ArgumentException("Expected a list of boot probe field numbers.");
        foreach (var value in args[i].Split(','))
        {
            if (!long.TryParse(value, out var field) || field <= 0)
                throw new ArgumentException("Use positive comma-separated field numbers with --boot-probe-fields.");
            (bootProbeFields ??= []).Add(field);
        }
    }
    else if (args[i] == "--boot-probe-extended") bootProbeExtended = true;
    else if (args[i] == "--boot-probe-storage") bootProbeStorage = true;
    else if (args[i] == "--startup-diagnostic") startupDiagnostic = true;
    else if (args[i] == "--startup-ram")
    {
        if (++i >= args.Length) throw new ArgumentException("--startup-ram requires default, zero, ff, aa55 or a decimal uint32 seed.");
        startupRam = args[i].ToLowerInvariant();
        if (startupRam is not ("default" or "zero" or "ff" or "aa55"))
        {
            if (!uint.TryParse(startupRam, NumberStyles.None, CultureInfo.InvariantCulture, out startupRamSeed))
                throw new ArgumentException("--startup-ram requires default, zero, ff, aa55 or a decimal uint32 seed.");
            startupRam = "seeded";
        }
    }
    else if (args[i] is "--startup-delay-cycles" or "--startup-input-delay-fields")
    {
        var option = args[i];
        if (++i >= args.Length || !int.TryParse(args[i], NumberStyles.None, CultureInfo.InvariantCulture, out var delay))
            throw new ArgumentException(option + " requires a nonnegative integer.");
        if (option == "--startup-delay-cycles") startupDelayCycles = delay;
        else startupInputDelayFields = delay;
    }
    else if (args[i] == "--input-script" && i + 1 < args.Length) inputScriptPath = args[++i];
    else if (args[i] == "--probe-continue-unsupported") probeContinueUnsupported = true;
}

syntheticRom = syntheticRomLoop || syntheticRomStop || syntheticCiaTimer || syntheticCopper || syntheticBitplanes ||
    syntheticDisplayDma || syntheticBlitter || syntheticBlitterFill || syntheticBlitterLine || syntheticSprites ||
    syntheticSpriteDma || syntheticPaulaManual || syntheticPaulaDma;
if (!startupDiagnostic && (startupRam is not null || startupDelayCycles.HasValue || startupInputDelayFields.HasValue))
    throw new ArgumentException("Startup RAM and delay options require --startup-diagnostic.");
if (startupDiagnostic)
{
#if LIGHTWEIGHT_STARTUP_DIAGNOSTIC
    if (romPath is null || syntheticRom)
        throw new ArgumentException("--startup-diagnostic requires a boot ROM and no synthetic workload.");
    if (startupInputDelayFields.HasValue && inputScriptPath is null)
        throw new ArgumentException("--startup-input-delay-fields requires --input-script.");
#else
    throw new ArgumentException("--startup-diagnostic requires the current engine source build.");
#endif
}
if (a600)
{
    if (cd32 || cpuModel != M68kCpuModel.M68000 || args.Any(a => a == "--agnus" || a == "--denise") ||
        slowRamKiB.GetValueOrDefault() != 0)
        throw new ArgumentException("--a600 selects a PAL ECS 68000 board with no slow RAM.");
    agnusModel = LightweightAgnusModel.Mos8375Pal2M;
    deniseModel = LightweightDeniseModel.Mos8373;
    if (!args.Contains("--chip-ram-kib")) chipRamKiB = 1024;
    slowRamKiB = 0;
}
if (ideMaster != null && (cd32 || !a600 && agnusModel != LightweightAgnusModel.Mos8374Alice))
    throw new ArgumentException("Native IDE requires --a600 or A1200.");
if (ideCf && ideMaster == null) throw new ArgumentException("--ide-cf requires a drive.");
if (cd32)
{
#if LIGHTWEIGHT_CD32
    if (args.Any(a => a is "--cpu" or "--jit" or "--cpu-clock-multiplier" or "--agnus" or "--denise" or
        "--chip-ram-kib" or "--slow-ram-kib" or "--rtc" or "--drives" or "--drive-type") ||
        adfPath is not null || extraAdfPaths.Any(p => p is not null) || hardfiles.Count != 0 || hostDirectories.Count != 0 ||
        diskSerial || ciaTod || floppyTimings.Count != 0)
        throw new ArgumentException("The stock CD32 owns its CPU, memory and drives. Remove incompatible hardware and floppy options.");
    if (romPath is null && !syntheticRom)
        throw new ArgumentException("--cd32 requires a ROM (--rom) or a synthetic workload.");
    if (syntheticRom && (romPath is not null || extendedRomPath is not null))
        throw new ArgumentException("Choose either native CD32 ROMs or a synthetic workload.");
    if (nvramPath is not null && (PathsEqual(nvramPath, romPath) || PathsEqual(nvramPath, extendedRomPath) || PathsEqual(nvramPath, fmvRomPath) ||
        (cdPath is not null && PathsEqual(nvramPath, LightweightCd32DiscImage.GetContainerPath(cdPath))) ||
        PathsEqual(nvramPath, inputScriptPath) || PathsEqual(nvramPath, saveStatePath) ||
        PathsEqual(nvramPath, loadStatePath) || PathsEqual(nvramPath, inspectPath) || PathsEqual(nvramPath, exportNvramPath)))
        throw new ArgumentException("--nvram must specify a separate file.");
    var stock = LightweightA500Configuration.CreateCd32(cd32Ntsc == true ? LightweightCd32Region.Ntsc : LightweightCd32Region.Pal);
    if (fastRamKiB > 8192) throw new ArgumentException("CD32 supports up to 8 MiB of Fast RAM.");
    if (traceFmv && fmvRomPath is null) throw new ArgumentException("--fmv-trace requires --fmv-rom.");
    cd32Configuration = stock with
    {
        FastRamBytes = fastRamKiB * 1024,
        Cd32FmvRom = fmvRomPath is null ? default : ReadRom(fmvRomPath),
        Cd32FmvObserver = traceFmv ? new FmvTrace().Observe : null
    };
    cpuModel = stock.CpuModel;
    agnusModel = stock.AgnusModel;
    deniseModel = stock.DeniseModel;
    chipRamKiB = stock.ChipRamBytes / 1024;
    slowRamKiB = 0;
    driveCount = 0;
#else
    throw new ArgumentException("CD32 requires the current engine source build.");
#endif
}
else if (cd32Ntsc.HasValue || fmvRomPath is not null || traceFmv || extendedRomPath is not null || nvramPath is not null || exportNvramPath is not null || cdPath is not null || cdTurbo)
    throw new ArgumentException("--video-standard, --extended-rom, --fmv-rom, --fmv-trace, --nvram, --export-nvram, --cd and --cd-turbo require --cd32.");

if (args.Any(a => a is "--hdf-ffs" or "--hdf-ffs-writable") &&
    (hardfiles.Count != 1 || romPath is null || args.Any(a => a.StartsWith("--synthetic-", StringComparison.Ordinal))))
    throw new ArgumentException("Explicit FFS boot requires a native --rom and exactly one hard disk on unit 0.");
if (args.Any(a => a is "--hdf-rdb" or "--hdf-rdb-writable") &&
    (romPath is null || args.Any(a => a.StartsWith("--synthetic-", StringComparison.Ordinal))))
    throw new ArgumentException("RDB boot requires a native --rom and no synthetic workload.");

foreach (var (device, priority) in hostBootPriorities)
{
    var index = hostDirectories.FindIndex(m => m.DeviceName.Equals(device, StringComparison.OrdinalIgnoreCase));
    if (index < 0) throw new ArgumentException($"No shared folder named {device}.");
    hostDirectories[index] = hostDirectories[index] with { BootPriority = priority };
}
if (hostDirectories.Count != 0 && (romPath is null || args.Any(a => a.StartsWith("--synthetic-", StringComparison.Ordinal))))
    throw new ArgumentException("Shared folders require a native Kickstart ROM and DOS. Synthetic boot has no DOS handler.");

if ((syntheticRomLoop ? 1 : 0) + (syntheticRomStop ? 1 : 0) +
    (syntheticCiaTimer ? 1 : 0) + (syntheticCopper ? 1 : 0) +
    (syntheticBitplanes ? 1 : 0) + (syntheticDisplayDma ? 1 : 0) +
    (syntheticBlitter ? 1 : 0) + (syntheticBlitterFill ? 1 : 0) +
    (syntheticBlitterLine ? 1 : 0) + (syntheticSprites ? 1 : 0) +
    (syntheticSpriteDma ? 1 : 0) + (syntheticPaulaManual ? 1 : 0) +
    (syntheticPaulaDma ? 1 : 0) > 1)
    throw new ArgumentException("Choose only one synthetic ROM workload.");
if (audioDmaOff && !syntheticPaulaDma)
    throw new ArgumentException("--audio-dma-off requires --synthetic-paula-dma.");
if (diskSerial && (!syntheticPaulaDma || warmup < 30 || frames < 20))
    throw new ArgumentException("--disk-serial requires --synthetic-paula-dma, at least 30 warmup and 20 measured frames.");
if (ciaTod && !syntheticPaulaDma && !syntheticRomStop)
    throw new ArgumentException("--cia-tod requires --synthetic-paula-dma or --synthetic-rom-stop.");
if (inputReplay && !syntheticPaulaDma)
    throw new ArgumentException("--input-replay requires --synthetic-paula-dma.");
if (hires && !syntheticPaulaDma && !syntheticBitplanes)
    throw new ArgumentException("--hires requires --synthetic-paula-dma or --synthetic-bitplanes.");
if (bootProbeDirectory is not null && (romPath is null || warmup != 0 ||
    args.Any(a => a.StartsWith("--synthetic-", StringComparison.Ordinal))))
    throw new ArgumentException("--boot-probe requires a native --rom, no synthetic workload and zero warmup.");
if (inputScriptPath is not null && (romPath is null || inputReplay ||
    args.Any(a => a.StartsWith("--synthetic-", StringComparison.Ordinal))))
    throw new ArgumentException("--input-script requires a native --rom and no synthetic input/workload.");
if (probeContinueUnsupported && bootProbeDirectory is null)
    throw new ArgumentException("--probe-continue-unsupported requires --boot-probe; it cannot produce a successful benchmark.");
if ((bootProbeExtended || bootProbeStorage || bootProbeFields is not null || bootProbeInterval != 60) && bootProbeDirectory is null)
    throw new ArgumentException("Boot probe capture options require --boot-probe.");
if (writableDrives.Any(d => d < 0 || d >= driveCount) || exportDisks.Any(d => d.Drive < 0 || d.Drive >= driveCount))
    throw new ArgumentException("Writable/export drive must be connected.");
// Fail before opening writable media, and still enforce create-new when
// publishing a private export in case another process won the race.
var outputs = new HashSet<string>(OperatingSystem.IsWindows() || OperatingSystem.IsMacOS()
    ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
string? outputError = null;
foreach (var path in exportDisks.Select(d => d.Path).Concat([saveStatePath, inspectPath, exportNvramPath, nvramPath]))
{
    if (path != null && !outputs.Add(Path.GetFullPath(path)))
    {
        outputError = "Use separate output files for save states, inspection, NVRAM and each disk export.";
        break;
    }
}
if (loadStatePath != null && exportDisks.Any(d => File.Exists(d.Path)))
    outputError = "Restored floppy exports require new files.";
else if (File.Exists(saveStatePath)) outputError = "Refusing to overwrite an existing file with a save state.";
else if (File.Exists(inspectPath)) outputError = "The inspector output file already exists.";
else if (File.Exists(exportNvramPath)) outputError = "--export-nvram requires a new file.";
if (outputError != null)
{
    Console.Error.WriteLine(outputError);
    Environment.ExitCode = 2;
    return;
}
if (driveTypes.Keys.Any(unit => unit >= driveCount))
    throw new ArgumentException("--drive-type requires a connected drive; increase --drives.");
if (floppyTimings.Keys.Any(unit => unit >= driveCount))
    throw new ArgumentException("Floppy timing requires a connected drive; increase --drives.");
if (syntheticPaulaDma) syntheticSpriteDma = true;
if (cpuClockMultiplier != 1)
    acceleratedCpu = ConfigureAcceleratedCpu(cpuModel, cpuExecutionMode, cpuClockMultiplier);
for (var i = 0; i < extraAdfPaths.Length; i++)
    if (extraAdfPaths[i] != null && i + 1 >= driveCount)
        throw new ArgumentException($"--adf{i + 1} requires --drives {i + 2} or greater.");
}
catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException or FormatException or OverflowException)
{
    Console.Error.WriteLine("Configuration error: " + ex.Message);
    Environment.ExitCode = 2;
    return;
}

var machineConfiguration = cd32Configuration ?? (acceleratedCpu ?? new LightweightA500Configuration()) with
{
    FramebufferWidth = deniseModel != LightweightDeniseModel.Mos8362 ? 1816 : romPath is null && !wideOutput ? 454 : 908,
    FloppyDriveCount = driveCount, FloppyDriveTypes = Enumerable.Range(0, driveCount).Select(unit => driveTypes.GetValueOrDefault(unit)).ToArray(),
    FloppyTimings = floppyTimings.Count == 0 ? [] : Enumerable.Range(0, driveCount).Select(unit => floppyTimings.GetValueOrDefault(unit)).ToArray(),
    A600 = a600,
    StorageObserver = traceAta ? new AtaTrace() : null,
    IdeMaster = ideMaster == null ? null : new(ideMaster) { Timing = ideCf ? LightweightDriveTimingProfile.Cf : LightweightDriveTimingProfile.Hdd },
    Hardfiles = hardfiles, HostDirectories = hostDirectories, CpuModel = cpuModel, CpuExecutionMode = cpuExecutionMode, FastRamBytes = fastRamKiB * 1024,
    AgnusModel = agnusModel, DeniseModel = deniseModel, ChipRamBytes = chipRamKiB * 1024,
    SlowRamBytes = (slowRamKiB ?? (chipRamKiB == 512 ? 512 : 0)) * 1024, RtcEnabled = rtcEnabled
};
if (roboCop3Dongle) machineConfiguration = machineConfiguration with { RoboCop3DongleEnabled = true };
using var initialMachine = new LightweightA500Machine(
    configuration: machineConfiguration,
    enableConservativeCpuLoopBatch: !scalarCpu);
var machine = initialMachine;
if (cpuClockMultiplier != 1)
    Console.WriteLine($"CPU_CLOCK multiplier={cpuClockMultiplier} memory=zero-wait-fast-ram-and-rom motherboard=pal");
#if LIGHTWEIGHT_CD32
if (cd32)
    Console.WriteLine($"machine=cd32 region={machine.Cd32Region} clockHz={machine.MotherboardClockHz} floppyDrives={machine.FloppyDriveCount}");
else
#endif
if (agnusModel != LightweightAgnusModel.Mos8371 || deniseModel != LightweightDeniseModel.Mos8362 || chipRamKiB != 512 || slowRamKiB == 0)
    Console.WriteLine($"machine agnus={agnusModel} chipRamKiB={chipRamKiB} slowRamKiB={slowRamKiB ?? (chipRamKiB == 512 ? 512 : 0)} denise={deniseModel} video=pal");
if (driveTypes.Count != 0) Console.WriteLine("floppyDriveTypes=" + string.Join(",", Enumerable.Range(0, driveCount).Select(unit => $"DF{unit}:{(driveTypes.GetValueOrDefault(unit) == LightweightFloppyDriveType.HighDensity ? "HD" : "DD")}")));
foreach (var (unit, timing) in floppyTimings.OrderBy(entry => entry.Key))
    Console.WriteLine($"floppyTiming=DF{unit} seed={timing.Seed?.ToString() ?? "default"} " +
        $"phaseCcks={timing.SpindlePhaseCcks?.ToString() ?? "auto"} readyCycles={timing.MotorReadyDelayCycles?.ToString() ?? "auto"}");
if (rtcEnabled) Console.WriteLine("rtc=a501 host-local-time session-offset");
foreach (var hardfile in hardfiles.Where(h => h.MountMode == AmigaHardfileMountMode.Partition))
{
    var p = hardfile.Partition!;
    var (start, length) = AmigaFfsPartition.GetByteRange(p);
    Console.WriteLine($"hardDisk unit={hardfile.Unit} device={p.DeviceName} filesystem=DOS1 readOnly={hardfile.ReadOnly} startBytes={start} partitionBytes={length} heads={p.Surfaces} blocksPerTrack={p.BlocksPerTrack} firstCylinder={p.LowCylinder} lastCylinder={p.HighCylinder}");
}
foreach (var hardfile in hardfiles.Where(h => h.MountMode == AmigaHardfileMountMode.RigidDiskBlock))
    Console.WriteLine($"hardDisk unit={hardfile.Unit} layout=RDB readOnly={hardfile.ReadOnly} partitions=from-image");
var supportsBlitter = machine.GetType().GetProperty(
    "BlitterActive",
    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic) is not null;
var supportsDescendingFill = machine.GetType().GetProperty(
    "BlitterSupportsDescendingFill",
    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic) is not null;
var supportsLineMode = machine.GetType().GetProperty(
    "BlitterSupportsLineMode",
    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic) is not null;
var supportsSpriteDma = machine.GetType().GetProperty(
    "SpriteDmaLastOutputCycle",
    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic) is not null;
#if LIGHTWEIGHT_CD32
if (cd32)
{
    try
    {
        if (syntheticRom)
        {
            var bank = new byte[512 * 1024];
            CreateSyntheticRom(stopped: !syntheticRomLoop).CopyTo(bank, 256 * 1024);
            bank.AsSpan(256 * 1024, 8).CopyTo(bank);
            machine.LoadCd32RomBanks(bank, new byte[512 * 1024]);
        }
        else if (romPath is not null)
        {
            var image = ReadRom(romPath);
            var extension = extendedRomPath is null ? [] : ReadRom(extendedRomPath);
            machine.LoadCd32Rom(image, extension);
        }
        if (loadStatePath is null && nvramPath is not null && File.Exists(nvramPath))
            machine.LoadCd32Nvram(File.ReadAllBytes(nvramPath));
        if (cdPath is not null) machine.MountCd32Image(cdPath);
        machine.SetCd32TurboReads(cdTurbo);
    }
    catch (Exception ex) when (ex is ArgumentException or IOException or InvalidDataException or UnauthorizedAccessException)
    {
        Console.Error.WriteLine("CD32 configuration error: " + ex.Message);
        Environment.ExitCode = 2;
        return;
    }
}
else
#endif
if (syntheticRom)
    machine.LoadKickstart(CreateSyntheticRom(stopped: !syntheticRomLoop));
else if (romPath is not null)
{
    var image = ReadRom(romPath);
    if (image.Length == 1048576)
    {
        machine.LoadKickstart(image.AsSpan(524288));
        machine.LoadExtensionRom(image.AsSpan(0, 524288));
        machine.Reset();
    }
    else machine.LoadKickstart(image);
}
if (adfPath is not null) NativeInputScript.Mount(machine, 0, ReadImage(adfPath), adfPath);
for (var i = 0; i < extraAdfPaths.Length; i++)
    if (extraAdfPaths[i] is { } path) NativeInputScript.Mount(machine, i + 1, ReadImage(path), path);
foreach (var drive in writableDrives) machine.SetDriveWriteProtected(drive, false);
if (syntheticCiaTimer) ConfigureSyntheticCiaTimer(machine);
if (syntheticCopper) ConfigureSyntheticCopper(machine);
if (syntheticBitplanes) ConfigureSyntheticBitplanes(machine, hires);
if (syntheticDisplayDma)
{
    ConfigureSyntheticBitplanes(machine, hires);
    ConfigureSyntheticCopper(machine);
}
if (syntheticBlitter || syntheticBlitterFill || syntheticBlitterLine || syntheticSprites || syntheticSpriteDma || syntheticPaulaManual)
{
    ConfigureSyntheticBitplanes(machine, hires);
    ConfigureSyntheticCopper(machine);
    ConfigureSyntheticBlitter(
        machine,
        syntheticBlitterFill && supportsDescendingFill,
        (syntheticBlitterLine || syntheticSprites || syntheticSpriteDma || syntheticPaulaManual) && supportsLineMode);
}
if (syntheticSprites || syntheticSpriteDma || syntheticPaulaManual)
    ConfigureSyntheticSprites(machine);
if (syntheticSpriteDma || syntheticPaulaManual)
    ConfigureSyntheticSpriteDma(machine);
if (syntheticPaulaManual)
    ConfigureSyntheticPaulaManual(machine);
if (syntheticPaulaDma)
    ConfigureSyntheticPaulaDma(machine, enabled: !audioDmaOff);
if (diskSerial)
{
    if (machine.GetType().GetProperty("DiskSerialNextCycle", BindingFlags.Instance | BindingFlags.NonPublic) is null)
        throw new InvalidOperationException("This engine has no live disk input path.");
    if (!machine.IsAdfMounted) machine.MountAdf(new byte[80 * 2 * 11 * 512]);
    machine.WriteCustomRegisterFromCopper(0x09E, 0x8100, machine.Cycle);
    var driveCycle = machine.Cycle;
    machine.WriteByte(0xBFD100, 0x77, ref driveCycle, Copper68k.M68kBusAccessKind.CpuDataWrite);
    machine.WriteByte(0xBFD300, 0xFF, ref driveCycle, Copper68k.M68kBusAccessKind.CpuDataWrite);
}
var serviceBlitter = (syntheticBlitter || syntheticBlitterFill || syntheticBlitterLine || syntheticSprites || syntheticSpriteDma || syntheticPaulaManual) && supportsBlitter;
var serviceDescendingFill = syntheticBlitterFill && supportsDescendingFill;
var serviceLineMode = (syntheticBlitterLine || syntheticSprites || syntheticSpriteDma || syntheticPaulaManual) && supportsLineMode;
if (diskDma)
{
    if (machine.GetType().GetProperty("DiskDmaActive", BindingFlags.Instance | BindingFlags.NonPublic) is null)
        throw new InvalidOperationException("This engine has no disk RAM DMA path.");
    machine.WriteCustomRegisterFromCopper(0x096, 0x8210, machine.Cycle);
    // Continuous read-DMA cost fixture: WORDSYNC is tested separately. Its
    // legitimate track-gap wait can otherwise leave a whole field without RAM DMA.
    machine.WriteCustomRegisterFromCopper(0x09E, 0x0400, machine.Cycle);
}
if (ciaTod) ConfigureTod(machine, cpuClockMultiplier);
if (inputReplay) ConfigureInputReplay(machine, cpuClockMultiplier);
static LightweightA500Machine? ResumeMachine(LightweightA500Machine initial, string? path)
{
    if (path is null) return null;
    using var state = File.OpenRead(path);
    var candidate = initial.CreateStateCandidate(state);
    initial.Dispose();
    return candidate;
}
LightweightA500Machine? candidate;
try { candidate = ResumeMachine(machine, loadStatePath); }
catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
{
    Console.Error.WriteLine("Cannot load state: " + ex.Message);
    Environment.ExitCode = 2;
    return;
}
using var restored = candidate;
if (restored is not null) machine = restored;
var firstField = checked((int)machine.CompletedFrames);
if (inspectPath != null)
{
    if (inspectField <= checked(firstField + warmup) || inspectField > checked(firstField + warmup + frames))
        throw new ArgumentException("The selected field must follow warmup and fall inside the run.");
}
var todStartCycle = machine.Cycle;
var todStartFrame = machine.CompletedFrames;
var bootProbe = bootProbeDirectory is null ? null : new NativeBootProbe(
    bootProbeDirectory, probeContinueUnsupported, bootProbeInterval, bootProbeExtended, bootProbeStorage ? hardfiles : null, bootProbeFields);
NativeInputScript? inputScript;
try
{
    inputScript = inputScriptPath is null ? null : new NativeInputScript(inputScriptPath,
        path => ReadImage(path), driveCount, cd32,
        startupInputDelayFields.GetValueOrDefault());
#if LIGHTWEIGHT_STARTUP_DIAGNOSTIC
    if (startupDiagnostic)
    {
        var ramPattern = startupRam switch
        {
            "zero" => StartupRamPattern.Zero,
            "ff" => StartupRamPattern.Ones,
            "aa55" => StartupRamPattern.Checkerboard,
            "seeded" => StartupRamPattern.Seeded,
            _ => StartupRamPattern.Default
        };
        machine.PrepareStartupDiagnostic(ramPattern, startupRamSeed, startupDelayCycles.GetValueOrDefault());
        var ramSetting = ramPattern == StartupRamPattern.Seeded
            ? startupRamSeed.ToString(CultureInfo.InvariantCulture)
            : startupRam ?? "default";
        Console.WriteLine(FormattableString.Invariant($"STARTUP_DIAGNOSTIC v1 ram={ramSetting} delayCycles={startupDelayCycles.GetValueOrDefault()} inputDelayFields={startupInputDelayFields.GetValueOrDefault()} (diagnostic run only)"));
    }
#endif
}
catch (ArgumentException ex) when (startupDiagnostic)
{
    Console.Error.WriteLine("Configuration error: " + ex.Message);
    Environment.ExitCode = 2;
    return;
}
inputScript?.Seek(firstField);
if (!startupDiagnostic && bootProbe is null && inputScript?.ChangesMediaBetween(checked(firstField + warmup), checked(firstField + warmup + frames)) == true)
    throw new ArgumentException("Scripted media changes must precede measurement or use --boot-probe.");
for (var frame = 0; frame < warmup; frame++)
{
    inputScript?.Apply(machine, firstField + frame);
    if (inputReplay) BeginInputReplayFrame(machine, frame, cpuClockMultiplier);
    if (diskDma) PrepareDiskDmaFrame(machine);
    ExecuteMeasuredFrame(machine, syntheticCiaTimer, serviceBlitter, serviceDescendingFill, serviceLineMode, syntheticSpriteDma || syntheticPaulaManual, syntheticPaulaManual);
    if (inputReplay) ConsumeInputReplayFrame(machine, frame, 0, cpuClockMultiplier);
}
var diskPositionBefore = diskSerial ? ReadOptionalMachineProperty<int>(machine, "DiskBitPosition") : 0;
GC.Collect();
GC.WaitForPendingFinalizers();
GC.Collect();
var stopwatch = new Stopwatch();
var allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
stopwatch.Start();
ulong checksum = 1469598103934665603UL;
ulong diskRamChecksum = 1469598103934665603UL;
ulong inputChecksum = 1469598103934665603UL;
for (var frame = 0; frame < frames; frame++)
{
    inputScript?.Apply(machine, firstField + warmup + frame);
    if (inputReplay) BeginInputReplayFrame(machine, warmup + frame, cpuClockMultiplier);
    var diskRemainingBefore = diskDma ? PrepareDiskDmaFrame(machine) : 0;
    using var inspection = inspectField == firstField + warmup + frame + 1 ? machine.OpenDebugger() : null;
    inspection?.RecordTrace(FieldInspector.Capacity);
    if (bootProbe is null)
        ExecuteMeasuredFrame(machine, syntheticCiaTimer, serviceBlitter, serviceDescendingFill, serviceLineMode, syntheticSpriteDma || syntheticPaulaManual, syntheticPaulaManual);
    else
        bootProbe.ExecuteFrame(machine, frame == frames - 1);
    if (inspection != null) FieldInspector.Save(inspection, inspectField, inspectPath!);
    if (signalProbe) SignalProbe.Report(machine);
    if (cdTrace && frame < 25000 && machine.InspectCd32() is { } cdView)
        Console.WriteLine($"CD {machine.CompletedFrames} {cdView}");
    checksum = AccumulateOutputChecksum(machine, checksum, frame);
    if (diskDma) diskRamChecksum = ConsumeDiskDmaFrame(machine, diskRemainingBefore, diskRamChecksum);
    if (inputReplay) inputChecksum = ConsumeInputReplayFrame(machine, warmup + frame, inputChecksum, cpuClockMultiplier);
}
stopwatch.Stop();
if (signalProbe || traceFmv || cdTrace || inspectPath != null) Console.WriteLine("Output diagnostics active. Timing and allocation totals are not acceptance measurements.");
if (cd32) Console.WriteLine("CPU_PROFILE experimental CD32 68EC020: 2 native clocks per motherboard clock; 32-bit Chip RAM, 16-bit ROM.");
else if (machine.IsA600) Console.WriteLine($"CPU_PROFILE PAL {(ideMaster == null ? "A600" : "A600HD")} 68000, ECS, Gayle IDE {(ideMaster == null ? "empty" : ideMaster.ReadOnly ? "read-only" : "writable")}, empty PCMCIA.");
else if (machine.IsAga) Console.WriteLine("CPU_PROFILE experimental PAL A1200 68EC020: 2 native clocks per motherboard clock; 32-bit Chip/ROM, 16-bit custom, byte CIA/Gayle; physical timing not certified.");
else if (cpuModel != M68kCpuModel.M68000) Console.WriteLine($"CPU_PROFILE experimental {cpuModel}: {(cpuModel == M68kCpuModel.M68010 ? 1 : cpuModel == M68kCpuModel.M68060 ? 8 : cpuModel == M68kCpuModel.M68040 ? 4 : 2)} native clocks per motherboard clock, 16-bit OCS bus; physical CPU timing is not hardware-certified.");
if (traceAta && machine.GetInspectorView().Gayle?.Drive is { } ata)
    Console.WriteLine($"ATA_STOP {machine.Cycle} command={ata.Command:X2} status={ata.Status:X2} pio={ata.PioOffset}/{ata.PioLength} buffered={ata.BufferedWriteBytes} next={ata.NextCycle}");
if (machine.JitStatistics is { } jit) Console.WriteLine($"JIT compiledTraces={jit.CompiledTraces} compiledInstructions={jit.CompiledInstructions} fallbackInstructions={jit.FallbackInstructions} invalidations={jit.Invalidations}");
if (bootProbe is not null) Console.WriteLine("BOOT_PROBE diagnostic run: FPS/allocation totals are not acceptance measurements; native gameplay is not verified.");
var allocatedBytes = GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;
if (inputReplay && machine.CompletedFrames != (long)firstField + warmup + frames)
    throw new InvalidOperationException("Input replay advanced beyond its requested complete-field interval.");
var cpuChecksum = CreateCpuChecksum(machine.Cpu);
var hardwareChecksum = CreateHardwareChecksum(
    machine,
    serviceBlitter,
    (syntheticSpriteDma || syntheticPaulaManual) && supportsSpriteDma);

var workload = syntheticCiaTimer ? "cia-timer" : syntheticCopper ? "copper" : syntheticBitplanes ? "bitplanes" : syntheticDisplayDma ? "display-dma" : syntheticBlitter ? "blitter" : syntheticBlitterFill ? "blitter-fill" : syntheticBlitterLine ? "blitter-line" : syntheticPaulaManual ? "paula-manual" : syntheticSpriteDma ? "sprite-dma" : syntheticSprites ? "sprites" : syntheticRomStop ? "rom-stop" : syntheticRomLoop ? "rom-loop" : romPath is null ? "chip-loop" : "image";
var unsupported = ReadOptionalMachineProperty<string>(machine, "UnsupportedActiveFeature") ?? "none";
var producesPcm = ReadOptionalMachineProperty<bool>(machine, "AudioProducesPcm");
if (syntheticPaulaDma)
{
    workload = audioDmaOff ? "paula-dma-dormant" : "paula-dma";
    if (unsupported == "none")
        hardwareChecksum = AccumulatePaulaDmaChecksum(machine, hardwareChecksum, !audioDmaOff);
    if (producesPcm && !audioDmaOff)
    {
        var pcm = machine.AudioSamples.Span;
        var nonzeroLeft = false;
        var nonzeroRight = false;
        var changing = false;
        for (var sample = 0; sample < pcm.Length; sample += 2)
        {
            nonzeroLeft |= pcm[sample] != 0;
            nonzeroRight |= pcm[sample + 1] != 0;
            changing |= sample > 0 && (pcm[sample] != pcm[0] || pcm[sample + 1] != pcm[1]);
        }
        if (!nonzeroLeft || !nonzeroRight || !changing)
            throw new InvalidOperationException("The DMA workload did not produce changing stereo PCM.");
    }
}
if (diskSerial)
{
    workload += "-disk-serial";
    var position = ReadOptionalMachineProperty<int>(machine, "DiskBitPosition");
    var next = ReadOptionalMachineProperty<long>(machine, "DiskSerialNextCycle");
    if (next <= machine.Cycle || next == long.MaxValue || position == diskPositionBefore ||
        (machine.Intreq & 0x1000) == 0 || (machine.CiaBPendingInterrupts & 0x10) == 0)
        throw new InvalidOperationException("Disk input did not advance and produce sync/index signals.");
    hardwareChecksum = (hardwareChecksum ^ (uint)position) * 1099511628211UL;
    hardwareChecksum = (hardwareChecksum ^ ReadOptionalMachineProperty<ushort>(machine, "DiskInputShift")) * 1099511628211UL;
}
if (diskDma)
{
    workload += "-ram-dma";
    hardwareChecksum = (hardwareChecksum ^ diskRamChecksum) * 1099511628211UL;
    foreach (var value in machine.ChipRam.Span.Slice(0x50000, 0x7FFE))
        hardwareChecksum = (hardwareChecksum ^ value) * 1099511628211UL;
}
if (ciaTod)
{
    workload += "-cia-tod";
    var a = ReadOptionalMachineProperty<uint>(machine, "CiaATod");
    var b = ReadOptionalMachineProperty<uint>(machine, "CiaBTod");
    if (a != ((machine.CompletedFrames - todStartFrame) & 0xFFFFFF) ||
        b != ((machine.Cycle / 454 - todStartCycle / 454) & 0xFFFFFF))
        throw new InvalidOperationException("TOD did not count every field/line in the connected workload.");
    hardwareChecksum = (hardwareChecksum ^ a) * 1099511628211UL;
    hardwareChecksum = (hardwareChecksum ^ b) * 1099511628211UL;
}
if (inputReplay)
{
    workload += "-input-replay";
    hardwareChecksum = (hardwareChecksum ^ inputChecksum) * 1099511628211UL;
}
if (wideOutput) workload += "-wide";
if (hires) workload += "-hires";
if (startupDiagnostic) workload += "-startup-diagnostic";
var timingPolicy = cd32 ? "cd32-data-seek-v2" : machine.IsAga ? cpuModel == M68kCpuModel.M68EC020 ? "a1200-initial-v1" : "a1200-accelerator-v1" : "ocs-accelerator-v1";
Console.WriteLine($"engine={(cd32 ? "lightweight-cd32" : "lightweight-a500")} workload={workload}{(cpuModel == M68kCpuModel.M68000 ? string.Empty : $" cpuModel={cpuModel} timingPolicy={timingPolicy}")} executionMode={cpuExecutionMode} cpuMode={(scalarCpu ? "scalar" : "conservative-batch")} warmup={warmup} frames={frames} completed={machine.CompletedFrames} fps={frames / stopwatch.Elapsed.TotalSeconds:F2} cycle={machine.Cycle} cpu=0x{cpuChecksum:X16} hardware=0x{hardwareChecksum:X16} output=0x{checksum:X16} pixels={machine.Framebuffer.Length} audioSamples={machine.AudioSamples.Length} pcm={(producesPcm ? "real" : "placeholder")} allocated={allocatedBytes} adf={machine.IsAdfMounted} unsupported={unsupported}");
if (unsupported != "none")
    Environment.ExitCode = 2;
// Host exports are after all timing/allocation samples and never replace the input implicitly.
try
{
    if (saveStatePath != null) SaveMachine(machine, saveStatePath);
    foreach (var export in exportDisks)
    {
        WriteExport(Path.GetFullPath(export.Path), machine.ExportAdf(export.Drive), overwrite: restored is null);
        Console.WriteLine($"Exported DF{export.Drive} to {Path.GetFullPath(export.Path)}");
    }
}
catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or InvalidOperationException)
{
    Console.Error.WriteLine("State or disk export failed: " + ex.Message);
    Environment.ExitCode = 2;
}
#if LIGHTWEIGHT_CD32
if (cd32 && (exportNvramPath != null || (restored == null && nvramPath != null)))
{
    var contents = machine.GetCd32NvramForSave(out bool changed);
    try
    {
        if (restored == null && nvramPath != null && changed)
        {
            WriteExport(nvramPath, contents, overwrite: true);
            machine.MarkCd32NvramSaved();
        }
        if (exportNvramPath != null)
            WriteExport(exportNvramPath, contents, overwrite: false);
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
    {
        Console.Error.WriteLine("CD32 NVRAM save failed: " + ex.Message);
        Environment.ExitCode = 2;
    }
}

static bool PathsEqual(string fullPath, string? other)
{
    if (other is null) return false;
    var selector = other.IndexOf("#/", StringComparison.Ordinal);
    if (selector >= 0) other = other[..selector];
    return string.Equals(fullPath, Path.GetFullPath(other),
        OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
}
#endif

static void SaveMachine(LightweightA500Machine machine, string path)
{
    long length = 0;
    string? hash = null;
    WriteOutput(path, false, state =>
    {
        machine.SaveState(state);
        length = state.Length;
        state.Position = 0;
        hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(state));
    });
    Console.WriteLine($"STATE field={machine.CompletedFrames} bytes={length} sha256={hash}");
}

static void WriteExport(string path, ReadOnlyMemory<byte> contents, bool overwrite)
    => WriteOutput(path, overwrite, target => target.Write(contents.Span));

static void WriteOutput(string path, bool overwrite, Action<FileStream> write)
{
    var temporary = Path.Combine(Path.GetDirectoryName(path)!, Path.GetRandomFileName());
    var ownTemporary = false;
    try
    {
        using (var target = new FileStream(temporary, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
        {
            ownTemporary = true;
            write(target);
            target.Flush(flushToDisk: true);
        }
        File.Move(temporary, path, overwrite);
        ownTemporary = false;
    }
    finally
    {
        if (ownTemporary) File.Delete(temporary);
    }
}

// Separate methods keep the same runner usable with frozen pre-DMA engines.
[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
static LightweightA500Configuration ConfigureAcceleratedCpu(
    M68kCpuModel model, M68kExecutionMode mode, int multiplier)
{
    LightweightA500Machine.ValidateCpuClockMultiplier(multiplier, model, mode);
    return new LightweightA500Configuration { CpuClockMultiplier = multiplier };
}

[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
static void ConfigureInputReplay(LightweightA500Machine m, int cpuClockMultiplier)
{
    if (m.GetType().GetProperty("KeyboardWaitingForHandshake", BindingFlags.Instance | BindingFlags.NonPublic) is null)
        throw new InvalidOperationException("This engine has no input execution path.");
    var cycle = m.Cycle;
    m.WriteByte(0xBFED01, 0x88, ref cycle, Copper68k.M68kBusAccessKind.CpuDataWrite);
    m.WriteCustomRegisterFromCopper(0x09A, 0xC008, m.Cycle);
    m.Cpu.Cycles = m.Cycle * cpuClockMultiplier;
}

[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
static void BeginInputReplayFrame(LightweightA500Machine m, int frame, int cpuClockMultiplier)
{
    if (frame != 0)
    {
        if (!m.KeyboardWaitingForHandshake)
            throw new InvalidOperationException("Previous keyboard byte was not awaiting a hardware handshake.");
        var cycle = m.Cycle;
        m.WriteByte(0xBFEE01, 0x40, ref cycle, Copper68k.M68kBusAccessKind.CpuDataWrite);
        m.AdvanceHardwareTo(m.Cycle + 604);
        cycle = m.Cycle;
        m.WriteByte(0xBFEE01, 0, ref cycle, Copper68k.M68kBusAccessKind.CpuDataWrite);
        m.WriteCustomRegisterFromCopper(0x09C, 8, m.Cycle);
    }
    var joystick = (byte)((1 << (frame & 3)) | ((frame & 1) * 0x10));
    m.SubmitInput(new(0, joystick, (byte)(frame & 3), (short)(frame % 7 - 3),
        (short)((frame & 1) == 0 ? 1 : -1), (ushort)(0x135 | ((frame & 1) << 7))));
    m.Cpu.Cycles = m.Cycle * cpuClockMultiplier;
}

[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
static ulong ConsumeInputReplayFrame(LightweightA500Machine m, int frame, ulong hash, int cpuClockMultiplier)
{
    var cycle = m.Cycle;
    var sdr = m.ReadByte(0xBFEC01, ref cycle, Copper68k.M68kBusAccessKind.CpuDataRead);
    var icr = m.ReadByte(0xBFED01, ref cycle, Copper68k.M68kBusAccessKind.CpuDataRead);
    var fire = m.ReadByte(0xBFE001, ref cycle, Copper68k.M68kBusAccessKind.CpuDataRead);
    var joy0 = m.ReadWord(0xDFF00A, ref cycle, Copper68k.M68kBusAccessKind.CpuDataRead);
    var joy1 = m.ReadWord(0xDFF00C, ref cycle, Copper68k.M68kBusAccessKind.CpuDataRead);
    var pot = m.ReadWord(0xDFF016, ref cycle, Copper68k.M68kBusAccessKind.CpuDataRead);
    var remainder = (frame + 1) % 7;
    var x = unchecked((byte)(remainder * (remainder - 1) / 2 - 3 * remainder));
    var expectedJoy0 = (((frame + 1) & 1) << 8) | x;
    var expectedJoy1 = (frame & 3) switch { 0 => 0x0100, 1 => 1, 2 => 0x0300, _ => 3 };
    if (!m.KeyboardWaitingForHandshake || sdr != ((frame & 1) == 0 ? 0x95 : 0x94) ||
        (icr & 0x88) != 0x88 || joy0 != expectedJoy0 || joy1 != expectedJoy1 ||
        (fire & 0xC0) != ((frame & 1) == 0 ? 0xC0 : 0) ||
        (pot & 0x0400) != ((frame & 2) == 0 ? 0x0400 : 0))
        throw new InvalidOperationException($"Input replay mismatch at field {frame}: SDR={sdr:X2}, ICR={icr:X2}, JOY={joy0:X4}/{joy1:X4}.");
    m.Cpu.Cycles = m.Cycle * cpuClockMultiplier;
    hash = (hash ^ sdr) * 1099511628211UL;
    hash = (hash ^ joy0) * 1099511628211UL;
    hash = (hash ^ joy1) * 1099511628211UL;
    hash = (hash ^ fire) * 1099511628211UL;
    return (hash ^ pot) * 1099511628211UL;
}

static void ConfigureTod(LightweightA500Machine machine, int cpuClockMultiplier)
{
    if (machine.GetType().GetProperty("CiaATod", BindingFlags.Instance | BindingFlags.NonPublic) is null)
        throw new InvalidOperationException("This engine has no TOD execution path.");
    var cycle = machine.Cycle;
    machine.WriteByte(0xBFE801, 0, ref cycle, Copper68k.M68kBusAccessKind.CpuDataWrite);
    machine.WriteByte(0xBFD800, 0, ref cycle, Copper68k.M68kBusAccessKind.CpuDataWrite);
    machine.Cpu.Cycles = cycle * cpuClockMultiplier;
}

static int PrepareDiskDmaFrame(LightweightA500Machine machine)
{
    if (!machine.DiskDmaActive)
    {
        machine.WriteCustomRegisterFromCopper(0x024, 0x4000, machine.Cycle);
        machine.WriteCustomRegisterFromCopper(0x020, 5, machine.Cycle);
        machine.WriteCustomRegisterFromCopper(0x022, 0, machine.Cycle);
        machine.WriteCustomRegisterFromCopper(0x024, 0xBFFF, machine.Cycle);
        machine.WriteCustomRegisterFromCopper(0x024, 0xBFFF, machine.Cycle);
    }
    return machine.DiskDmaRemaining;
}

static ulong ConsumeDiskDmaFrame(LightweightA500Machine machine, int before, ulong hash)
{
    var after = machine.GetDiskPointer();
    // A last address can be accepted before the frame boundary and commit
    // after it. Count actual completed RAM words, not address advancement.
    if (machine.DiskDmaRemaining >= before || after > 0x57FFE)
        throw new InvalidOperationException($"Disk DMA did not complete RAM words on frame {machine.CompletedFrames}: remaining {before}->{machine.DiskDmaRemaining}, pointer {after:X}, unsupported={machine.UnsupportedActiveFeature}.");
    hash = (hash ^ after) * 1099511628211UL;
    return (hash ^ machine.GetCustomRegister(LightweightRegisters.Dskdatr)) * 1099511628211UL;
}

static ulong CreateCpuChecksum(Copper68k.M68kCpuState cpu)
{
    var hash = 1469598103934665603UL;
    hash = (hash ^ cpu.ProgramCounter) * 1099511628211UL;
    hash = (hash ^ cpu.StatusRegister) * 1099511628211UL;
    hash = (hash ^ (ulong)cpu.Cycles) * 1099511628211UL;
    foreach (var value in cpu.D) hash = (hash ^ value) * 1099511628211UL;
    foreach (var value in cpu.A) hash = (hash ^ value) * 1099511628211UL;
    return hash;
}

static ulong AccumulateOutputChecksum(
    LightweightA500Machine machine,
    ulong hash,
    int frame)
{
    const ulong prime = 1099511628211UL;
    const int pixelSamples = 257;
    const int audioSamples = 61;
    var pixels = machine.Framebuffer.Span;
    var audio = machine.AudioSamples.Span;
    hash = (hash ^ (uint)pixels.Length) * prime;
    hash = (hash ^ (uint)audio.Length) * prime;

    var pixelIndex = (frame * 131) % pixels.Length;
    for (var sample = 0; sample < pixelSamples; sample++)
    {
        hash = (hash ^ (uint)pixels[pixelIndex]) * prime;
        pixelIndex += 557;
        if (pixelIndex >= pixels.Length)
            pixelIndex -= pixels.Length;
    }

    // A recovered sync signal can publish a partial or empty PCM interval.
    // Preserve the ordinary workload's exact sampling/fingerprint protocol.
    if (audio.Length == 0) return hash;
    var audioIndex = (frame * 17) % audio.Length;
    for (var sample = 0; sample < audioSamples; sample++)
    {
        hash = (hash ^ (ushort)audio[audioIndex]) * prime;
        audioIndex += 31;
        while (audioIndex >= audio.Length)
            audioIndex -= audio.Length;
    }
    return hash;
}

static ulong CreateHardwareChecksum(
    LightweightA500Machine machine,
    bool includeBlitter,
    bool includeSpriteDma)
{
    var hash = 1469598103934665603UL;
    hash = (hash ^ (ulong)machine.Cycle) * 1099511628211UL;
    hash = (hash ^ (uint)machine.BeamLine) * 1099511628211UL;
    hash = (hash ^ (uint)machine.BeamColorClock) * 1099511628211UL;
    hash = (hash ^ machine.Dmacon) * 1099511628211UL;
    hash = (hash ^ machine.Intena) * 1099511628211UL;
    hash = (hash ^ machine.Intreq) * 1099511628211UL;
    hash = (hash ^ machine.CopperProgramCounter) * 1099511628211UL;
    hash = (hash ^ machine.GetCustomRegister(0x180)) * 1099511628211UL;
    hash = (hash ^ (ulong)machine.BitplaneLastOutputCycle) * 1099511628211UL;
    if (includeBlitter)
    {
        hash = (hash ^ (ReadOptionalMachineProperty<bool>(machine, "BlitterStatusBusy") ? 1UL : 0UL)) * 1099511628211UL;
        hash = (hash ^ (ReadOptionalMachineProperty<bool>(machine, "BlitterActive") ? 1UL : 0UL)) * 1099511628211UL;
        hash = (hash ^ (ulong)ReadOptionalMachineProperty<long>(machine, "BlitterLastOutputCycle")) * 1099511628211UL;
        hash = (hash ^ InvokeOptionalMachineUInt32(machine, "GetBlitterPointer", LightweightRegisters.Bltapth)) * 1099511628211UL;
        hash = (hash ^ InvokeOptionalMachineUInt32(machine, "GetBlitterPointer", LightweightRegisters.Bltdpth)) * 1099511628211UL;
    }
    if (includeSpriteDma)
    {
        hash = (hash ^ (ulong)ReadOptionalMachineProperty<long>(machine,
            "SpriteDmaLastOutputCycle")) * 1099511628211UL;
        for (var sprite = 0; sprite < 8; sprite++)
        {
            hash = (hash ^ InvokeOptionalMachineUInt32Int(
                machine,
                "GetLiveSpritePointer",
                sprite)) * 1099511628211UL;
        }
    }
    for (var plane = 0; plane < 6; plane++)
    {
        hash = (hash ^ machine.GetLiveBitplanePointer(plane)) * 1099511628211UL;
        hash = (hash ^ machine.GetBitplaneDataLatch(plane)) * 1099511628211UL;
    }
    hash = (hash ^ (ReadOptionalMachineProperty<bool>(machine, "VideoActive") ? 1UL : 0UL)) * 1099511628211UL;
    hash = (hash ^ (machine.RomOverlayEnabled ? 1UL : 0UL)) * 1099511628211UL;
    return hash;
}

static T? ReadOptionalMachineProperty<T>(
    LightweightA500Machine machine,
    string propertyName)
{
    var property = machine.GetType().GetProperty(
        propertyName,
        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
    return property?.GetValue(machine) is T value ? value : default;
}

static uint InvokeOptionalMachineUInt32(
    LightweightA500Machine machine,
    string methodName,
    ushort argument)
{
    var method = machine.GetType().GetMethod(
        methodName,
        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
        binder: null,
        types: [typeof(ushort)],
        modifiers: null);
    return method?.Invoke(machine, [argument]) is uint value ? value : 0;
}

static uint InvokeOptionalMachineUInt32Int(
    LightweightA500Machine machine,
    string methodName,
    int argument)
{
    var method = machine.GetType().GetMethod(
        methodName,
        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
        binder: null,
        types: [typeof(int)],
        modifiers: null);
    return method?.Invoke(machine, [argument]) is uint value ? value : 0;
}

static void ConfigureSyntheticCiaTimer(LightweightA500Machine machine)
{
    long cycle = machine.Cycle;
    machine.WriteByte(0x00BFD400, 0xE8, ref cycle, Copper68k.M68kBusAccessKind.CpuDataWrite);
    machine.WriteByte(0x00BFD500, 0x03, ref cycle, Copper68k.M68kBusAccessKind.CpuDataWrite);
    machine.WriteByte(0x00BFDD00, 0x81, ref cycle, Copper68k.M68kBusAccessKind.CpuDataWrite);
    machine.WriteByte(0x00BFDE00, 0x11, ref cycle, Copper68k.M68kBusAccessKind.CpuDataWrite);
    machine.Cpu.Cycles = cycle;
}

static void ConfigureSyntheticCopper(LightweightA500Machine machine)
{
    const uint list = 0x2000;
    long cycle = machine.Cycle;
    WriteMachineWord(machine, list + 0, 0x0180, ref cycle);
    WriteMachineWord(machine, list + 2, 0x0001, ref cycle);
    WriteMachineWord(machine, list + 4, 0x0180, ref cycle);
    WriteMachineWord(machine, list + 6, 0x0F00, ref cycle);
    WriteMachineWord(machine, list + 8, 0x0088, ref cycle);
    WriteMachineWord(machine, list + 10, 0x0000, ref cycle);
    WriteMachineWord(machine, LightweightA500Machine.CustomBase + 0x080, 0, ref cycle);
    WriteMachineWord(machine, LightweightA500Machine.CustomBase + 0x082, (ushort)list, ref cycle);
    WriteMachineWord(machine, LightweightA500Machine.CustomBase + 0x096, 0x8280, ref cycle);
    WriteMachineWord(machine, LightweightA500Machine.CustomBase + 0x088, 0, ref cycle);
    machine.Cpu.Cycles = cycle;
}

static void ConfigureSyntheticBitplanes(LightweightA500Machine machine, bool hires = false)
{
    var wordsPerLine = hires ? 40 : 20;
    var rewindOneLineModulo = unchecked((ushort)(-2 * wordsPerLine));
    long cycle = machine.Cycle;
    for (var plane = 0; plane < (hires ? 4 : 6); plane++)
    {
        var pointer = 0x10000u + (uint)(plane * 0x8000);
        for (var word = 0; word < wordsPerLine; word++)
        {
            var pattern = (ushort)(0xA55A ^ (plane * 0x1111) ^ (word * 0x2493));
            WriteMachineWord(machine, pointer + (uint)(word * 2), pattern, ref cycle);
        }
        WriteMachineWord(
            machine,
            LightweightA500Machine.CustomBase + 0x0E0u + (uint)(plane * 4),
            (ushort)(pointer >> 16),
            ref cycle);
        WriteMachineWord(
            machine,
            LightweightA500Machine.CustomBase + 0x0E2u + (uint)(plane * 4),
            (ushort)pointer,
            ref cycle);
    }
    WriteMachineWord(machine, LightweightA500Machine.CustomBase + 0x08E, 0x2C81, ref cycle);
    WriteMachineWord(machine, LightweightA500Machine.CustomBase + 0x090, 0x2CC1, ref cycle);
    WriteMachineWord(machine, LightweightA500Machine.CustomBase + 0x092, hires ? (ushort)0x003C : (ushort)0x0038, ref cycle);
    WriteMachineWord(machine, LightweightA500Machine.CustomBase + 0x094, hires ? (ushort)0x00D4 : (ushort)0x00D0, ref cycle);
    WriteMachineWord(machine, LightweightA500Machine.CustomBase + 0x108, rewindOneLineModulo, ref cycle);
    WriteMachineWord(machine, LightweightA500Machine.CustomBase + 0x10A, rewindOneLineModulo, ref cycle);
    for (var color = 1; color < 32; color++)
    {
        var rgb = (ushort)(((color & 7) << 8) |
            (((color * 3) & 15) << 4) | ((color * 5) & 15));
        WriteMachineWord(
            machine,
            LightweightA500Machine.CustomBase + 0x180u + (uint)(color * 2),
            rgb,
            ref cycle);
    }
    WriteMachineWord(machine, LightweightA500Machine.CustomBase + 0x100, hires ? (ushort)0xC200 : (ushort)0x6000, ref cycle);
    WriteMachineWord(machine, LightweightA500Machine.CustomBase + 0x096, 0x8300, ref cycle);
    machine.Cpu.Cycles = cycle;
}

static void ConfigureSyntheticBlitter(
    LightweightA500Machine machine,
    bool descendingFill,
    bool lineMode)
{
    const uint sourceA = 0x10000;
    const uint sourceB = 0x18000;
    const uint sourceC = 0x20000;
    const uint destinationD = 0x28000;
    long cycle = machine.Cycle;
    for (var word = 0; word < 256; word++)
    {
        WriteMachineWord(machine, sourceA + (uint)(word * 2),
            (ushort)(0xA55A ^ (word * 0x1249)), ref cycle);
        WriteMachineWord(machine, sourceB + (uint)(word * 2),
            (ushort)(0x0F0F ^ (word * 0x2493)), ref cycle);
        WriteMachineWord(machine, sourceC + (uint)(word * 2),
            (ushort)(0x3333 ^ (word * 0x1111)), ref cycle);
    }
    WriteMachineWord(machine, LightweightA500Machine.CustomBase + LightweightRegisters.Bltcon0, 0x0FCA, ref cycle);
    WriteMachineWord(machine, LightweightA500Machine.CustomBase + LightweightRegisters.Bltcon1, lineMode ? (ushort)0x0001 : descendingFill ? (ushort)0x0012 : (ushort)0, ref cycle);
    WriteMachineWord(machine, LightweightA500Machine.CustomBase + LightweightRegisters.Bltafwm, 0xFFFF, ref cycle);
    WriteMachineWord(machine, LightweightA500Machine.CustomBase + LightweightRegisters.Bltalwm, 0xFFFF, ref cycle);
    WriteMachineWord(machine, LightweightA500Machine.CustomBase + LightweightRegisters.Bltamod, 0, ref cycle);
    WriteMachineWord(machine, LightweightA500Machine.CustomBase + LightweightRegisters.Bltbmod, 0, ref cycle);
    WriteMachineWord(machine, LightweightA500Machine.CustomBase + LightweightRegisters.Bltcmod, lineMode ? (ushort)0x0020 : (ushort)0, ref cycle);
    WriteMachineWord(machine, LightweightA500Machine.CustomBase + LightweightRegisters.Bltdmod, 0, ref cycle);
    if (lineMode)
        WriteMachineWord(machine, LightweightA500Machine.CustomBase + LightweightRegisters.Bltadat, 0x8000, ref cycle);
    WriteBlitterPointer(machine, LightweightRegisters.Bltapth, lineMode ? 0u : descendingFill ? sourceA + 0x1FFFE : sourceA, ref cycle);
    WriteBlitterPointer(machine, LightweightRegisters.Bltbpth, descendingFill ? sourceB + 0x1FFFE : sourceB, ref cycle);
    WriteBlitterPointer(machine, LightweightRegisters.Bltcpth, descendingFill ? sourceC + 0x1FFFE : sourceC, ref cycle);
    WriteBlitterPointer(machine, LightweightRegisters.Bltdpth, descendingFill ? destinationD + 0x1FFFE : destinationD, ref cycle);
    WriteMachineWord(machine, LightweightA500Machine.CustomBase + LightweightRegisters.DmaconWrite, 0x8640, ref cycle);
    var size = lineMode ? (ushort)0x0002 : (ushort)0;
    WriteMachineWord(machine, LightweightA500Machine.CustomBase + LightweightRegisters.Bltsize, size, ref cycle);
    if (lineMode)
        WriteMachineWord(machine, LightweightA500Machine.CustomBase + LightweightRegisters.Bltsize, size, ref cycle);
    machine.Cpu.Cycles = cycle;
}

static void ConfigureSyntheticSprites(LightweightA500Machine machine)
{
    const int firstX = 129;
    const int firstY = 44;
    long cycle = machine.Cycle;
    WriteMachineWord(
        machine,
        LightweightA500Machine.CustomBase + LightweightRegisters.Bplcon2,
        0x0020,
        ref cycle);
    for (var sprite = 0; sprite < 8; sprite++)
    {
        var x = firstX + (sprite * 32);
        var y = firstY + (sprite & 3);
        var horizontal = x - 1;
        var stop = y + 1;
        var attached = (sprite & 1) != 0 && (sprite == 1 || sprite == 5);
        var pos = (ushort)(((y & 0xFF) << 8) | ((horizontal >> 1) & 0xFF));
        var ctl = (ushort)(((stop & 0xFF) << 8) |
            (horizontal & 1) |
            ((stop & 0x100) != 0 ? 0x0002 : 0) |
            ((y & 0x100) != 0 ? 0x0004 : 0) |
            (attached ? 0x0080 : 0));
        var register = LightweightA500Machine.CustomBase + 0x140u +
            (uint)(sprite * 8);
        WriteMachineWord(machine, register, pos, ref cycle);
        WriteMachineWord(machine, register + 2, ctl, ref cycle);
        WriteMachineWord(machine, register + 6,
            (ushort)(0xA55A ^ (sprite * 0x1111)), ref cycle);
        WriteMachineWord(machine, register + 4,
            (ushort)(0xF00F ^ (sprite * 0x2493)), ref cycle);
    }
    machine.Cpu.Cycles = Math.Max(machine.Cpu.Cycles, cycle);
}

static void ConfigureSyntheticSpriteDma(LightweightA500Machine machine)
{
    const int firstX = 129;
    const int firstY = 44;
    const int height = 240;
    for (var sprite = 0; sprite < 8; sprite++)
    {
        var address = GetSyntheticSpriteDmaAddress(sprite);
        var x = firstX + (sprite * 32);
        var horizontal = x - 1;
        var stop = firstY + height;
        var attached = (sprite & 1) != 0 && (sprite == 1 || sprite == 5);
        var pos = (ushort)(((firstY & 0xFF) << 8) |
            ((horizontal >> 1) & 0xFF));
        var ctl = (ushort)(((stop & 0xFF) << 8) |
            (horizontal & 1) |
            ((stop & 0x100) != 0 ? 0x0002 : 0) |
            ((firstY & 0x100) != 0 ? 0x0004 : 0) |
            (attached ? 0x0080 : 0));
        machine.WriteChipWordDma(address, pos);
        machine.WriteChipWordDma(address + 2, ctl);
        for (var row = 0; row < height; row++)
        {
            machine.WriteChipWordDma(
                address + 4u + (uint)(row * 4),
                (ushort)(0xF00F ^ (sprite * 0x2493) ^ (row * 0x0111)));
            machine.WriteChipWordDma(
                address + 6u + (uint)(row * 4),
                (ushort)(0xA55A ^ (sprite * 0x1111) ^ (row * 0x0249)));
        }
        machine.WriteChipWordDma(address + 4u + (uint)(height * 4), 0);
        machine.WriteChipWordDma(address + 6u + (uint)(height * 4), 0);
    }

    RearmSyntheticSpriteDma(machine);
    long cycle = machine.Cycle;
    WriteMachineWord(
        machine,
        LightweightA500Machine.CustomBase + LightweightRegisters.DmaconWrite,
        0x8220,
        ref cycle);
    machine.Cpu.Cycles = Math.Max(machine.Cpu.Cycles, cycle);
}

static void RearmSyntheticSpriteDma(LightweightA500Machine machine)
{
    long cycle = machine.Cycle;
    for (var sprite = 0; sprite < 8; sprite++)
    {
        var pointer = GetSyntheticSpriteDmaAddress(sprite);
        var highOffset = (ushort)(LightweightRegisters.SpritePointerFirst +
            (sprite * 4));
        WriteMachineWord(
            machine,
            LightweightA500Machine.CustomBase + highOffset,
            (ushort)(pointer >> 16),
            ref cycle);
        WriteMachineWord(
            machine,
            LightweightA500Machine.CustomBase + highOffset + 2u,
            (ushort)pointer,
            ref cycle);
    }
    machine.Cpu.Cycles = Math.Max(machine.Cpu.Cycles, cycle);
}

static uint GetSyntheticSpriteDmaAddress(int sprite)
    => 0x48000u + (uint)(sprite * 0x800);

static void ConfigureSyntheticPaulaManual(LightweightA500Machine machine)
{
    long cycle = machine.Cycle;
    WriteMachineWord(
        machine,
        LightweightA500Machine.CustomBase + LightweightRegisters.IntenaWrite,
        0xC780,
        ref cycle);
    for (var channel = 0; channel < 4; channel++)
    {
        var registerBase = (uint)(LightweightRegisters.Aud0lch + (channel * 0x10));
        WriteMachineWord(
            machine,
            LightweightA500Machine.CustomBase + registerBase + 6u,
            428,
            ref cycle);
        WriteMachineWord(
            machine,
            LightweightA500Machine.CustomBase + registerBase + 8u,
            64,
            ref cycle);
    }
    machine.Cpu.Cycles = Math.Max(machine.Cpu.Cycles, cycle);
    RearmSyntheticPaulaManual(machine);
}

static void ConfigureSyntheticPaulaDma(LightweightA500Machine machine, bool enabled)
{
    long cycle = machine.Cycle;
    for (var channel = 0; channel < 4; channel++)
    {
        var address = 0x4E000u + (uint)channel * 0x100;
        for (var word = 0; word < 64; word++)
            machine.WriteChipWordDma(address + (uint)word * 2,
                (ushort)(0x20E0 ^ word * 0x0103 ^ channel * 0x1111));
        var b = LightweightA500Machine.CustomBase + 0x0A0u + (uint)channel * 16;
        WriteMachineWord(machine, b, (ushort)(address >> 16), ref cycle);
        WriteMachineWord(machine, b + 2, (ushort)address, ref cycle);
        WriteMachineWord(machine, b + 4, 64, ref cycle);
        WriteMachineWord(machine, b + 6, (ushort)(128 + channel * 100), ref cycle);
        WriteMachineWord(machine, b + 8, 64, ref cycle);
    }
    WriteMachineWord(machine, LightweightA500Machine.CustomBase + 0x096,
        enabled ? (ushort)0x820F : (ushort)0x8200, ref cycle);
    machine.Cpu.Cycles = Math.Max(machine.Cpu.Cycles, cycle);
}

static ulong AccumulatePaulaDmaChecksum(LightweightA500Machine machine, ulong hash, bool enabled)
{
    for (var channel = 0; channel < 4; channel++)
    {
        var state = machine.GetPaulaChannelSnapshot(channel);
        if (state.DmaEnabled != enabled || enabled &&
            (!state.HasOutputWord || state.ManualPlayback || state.CurrentAddress == 0))
            throw new InvalidOperationException("The DMA workload did not execute all four audio channels.");
        hash = (hash ^ state.CurrentAddress) * 1099511628211UL;
        hash = (hash ^ (uint)state.RemainingWords) * 1099511628211UL;
        hash = (hash ^ state.OutputLatch) * 1099511628211UL;
        hash = (hash ^ unchecked((byte)state.CurrentSample)) * 1099511628211UL;
        hash = (hash ^ (ulong)state.NextSampleCycle) * 1099511628211UL;
        hash = (hash ^ (state.DelayedInterruptPending ? 1UL : 0UL)) * 1099511628211UL;
    }
    return hash;
}

static void RearmSyntheticPaulaManual(LightweightA500Machine machine)
{
    long cycle = machine.Cycle;
    WriteMachineWord(
        machine,
        LightweightA500Machine.CustomBase + LightweightRegisters.IntreqWrite,
        0x0780,
        ref cycle);
    for (var channel = 0; channel < 4; channel++)
    {
        var registerBase = (uint)(LightweightRegisters.Aud0lch + (channel * 0x10));
        var word = (ushort)(0x20E0 ^ (channel * 0x1111));
        WriteMachineWord(
            machine,
            LightweightA500Machine.CustomBase + registerBase + 0x0Au,
            word,
            ref cycle);
    }
    machine.Cpu.Cycles = Math.Max(machine.Cpu.Cycles, cycle);
}

static void RearmSyntheticBlitter(
    LightweightA500Machine machine,
    bool descendingFill,
    bool lineMode)
{
    if (machine.BlitterActive)
        return;

    long cycle = machine.Cycle;
    WriteBlitterPointer(machine, LightweightRegisters.Bltapth, lineMode ? 0u : descendingFill ? 0x2FFFEu : 0x10000u, ref cycle);
    WriteBlitterPointer(machine, LightweightRegisters.Bltbpth, descendingFill ? 0x37FFEu : 0x18000u, ref cycle);
    WriteBlitterPointer(machine, LightweightRegisters.Bltcpth, descendingFill ? 0x3FFFEu : 0x20000u, ref cycle);
    WriteBlitterPointer(machine, LightweightRegisters.Bltdpth, descendingFill ? 0x47FFEu : 0x28000u, ref cycle);
    WriteMachineWord(machine, LightweightA500Machine.CustomBase + LightweightRegisters.IntreqWrite, 0x0040, ref cycle);
    var size = lineMode ? (ushort)0x0002 : (ushort)0;
    WriteMachineWord(machine, LightweightA500Machine.CustomBase + LightweightRegisters.Bltsize, size, ref cycle);
    if (lineMode)
        WriteMachineWord(machine, LightweightA500Machine.CustomBase + LightweightRegisters.Bltsize, size, ref cycle);
    machine.Cpu.Cycles = Math.Max(machine.Cpu.Cycles, cycle);
}

static void WriteBlitterPointer(
    LightweightA500Machine machine,
    ushort highOffset,
    uint pointer,
    ref long cycle)
{
    WriteMachineWord(machine, LightweightA500Machine.CustomBase + highOffset,
        (ushort)(pointer >> 16), ref cycle);
    WriteMachineWord(machine, LightweightA500Machine.CustomBase + highOffset + 2u,
        (ushort)pointer, ref cycle);
}

static void WriteMachineWord(
    LightweightA500Machine machine,
    uint address,
    ushort value,
    ref long cycle)
    => machine.WriteWord(
        address,
        value,
        ref cycle,
        Copper68k.M68kBusAccessKind.CpuDataWrite);

static void ExecuteMeasuredFrame(
    LightweightA500Machine machine,
    bool serviceCiaTimer,
    bool serviceBlitter,
    bool descendingFill,
    bool lineMode,
    bool serviceSpriteDma,
    bool servicePaulaManual)
{
    machine.ExecuteFrame();
    if (serviceSpriteDma)
        RearmSyntheticSpriteDma(machine);
    if (serviceBlitter)
        RearmSyntheticBlitter(machine, descendingFill, lineMode);
    if (servicePaulaManual)
        RearmSyntheticPaulaManual(machine);
    if (!serviceCiaTimer)
        return;

    long cycle = machine.Cycle;
    _ = machine.ReadByte(0x00BFDD00, ref cycle, Copper68k.M68kBusAccessKind.CpuDataRead);
    machine.WriteWord(
        LightweightA500Machine.CustomBase + 0x09C,
        0x2000,
        ref cycle,
        Copper68k.M68kBusAccessKind.CpuDataWrite);
    machine.Cpu.Cycles = Math.Max(machine.Cpu.Cycles, cycle);
}

static byte[] CreateSyntheticRom(bool stopped)
{
    const int romBytes = 0x40000;
    const int codeOffset = 0x100;
    var rom = new byte[romBytes];
    WriteLong(rom, 0, 0x0007FFF0);
    WriteLong(rom, 4, 0x00FC0100);
    if (stopped)
    {
        WriteWord(rom, codeOffset, 0x4E72);
        WriteWord(rom, codeOffset + 2, 0x2700);
    }
    else
    {
        WriteWord(rom, codeOffset, 0x4E71);
        WriteWord(rom, codeOffset + 2, 0x60FC);
    }

    return rom;
}

static void WriteWord(Span<byte> bytes, int offset, ushort value)
{
    bytes[offset] = (byte)(value >> 8);
    bytes[offset + 1] = (byte)value;
}

static void WriteLong(Span<byte> bytes, int offset, uint value)
{
    bytes[offset] = (byte)(value >> 24);
    bytes[offset + 1] = (byte)(value >> 16);
    bytes[offset + 2] = (byte)(value >> 8);
    bytes[offset + 3] = (byte)value;
}

static byte[] ReadRom(string path) => ReadImage(path, rom: true);

static byte[] ReadImage(string path, bool rom = false)
{
    var split = path.IndexOf("#/", StringComparison.Ordinal);
    var archivePath = split >= 0 ? path[..split] : path;
    var entryName = split >= 0 ? path[(split + 2)..].Replace('\\', '/') : null;
    if (!archivePath.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        return rom ? CopperScreen.NativeRomImage.Read(path) : File.ReadAllBytes(path);
    using var archive = ZipFile.OpenRead(archivePath);
    string[] extensions = rom ? [".rom", ".bin", ".kick"] : [".adf", ".adz", ".dms", ".ipf", ".scp"];
    var entries = archive.Entries.Where(e => extensions.Contains(Path.GetExtension(e.Name), StringComparer.OrdinalIgnoreCase)).ToArray();
    var entry = entryName is not null ? archive.GetEntry(entryName) : entries.Length == 1 ? entries[0] : null;
    if (entry is null || !entries.Contains(entry)) throw new InvalidDataException("Select a single supported ZIP entry with archive.zip#/entry.");
    if (rom) return CopperScreen.NativeRomImage.Read(archivePath, entry);
    using var stream = entry.Open();
    using var output = new MemoryStream(checked((int)entry.Length));
    stream.CopyTo(output);
    return output.ToArray();
}
