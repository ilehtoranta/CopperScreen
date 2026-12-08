# Planet Rocklobster City handoff, 2026-12-05

## The lead reaching City

CopperScreen starts the City load four framework ticks early. The following
track reads narrow that lead, and the launcher enters City about three ticks
early. The shutdown hook takes only 44 CPU clocks from its launcher call to
the following instruction. The measured lead precedes both the hook and City.

The same loaded script and City entry execute in both runs. The native trace
reads the live framework word at each instruction. WinUAE instruction watches
are bracketed by adjacent Lua snapshots; the times below report those brackets.
An instruction fetch watch can observe prefetch before execution. The loader
stores and neighboring PC observations independently identify the handoff.

| Guest milestone | CopperScreen live framework | WinUAE framework bracket |
| --- | ---: | ---: |
| Script starts the part that reads tracks 94–96 (`$C05B66`) | `$2756` | `$275B`–`$275C` |
| Script launches alternate effect loading track 97 (`$C05B68`) | `$2D7F` | `$2D83`–`$2D84` |
| Script starts City load (`$C05B6C`) | `$2D92` | `$2D96`–`$2D97` |
| City file loaded, enter hunk depack/relocation (`$C05BEA`) | `$2DAD` | `$2DB0`–`$2DB1` |
| Call outgoing hook (`$C05C02`) and enter City (`$C0BEF0`) | `$2DD6` | `$2DD9`–`$2DDA` |

The alternate part installs hook `$C7CAC4`. The shutdown entry `$C7CAC6`
branches to an `RTS` at `$C7CAD4`. Native executes the launcher call, branch
and return within the same raster line. Reference observes the call and City
entry within the same bracket. Between City load completion and City entry,
the framework differences are consistent with about 41 fields of depacking
and relocation in both runs.

### The last three track reads narrow the lead

The paired disk captures identify the same tracks by physical track number
and the loader's stores to `$C086CA`. Track 97 loads the alternate part.
Tracks 98 and 99 feed the City load. Both emulators arm `DSKLEN=$9900`, watch
for `$4489` and transfer a track-sized window. They arm at different positions
on the spinning disk and accept different sectors' first sync marks.

| Track | CopperScreen arm to sync, CPU clocks | WinUAE arm to sync, CPU clocks | Native extra wait |
| --- | ---: | ---: | ---: |
| 97 | 117,492 | 47,138 | 70,354 |
| 98 | 89,858 | 28,196 | 61,662 |
| 99 | 139,292 | 77,344 | 61,948 |

For example, on track 99 native arms at bit position 97,042 and observes the
first sync after the index at bit position 5,647. WinUAE arms at 26,236 and
syncs at 31,760, with a one-bit difference in the two position conventions.
The 101,344-bit track positions predict each logged arm-to-sync wait to within
14 CPU clocks using the nominal 14 clocks per cell. Sync-to-block durations
differ by at most 378 CPU clocks across the three transfers. Native waits
193,964 more CPU clocks across the gates, about 1.36 PAL fields. Other launcher
work and the beam phase determine the integer tick count at each handoff.
This establishes the direction and scale of the disk contribution without
requiring the two emulators to start their generated ADF tracks at the same
spindle phase. The reference logs use the [WinUAE 6.0.3 disk debugger](https://github.com/tonioni/WinUAE/blob/6030/disk.cpp#L4094-L4107).

### Voxel adds two ticks to an earlier lead

The launcher is already one tick ahead at early script milestones `$C05B00`
and `$C05B06`. It is two ahead at `$C05B12` and at `$C05B1E`, which starts
the Voxel load. Native starts Voxel's display IRQ vector `$C1AD06` by
framework `$0DF3`. WinUAE first shows that vector at `$0DF5`. Both runs execute
the Voxel foreground compare at `$C19386`, which samples the interrupt counter
at `$C1979A` only after a rendering iteration. The interrupt handler increments
it once per invocation and the foreground exits once a compare sees at least
`$04B0` (1,200).

| Voxel exit observation | CopperScreen | WinUAE |
| --- | ---: | ---: |
| Counter first reaches 1,200 | `$12A2` | `$12A4` |
| Last compare before the threshold | 1,197 | 1,199 |
| First compare at or above the threshold | 1,201 | 1,203 |
| Launcher continues at `$C05B22` | `$12A3` | `$12A7`–`$12A8` |

The first 19 compares sample the same counts, 4 through 76. The twentieth
samples 80 in CopperScreen and 81 in WinUAE. Later comparisons move in and out
of phase, so the two ticks at exit come from the foreground rendering loop's
sampling of the threshold. The trace locates that added lead without assigning
the renderer's operation-level timing differences to a specific instruction or
blit. The launcher reaches five ticks of lead by `$C05B2E` and carries five
ticks through `$C05B66`. The loader phase near City then narrows it.

### Matched launch control

An isolated native diagnostic leaves the City load at `$C05B6C` pending for
four PAL fields by running a verified Kickstart `BRA.B *` loop. CPU interrupts,
disk rotation and device execution continue. Execution returns to the script
at framework `$2D96`, 577,598 CPU clocks after the hold starts, including the
wait for the CPU to return to the loop after an interrupt. The City file then
reaches depacking at `$2DB0`, and City enters at `$2DDA`, the upper edge of the
reference bracket. Disk timing and the loader stay in their ordinary execution
paths. This control reproduces the reference handoff region by removing the
incoming lead at the launch site.

The two unmodified diagnostic replays match the retained `d20a6fe` observation
run at every checked image hash, cycle and PC, over 12,100 and 5,080 fields.
The matched launch control also matches every field before its intervention.
All three runs use Copper68k 1.5.27, the qualified ADF and ROM, and PAL OCS
with the same RAM profile as the [previous startup trace](PLANET_ROCKLOBSTER_STARTUP_TIMING_2026-12-05.md).
The state observations locate an inherited scene lead and a foreground timing
difference. The first boot/launcher offset and the Voxel renderer's individual
bus timing remain open. No physical timing claim is made from the generated
ADF disk phases or the deliberate launch hold.

The verified traces, scripts, hashes and source of the guarded diagnostics
are retained under `artifacts/demo-accuracy/rocklobster-city-retained/`.
