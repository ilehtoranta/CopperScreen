# Planet Rocklobster earlier execution phase, 2026-12-05

The eleven [palette raster discrepancies](PLANET_ROCKLOBSTER_RASTER_2026-12-05.md)
inherit a three-framework-tick scene lead and a smaller music interrupt phase
difference. The three-tick lead is present in the **preceding effect's computed
exit deadline**, before polygon initialization. No additional CPU or chipset
correction is established by this investigation. Copper68k remains **1.5.27**.

Two independent diagnostic interventions reduce the dense mismatch count from
eleven to two. Ten original mismatches disappear, reference label 13,976 remains,
and label 13,980 becomes unmatched. This is causal evidence about execution phase,
not a completed fix or a new release qualification.

## Reference and alignment

The inputs and PAL OCS A500 profile are unchanged from the preceding report:
the protected Rocklobster ADF, qualified Kickstart 1.3, 512 KiB Chip plus 512 KiB
slow RAM, no Fast RAM, RTC or input. The consumer uses the published CPU package;
diagnostic engine builds retain that dependency boundary. A separate consumer
also runs the frozen qualified engine and CPU binaries.
The diagnostic engine source baseline is `01ddca3566081a727aceec21e6d95177d1a40175`;
later changes on main are outside these replay results.

Raw screenshot, Lua-vsync and DMA-history labels are different observations.
Align actual framework stores, music state and bus-transfer sequences before
comparing beam coordinates. The existing physical-line calibration is retained:
reference horizontal position minus three CCK equals native horizontal position.
Reference virtual line numbers must not be substituted for physical raster lines.

Comparing music callbacks at the old geometry alignment selected different music
ticks. For example, reference history 13,878 has player tick 5; geometry-aligned
native completed field 13,874 has tick 2. Native completed field 13,877 has the
matching tick and framework state. Its 72 player/Paula word stores match exactly;
the next paired callback has 32 matching word stores. Native byte-write RMW
implementation stores are excluded from this word-store fingerprint. New typed
bus hooks distinguish actual byte and word transactions.

## The scene lead precedes polygon initialization

The loaded preceding effect, rather than an assumed author-source layout, contains:

```text
C7D83C  JSR    $20(A6)          ; framework GetFrame
C7D840  ADDI.W #$00F5,D0
C7D844  MOVE.W D0,$C7D8A4       ; relative exit deadline
...
C7D884  MOVE.W $C7D8A4(PC),D0
C7D888  JSR    $14(A6)          ; framework WaitForFrame
```

The first observed stored deadline is native **$33C8** at framework **$32D3**
(output field 13,297), versus reference **$33CB** at **$32D6** (Lua field 13,299).
Both calculations add exactly $F5. Reference memory-watch output independently
records the $33CB word store at PC $C7D844. The difference is already present
when this effect establishes its deadline; it is not an extra or missing
interrupt in the polygon page switch.

The native polygon entry $C108F0 executes at framework $33C9, whereas reference
entry observes $33CC. Polygon Copper installation similarly observes native
$33CB versus reference $33CE. The three-tick lead therefore predates the
palette helper at $C116D4.

An independent control changes only the diagnostic guest deadline from $33C8
to $33CB immediately after $C7D844. Polygon entry then observes $33CC. Its
14,050 pixel hashes equal those from the separate post-clear three-field hold
plus timer-phase control described below. This corroborates the inherited
deadline explanation without treating a guest deadline edit as a hardware fix.

The preceding effect's earlier start is still unresolved. Different disk-start
framework markers also occur before it, but those observations do not establish
a disk or CPU defect. No disk timing adjustment is made.

## Music timer phase is established early

All 30 CIA-B timer-A programming writes agree in register, value, PC and order.
The four sampled opcode fetches at $C069B0, $C069FC, $C06A02 and $C06A1A also
have exactly matching normalized beam coordinates during initial timer setup.
Their beam agreement does not establish matching framework ticks: the native
and reference setup histories carry different framework state.

Fifteen independent CIA counter snapshots, from immediately after music startup
through every tempo change and the polygon scene, show a stable phase difference
when matched by framework tick. WinUAE CYC values use the same constant clock
calibration at every checkpoint. The counter-derived difference is 228–236 CPU
clocks relative to native timer underflow, with E-clock quantization; it does not
grow through the changing timer periods. These counter snapshots and IRQ
publication are distinct observations.

The original full-field DMA captures give a more precise late IRQ measurement.
At matching framework/music state, reference CIA-B assertions at physical
147:12 and 123:94 normalize to 147:9 and 123:91. Native timer-A publication is
at 146:125 and 122:207. Both differ by **222 CPU clocks / 111 CCK**. The final
timer period is 131,370 CPU clocks. Comparing a different callback or shifting
the timer by most of a period obscures this smaller phase difference.

The initial fetch agreement alone had suggested a later timer divergence.
The counter snapshots reject that inference: the matched-framework offset is
already present just after startup. Its earlier CPU/interrupt or guest-state
origin is not isolated here; no CIA reload, interrupt-sampling or CPU timing
change is justified from these measurements.

## Discriminating controls

Each completed control runs 14,050 fields without a CPU halt or unsupported
feature. Dense matching uses all 381 retained reference images and the unchanged
bounded nearest-field comparison.

| Diagnostic intervention | Exact images | Unmatched reference labels |
| --- | ---: | --- |
| Unmodified 1.5.27 | 370/381 | Original eleven |
| Three-field hold after polygon clear completes | 378/381 | 13,883; 13,887; 13,976 |
| That hold plus timer-A epoch +222 CPU clocks | 379/381 | 13,976; 13,980 |
| Preceding deadline +3 ticks, plus the same timer control | 379/381 | 13,976; 13,980 |

The hold redirects the CPU to an existing immutable ROM `BRA.B *` loop and
returns after three board fields. CPU execution and interrupts continue on the
canonical clock; devices are not skipped. Holding before the final blitter wait
overlaps the outstanding blit and produces a different, unsuitable control.
The timer control changes its epoch once after field 13,860. Both interventions
are explicitly diagnostic and removed after capture.

The remaining two controls' palette values and write order agree with reference.
Their writes are still early by 68–72 CCK and 75–79 CCK respectively. Unique
five-fetch foreground anchors already lead by 67 and 61 CCK near raster zero,
before the current field's palette update. The vertical interrupt handler's first
unique fetch is much closer, within four CCK. The foreground phase origin needs
further work; the palette store itself is not a sufficient correction point.

A private `1.5.28-dev.direct-cmp-tail.1` CPU consumer control also completes
14,050 fields with the original 370/381 result and the same eleven mismatches.
Like the earlier private CPU controls, it is not release qualification.

## Validation and retained evidence

The unmodified diagnostic replay and the independent frozen-binary CIA snapshot
consumer each reproduce all 14,050 qualified pixel hashes, cycle values and PCs.
The full typed trace reproduces every field of its corresponding phase control.
The deadline and post-clear controls have identical pixel hashes at all 14,050
fields. Diagnostic builds pass; the snapshot consumer has two unreachable-code
warnings from disabled output blocks. Production execution is unchanged, so
the production solution and engine suites are not presented as newly rerun gates.

One full WinUAE history run crashes during its final raster dump. Its parsed
history is explicitly incomplete (17,914/18,780 requests). A separate bounded
ROI capture completes both late cases (2,210/2,210 requests). An additional
native trace terminates when the host disk fills and is excluded from successful
coverage. None is reported as a successful full replay.

The local evidence capsule is
`artifacts/demo-accuracy/planet-rocklobster-earlier-retained/evidence-2026-12-05.zip`.
It retains verified manifests, scripts, diagnostic source/patches, full and partial
trace status, comparisons, startup fetch proof, deadline origins, timer checkpoints
and captures. It references the preceding immutable evidence capsules where
payloads are already retained. Guest RAM and media-derived artifacts stay local.
Temporary builds, work files and the isolated worktree are removed after the
findings are committed. No physical A500, throughput or new package release claim
is made.
