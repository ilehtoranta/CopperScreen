# Planet Rocklobster PAL OCS investigation, 2026-12-04

Planet Rocklobster reaches its looping **END OF TRANSMISSION** ending on
the published CPU package. Two independent 30,000-field native runs of
the current Release engine complete without a CPU halt, exception or
unsupported-feature report. This establishes full-sequence compatibility,
not pixel-complete or physical-hardware qualification. Four sampled
reference images remain without an exact native RGB match; do not turn
this result into an unconditional correctness PASS.

## Frozen inputs and execution

The tested source is `30d9920e1d3a617c4db9bc02fdd86f019429497e`,
with published Copper68k **1.5.24**. The initial local checkout was older
(`ca26c4c`, Copper68k 1.5.20); its preliminary replay is kept separately
and is not the current-source result. Unrelated local edits were excluded
by using an isolated worktree.

| Input | SHA-256 |
| --- | --- |
| Supplied `Planet Rocklobster (2015-04-05)(Oxyron).zip` | `8D52CBE063BB0A85355114544A9224CF0EC902F13AC398F58B52BE45F5713584` |
| Extracted standard ADF, 901,120 bytes | `9DC413A59B1D22EC5986CB7E3836B2AB165AC8E6B81C774DE658DA11AC0D0501` |
| Kickstart 1.3 revision 34.5 | `EE05862D8102A08436AC4056DA7D549DB31625C7D47B24DFB7B3C9A5C113CA53` |
| Current Release engine DLL | `34617B8FB56711DF8B9E4D0BD91BF9E5079CE48CBD7194E60A2D88A358060CD5` |
| Copper68k DLL | `99E757BA0B300AE6A8F765BD9CD9AA2BFDCC157A28E78FD71938F239AFBC66A3` |

Use a PAL A500, MOS 8371 Agnus, MOS 8362 Denise, 68000 interpreter,
512 KiB Chip RAM, 512 KiB slow RAM, one write-protected normal-speed DF0,
no Fast RAM, RTC or scripted input. Native output is 908 by 313 pixels
and 48 kHz signed 16-bit stereo PCM. Conservative CPU loop batching is
enabled. No development CPU package or sibling source reference is used.

The native runner command, after the normal Release build, is:

```powershell
dotnet CopperMod.Amiga.Lightweight.Runner/bin/Release/net10.0/CopperMod.Amiga.Lightweight.Runner.dll `
  --rom <Kickstart_13.rom> --disk <extracted-demo.adf> --frames 30000 `
  --wide-output --boot-probe <new-output-directory> `
  --boot-probe-interval 250 --boot-probe-extended
```

The current runner ends at cycle **4,262,879,670**, PC `$C0E924`,
with `unsupported=none`. A separate external observer repeats that cycle
and PC, hashes the full comparison raster on every field, and records
continuous PCM. All 121 sampled runner rasters match the corresponding
per-field observer hashes. These are diagnostic runs; their elapsed time and managed
allocations are not hardware throughput or allocation acceptance results.

## Picture comparison

The independent reference is WinUAE **6.0.3**, with CPU, memory and
blitter cycle-exact execution enabled, the same RAM/ROM/disk profile,
and random seed `1795535325`. Captures are taken every 250 fields.
The second reference disables warp for 50 fields before each standard
capture. Complete native images are retained; comparison only normalizes
the existing raster coordinates: native `(200,28)` through `(907,311)`
against reference `(0,0)` through `(707,567)`, taking alternate reference
rows. No engine viewport or output geometry is changed.

The first reference uses warp continuously. **115 of its 120** standard
captures have an exact 708 by 284 RGB image somewhere in the 30,000
native fields. The nearest matching offsets vary because a screenshot
request can retain an earlier rendered image. Same-field brightness or
rotation differences in this run are not sufficient evidence for a
hardware correction.

With rendering settled before each standard capture, **116 of 120**
standard captures have an exact native match. All scenes are present:
the opening text, starfield, planet, voxel landscape, sea/satellite
sequence, Rocklobster picture, wireframe, particle object, rotozoomer,
city, blur, polygon overlay, greetings, fractal flight, Oxyron logo,
perspective credits and looping ending.

The unmatched standard reference labels are **5,000, 13,750, 14,000 and
16,250**. Additional captures at 4,988 through 5,012 also expose the
voxel difference. Nearest-image comparison narrows the 16,250 residual
to eight raster pixels on one row; the polygon residual is confined to
moving polygon edges. The voxel landscape differs during its fade.
The follow-up below traces these residuals into guest state and a
CPU/blitter write-order difference; the first hardware phase responsible
remains unresolved.

A third reference records continuous audio with warp disabled throughout.
It repeats the same 116 exact standard matches and the same four residual
labels. A separate seed-`1795535326` control through field 17,000 has exact
matches for 63 of 68 standard captures; it also leaves field 16,500
unmatched. These controls do not establish which CPU/device phase first
diverges or supply a physical-hardware expectation for a correction.

The [author's published sources](https://github.com/AxisOxy/Planet-Rocklobster)
help identify routines, but differ from the executable on this ADF.
In particular, the executable's voxel interrupt increments time/fade
counters; its main loop updates the camera. The earlier inference from
the published source that this executable updates the camera in its
interrupt was incorrect. The following addresses and observations use
the actual loaded executable. Do not patch DMA, blitter or CPU timing
merely to make the images coincide.

## Discrepancy follow-up

The same frozen production DLLs were replayed with an artifact-only host
observer. A dense reference captures every field in three bounded windows,
disabling warp before each window. Exact matches below hash the complete
708 by 284 comparison raster, searching the corresponding native window
instead of assuming screenshot labels identify the same guest phase.
RAM snapshots and screenshots have different capture phases: in the
fractal window, matching RAM states are generally eight labels apart,
while matching displayed images are nine labels apart. These offsets
must not be treated as measured hardware latency.

Three deliberately modified guest-state controls establish the causes
of the image residuals. They are diagnostic experiments, **not engine
fixes or qualified replay results**. The production replay and package
pin remain unchanged.

| Reference window | Unmodified exact matches | Controlled exact matches | Diagnostic intervention |
| --- | ---: | ---: | --- |
| 4,900–5,050 | 84/151 | 138/151 | Subtract two ticks from the guest voxel fade counter after native field 4,900 |
| 13,670–14,050 | 22/381 | 370/381 | Force one additional interrupt before a polygon page near native field 13,660 |
| 16,243–16,310 | 34/68 | 68/68 | Replace two propagated fractal bytes with the reference values after native field 16,232 |

All four originally unmatched standard labels become exact images in
their respective controls. The controls do not establish that the
reference's timing is physical A500 timing.

### Voxel: sampled fade-table phase

The loaded interrupt at `$C1AD06` increments the fade counter at
`$C1979A`; the main renderer updates the camera near `$C19908`.
At native/reference field 5,000, the camera coordinates, height,
rotation and fade counter agree. Excluding interrupt register-save
scratch, the persistent slow-RAM difference is the long fade-table
offset at `$C1983E`: native `$00000A00`, reference `$00000900`.
At fields 4,980 and 5,020 the corresponding offsets also differ by
`$100`. The render loop samples the interrupt-maintained fade counter
when selecting this lookup stage; matching counters at the later
snapshot do not imply matching sampled values.

Subtracting two ticks after native field 4,900 makes the complete
reference image labelled 5,000 exact, matching native fields
5,000–5,002. Subtracting one tick retains 84/151 matches; two ticks
give 138/151. Thirteen transition images remain unmatched in the
two-tick control, so it is not a complete phase-equivalence proof.
Independently, sixteen complete camera-X-aligned iterations issue the
same 37 `BLTSIZE` values in the same order. No dropped blitter command
was found in that interval. The evidence supports a sampled fade phase,
not an established terrain arithmetic or display-composition defect.

### Polygons: interrupt-to-page cadence

The interrupt at `$C2489A` calls the motion step at `$C10E60` and
increments the sync word at `$C24898`. The renderer waits for at
least two syncs before clearing it and paging. In the aligned states
near reference label 13,750, the motion angles differ by exactly one
interrupt increment: 12, 14 and 10 units on the three inspected axes.

As a causal control, the observer sets the initially zero sync word
to `$FFFF` after native field 13,660, making its next increment wrap
to zero and deferring the page by one interrupt. This raises exact
matches to 370/381 after the short settling interval. Both original
polygon residuals become exact: reference 13,750 matches native
13,748, and reference 14,000 matches native 13,998. This demonstrates
the cadence contribution without changing polygon maths, pixel output
or hardware execution. The reason the unmodified engines select
different cadence phases is still open.

### Fractal: overlapping CPU and blitter writes

Dense captures expose 43 consecutive unmatched reference images,
16,234–16,276. The small moving patch differs in one bitplane:
native colour indices 14/15 replace reference 10/11. At aligned
snapshots, the active column-conversion source at `$051610` is
identical, while a single byte differs in the completed low display
buffer. The erroneous bits move through subsequent zoom buffers and
eventually leave the canvas.

A bounded, separately compiled write trace finds the originating
collision at `$0450D6`, during native field 16,224:

| Native event | CPU cycle | Raster line / CCK | Value |
| --- | ---: | --- | --- |
| CPU `MOVEM.L D0-D6,$50(A6)`, PC `$C0E39E` | 2,305,227,084 | 190 / 215 | `$0000` |
| Blitter D output to the same word | 2,305,227,088 | 190 / 217 | `$000F` |

The reference's CPU/BLTD memory watch records the reverse order for
the corresponding blit (`BLTCON0=$2BE2`, `BLTCON1=$0000`): blitter
`$000F`, then CPU `$0000`, at the same guest instruction. Thus the
values agree, but their ordering leaves four unwanted bits in native
RAM. The guest starts copying rows before the final queued blit has
finished; the two writers overlap.

By native field 16,232 these bits have propagated to `$044DB8`
(native `$79`, reference `$01`) and the in-progress other buffer at
`$05796A` (native `$3C`, reference `$00`). Changing only those two
bytes after that field makes **all 68/68** subsequent reference
images, 16,243–16,310, exact, including label 16,250. This proves
the residual is propagated guest RAM data, rather than a final
RGB compositor error. It does not identify whether CPU timing,
earlier arbitration or another preceding phase first diverges.
An already accepted DMA write must not be discarded to hide the race.

### Rejected timing candidates and remaining boundary

A reference control with `eclockphase=4` still has the same 43 fractal
residuals. An external-probe comparison against the existing unpublished
`1.5.25-dev.absolute-move-refill.1` CPU candidate also fails to remove
the residuals: voxel/polygon counts remain 84/151 and 42/401 in the
full focused windows. In the comparable fractal window 16,199–16,310,
both the published CPU and preview have 69/112 exact matches. The earlier
78/121 versus 69/121 comparison mixed a full-sequence native search with
a focused capture missing the first nine corresponding images. Those
nine are unavailable capture coverage, not regressions. Neither candidate
is adopted or published.

The remaining actionable timing investigation is to align the CPU
requests and accepted blitter transfers **before** the `$0450D6`
collision and establish the first divergent phase against a justified
hardware expectation. The controlled guest edits are not a basis for
a production workaround. At that stage no chipset/CPU correction was
confirmed. The subsequent CPU/blitter investigation follows below.

## Fractal CPU/blitter investigation

The focused bus-history capture now aligns by the actual queue entries,
`BLTSIZE` write and row-copy addresses. WinUAE's lower-case `v` selects
the previous field, so its label must not be equated to the current RAM
snapshot. The last blit is native completed-field counter 16,223 and
reference history requested at label 16,233. Its size is `$E001`,
`BLTCON0=$2BE2`, source `$051614`, C/D start `$043A06`.

### Confirmed shared CPU correction

From the first CPU transfer after this blit starts through the write
to `$0450D8`, the original core performs 181 transfers. Its address
sequence differs from the reference at one point: it fetches `$C0E394`
before the following MOVEM's operand reads rather than afterward.
The cause is the preceding `MOVEM.L D0-D6,(A6)` at `$C0E388`:
when its stores run past the nominal instruction floor, its final
instruction fetch can remain pending at return. The following MOVEM
enters with a cold queue and fetches one word too far ahead of its data.

The isolated regression covers empty, one-register and seven-register
masks, all three interpreter dispatch paths, and ordinary/waited stores.
Six waited cases fail on published 1.5.24 source; all fifteen pass when
the indirect long store completes its required final fetch before
retirement. This follows the final-fetch ordering in
[Jorge Cwik's MOVEM prefetch description](https://pasti.fxatari.com/68kdocs/68kPrefetch.html),
with the reference trace supplying consumer evidence. It is not a
physical CPU timing measurement.

The [shared CPU correction](https://github.com/ilehtoranta/CopperMod/commit/e898daa7f164bf8ec0e6e53a906ed7658339e29f)
is on `codex/rocklobster-movem-prefetch`, isolated on published 1.5.24
source `98a8924514706bb03398b59f34256ce4b066d9ab`. Its development
version is **1.5.25-dev.movem-indirect-refill.1**. The local .NET 10
qualification DLL SHA-256 is
`8D7F4A050BF2179080C0BAD3EC2882CBD36A2D361D0ACDC11910721AA019F347`.
No package is published and CopperScreen's 1.5.24 pin is retained.

With this correction, **181/181 CPU transfer addresses agree in order**
with the reference. All **673/673 focused native RGB images** remain
byte-identical to the frozen published-CPU replay. Crucially, the
`$0450D6` writes still occur at the original clocks: CPU `$0000` at
2,305,227,084, then blitter `$000F` at 2,305,227,088. The CPU defect
is real, but does not cause this collision's winning write.

### Blit-start phase reproduces the residual

The native last `BLTSIZE` write occurs at raster 186 / CCK 73.
The reference debugger reports 186 / hpos 158. Applying the established
three-CCK debugger-coordinate offset leaves an **82-CCK horizontal
phase difference**, not a calibrated whole-machine latency measurement.

An artifact-only diagnostic holds just this bus request for 82 CCK
(164 CPU clocks), then runs the existing CPU/hardware paths normally.
It targets the queue entry in fields 16,200–16,250: the same counter
and pointers recur in earlier fractal scenes, so matching those values
without the scene bound is insufficient. Earlier unbounded controls
that held field 15,932 are excluded from the result.

| CPU and intervention | Exact reference images, 16,199–16,310 |
| --- | ---: |
| Published 1.5.24, ordinary execution | 69/112 |
| Corrected CPU, ordinary execution | 69/112 |
| Published CPU, diagnostic 82-CCK request hold | 112/112 |
| Corrected CPU, diagnostic 82-CCK request hold | 112/112 |

Both phase controls move the two writes to raster 191: blitter `$000F`
at CCK 34, CPU `$0000` at CCK 61. The unwanted bits are cleared and
all 43 residual images become exact, including label 16,250. No guest
RAM bytes or RGB output are patched. This establishes that start phase
is sufficient to change the race outcome. The hold is not a hardware
correction and must not enter production.

### Earlier boundary and validation limits

The immediately preceding queued blit uses `$CBE2/$0000`, size `$E001`,
source `$051614`, C/D `$0439CC`. Its first-to-last D-output span is
**4,470 CCK native versus 4,500 CCK reference**, with matching first
and last values. The first D output is native 165/205 versus reference
166/37; the last is native 185/135 versus reference 185/224. Thus the
start phases already differ in this earlier blit. A 30-CCK span
difference with unequal initial beam phases is not, by itself, a
sequencer defect: display, refresh, audio and CPU contention differ.
The remaining hardware investigation must align this predecessor's
initial phase and accepted transfers, including busy/nasty release.
The current evidence does not justify changing blitter arbitration,
discarding pending D output, or assigning a title-specific wait.

Qualification of the CPU correction includes the Release production
solution build with the local package override (zero warnings/errors),
separate engine diagnostics (**1,737 passes, seven optional skips**),
and the focused CPU suite (**1,055 passes, two optional skips**, including
the fifteen new regressions). The CPU tests use .NET 11; the local
package and native consumer use .NET 10. The full CPU suite was stopped
during unrelated MC68040 fault matrices and is **not a complete PASS**.
The optional skips remain unavailable coverage. No host-throughput
qualification or new 30,000-field acceptance is claimed for this candidate.

## Audio and validation boundary

The native observer produces **28,844,696 stereo sample frames**
(600.931167 seconds), with nonzero PCM in all 28,694 fields from 1,307
through 30,000. Continuous audio is retained separately from the sampled
runner PCM.

The full non-warp WinUAE recording uses 48 kHz stereo, filtering off and
nearest-sample output. Nineteen eight-second windows, beginning at 35
seconds and spaced 30 seconds apart, align to the native PCM with a
56.917–57.000 ms offset in each channel. These are **stored-file timeline
offsets**, including the recording start, not a calibrated hardware cue
delay. There is no accumulating offset across the sampled soundtrack.
Normalized correlations range from 0.885082 to 0.998922 on the left
(median 0.995114), and 0.553629 to 0.994335 on the right (median 0.921612).
The native engine integrates DAC area over each output sample; this
reference uses nearest sampling. Waveform differences remain, and these
checks do not qualify bit-exact PCM, individual Paula transfers or analog
output. Both full recordings and the FFT-based comparison are retained.

The baseline production solution builds in Release with zero warnings and errors.
The engine diagnostic project builds to separate outputs and reports
**1,737 passes, seven optional skips, zero failures**. The skips remain
unavailable coverage. The isolated build reuses the repository's existing
local package cache for the pinned filesystem-service development package;
no package is republished or replaced.

The first follow-up changes documentation only; those production suites
were not rerun at that stage. Its retained-evidence verifier rechecks the control match counts
and confirms that the three bounded native trace runs retain the baseline
terminal raster hash, cycle and PC at fields 4,917, 16,225 and 16,280.

No new chipset correction is confirmed by this investigation. The shared
CPU correction above remains an unpublished development candidate. Full
pixel parity, coincident CPU/DMA phases and physical A500 timing remain
open. The engine's existing [accuracy limitations](ISSUES.md) and
[performance protocols](PERFORMANCE.md) remain in force.

## Local evidence

The retained evidence root is
`artifacts/demo-accuracy/planet-rocklobster/`. It contains input hashes,
build/test logs, runner captures, per-field RGB hashes and reduced images,
continuous native PCM, reference configurations, Lua scripts, reference
screenshots and comparison scripts/results. ROMs and demo media are not
committed. Temporary build outputs can be removed after recording their
binary hashes; the qualified input identity and replay evidence should
remain available for the residual investigation.

Follow-up evidence adds `focus-reference/`, `focus-native2/`,
`voxel-fade-control-{1,2}/`, `polygon-sync-control/`,
`fractal-ram-control/`, `flight-collision-reference/`,
`flight-native-writes.csv`, `flight-native-grants.csv`,
`voxel-writes-comparison.txt`, the comparison scripts and their JSON
results. `verify-follow-up.py` produces `follow-up-proof.json` with the
match counts, trace-retention checks and key evidence SHA-256 hashes.
The diagnostic logger is retained as `rock-trace-source.patch`
plus `LightweightA500Machine.RockTrace.cs.txt`, and removed from the
source worktree before committing this report. Native diagnostic traces
retain the original terminal-cycle results; no production tracing,
golden replacement, timing workaround or CopperScreen package-pin change
is committed.

The CPU/blitter deep dive adds `fractal-aligned-bus-reference/`,
`fractal-preceding-blit-reference/`, the `fractal-fixed-*` and
`fractal-target-*` captures/traces, local development package, filtered
CPU/engine/build logs, bus comparison scripts, and
`verify-fractal-deep-dive.py`. Its `fractal-deep-dive-proof.json` checks
673 raster retentions, 181-transfer sequence agreement, collision order,
the 112-image controls and predecessor spans, with evidence hashes.
Temporary tracing and local package-lock changes are removed before
committing this report; no CPU sibling project reference is introduced.
