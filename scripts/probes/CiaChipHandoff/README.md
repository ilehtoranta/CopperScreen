# A500 contended CIA read probe

This 512 KiB reset ROM runs without Kickstart or a disk. It copies a short
68000 kernel to Chip RAM and starts an A+D, minterm-$00 blit while two lores
bitplanes fetch. The kernel uses the Jim Power instruction bytes and Chip RAM
addresses from the BLTSIZE write at $0614B4 through the first post-CIA fetch at
$0614C6. Each trial samples CIA-A PRA from ROM before the timed kernel, giving
the trace an independent E-clock reference. The probe varies the launch
threshold and the delay before polling to sample all five E-clock phases.

## Build and run

Run from the repository root with vasm's Motorola 68k assembler, cycle-exact
WinUAE 6.0.3, Python 3.10 or later, and the repository's .NET SDK.

```powershell
./scripts/probes/CiaChipHandoff/run.ps1 -Vasm C:/tools/vasmm68k_mot.exe `
    -WinUae 'C:/Program Files/WinUAE/winuae64.exe' `
    -Output artifacts/cia-chip-handoff
```

The script uses a fresh directory, builds the ROM, and runs both emulators as
PAL OCS A500s with a stock 68000, 512 KiB Chip RAM and 512 KiB Slow RAM. It
archives the engine and its package pin from HEAD and instruments that copy.
The WinUAE run uses its default E-clock rule and phase-zero offset. The
outputs include the ROM and listing, the native CSV, the WinUAE slot capture,
and both decoded trial tables. The analyzer writes `predictions.csv` only
after the three timing values agree at every E phase.

To build the hardware ROM by itself:

```powershell
vasmm68k_mot -m68000 -no-opt -Fbin -o probe.rom scripts/probes/CiaChipHandoff/probe.s
```

## Qualifying and measuring a trial

Run the ROM as the system ROM on a PAL OCS A500 with the left mouse button
released. It runs 128 trials, one per field, then displays a green screen.
The ROM writes the completion signature `CIA5` at $020000, followed by two
big-endian words for completed and planned trial counts. The table at $020008
contains six big-endian words per trial in this order.

1. Zero-based trial number.
2. Launch threshold.
3. VHPOSR sampled after the ROM-based reference CIA read on line 64.
4. VHPOSR at the successful launch poll on line 66.
5. VHPOSR sampled by the Chip RAM kernel after the CIA read and short branch.
6. Left mouse branch result, zero when released.

For a bus capture, record 7M and E together with CPU address, /AS, /UDS, /LDS,
/DTACK, /VPA and /VMA. The first $BFE001 read on line 64 is the reference CIA
transfer. The measured $BFE001 read on line 66 follows the fetch of $0614C4.
Capture the E edge that qualifies each CIA transfer and the surrounding
bus data-transfer slots. The marker is the first $DFF006 read after the
fetch of $0614C6. The result table's beam words identify the trial and provide
an additional guest-visible check. Group trials by the observed E phase.

The emulator tables define phase as
`(CCK of $0614C4 fetch - CCK of reference CIA strobe) mod 5`. One CCK is
two 68000 clock periods. Absolute CCK origins and debugger slot numbers may
differ between instruments. Preserve the edge convention from the reference
through the measured fetch.

The comparison requires the entire opening DMA sequence from the Jim Power
trace. Relative to the BLTSIZE write, the CPU fetches $0614BE, $0614C0,
$0614C2 and $0614C4 at +2, +6, +11 and +16 CCK. The blitter reads A at
+4, +7, +10 and +14, writes D at +8, +12 and +15, and BPL1/BPL2 use
+1/+5 and +9/+13 respectively. In Lightweight the $0614C4 fetch waits three
CCK for its grant. Each trial CSV flags this full prefix separately.

## Predictions

All durations are CCK from the $0614C4 fetch. Both emulators gave these same
durations on every trial with the full prefix. The replay used CopperScreen
`79e0507` with Copper68k 1.5.30 and WinUAE 6.0.3.

| E phase | CIA strobe | Next fetch $0614C6 | Marker $DFF006 | Lightweight trials | WinUAE trials |
|---:|---:|---:|---:|---:|---:|
| 0 | 5 | 12 | 42 | 4 | 14 |
| 1 | 4 | 11 | 40 | 5 | 12 |
| 2 | 3 | 10 | 40 | 5 | 14 |
| 3 | 7 | 14 | 44 | 6 | 19 |
| 4 | 6 | 14 | 44 | 3 | 13 |

The Jim Power replay's two fetch-to-strobe intervals, 3 and 7 CCK, both
occur in this sweep at different calibrated phases. The probe removes the
rest of the guest and its startup history. No physical capture of this ROM
has been taken.
