# Phase 25 — PAL input, audio reserve and host presentation

Use the [Phase 23 setup](PHASE23.md) with a fresh diagnostic desktop
and the current supervisor. Keep the four-processor parallel a2-v3
launcher. Add this fragment to the private Sunshine app list before
starting the host. Use a fresh output directory for each matrix.

```powershell
& $py "$tools\sunshine.py" apps @media --prediction parallel --pal-guard --out "$work\guard.json"
& $py "$tools\loopback.py" run --dll "$rig\native\moonlight-common-c.dll" --identity "$rig\identity" --status "$work\session.json" --prediction parallel --fps 50 --pal-transport 60 --policy a2-v3 a2-v4 --pal-burst --require-nvenc --repeat 2 --focus-retries 1 --warmup 8 --seconds 32 --presses 8 --max-missing 0 --out "$work\paired"
```

Both arms use queued video, the same [receiver](PHASE24.md) and two PCM
slots. Only a2-v4 enables the following diagnostic host changes after
startup on four physical cores.

* When one audio slot remains, allow refill after 120 stereo frames
  instead of 240 at 48 kHz. Actual wakes depend on callback boundaries.
  A pending input batch can bypass this deferral. No field runs before
  a slot is free. The owner still applies each command in order.
  Pointer presses and releases leave painting to the next published
  frame instead of immediately redrawing a potentially stale picture.
* When field work takes at least 12 ms or the last slot has roughly 5 ms
  left or less before submission, refill without deferral for the next
  25 fields. Another warning renews this window. No PCM is removed,
  synthesized or resampled by the policy.
* If audio is queued, allow up to 1 ms of lock retry at reservation and
  again at publication. Promote ready UI work after one 60 Hz interval.
  Completions within half a transport interval request an animation
  callback to reduce overwrites within a refresh. The owner never waits
  on that callback.

In summary.csv, inputRefills counts refill decisions accelerated by a pending input
batch outside the reserve window. protectedFields counts fields inside a reserve
window. Compare fields, publishedFrames and presentedFrames over the
same host heartbeats. The latter counts UI framebuffer updates. It
cannot establish that the compositor or Sunshine captured each update.
An in-flight frame can cross a heartbeat boundary. Use the client field
counter for actual losses. Check latest_only_unobserved_fields before
crediting decoder recovery. Count every underrun separately even when
the timing sample is invalid. Repeat interrupted pairs in the same order.

## Live observations on 2026-12-21

One final-build 36-second PAL capture on the Windows 1080p60 NVENC rig
passed the zero-loss gate. All 1,799 observed fields were readable with
49.944 changes/s, 33 ms p95 interval and 34 ms maximum hold. All eight
presses and 28 audio cues matched. Input median/p95 was 66.817/83.187 ms
and the decoder median was 56.227 ms. Signed median audio lag was 15.5 ms
with 22 ms absolute p95. No host samples were missing during measurement.
Startup is excluded.

Four pending input batches bypassed a refill delay. Both host counters
advanced by 1,885 across the longer heartbeat window. No temporary reserve
or decoder recovery was needed. This capture does not demonstrate recovery
under pressure. The opposite-order candidate disconnected and both final
Phase 24 controls lost the pattern at warmup. No paired speedup is established.

Earlier tuning trials included a one-field loss, a focus interruption,
a failed tone match with heavy decoder deferral, and an audio underrun
during competing builds. The wider display wait was narrowed to half a
transport interval. A subsequent pre-final capture had zero losses but
82.595 ms median input and 11 ms audio lag. The prior idle Phase 24
medians were 74.768/82.780 ms input and 11.5/9 ms audio lag. Keep this
profile opt-in until repeated idle pairs establish the latency and audio
tradeoff. Do not mix the tuning captures with final-build measurements.

## Phase 25 vs Phase 24 PAL rerun, 2026-12-22

Two complete pairs, each arm 36 seconds with eight presses. Single PC,
Sunshine NVENC 1080p60 H.264 and headless Moonlight. The same isolated
diagnostic host build used e93b559 Lightweight and current desktop and
probe sources, processors 2/4/6/8. Both arms enabled receiver burst
recovery. The first pair ran Phase 24 first, the second Phase 25 first.
System CPU averaged 16.4–20.2% with no sampled build/test CPU activity.

| Order | Run | Changes/s | Missing | Field p95 / max hold ms | Input median / p95 ms | Median audio lag ms | Missing audio samples |
|---|---|---:|---:|---:|---:|---:|---:|
| 1 | p24d | 49.915 | 0 | 34 / 50 | 57.843 / 77.625 | 18.5 | 0 |
| 2 | p25d | 49.917 | 0 | 33 / 50 | 49.735 / 71.913 | 22 | 0 |
| 3 | p25e | 49.917 | 0 | 33 / 34 | 49.716 / 66.780 | 24 | 0 |
| 4 | p24e | 49.915 | 0 | 34 / 34 | 66.487 / 77.967 | 19 | 0 |

All 32 presses and 109 tones matched. Phase 25 reduced median input
latency by 8.108 and 16.771 ms. Median audio minus video increased by
3.5 and 5 ms. Averaging the paired differences gives 12.44 ms less input
latency and 4.25 ms more audio lag. No measurement-period underruns.
Startup is excluded. No protected reserve fields were needed. Input
bypassed deferral eight and five times. Newest-only sampling would have
lost four fields in p25d and none in the other three runs. This recovery
is shared receiver behavior. Two short pairs cannot establish long-run
reliability or the cause of the audio offset.

One unpaired Phase 25 pass and four invalid startup, focus or telemetry attempts were excluded.
