# PAL 8371 A500 reset raster probe

This 256 KiB system ROM boots directly at `$FC0008`. Its first
instruction reads `VHPOSR` at `$DFF006`. It reads `VPOSR` at `$DFF004`
for the Agnus ID and high vertical bit, takes 128 more `VHPOSR`
samples, and stops with interrupts masked. It makes no writes and
leaves the reset overlay, DMA enables, and beam controls alone.

## Cold power-on capture

Use a PAL A500 fitted with an 8371 Agnus and a ROM replacement that
accepts a raw 256 KiB image. Remove any external genlock. Capture
before and after the shared `/RST` rising edge. Record 7M and E at
the CPU, `/HSYNC` at Agnus, and both `/RAS` and both `/CAS` outputs.
On Rev. 5 these are `/RST` U1 pin 18 or U2 pin 16, 7M/E U1 pins 15/20,
`/HSYNC` U2 pin 81, `/RAS0` and `/RAS1` U2 pins 57/56, and `/CASL`
and `/CASU` U2 pins 54/55. A 5 ms posttrigger window is enough for
the beam labels even with the late WinUAE start modeled below.
[Commodore Rev. 5 schematic, sheet 2](https://www.devili.iki.fi/pub/Commodore/docs/books/System%20Schematics%20A500%20Revisions%205%2C%206A%2C%207.pdf#page=7)

1. Identify refresh by both `/RAS` outputs pulsing low while both
   `/CAS` outputs stay high. Mark the first pulse of each burst.
   A normal PAL line is 454 CPU clocks and the emulator predictions
   contain four refresh slots per line, four CPU clocks apart. Preserve
   any partial or additional activity around `/RST` in the capture.
   [Commodore Fat Agnus RAM addressing description](https://www.manualslib.com/manual/1112209/Commodore-Amiga-A500.html?page=205)
2. Decode CPU word reads with A23–A1, D15–D0, `/AS`, `/UDS`, `/LDS`,
   `R/W` and `/DTACK`. Read the data near the end of the acknowledged
   transfer. The reset vectors at `$000000–$000006` and first opcode at
   `$FC0008` locate the CPU startup separately from the refresh train.
   `VHPOSR` has V7–V0 in its high byte and the horizontal position in
   its low byte. `VPOSR` bit 0 is V8, and bits 14–8 identify the part.
   [Motorola word read timing](https://www.nxp.com/docs/en/reference-manual/MC68000UM.pdf#page=49)
   [Commodore beam counter registers](https://amigadev.elowar.com/read/ADCD_2.1/Hardware_Manual_guide/node015F.html)
3. Use a sample well inside a line, such as a `VHPOSR` low byte in
   `$20–$BF`, to label the preceding burst. Check the label against
   reads on several following lines. If the labeled line is VPOS `n`
   in the first field, its VPOS 1 burst is `n − 1` bursts earlier.
   Verify uninterrupted line spacing in `/HSYNC` and the refresh train
   before counting back. A mid-line VPOS 0 sample can instead label the
   burst immediately before the VPOS 1 burst.
4. Report the first `/RAS` falling edge in the labeled VPOS 1 burst
   relative to `/RST` release, with the 7M edges and E level around it.
   Repeat across separate cold power-ons. Keep `/RST`, first CPU bus
   cycle, and first refresh as distinct landmarks. E can start in a
   different phase on each power-on.
   [Motorola E-clock behavior](https://www.nxp.com/docs/en/reference-manual/MC68000UM.pdf#page=36)

With 16 digital channels and four separate timing channels, record
D15–D8, D0, A21, `/AS`, `/DTACK`, both `/RAS` and both `/CAS` digitally.
Record `/RST`, 7M, E and `/HSYNC` on the timing channels. After the
first acknowledged A21-high read in the `$FCxxxx` ROM, the first two
acknowledged A21-low reads are `VHPOSR` and `VPOSR` in order. All
following A21-low reads are `VHPOSR`. Use D0 on `VPOSR` for V8 and
D15–D8 on `VHPOSR` for V7–V0. Label a burst from reads in the middle
half of its measured line interval when the horizontal byte is absent.

## Decode a capture CSV

Export the compact pinout above as one comma-separated digital CSV with
a shared timebase. Use `Time [s]` for the timestamp and name the channels
`RST`, `7M`, `E`, `HSYNC`, `RAS0`, `RAS1`, `CASL`, `CASU`, `AS`, `DTACK`,
`A21`, `D0`, and `D8` through `D15`. Column order is arbitrary. A leading
slash on active-low names is accepted. Keep the actual pin polarity and
record digital states as `0` or `1`. The decoder accepts both uniform
samples and change-only rows such as the Saleae Logic 2 digital export.
If the timing channels were captured as voltages, threshold them and
merge them onto the same timestamp axis before decoding.
[Saleae digital CSV format](https://www.saleae.com/support/logic-software/saving-and-exporting-data/binary-and-csv-export-formats-2025-update)

```powershell
python scripts/probes/RasterReset/decode_capture.py cold-power-on.csv
```

The JSON reports the first VPOS 1 refresh timestamp, all four burst
timestamps, and the delay from `/RST` release in µs and 7M rising edges.
If reset release falls within the labeled burst, the delay is signed
and still refers to its first pulse. For a positive delay, the edge
count excludes an edge simultaneous with reset release and includes
one simultaneous with refresh. The E-clock report at
each landmark gives the pin level, last rising edge, fractional phase
within the measured ten-clock E period, and its integer CPU-clock and CCK
buckets. An E rising edge is phase zero. The earlier CIA handoff probe
uses the CIA strobe as its reference. A missing or unqualified E waveform
leaves the refresh result available with an E status explaining the gap.

Include one `/RST` release, the ROM entry, and beam samples across at
least three lines with V8 clear. The decoder requires consistent beam
labels, complete four-pulse refresh bursts, and one `/HSYNC` falling
edge per line between the VPOS 1 burst and the labels it uses. It reports
an error if this interval cannot be established.

## Emulator predictions

These are emulator CPU clocks from internal reset. The refresh entries
are logical DMA slot times, with no board-level pin propagation modeled.
`VHPOSR` timestamps are the diagnostic read points in each emulator.

| Emulator | VPOS 1 refresh clocks | First `VHPOSR` read | CPU clock of read |
|---|---|---|---:|
| Lightweight | 454, 458, 462, 466 | `$000D` | 18 |
| WinUAE 6.0.3, Jim Power seed `1796567001` | 6, 10, 14, 18 | `$41B8` | 29,422 |
| WinUAE 6.0.3, early CPU seed `9797` | 6, 10, 14, 18 | `$010B` | 20 |

Lightweight reserves a VPOS 0 refresh burst at clocks 0, 4, 8, 12.
WinUAE's first burst is already VPOS 1. Its seed changes the modeled
delay before the CPU begins running. The Jim Power seed demonstrates
labeling the first burst from later beam reads. The early seed confirms
the same burst directly on raster 1. The analyzer labels the recorded
bursts from `VHPOSR` before checking them against each emulator's
internal raster. Stock WinUAE's debugger independently confirms its
steady-state refresh slots 3, 5, 7, 9. Lightweight records its mandatory
refresh reservations. No physical capture of this ROM has been taken.

## Reproduce the capture

Use vasm with the Motorola 68k syntax module, Python 3.10 or later,
and the repository's .NET SDK. The replay used CopperScreen `ee6b7e1`
and Copper68k 1.5.30. Both profiles use PAL OCS, a 68000, 512 KiB Chip
RAM and 512 KiB Slow RAM.

```powershell
$probe = './scripts/probes/RasterReset'
$out = './artifacts/raster-reset'
New-Item -ItemType Directory -Path $out
$rom = "$out/pal8371-raster-reset.rom"
vasmm68k_mot -m68000 -no-opt -Fbin -L "$out/listing.txt" -o $rom "$probe/probe.s"
& "$probe/run-lightweight.ps1" -Rom $rom -Output $out
```

Run `python scripts/probes/RasterReset/instrument.py winuae PATH` on
an isolated WinUAE source tree at tag `6030` and build its Windows x64
Release executable with the normal WinUAE build dependencies. The script
adds logging at chipset reset, refresh output, and CPU register reads.
Point `$traceWinUae` at that executable and `$stockWinUae` at a stock
WinUAE 6.0.3 executable. Run these commands in the same shell.

```powershell
& "$probe/run-winuae.ps1" -WinUae $traceWinUae -Rom $rom -Output "$out/winuae"
& "$probe/run-winuae.ps1" -WinUae $traceWinUae -Rom $rom -Output "$out/winuae-early" -Seed 9797
& "$probe/run-winuae.ps1" -WinUae $stockWinUae -Rom $rom -Output "$out/stock"
& "$probe/run-winuae.ps1" -WinUae $stockWinUae -Rom $rom -Output "$out/stock-early" -Seed 9797
python "$probe/analyze.py" $out
python "$probe/verify_capture.py" $out "$out/logic-decoder"
```

The CSV verification projects the saved emulator refresh and beam-read
events onto digital pin waveforms. The constructed E edges, `/RST`,
7M, `/HSYNC`, and electrical strobe offsets exercise the CSV reader and
edge decoder. Both WinUAE seeds decode to a delay of 6 CPU clocks and
Lightweight decodes to 454. Moving the projected E edges by three CPU
clocks changes the decoded E phase by three while preserving both
delays. A synthetic reset release during the first burst exercises the
negative delay. The decoded results are in `logic-decoder/decoded.json`.

The recorded image SHA-256 is
`a067bcc8caaf53a90d8dcb2b95a3dbcfd57a19360b0d60025153ce8f41f9d7ab`.
The analyzer writes `predictions.csv`. The logs retain each refresh
slot and beam read from startup. The ROM makes no attempt to display
a result on screen.
