# Planet Rocklobster Voxel exit polling, 2026-12-05

## The foreground samples the same threshold at different counts

Voxel's display interrupt increments `$C1979A` at `$C1AD1E`. The foreground
calls the renderer at `$C19378`, then reads the counter at `$C19386` and
continues rendering while it is below `$04B0` (1,200). A matched register
watch alone can report a prefetched compare. Typed CPU bus captures confirm
the actual operand reads below, with the compare's address extension and
following branch visible in the reference captures.

| Render pass that finishes at the poll | CopperScreen counter read | WinUAE counter read |
| --- | ---: | ---: |
| 302 | 1,197 | 1,195 |
| 303 | **1,201**, exit | 1,199 |
| 304 |  | **1,203**, exit |

The last pass in each run spans four display interrupts. WinUAE performs
one more pass because its 303rd pass checks just below the threshold.
CopperScreen reads `$04B1` at physical raster 249:11. WinUAE reads `$04B3`
at raw 169:86, or 169:83 on the existing three-CCK normalized beam.
Those reads occur in different fields and follow different render passes.
The counter advances by one per observed Voxel interrupt. The difference is
in when the foreground samples the counter, as suggested by the
[City handoff trace](PLANET_ROCKLOBSTER_CITY_HANDOFF_2026-12-05.md).

## Music and queued blits separate the render phases

The first 19 polls still read the same counters. On pass 20 CopperScreen
reads 80 at raster 268:9. WinUAE reads 81 at raw 6:219 of the following
interrupt interval. The render passes already differ in beam phase during
the first render, long before this extra interrupt appears in a compare.

The first large measured change happens around the first CIA music IRQ.
At the second busy check of the first render, the two runs are 11 CCK apart
after normalization. At the third check they are 1,278 CCK apart. During
that interval WinUAE enters the music handler at raw 39:185 and fetches its
`RTE` at 45:64, a span of 1,241 CCK. The foreground gap grows by 1,267 CCK
in that interval. CopperScreen's music handler in the same Voxel interrupt
interval runs much later, at raster 300. This accounts for most of the
first measured foreground separation.

That phase difference affects how the guest submits blits. The first
`BLTSIZE=$3228` clear writes the same 8,000 zero words to the same addresses
in order, from `$6A968` through `$6E7E6`. The final destination transfer
agrees at normalized 79:85, with a four-CCK difference in total transfer
span. CopperScreen's sixth renderer busy poll at 77:141 still sees busy.
WinUAE makes the corresponding poll at raw 82:218 after completion and
starts the first queued `$FA01` blit. CopperScreen waits until its next
column's poll at 89:13. `$C19A10` performs this busy test and `$C19A30`
submits the queued blit. This difference feeds back into the CPU's DMA
contention for later columns. The final pass phase includes the cumulative
effects of these conditional launches and other bus activity. The first
clear records provide a control for the blit itself.

## Startup controls and scope

The [CIA startup investigation](PLANET_ROCKLOBSTER_STARTUP_TIMING_2026-12-05.md)
identified an extra player callback from WinUAE's boot-time TOD rollover.
Disabling that rollover changes the player tick and intermediate render polls
but still gives 304 polls and exits at 1,203. Injecting the equivalent
pending request in native changes intermediate polls and still exits at 1,201.

Two further native runs hold the display install after its blitter wait for
two PAL fields while CPU interrupts and hardware continue. The run without
the injected request moves the first count-1 music handler from line 300 to
line 39, close to the reference beam. With or without the injected request,
the held run still takes 303 passes and exits at 1,201. These controls reject
the initial music phase as a sufficient explanation for the final count. The
remaining operation-level cause of the accumulated renderer phase difference
is unresolved. The captures establish a workload timing difference, with no
confirmed production CPU or chipset correction.

The observations use CopperScreen engine source `4d1e8e2`, Copper68k 1.5.27
and WinUAE 6.0.3 on the qualified PAL OCS A500 profile. The two unmodified
5,080-field diagnostic runs agree in every pixel hash, cycle and PC. Compared
with the earlier retained engine run they differ in nine observations,
including one image hash, and reproduce the same 303 Voxel poll counts.
Three broad or trailing history dumps include incomplete coverage in the
debugger logs; the verification uses the fully captured fields and the two
bounded direct-operand windows. The diagnostic builds pass with no warnings
or errors. No physical A500 or throughput qualification is claimed.

The verified traces, controls, scripts and guarded instrumentation are kept
under `artifacts/demo-accuracy/rocklobster-voxel-retained/`.
