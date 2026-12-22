# Native desktop input latency

Standard remains the default. In playback settings enable **Low latency
(experimental, restart required)** or use `--latency-mode low`. Pass
`--latency-mode standard` to override a saved preference for one launch.

The opt-in path targets accurate OCS 68000 sessions without adaptive clocking.
It requests four audio blocks and a 5 ms device period, replaces pending video
with the latest complete picture and defers redundant input-time redraws.
On audio starvation it returns to the ten-block target and standard picture
queue for this output's lifetime. The device period stays unchanged. Paused
silence does not trigger recovery. There are no cycle skips, changes to guest
input sampling, audio resampling tricks or speculative execution in this mode.
The desktop now also accepts the bounded NTSC A500 profile used by the fixture.

## Reproduce on Windows x64

Use a dedicated interactive desktop, a local Kickstart 1.3 ROM and a fresh output
path on each run. Keep Num Lock enabled, leave the foreground window unobscured
and do not use the mouse or keyboard during a trial. The runner sends real
Windows events, moves the pointer over the app and restores its position.
It checks the foreground PID and pointer target. A focus or marker failure
invalidates a trial. No streaming server or client is involved.

```powershell
$probe = 'D:\Codex\native-probe'
dotnet publish CopperScreen/CopperScreen.csproj -c Release -r win-x64 --self-contained true -p:PublishTrimmed=false -p:CopperScreenIncludeMiniRom=false -p:LocalLatencyProbe=true -o $probe
python -m pip install numpy mss psutil
python tools/LocalLatency/test_report.py
python tools/LocalLatency/bench.py --exe "$probe\CopperScreen.exe" --rom $env:LOCAL_ROM --out D:\Codex\ordinary --quick
python tools/LocalLatency/bench.py --exe "$probe\CopperScreen.exe" --rom $env:LOCAL_ROM --out D:\Codex\predict --quick --cpus 2,4,6,8
$env:COPPERSCREEN_LOCAL_ROM = $env:LOCAL_ROM
$env:COPPERSCREEN_LOCAL_ADF = 'D:\Codex\ordinary\pal-0-standard-off\local.adf'
dotnet test CopperScreen.Lightweight.Tests/CopperScreen.Lightweight.Tests.csproj -c Release --filter FullyQualifiedName~Local
```

Choose four available logical IDs on distinct physical cores in one processor
group. The prediction harness verifies placement. Omit `--quick` for three
rotated five-minute repetitions per arm and standard, 150 presses per input
per trial. Use `run.py --help` for individual arms and 10/6/4/3/2 buffer
experiments. The matrix writes summary.json and paired deltas.json. Negative
latency deltas favor the candidate. A startup underrun invalidates the pair
even when every measured edge came after recovery. Recompute with
`python tools/LocalLatency/compare.py path/to/summary.json`.
At four blocks and below, the requested callback period also
changes. These sweeps cannot isolate buffer count alone.

The fixture is a generated boot disk. The native replay compares 260 fields
in each standard through a four-block owner with no UI draining frames against
direct execution with identical inputs. It checks cycles, full picture and
PCM hashes, stereo markers and final presentation. It requires the two
environment variables shown above. Keep generated media and local data private.

## What the numbers mean

A single outstanding transition correlates Windows injection, app receipt,
owner application, first responding guest field, publication and UI presentation
of the observed counter, then desktop capture on a shared performance clock.
The desktop timestamp is taken after capture. Publication of a verified
prediction can precede completion of its authoritative field. Counters wrap
at 256. Mismatches and unpaired edges fail the run.

* Mouse uses the left button. Keyboard uses numpad 5 mapped to joystick fire.
  The adapter uses diagnostic F8 to submit port 1 fire. This bypasses controller
  hardware and polling. It cannot establish physical gamepad latency or raw
  Amiga keyboard scan latency.
* The runner stores transitions, decoded signal samples and native trace CSVs,
  per-edge cumulative times in stages.json and press percentiles in result.json.
  load.csv records timestamp, system CPU percent, process CPU percent and RSS
  bytes about once a second in the current runner. No desktop video is saved.
* Missing fields are counter gaps between desktop observations. Capture can
  miss composed frames. Missing samples count individual unfilled audio sample
  values. Capture does not measure speaker output or physical input-to-photon time.
* Only the diagnostic build includes prediction and trace code. Prediction
  accepts the read-only fixture, privately replays held input or alternate
  mouse/fire edges, and uses the ordinary frame immediately on a miss.
  The owner still executes every field and supplies all audio. A picture
  mismatch invalidates the run. The pinned control includes verification cost.

## Preliminary Windows results

Six presses per path per arm, 13 seconds of scheduled inputs. Median injection
to desktop capture in milliseconds, rounded to one decimal.

| Standard | Mode | Keyboard | Mouse | Adapter | Counter gaps (fields) | Missing samples |
|---|---|---:|---:|---:|---:|---:|
| PAL | Standard | 63.8 | 63.8 | 47.6 | 4 | 0 |
| PAL | Low | 39.4 | 48.0 | 39.2 | 3 | 0 |
| NTSC | Standard | 64.1 | 64.3 | 64.3 | 23 | 0 |
| NTSC | Low | 47.8 | 47.7 | 39.5 | 5 | 0 |

An earlier two-block NTSC sweep missed 61,734 sample values. A separate
ten-block NTSC sweep also missed 11,390. The four-block candidate warrants
longer testing. These smoke runs had capture gaps up to 35 ms and predate
load telemetry. Treat them as exploratory, with no release or throughput claim.

Before changing defaults, repeat the long matrix with load telemetry, inspect
per-input median and tail latency, pacing and every underrun, and repeat noisy
or incomplete runs. Check a physical gamepad, raw keyboard, mouse motion,
held inputs, focus recovery, representative games and real display/audio
timing. Keep all three input families equally weighted and reject a regression
in any one. Deeper run-ahead and general game prediction remain unqualified.

## Prediction experiment

A checkpoint taken at field 300 caused startup starvation in every initial
prediction arm. Those trials are invalid. Seeding at the first prefill field
eliminated the observed starvation in six fresh short trials. All six observed
36 transitions with no reported verification error.

| Standard | Workers | Early presses / 18 | Keyboard ms | Mouse ms | Adapter ms |
|---|---|---:|---:|---:|---:|
| PAL | Pinned control | 0 | 47.6 | 47.3 | 40.1 |
| PAL | One | 0 | 47.1 | 55.7 | 46.5 |
| PAL | Three | 3 | 39.7 | 47.7 | 47.1 |
| NTSC | Pinned control | 0 | 47.7 | 63.9 | 47.4 |
| NTSC | One | 0 | 47.5 | 46.9 | 47.6 |
| NTSC | Three | 2 | 47.9 | 55.2 | 31.2 |

The single worker predicts unchanged input. High overall hit rates can
coexist with zero early presses. Three workers helped too few transitions
to justify enabling prediction. Compare only within the pinned experiment.

See [five-minute PAL and NTSC results](RESULTS.md) for the longer ordinary-mode comparison.
