# Phase 15 · Persistent prediction and repair

**Keep run-ahead offline.** The private worker can reuse its state between
input transitions. On the synthetic signal disk, four button edges per
64 fields require four restores. The benchmark demonstrates exact recovery
on this workload. It cannot establish a latency benefit for players.

## What changed

The [paired probe](README.md) runs the full replacement control and then
holds the current mouse and joystick button levels one field ahead. Each
640-field trial covers ten periods after 16 warmup iterations. The worker
restores 40 times instead of 640, reducing the number of replacements by
93.75% for this input sequence. At each edge the preceding picture is
incorrect even if it met its deadline. The following iteration pays for
repair. Count both effects when evaluating presentation.

The median measured managed allocation on reuse was zero on both threads.
During repair, the worker allocated about 7.09 MB NTSC or 7.44 MB PAL.
The owner's checkpoint and field cost about 50 KB. These are allocation
deltas on the executing threads. Retained memory was not measured.

## Replay checks

The worker's speculative field, including each rejected output, matched its
independently generated reference. Owner cycles, field counts, PC, SR,
pixels and stereo PCM matched uninterrupted execution. The worker and
owner ended with byte-identical checkpoints to the uninterrupted machine.
An additional 17-sample NTSC run ended on a joystick transition and
exercised the final repair outside the sample window.

| Mode | Final cycles | Final checkpoint SHA-256 |
|---|---:|---|
| NTSC | 108,129,682 | `ab34f108144c912c081cd81e9274ae7245b7c372256cdbb72a3cdb8ef150755d` |
| PAL | 122,880,030 | `5e6a6ee2afd81f1472d80b16df1149e6cba57bae7721ea6fe1c5f2f3a9ef6f7a` |

## Timing · INVALID / RERUN

Both series detected competing work. Series 1 also lost workload
classification during PAL. The observations below describe loaded runs
only. Reuse and recovery list median / p95 milliseconds until picture
copy. Late counts use the 16.715 ms NTSC and 20.032 ms PAL budgets.
The control replaces the machine every field with perfect input knowledge.

| Series | Mode | Control median | Reuse | Recovery | Late reuse / 600 | Late recovery / 40 | Correct and ready / 640 |
|---|---|---:|---:|---:|---:|---:|---:|
| 1 | NTSC | 21.67 | 8.80 / 12.85 | 37.06 / 61.89 | 27 | 40 | 535 |
| 1 | PAL | 29.26 | 2.90 / 7.77 | 20.35 / 31.66 | 1 | 21 | 578 |
| 2 | NTSC | 24.68 | 9.95 / 26.64 | 44.07 / 62.66 | 73 | 40 | 493 |
| 2 | PAL | 17.26 | 3.52 / 10.25 | 18.66 / 27.11 | 3 | 13 | 585 |

## Scope and next decision

The isolated Release build used engine revision
`e93b5598ffe693abd703cbac39fc86bd8e828f78` with Copper68k 1.5.37,
excluding unrelated AGA and ECS edits. Owner and worker ran at Normal
priority on LP 2 and 4 of a Ryzen 5 5600X under Windows. The separate
260-field host recordings matched the frozen PAL and NTSC hashes.

Repeat under monitored quiet conditions before judging the field budget.
Then test a nonblocking owner that always has its ordinary picture available
when the worker is late or repairing. Measure stale results and time until
the worker catches up. The offline barrier here cannot answer those
questions. No predicted output reaches a display, audio device or stream.
