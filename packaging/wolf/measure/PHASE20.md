# Phase 20 · Live parallel run-ahead

This Windows experiment measures the time from Moonlight mouse dispatch
to the first decoded response and to the first response sampled at display
cadence. Neither includes physical input hardware or panel scanout.
Pacing uses the decoded guest field counter. Compare within each standard
and transport. The 60 Hz desktop resamples a 50 fps PAL stream.

## Live observations on 2026-12-21

**Keep parallel prediction experimental.** The NTSC client saw slower
responses in both short comparisons. The PAL median improved in one pair
but the 95th percentile barely moved and the longest hold grew by 17 ms.

| Stream and mode | Input median / p95 ms | Decoder median ms | Changes/s | Missing fields | Interval p95 / max hold ms |
|---|---:|---:|---:|---:|---:|
| PAL ordinary | 83.00 / 83.39 | 74.38 | 46.889 | 109 | 34 / 50 |
| PAL parallel | 66.75 / 82.95 | 62.08 | 45.943 | 144 | 50 / 67 |
| NTSC ordinary | 74.71 / 83.30 | 70.97 | 59.806 | 1 | 17 / 34 |
| NTSC parallel | 83.64 / 99.88 | 67.20 | 59.778 | 1 | 17 / 34 |

These are individual 36-second captures with eight presses each, including
four seconds of margins after an eight-second warmup. The paired client
used H.264 NVENC at 1920×1080, 20 Mbps and stereo Opus. PAL used 50 fps
and a2-v0. NTSC used 60 fps and a2-v2. Each pair ran ordinary first.
All presses and stereo cues matched. Both NTSC rows exceeded the 59.5
changes/s gate. PAL had no such gate. The earlier NTSC pair measured
74.86 versus 82.97 ms median with 59.778 versus 59.694 changes/s.
An initial check without a working audio endpoint was invalid and excluded.

Over the final heartbeat windows, early selection covered 1,809 of 1,848
PAL fields and 1,459 of 2,318 NTSC fields. In both standards the worker
correctly forecast nine of 16 press and release transitions. Only two PAL
and zero NTSC transitions used those forecasts early. No confirmed replay
or selected picture mismatch was reported. Aggregate selection rate alone
is a poor guide to input latency.

The diagnostic desktop and workspace tests used an isolated Release tree
with Lightweight frozen at e93b559 and owner/hold/toggle on logical CPUs
2/4/6. Both 260-field native signal replays reproduced the control hashes.
These are short loopback observations with diagnostic overhead, limited
samples and no host-load qualification. They establish neither a sustained
latency improvement nor an engine throughput result.

## Reproduce

Use the [paired loopback rig](LOOPBACK.md) with a working stereo playback
endpoint, an unlocked SDR desktop and no competing input. Run from the
repository root. Supply your own licensed ROM and DLL paths. Pick three
logical processors on distinct physical cores in one group. The diagnostic
build checks topology before running. Keep this build private.

```powershell
$tools = "packaging\wolf\measure"
$rig = "D:\CopperScreenRig"
$py = "$rig\venv\Scripts\python.exe"
$work = "D:\Codex\Phase20"
New-Item -ItemType Directory $work
$env:TEMP = $env:TMP = $work
dotnet publish CopperScreen/CopperScreen.csproj -c Release -r win-x64 --self-contained true -p:PublishTrimmed=false -p:CopperScreenIncludeMiniRom=false -p:CopperScreenLiveProbe=true -o "$work\desktop"
& $py "$tools\probe.py" "$work\stream.adf"
$media = @("--exe","$work\desktop\CopperScreen.exe","--disk","$work\stream.adf",
           "--rom","D:\Media\Kickstart_1.3.rom","--status","$work\session.json",
           "--audio-fields","2","--probe-cpus","2,4,6")
foreach ($mode in "ordinary","parallel") {
  & $py "$tools\sunshine.py" apps @media --prediction $mode --out "$work\$mode.json"
  & $py "$tools\sunshine.py" apps @media --prediction $mode --paced --out "$work\$mode-paced.json"
}
```

Merge the four fragments' apps arrays into a private copy of Sunshine's
apps.json. With the normal host idle and stopped, launch the same portable
Sunshine from its installation directory with a temporary override such as
`file_apps=D:\Codex\Phase20\apps.json`. Use the usual identity. Restore
the normal launch without the override after testing.

```powershell
$trial = @("--dll","$rig\native\moonlight-common-c.dll","--identity","$rig\identity",
           "--status","$work\session.json","--prediction","both","--require-nvenc",
           "--repeat","1","--focus-retries","1","--warmup","8","--seconds","32","--presses","8")
& $py "$tools\loopback.py" run @trial --fps 50 --policy a2-v0 --out "$work\pal"
& $py "$tools\loopback.py" run @trial --fps 60 --policy a2-v2 --min-transitions 59.5 --out "$work\ntsc"
& $py -m unittest discover -s scripts/tests -p "test_sunshine*.py"
```

Use fresh output paths. Even repeats reverse the pair order. For longer
trials use 600 seconds, 60 presses and 30 seconds of warmup. The journal
holds 65,536 guest fields including warmup after field 300. An invalid
capture stops the matrix. Keep its result separate and rerun the pair.

## What the comparison measures

Both modes pin the owner, save one initial state, journal exact input
commands and hash every completed field. This control includes diagnostic
overhead. Parallel mode adds two persistent private machines using the
[Phase 19 planner](../../../tools/RunAheadProbe/ECONOMY.md) restricted to
hold and left-button toggle. A missed prediction restores a private
checkpoint and replays intervening inputs. Catch-up skips speculative work
only. Each confirmed worker field must match cycle, field count, PC, SR,
raw video and PCM hashes.

The desktop samples actual commands before choosing a picture. An exact
ready match can use the reserved presentation slot immediately. Late,
ambiguous or missing candidates take the ordinary path. The owner still
executes every field and supplies all audio. Every early picture is
compared pixel for pixel after ordinary rendering. A mismatch invalidates
the experiment after publication. Normal builds omit the hooks and workers.

With `--prediction both`, `comparisons.json` reports parallel minus ordinary
for each matching pair. Negative latency and missing-field deltas favor
parallel. Positive changes per second favor parallel. A failed performance
threshold still yields measurements. An invalid recording cannot contribute.

The CSV records host heartbeat deltas around each capture. `hits` counts
early selections, including `alternate` button changes. These are attempts,
since a busy UI can drop a publication. `toggle_matches` includes correct
toggle forecasts that were unavailable at selection time. Use the actual
client measurements for perceived effects. Session reports retain worker
builds, restores and confirmed counts. Missing workers, stale reports,
replay errors, missing decoder responses or unexpected edge counts
invalidate the trial. A post-capture heartbeat checks worker progress
through the end sample. All existing focus, clock and audio checks apply.
