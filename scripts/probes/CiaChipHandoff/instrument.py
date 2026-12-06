"""Add bounded trace points to an isolated CopperScreen source tree."""
import argparse
from pathlib import Path


def insert(path, anchor, code):
    source = path.read_text(encoding="utf-8-sig")
    if source.count(anchor) != 1:
        raise ValueError(f"{path.name}: expected one occurrence of {anchor!r}")
    path.write_text(source.replace(anchor, code + anchor), encoding="utf-8")


def instrument(root):
    source = root / "CopperMod.Amiga.Lightweight"
    machine = source / "LightweightA500Machine.cs"
    insert(machine, "            completedCycle = grantedCycle + LightweightBusArbiter.SlotCycles;",
           """#if LIGHTWEIGHT_DIAGNOSTICS
            if (BeamLine == 66 && (address is >= 0x061470 and <= 0x0614D0 || address is 0xDFF058 or 0xDFF006))
                Console.Error.WriteLine($"CPU,{CompletedFrames},{BeamLine},{BeamColorClock},{grantedCycle},{address:X6},{requestedCycle},{Cpu.LastInstructionProgramCounter:X6}");
#endif
""")
    insert(machine, "        var value = ReadByteAt(address, grantedCycle, chipTransfer);",
           """#if LIGHTWEIGHT_DIAGNOSTICS
        if (address == 0xBFE001)
            Console.Error.WriteLine($"CIA,{CompletedFrames},{BeamLine},{BeamColorClock},{grantedCycle},{cycle},{Cpu.LastInstructionProgramCounter:X6}");
#endif
""")
    insert(machine, """        WriteWordRaw(address, value, grantedCycle);""",
           """#if LIGHTWEIGHT_DIAGNOSTICS
        if (address is >= 0x020004 and < 0x021000 && Cpu.LastInstructionProgramCounter >= 0xF80000)
            Console.Error.WriteLine($"RAM,{CompletedFrames},{address:X6},{value:X4}");
#endif
""")
    insert(source / "LightweightBitplanes.cs",
           """        var wide = TPath.Aga ? machine.ReadAgaBitplane(address, mode) : machine.ReadChipWordBus(address);""",
           """#if LIGHTWEIGHT_DIAGNOSTICS
        if (machine.BeamLine == 66)
            Console.Error.WriteLine($"BPL,{machine.CompletedFrames},{machine.BeamLine},{machine.BeamColorClock},{cycle},{plane + 1},{address:X6}");
#endif
""")
    insert(source / "LightweightBlitter.cs", "        _pendingOutputCycle = long.MaxValue;\n\n        if (usesBus)",
           """#if LIGHTWEIGHT_DIAGNOSTICS
        if (usesBus && machine.BeamLine == 66)
            Console.Error.WriteLine($"BLT,{machine.CompletedFrames},{machine.BeamLine},{machine.BeamColorClock},{cycle},{channel},{address:X6}");
#endif
""")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("isolated_source", type=Path)
    instrument(parser.parse_args().isolated_source)
