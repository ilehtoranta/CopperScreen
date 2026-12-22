# Phase 17 · Predicting button transitions

**Keep adaptive prediction in the offline probe.** It learned the periodic
signal and reduced corrections. When the signal changed it briefly showed
a mouse press that did not occur. This is a material limitation for games.
The canonical machine only received confirmed input.

## Forecast results

Each comparison used 640 measured fields after 16 warmup fields. Both
standards yielded the same forecast counts. These include guesses even
when no speculative picture was ready. The predictor uses only button
history, with no access to the workload schedule. See the [protocol and
commands](README.md#phase-17-comparison-mode).

| Input sequence | Policy | Wrong forecasts | Wrong from target field 320 onward | Invented presses | Modeled repeats / skips if always ready |
|---|---|---:|---:|---:|---:|
| Regular | Hold | 40 | 22 | 0 | 40 / 40 |
| Regular | Adaptive | 10 | 0 | 0 | 10 / 11 |
| Changed | Hold | 40 | 22 | 0 | 40 / 41 |
| Changed | Adaptive | 33 | 23 | 1 | 33 / 34 |

The regular trace had 75% fewer forecast errors. Correctly predicted
transitions kept the worker one field ahead without a forced fallback.
The changed trace benefited from its regular first part. In the variable
part alone, holding was better by one forecast. At index 325 the adaptive
model predicted mouse down for field 326. Both trials selected that wrong
picture. The owner selected ordinary output at 326 and the model dropped
confidence in the learned mouse timing. No future input was used to hide
that error. The all-ready columns are a model of the selection rule.
The warmup boundary and last field can leave one unmatched step.

## Observed presentation · INVALID / RERUN

The host monitor recorded concurrent builds and tests. The table preserves
observations without claiming an improvement in live pacing or latency.
Low error counts can reflect few speculative selections. For example, the
NTSC changed hold trial selected only two predicted pictures.

| Standard | Trace | Policy | Correct predictions shown | Wrong predictions shown | Ordinary | Repeats / skips | Owner late |
|---|---|---|---:|---:|---:|---:|---:|
| NTSC | Regular | Hold | 371 | 30 | 239 | 53 / 53 | 84 |
| NTSC | Regular | Adaptive | 615 | 10 | 15 | 14 / 15 | 0 |
| NTSC | Changed | Hold | 2 | 0 | 638 | 2 / 2 | 504 |
| NTSC | Changed | Adaptive | 495 | 31 | 114 | 41 / 42 | 37 |
| PAL | Regular | Hold | 483 | 38 | 119 | 71 / 71 | 19 |
| PAL | Regular | Adaptive | 479 | 5 | 156 | 66 / 67 | 27 |
| PAL | Changed | Hold | 235 | 18 | 387 | 115 / 115 | 152 |
| PAL | Changed | Adaptive | 357 | 20 | 263 | 76 / 77 | 85 |

## Correctness and scope

The 5,120 measured decisions used eight independent paced owner and worker
pairs. Each matched its own uninterrupted reference, including confirmed
cycles, field counts, PC, SR, pixels and PCM. Speculative pictures were
checked against serial execution of the guessed input. Final states
matched byte for byte and reproduced the [prior hashes](PERSISTENT.md#replay-checks).
The signal disk can return to the same final state after different button
histories, so the intermediate field checks matter.

The separate NTSC stall control blocked the worker for the first three
decisions of four 192-field trials. These short trials test fallback before
the schedule change. The CSV verifier independently recomputed forecasts,
transition corrections and step counts and rejected a modified forecast.

Release verification used the isolated engine at
`e93b5598ffe693abd703cbac39fc86bd8e828f78` with Copper68k 1.5.37,
excluding concurrent AGA and ECS changes. The frozen PAL and NTSC host
recordings matched. The Windows benchmark ran at Normal priority on a Ryzen
5 5600X with owner LP 2 and worker LP 4. No desktop or streaming client
received speculative output. Real gameplay and end-to-end delay remain
unmeasured.
