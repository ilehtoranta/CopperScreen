# Planet Rocklobster polygon timing, 2026-12-04

The polygon discrepancy exposes a shared MC68000 `MOVE.W` timing defect.
The corrected development CPU reproduces both previously unmatched polygon
reference images without changing the guest, engine timing or page counter.
Dense polygon matching improves from **22/381 to 370/381**. Eleven images
remain unmatched; this is not complete polygon or physical A500 qualification.

The [CPU correction](https://github.com/ilehtoranta/CopperMod/commit/883ecadd07da78f28b9a55196ca285fffebe9958)
was investigated as **1.5.27-dev.indexed-word.1**, based on published 1.5.26.
It is now published as **Copper68k 1.5.27**, and CopperScreen pins that revision.
The [release validation](COPPER68K_1_5_27_RELEASE_2026-12-04.md) records the
public-package checks and replay; the investigation below retains its original
development-package identities.

## First divergence

The earlier description, "paging differs by one interrupt," describes a
symptom rather than the first divergence. The loaded executable on the supplied
ADF uses `$C24898` as its sync counter, `$C10E5E` as its motion-enable flag,
and `$C10D54` onward as its rotation/translation parameters.

Both implementations first clear sync after polygon IRQ ordinal **109**,
then initially page every two IRQs. Native enables motion before IRQ 108;
the reference enables it after IRQ 108. Native consequently starts advancing
angles at IRQ 108, while the reference starts at IRQ 109. The first main-loop
rotation read occurs after ordinal 107 versus 108. Initial motion values are
ten on both sides. The persistent angle difference precedes later paging.

Before enabling motion at `$C1096E`, the executable initializes a 128 by 256
entry jump table. Its loop includes `$C10C38: MOVE.W (A3,D5.W),(A2,D7.W)`.
Progress snapshots show native gaining time through this loop and finishing
on the other side of IRQ 108. The author's source differs from this executable;
addresses and ordering here come from the loaded ADF code.

## CPU expectation and correction

[Motorola MC68000UM table 8-2](https://datasheets.chipdb.org/Motorola/68000/MC68000UM.9.pdf#page=118)
specifies 24 clocks, four reads and one write for indexed-to-indexed `MOVE.W`.
The [WinUAE CE000 implementation](https://github.com/tonioni/WinUAE/blob/master/cpuemu_13.cpp)
places two destination-index calculation clocks after the source data read
and before the next extension replacement fetch.

Native omitted that phase. In the bounded loop trace, the gap from source
data read to next fetch is four CPU clocks natively, versus six or eight
in the reference after bus alignment/contention. Screenshot fields and beam
labels are not used to equate guest states.

The isolated regression distinguishes phase placement from nominal totals.
Without a wait, the old core reports 24 elapsed clocks, hiding the misplaced
phase behind its instruction floor. With 20 extra source DTACK clocks, it
reports 42 instead of 44. All six initial cases fail before the correction
and pass afterward. Expanded coverage passes 30 cases: five memory source
addressing modes, three interpreter dispatch paths, and ordinary/waited reads.
It checks transfer order, index phase, elapsed cycles, memory, registers and flags.

The shared MOVE destination helper now explicitly retains the word-sized
destination calculation phase. There is no demo-specific delay, altered IRQ
sample, page-counter repair, golden replacement or CPU sibling source reference
in CopperScreen. No physical MC68000 measurement was made.

## Replay and controls

Inputs and raster normalization match the
[original investigation](https://github.com/ilehtoranta/CopperScreen/blob/9c8788039bb1be9c0f427586abcab35d3d8f923c/docs/engine/PLANET_ROCKLOBSTER_2026-12-04.md).
The frozen `30d9920e` production engine DLL remains unchanged, SHA-256
`34617B8FB56711DF8B9E4D0BD91BF9E5079CE48CBD7194E60A2D88A358060CD5`.
Source `0b595400` changes dependency pins relative to that baseline without
changing hardware implementation. The candidate is consumed from its local
NuGet package; no sibling CPU source is referenced.

| Replay | Exact polygon images, reference 13,670–14,050 |
| --- | ---: |
| Published CPU 1.5.24 | 22/381 |
| Published CPU 1.5.26 | 22/381 |
| 1.5.26 diagnostic motion-only control | 370/381 |
| Corrected CPU, unmodified guest | 370/381 |

The motion-only control clears the guest motion-enable flag before IRQ 108
and restores it afterward. It leaves sync and elapsed cycles alone. The fixed
CPU reaches the same image set through normal execution. Reference labels
13,750 and 14,000 exactly match candidate native fields 13,747 and 13,997.
Screenshot delivery offsets are not measured hardware latency. An additional
observational reference retains all 381 images in this window. Read-watch
values in WinUAE's log are zero by design; guest values come from RAM snapshots
and native bus data, not those read-watch placeholders.

The corrected CPU completes **30,000 fields** at cycle **4,262,879,720**,
PC `$C0E924`, with no unsupported feature or CPU halt, reaching the looping
ending. The terminal cycle and PC agree with the published-1.5.26 replay.
Across the full sequence, **119/120** settled standard reference screenshots
have an exact native raster, versus 116/120 in the original 1.5.24 baseline.
Only the voxel fade at label 5,000 remains unmatched among standard captures.

The earlier fractal window also becomes **68/68** exact images (reference
16,243–16,310), including label 16,250. This is a replay observation; corrected
coincident CPU/blitter bus phases were not separately qualified here.
The eleven residual dense polygon labels are 13,879, 13,883, 13,887, 13,967,
13,969, 13,976, 13,978, 14,029, 14,031, 14,033 and 14,038. Their nearest
candidate images differ by only 2–766 pixels, within narrow row ranges, rather
than the earlier persistent rotation phase. A corrected diagnostic replay
agrees with the reference's IRQ ordinal at all **1,500 parameter reads** in
250 object-transform calls. Across 29 paired RAM snapshots around the first
residuals, the displayed 48 KiB page is byte-identical, including the two-pixel
case. This separates these residuals from persistent geometry/angle errors;
transfers during raster generation and reference capture phase remain possible
causes. The responsible phase is not established, so no additional timing
adjustment is justified. The [2026-12-05 raster follow-up](PLANET_ROCKLOBSTER_RASTER_2026-12-05.md)
subsequently reproduces every residual pixel through measured CPU palette-write
timing and traces the remaining question to earlier execution phase differences.
Later busy-frame/page overruns also remain open.

## Validation and retained evidence

The 30 focused CPU cases pass. The full CPU suite reports **7,226 passes,
109 optional skips, zero failures** in `polygon-cpu-full.log`. Optional skips
remain unavailable coverage. The candidate builds and packs for net10.0 and net11.0.
Candidate engine diagnostics report **1,737 passes, seven optional skips,
zero failures**, with separate outputs. The production solution builds in
Release with **zero warnings/errors** using its published CPU 1.5.25 pin.
The candidate full desktop solution also builds with **zero warnings/errors**.
An initial NU1102 restore failure for the existing filesystem-service development
dependency clears with explicit package sources and a fresh cache, reusing the
same cached package payload. No dependency range or host package was changed.
These runs are not throughput or steady-state allocation acceptance measurements.

The original evidence used `artifacts/demo-accuracy/planet-rocklobster/`:
`polygon-*-events.csv`, state snapshots, initialization and bus reference
logs/configurations, `polygon-bus-analysis.json`, the motion-only control,
local candidate package, `polygon-candidate-native/`, comparison JSON,
`polygon-residual-*` captures, `polygon-fixed-angle-analysis.json`,
regression/build/test logs, and `polygon-proof.json` with identity checks and
evidence hashes. Diagnostic source is archived as `polygon-diagnostic.patch`
and `LightweightA500Machine.PolygonTrace.cs.txt`, then removed from the source
worktree together with temporary package-lock changes. ROM/media and local
build artifacts are not committed. Unrelated worktrees and edits are preserved.
The original files are now retained in the verified, deduplicated local capsule
`artifacts/demo-accuracy/planet-rocklobster-retained/evidence-before-1.5.27.zip`.
Its manifest preserves these relative paths and SHA-256 identities; the adjacent
`extract_evidence.py` verifies extracted payloads. Publication evidence is retained
separately in `planet-rocklobster-retained/publication-1.5.27/`. Obsolete build
and restore caches are purged after scoped MSBuild cleanup. Nonrecursive,
hash-verified file removal preserves the retained evidence; task worktrees use
Git's worktree removal.
