# Phase 14 · State branching measurements

**Decision — keep run-ahead disabled.** CopperPlay's host-owned trial
pattern works for an isolated A500. Reconstructing a candidate from the
persistence format for every displayed field incurs substantial allocation.
There is no qualified evidence here that the picture can reliably arrive
within one field. Phase 13 remains unchanged.

## What replay established

On 2026-12-21 the probe ran the generated streaming signal disk with a
local Kickstart 1.3 ROM. Each series used 120 measured samples per standard
after 16 warmup iterations on each path. The probe checked the one-field
offset using known future inputs, including mouse and fire transitions.
Serial replacement, the concurrent owner and the worker reproduced the
uninterrupted field evidence and the complete final checkpoint. A separate
incorrect mouse prediction changed the picture as required.

The separate host checks also reproduced the frozen 260-field PAL and
NTSC signal recordings. The Release solution and locked probe builds
completed without warnings. Host tests passed 501 and skipped 64.
The separate engine diagnostic suite passed 2,205 and skipped 9.
Skipped cases remain unverified.

| Standard | Boot fields | Final cycle | Final checkpoint SHA-256 |
|---|---:|---:|---|
| NTSC | 247 | 45,903,882 | `d6b1426ba952fdd3e5d6b25556db4c294b0cb17c896f34a0c70976e67a5fac0e` |
| PAL | 209 | 48,986,990 | `60e03b30cbab4b64a10692ad316387e17a3dd841efbd2a8220f38a91589bea07` |

This tests read-only DF0 without an RTC or external devices. Matching a
probe does not qualify other machines, writable media, speculative host
side effects, real input prediction or end-to-end latency.

## Allocation evidence

The median checkpoint was 16,808.5 bytes for NTSC and 16,062.5 for PAL.
The detached byte-array copy allocated 16,836 and 16,088 bytes respectively.
The worker's restore and replacement allocated approximately 7.09 MB and
7.44 MB per sample. The median baseline field and worker field pair each
allocated zero managed bytes. These are current-thread allocation deltas,
not peak or retained memory. Multiplying the median worker restore by 60
or 50 requests per second gives roughly 425 or 372 MB/s of allocation
pressure before accounting for owner checkpoints. These are projections.

## Loaded-host trials · INVALID / RERUN

Competing builds, tests or benchmarks were present in all three series
below. Series 1 also lost workload classification during cooldown.
Its telemetry ends in the PAL phase. For subsequent runs the wrapper
records terminal telemetry errors in the host report and samples probe CPU
time closer to the native counters. The measured binaries stayed identical.
The table preserves descriptive timings in milliseconds. Do not select
the fastest series or use these numbers as idle-host throughput.
Columns show medians except for the indicated percentile and miss counts.
The branch deadline is 16.715 ms NTSC or 20.032 ms PAL.

| Series | Mode | Save | Restore | Serial clone | Worker restore | Worker 2 fields | Picture ready | Ready p95 | Late / 120 |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|
| 1 | NTSC | 2.45 | 10.90 | 13.53 | 16.52 | 17.41 | 36.66 | 40.50 | 120 |
| 1 | PAL | 2.43 | 11.87 | 14.37 | 17.58 | 8.27 | 28.56 | 34.00 | 113 |
| 2 | NTSC | 3.30 | 14.47 | 18.76 | 18.04 | 19.50 | 42.71 | 103.87 | 120 |
| 2 | PAL | 2.59 | 12.19 | 14.99 | 19.09 | 8.66 | 31.73 | 79.61 | 120 |
| 3 | NTSC | 2.68 | 12.58 | 15.89 | 13.97 | 10.57 | 28.73 | 40.81 | 120 |
| 3 | PAL | 2.30 | 10.76 | 13.09 | 11.02 | 4.47 | 18.57 | 27.99 | 42 |

### Measurement identity

- Production engine from `e93b5598ffe693abd703cbac39fc86bd8e828f78`,
  Copper68k 1.5.37, no engine diagnostics. The isolated build excluded
  unrelated in-progress AGA and ECS edits in the shared workspace.
- Ryzen 5 5600X, 6 cores, 12 logical processors. Windows build 26300,
  .NET 10.0.12, Balanced plan, Normal priority. Owner LP 2, worker LP 4,
  protected siblings 3 and 5. Separate development protocol, no historical
  hybrid-host qualification.
- Probe DLL SHA-256 `c36cb3665082e7dbe38f0ef554fff6bfb2e0f3a272fa9394c3d84a1e46948ba4`.
  Engine DLL SHA-256 `2e4dc2e65aec0af33a8abfc7d2d49737b3b53eafb160f7f8a763bc037e6bb657`.

## Next experiment

Test a persistent, independently booted shadow machine in the host probe.
Advance it only while confirmed inputs match its recorded predictions.
On a mismatch or missed deadline publish the ordinary frame immediately,
discard the speculative output and measure the cost of resynchronizing
from a less frequent checkpoint plus a bounded input journal. Compare
correct and wrong predictions separately. Require exact replay, no
canonical stalls and measured deadline headroom before any live trial.
Keep canonical audio and all externally visible writes on the owner.
