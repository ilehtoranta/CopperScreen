using Copper68k;
using CopperMod.Amiga.Lightweight;

internal static class PostedWriteRegression
{
    internal static void Run()
    {
        foreach (var ntsc in new[] { false, true })
        foreach (var batch in new[] { false, true })
        foreach (var cached in new[] { false, true })
        {
            using var machine = new LightweightA500Machine(new()
            {
                CpuModel = M68kCpuModel.M68EC020,
                AgnusModel = LightweightAgnusModel.Mos8374Alice,
                DeniseModel = LightweightDeniseModel.Lisa4203,
                ChipRamBytes = 2097152,
                SlowRamBytes = 0,
                NtscFloppy = ntsc,
                FramebufferHeight = ntsc ? 263 : 313
            }, batch);
            ushort[] program =
            [
                cached ? (ushort)0x7C09 : (ushort)0x7C08, 0x4E7B, 0x6002, // Clear cache and set enable.
                0x14C1, 0x14C1, // MOVE.B D1,(A2)+ twice, with no intervening read or NOP.
                0x51C8, 0xFFFA, // DBF D0,$1006
                0x60FE
            ];
            for (var i = 0; i < program.Length; i++)
                machine.WriteChipWordDma(0x1000u + (uint)i * 2, program[i]);
            machine.Reset();
            machine.Cpu.ProgramCounter = 0x1000;
            machine.Cpu.A[2] = 0x20000;
            machine.Cpu.D[0] = 60000;
            machine.Cpu.D[1] = 0x73;
            machine.ExecuteFrame();

            var bytes = (int)machine.Cpu.A[2] - 0x20000;
            var lead = machine.Cycle - machine.Cpu.Cycles;
            var result = $"ntsc={ntsc} batch={batch} cache={cached} fields={machine.CompletedFrames} " +
                $"board={machine.Cycle} cpu={machine.Cpu.Cycles} bytes={bytes}";
            Console.WriteLine(result);
            // At this field boundary the last Chip RAM store can still be
            // outstanding. The loop needs one bus transfer per byte.
            const int transferCycles = 4;
            if (machine.CompletedFrames != 1 || lead is < 0 or > transferCycles ||
                bytes <= 0 || bytes > machine.Cycle / transferCycles ||
                machine.ChipRam.Span.Slice(0x20000, bytes).ContainsAnyExcept((byte)0x73))
                throw new InvalidOperationException($"Posted write regression: {result}");
        }
    }
}
