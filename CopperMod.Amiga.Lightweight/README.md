# CopperMod.Amiga.Lightweight

For NTSC floppy tests, set `NtscFloppy = true` and `FramebufferHeight = 263`
on a `Mos8372A` or `Mos8374Alice` configuration. This selects the 7,159,090 Hz
motherboard clock and NTSC reset geometry. Keep `Cd32Region` unset for
floppy boards. Save states require the same board region on restore.
The 8371 and PAL 8375 configurations retain PAL timing.

Source and development now belong to the CopperScreen repository. The desktop
app and headless runner build this project directly; Copper68k remains a shared
external package. The original package ID and namespace are retained for compatibility.

The current CPU pin is [Copper68k 1.5.37](https://www.nuget.org/packages/Copper68k/1.5.37).
See [CPU support and validation](../scripts/qualification/README.md#states-and-storage). Existing published
versions are unchanged. A1200 integration evidence is retained in
[AGA implementation and package verification](https://github.com/ilehtoranta/CopperScreen/blob/265d6601888818e07800cfb25936f3773b1b940e/docs/engine/AGA_INITIAL_2026-10-01.md).

Independent PAL A500 engine with OCS 8362 or ECS 8373 Denise: Copper68k accurate 68000,
configurable Agnus and Chip RAM, native 256 KiB Kickstart 1.3 (v34) or 512 KiB A500 Kickstart 3.1
(v40.63), one to four floppy drives with standard writable
880 KiB DD / 1760 KiB HD ADF, modern extended ADF and read-only ADZ/DMS/IPF/SCP (including selected ZIP entries through the host/runner),
and optional file-backed CopperHDF units.
The [timed storage model](LightweightStorageConfiguration.cs) supports
CopperHDF and native Gayle IDE. Synchronous CopperHDF and an empty IDE bus
remain the defaults. Writable IDE requires an explicitly writable disk.

Use `LightweightA500Configuration.CreateA600()` for a PAL A600 with a 68000,
ECS and 1 MiB or 2 MiB of Chip RAM. Attach a master to the same motherboard
for the A600HD. The native write and reboot check used Kickstart 2.05
revision 37.350. PCMCIA reports an empty slot. See [host setup](../PLAYING.md#a600-and-a600hd)
and the [machine and storage checks](../scripts/qualification/README.md).

ROMs and game media are not distributed with this package.
Both the desktop and runner read licensed Amiga Forever images using
`rom.key` beside the image or archive. Use the runner's
`--rom-sha256 <path>` to identify the decoded image without booting it.
Select a ZIP entry with `archive.zip#/folder/image.rom`.

### Headless startup diagnostics

Use `--startup-diagnostic` with a boot ROM in a source-built runner. Keep the
machine, ROM, media and capture length fixed, then change one startup setting
per replay. This example captures a PAL A1200 boot with RAM seed 42.

```powershell
dotnet run --project CopperMod.Amiga.Lightweight.Runner -c Release -- --rom kick31.rom --disk game.adf --agnus alice --denise lisa --cpu 68ec020 --chip-ram-kib 2048 --slow-ram-kib 0 --frames 600 --boot-probe artifacts/startup-seed-42 --startup-diagnostic --startup-ram 42
```

- `--startup-ram` accepts `default` (the normal RAM contents), `zero`, `ff`,
  `aa55` (alternating bytes), or a decimal seed from 0 through 4294967295.
  The fixed `v1` generator fills Chip, Slow and Fast RAM in that order, skipping
  absent banks. The fill runs once before the first guest instruction.
- `--startup-delay-cycles` defaults to 0. A positive value, such as 913, advances
  the chipset by that many motherboard cycles before releasing the CPU to its
  first ROM instruction. The delay must end within the first field.
- `--startup-input-delay-fields` defaults to 0 and requires `--input-script`.
  It shifts the whole script, including input releases and scripted media
  changes. Use it to vary a Workbench launch. Allow enough fields for the shifted
  events and for the game to start.

With no overrides, `--startup-diagnostic` runs a control replay. The runner
prints the protocol and settings with `STARTUP_DIAGNOSTIC`. Use a separate
`--boot-probe` directory per run to compare PC, RAM and display checkpoints.
These are diagnostic runs for finding startup dependencies. Hardware timing
and throughput qualification use their own validation protocols.

The [CD32 desktop and runner](CD32.md) support stock PAL and NTSC consoles,
Akiko, CD32 pads, EEPROM and an optional FMV cartridge with its own ROM.
The [playback checks](../scripts/qualification/README.md) cover Video CDs
and an MPEG game. Individual hardware timing limits remain open.

On the stock CD32 and A1200, 68EC020 CIA data transfers synchronize to phase
4 of the ten-clock E period. The register strobe follows six motherboard clocks
later and the bus stays occupied for another six. An odd word swaps the lanes
of one transfer. Each word of a longword synchronizes separately. CD32 reads
return zero on the unused CIA lane. Either byte lane drives the selected CIA
on a write.

On both PAL and NTSC CD32, the cached six-read EEPROM delay loop takes 120
motherboard clocks per iteration, matching WinUAE 6.1.0. Some loops with NOPs
between reads still differ. An odd CIA-B word write of `$DEF0` stores `$F0`
here and `$FF` in WinUAE. Physical readback is unverified.

Copper68k 1.5.36 introduced CPU checkpoints and a side-effect-free disassembler.
The core
counts the blocking operand read within cached EC020 indirect and
postincrement CMP.W and MOVE.W timings. The CD32 bridge uses 32-bit port
timing in the empty expansion window and the gap below Kickstart.

With 40.60 firmware, zeroed NVRAM and normal CD speed, the resident scan
at `$F80E66` takes six motherboard clocks per word in both regions, matching
WinUAE 6.1.0. The first sampled Exec vertical blank vector appears at PAL
field 108 and NTSC field 129 (WinUAE 109 and 129). Repeated compares and
shifted loop alignment still show instruction pipeline differences.

CopperScreen also accepts a separately supplied, hash-qualified
[standalone CopperStart ROM](../docs/COPPERSTART_APP.md) on the bounded PAL OCS
A500 configuration. It uses this engine's existing ROM/reset/floppy interfaces;
there is no Legacy engine dependency or host replacement OS service path.

CopperScreen can also supply its original [Minimal disk boot firmware](https://github.com/ilehtoranta/CopperScreen/blob/265d6601888818e07800cfb25936f3773b1b940e/docs/engine/MINIMAL_DISK_BOOT.md)
through the existing ROM/reset API. This host option adds no OS callbacks or new
execution path to the engine.

The desktop validates both ROM shapes and provides the `lightweight-a500-kickstart31`
profile. The existing ROM window maps 3.1 at `$F80000` and exposes reset vectors
through the low-memory overlay. Native ROM code executes Exec and DOS services.
Workbench 3.1 floppy boot is verified on the default 68000 with 0 and 2 MiB Fast RAM;
see [boot evidence and limits](https://github.com/ilehtoranta/CopperScreen/blob/265d6601888818e07800cfb25936f3773b1b940e/docs/engine/KICKSTART_31_2026-09-30.md).

`LightweightA500Configuration.FastRamBytes` adds optional CPU-only Zorro II/III RAM:
0 (default), 512 KiB, or power-of-two sizes from 1 MiB through 1 GiB. The 24-bit
68000/68010/68EC020 limit is 8 MiB. Full 68020/030/040/060 support the larger
Zorro III banks with native Kickstart 3.x. Native Kickstart Autoconfig assigns
small banks within `$200000–$9FFFFF`, or large banks in 32-bit space, ahead of
CopperHDF in the expansion chain. See [CPU/memory upgrades and native verification](https://github.com/ilehtoranta/CopperScreen/blob/265d6601888818e07800cfb25936f3773b1b940e/docs/engine/CPU_MEMORY_UPGRADES.md).
`FastRam` exposes read-only bytes and `FastRamBase` is null until configured.
CPU accesses bypass Agnus contention; chipset DMA remains in Chip RAM. Both
reset paths remove the mapping while preserving RAM contents. Size changes
require a new machine. See [implementation, package and native evidence](https://github.com/ilehtoranta/CopperScreen/blob/265d6601888818e07800cfb25936f3773b1b940e/docs/engine/FAST_RAM_2026-09-27.md).

`LightweightA500Configuration.CpuModel` also accepts experimental `M68010`, `M68EC020`,
`M68020`, `M68030` and `M68040`. The 020/030 use two native clocks per motherboard
clock; 040 uses four and approximate fixed instruction timing. A500 profiles use the fitted
16-bit OCS bridge; only EC020 wraps addresses at 24 bits. The default 68000 retains
its original bus path. The 68010 uses that motherboard path with four-clock bus
spacing, VBR/system instructions and format-8 frames. CPU changes require a new machine.

The 040's uncached fetches now use aligned longwords and a half-line holding
register, including the integer fallback path. This corrects the original Lotus
III prompt replay; speculative prefetch, pipeline overlap and full 040 timing
remain approximate. See [the fetch correction and validation](https://github.com/ilehtoranta/CopperScreen/blob/265d6601888818e07800cfb25936f3773b1b940e/docs/engine/LOTUS_III_040_FETCH_2026-09-27.md).

`M68060` is accepted by engine/runner callers using an eight-clock policy.
It cannot boot the supported Kickstart 1.3 profile: native task frames lack the
060's 12-byte FPU state layout. FPU arithmetic and enabled 040/060 three-level
paging are implemented, including translated accesses, permissions and descriptor
updates. Full access-error continuation/recovery remains incomplete. The 060 is
available on desktop A1200 configurations with native Kickstart 3.1 and the FPU disabled at reset.
`CpuExecutionMode = M68kExecutionMode.Jit` selects optional 040 JIT execution;
MMU/transparent-translation contexts use interpreter fallback. The runner accepts
`--cpu 68040 --jit` and reports actual compiled-instruction counts. See
[earlier support and limits](https://github.com/ilehtoranta/CopperScreen/blob/265d6601888818e07800cfb25936f3773b1b940e/docs/engine/CPU_SUPPORT.md), [030/040/060
implementation and evidence](https://github.com/ilehtoranta/CopperScreen/blob/265d6601888818e07800cfb25936f3773b1b940e/docs/engine/CPU_OPTIONS_030_040_060_2026-09-27.md),
the [initial bridge](https://github.com/ilehtoranta/CopperScreen/blob/265d6601888818e07800cfb25936f3773b1b940e/docs/engine/CPU_OPTIONS_IMPLEMENTATION_2026-09-26.md), and
[020 decoder/cache validation](https://github.com/ilehtoranta/CopperScreen/blob/265d6601888818e07800cfb25936f3773b1b940e/docs/engine/LOTUS_III_020_CACHE_2026-09-26.md).

`--cpu 68040 --jit --cpu-clock-multiplier 64` selects the experimental
accelerated clock. Engine callers set `CpuClockMultiplier` to a positive
power of two. Fast RAM and backed ROM can complete without a motherboard wait.
Chip RAM, Slow RAM, device transfers and DMA retain the PAL board schedule. In this mode, `Cycle`
reports motherboard time and `Cpu.Cycles` uses the finer CPU units.
Copper68k builds that expose `EnableUncachedFastRamTraces` can compile
guarded Fast RAM code while the guest instruction cache is off. Accelerated
Fast RAM code snapshots can span two adjacent 256-byte pages and track both
generations. Development Copper68k builds can also promote a guarded loop
when its code, operands and stack are in Fast RAM. A complete iteration must
fit within the current CPU-visible deadline. The engine supplies a private
stack range only when its pages have no code observers. A development build
can advance an isolated additive counter across repeated iterations after
checking that a taken iteration leaves all other registers and flags at their
entry values. With a fixed device deadline, a batch that completes a whole
iteration can also execute a partial next iteration. The cutoff publishes
the current registers, flags and stack at their exact guest cycle. The next
slice can resume there after validating the saved state and return addresses.
Guard failures fall back to the ordinary execution tiers. Published Copper68k
1.5.5 includes the accelerated JIT path.
Report guest benchmark scores, host elapsed time and peak pacing lag separately.

In the desktop app, select **Motorola 68040 (JIT)** under **Settings > Setup**
and enable **Fastest possible CPU speed**. The setting is saved with the machine
configuration and applies after restarting the emulated machine. It adjusts the
CPU ratio between fields using desktop frame time and audio queue headroom.
The motherboard clock and its timed device accesses keep their existing
schedule. Guest CPU throughput varies with host load and workload. When
interpreter work exhausts its share of a field, Fastest possible can lower
the CPU ratio and insert idle cycles before subsequent interpreted instructions.
The motherboard and interrupt sampling continue during the backoff. Use a
fixed clock for deterministic replays.

`LightweightA500Configuration.AgnusModel`, `ChipRamBytes` and `SlowRamBytes`
select one of the implemented PAL memory layouts:

| Agnus model | Chip RAM | Slow RAM |
| --- | --- | --- |
| `Mos8371` (default) | 512 KiB | 0 or 512 KiB (default) |
| `Mos8372A` | 512 KiB | 0 or 512 KiB |
| `Mos8372A` | 1 MiB | 0 or 512 KiB |
| `Mos8375Pal2M` (8375, part 318069-10) | 1 or 2 MiB | 0 |
| `Mos8374Alice` (initial A1200) | 2 MiB | 0 |

Construction rejects other combinations. Model/size changes require a new machine.
With 1 MiB Chip RAM on the 8372A, Agnus DMA sees both Chip RAM banks and the
optional 512 KiB Slow RAM bank is CPU-visible at `$C00000–$C7FFFF`.
With an original Kickstart ROM, select the 8372A and 1024 KiB Chip RAM in
Settings > Memory, then enable 512 KiB Slow RAM in Setup > Optional features.
In the runner, use `--agnus 8372a --chip-ram-kib 1024 --slow-ram-kib 512`.
ECS Agnus choices include widened DMA addressing, PAL chip identification,
extended blitter sizes, Copper danger access and DOFF output suppression.
`DeniseModel` selects `Mos8362` (default) or `Mos8373`. ECS display adds SuperHires,
DIWHIGH, border/genlock controls and programmable beam, blank and sync registers.
The desktop and runner preserve all SuperHires samples at an initial width of
1816 pixels. `--denise 8373` selects it in the runner; Settings > Memory provides
the separate Denise choice. Framebuffer dimensions can change after a guest mode
switch; query width/height for each completed field. Buffers are reused at a
stable geometry and reallocated only when its size changes. The host retains
dimensions and geometry with each leased frame and follows the guest cadence.
PAL is the board/oscillator selection; guest BEAMCON0 can select NTSC display
counter geometry without changing the oscillator. Native stock PAL SuperHires
(progressive/interlaced), guest-programmed NTSC SuperHires and a programmed
640x480 raster have coverage. Stock NTSC/VGA monitor launchers are absent from
the supplied media; see
[ECS implementation and verification boundaries](https://github.com/ilehtoranta/CopperScreen/blob/265d6601888818e07800cfb25936f3773b1b940e/docs/engine/ECS_DISPLAY_2026-10-01.md).
The [Final Fight: Enhanced native replay](https://github.com/ilehtoranta/CopperScreen/blob/265d6601888818e07800cfb25936f3773b1b940e/docs/engine/ECS_REQUIRED_MEDIA_2026-10-01.md)
adds bounded opening-level coverage for 2 MiB Chip RAM and ECS border blanking,
with OCS Denise and 1 MiB controls; it does not exercise SuperHires or programmable timing.
The 8375 model names a specific 2 MiB part because other 8375 variants differ.
See [implementation, native memory discovery and verification limits](https://github.com/ilehtoranta/CopperScreen/blob/265d6601888818e07800cfb25936f3773b1b940e/docs/engine/AGNUS_CHIP_RAM_2026-10-01.md).

The initial PAL A1200 profile pairs `Mos8374Alice` with `Lisa4203`, 68EC020,
2 MiB Chip RAM and no expansion Fast RAM by default. Optional Fast RAM and
68020/030/040 upgrades, including 040 JIT, are described in the
[current model/CPU/memory choices](https://github.com/ilehtoranta/CopperScreen/blob/265d6601888818e07800cfb25936f3773b1b940e/docs/engine/CPU_MEMORY_UPGRADES.md). It uses a bounded 32-bit Chip/ROM
bridge and eight-plane 16/32/64-bit DMA, a banked 256-entry RGB24 palette,
single-playfield output, EHB and palette XOR. HAM6/HAM8 and two four-plane
playfields now compose in lores, hires and SuperHires. Native A1200 Kickstart 3.0
(39.106) reaches its disk prompt and boots CopperHDF/DOS; the original native
screen probe draws all 256 colours and persists its proof through desktop
cold reopen. `--agnus alice --denise lisa --cpu 68ec020 --chip-ram-kib 2048
--slow-ram-kib 0` selects it in the runner. The desktop profile is `a1200-aga-pal`.
Gayle reports an empty PCMCIA slot. CopperHDF remains the default disk
controller. An optional IDE master uses the Gayle ATA registers. See
[the A600HD write and reboot check](../scripts/qualification/README.md#states-and-storage)
for native IDE coverage.
Sprite DMA supports 16/32/64-bit widths,
independent 140/70/35 ns resolutions, fine positions and even/odd palette banks.
Attached pairs use the odd bank, and CLXCON2 extends collisions through planes
7/8. See [focused and native sprite evidence](https://github.com/ilehtoranta/CopperScreen/blob/265d6601888818e07800cfb25936f3773b1b940e/docs/engine/AGA_SPRITES_2026-10-01.md).
BPLCON2 RDRAM reads banked high/low palette halves and inhibits colour writes.
FMODE BSCAN2 selects a shared modulo by DIWSTRT/beam parity; SSCAN2 reuses sprite
data on alternate rows for channels with SH10 set. See [focused and native
readback/scan-doubling evidence](https://github.com/ilehtoranta/CopperScreen/blob/265d6601888818e07800cfb25936f3773b1b940e/docs/engine/AGA_READBACK_SCAN2_2026-10-02.md).
Combined HAM/dual playfield and nonstandard
HAM plane counts/dual priorities are explicitly unverified. Fine positioning,
manual page-mode data bus residue, active resolution/fetch transitions, genlock
and physical A1200 timing remain unverified.
See [initial AGA evidence and limits](https://github.com/ilehtoranta/CopperScreen/blob/265d6601888818e07800cfb25936f3773b1b940e/docs/engine/AGA_INITIAL_2026-10-01.md).
The [HAM and dual-playfield follow-up](https://github.com/ilehtoranta/CopperScreen/blob/265d6601888818e07800cfb25936f3773b1b940e/docs/engine/AGA_HAM_DUAL_2026-10-01.md)
records native HAM6/HAM8 screens, a separately programmed dual-playfield probe,
independent pixel/FFS checks and unchanged OCS/ECS/initial AGA controls.
The [supplied AGA-game investigation](https://github.com/ilehtoranta/CopperScreen/blob/265d6601888818e07800cfb25936f3773b1b940e/docs/engine/AGA_GAMES_2026-10-02.md)
retains the original native UFO and Alien Breed 3D II startup failures. Its
[gameplay follow-up](https://github.com/ilehtoranta/CopperScreen/blob/265d6601888818e07800cfb25936f3773b1b940e/docs/engine/AGA_GAMEPLAY_2026-10-02.md) verifies UFO's new
game, first base, advancing strategy clock and interception menu, with matching
normal/scalar captures. Alien Breed renders the opening level and responds to
movement, turning and firing; some completed rasters omit the viewport or HUD,
so continuous visual stability remains open. These results use the unpublished 1.5.2 CPU
candidate; its integer fixes are retained in Copper68k 1.5.3.

The supplied 4th Dimension demo now reaches effects with audio in both 12,000-field
replays, with all 151 capture files identical. Kick Off 3 passes the intro,
loads disk 2 and responds to joystick input by opening Practice options; both
15,000-field replays match all 367 captures. Nine reached CPU operand families
are corrected in the unpublished candidate. Some Kick Off 3 captures are blank,
so continuous visual stability and football gameplay remain unverified.
Copper68k 1.5.3 retains these fixes. See [the correction and limits](https://github.com/ilehtoranta/CopperScreen/blob/265d6601888818e07800cfb25936f3773b1b940e/docs/engine/AGA_ADDITIONAL_MEDIA_FIXES_2026-10-03.md),
the retained [eight startup failures](https://github.com/ilehtoranta/CopperScreen/blob/265d6601888818e07800cfb25936f3773b1b940e/docs/engine/AGA_ADDITIONAL_MEDIA_2026-10-03.json)
and LWA-CPU-006 / LWA-AGA-002 in [the issue register](https://github.com/ilehtoranta/CopperScreen/blob/265d6601888818e07800cfb25936f3773b1b940e/docs/engine/ISSUES.md).

The [October 8 Kick Off 3 investigation](https://github.com/ilehtoranta/CopperScreen/blob/265d6601888818e07800cfb25936f3773b1b940e/docs/engine/KICK_OFF_3_BLANK_FIELDS_2026-10-08.md)
reconstructs Practice selection on current source with Copper68k 1.5.3. The guest
clears its palette for 11 transition fields, then Practice remains visible through
field 15,000; all 907 capture files match the production scalar runner. The old
input/captures are unavailable, so the historical blank idle capture's cause
remains open. This does not establish football gameplay.

The [Detroit AGA correction](https://github.com/ilehtoranta/CopperScreen/blob/265d6601888818e07800cfb25936f3773b1b940e/docs/engine/DETROIT_AGA_FIX_2026-10-08.md) fixes
the intro's postincrement EORI blocker in the shared CPU. The unpublished local
development package reaches interactive management and completes the first
month on a stock PAL A1200. Both 34,000-field production modes match all 1,027
capture files and final fingerprints. Saves and full-game completion remain
unverified; the [original failure](https://github.com/ilehtoranta/CopperScreen/blob/265d6601888818e07800cfb25936f3773b1b940e/docs/engine/DETROIT_AGA_2026-10-08.md) is retained.

The [Brian the Lion hard-disk rip investigation](https://github.com/ilehtoranta/CopperScreen/blob/265d6601888818e07800cfb25936f3773b1b940e/docs/engine/BRIAN_THE_LION_2026-10-03.md)
records native installation, title/menu progression and first jungle-level entry,
further CPU operand forms, the short/long absolute MOVE decode correction and
Paula software request bit 14. Movement and sound remain unverified for
that hard-disk rip. The [CD32 disc replay](../scripts/qualification/REPLAYS.md#brian-the-lion)
covers both and describes the save menu on a fresh EEPROM.

The default 512 KiB layout remains CPU-mirrored through the low 2 MiB address window,
with the same Agnus bus contention. See the [memory-map correction](https://github.com/ilehtoranta/CopperScreen/blob/283d3076a170f342088d43d27b0a43c973c097fa/docs/engine/SUPER_CARS_II_INVESTIGATION.md)
for the default A500 wiring and the changed native boot identity. Unfitted upper
banks in the 1 MiB 8375 layout read `$FFFF` and ignore writes; exact electrical
open-bus behavior is unverified.

Original Denise has no chip-ID register. Its `$DFF07C` read uses the bounded
preceding-DMA/idle bus model documented in the
[Tower Assault investigation](https://github.com/ilehtoranta/CopperScreen/blob/265d6601888818e07800cfb25936f3773b1b940e/docs/engine/TOWER_ASSAULT_INVESTIGATION.md).
On AGA, CPU reads of Copper, sprite and bitplane pointer registers clear the addressed
half and sample the chipset bus latch. Electrical edge cases and other write-only
registers remain unverified.

Lightweight is the application's active engine. Legacy is unavailable.
CopperStart needs the corresponding qualified guest firmware. Supported
input includes mouse, keyboard and digital controllers, including all
seven CD32 buttons. Output includes a full raster and 48 kHz stereo PCM.
Open limits include full AGA compatibility, A2024 external scan conversion,
RTG, active PCMCIA cards, physical SCSI controllers and preserved-track writes.
Unsupported settings fail visibly.

At an execution-owner boundary use `SaveState` and `CreateStateCandidate`
to write a checkpoint and validate a replacement before switching machines.
The [storage and CPU checks](../scripts/qualification/README.md#states-and-storage)
cover matching media and firmware. Save formats are local to the development
build. See [desktop controls](../PLAYING.md) for slots, launch profiles,
capture and the opt-in CPU and chipset debugger.

Optional `LightweightA500Configuration.RtcEnabled` ports the Legacy A501 clock
register model on the odd lanes of `$DC0000–$DCFFFF`, mirrored every 64 bytes. The default remains disabled. Settings >
Memory > RTC clock and runner `--rtc` enable it. Host local time supplies the
clock; guest writes adjust a session-local offset. Resets and enabled-to-enabled
restart candidates retain that offset; independent machines start from host time.
No battery-state file is written. `RtcNowProvider` permits reproducible callers
without adding device ticks. See [RTC behavior and limits](https://github.com/ilehtoranta/CopperScreen/blob/265d6601888818e07800cfb25936f3773b1b940e/docs/engine/RTC.md).

`LightweightA500Configuration.HostDirectories` defaults to empty. Existing
directories can be mounted read-only or writable as native DOS volumes, with an
optional −127..127 boot priority. An original 68000 handler on a separate virtual
Autoconfig board uses request-driven owner-thread filesystem callbacks and native
Exec/DOS processes. Metadata and Windows filename mappings live in versioned
sidecars. Reset closes handles and registers fresh structures. See
[shared-folder API, usage and limits](https://github.com/ilehtoranta/CopperScreen/blob/265d6601888818e07800cfb25936f3773b1b940e/docs/engine/HOST_DIRECTORIES.md).

Native Lemmings and bounded Hired Guns sessions have recorded acceptance; this is
not complete game compatibility or exhaustive hardware conformance. Residual
interlace instability and other limitations remain in the issue register.

Use the public `LightweightA500Machine` API to load a ROM, mount/eject floppy
bytes, submit input, reset and execute frames. Read `Framebuffer` and
`AudioSamples` from their reusable buffers before executing the next frame.
The engine is single-owner; marshal UI input onto its execution thread.
ECS digital genlock keys are retained in framebuffer alpha; `SetExternalBlank`
supplies a digital blank input. Physical genlock synchronization and analog
monitor behavior remain outside the model. Programmable horizontal/vertical
sync assertions are exposed for diagnostic callers.
Host presentation, pacing and audio-device delivery remain outside this library.
ERSY without an external HSYNC source now holds the beam while CPU/device time
continues. `BeamSyncRunning` exposes that state. During lost sync, output delivery
is bounded and retains the last complete image without generating a hardware
VSYNC. PCM consumers need capacity for 1,024 stereo samples and must use the
actual returned length. External genlock and beam-counter writes beyond LOF
remain open; see the [beam/synchronization record](https://github.com/ilehtoranta/CopperScreen/blob/265d6601888818e07800cfb25936f3773b1b940e/docs/engine/BEAM_SYNC.md).
Request `FramebufferWidth = 908` to retain OCS hires output. The library default
is 454, which is lowres-only; it is not the complete native display contract.

On PAL OCS, the framebuffer keeps Agnus beam coordinates. The first 15 lowres
samples of an engine row finish the preceding visible row before Denise begins
horizontal blanking. The desktop app appends those samples to the preceding
displayed row in full overscan. Boot probe BMPs retain beam coordinates.
The aligned 720 × 163 scroll region at Armageddon field 10,320 matches WinUAE
6.0.3 in RGB, including the samples beyond the Agnus line boundary.

OCS dual playfield supports odd/even-plane separation, independent scrolling,
transparent color zero, PF2 palette selection, BPLCON2 playfield/sprite priorities,
lores/hires and interlaced fields. It reuses the existing DMA and shifter pipeline.
Dual-playfield HAM and priority codes 5–7 are modeled, including selected-field
colour blanking without changing raw opacity. Low-plane HAM uses palette codes;
BPU=7 fetches four lores planes while retaining the six physical display latches.
Hires BPU above four disables bitplanes. Line mode supports widths above two
when all four channels are disabled. See the [evidence and limits](https://github.com/ilehtoranta/CopperScreen/blob/265d6601888818e07800cfb25936f3773b1b940e/docs/engine/NONSTANDARD_OCS.md).
CLXCON/CLXDAT implement playfield and sprite collisions, including CPU read-clear
strobes.
See the [display contract](https://github.com/ilehtoranta/CopperScreen/blob/265d6601888818e07800cfb25936f3773b1b940e/docs/engine/ARCHITECTURE.md#dual-playfield-output).

On AGA, all four audio channels sample startup DMA requests at line start.
An enable at CCK 1 or later defers the initial discarded fetch to the next
line. Each channel still uses its own DMA slot. This model matches the
[Copper startup probes](../scripts/probes/AgaAudioStartup.md) in cycle-exact
WinUAE. Physical confirmation of the sampling edge is pending.

Paula UART exposes owner-thread `SetSerialReceivePin` and `SerialTransmitHigh`,
with buffering, SERPER timing, TBE/RBF interrupts, overrun and break control.
Paula also retains software `INTREQ` bit 14 as a level-6 request. CPU and
Copper writes use the existing one-CCK interrupt visibility path; `INTENA`
bit 14 remains the master gate and does not create a request by itself.
`SetPaddlePosition` supplies ideal scan-period charge times; `TriggerLightPen`
captures the current beam. Physical pin phases and optional host transports are
separate from these digital models.

`SetKeyState(key, down)` handles physical key repeat, Caps Lock and the A500
Ctrl–Amiga–Amiga reset chord. `SubmitKey` remains a raw-byte replay interface.
ROM cold boot includes keyboard synchronization and FD/held-key/FE startup;
lost acknowledgments recover with F9 and retransmission. CIA serial output,
CNT timer modes and PB6/PB7 timer outputs are implemented. Owner-thread
`SetCiaBSerialPins`, `SetParallelDataPins` and `SetParallelAcknowledgePin` supply
external digital levels. Physical MCU/reset and CIA pipeline accuracy remain
bounded; see [keyboard/CIA contracts and evidence](https://github.com/ilehtoranta/CopperScreen/blob/265d6601888818e07800cfb25936f3773b1b940e/docs/engine/KEYBOARD_CIA.md).

Set `FloppyDriveCount = 1..4` at construction (default 1). Connected drives
are DD unless their entry in `FloppyDriveTypes` is `LightweightFloppyDriveType.HighDensity`.
For example, `FloppyDriveTypes = [LightweightFloppyDriveType.HighDensity]`
fits an HD DF0. The desktop's Floppy Drives settings expose the same selection
and save it in profiles and the remembered machine; changing types requires an
Amiga restart. The runner accepts `--drive-type 0 HD`, repeatable for units 0–3,
with `--drives` connecting external units. HD drives accept DD and HD ADF/ADZ sectors; DD drives reject HD
attachment before replacing their current media. HD media has 22 sectors per
track and a nominal 150 RPM spindle; DD media runs at 300 RPM in either drive.
Paula retains its normal cell clock. Serial drive IDs report `$AAAAAAAA` with
HD media and the DD ID with DD media or no disk. Original internal DD drives
retain their absent ID circuit. See [HD support and qualification](https://github.com/ilehtoranta/CopperScreen/blob/265d6601888818e07800cfb25936f3773b1b940e/docs/engine/HD_FLOPPY_2026-10-18.md).
Use
`MountAdf(drive, bytes)`, `EjectAdf(drive)`, `IsDriveMounted(drive)` and
`GetDriveState(drive)` with zero-based indices. Existing unindexed APIs refer to
DF0. Disconnected or out-of-range indices are rejected. Each drive has separate
media, head position, motor/ready/change state and spindle phase; all share one
Paula receiver and DMA controller. Selected running drives share a digital read
line. Pulses arriving on the same CCK are passed to the receiver as one assertion.
See the [disk contract and verification boundaries](https://github.com/ilehtoranta/CopperScreen/blob/265d6601888818e07800cfb25936f3773b1b940e/docs/engine/ARCHITECTURE.md#floppy-drives).

The drive model allows head travel through cylinder 83, including with an empty
drive. A standard ADF supplies tracks through cylinder 79. Positions past that
have no recorded flux on either side. Each outward STEP counts from the physical
head position. Armageddon's loader depends on this when it seeks from cylinder
80 back to cylinder 3.

For reproducible floppy timing tests, set the drive's `FloppyTimings` entry or
pass any of these runner options. The first argument is the drive number, 0–3.

- `--floppy-timing-seed 0 43` selects an initial spindle phase and a repeatable
  sequence of READY delays for DF0.
- `--floppy-phase-ccks 0 180000` sets the starting phase in color clocks since
  the index pulse, wrapped at a full revolution.
- `--floppy-ready-cycles 0 2665888` sets the READY delay in motherboard CPU
  cycles, measured from motor start or from insertion if the motor is running.

Each explicit setting overrides only its corresponding seeded value. With no
options the drive starts at index and retains the standard READY delay. A cold
reset restores the initial phase and restarts the seeded delay sequence. Motor
restarts resume from the parked spindle phase.

DSKBYTR DMA status follows the active transfer, including sync wait and write
serialization. Zero-length WORDSYNC reads complete at the qualifying match without
RAM transfer. See [disk control edges and limits](https://github.com/ilehtoranta/CopperScreen/blob/265d6601888818e07800cfb25936f3773b1b940e/docs/engine/DISK_CONTROL_EDGES.md).
Running reads preserve partial and buffered words across WORDSYNC enable changes;
changes during the initial sync wait retain the latched gate and input word phase.
Only received matches with live WORDSYNC enabled realign the word boundary. See
[initial-wait semantics and limits](https://github.com/ilehtoranta/CopperScreen/blob/265d6601888818e07800cfb25936f3773b1b940e/docs/engine/DISK_INITIAL_WORDSYNC.md) and
the earlier [running-read correction](https://github.com/ilehtoranta/CopperScreen/blob/265d6601888818e07800cfb25936f3773b1b940e/docs/engine/DISK_LIVE_WORDSYNC.md).
Received WORDSYNC aligns DSKBYTR byte reads even without DMA. The
[CPU byte alignment correction](https://github.com/ilehtoranta/CopperScreen/blob/265d6601888818e07800cfb25936f3773b1b940e/docs/engine/DISK_BYTE_WORDSYNC_2026-09-24.md)
passes Alien Breed SE '92's black boot and reaches its disk-two menu; exact
physical coincident-edge timing remains unverified.

Drives start write protected. For standard and modern extended ADF,
`SetDriveWriteProtected(drive, false)` enables guest memory-to-disk DMA into
the drive's owned tracks. `ExportAdf(drive)` requires complete standard sectors.
`ExportFloppyImage(drive)` also supports UAE-1ADF and uses it when modified DD
tracks lack a complete standard sector representation. Export and persistence
are host operations. The desktop Floppy settings expose Read-only, Save ADF
and Discard and eject. Changes stay in memory until saved. Native Workbench
format/write/read and a fresh-machine
save/reopen check have run on disposable media.

`LightweightFloppyImage.Prepare(bytes, filename)` validates/decodes all supported
floppy formats before attachment; `MountDisk(drive, prepared)` attaches them.
`MountDisk(drive, bytes, filename)` combines the two. ADZ and DMS use the standard
sector path; modern UAE-1ADF and compressed extended ADF retain raw track lengths
and bytes. SCP retains CopperDisk's decoded first DD revolution and uses the
preserved receiver; original flux intervals and multiple revolutions are not replayed.
See [format contract and validation](https://github.com/ilehtoranta/CopperScreen/blob/265d6601888818e07800cfb25936f3773b1b940e/docs/engine/DISK_FORMATS.md).

`MountIpf(drive, bytes)` decodes preserved tracks at mount time;
`LightweightIpfImage.Prepare` and `MountIpf(drive, prepared)` separate preparation
from attachment. Exact bit lengths, index orientation, stored gaps, density and
weak regions feed the causal integer receiver. IPF cannot be made writable or
exported as ADF. `GetDriveFormat` and `CanWriteDrive` expose media capabilities.
Protection compatibility is **incomplete**. The trace-exception defect is repaired
in the pinned CPU package; Operation Thunderbolt reaches gameplay,
but its second-disk handling remains unverified. See the
[storage record](https://github.com/ilehtoranta/CopperScreen/blob/265d6601888818e07800cfb25936f3773b1b940e/docs/engine/STORAGE.md) and [CPU pin](https://github.com/ilehtoranta/CopperScreen/blob/265d6601888818e07800cfb25936f3773b1b940e/docs/engine/CPU_TRACE.md).

Set `Hardfiles` in `LightweightA500Configuration` before constructing the machine.
`CopperDisk.AmigaHardfileConfiguration` exposes unit/path/protection/creation size,
Auto/RDB/Partition mode and partition metadata. Configuration changes require
restart. CopperHDF preserves `copperhdf.device` and Legacy's virtual Zorro II board
identity; native Kickstart 1.3 OFS partition/RDB cold boots and
[Kickstart 3.1 FFS RDB boot/write/reopen](https://github.com/ilehtoranta/CopperScreen/blob/265d6601888818e07800cfb25936f3773b1b940e/docs/engine/KICKSTART_31_HD_2026-09-30.md)
without DF0 have been exercised on the default 68000.
Writable HDFs update their backing files directly until a saved state
depends on the base. Subsequent live writes go into the adjacent
`.copper-delta` journal. A restored branch keeps its own sectors in memory.
Keep the journal with the base. Use `AmigaHardfileImage` for the current
view. For floppy persistence see [saving and exporting](../PLAYING.md#what-happens-to-disk-changes).
Between frames, `EjectHardfileMedia(unit)` and `InsertHardfileMedia(configuration)`
swap a synchronous unit's medium: `TD_CHANGENUM` advances once per eject and
insert, `TD_CHANGESTATE` reports no disk while ejected, and media I/O then fails
with `TDERR_DiskChanged` (29). `TD_ADDCHANGEINT` interrupts are not caused, so
handlers must poll `TD_CHANGENUM`. Timed units keep fixed media.

A checkpoint identifies the medium currently attached to each unit, including
an ejected medium awaiting reinsertion. A load reuses the active handles.
It does not reopen a removed startup disk. A stopped restore can recover
the earlier partition table while the guest is editing the live RDB. An
ordinary RDB mount still requires a valid partition table.

In a restored session, changing write protection or inserting another image
keeps writes private. A slot also preserves the changed sectors on disks
previously swapped out of that branch. When reinserting one of those disks,
use its original path and base. The engine verifies the base before applying
the saved sectors. Failed insertion leaves the active disk and its change
counter in place. A slot contains path digests and cannot select files to open.

The [OCS completion record](https://github.com/ilehtoranta/CopperScreen/blob/265d6601888818e07800cfb25936f3773b1b940e/docs/engine/OCS_COMPLETION.md) tracks current
validation, the 1% performance requirement and remaining register/physical-timing
boundaries. The measured build has performance acceptance with two explicit
exceptions; those exceptions apply only to that earlier build. The storage
and optimization candidates have separately recorded owner acceptance of unresolved
measurement gates, not measured performance passes. OCS completion remains in progress. This does not certify all OCS
register combinations or external synchronization modes.

The host does not need friend access, a Legacy Bus/Scheduler or CopperStart.
Internal CPU timing hooks are shared only between the engine and Copper68k.
Unsupported behavior is reported, not delegated to another engine.

The preview package is experimental. Compatibility is narrower than a complete
Amiga emulator; documented hardware uncertainties are not closed by package
validation. Only Release builds without diagnostics may be packed.

## Development documentation

See [builds and validation](../scripts/qualification/README.md) for this
development build and [native replays](../scripts/qualification/REPLAYS.md#check-startup)
for the current startup checks. The older engine records below and in
the hardware notes above link to the revisions that contain them.

- [Product completion roadmap: ECS/AGA, CPUs, drives and storage](https://github.com/ilehtoranta/CopperScreen/blob/265d6601888818e07800cfb25936f3773b1b940e/docs/engine/ROADMAP.md)
- [Architecture and reference inventory](https://github.com/ilehtoranta/CopperScreen/blob/265d6601888818e07800cfb25936f3773b1b940e/docs/engine/ARCHITECTURE.md)
- [Earlier issues and regression index](https://github.com/ilehtoranta/CopperScreen/blob/265d6601888818e07800cfb25936f3773b1b940e/docs/engine/ISSUES.md)
- [Performance measurement guide](https://github.com/ilehtoranta/CopperScreen/blob/265d6601888818e07800cfb25936f3773b1b940e/docs/engine/PERFORMANCE.md)
- [Build and isolated diagnostic tests](../README.md#tests-and-headless-execution)
- [Earlier portable native replay](https://github.com/ilehtoranta/CopperScreen/blob/283d3076a170f342088d43d27b0a43c973c097fa/docs/NATIVE_VALIDATION.md)
- [Historical implementation and acceptance records](https://github.com/ilehtoranta/CopperScreen/blob/f83c9092efa9e75d930cb602415a2b8da1637db5/docs/history/amiga/README.md)
