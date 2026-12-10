# Native ECS display probe

`prepare_native.py` creates a new disposable FFS/RDB fixture from the supplied
Workbench 3.1 hardfile used by the native HD tests. It inserts an original 68000
Hunk executable and replaces that copy's startup script. Native Intuition opens
a screen, graphics.library draws four panels, and DOS writes a proof only after
the returned screen dimensions match. No licensed bytes are distributed.

```powershell
python scripts/probes/EcsDisplay/prepare_native.py <pristine-rdb-ffs.hdf> <new-image.hdf> --mode super --ndk <supplied-NDK-FD-directory>
dotnet run --project CopperMod.Amiga.Lightweight.Runner -c Release -- --rom <A500-KS3.1.rom> --hdf <new-image.hdf> --agnus 8375-318069-10 --chip-ram-kib 2048 --denise 8373 --frames 2400 --boot-probe <new-capture-directory> --boot-probe-interval 600 --boot-probe-extended
```

Modes `super` / `super-lace` request stock PAL progressive/interlaced SuperHires;
`ntsc-super` requests stock NTSC SuperHires through OpenScreenTagList.
`productivity` requests the stock VGAPRODUCT_KEY `$39024`. Non-default monitor
launchers must be installed in the supplied image. Driver absence is
unavailable native coverage, not a passing VGA replay.

`programmed-ntsc-super` and `programmed-productivity` are separate hardware probes: native OS services first
allocate/draw a PAL virtual screen and write its proof; the guest then takes
chipset ownership and supplies its own Copper list. The first programs NTSC
counters for 1280x200 output; the second programs a 114-CCK/525-line raster
for 640x480 output. They verify display hardware execution, not stock NTSC/VGA
monitor launchers.
Captured register metadata and pixels must be checked as well as the proof file.
The probe holds this mode; stop the disposable replay after the desired captures.

Run normal and `--scalar-cpu` copies from identical fresh inputs and compare all
captures and the final disk. Independently read the proof with
`scripts/verify-lightweight-ofs-proof.py --filesystem ffs --offset-sectors 32
--name ecs-screen-proof.txt --expected <mode-specific-line>`. Native captures,
hardfiles, ROMs and NDK inputs remain local artifacts. These correctness probes
are not throughput acceptance measurements.

`--diagnostics` also writes `ecs-mode-diagnostic.bin`: big-endian ModeNotAvailable
result (ULONG), OpenScreenTagList result (ULONG), and returned width/height
(UWORD each, zero when no screen opens). It never turns a failed screen request
into a passing proof.

## SuperHires sprites and CLXDAT

Prepare a fresh fixture with `--mode super-sprites` and the same Workbench,
NDK and Kickstart inputs. Use a PAL 68000, full ECS, 2 MiB Chip RAM and no
Fast RAM. Run Lightweight for 1200 fields, with extended captures every
300 fields. The guest opens a native 1280×256 screen and writes its DOS proof,
then programs its own Copper list. Each probe row has a fresh bitplane pointer
and explicit sprite register data. The cases cover even and odd sprite
priority, attached and unattached color selection, the four bitplane sampling
positions, sprite pairs, and collision participation by invisible sprite 4.

The CPU clears CLXDAT before each case and saves two consecutive reads
after it. A committed `ECSCLX01` marker identifies the complete record in
Chip RAM. In WinUAE 6.1 beta 25, boot a fresh copy from IDE with cycle-exact
CPU, memory and blitter enabled. Set the graphics resolution to SuperHires,
line mode to none, and enable original-size screenshots. Load
`capture_sprites.lua` in the WinUAE configuration. It saves the guest record
as `clxdat.bin` and triggers a PNG screenshot at field 1200.

```powershell
python scripts/probes/EcsDisplay/compare_sprites.py <frame-001200.bmp> <frame-001200.chipram> <winuae.png> <clxdat.bin>
```

The comparison requires Pillow. It aligns the RGB captures from a sprite-free
bitplane stripe, compares the shared raster, and reports exact pixels and both
CLXDAT reads for each case. The DOS proof, RGB comparison and collision record
verify distinct parts of the replay.

## Physical 8373 capture

### Bootable PAL floppy

Write `Ecs8373Probe-PAL.adf` to an 880 KiB DD floppy and boot it in `DF0:` on a
PAL ECS Amiga with Kickstart 3.1. Leave the floppy write-enabled. The probe
starts automatically, holds the test pattern for about six seconds, and saves
`DF0:ecs-clxdat.bin`. Leave the floppy inserted until the Shell shows
`Saved PROGDIR:ecs-clxdat.bin` and the drive light goes out. The same image
can be mounted write-enabled in WinUAE. Use a copy to preserve a clean image
for each run.

To rebuild the floppy from the standalone executable described below, use
`xdftool` from amitools and a fresh output filename.

```powershell
[IO.File]::WriteAllText((Join-Path $PWD 'Startup-Sequence'), "SYS:Ecs8373Probe`n", [Text.Encoding]::ASCII)
xdftool Ecs8373Probe-PAL.adf format ECS8373 DOS0 + boot install + makedir S + write Startup-Sequence S/Startup-Sequence + write Ecs8373Probe Ecs8373Probe
```

The floppy contains the boot block, startup script and probe executable.
Kickstart supplies the Shell and filesystem. [amitools `xdftool` manual](https://amitools.readthedocs.io/en/latest/tools/xdftool.html)

### Extended PAL floppy

Generate the executable with `--mode super-sprites-hardware-extended` and
package it using the same commands with a fresh ADF name, such as
`Ecs8373Probe-PAL-Extended.adf`. It retains the original 16 cases and adds
11 rows. Sprite 0 supplies a visible control. Sprites 5, 6 and 7 each run
alone and overlapping sprite 0, with sprite priority ahead of the playfield.
The dual-playfield cases use two bitplanes and compare `BPLCON0.DPF` clear
and set, both without a sprite and with a sprite under conflicting playfield
priorities. The extended disk record starts with `ECSCLX02` and holds 27
pairs of reads (116 bytes total). Its rows are seven scanlines apart.

Boot a fresh copy in each emulator with a writable `DF0:` and no hardfile.
In Lightweight, use `--writable-drive 0 --export-adf 0 after-boot.adf` with
`--boot-probe-interval 100` and capture through 1200 fields. In WinUAE,
take an original-size SuperHires screenshot during the hold and allow DOS
to finish writing before closing the emulator. Extract `ecs-clxdat.bin`
from each post-run ADF. The comparison selects the row layout from the
marker in the WinUAE disk record.

```powershell
python scripts/probes/EcsDisplay/compare_sprites.py lightweight.bmp lightweight-clxdat.bin winuae.png winuae-clxdat.bin --disk-record
```

### Odd and even SuperHires scroll

Generate the executable with `--mode super-sprites-hardware-scroll` and use
the same packaging and comparison commands with a fresh ADF name, such as
`Ecs8373Probe-PAL-Scroll.adf`. It retains the 27 extended cases and adds
eight rows with distinct patterns in bitplanes 1 and 2. Each `BPLCON1`
setting runs twice, with `BPLCON0.DPF` clear and set.

| Scroll setting | `BPLCON1` | Odd-plane delay (dots) | Even-plane delay (dots) | First `CLXDAT` read |
| --- | --- | ---: | ---: | --- |
| Zero | `$0000` | 0 | 0 | `$8022` |
| Odd bitplanes only | `$0001` | 4 | 0 | `$8021` |
| Even bitplanes only | `$0020` | 0 | 8 | `$8000` |
| Both | `$0021` | 4 | 8 | `$8000` |

Sprite 0 keeps a fixed screen position so scrolling can move the collision
match away from it. The disk record starts with `ECSCLX03` and contains
35 pairs of reads (148 bytes total). Rows are five scanlines apart.

The table gives the results from Lightweight and cycle-exact WinUAE 6.1
beta 25 on a PAL ECS 68000 with 1 MiB Chip RAM and Kickstart 3.1. Both
emulators produced the same RGB and collision data with DPF clear and set.
All second reads returned `$8000`. Physical 8373 verification remains open.
[Commodore hardware reference for the odd and even scroll fields](https://amigadev.elowar.com/read/ADCD_2.1/Hardware_Manual_guide/node008B.html)

### Mid-scanline SuperHires scroll writes

Generate the executable with `--mode super-sprites-hardware-live-scroll` and
package it as `Ecs8373Probe-PAL-LiveScroll.adf`. It keeps the 35 scroll-probe
cases and adds six static settings and seven timed-write cases, each with DPF
clear and set. The additional static values are `$0002`, `$0003`, `$0010`,
`$0030`, `$0004`, and `$0040`.

The timed rows request a Copper `BPLCON1` write at horizontal `$44` during
two-plane DMA or at `$6E` between manual reloads of both bitplanes. The
reloads use Copper waits at `$66` and `$76` and provide visible samples after
DMA. The timed rows cover odd-only and even-only changes, a change to both
fields, a reset to zero, and a zero rewrite as a control. The disk record
starts with `ECSCLX04` and contains 61 pairs of reads (252 bytes total). Timed
DPF pairs use the same scanline parity and Copper setup so they can be
compared at the same bus phase.

On the PAL ECS profile above, Lightweight and WinUAE 6.1 beta 25 agree
on all 61 rows. Writes requested at `$44` leave the DMA stripe unchanged
and change both manual reloads. Writes requested at `$6E` change the
second reload only. The reset case starts with both scroll fields set
and restores the zero-scroll pattern at the second reload.

The Copper traces agree on the register write slots after aligning
WinUAE's raw horizontal origin, which is three CCKs ahead in this
capture. The numbers below are decimal CCKs in Lightweight beam
coordinates. The `BPL1DAT` writes trigger the two manual reloads.

| Copper WAIT | `BPLCON1` write CCK | `BPL1DAT` write CCKs |
| --- | ---: | --- |
| `$44` | 105 | 121 and 137 |
| `$6E` | 121 | 109 and 137 |

```powershell
python scripts/probes/EcsDisplay/compare_sprites.py lightweight.bmp lightweight-clxdat.bin winuae.png winuae-clxdat.bin --disk-record > comparison.json
python scripts/probes/EcsDisplay/verify_live_scroll.py comparison.json
```

The verifier checks the full shared RGB raster, both collision reads in
every row, and each timed row's pixel changes relative to the zero
rewrite. Physical 8373 verification remains open.

### Horizontal scroll and sprite overlap sweep

Generate the executable with `--mode super-sprites-hardware-scroll-sweep`
and package it as `Ecs8373Probe-PAL-ScrollSweep.adf`. It uses a dedicated
85-row layout with an alignment stripe, a zero-scroll rewrite control,
and 13 Copper wait positions for the change from `$0000` to `$0033`.

| Target | Horizontal Copper WAIT positions |
| --- | --- |
| `DDFSTOP=$58` | `$54`, `$56`, `$58`, `$5A`, `$5C` |
| First manual reload at `$66` | `$62`, `$64`, `$66`, `$68` |
| Second manual reload at `$76` | `$72`, `$74`, `$76`, `$78` |

At a shared wait position the scroll MOVE precedes the reload MOVEs. Each
setting runs sprite-free, with even-phase overlap, and with odd-phase overlap.
Sprites 0 and 2 sit at lores x positions 221 and 277 near the manual reload
patterns. Every combination runs with DPF clear and set, on lines with the
same scanline parity. The disk record starts with `ECSCLX05` and contains
85 pairs of reads (348 bytes total). Use the same ADF boot and disk comparison
procedure as the earlier probes.

### DDFSTOP sweep

Generate the executable with `--mode super-sprites-hardware-ddfstop-sweep`
and package it as `Ecs8373Probe-PAL-DDFStopSweep.adf`. Copper programs each
value from `$51` through `$5F` before bitplane DMA starts on its test row.
`DDFSTRT` stays at `$38`, `BPLCON1` stays at zero, and the pattern extends
across the last fetch units. Sprites 0 and 2 sit at lores x positions 193
and 209 to sample the tail. Each stop value runs sprite-free and with even-
and odd-phase overlap, with DPF clear and set at the same scanline parity.
The original alignment stripe is followed by 90 sweep rows. The `ECSCLX06`
disk record contains 91 pairs of reads in display order (372 bytes).

Boot a writable copy in each emulator and use the same disk extraction and
RGB comparison commands. For bus timing, record each row's `DDFSTOP` MOVE
and last bitplane DMA data output. Compare the output CCK relative to the
first refresh strobe on the same line. Record the internal compare marker
separately so both its local CCK and its phase relative to refresh are visible.

### Mid-scanline DDFSTOP writes

Generate the executable with `--mode super-sprites-hardware-live-ddfstop-sweep`
and package it as `Ecs8373Probe-PAL-LiveDDFStopSweep.adf`. Copper sets an
initial stop before DMA and then extends it from `$58` to `$68`, shortens it
from `$60` to `$58`, or rewrites `$58`. `DDFSTRT` is `$38` and scroll is zero.
Each pair uses the same scanline parity with DPF clear and set.

One-plane SuperHires leaves slots for Copper during the fetch window. These
rows sweep even WAIT positions from `$48` through `$5A` and place sprites 0
and 2 at the tail. Two-plane sprite-free controls use WAITs `$4C`, `$52` and
`$58` to show when the bus holds off the write. Each plane has enough data for
a missed stop compare to continue to the hard limit. Two groups following a
normal-stop row repeat the `$52` shortening case, first with DPF set then
clear and then with DPF clear twice. The `ECSCLX07` disk record is 348 bytes
and contains 85 pairs of reads including the alignment row.

Capture the actual `$DFF094` MOVE, the `DDFSTOP` match markers and the final
DMA data output. Compare the CCKs relative to first refresh, using the trace
to place the MOVE for each row. Extract the two `ecs-clxdat.bin` files and
compare them alongside the lossless RGB captures.

### BPLEN clear across refresh

Generate with `--mode super-sprites-hardware-bplen-sweep` and package as
`Ecs8373Probe-PAL-BplEnSweep.adf`. One-plane SuperHires starts at `DDFSTRT=$38`.
Copper changes `DDFSTOP` from `$60` to `$58` at WAIT `$52` to miss both stop
compares. It clears `DMACON.BPLEN` at waits `$CC`–`$E2` on that row or
`$00`–`$12` on the intervening scanline, in steps of two. Each trial follows
with a new bitplane pointer and a normal `$58` stop to measure how much DMA
the pending stop allows on restart. The restart pattern and sprites at
lores x positions 129 and 145 expose the ends of the first two fetch units.
A normal-stop pair supplies a control. DPF stays clear.

Capture the actual Copper MOVE on either side of the wrap. Align both traces
to first refresh and include the intervening scanline when counting wrapped
outputs and shared refresh slots. The `ECSCLX08` file contains 47 pairs of
reads (196 bytes), in order from the alignment row through the 22 sweep pairs
and the final control pair.

### Standalone executable

Build the standalone probe with the supplied NDK FD directory. No hardfile is
needed for this build.

```powershell
python scripts/probes/EcsDisplay/prepare_native.py --program-only Ecs8373Probe --mode super-sprites-hardware --ndk $ndk
```

Copy `Ecs8373Probe` to a writable Amiga volume and launch it by path from the
Amiga Shell (for example, `DF0:Ecs8373Probe`). Use an idle PAL Amiga fitted with
an ECS Agnus and a physical 8373 Denise, booted into Kickstart/Workbench 3.1.
The probe checks the ECS Denise ID and requests a PAL progressive SuperHires
screen before taking over the display. Start the RGB recording before launch.
The test pattern holds for about six seconds, then the system display returns
and the probe saves `PROGDIR:ecs-clxdat.bin` beside the executable. Leave the
volume mounted and writable through the Shell confirmation. Each run replaces
the previous file. Keep the binary with the corresponding recording.
The original 72-byte file starts with `ECSCLX01`, followed by 16 pairs of
big-endian 16-bit CLXDAT reads in display order. The extended and scroll
files use the same encoding. The second read in each pair tests read-to-clear.

Use the Amiga's direct RGB and sync output with a digitizer that resolves
individual SuperHires dots, or an appropriately buffered digital RGB tap. The
PAL SuperHires dots are about 35 ns apart (roughly 28 MHz). Use a phase-locked
sample clock or oversample and recover the dot clock. Preserve the raw RGB
capture and choose a stable frame during the hold. Turn off scaling,
interpolation, deinterlacing, line doubling and sharpening in the capture path.
Composite video and standard-definition capture that merges adjacent dots can
show the pattern but cannot support a pixel-exact comparison. [Commodore ECS
SuperHires timing](https://amigadev.elowar.com/read/ADCD_2.1/Libraries_Manual_guide/node031A.html)

Export a lossless RGB PNG with one column per dot and one row per scanline.
For analog capture, sample near the center of each dot and map each channel's
measured low and high levels to 0 and 255 using the same thresholds across the
frame. The probe uses just those two levels per channel. Locate the first
sprite-free stripe, which begins with green, green, cyan, cyan repeated four
times. Use the zero-based coordinates of its leftmost green dot. In the
uncropped Lightweight capture this is `(564, 64)`. Include all case rows.
For timed writes and the sweep, keep 52 columns before the anchor and,
respectively, 592 or 700 columns starting at it so the comparison includes
both manual reloads and the sprites that overlap them.
For the earlier probes, keep four columns before the anchor and 20
columns starting at it.
Record the board and Denise markings, capture path, dot phase and
normalization used alongside the original capture.
If checking temperature sensitivity, keep the cold and warmed-up runs with
their corresponding disk records in separate directories.

Use the WinUAE 6.1 beta 25 PNG and collision record for the same probe layout.
In this example, `$x` and `$y` are the measured anchor in the normalized
hardware image.

```powershell
python scripts/probes/EcsDisplay/compare_sprites.py hardware.png ecs-clxdat.bin winuae.png clxdat.bin --hardware-anchor $x $y > comparison.json
```

The comparison applies one integer translation to the frame. Check each
case's `rgbDifferences`, `hardwareClxdat` and `clxdatMatch`, alongside the
shared raster totals. Differences in border capture can affect the shared
raster totals outside the case rows.
