# OCS CIA E-clock phase at startup

In the PAL OCS A500 replay, CopperScreen and WinUAE 6.0.3 start with the
same board-relative E-clock origin. They reach the first refresh at vertical
position 1 on different CPU clocks. That puts the raster at different points
in the ten-clock E period before Kickstart configures the chipset. Later,
Kickstart briefly holds the beam with external sync enabled, which adds a
seed-dependent change to the phase difference. The physical PAL 8371 startup
sequence remains open. [Open CIA timing issues](ISSUES.md#ocs-cia-e-clock-phase-at-reset)

## Reset and the first refresh

The comparison used CopperScreen `447afb2` with Copper68k 1.5.31 and
cycle-exact WinUAE 6.0.3, both with a PAL OCS A500, stock 68000, Kickstart 1.3,
512 KiB Chip RAM, 512 KiB Slow RAM, and only DF0 fitted. The original 40kb
Tracktro ADF has SHA-256
`61c58c9cf39deb0ecedb0b00eb765bf58ce6f1e805548efa9317c2b2debe3b21`.
WinUAE used `eclocksync=default` and `eclockphase=0` for the origin traces.
Its internal E-clock adjustment also stayed at zero.

CopperScreen completes a 227-CCK startup line and records the first refresh
at VPOS 1 at board CPU clock 454. WinUAE advances VPOS at the hardwired
line trigger at raw H1 and records the refresh at raw H3, board clock 6.
The trace pairs the two refreshes by raster, using each emulator's reset as
clock zero. WinUAE minus CopperScreen gives −448 CPU clocks, or +2 modulo 10.
WinUAE's seed also affects when the CPU starts executing ROM, so the first
instruction has a seed-dependent beam position. Both tested seeds give the
same first-refresh offset.
[WinUAE 6.0.3 slot constants](https://github.com/tonioni/WinUAE/blob/6030/custom.cpp#L65-L72) ·
[Vertical advance](https://github.com/tonioni/WinUAE/blob/6030/custom.cpp#L11388-L11405) ·
[Seeded CPU startup delay](https://github.com/tonioni/WinUAE/blob/6030/newcpu.cpp#L6743-L6755)

## Kickstart's external-sync hold and the Tracktro comparison

Kickstart sets `BPLCON0.ERSY` and later clears it. With no external HSYNC,
the beam waits at the line boundary while CPU time and E continue. All
three traced runs spend 9,762 CPU clocks between the two register writes.
They reach the line boundary at different times within that interval, so
the beam spends a different amount of time frozen.
[Commodore Amiga Hardware Reference Manual, 3rd ed., BPLCON0](https://www.ikod.se/wp-content/uploads/2020/08/Amiga_Hardware_Reference_Manual_3rd_Edition.pdf#page=285) ·
[CopperScreen beam hold](BEAM_SYNC.md#evidence-and-implementation-boundary) ·
[WinUAE 6.0.3 beam hold](https://github.com/tonioni/WinUAE/blob/6030/custom.cpp#L11630-L11648)

| Replay | ERSY write to hold, CPU clocks | Held CPU clocks | Refresh delta before hold | Refresh delta after hold |
| --- | ---: | ---: | ---: | ---: |
| CopperScreen | 292 | 9,470 | Reference | Reference |
| WinUAE `rndseed=1795535327` | 178 | 9,584 | −448 (+2 mod 10) | −334 (+6 mod 10) |
| WinUAE `rndseed=1796567001` | 22 | 9,740 | −448 (+2 mod 10) | −178 (+2 mod 10) |

The primary seed holds the beam for 114 clocks longer than CopperScreen.
That moves the offset by four clocks modulo ten. The alternate seed holds
it for 270 clocks longer, an exact multiple of the E period. The primary
capture pairs 7,243 raster-field starts by first refresh and preceding
raster count. The offset is steady through field 105, changes at field 106,
and stays at the new value through field 7,243.

Near the Tracktro palette comparisons, seven matching CIA strobes all land
at board clock residue 6 modulo 10 in both captures. On the shared raster
they occur two CCK later in WinUAE. WinUAE adds `eclockphase` to its clock
before calculating the CIA wait, so `eclockphase=4` compensates for the
primary seed's late strobe phase after the hold. Use that setting with
`rndseed=1795535327` for the phase-aligned Tracktro comparison. It is a
calibration for that replay window.
[WinUAE 6.0.3 phase calculation](https://github.com/tonioni/WinUAE/blob/6030/cia.cpp#L225-L250) ·
[CIA wait calculation](https://github.com/tonioni/WinUAE/blob/6030/cia.cpp#L771-L789)

The paired refresh records, seed comparisons, and matched CIA strobe traces
were removed with the temporary investigation directory
`artifacts/ocs-cia-eclock-origin/`. The measured values are recorded above.

## What physical measurements establish

Motorola specifies a free-running 68000 E clock with six CPU clocks low
and four high. Its internal divider can power up in any state. VPA and
VMA synchronize peripheral transfers to E. Commodore's Rev. 5 PAL A500
schematics show the MC68000 and 8371 sharing reset and show the E wiring
to the 8520s. The timing of the 8371's first VPOS 1 refresh relative to
reset release and E still needs a measurement.
[Motorola M68000 User's Manual, §3.7](https://www.nxp.com/docs/en/reference-manual/MC68000UM.pdf#page=36) ·
[Commodore Rev. 5 A500 schematic, CPU and Agnus](https://amiga.net.au/files/Tech_Amiga/Commodore_A500_System_Schematics.pdf#page=8) ·
[Commodore Rev. 5 A500 schematic, CIAs](https://amiga.net.au/files/Tech_Amiga/Commodore_A500_System_Schematics.pdf#page=12)

HakatomOy measured CIA-A register reads bracketed by beam reads on a physical
PAL A500 with an ECS 8372A. Two V2 runs began at different calibrated phases.
The V3 probe sampled all five relative CCK phases and produced byte-identical
repeats across 1,920 trials. Those measurements establish the value of
calibrating CIA access against the beam after startup. The PAL 8371 question
requires a cold-start capture of `/RST`, the CPU clock, E, `/HSYNC`, and DRAM
refresh, paired with an early `VHPOSR` read to identify the raster. The two
emulator traces provide clock landmarks for that capture.
[Raster-reset ROM and capture instructions](../../scripts/probes/RasterReset/README.md)
[Physical test machine](https://github.com/HakatomOy/amiga-hardware-probes/blob/main/docs/rom-timing-isolation-2026-10-14.md) ·
[CIA phase measurements](https://github.com/HakatomOy/amiga-hardware-probes/blob/main/docs/cia-phase-investigation-2026-10-19.md) ·
[Commodore Amiga Hardware Reference Manual, 3rd ed., table 7-5](https://www.ikod.se/wp-content/uploads/2020/08/Amiga_Hardware_Reference_Manual_3rd_Edition.pdf#page=230)
