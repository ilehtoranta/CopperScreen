# Phase 18 · Physical-core scaling

The offline comparison keeps the [Phase 17 scenario planner](BRANCHES.md)
and its confirmed-input selection rule. It varies the number of workers
for an identical candidate plan. The owner executes every ordinary field,
including on hits. No predicted input reaches the owner and no output is
published to a device, stream or live session.

## Results on 2026-12-21

**Timing status is INVALID / RERUN.** A concurrent CopperPlay Longplay
benchmark was present during preflight and measurement. The counts below
describe the recorded choices. They cannot establish a speedup, a preferred
worker count or a reduction in live latency.

Each row combines the regular and changed traces for 1,280 selections.
Ready matches include alternates. Overlap counts targets with overlapping
first-candidate intervals. Allocation is decimal MB per target across
workers, including verification and recovery. It excludes retained memory.

| Mode | Policy | Workers | Ready matches | Alternates | Owner late | Overlap | MB/target |
|---|---|---:|---:|---:|---:|---:|---:|
| NTSC | Quad | 1 | 750 | 0 | 0 | 0 | 4.74 |
| NTSC | Quad | 2 | 734 | 12 | 0 | 316 | 9.92 |
| NTSC | Quad | 4 | 1,082 | 42 | 0 | 717 | 10.95 |
| NTSC | Adaptive | 1 | 790 | 0 | 0 | 0 | 4.70 |
| NTSC | Adaptive | 2 | 879 | 6 | 1 | 268 | 7.67 |
| NTSC | Adaptive | 4 | 1,151 | 13 | 0 | 501 | 7.56 |
| PAL | Quad | 1 | 1,141 | 6 | 0 | 0 | 8.64 |
| PAL | Quad | 2 | 1,221 | 53 | 0 | 105 | 16.60 |
| PAL | Quad | 4 | 1,192 | 50 | 0 | 1,121 | 19.49 |
| PAL | Adaptive | 1 | 1,228 | 9 | 0 | 0 | 8.65 |
| PAL | Adaptive | 2 | 1,232 | 22 | 0 | 48 | 12.88 |
| PAL | Adaptive | 4 | 1,233 | 22 | 0 | 768 | 13.47 |

All 15,360 selections matched uninterrupted execution. The owner and
every worker reproduced the [prior final checkpoints](PERSISTENT.md#replay-checks).
The one-, two- and four-worker cases reached peak interval overlap of
one, two and four respectively. In 1,601 cases the ready mask contained
a later candidate without an earlier one. No selection relied on a ready
count alone. The extra workers also had to restore more private machines.
Rerun the same cases without competing jobs before choosing a configuration.

The Windows Ryzen 5 5600X used LP 2 for the owner and LPs 4, 6, 8 and 10
for workers, each on a distinct physical core at Normal priority. The
isolated Release build used engine revision
`e93b5598ffe693abd703cbac39fc86bd8e828f78` with Copper68k 1.5.37 and
excluded unrelated AGA and ECS edits in progress. Both frozen 260-field
host recordings matched. The wrapper rejected SMT siblings. Separate
12-field stall controls passed for both standards, the two-worker pool
and the Phase 17 serial path. The independent verifier rejected altered
publication masks, selections and restore totals.

## Repeat

Follow the [Windows setup](README.md#repeat-on-windows) through the locked
Release build. Choose unused output paths. List the topology before picking
logical processor IDs. The example uses five physical cores of the measured
Ryzen host. The owner always has a dedicated core.

```powershell
Import-Module ./scripts/qualification/CopperScreen.Qualification.psm1
Get-CopperScreenQualificationTopology | Format-Table Cpu,Core,Group,Efficiency
./tools/RunAheadProbe/measure.ps1 -OutputDirectory "$work/parallel" -OwnerCpu 2 -ParallelCpus 4,6,8,10 -Samples 640
python tools/RunAheadProbe/summarize.py "$work/parallel" > "$work/parallel.csv"
```

For a three-core host use two worker IDs, for example `-ParallelCpus 4,6`.
That compares one and two workers only. The wrapper requires a homogeneous
single processor group and rejects duplicate cores, including SMT siblings.
The native probe checks physical topology independently, pins each execution
thread and checks placement at field boundaries. Standalone fault controls
have no host telemetry. The following test blocks every worker for the first
three measured targets and checks ordinary fallback.

```powershell
dotnet tools/RunAheadProbe/bin/Release/net10.0/RunAheadProbe.dll --parallel-stall ntsc 12 "$work/stall.json" 2 '4,6,8,10'
python tools/RunAheadProbe/test_parallel.py
```

## CopperScreen.RunAhead/6

Each video standard runs Quad and Adaptive on regular and changed input
traces. Quad always plans all four button combinations. Adaptive uses
two to four ranked candidates. With four worker CPUs each policy runs
with one, two and four workers. The changed trace reverses case order.
The two traces diverge at field 320. Each case warms up for 16 fields
and measures targets 17 through 656 at the default comparison length
of 640. Use that explicit length for comparisons with Phase 17.

Rank k belongs to worker k modulo the worker count. With two workers the
first executes ranks 0 and 2, the second ranks 1 and 3. A worker owns its
machines and private checkpoint throughout. It can adopt a matching
candidate even if it missed the presentation deadline. Otherwise it restores
its own checkpoint if necessary and executes the confirmed input. All workers
advance the confirmed history even when assigned no candidate. Parallelism
therefore duplicates some confirmation, save and recovery work.

Each target has an atomic bit mask. A worker publishes its bit after the
native picture copy and marker check. The owner reads the mask once before
sampling input and copies only a matching ready rank. Otherwise it copies
the ordinary picture. The next input is released to workers only after any
selected prediction has been copied. Workers may retire obsolete guesses
but cannot skip confirmed guest execution. All confirmed states are checked
for cycle, field count, PC, SR, raw pixels and stereo PCM. Each selected
picture is hashed against the uninterrupted reference. The owner and every
worker must match its final serialized checkpoint byte for byte.

## Reading the evidence

- `ReadyMask` is the frozen selection set. `BuiltMask` also includes late
  completions. `NonPrefix` counts target sets that could not be represented
  as a ready prefix. `AllReady` counts complete plans. `AlternateHits` is
  the subset of hits supplied by ranks above zero.
- `ConcurrentTargets` counts targets with overlapping first-candidate
  execution intervals on at least two workers. `PeakOverlap` is the highest
  such concurrency. Timestamps bracket input submission and field execution.
  Overlap is elapsed time and can include preemption.
- `InputToPictureMs` ends at the native copy. `OwnerLate` includes start slip.
  `SwitchMs` is the maximum worker confirmation time per target. Restore
  times and allocation deltas sum across workers. `CheckpointBytes` measures
  managed allocation during saves. `CpuCorePercent` includes spin pacing,
  verification and runtime threads. One busy core is 100%.
- The process affinity covers the same owner and worker pool in every
  configuration. Host monitoring checks aggregate external load across
  that pool, the busiest sibling and the package. Check `host.json` before
  interpreting speed. Any policy violation invalidates the entire series.
  The CSV verifier checks physical-core uniqueness, assignments, rank
  availability, selection, restores and totals. No historical throughput
  qualification or end-to-end input latency is implied.
