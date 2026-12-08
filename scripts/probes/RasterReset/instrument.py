"""Add bounded trace points to isolated emulator source trees."""

import sys
from pathlib import Path


def insert(path, anchor, code):
    source = path.read_text(encoding="utf-8")
    if source.count(anchor) != 1:
        raise ValueError(f"Expected one trace site in {path}: {anchor}")
    path.write_text(source.replace(anchor, anchor + code), encoding="utf-8")


def lightweight(root):
    src = root / "CopperMod.Amiga.Lightweight"
    machine = src / "LightweightA500Machine.cs"
    clock = src / "LightweightClock.cs"
    insert(machine, "        _cpu.Reset(programCounter, stackPointer);\n", """#if LIGHTWEIGHT_DIAGNOSTICS
        if (programCounter == 0xFC0008)
        {
            Console.Error.WriteLine($"RASTER-RESET,RESET,{Cycle},{BeamLine},{BeamColorClock},0,0");
            TraceRasterProbeRefresh();
        }
#endif
""")
    insert(machine, "        var value = ReadWordAt(address, grantedCycle);\n", """#if LIGHTWEIGHT_DIAGNOSTICS
        if (grantedCycle < 40000 && address is 0xDFF004 or 0xDFF006)
            Console.Error.WriteLine($"RASTER-RESET,READ,{grantedCycle},{BeamLine},{BeamColorClock},{address:X6},{value:X4}");
#endif
""")
    anchor = "    internal ushort ReadChipWordDma(uint address)\n"
    source = machine.read_text(encoding="utf-8")
    method = """#if LIGHTWEIGHT_DIAGNOSTICS
    internal void TraceRasterProbeRefresh()
    {
        if (Cycle < 40000 && IsCurrentCckMandatoryRefresh())
            Console.Error.WriteLine($"RASTER-RESET,REFRESH,{Cycle},{BeamLine},{BeamColorClock},{BeamColorClock / 2},0");
    }
#endif

"""
    if source.count(anchor) != 1:
        raise ValueError(f"Expected one refresh trace site in {machine}")
    machine.write_text(source.replace(anchor, method + anchor), encoding="utf-8")
    insert(clock, "            machine.CompleteOutputIfDue(Cycle);\n        }\n", """#if LIGHTWEIGHT_DIAGNOSTICS
            machine.TraceRasterProbeRefresh();
#endif
""")


def winuae(root):
    custom = root / "custom.cpp"
    insert(custom, "\tinit_hz_reset();\n", """
    write_log(_T("RASTER-RESET,RESET,%llu,%d,%d,0,0\\n"),
        (unsigned long long)get_cycles() / (CYCLE_UNIT / 2), vpos, agnus_hpos);
""")
    insert(custom, "\t\tif (r->type & (CYCLE_REFRESH | CYCLE_STROBE)) {\n", """
            if (get_cycles() < 40000 * (CYCLE_UNIT / 2))
                write_log(_T("RASTER-RESET,REFRESH,%llu,%d,%d,%x,%x\\n"),
                    (unsigned long long)get_cycles() / (CYCLE_UNIT / 2), vpos,
                    (int)agnus_hpos, (unsigned)r->refdat, (unsigned)r->reg);
""")
    # Trace the returned word at the real custom register read, not a debugger peek.
    for offset, register in ((4, "VPOSR"), (6, "VHPOSR")):
        source = custom.read_text(encoding="utf-8")
        anchor = f"\tcase 0x{offset:03x}: v = {register}(); break;"
        code = f"""\tcase 0x{offset:03x}:
        v = {register}();
        if (get_cycles() < 40000 * (CYCLE_UNIT / 2))
            write_log(_T("RASTER-RESET,READ,%llu,%d,%d,DFF{offset:03X},%04X\\n"),
                (unsigned long long)get_cycles() / (CYCLE_UNIT / 2), vpos, (int)agnus_hpos, (unsigned)v);
        break;"""
        if source.count(anchor) != 1:
            raise ValueError(f"Expected one {register} read in {custom}")
        custom.write_text(source.replace(anchor, code), encoding="utf-8")


if __name__ == "__main__":
    emulators = {"lightweight": lightweight, "winuae": winuae}
    emulator, root = sys.argv[1:]
    emulators[emulator](Path(root))
