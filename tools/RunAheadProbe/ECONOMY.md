# Phase 19 · Parallel run-ahead allocation and recovery

This standalone experiment compares Phase 18 Adaptive with Windowed on
the same input histories, reference machine, processor pool and verification
path. It retains the [confirmed-input selection rule](PARALLEL.md).
The desktop session and Lightweight have no dependency on this probe.

## Results on 2026-12-21

**Worker allocations fell 72.9% in both video standards** in the two-worker
accounting controls. Each policy completed every planned candidate across
two 640-target traces. Counts below are per standard. GB are cumulative
decimal gigabytes of managed allocation, not resident memory.

| Trace | Policy | Candidates | Inputs covered | Restores | Saves | Extra fields replayed | NTSC GB | PAL GB |
|---|---|---:|---:|---:|---:|---:|---:|---:|
| Regular | Adaptive | 1,840 | 635 | 1,205 | 1,280 | 0 | 8.59 | 9.01 |
| Regular | Windowed | 940 | 640 | 300 | 388 | 9 | 2.14 | 2.25 |
| Changed | Adaptive | 1,836 | 626 | 1,210 | 1,280 | 0 | 8.62 | 9.05 |
| Changed | Windowed | 988 | 635 | 353 | 436 | 44 | 2.52 | 2.64 |

Across both traces each standard required 653 restores instead of 2,415.
The first-ranked forecast was unchanged. Coverage increased by 14 targets
out of 1,280. No recovery replayed more than three earlier fields. A shorter
128-target control, ending before the rhythm change, reduced restores from
244 to 204 with both two and four workers. Its allocation reduction was
about 16.5%. Savings depend on how much history is available. Random inputs
or broad duration ranges can reduce or eliminate the advantage.

**Paced timing is INVALID / RERUN.** The monitored 640-target runs detected
competing builds and tests. Cancellation and scheduling affect the number
of candidates built, so the table uses the separate full-plan controls.
No faster per-restore time, real-time speedup or live latency gain is claimed.
The 10,240 paced selections and 5,120 long control selections all matched
uninterrupted execution. Every confirmed worker and owner reproduced the
[prior final hashes](PERSISTENT.md#replay-checks) on those runs.

The isolated Release build used engine revision
`e93b5598ffe693abd703cbac39fc86bd8e828f78` with Copper68k 1.5.37 and
excluded unrelated in-progress AGA and ECS edits. Frozen PAL and NTSC
260-field host recordings matched. The Ryzen 5 5600X ran the owner on
LP 2 and workers on LPs 4 and 6, adding LPs 8 and 10 for four-worker runs.

## What changed

The public persistence API reconstructs a machine on restore. In a fully
built plan, each candidate other than the confirmed one costs a restore.
If the plan misses, all candidates cost a restore. Phase 19 reduces the
number of losing candidates. The persistence format and the cost of an
individual machine reconstruction are unchanged.

- Both policies use the same learned top prediction. Windowed always
  includes holding the confirmed buttons. It tracks completed down and
  up intervals independently for mouse and fire, ignoring the partial
  starting interval. An alternative toggle is eligible within two fields
  of the observed duration range, or whenever that level has no history.
  Both toggles are eligible together when both windows are open. Ranks
  remain unique. An unexpected input outside the plan can reduce coverage
  and immediately uses ordinary output. No future input enters the planner.
- The primary worker saves at most four confirmed fields apart while
  speculating continuously with one assigned candidate. A miss restores
  that private checkpoint and replays zero to three intervening confirmed
  fields in order before applying the actual input. Each replay is checked
  against the uninterrupted reference. If that worker has another candidate
  to fork, it saves at the exact current boundary. Other workers always
  save at that boundary when speculating. An idle worker still processes
  every confirmed field. A gap of four or more fields requires a fresh save.
- The owner copies an already available matching picture or falls back to
  the ordinary field. It executes every field on its canonical cycle clock.
  All worker machines keep separate write-protected media and private
  checkpoints. Speculative audio never reaches a device.

## Repeat

Use the [Windows setup](README.md#repeat-on-windows) through the locked
Release build. Choose distinct physical cores using the [topology
instructions](PARALLEL.md#repeat). Use fresh paths for every series.

```powershell
./tools/RunAheadProbe/measure.ps1 -Economy -ParallelCpus 4,6,8,10 -OwnerCpu 2 -Samples 640 -OutputDirectory "$work/paced"
python tools/RunAheadProbe/summarize.py "$work/paced" > "$work/paced.csv"
```

The monitored experiment compares two and four workers. Supply two IDs
for two workers only. Each trace uses 16 warmup iterations and targets
17 through 656. The second trace changes timing at field 320 and reverses
case order. A shorter run may never reach the change.

For allocation accounting use the separate standalone control. It blocks
until every planned candidate has completed. Only this control waits.
Thus cancelled work cannot explain a reduction in restore counts. Every
case uses the same confirmed inputs, but candidate counts vary by policy.
Ignore time, deadline and CPU fields for this control.

```powershell
$dll = 'tools/RunAheadProbe/bin/Release/net10.0/RunAheadProbe.dll'
foreach ($standard in 'ntsc','pal') {
    dotnet $dll --economy-full $standard 640 "$work/full-$standard.json" 2 '4,6'
}
python tools/RunAheadProbe/summarize.py "$work/full-ntsc.json" "$work/full-pal.json" > "$work/full.csv"
dotnet $dll --economy-stall ntsc 12 "$work/stall.json" 2 '4,6,8,10'
python tools/RunAheadProbe/test_parallel.py
```

## Reading CopperScreen.RunAhead/7

The CSV verifier independently reconstructs input windows, plans, rank
selection and worker adoption. It checks checkpoint distances, replay counts,
restore bytes and full-plan completion. The monitored wrapper rejects the
blocking and forced-stall controls.

- `Planned` counts guesses. `Covered` counts targets for which a matching
  guess exists. `Hits` additionally requires readiness before input sampling.
  `FullPlanRestores` is planned guesses minus covered targets. It is an
  accounting projection in paced runs and exact in the blocking controls.
- `WorkerBytes` measures managed allocation on worker threads for target
  construction and confirmation, including verification and replay. Version
  7 charges confirmation to its own target, including the last one. Compare
  the paired rows within version 7. These deltas exclude startup, retained
  heap, native memory and owner allocations.
- `RestoreBytes` and `RestoreMsSum` cover candidate creation and disposal of
  its stopped predecessor. Summed worker durations can overlap. `Replayed`
  counts additional confirmed field executions after recovery. `MaxReplay`
  must not exceed three. `CheckpointBytes` counts allocations during saves,
  not the compressed snapshot length.
