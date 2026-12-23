namespace CopperScreen.Tests;

public sealed partial class CopperStartConfigurationTests
{
    // Sample every byte in the slow bank's 32-byte MemHeader, then the
    // first managed byte. Keep the two control layouts on the same CPU.
    [ExternalCopperStartTheory]
    [InlineData("Mini", 0)]
    [InlineData("Mini", 512)]
    [InlineData("Mini", 8192)]
    [InlineData("Mini", 16384)]
    [InlineData("Full", 0)]
    [InlineData("Full", 512)]
    [InlineData("Full", 8192)]
    [InlineData("Full", 16384)]
    public void ExecClassifiesSlowRamHeader(string product, int fastKiB)
    {
        var root = Environment.GetEnvironmentVariable("COPPERSCREEN_COPPERSTART_PAIR")!;
        var path = Path.GetFullPath(Path.Combine(root, $"CopperStart-{product}.rom"));
        var image = CopperScreenRomLibrary.Identify(path, File.ReadAllBytes(path));
        var draft = CopperScreenLaunchWorkflow.SelectCopperStart(CopperScreenLaunchWorkflow.SelectStartChoice(new(), 0), image);
        CopperScreenMachinePresets.SetCpu(draft, M68kBackendKind.AccurateM68020);
        CopperScreenMachinePresets.SetFastRam(draft, fastKiB);
        var code = "move.l 4,a6\n" + string.Concat(Enumerable.Range(0, 33).Select(i =>
            $"move.l #${0xC00000 + i:X},a1\njsr -534(a6)\nmove.l d0,${0x900 + 4*i:X}\n"));
        var disk = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.adf");
        try
        {
            File.WriteAllBytes(disk, CopperStartMiniRomTests.TakeoverDisk(code));
            draft.DriveDiskPaths[0] = disk;
            using var session = new CopperScreenLightweightSession(draft.ToStartupOptions(AppContext.BaseDirectory));
            uint Read(int offset) => System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(session.Machine.ChipRam.Span[offset..]);
            for (var field = 0; field < 300 && Read(0x800) != 0x12345678; field++)
                session.RenderNextFrame(session.Framebuffer);
            Assert.Null(session.FaultMessage);
            Assert.Equal(0x12345678u, Read(0x800));
            var types = Enumerable.Range(0, 33).Select(i => Read(0x900 + 4*i)).ToArray();
            Assert.True(types.All(t => t == 5),
                $"TypeOfMem($C00000..$C00020) = {string.Join(',', types)}. Bootstrap pseudo-Fast base ${Read(0x23C):X8}.");
        }
        finally { File.Delete(disk); }
    }

    // Guest-only probe. The boot block runs with the actual ROM vectors and uses
    // reserved low Chip RAM for its receipt, outside the allocator's free spans.
    // $900: counters, $930: types, $950: up to three headers, $9C0: 32 blocks.
    // D2 counts headers, D3 counts held allocations and D4 selects CHIP/FAST.
    private static string ExecProbe(List<(string Name, uint Address)> banks, uint? fast)
    {
        var types = string.Concat(banks.Select((b, i) =>
        {
            uint first = b.Name switch { "Chip" => 4, "Slow" => 0xC00000, _ => fast!.Value };
            return $"move.l #${first:X},a1\njsr -534(a6)\nmove.l d0,${0x930 + 8 * i:X}\n" +
                $"move.l #${b.Address + 3:X},a1\njsr -534(a6)\nmove.l d0,${0x934 + 8 * i:X}\n";
        }));
        return $$"""
            move.l 4,a6
            jsr -132(a6) ; Forbid
            moveq #1,d2
            move.l d2,$900
            {{types}}
            move.l 322(a6),a2 ; ExecBase.MemList.lh_Head
            lea $950,a3
            moveq #0,d2
            headers:
            tst.l (a2)
            beq ready
            cmpi.l #3,d2
            bge finish
            move.l a2,(a3)
            moveq #0,d0
            move.w 14(a2),d0
            move.l d0,4(a3)
            move.l 20(a2),8(a3)
            move.l 24(a2),12(a3)
            move.l 28(a2),16(a3)
            lea 32(a3),a3
            move.l (a2),a2
            addi.l #1,d2
            bra headers
            ready:
            move.l d2,$904
            move.l #$80002,d1 ; AvailMem(MEMF_TOTAL | MEMF_CHIP)
            jsr -216(a6)
            move.l d0,$918
            move.l #$80004,d1
            jsr -216(a6)
            move.l d0,$91C
            moveq #2,d1
            jsr -216(a6)
            move.l d0,$920
            moveq #4,d1
            jsr -216(a6)
            move.l d0,$924
            moveq #0,d1
            jsr -216(a6)
            move.l d0,$90C
            moveq #0,d3
            moveq #2,d4
            lea $9C0,a4
            allocate:
            move.l d4,d1
            ori.l #$20000,d1 ; MEMF_LARGEST
            jsr -216(a6)
            tst.l d0
            beq nextclass
            move.l #2,$900
            cmpi.l #32,d3
            bge finish
            move.l d0,d5
            move.l d4,d1
            jsr -198(a6) ; AllocMem without MEMF_CLEAR
            tst.l d0
            beq finish
            move.l d0,(a4)
            move.l d5,4(a4)
            move.l d0,a0
            move.l d0,(a0)
            add.l d5,d0
            move.l d0,a1
            move.l d5,-4(a1)
            lea 16(a4),a4
            addi.l #1,d3
            bra allocate
            nextclass:
            cmpi.l #4,d4
            beq drained
            moveq #4,d4
            bra allocate
            drained:
            move.l d3,$908
            moveq #0,d1
            jsr -216(a6)
            move.l d0,$910
            lea $950,a3
            move.l d2,d6
            during:
            tst.l d6
            beq release
            move.l (a3),a2
            move.l 28(a2),20(a3)
            lea 32(a3),a3
            subi.l #1,d6
            bra during
            release:
            tst.l d3
            beq restored
            lea -16(a4),a4
            move.l (a4),a1
            move.l 4(a4),d0
            move.l (a1),8(a4)
            move.l a1,d5
            add.l d0,d5
            move.l d5,a0
            move.l -4(a0),12(a4)
            jsr -210(a6) ; FreeMem
            subi.l #1,d3
            bra release
            restored:
            moveq #0,d1
            jsr -216(a6)
            move.l d0,$914
            lea $950,a3
            after:
            tst.l d2
            beq done
            move.l (a3),a2
            move.l 28(a2),24(a3)
            lea 32(a3),a3
            subi.l #1,d2
            bra after
            done:
            clr.l $900
            finish:
            jsr -138(a6) ; Permit

            """;
    }

    private record Region(uint Header, uint Flags, uint Lower, uint Upper, uint Before, uint During, uint After);
    private record Block(uint Address, uint Bytes, uint First, uint Last);
    private record ExecReceipt(uint Status, uint Before, uint During, uint After, uint ChipTotal, uint FastTotal,
        uint ChipFree, uint FastFree, uint[] Types, Region[] Regions, Block[] Blocks);

    private static ExecReceipt ReadExecReceipt(Func<int, uint> read, int banks)
    {
        var regions = new List<Region>();
        var blocks = new List<Block>();
        for (int i = 0; i < Math.Min(3u, read(0x904)); i++)
        {
            var p = 0x950 + 32 * i;
            regions.Add(new(read(p), read(p + 4), read(p + 8), read(p + 12), read(p + 16), read(p + 20), read(p + 24)));
        }
        for (int i = 0; i < Math.Min(32u, read(0x908)); i++)
        {
            var p = 0x9C0 + 16 * i;
            blocks.Add(new(read(p), read(p + 4), read(p + 8), read(p + 12)));
        }
        return new(read(0x900), read(0x90C), read(0x910), read(0x914), read(0x918), read(0x91C),
            read(0x920), read(0x924), Enumerable.Range(0, 2 * banks).Select(i => read(0x930 + 4*i)).ToArray(),
            regions.ToArray(), blocks.ToArray());
    }

    private static void CheckExecReceipt(Case c, uint? fast, ExecReceipt r)
    {
        var banks = new List<(uint Base, int KiB, uint Flags)> { (0, c.Chip, 3) };
        if (c.Slow != 0) banks.Add((0xC00000, c.Slow, 5));
        if (fast.HasValue) banks.Add((fast.Value, c.Fast, 5));
        Assert.Equal(0u, r.Status);
        Assert.Equal(banks.Count, r.Regions.Length);
        foreach (var (start, kib, flags) in banks)
        {
            var region = Assert.Single(r.Regions, h => h.Upper == start + kib * 1024);
            Assert.Equal(flags, region.Flags & 7);
            Assert.InRange(region.Header, start, start + 0x20000);
            Assert.InRange(region.Lower, region.Header + 32, region.Upper - 1);
            Assert.InRange(region.Before, 1u, region.Upper - region.Lower);
            Assert.Equal(0u, region.During);
            Assert.Equal(region.Before, region.After);
            var held = r.Blocks.Where(b => b.Address >= region.Lower && b.Address < region.Upper).OrderBy(b => b.Address);
            long allocated = 0;
            uint end = region.Lower;
            foreach (var block in held)
            {
                Assert.InRange(block.Address, end, region.Upper - 1);
                Assert.InRange(block.Bytes, 8u, region.Upper - block.Address);
                Assert.Equal(block.Address, block.First);
                Assert.Equal(block.Bytes, block.Last);
                end = block.Address + block.Bytes;
                allocated += block.Bytes;
            }
            Assert.Equal((long)region.Before, allocated);
        }
        Assert.Equal(r.Regions.Sum(h => (long)h.Before), (long)r.Before);
        Assert.Equal(r.Blocks.Sum(b => (long)b.Bytes), (long)r.Before);
        Assert.Equal(0u, r.During);
        Assert.Equal(r.Before, r.After);
        foreach (var chip in new[] { true, false })
        {
            var group = r.Regions.Where(h => ((h.Flags & 2) != 0) == chip);
            Assert.Equal(group.Sum(h => (long)h.Before), (long)(chip ? r.ChipFree : r.FastFree));
            Assert.Equal(group.Sum(h => (long)h.Upper - h.Lower + 32), (long)(chip ? r.ChipTotal : r.FastTotal));
        }
        for (var i = 0; i < banks.Count; i++)
        {
            var (start, kib, flags) = banks[i];
            var first = start == 0 ? 4u : start;
            Assert.True(r.Types[2*i] == flags, $"TypeOfMem(${first:X8}) returned {r.Types[2*i]}, expected {flags}.");
            Assert.True(r.Types[2*i+1] == flags, $"TypeOfMem(${start + kib * 1024 - 1:X8}) returned {r.Types[2*i+1]}, expected {flags}.");
        }
    }
}
