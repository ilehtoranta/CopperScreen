# Native Windows desktop latency trials

The main comparison uses PAL runs 0,1,2 and NTSC runs 1,2,3. NTSC run 3 repeats pair 0 after a host load spike. All 14 completed trials lasted five minutes each with prediction disabled and 150 presses per input. The first three startup attempts lacked foreground focus and injected no inputs. A temporary launcher moved the mouse one pixel and back to activate only the test process before measurement. No foreground checks were disabled.

Each cell gives pooled median / p95 / p99 injection-to-desktop milliseconds over 450 presses. Keyboard means numpad fire. Adapter means the F8 diagnostic joystick route. Capture timestamps exclude physical device and panel latency.

| Mode | Keyboard | Mouse | Adapter | Missed field counters | Desktop intervals over 40 ms |
|---|---|---|---|---:|---:|
| PAL standard | 47.83 / 64.41 / 64.66 | 48.06 / 65.09 / 80.71 | 47.45 / 48.49 / 64.48 | 179 | 91 |
| PAL low | 46.54 / 48.49 / 64.63 | 47.16 / 47.80 / 48.82 | 44.16 / 47.84 / 48.77 | 30 | 0 |
| NTSC standard | 48.87 / 64.57 / 65.61 | 64.04 / 65.31 / 81.10 | 47.63 / 64.41 / 64.98 | 1451 | 14 |
| NTSC low | 47.59 / 48.70 / 64.03 | 47.53 / 62.92 / 64.48 | 47.37 / 48.90 / 62.68 | 109 | 4 |

All trials recorded zero missing sample values before and during measurement. This measures callback starvation only. No speaker or AV sync measurement. Counter gaps include capture misses. Maximum capture sample interval was 35.04 ms. Low mode reduced counter gaps in every pair. Worst desktop update intervals for standard and low were 51.21 and 35.43 ms PAL, 51.21 and 50.67 ms NTSC in the main comparison.

## Sensitivity

NTSC low run 0 had a 99.75 ms desktop interval and a 101.3 ms app presentation gap during elevated CPU load. Guest fields continued. CPU reached 90.4%. Treat pair 0 as invalid for qualification. The repeat recorded 479 vs 45 missed counters and worst desktop intervals of 34.53 vs 50.03 ms. Other runs also had shorter CPU spikes. These are desktop observations, not controlled throughput results.

Original NTSC pairs 0,1,2 had 1420 vs 133 missed counters and 14 vs 4 intervals over 40 ms. Original p95 values were 64.62 vs 47.88 keyboard, 65.44 vs 64.18 mouse, 64.39 vs 48.21 adapter. Original medians were 64.20 vs 47.53 keyboard, 47.85 vs 47.54 mouse and 47.66 vs 47.54 adapter. Median gains depend on run selection and display phase. Prefer the consistent pacing and p95 evidence. Worst individual responses still reached about 81 ms.

See summary.json for individual runs, deltas.json for low minus standard per pair, and each trial folder for raw traces and stage timing. present_ms lists median, p95, p99 and max app presentation intervals in milliseconds.
