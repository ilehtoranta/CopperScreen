# Phase 21 · Button prediction readiness

Follow the [Phase 20 setup](PHASE20.md#reproduce), using four logical
processors on separate physical cores in the app fragments. For example,
replace `--probe-cpus 2,4,6` with `--probe-cpus 2,4,6,8`. Regenerate the
fragments for both modes. Keep the three-processor layout to reproduce
the original dispatch schedule. The four-processor layout is opt-in and
requires the diagnostic desktop. Production builds omit both.

The fourth processor lets the two toggle workers alternate target fields.
After selecting the current picture, the owner publishes the actual input
batch to workers **before** running the field. This overlaps recovery with
ordinary emulation. The workers use the same hold and toggle windows as
before. An idle toggle worker executes a speculative hold to prepare for
its next turn. It never publishes that hold as a toggle. A wrong guess
restores a private checkpoint and replays the actual commands.

Workers compare their previous field signature against the owner on the
next dispatch. A ready picture also needs a matching parent signature,
field number and exact input batch. Only the owner produces audio. The
ordinary field always runs and its pixels must match any early selection.
The client checks that every worker has confirmed through the capture
end sample. The owner never waits for a worker on the presentation path.

Use `--prediction parallel` to measure the worker alone or `both` for
paired ordinary and parallel runs. Compare `alternate / edges` in
`summary.csv` for the fraction of actual transitions selected early.
`toggle_matches` sums correct toggle forecasts across both workers,
including late forecasts. Neither count measures display latency. Check
the decoded and sampled mouse responses, missing fields and hold duration
independently. The signal disk tests mouse presses and releases only.

## Live checks on 2026-12-21

The final build selected four of 32 transitions early (12.5%, reported as
`transition_ready_pct` per trial), compared with two of 32 in the historical
Phase 20 parallel runs. **Timing is INVALID / RERUN for performance claims.**
Concurrent builds and tests consumed substantial CPU time. No quiet retry
window was available. These are functional observations only.

| Trial | Toggle matches | Early / edges | Sampled median ms | Changes/s | Missing |
|---|---:|---:|---:|---:|---:|
| PAL, alternating before idle preparation | 9 | 7/16 | 82.67 | 44.472 | 197 |
| PAL, final | 7 | 2/16 | 82.71 | 45.111 | 173 |
| NTSC, final | 4 | 2/16 | 66.30 | 54.360 | 1 |

NTSC failed the 59.5 changes/s gate. PAL had no minimum rate. All three
recordings matched eight presses and all stereo cues with no reported
replay or picture mismatches. An initial NTSC attempt without a working
audio endpoint was excluded. The initial PAL result warrants a controlled
comparison of idle preparation before drawing conclusions about its value.

The rig used the Phase 20 32-second schedule plus four seconds of margins,
the same transport settings and frozen Lightweight revision e93b559.
Both native 260-field signal hashes matched Phase 20. No default setting
changed.
