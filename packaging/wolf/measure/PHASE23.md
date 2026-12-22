# Phase 23 · PAL audio refill and queued presentation

The Phase 22 transport control displayed 49.917 changes/s with no missing
fields, but the median tone arrived 25 ms after its flash. Phase 23 keeps
that 60 fps transport, two audio slots and queued presentation.

The diagnostic a2-v3 profile starts with the normal reserve. At guest field
400, after worker startup, it permits the audio callback to consume at
least 240 stereo frames (5 ms at 48 kHz) from the last slot before waking
the owner to refill it. The owner processes input again before execution.
An empty queue and device prefill bypass the delay. The actual wake point
depends on callback boundaries. No PCM is trimmed or resampled by the
policy. The owner runs every field. The profile uses the Phase 22 wider
press prediction window without selecting latest-only presentation.

## Repeat the comparison

Use the [four-core Phase 21 setup](PHASE21.md) and rebuild the diagnostic
desktop with the matching client and supervisor. Keep the a2-v0 launchers.
With the same PowerShell variables and four processor IDs in `$media`,
generate the additional launcher and merge it into the private Sunshine
app list before starting the host.

```powershell
& $py "$tools\sunshine.py" apps @media --prediction parallel --pal-refill --out "$work\refill.json"
& $py "$tools\loopback.py" run --dll "$rig\native\moonlight-common-c.dll" --identity "$rig\identity" --status "$work\session.json" --prediction parallel --fps 50 --pal-transport 60 --policy a2-v0 a2-v3 --require-nvenc --repeat 2 --focus-retries 1 --warmup 8 --seconds 32 --presses 8 --out "$work\queued"
```

The PAL selector stays at 50. Both streams request 60 fps on a 60 Hz
desktop. Even repeats reverse the order. The v3 label identifies a
diagnostic policy. The supervisor explicitly selects video mode 0.
Compare median and p95 input, signed median audio minus video, absolute
offset p95, early presses and unobserved fields in summary.csv.
The host reports cumulative missing interleaved sample values including
startup. The client checks the difference across the capture heartbeats
and rejects an underrun even when the encoded audio stream is continuous.

## Live observations on 2026-12-21

One 36-second preliminary v3 capture before the startup guard matched
8/8 presses and 27/27 tones. It recorded 49.917 changes/s, zero unobserved
fields, 66.215 ms median sampled input, 66.820 ms p95, 60.995 ms decoder
median and 19 ms median audio lag. Five presses were selected early.
There were no missing host samples during measurement, but the counter
was nonzero during startup. The final implementation therefore defers
activation until field 400. This does not guarantee underrun-free startup.

**Paired comparison incomplete.** Controls and final-build retries lost
focus or failed marker acquisition. No latency improvement is established.
Use fresh, uninterrupted recordings for both arms. The isolated Release
tree used Lightweight e93b559 and reproduced both 260-field signal hashes.
