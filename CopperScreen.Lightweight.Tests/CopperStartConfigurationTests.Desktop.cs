using System.Security.Cryptography;
using System.Text.Json;
using CopperScreen;

namespace CopperScreen.Tests;

public sealed partial class CopperStartConfigurationTests
{
    [MatrixFact("COPPERSCREEN_DESKTOP_REPORT")]
    public void FullBootsCopperOsDesktopAcrossConfigurations()
    {
        var report = Environment.GetEnvironmentVariable("COPPERSCREEN_DESKTOP_REPORT")!;
        var workers = int.Parse(Environment.GetEnvironmentVariable("COPPERSCREEN_MATRIX_WORKERS") ?? "1");
        var limit = int.Parse(Environment.GetEnvironmentVariable("COPPERSCREEN_DESKTOP_FIELDS") ?? "1200");
        Assert.True(limit >= 8 && limit % 4 == 0);
        var root = Directory.CreateTempSubdirectory("copper-desktop-");
        try
        {
            var seed = CopperScreenBundledCopperOs.Prepare(CopperScreenLaunchWorkflow.SelectStartChoice(new(), 3), root.FullName);
            var disk = seed.HardDrives.Single();
            var rom = File.ReadAllBytes(seed.KickstartRomPath!);
            Assert.True(CopperScreenCopperStartRom.IsQualifiedFull(rom));
            var image = CopperScreenRomLibrary.Identify(seed.KickstartRomPath!, rom);
            var sha = Convert.ToHexString(SHA256.HashData(rom));
            var bytes = File.ReadAllBytes(disk.Path);
            var hdf = Convert.ToHexString(SHA256.HashData(bytes));
            var cases = Cases(image, "Full").ToArray();
            Assert.Equal(1448, cases.Length);
            if (Environment.GetEnvironmentVariable("COPPERSCREEN_DESKTOP_A1200_4M") == "1")
            {
                cases = cases.Where(c => c.Fast == 4096 &&
                    CopperScreenMachinePresets.Identify(c.Draft) == CopperScreenMachineModel.Amiga1200).ToArray();
                Assert.Equal(7, cases.Length);
            }
            // A600 uses IDE and rejects this ROM before Zorro II enumeration.
            if (Environment.GetEnvironmentVariable("COPPERSCREEN_DESKTOP_8M") == "1")
            {
                cases = cases.Where(c => c.Fast == 8192 && !c.Chipset.A600).ToArray();
                Assert.Equal(139, cases.Length);
            }
            // Resume from completed records, or repeat only timeouts at a larger field limit.
            if (Environment.GetEnvironmentVariable("COPPERSCREEN_DESKTOP_PRIOR") is { } prior)
            {
                var complete = new HashSet<string>();
                foreach (var line in File.ReadLines(prior))
                {
                    var row = JsonSerializer.Deserialize<JsonElement>(line);
                    Assert.Equal(sha, row.GetProperty("Sha256").GetString());
                    Assert.Equal(hdf, row.GetProperty("HdfSha256").GetString());
                    if (row.GetProperty("Error").GetString() == "Desktop timeout" &&
                        row.GetProperty("Fields").GetInt32() < limit) continue;
                    var key = string.Join("/", new[] { "Model", "Dma", "Display", "Timing", "Cpu", "Adaptive", "ChipKiB", "SlowKiB", "FastKiB" }
                        .Select(name => row.GetProperty(name).ToString()));
                    Assert.True(complete.Add(key));
                }
                cases = cases.Where(c => !complete.Remove(string.Join("/", CopperScreenMachinePresets.Identify(c.Draft),
                    c.Chipset.DmaChip, c.Chipset.DisplayChip, c.Chipset.VideoStandard, c.Cpu, c.Adaptive, c.Chip, c.Slow, c.Fast))).ToArray();
                Assert.Empty(complete);
                Assert.NotEmpty(cases);
            }
            using var output = new StreamWriter(File.Open(report, FileMode.CreateNew, FileAccess.Write, FileShare.Read)) { AutoFlush = true };
            int failures = 0;
            Parallel.ForEach(cases, new ParallelOptions { MaxDegreeOfParallelism = workers }, c =>
            {
                var path = Path.Combine(root.FullName, Guid.NewGuid().ToString("N") + ".hdf");
                int fields = 0;
                uint port = 0, screen = 0, window = 0, pc = 0;
                uint? fastBase = null, hdfBase = null;
                uint? diagnostic = null;
                string? error = null;
                try
                {
                    File.WriteAllBytes(path, bytes);
                    c.Draft.HardDrives.Add(disk with { Path = path, ReadOnly = false });
                    using var session = new CopperScreenLightweightSession(c.Draft.ToStartupOptions(AppContext.BaseDirectory));
                    var machine = session.Machine;
                    using var inspector = machine.OpenDebugger();
                    ushort Word(uint p) => inspector.TryPeekWord(p, out var value) ? value : (ushort)0;
                    uint Long(uint p) => ((uint)Word(p) << 16) | Word(p + 2);
                    int Octet(uint p) => (Word(p & ~1u) >> ((p & 1) == 0 ? 8 : 0)) & 255;
                    uint Find(uint list, string name)
                    {
                        var node = Long(Long(4) + list);
                        for (var n = 0; n < 256 && node != 0 && Long(node) != 0; n++, node = Long(node))
                        {
                            var p = Long(node + 10);
                            if (p == 0) continue;
                            int i = 0;
                            while (i < name.Length && Octet(p + (uint)i) == name[i]) i++;
                            if (i == name.Length && Octet(p + (uint)i) == 0) return node;
                        }
                        return 0;
                    }
                    // Same idle home view as CopperOsDesktopBootTests, including non-Chip addresses.
                    bool Ready()
                    {
                        port = Find(392, "CopperOS.Desktop");
                        if (port == 0) return false;
                        var intuition = Find(378, "intuition.library");
                        if (intuition == 0) return false;
                        var task = Long(port + 16);
                        var worker = Long(intuition + 244);
                        screen = Long(intuition + 60);
                        window = screen == 0 ? 0 : Long(screen + 4);
                        if (window == 0 || task == 0 || worker == 0) return false;
                        var state = Long(task + 88);
                        return state != 0 && Long(state + 168) == 0 && Octet(task + 15) == 4 &&
                            Long(worker + 108) == 0xFFFF && Long(worker + 112) == 0 && Long(port + 20) == port + 24;
                    }
                    int first = 0;
                    while (fields < limit && session.FaultMessage == null)
                    {
                        session.RenderNextFrame(session.Framebuffer);
                        fields++;
                        if (fields % 4 != 0) continue;
                        if (!Ready()) { first = 0; continue; }
                        if (first != 0) break;
                        first = fields;
                    }
                    pc = machine.Cpu.ProgramCounter;
                    error = session.FaultMessage ?? (first == 0 || first == fields ? "Desktop timeout" : null);
                    fastBase = machine.FastRamBase;
                    // CopperStart BootstrapAbi status at $200, with 24-byte board records.
                    var table = Long(0x248);
                    for (uint i = 0; i < Math.Min(16u, Long(0x244)); i++)
                    {
                        var board = table + 24 * i;
                        if (Long(board + 8) == 0x07DB && Long(board + 12) == 0x48)
                            hdfBase = Long(board + 16);
                    }
                    if (c.Fast == 8192 && (fastBase != 0x200000 || machine.FastRam.Length != 0x800000 ||
                        hdfBase != 0xE90000)) error ??= "Unexpected 8 MiB Zorro II mapping";
                    if (hdfBase is uint controller) diagnostic = Long(controller + 0x4000);
                    if (c.Fast == 4096 && machine.IsAga && (fastBase != 0x200000 ||
                        machine.FastRam.Length != 0x400000 || hdfBase != 0xE90000 || diagnostic != 0x90001000))
                        error ??= "Unexpected A1200 4 MiB CopperHDF mapping";
                    if (error != null && Environment.GetEnvironmentVariable("COPPERSCREEN_DESKTOP_CAPTURES") is { } captures)
                    {
                        var file = $"{CopperScreenMachinePresets.Identify(c.Draft)}-{c.Chipset.DmaChip}-{c.Chipset.DisplayChip}-{c.Chipset.VideoStandard}-{c.Cpu}-{c.Adaptive}-{c.Chip}-{c.Slow}-{c.Fast}.png";
                        NativeCapture.WritePng(Path.Combine(captures, file), session.Framebuffer, session.Width, session.Height);
                    }
                }
                catch (Exception ex) { error = ex.GetType().Name + ": " + ex.Message; }
                finally { File.Delete(path); }
                var row = JsonSerializer.Serialize(new
                {
                    c.Product, Sha256 = sha, HdfSha256 = hdf, Model = CopperScreenMachinePresets.Identify(c.Draft).ToString(),
                    Dma = c.Chipset.DmaChip.ToString(), Display = c.Chipset.DisplayChip.ToString(),
                    Timing = c.Chipset.VideoStandard.ToString(), Cpu = c.Cpu.ToString(), c.Adaptive,
                    ChipKiB = c.Chip, SlowKiB = c.Slow, FastKiB = c.Fast, Fields = fields,
                    PC = pc.ToString("X8"), Port = port, Screen = screen, Window = window,
                    FastBase = fastBase?.ToString("X8"), HdfBase = hdfBase?.ToString("X8"),
                    HdfDiagnostic = diagnostic?.ToString("X8"), Error = error
                });
                lock (output)
                {
                    output.WriteLine(row);
                    if (error != null) failures++;
                }
            });
            Assert.True(failures == 0, $"{failures} of {cases.Length} desktop boots failed. See {report}.");
        }
        finally { root.Delete(recursive: true); }
    }
}
