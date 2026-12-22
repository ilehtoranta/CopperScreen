# Phase 24 — PAL decoder burst recovery

Use the [Phase 23 setup](PHASE23.md) with the same four processors,
a2-v3 launcher, 60 Hz desktop and paired headless Moonlight client.
Run the control and candidate with distinct output folders. Reverse the
order on a second pass. Keep the desktop idle and the probe focused.

```powershell
$common = @("run", "--dll", "$rig\native\moonlight-common-c.dll", "--identity", "$rig\identity",
    "--status", "$work\session.json", "--prediction", "parallel", "--fps", "50",
    "--pal-transport", "60", "--policy", "a2-v3", "--require-nvenc", "--repeat", "1",
    "--focus-retries", "1", "--warmup", "8", "--seconds", "32", "--presses", "8", "--max-missing", "0")
& $py "$tools\loopback.py" @common --out "$work\phase23-control"
& $py "$tools\loopback.py" @common --pal-burst --out "$work\phase24-burst"
```

The opt-in sampler keeps Phase 23's queued presentation and PCM refill.
When two decoded pictures arrive between sample ticks, it can show the
older one if unseen and at most 20 ms old. It never waits for a picture.
The most recent picture remains eligible on the next tick. This can add
a tick of input delay during bursts. It cannot restore a field lost before
decode. PAL guest clocks and ordinary desktop rendering are unchanged.

In summary.csv compare unobserved against latest_only_unobserved_fields.
The latter replays the newest marker at each deferred tick on the same
timeline. A blank comparison means the alternate analysis raised warnings.
Markers are read after selection. No marker influences presentation.
Check deferred_ticks, skipped_pictures and latest_only_skipped_pictures too.
A skipped decoded picture can be a repeated field. A run with zero
deferrals measures the unchanged path. Check input median and p95, signed
audio_minus_video_ms and missing_samples alongside pacing.

## Live evidence on 2026-12-21

Single PC, 1080p60 H.264 NVENC, parallel prediction on logical processors
2/4/6/8. Times below are milliseconds. The two middle candidate runs
and the earlier check preceded the recording tick-count guard. The final
run also enforced zero unobserved fields.

| Run | Seconds | Missing / newest only | Deferred ticks | Field p95 / max hold | Input median / p95 | Median audio lag |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Phase 23 control | 36 | 0 / 0 | 0 | 34 / 50 | 66.5 / 83.0 | 13 |
| Phase 24 check | 36 | 0 / 0 | 0 | 33 / 34 | 66.3 / 67.0 | 15 |
| Phase 24 retry | 36 | 0 / 0 | 0 | 34 / 34 | 82.6 / 83.2 | 12.5 |
| Phase 24 extended | 124 | 0 / 0 | 0 | 34 / 50 | 66.3 / 66.9 | 14 |
| Phase 24 final | 36 | 0 / 1 | 2 | 33 / 50 | 66.3 / 67.0 | 20.5 |

All listed runs matched every press and tone and recorded zero missing
host samples during measurement. Startup is excluded. The initial control
disconnected and was rerun. An earlier pilot without the comparison was
excluded due to concurrent build activity.

At ticks 995–998 the final capture showed 224, 225, 226, 227.
Newest-only sampling would have shown 224, 226, 227, 227. This is one
verified recovery. The prior Phase 23 idle pair missed 0 and 74 fields
with 10 and 13 ms median audio lag. Those recordings lack decoder history,
so the cause of the 74 losses remains unknown. The deterministic unit
test recovers 74 injected two-picture bursts across marker wrap. It is
a constructed workload. Neither consistent audio parity nor elimination
of upstream losses is established. Keep recovery opt-in.
