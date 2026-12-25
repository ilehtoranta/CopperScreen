# Phase 19 · Parallel run-ahead allocation and recovery

## Desktop preview

The [desktop Run-ahead setting](../../docs/ONBOARDING.md#everyday-controls-and-storage)
uses a synchronous video preview on the execution owner. Only the reserved
display buffer receives predicted pixels. Audio, recordings and save slots
follow the live machine. A missed field, command, machine change or automatic
fire release invalidates reuse. Between changes the owner advances the
previous preview by one field. With input every field the two-field option
can still cost two extra field executions.

The desktop owner can start one two-field preview rebuild when an input
arrives during a full audio period. It holds the field until the sink has
room. The queue retains its usual depth. This applies only while run-ahead
is active with a running audio clock, a refill signal and more than two
audio slots. Subsequent input after preparation starts applies to the next
field. Rebuilding the preview copies RAM and both native video buffers
directly into the scratch machine. The normal save format stays unchanged.

### Lotus Turbo Challenge 2 with continuous steering · 25 December 2026

With fire held and steering alternating every field, two-field run-ahead
used 89.4% of a logical CPU at `3296bc3`, down from 94.2% at `d91b3e3`.
The three trials ranged from 93.0% to 95.0% before and 88.4% to 90.4%
after. Headroom remains limited.

| Lead | CPU before | CPU after | CPU ms per field before → after | Fields/s after | Median / p95 response after (ms) |
|---|---:|---:|---:|---:|---:|
| Off | 31.6% | 29.9% | 6.34 → 6.01 | 49.80 | 169.8 / 219.7 |
| 1 field | 64.5% | 62.2% | 12.96 → 12.50 | 49.79 | 152.0 / 190.0 |
| 2 fields | 94.2% | 89.4% | 18.88 → 17.90 | 49.92 | 135.7 / 170.1 |

Lotus read JOY1DAT once per emulated field in this replay.
At two fields of lead each change required one live and two preview fields.
EventPipe pointed to device stepping and word reads. A separate counter
build found 95.6% of single-word CPU reads and writes in the fitted
slow-RAM range. Reads there now avoid peripheral decoding after the
normal bus grant. Each device reuses its reference for its deadline
check and step, with disk serial work kept out of the hot loop until due.
The order of hardware operations and the number of fields are unchanged.

The Windows x64 Ryzen 5 5600X ran at Normal priority on logical CPU 2
with WASAPI, the 512 + 512 KiB A500 configuration and host-load policy v2.
The `corpus-lotus2` replay resumed at field 11,521. CPU and throughput
use `ra-frequent-v5` with 80 warm-up and 240 measured fields per trial.
The three rotated trials per mode matched the baseline live, preview,
PCM and clock signatures. Allocation stayed near 56 KB per changed
field with run-ahead enabled.

Response uses a separate `ra-native-publish-v4` run with a change every
20 fields. All 90 responses per mode appeared on the expected field.
Times end at desktop publication, before GUI rendering or display.
Full-buffer replays in Lotus, Lemmings and Major Motion matched the
frozen build across 1,440 live fields and 1,422 previews, including
recovery after omitted presentations.

An extended run (`ra-wasapi-frequent-v1`) held fire and switched direction
every field for 2,400 measured fields per mode after 80 warm-up fields.
The diagnostic Release build recorded 2,320 WASAPI callbacks per mode
including startup, with zero underruns and zero missing sample values.
All three live histories matched. Timings use only complete runs with
valid telemetry. Competing jobs and a missing process identity caused
exclusions and reruns.

An unpaced control swapped only the engine DLL. Four two-trial blocks
ran in baseline, candidate, candidate, baseline order. Across 960 measured
publications per build, median owner-thread cycles for live plus preview
fell 4.9%, from 68.38 million to 65.04 million. The two preview fields
accounted for about two thirds of the work. Guest clocks and picture
and audio signatures matched the paced replay. These are local desktop
measurements, separate from historical engine throughput qualification.

### Changed input and audio pacing · 25 December 2026

At `2ce2deb` the Lemmings two-field median fell from 25.1 to 14.4 ms
and p95 fell from 35.0 to 20.3 ms. In both builds every mouse change
answered in the first published picture. Previously the owner waited for
audio demand before rebuilding the preview, adding a field of host work to
the input interval. The median publication gap after the response grew
from 14.9 to 25.8 ms. The two gaps together stayed near 40 ms.

Each column lists **Off / 1 field / 2 fields**. Latency uses input every
20 fields. CPU uses a change every field and reports the percentage of
one logical processor. The control for frequent input is `8baedf3`, with
the same runtime sources as `7d98b86`.

| Game | Median latency (ms) | Frequent CPU before (%) | Frequent CPU after (%) |
|---|---|---|---|
| Lemmings | 40.1 / 20.3 / 14.4 | 26.1 / 52.8 / 74.6 | 25.8 / 51.6 / 74.0 |
| Lotus Turbo Challenge 2 | 169.8 / 154.2 / 135.8 | 34.0 / 65.9 / 94.4 | 32.5 / 65.2 / 93.1 |
| Major Motion | 130.0 / 120.2 / 99.6 | 26.6 / 53.3 / 74.2 | 25.1 / 50.8 / 75.6 |

The new timing runs kept the Windows host, pinned placement, game states,
WASAPI demand and host-load policy below. The isolated-input rerun
(`ra-native-publish-v4`) started a fresh process for each rotated round.
The three longer Lotus audio checks (`ra-wasapi-extended-v4`) ran separately.
Frequent input (`ra-frequent-v5`) used 80 warm-up and 240 measured fields
per trial, with three trials per mode, game and build. Changed controls
every field require full preview execution. The copy and validation changes
saved 11,520 managed bytes per input field. CPU differences were small
relative to run variation. Major Motion two-field CPU rose 1.4 points.
Two-field Lotus had little headroom under continuous steering.

A separate paired diagnostic measured just the restore operation, using
the same state-port checks in both cases. Both previews ran two complete
fields, alternating which ran first. Median host thread cycles for restore
fell by 38–42%. All 720 pairs produced the same picture. Whole-process
results include executing every emulated field.

All 810 isolated inputs retained their original response field or lack of
response. The 54 frequent-input trials matched live cycle counts, picture
and PCM signatures and corresponding previews. No accepted trial reported
an underrun. The extended Lotus tests had no shortages in 7,017 WASAPI
callbacks. We excluded and reran attempts with competing work, excessive
load, unavailable audio or incomplete telemetry. The fixed input phase
leaves time for early preparation. Input arriving after preparation starts
affects the next field.

### Previous desktop comparison · 25 December 2026

The `ra-native-publish-v1` development runs compare the initial desktop
implementation (`31178cd`) with preview reuse (`7d98b86`). Each row lists
**Off / 1 field / 2 fields**. CPU is mean process time as a percentage of one
logical processor. Latency is median input-to-picture publication in ms.

| Game | CPU before (%) | CPU after (%) | Latency after (ms) | Visible responses per mode |
|---|---|---|---|---|
| Lemmings | 26.3 / 53.0 / 76.5 | 26.2 / 48.7 / 48.3 | 40.0 / 20.5 / 25.1 | 90 of 90 |
| Lotus Turbo Challenge 2 | 32.7 / 66.5 / 96.0 | 32.9 / 63.2 / 65.2 | 169.8 / 152.5 / 136.5 | 90 of 90 |
| Major Motion | 26.5 / 53.5 / 76.3 | 26.0 / 51.3 / 51.7 | 130.1 / 120.3 / 99.6 | 45 of 90 |

The Release runtime used Windows x64, Ryzen 5 5600X logical CPU 2 at Normal
priority, PAL OCS 68000, Kickstart 1.3, 512 KiB each of Chip and Slow RAM,
read-only floppies and 48 kHz WASAPI. Each game used three rotated rounds
of all modes with 100 warm-up and 600 measured fields per trial. Input
arrived immediately after publication every 20 fields. Each response was
the first visible difference within 12 fields from a replay holding the
previous input. Major Motion sometimes ignores steering during recovery.
Unanswered inputs are excluded from latency. All response field indices
and live picture, audio and cycle checks matched the reference.

Two fields saved 32–37% CPU relative to the original two-field mode.
Lemmings two-field median latency rose from 19.8 to 25.1 ms. One field
was faster there. In the two driving games, two fields gave the quickest
median response. Default to Off and measure with the intended input rate.

A separate comparison with rapid and held controls, timed fire and skipped
presentations matched all 1,440 live fields and 1,422 requested previews
against the original implementation. No production trial reported audio
starvation. The longer Lotus check covered 2,500 fields per mode.
Across 7,017 WASAPI callbacks it recorded zero underruns and no missing
samples.

We excluded and repeated one Lemmings series after incomplete host
telemetry and one audio preflight after a competing build or test.

This protocol uses host-load policy v2 on a homogeneous CPU. It measures
the desktop runtime without the window or physical input and display path.
It provides no engine throughput qualification. The results below cover
the separate parallel experiments.

## Parallel probe

This standalone Release probe measures the cost of making a disposable machine
from a field-boundary checkpoint. It never publishes predicted video or audio.
It is outside the solution and adds no dependency, callback or polling to the
desktop session or Lightweight. No Sunshine server, client or display is needed.
See [allocation and recovery](ECONOMY.md), [physical-core scaling](PARALLEL.md),
[four-policy benchmark](BRANCHES.md),
[transition results](TRANSITIONS.md), [Phase 16 results](PACED.md),
[Phase 15 results](PERSISTENT.md) and
the [Phase 14 baseline](RESULTS.md).

For Phase 19 use the [Windows setup](#repeat-on-windows) through the Release
build, then follow the [allocation comparison instructions](ECONOMY.md#repeat).
For Phase 18 use the same setup through the Release
build, then follow the [parallel comparison instructions](PARALLEL.md#repeat).
The one-worker control runs in the same process as the parallel cases.

## Comparing single, dual, quad and adaptive prediction

Use the Windows setup below with `-Branches` in place of `-Compare` and a
fresh output directory. Run the same CSV command on the new directory.
The [scenario protocol](BRANCHES.md) selects only after actual input
arrives. The existing transition experiment chooses before confirmation.
Keep their CSVs separate.

## CopperPlay integration audit

The audit used the in-progress CopperScreen Mayhem checkout at
`6f67d3608ddda347b33d3da124579b0c6d057873` including local work on
`CopperPlay/EpisodeSearch.cs`. That file was untracked at inspection. The
development files are not a released package or a dependency of this probe.

| Inspected code | Reuse decision |
|---|---|
| `CopperPlay/BeamSearch.cs`, `EpisodeSearch.cs` | Keep deterministic action histories, bounded work and explicit cancellation as design constraints. The host supplies transitions. A search node is not a machine snapshot. No search tree, scoring or route planning belongs in a per-field presentation path. |
| `CopperScreen/LongplayTrial.cs`, `LongplayEpisodeTrials.cs` | Reuse the idea of a stopped origin, independent trials and replay checks. Longplay can spend many fields evaluating alternatives. A presentation worker has a single deadline and must abandon stale output. |
| `CopperScreen/CopperScreenLightweightSession.Longplay.cs`, `CopperScreenLemmingsLongplay.cs` | Reuse the private media boundary, write protection and independent seed pattern. Reject live directories, adaptive clocks, pending disk swaps and shared writable devices. |
| Mayhem's internal `SaveLongplayState` and storage candidates | These are engine changes specific to that checkout, including suppression of after-write commits. This checkout has no equivalent public noncommitting fork. Do not copy those internals or reference another source tree. |

In this repository [SaveState and CreateStateCandidate](../../CopperMod.Amiga.Lightweight/LightweightA500Machine.State.cs)
are persistence APIs. A save may run after-write actions. A restore validates
configuration and media, reconstructs devices and restores the CPU. Its
contract requires disposing one of the stopped pair before resuming the other.
The [wire format](../../CopperMod.Amiga.Lightweight/LightweightStatePort.cs)
includes Brotli and SHA-256. A restart candidate alone is not a clone.

The worker therefore owns a separately constructed seed with independently
mounted, write-protected DF0. It never calls into the owner machine. It uses
its own previous machine as the configuration and media source for each
replacement and disposes that machine before advancing. Checkpoint bytes
cross threads by immutable handoff. No RTC, hardfiles, host folders, clipboard,
desktop state, writable media, streaming or live input are involved.

## Repeat on Windows

Use PowerShell 7 and the repository SDK, a local native Kickstart 1.3 ROM,
and Python 3. Choose an unused directory and two logical processors on
different physical cores in a homogeneous single-group host. The example
uses the measured Ryzen system. Stop other measurement jobs before starting.

```powershell
$work = 'D:\Codex\run-ahead-01'
New-Item -ItemType Directory $work
$env:TEMP = $env:TMP = $work
$env:COPPERSCREEN_WOLF_ROM = 'D:\Media\Kickstart_1.3.rom'
$env:COPPERSCREEN_WOLF_ADF = "$work\stream.adf"
python packaging/wolf/measure/probe.py $env:COPPERSCREEN_WOLF_ADF
dotnet build tools/RunAheadProbe -c Release -p:RestoreLockedMode=true --disable-build-servers
./tools/RunAheadProbe/measure.ps1 -Compare -OutputDirectory "$work\run1" -OwnerCpu 2 -WorkerCpu 4 -Samples 640
python tools/RunAheadProbe/summarize.py "$work\run1" > "$work\summary.csv"
```

For a correctness check alone, run the following command after building.
Standalone times have no host telemetry. Use a fresh output name each time.

```powershell
dotnet tools/RunAheadProbe/bin/Release/net10.0/RunAheadProbe.dll --compare ntsc 640 "$work\check.json"
dotnet tools/RunAheadProbe/bin/Release/net10.0/RunAheadProbe.dll --compare-stall pal 192 "$work\blocked.json"
```

## Phase 17 comparison mode

`CopperScreen.RunAhead/4` runs the paced harness below twice per trace.
The regular trace uses the Phase 16 button sequence. The changed trace
shares the first 320 fields, then varies both start times and durations
of mouse and fire independently. Use 640 measured fields to cover both
parts. Short checks can end before the change. The regular trace runs
hold first and the changed trace runs adaptive first.

The [button predictor](ButtonPredictor.cs) receives one confirmed sample
at a time. For each button it ignores the initial incomplete span and learns
the lengths of down and up intervals. Two matching completed spans of the
same level enable a one-field prediction at that age. A new duration or
an overrun clears confidence for both levels of that button. Otherwise
the forecast holds the current state. Only the two digital controls on
the test disk are supported. Each run starts with empty history.

The owner publishes the forecast together with the confirmed input.
A correctly forecast edge can stay one field ahead. After any mismatch
the owner uses the ordinary picture immediately, including when a
forecast transition never happened. The worker restores only if it built
that wrong prediction. A separate serial pass supplies expected output
signatures for verification. The selection path sees no future buttons.

### Reading the comparison CSV

- `ForecastErrors` counts all wrong one-field guesses, even if the worker
  did not finish. `Incorrect` counts wrong pictures actually selected.
  `FalsePress` and `FalseRelease` count invented transitions in the forecast.
  `ErrorsAfterChange` starts with predictions targeting field 320.
- `Presented` is the guest field index. Its step from the previous selection
  is zero for a repeated field, one for normal progression and two for a
  skipped field. A repeated field can carry corrected pixels. These counts
  concern presentation only. Neither machine omits confirmed guest work.
- `Repeated`, `Skipped` and `EdgeRepeats` describe actual selections.
  `AllReadyRepeats` and `AllReadySkips` model the same correction rule
  assuming timely pictures on every field. They isolate transition effects
  from host scheduling and cannot establish throughput.
- The CSV tool independently reconstructs input levels, spans, forecasts,
  correction decisions, restores, field progression and paired final states.
  Use separate files per protocol. The wrapper retains all raw samples.

Use `-Paced` to repeat Phase 16 or omit both switches for Phase 15.

## Phase 16 paced mode

`CopperScreen.RunAhead/3` uses the signal disk and machine configuration
below. After boot, each iteration submits the current input and executes
exactly one ordinary field. Absolute presentation deadlines use the native
guest field period. The owner spins until the scheduled instant if early.
It takes the latest picture once by atomic buffer exchange. A button edge,
missing picture, old field tag or copy completed after the deadline
immediately selects the ordinary framebuffer. No worker wait or checkpoint
occurs on the owner's paced path. The probe verifies the selected pixels
after the decision. Confirmation of a wrong prediction cannot undo a picture
already selected. Only the owner supplies canonical audio.

The private worker reads a published prefix of the finite input recording.
It checkpoints its own confirmed machine before predicting held buttons,
trading a save per prediction for independence from the owner. It restores
only on a mismatch and executes every missed confirmed input in order.
It skips obsolete predictions while catching up. Three preallocated
pictures rotate between writer, mailbox and reader. Unread pictures can be
overwritten. The owner joins the worker only after the paced loop.
The final confirmation and byte comparison happen outside the sample window.

`--stall` with at least three samples withholds worker progress for the first
three measured decisions. The owner must use ordinary output throughout.
This standalone fault injection is excluded from monitored timings.
Omit `-Paced` or `--paced` to repeat Phase 15. Use separate CSVs per protocol.

The CSV counts stale tags observed by the reader, including on edges.
`SkippedPredictions` counts fields with no prediction built. `RecoveryFields`
counts fields from an edge to the next selected prediction before another
edge. A later wrong prediction still counts as a return to prediction.
Unfinished recoveries are excluded from percentiles and visible as
`Edges - Recovered`. `OwnerLate` includes start delay. `DecisionSlipMs` is
lateness relative to the scheduled presentation instant. Spin pacing and
signature checks consume CPU and can affect later samples. These are
offline selection costs without compositor, encoder or network.

## Phase 15 controls

`CopperScreen.RunAhead/2` uses fixed-clock interpreter A500 machines with
512 KiB chip and 512 KiB slow RAM, 908-pixel native output, OCS Denise,
8371 PAL or 8372A NTSC. The generated signal disk is hash-checked. Both
standards start from verified advancing markers and an input sequence with
mouse and joystick edges every 64 fields. The first 16 iterations of each
path are warmup. No later samples are removed. A high resolution monotonic
clock measures elapsed milliseconds. Allocated bytes are managed allocations
on the measuring thread, excluding native allocations and retained heap size.

The top-level samples repeat the Phase 14 controls before the persistent
trial. These paths run in a fixed order and share a process and heap.

| Report field | Scope |
|---|---|
| `Baseline` | Submit one input and execute one field without saving. |
| `Save`, `Bytes` | Save to a rewound, reused memory stream and record compressed size. |
| `Restore` | Create a fully populated candidate from that stream, including validation and construction. There is no separate public in-place restore. |
| `SerialClone` | Save through restore and disposal of the old machine. Includes the preceding two stages. |
| `Copy`, `OwnerCheckpoint` | Copy to an independent byte array. The latter includes save, copy and worker dispatch. |
| `OwnerField` | Owner checkpoint through completion of the owner's next field, concurrent with worker execution. |
| `WorkerRestore`, `WorkerFields`, `FrameCopy` | Replace the worker machine, execute two fields, then copy one native picture to reusable storage. |
| `BranchReadyMs`, `RoundTripMs` | From start of owner checkpoint to worker picture copy, and to owner observing both paths complete, respectively. The latter includes copying private verification PCM. |

At field N the primary advances to N+1. The worker must advance through
N+1 to N+2 to be one field ahead. Future inputs are supplied from the
reference sequence, so this measures cost under perfect prediction. No
input latency saving follows from this experiment. Budgets use the guest
video rate at the origin. Do not add overlapping metrics or their percentiles.
The owner waits only in this offline experiment so neither queue depth nor
dropped work can disguise completion cost.

The reference validates the counter, parity, flash and input markers. A
deliberately different mouse input must change the picture. Each serial,
owner and predicted output is checked against the corresponding uninterrupted
field for cycle, field count, PC, SR, raw pixels and stereo PCM. The three
final checkpoints must equal the reference byte for byte. Hashing and these
comparisons are outside timed regions. Failures prevent a success report.

## Persistent path

The worker starts from an owner checkpoint in warmup. At iteration i it
already holds the result of speculating on input i. If the confirmed input
matches, it advances just one field using the same button levels again.
On divergence the owner saves its state immediately before input i. The
worker replaces its private machine, executes i with the actual input and
predicts i+1. No input journal or periodic checkpoint is needed for this
one-field horizon. Only button levels are predicted. Mouse motion is zero.

In `Persistent.Samples`, `Restored` refers to the previous prediction and
`Rejected` to the new one. They occur on adjacent rows. `SaveCopy` includes
serialization and detachment. `Dispatch` and `OwnerField` are cumulative
from the input comparison. `BranchReadyMs` ends at the worker picture copy.
`CorrectAndReady` excludes incorrect pictures even if they arrived early.
Late results are counted and checked offline. The barrier means no backlog,
presentation fallback or wall-clock pacing is simulated.

An independent serial replay generates expected signatures for wrong
predictions using separate machines at each edge. Each must visibly differ
from the confirmed picture. The last prediction is confirmed or repaired
outside the measured rows before checking both final states byte for byte.
Use 17 samples to exercise terminal repair and multiples of 64 to measure
complete input periods. The CSV tool independently checks the edge schedule,
totals, costs and percentiles. It preserves the wrapper's timing status.

## Measurement limits

The Windows wrapper records binary hashes, topology, priority, power plan,
raw samples, per-interval telemetry and the series disposition. It uses
the repository's [host-load policy v2](../../docs/engine/PERFORMANCE.md#measurement-integrity-retained-from-policy-v2)
helpers with a separate two-core protocol. The process is limited to the
two CPUs and each execution thread checks its own pin. The sum of both
selected CPUs' load less probe CPU time conservatively bounds interference
on either. The maximum sibling load and aggregate external load are checked
separately. Start and exit intervals receive no CPU subtraction. Preflight
and each cooldown last at least ten seconds. A violation invalidates the
whole timing series. Check `host.json` even if both replay files exist.
These are development costs, not historical engine throughput or release
qualification. Never commit the ROM, ADF, binaries or machine checkpoints.
