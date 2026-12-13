using System.Reflection;
using System.Text.Json;
using CopperMod.Amiga.Lightweight;
using CopperDisk;

// Host-only, bounded snapshots. No CPU bus reads, engine callbacks or hot-path logging.
internal sealed class NativeBootProbe
{
    private readonly string _directory;
    private readonly bool _continueUnsupported;
    private readonly int _interval;
    private readonly IReadOnlySet<long>? _fields;
    private readonly bool _extended;
    private readonly IReadOnlyList<AmigaHardfileConfiguration> _hardfiles;
    private bool _sawUnsupported;
    private string? _lastVideoUnsupported;
    private bool _wroteCpuProfile;

    internal NativeBootProbe(string directory, bool continueUnsupported, int interval = 60, bool extended = false,
        IReadOnlyList<AmigaHardfileConfiguration>? hardfiles = null, IReadOnlySet<long>? fields = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(interval);
        _directory = Path.GetFullPath(directory);
        _continueUnsupported = continueUnsupported;
        _interval = interval;
        _fields = fields;
        _extended = extended;
        _hardfiles = hardfiles ?? [];
        Directory.CreateDirectory(_directory);
    }

    internal void ExecuteFrame(LightweightA500Machine machine, bool last)
    {
        if (!_wroteCpuProfile && machine.CpuModel != Copper68k.M68kCpuModel.M68000)
        {
            var timingPolicy = machine.IsAga ? "a1200-initial-v1" : "ocs-accelerator-v1";
#if LIGHTWEIGHT_CD32
            if (machine.Cd32Region.HasValue) timingPolicy = "cd32-data-seek-v2";
#endif
            File.WriteAllText(Path.Combine(_directory, "cpu-profile.json"), JsonSerializer.Serialize(new
            {
                schemaVersion = 1, cpuModel = machine.CpuModel.ToString(), experimental = true,
                nativeClocksPerMotherboardClock = machine.CpuModel == Copper68k.M68kCpuModel.M68060 ? 8 : machine.CpuModel == Copper68k.M68kCpuModel.M68040 ? 4 : 2,
                motherboardBusBits = machine.IsAga ? 32 : 16,
                instructionTiming = machine.CpuModel is Copper68k.M68kCpuModel.M68040 or Copper68k.M68kCpuModel.M68060 ? "approximate-fixed" : "approximate-operand-shape",
                timingPolicy,
                copper68k = typeof(Copper68k.M68kCpuState).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            }));
            _wroteCpuProfile = true;
        }
        try { machine.ExecuteFrame(); }
        catch
        {
            Capture(machine);
            throw;
        }
        var videoUnsupported = Field<LightweightVideo>(machine, "_video").UnsupportedActiveFeature;
        if (last || machine.CompletedFrames == 1 || machine.CompletedFrames % _interval == 0 ||
            _fields?.Contains(machine.CompletedFrames) == true || videoUnsupported != _lastVideoUnsupported ||
            (!_sawUnsupported && machine.UnsupportedActiveFeature is not null))
            Capture(machine);
        _lastVideoUnsupported = videoUnsupported;
        _sawUnsupported |= machine.UnsupportedActiveFeature is not null;
        if (_sawUnsupported && !_continueUnsupported)
            throw new InvalidOperationException(machine.UnsupportedActiveFeature);
    }

    private void Capture(LightweightA500Machine m)
    {
        var registers = Field<LightweightRegisters>(m, "_registers");
        var clock = Field<LightweightClock>(m, "_clock");
        var drives = Field<LightweightFloppyDrive[]>(m, "_floppies");
        var drive = drives.FirstOrDefault();
        var stem = Path.Combine(_directory, $"frame-{m.CompletedFrames:D6}");
        var state = new
        {
            frame = m.CompletedFrames, cycle = m.Cycle, beam = new[] { m.BeamLine, m.BeamColorClock },
            // Bounded audio output can advance frame while the raster holds its position.
            beamField = clock.FrameNumber, beamFieldStartCycle = clock.FrameStartCycle,
            beamSyncRunning = !clock.SyncStopped,
            width = m.FramebufferWidth, height = m.FramebufferHeight,
            pc = $"{m.Cpu.ProgramCounter:X8}", sr = $"{m.Cpu.StatusRegister:X4}", overlay = m.RomOverlayEnabled,
            data = m.Cpu.D.Select(v => $"{v:X8}").ToArray(), address = m.Cpu.A.Select(v => $"{v:X8}").ToArray(),
            dmacon = $"{m.Dmacon:X4}", intena = $"{m.Intena:X4}", intreq = $"{m.Intreq:X4}",
            adkcon = $"{m.Adkcon:X4}", dsklen = $"{registers.Read(0x024):X4}",
            copperPc = $"{m.CopperProgramCounter:X8}", copperWaiting = m.CopperWaiting,
            blitterBusy = m.BlitterBusy, diskActive = m.DiskDmaActive, diskRemaining = m.DiskDmaRemaining,
            diskBit = drive?.BitPosition ?? -1, Cylinder = drive?.Cylinder, Head = drive?.Head,
            Selected = drive?.Selected, MotorOn = drive?.MotorOn, ReadyCycle = drive?.ReadyCycle,
            drives = drives.Select((d, i) => new
            {
                index = i, d.Mounted, d.Cylinder, d.Head, d.Selected, d.MotorOn,
                d.ReadyCycle, d.DiskChanged, d.BitPosition, d.NextBitCycle
            }).ToArray(),
            ciaAMask = m.CiaAInterruptMask, ciaAPending = m.CiaAPendingInterrupts,
            ciaBMask = m.CiaBInterruptMask, ciaBPending = m.CiaBPendingInterrupts,
            bplcon0 = $"{registers.Read(0x100):X4}", diwstart = $"{registers.Read(0x08E):X4}",
            diwstop = $"{registers.Read(0x090):X4}", ddfstart = $"{registers.Read(0x092):X4}",
            ddfstop = $"{registers.Read(0x094):X4}",
            bitplanes = Enumerable.Range(0, m.IsAga ? 8 : 6).Select(p => $"{registers.GetBitplanePointer(p):X8}").ToArray(),
            modulos = new[] { registers.Read(0x108), registers.Read(0x10A) },
            unsupported = m.UnsupportedActiveFeature,
            videoUnsupported = Field<LightweightVideo>(m, "_video").UnsupportedActiveFeature,
            audioNonzero = m.AudioSamples.Span.IndexOfAnyExcept((short)0) >= 0
        };
        var json = JsonSerializer.Serialize(state);
        File.WriteAllText(stem + ".json", json);
        File.WriteAllBytes(stem + ".chipram", m.ChipRam.ToArray());
#if LIGHTWEIGHT_CD32
        if (m.Cd32Region.HasValue)
        {
            var akiko = Field<LightweightAkiko>(m, "_akiko");
            File.WriteAllText(stem + ".cd32.json", JsonSerializer.Serialize(new
            {
                m.IsCd32DiscMounted,
                control = $"{akiko.Read(0xB80024, 4, m.Cycle, strobe: false):X8}",
                irq = $"{akiko.Read(0xB80004, 4, m.Cycle, strobe: false):X8}",
                tx = akiko.Read(0xB80019, 1, m.Cycle, strobe: false),
                rx = akiko.Read(0xB8001A, 1, m.Cycle, strobe: false),
                txEnd = Field<byte>(akiko.Cd, "_txEnd"),
                rxEnd = Field<byte>(akiko.Cd, "_rxEnd"),
                ringsBase = $"{Field<uint>(akiko.Cd, "_ringsBase"):X6}",
                dataBase = $"{Field<uint>(akiko.Cd, "_dataBase"):X6}",
                lastLba = Field<int>(akiko.Cd, "_lastLba"),
                sectorsAccepted = Field<int>(akiko.Cd, "_sectorNumber"),
                audioLba = Field<int>(akiko.Cd, "_audioLba"),
                audioPlaying = Field<bool>(akiko.Cd, "_playing"),
                m.IsCd32NvramDirty
            }));
        }
#endif
        // Optional diagnostic observation while the machine still owns its open
        // backing files. Do not flush: that would hide a missing guest CMD_UPDATE.
        foreach (var disk in _hardfiles)
        {
            using var source = new FileStream(disk.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var destination = File.Create(stem + $".hdf{disk.Unit}");
            source.CopyTo(destination);
        }
        if (!m.FastRam.IsEmpty)
        {
            File.WriteAllBytes(stem + ".fastram", m.FastRam.ToArray());
            File.WriteAllText(stem + ".memory.json", JsonSerializer.Serialize(new
                { fastRamBytes = m.FastRam.Length, fastRamBase = m.FastRamBase }));
        }
        if (m.IsAga)
            File.WriteAllText(Path.Combine(_directory, $"aga-display-{m.CompletedFrames:D6}.json"), JsonSerializer.Serialize(new
            {
                schemaVersion = 1, m.Cycle, m.FramebufferWidth, m.FramebufferHeight,
                beamcon0 = $"{registers.Read(0x1DC):X4}", htotal = registers.Read(0x1C0), vtotal = registers.Read(0x1C8),
                diwhigh = $"{registers.Read(0x1E4):X4}", bplcon1 = $"{registers.Read(0x102):X4}",
                bplcon2 = $"{registers.Read(0x104):X4}", bplcon3 = $"{registers.Read(0x106):X4}",
                bplcon4 = $"{registers.Read(0x10C):X4}", fmode = $"{registers.Read(0x1FC):X4}",
                hbstrt = registers.Read(0x1C4), hbstop = registers.Read(0x1C6), vbstrt = registers.Read(0x1CC), vbstop = registers.Read(0x1CE)
            }));
        else if (m.DeniseModel == LightweightDeniseModel.Mos8373)
            File.WriteAllText(Path.Combine(_directory, $"ecs-display-{m.CompletedFrames:D6}.json"), JsonSerializer.Serialize(new
            {
                schemaVersion = 1, m.Cycle, m.FramebufferWidth, m.FramebufferHeight,
                beamcon0 = $"{registers.Read(0x1DC):X4}", htotal = registers.Read(0x1C0), vtotal = registers.Read(0x1C8),
                diwhigh = $"{registers.Read(0x1E4):X4}", bplcon1 = $"{registers.Read(0x102):X4}",
                bplcon2 = $"{registers.Read(0x104):X4}", bplcon3 = $"{registers.Read(0x106):X4}",
                hbstrt = registers.Read(0x1C4), hbstop = registers.Read(0x1C6), vbstrt = registers.Read(0x1CC), vbstop = registers.Read(0x1CE)
            }));
        WriteBitmap(stem + ".bmp", m.Framebuffer.Span, m.FramebufferWidth, m.FramebufferHeight);
        if (_extended)
        {
            File.WriteAllBytes(stem + ".slowram", Field<byte[]>(m, "_slowRam"));
            // Signed 16-bit little-endian interleaved stereo, one captured field.
            using var audio = new BinaryWriter(File.Create(stem + ".pcm"));
            foreach (var sample in m.AudioSamples.Span) audio.Write(sample);
        }
        Console.WriteLine(json);
    }

    private static T Field<T>(object owner, string name) =>
        (T)owner.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(owner)!;

    private static void WriteBitmap(string path, ReadOnlySpan<int> pixels, int width, int height)
    {
        using var writer = new BinaryWriter(File.Create(path));
        writer.Write((ushort)0x4D42); writer.Write(54 + pixels.Length * 4);
        writer.Write(0); writer.Write(54); writer.Write(40);
        writer.Write(width); writer.Write(-height); writer.Write((ushort)1); writer.Write((ushort)32);
        writer.Write(0); writer.Write(pixels.Length * 4); writer.Write(0); writer.Write(0);
        writer.Write(0); writer.Write(0);
        foreach (var pixel in pixels) writer.Write(pixel);
    }
}
