# Planet Rocklobster PAL OCS investigation, 2026-12-04

Planet Rocklobster reaches its looping **END OF TRANSMISSION** ending on
the published CPU package. Two independent 30,000-field native runs of
the current Release engine complete without a CPU halt, exception or
unsupported-feature report. This establishes full-sequence compatibility,
not pixel-complete or physical-hardware qualification. Four sampled
reference images remain without an exact native RGB match; do not turn
this result into an unconditional correctness PASS.

## Frozen inputs and execution

The tested source is `30d9920e1d3a617c4db9bc02fdd86f019429497e`,
with published Copper68k **1.5.24**. The initial local checkout was older
(`ca26c4c`, Copper68k 1.5.20); its preliminary replay is kept separately
and is not the current-source result. Unrelated local edits were excluded
by using an isolated worktree.

| Input | SHA-256 |
| --- | --- |
| Supplied `Planet Rocklobster (2015-04-05)(Oxyron).zip` | `8D52CBE063BB0A85355114544A9224CF0EC902F13AC398F58B52BE45F5713584` |
| Extracted standard ADF, 901,120 bytes | `9DC413A59B1D22EC5986CB7E3836B2AB165AC8E6B81C774DE658DA11AC0D0501` |
| Kickstart 1.3 revision 34.5 | `EE05862D8102A08436AC4056DA7D549DB31625C7D47B24DFB7B3C9A5C113CA53` |
| Current Release engine DLL | `34617B8FB56711DF8B9E4D0BD91BF9E5079CE48CBD7194E60A2D88A358060CD5` |
| Copper68k DLL | `99E757BA0B300AE6A8F765BD9CD9AA2BFDCC157A28E78FD71938F239AFBC66A3` |

Use a PAL A500, MOS 8371 Agnus, MOS 8362 Denise, 68000 interpreter,
512 KiB Chip RAM, 512 KiB slow RAM, one write-protected normal-speed DF0,
no Fast RAM, RTC or scripted input. Native output is 908 by 313 pixels
and 48 kHz signed 16-bit stereo PCM. Conservative CPU loop batching is
enabled. No development CPU package or sibling source reference is used.

The native runner command, after the normal Release build, is:

```powershell
dotnet CopperMod.Amiga.Lightweight.Runner/bin/Release/net10.0/CopperMod.Amiga.Lightweight.Runner.dll `
  --rom <Kickstart_13.rom> --disk <extracted-demo.adf> --frames 30000 `
  --wide-output --boot-probe <new-output-directory> `
  --boot-probe-interval 250 --boot-probe-extended
```

The current runner ends at cycle **4,262,879,670**, PC `$C0E924`,
with `unsupported=none`. A separate external observer repeats that cycle
and PC, hashes the full comparison raster on every field, and records
continuous PCM. All 121 sampled runner rasters match the corresponding
per-field observer hashes. These are diagnostic runs; their elapsed time and managed
allocations are not hardware throughput or allocation acceptance results.

## Picture comparison

The independent reference is WinUAE **6.0.3**, with CPU, memory and
blitter cycle-exact execution enabled, the same RAM/ROM/disk profile,
and random seed `1795535325`. Captures are taken every 250 fields.
The second reference disables warp for 50 fields before each standard
capture. Complete native images are retained; comparison only normalizes
the existing raster coordinates: native `(200,28)` through `(907,311)`
against reference `(0,0)` through `(707,567)`, taking alternate reference
rows. No engine viewport or output geometry is changed.

The first reference uses warp continuously. **115 of its 120** standard
captures have an exact 708 by 284 RGB image somewhere in the 30,000
native fields. The nearest matching offsets vary because a screenshot
request can retain an earlier rendered image. Same-field brightness or
rotation differences in this run are not sufficient evidence for a
hardware correction.

With rendering settled before each standard capture, **116 of 120**
standard captures have an exact native match. All scenes are present:
the opening text, starfield, planet, voxel landscape, sea/satellite
sequence, Rocklobster picture, wireframe, particle object, rotozoomer,
city, blur, polygon overlay, greetings, fractal flight, Oxyron logo,
perspective credits and looping ending.

The unmatched standard reference labels are **5,000, 13,750, 14,000 and
16,250**. Additional captures at 4,988 through 5,012 also expose the
voxel difference. Nearest-image comparison narrows the 16,250 residual
to eight raster pixels on one row; the polygon residual is confined to
moving polygon edges. The voxel landscape has a different rendered
terrain state while its display mode and palette remain recognizable.
The source of these residuals is not established.

A third reference records continuous audio with warp disabled throughout.
It repeats the same 116 exact standard matches and the same four residual
labels. A separate seed-`1795535326` control through field 17,000 has exact
matches for 63 of 68 standard captures; it also leaves field 16,500
unmatched. These controls do not establish which CPU/device phase first
diverges or supply a physical-hardware expectation for a correction.

The [author's voxel source](https://github.com/AxisOxy/Planet-Rocklobster/blob/master/demo/voxel/voxel.asm)
updates camera state in its interrupt while the main loop renders and
rotates three buffers. The [polygon source](https://github.com/AxisOxy/Planet-Rocklobster/blob/master/demo/spacecut/spacecut.asm)
also updates motion in the interrupt and waits for at least two syncs
before paging. These are reasons to compare guest render state and
bus phases before blaming display composition; they do not prove that
the observed differences are correct. Do not patch DMA, blitter or CPU
timing merely to make the images coincide.

## Audio and validation boundary

The native observer produces **28,844,696 stereo sample frames**
(600.931167 seconds), with nonzero PCM in all 28,694 fields from 1,307
through 30,000. Continuous audio is retained separately from the sampled
runner PCM.

The full non-warp WinUAE recording uses 48 kHz stereo, filtering off and
nearest-sample output. Nineteen eight-second windows, beginning at 35
seconds and spaced 30 seconds apart, align to the native PCM with a
56.917–57.000 ms offset in each channel. These are **stored-file timeline
offsets**, including the recording start, not a calibrated hardware cue
delay. There is no accumulating offset across the sampled soundtrack.
Normalized correlations range from 0.885082 to 0.998922 on the left
(median 0.995114), and 0.553629 to 0.994335 on the right (median 0.921612).
The native engine integrates DAC area over each output sample; this
reference uses nearest sampling. Waveform differences remain, and these
checks do not qualify bit-exact PCM, individual Paula transfers or analog
output. Both full recordings and the FFT-based comparison are retained.

The production solution builds in Release with zero warnings and errors.
The engine diagnostic project builds to separate outputs and reports
**1,737 passes, seven optional skips, zero failures**. The skips remain
unavailable coverage. The isolated build reuses the repository's existing
local package cache for the pinned filesystem-service development package;
no package is republished or replaced.

No new engine correction is confirmed by this investigation. Full
pixel parity, coincident CPU/DMA phases and physical A500 timing remain
open. The engine's existing [accuracy limitations](ISSUES.md) and
[performance protocols](PERFORMANCE.md) remain in force.

## Local evidence

The retained evidence root is
`artifacts/demo-accuracy/planet-rocklobster/`. It contains input hashes,
build/test logs, runner captures, per-field RGB hashes and reduced images,
continuous native PCM, reference configurations, Lua scripts, reference
screenshots and comparison scripts/results. ROMs and demo media are not
committed. Temporary build outputs can be removed after recording their
binary hashes; the qualified input identity and replay evidence should
remain available for the residual investigation.
