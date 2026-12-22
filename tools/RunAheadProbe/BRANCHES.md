# Phase 17 · How many futures can the host use?

**Keep this offline.** Waiting for confirmation prevented incorrect
selections on this workload. A wider plan covered more possible inputs,
but a candidate only helped when its picture was already ready.

## Results on 2026-12-21

The same input histories gave identical forecast counts on both standards.
Each cell below counts targets out of 640. Coverage is a property of the
plan, independent of CPU speed.

| Policy | First correct, regular | Covered, regular | First correct, changed | Covered, changed |
|---|---:|---:|---:|---:|
| Single | 600 | 600 | 600 | 600 |
| Dual | 600 | 620 | 600 | 620 |
| Quad | 600 | 640 | 600 | 640 |
| Adaptive | 630 | 635 | 607 | 626 |

Across all 16 runs, 10,240 selected pictures matched uninterrupted replay.
The confirmed worker and owner checkpoints matched the reference in every
run. Both 12-field forced-stall controls passed for all policy/trace pairs.
The independent CSV checker reproduced the plans, ranks and counts and
rejected corrupt selections.

### Host timing — INVALID / RERUN

The first attempt lost workload classification during preflight. The
second recorded competing builds, tests and other benchmarks. The table
preserves the observed ready matches with lower-ranked matches in
parentheses. Do not rank throughput or infer latency savings from these
numbers. For example, the NTSC regular Dual owner missed all 640 deadlines.

| Policy | NTSC regular | NTSC changed | PAL regular | PAL changed |
|---|---:|---:|---:|---:|
| Single | 49 (0) | 516 (0) | 570 (0) | 584 (0) |
| Dual | 3 (0) | 234 (0) | 598 (16) | 581 (7) |
| Quad | 75 (0) | 240 (0) | 473 (5) | 556 (4) |
| Adaptive | 241 (0) | 254 (0) | 401 (0) | 565 (3) |

The isolated Windows Release build used engine revision
`e93b5598ffe693abd703cbac39fc86bd8e828f78` with unrelated in-progress
AGA and ECS edits excluded. The Ryzen 5 5600X ran the owner on LP 2 and
worker on LP 4 at Normal priority. The two frozen 260-field host recording
hashes matched. The next comparison needs quiet monitored repetitions
before choosing a width. These results cover two digital controls only.

## Design

This standalone experiment uses CopperPlay's bounded action expansion,
ordered candidates and reuse of a matching trial. The implementation has
no CopperPlay source or package dependency. The host gives all policies
the same two logical processors, one for ordinary emulation and one for
ranked trials. Extra candidates share the worker in rank order. This
measures the cost of spending a fixed CPU budget on wider prediction.

## Repeat

Follow the [Windows setup](README.md#repeat-on-windows) through the Release
build, then run these commands with fresh output paths.

```powershell
./tools/RunAheadProbe/measure.ps1 -Branches -OutputDirectory "$work/branches" -OwnerCpu 2 -WorkerCpu 4 -Samples 640
python tools/RunAheadProbe/summarize.py "$work/branches" > "$work/branches.csv"
dotnet tools/RunAheadProbe/bin/Release/net10.0/RunAheadProbe.dll --branches-stall ntsc 12 "$work/stall.json"
```

The wrapper records host status and rejects contaminated timing. The
standalone `--branches` and `--branches-stall` modes have no host telemetry.
The stall control blocks the worker for the first three measured inputs.
All eight runs must fall back while blocked.

## CopperScreen.RunAhead/5

Each trace has 16 warmup iterations and 640 measured target fields
(indices 17 through 656). The regular trace repeats mouse and joystick
fire presses every 64 fields. The changed trace shifts both phases and
durations starting at index 320. The second trace reverses policy order.
Short tests ending before the change exercise identical input histories.

| Policy | Ordered candidates |
|---|---|
| Single | Hold both button levels. |
| Dual | Hold, then toggle joystick fire. |
| Quad | Hold, toggle fire, toggle mouse, toggle both. |
| Adaptive | Rank the learned duration forecast first, then hold, toggle the most recently changed control and fill from Quad without duplicates. Try four candidates for the first three fields after a change, three until twelve fields, then two. |

Only the two buttons vary. Quad exhausts that space. The traces have no
simultaneous edges, so a fourth choice ranked last cannot add coverage
on these inputs. The learned predictor sees only confirmed history.

The worker checkpoints the confirmed state, executes the first candidate
in place and restores each additional candidate from the checkpoint into
a separately seeded machine. Each completed picture must have the expected
button markers. At the next sampling instant the owner freezes the ready
prefix, reads actual input and copies a matching picture if present.
Otherwise it copies the ordinary picture after executing the field. The
worker may reuse a late result internally but cannot change that selection.
Obsolete candidates are abandoned between trials. A complete miss requires
restoring the primary if it speculated, then replaying the actual input.

The owner executes every field on its original integer cycle clock, even
on a hit. It never waits for the worker during selection. Both machines
check cycles, field counts, PC, SR, pixels and PCM against uninterrupted
execution at confirmation. Selected pictures must match the reference and
both final checkpoints must match byte for byte. Only ordinary audio is
authoritative. The experiment has no live output.

## Reading the results

- **TopCorrect** counts correct first guesses. **Covered** counts actual
  inputs anywhere in the plan even if the worker never got that far.
- **Hits** counts confirmed pictures already available at input sampling.
  **AlternateHits** counts the subset supplied by lower-ranked candidates.
  **Available** and **Built** count pictures across all ranks.
- **InputToPictureMs** measures sampling through the native picture copy.
  It excludes capture, display, networking and physical input delay.
  **OwnerMs** ends when ordinary execution completes. **OwnerLate** includes
  start slip against the absolute field schedule. Spin pacing, validation
  and GC affect these measurements.
- **SwitchMs** covers worker confirmation including any replay.
  **RestoreMs** sums all candidate and recovery restores for the target.
  **WorkerBytes** sums thread-local allocation deltas during scenario
  generation, including confirmation of the preceding field and diagnostic
  work. It excludes initial machine creation and retained memory.
  **CpuCorePercent** is process CPU time divided by wall time over the
  measured window, including spin time. One fully busy core is 100%.
