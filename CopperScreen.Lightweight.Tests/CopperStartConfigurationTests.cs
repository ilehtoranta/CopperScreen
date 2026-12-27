using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text.Json;

namespace CopperScreen.Tests;

// Opt in with COPPERSCREEN_COPPERSTART_PAIR and a new COPPERSCREEN_MATRIX_REPORT path.
public sealed partial class CopperStartConfigurationTests
{
    private sealed class MatrixFactAttribute : FactAttribute
    {
        public MatrixFactAttribute(string variable)
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(variable)))
                Skip = $"Set {variable} to run the external firmware matrix.";
        }
    }

    private record Case(string Product, AmigaChipset Chipset, int Chip, int Slow, int Fast,
        M68kBackendKind Cpu, bool Adaptive, CopperScreenSettingsDraft Draft);

    private static IEnumerable<Case> Cases(CopperScreenRomEntry image, string product)
    {
        foreach (var model in Enum.GetValues<CopperScreenMachineModel>())
        foreach (var dma in new[] { DmaChipModel.OcsAgnus, DmaChipModel.Agnus8372A, DmaChipModel.Agnus8375Pal2M, DmaChipModel.AgaAlice })
        foreach (var display in Enum.GetValues<DisplayChipModel>())
        foreach (var timing in Enum.GetValues<VideoStandard>())
        {
            var machine = CopperScreenMachinePresets.Apply(new(), model);
            machine.Chipset = new(dma, display, timing) { A600 = machine.Chipset.A600 };
            if (CopperScreenMachinePresets.Identify(machine) != model) continue;
            var draft = CopperScreenLaunchWorkflow.SelectCopperStart(machine, image);
            Assert.Equal(machine.Chipset, draft.Chipset);
            foreach (var chip in CopperScreenAvailability.ChipRamChoices(dma).Select(int.Parse))
            foreach (var slow in CopperScreenMachinePresets.CanUseSlowRam(dma, chip) ? new[] { 0, 512 } : [0])
            foreach (var cpu in CopperScreenMachinePresets.CpuChoices(draft).Select(Enum.Parse<M68kBackendKind>))
            {
                draft.ChipRamKb = chip;
                draft.PseudoFastRamKb = slow;
                CopperScreenMachinePresets.SetCpu(draft, cpu);
                CopperScreenMachinePresets.SetFastRam(draft, 0);
                if (CopperScreenAvailability.GetUnavailableReason(draft, AppContext.BaseDirectory) != null) continue;
                foreach (var fast in CopperScreenMachinePresets.FastRamChoices(draft))
                foreach (var adaptive in cpu == M68kBackendKind.JitM68040 ? new[] { false, true } : [false])
                {
                    CopperScreenMachinePresets.SetFastRam(draft, fast);
                    draft.CpuFastestPossible = adaptive;
                    yield return new(product, draft.Chipset, chip, slow, fast, cpu, adaptive, draft.Clone());
                }
            }
        }
    }

    [MatrixFact("COPPERSCREEN_MATRIX_REPORT")]
    public void BootAndCheckFittedRam() => RunMatrix("COPPERSCREEN_MATRIX_REPORT", false);

    // The release runner supplies a private copy of the packaged binaries.
    // Derive the expected keys before scheduling any sessions.
    [MatrixFact("COPPERSCREEN_RELEASE_PLAN")]
    public void WriteReleasePlan()
    {
        var root = Environment.GetEnvironmentVariable("COPPERSCREEN_COPPERSTART_PAIR")!;
        var product = Environment.GetEnvironmentVariable("COPPERSCREEN_RELEASE_PRODUCT")!;
        Assert.Contains(product, new[] { "Mini", "Full" });
        var assembly = typeof(CopperScreenBundledCopperOs).Assembly;
        var version = System.Diagnostics.FileVersionInfo.GetVersionInfo(assembly.Location).ProductVersion!;
        Assert.Equal(Environment.GetEnvironmentVariable("COPPERSCREEN_RELEASE_VERSION"), version.Split('+')[0]);
        File.WriteAllText(Path.ChangeExtension(Environment.GetEnvironmentVariable("COPPERSCREEN_RELEASE_PLAN")!,
            "version.txt")!, version);
        var path = Path.Combine(root, $"CopperStart-{product}.rom");
        if (product == "Full")
        {
            foreach (var name in new[] { "CopperStart-A1200.rom", "CopperOS.hdf" })
            {
                using var input = assembly.GetManifestResourceStream("CopperScreen.Bundled." + name);
                Assert.NotNull(input);
                using var output = File.Open(name == "CopperOS.hdf" ? Path.Combine(root, name) : path,
                    FileMode.CreateNew, FileAccess.Write);
                input.CopyTo(output);
            }
        }
        else
        {
            Assert.DoesNotContain("CopperScreen.Bundled.CopperStart-A1200.rom", assembly.GetManifestResourceNames());
            using var digest = assembly.GetManifestResourceStream("CopperScreen.Firmware.CopperStartMini.sha256");
            Assert.NotNull(digest);
            using var reader = new StreamReader(digest);
            Assert.StartsWith(Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))),
                reader.ReadToEnd().Trim().ToUpperInvariant());
        }
        var image = CopperScreenRomLibrary.Identify(path, File.ReadAllBytes(path));
        var plan = Cases(image, product).Select(c => new
        {
            Model = CopperScreenMachinePresets.Identify(c.Draft).ToString(),
            Dma = c.Chipset.DmaChip.ToString(), Display = c.Chipset.DisplayChip.ToString(),
            Timing = c.Chipset.VideoStandard.ToString(), Cpu = c.Cpu.ToString(), c.Adaptive,
            ChipKiB = c.Chip, SlowKiB = c.Slow, FastKiB = c.Fast
        }).ToArray();
        Assert.Equal(1448, plan.Distinct().Count());
        File.WriteAllText(Environment.GetEnvironmentVariable("COPPERSCREEN_RELEASE_PLAN")!,
            JsonSerializer.Serialize(plan));
    }

    [MatrixFact("COPPERSCREEN_EXEC_REPORT")]
    public void ExecDetectsAndAllocatesFittedRam() => RunMatrix("COPPERSCREEN_EXEC_REPORT", true);

    private static void RunMatrix(string variable, bool exec)
    {
        var root = Environment.GetEnvironmentVariable("COPPERSCREEN_COPPERSTART_PAIR")!;
        var report = Environment.GetEnvironmentVariable(variable)!;
        var workers = int.Parse(Environment.GetEnvironmentVariable("COPPERSCREEN_MATRIX_WORKERS") ?? "1");
        var hashes = new Dictionary<string, string>();
        var cases = new List<Case>();
        var selected = Environment.GetEnvironmentVariable("COPPERSCREEN_RELEASE_PRODUCT");
        if (selected != null) Assert.Contains(selected, new[] { "Mini", "Full" });
        foreach (var product in selected == null ? new[] { "Mini", "Full" } : new[] { selected })
        {
            var path = Path.GetFullPath(Path.Combine(root, $"CopperStart-{product}.rom"));
            var bytes = File.ReadAllBytes(path);
            hashes[product] = Convert.ToHexString(SHA256.HashData(bytes));
            var image = CopperScreenRomLibrary.Identify(path, bytes);
            Assert.Equal(product == "Mini" ? CopperScreenRomKind.CopperStartMini : CopperScreenRomKind.CopperStartFull, image.Kind);
            var configurations = Cases(image, product).ToArray();
            Assert.Equal(1448, configurations.Length);
            cases.AddRange(configurations);
        }
        using var output = new StreamWriter(File.Open(report, FileMode.CreateNew, FileAccess.Write, FileShare.Read)) { AutoFlush = true };
        var failures = 0;
        var directory = Directory.CreateTempSubdirectory("copper-matrix-");
        try
        {
            // Different machines may run concurrently. Each session has a single execution owner.
            Parallel.ForEach(cases.OrderBy(c => c.Chipset.DmaChip).ThenBy(c => c.Cpu).ThenBy(c => c.Fast),
                new ParallelOptions { MaxDegreeOfParallelism = workers }, c =>
            {
                var disk = Path.Combine(directory.FullName, $"{Guid.NewGuid():N}.adf");
                var fields = 0;
                uint? pc = null, mapped = null;
                string? error = null;
                bool takeover = false;
                ExecReceipt? receipt = null;
                try
                {
                    var bytes = c.Fast * 1024;
                    uint? expected = bytes == 0 ? null : CopperScreenDefaults.GetDefaultFastRamBase(bytes);
                    var banks = new List<(string Name, uint Address)> { ("Chip", (uint)c.Chip * 1024 - 4) };
                    if (c.Slow != 0) banks.Add(("Slow", 0xC00000u + (uint)c.Slow * 1024 - 4));
                    if (expected is uint start) banks.Add(("Fast", start + (uint)bytes - 4));
                    // Write distinct patterns before reading any back, then copy results into Chip RAM.
                    var code = string.Concat(banks.Select((b, i) => $"move.l #${0xCAB00001u + i:X},${b.Address:X}\n")) +
                        string.Concat(banks.Select((b, i) => $"move.l ${b.Address:X},${0x804 + i * 4:X}\n"));
                    File.WriteAllBytes(disk, CopperStartMiniRomTests.TakeoverDisk(exec ? ExecProbe(banks, expected) : code));
                    c.Draft.DriveDiskPaths[0] = disk;
                    using var session = new CopperScreenLightweightSession(c.Draft.ToStartupOptions(AppContext.BaseDirectory));
                    var machine = session.Machine;
                    uint Read(int offset) => BinaryPrimitives.ReadUInt32BigEndian(machine.ChipRam.Span[offset..]);
                    while (fields < 300 && session.FaultMessage == null)
                    {
                        session.RenderNextFrame(session.Framebuffer);
                        fields++;
                        if (Read(0x800) == 0x12345678) { takeover = true; break; }
                    }
                    pc = machine.Cpu.ProgramCounter;
                    mapped = machine.FastRamBase;
                    error = session.FaultMessage ?? (!takeover ? "Boot timeout" :
                        machine.ChipRam.Length != c.Chip * 1024 || machine.FastRam.Length != bytes ? "Bank length" :
                        mapped != expected ? "Fast RAM mapping" : null);
                    if (exec && error == null)
                    {
                        receipt = ReadExecReceipt(Read, banks.Count);
                        CheckExecReceipt(c, expected, receipt);
                    }
                    for (int i = 0; !exec && error == null && i < banks.Count; i++)
                        if (Read(0x804 + 4 * i) != 0xCAB00001u + i) error = banks[i].Name + " readback";
                }
                catch (Exception ex) { error = ex.GetType().Name + ": " + ex.Message; }
                finally { File.Delete(disk); }
                var row = JsonSerializer.Serialize(new
                {
                    c.Product, Sha256 = hashes[c.Product], Model = CopperScreenMachinePresets.Identify(c.Draft).ToString(),
                    Dma = c.Chipset.DmaChip.ToString(), Display = c.Chipset.DisplayChip.ToString(),
                    Timing = c.Chipset.VideoStandard.ToString(), Cpu = c.Cpu.ToString(), c.Adaptive,
                    ChipKiB = c.Chip, SlowKiB = c.Slow, FastKiB = c.Fast, Fields = fields,
                    PC = pc?.ToString("X8"), FastBase = mapped?.ToString("X8"), Takeover = takeover, Error = error,
                    Exec = receipt
                });
                lock (output)
                {
                    output.WriteLine(row);
                    if (error != null) failures++;
                }
            });
        }
        finally { directory.Delete(); }
        Assert.True(failures == 0, $"{failures} of {cases.Count} failed. See {report}.");
    }
}
