# Phase 16 · Ordinary-frame fallback

**Keep this experiment offline.** The owner kept executing during forced
worker stalls. On the signal disk, a hold-last-input prediction still
showed the old button state one field before each transition. Falling back
when the actual input arrives protects the current field but cannot fix
the preceding choice. No end-to-end latency improvement has been established.

## Reproducible checks

The [paced probe](README.md) runs 16 warmup fields followed by 640 samples
per standard. It uses a private checkpoint on the worker, one atomic
mailbox and the confirmed input history. The owner never serializes a
checkpoint or waits for the worker during the measured loop. Recovery can
skip speculative pictures. It cannot skip emulated cycles or confirmed
inputs. Only private buffers are selected and checked.

The uninterrupted reference, paced owner and worker ended with the
[Phase 15 final cycles and byte-identical state hashes](PERSISTENT.md#replay-checks).
The probe checked ordinary and predicted fields against their respective
references, including raw pixels, PCM, cycle count, field count, PC and SR.
The host recordings also matched the frozen 260-field PAL and NTSC hashes.

In separate 64-sample fault tests the worker could not progress through
the first three measured deadlines. Both standards rejected a stale
picture and then chose ordinary frames twice with an empty mailbox.
Prediction resumed on the fourth PAL decision and fifth NTSC decision.
The 64-sample NTSC Phase 15 control and the stalled run ended in identical
states. A short NTSC test also ended at a transition after 17 samples.

## Series 1 · INVALID / RERUN

The host monitor detected MSBuild nodes and another .NET workload.
These counts describe the observed run only. The timing data is unsuitable
for throughput or latency claims.

| Mode | Correct predictions selected | Wrong predictions selected | Ordinary at edge | Other ordinary | Worker restores | Owner late |
|---|---:|---:|---:|---:|---:|---:|
| NTSC | 559 | 40 | 40 | 1 | 40 | 0 |
| PAL | 558 | 40 | 40 | 2 | 40 | 0 |

Both runs resumed prediction after 39 of 40 edges. The last edge was the
last measured field. The median and p95 were one field for completed
recoveries. The longest observed recovery took two fields NTSC and one
field PAL. No stale picture was selected. Missing pictures accounted for
all non-edge fallbacks.

## Measurement boundary

The isolated Release build used engine revision
`e93b5598ffe693abd703cbac39fc86bd8e828f78` and Copper68k 1.5.37,
excluding unrelated AGA and ECS edits in progress. The monitored run used
Windows on a Ryzen 5 5600X at Normal priority with owner LP 2 and worker
LP 4. No desktop session, Sunshine capture or Moonlight client was involved.
The two host threads share CPU and memory resources. This experiment
does not establish an absence of scheduling interference or GC pauses.
