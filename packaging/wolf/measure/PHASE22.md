# Phase 22 · PAL run-ahead on a 60 Hz desktop

The Phase 21 PAL trial selected eight of sixteen transitions early but
measured 82.78 ms median press latency and missed 165 fields in 36 seconds.
The old counter combined presses and releases. It could not show how many
of the eight measured presses actually got an early picture.

The diagnostic desktop now counts early primary presses separately.
For the four-core PAL probe using two audio slots, latest presentation
and 60 fps transport, the planner allows eight fields of variation around
observed button-up durations. Releases retain the two-field margin. The
planner learns from the guest input history and has no access to the
client's press schedule. A candidate still requires the correct parent,
target field and actual commands. The owner executes every field and
produces all PCM. The change affects neither the engine nor NTSC.

## Live comparison

Use the [Phase 21 rig](PHASE21.md) and rebuild the diagnostic desktop.
Alongside the ordinary a2-v0 fragments, generate a2-v1 fragments by
passing `--latest` instead of `--paced` to the second apps command in the
[setup](PHASE20.md#reproduce). Use four distinct physical cores and the
updated supervisor. With the paired headless client and a 60 Hz display,
run from the repository root using a fresh output directory.

```powershell
& $py "$tools\loopback.py" run --dll "$rig\native\moonlight-common-c.dll" --identity "$rig\identity" --status "$work\session.json" --prediction parallel --fps 50 --pal-comparison --require-nvenc --repeat 1 --focus-retries 1 --warmup 8 --seconds 32 --presses 8 --out "$work\matrix"
```

| Arm | Guest | Transport | Presentation | Press margin |
|---|---|---:|---|---:|
| Phase 21 control | PAL | 50 fps | queued | 2 fields |
| Transport control | PAL | 60 fps | queued | 2 fields |
| Phase 22 | PAL | 60 fps | latest completed | 8 fields |

Even repeats reverse the order. The second arm isolates transport. The
last arm evaluates presentation and prediction together. For a single
Phase 22 recording replace `--pal-comparison` with
`--policy a2-v1 --pal-transport 60`. All arms use two audio slots.

Compare `early_presses` against `presses` in summary.csv. Subtract
`early_presses` from `alternate` for early releases. Early selection does
not guarantee display. Check decoded and sampled input latency independently.
On 60 Hz transport, repeated pictures are expected. Judge pacing by guest
counter changes, unobserved fields, interval p95 and longest hold. Exclude
interrupted recordings and runs with competing benchmarks from timing claims.

## Live functional check on 2026-12-21

**Performance INVALID / RERUN.** CPU utilization averaged 84% across
the three launches and reached 100% with competing builds and tests.
The following observations describe one 36-second capture per arm on a
1920×1080 60 Hz desktop with NVENC H.264 and stereo Opus. They do not
establish a performance improvement on an idle host.

| Arm | Early presses / 8 | Input median / p95 ms | Changes/s | Missing fields | Median audio lag ms |
|---|---:|---:|---:|---:|---:|
| Phase 21 control | 1 | 82.99 / 99.83 | 47.028 | 104 | 12.5 |
| Transport control | 3 | 82.85 / 93.89 | 49.889 | 1 | 16.5 |
| Phase 22 | 7 | 66.34 / 77.02 | 49.917 | 0 | 21.0 |

All three matched every press and stereo cue. No replay or selected
picture mismatch was reported. Field interval p95 was 34 ms throughout.
An earlier disconnected control was excluded. The isolated Release build
used Lightweight e93b559 and reproduced both 260-field reference hashes.
Retain the opt-in profile pending quiet, order-balanced repeats and review
the increased audio offset alongside video latency.
