# Planet Rocklobster Voxel queue timing, 2026-12-05

## Music alignment and first render

The [earlier Voxel trace](PLANET_ROCKLOBSTER_VOXEL_EXIT_2026-12-05.md)
found a phase difference around the first CIA music interrupt. Its two-field
CopperScreen hold paired the beam line with the default WinUAE run. That run
includes an extra player callback from the startup CIA-B TOD rollover. When
comparing the same player tick with the rollover disabled, the two-field
hold puts the handler in Voxel interrupt 1, one interval ahead of WinUAE.

Holding CopperScreen's display interrupt installation for one PAL field
pairs the first callback at player tick 4 with Voxel interrupt 2 on both
runs. Its entry is at 39:69 in CopperScreen and 39:86 in WinUAE. The next
callback, at player tick 5 during Voxel interrupt 3, enters at 91:113 and
91:111 respectively. WinUAE horizontal positions throughout this report
include the existing three-CCK normalization. Voxel interrupt 1 contains
no music callback on either run.

## The third queued blit misses a render column

The renderer samples `DMACONR` busy at `$C19A10` before each column. When
clear, it restores the queued registers and writes `BLTSIZE=$FA01` at
`$C19A30`. A busy sample skips the submission until the next column.

| Event during Voxel interrupt 1 | CopperScreen | WinUAE |
| --- | ---: | ---: |
| `BLTSIZE=$3228` clear starts | 2:133 | 2:143 |
| Clear transfers its last destination word | 79:73 | 79:83 |
| First queued blit starts | 89:65 | 89:150 |
| Second queued blit starts | 105:35 | 106:20 |
| Third job's first busy sample | 121:101, busy | 123:70, clear |
| Second job's last destination transfer | 121:159 | 123:34 |
| Third queued blit starts | 133:69 | 123:146 |

The clear issues 8,000 zero writes to the same addresses in order, and its
start-to-last-write span agrees in both replays. In the interval from the
clear's size write to the first queued size write, the 7,828 CPU bus
transactions have the same address and value counts. The first queued write
is 85 CCK earlier in CopperScreen, compared with a 10-CCK lead at the clear.
The first three queued blits issue the same 1,000 B reads and 1,000 D writes
each, in matching per-channel address order.

CopperScreen samples busy 58 CCK before the second job's last destination
transfer. WinUAE samples 36 CCK after it. The skipped column changes
CopperScreen's second-job lead of 212 CCK into a third-job lag of 2,193 CCK.
This first large queue split occurs before either paired music handler.

## A one-poll delay changes the phase but leaves the exit count

A diagnostic hold at the third poll adds 98 CCK to the actual busy sample,
while the blitter keeps running. The sample now sees clear 40 CCK after
the previous job's last write. The third submission advances 2,515 CCK,
from 133:69 to 122:51, and the first actual threshold read changes from
interrupt 5 to interrupt 4. The intervention changes subsequent render
phase, including the music handler's entry beam, and leaves the final
exit at interrupt 1,201.

| Control | Threshold polls | First poll | Final poll |
| --- | ---: | ---: | ---: |
| CopperScreen, one-field hold | 303 | 5 | 1,201 |
| CopperScreen, one-field hold and third-poll delay | 303 | 4 | 1,201 |
| WinUAE, startup TOD rollover disabled | 304 | 4 | 1,203 |

The two CopperScreen controls produce identical pixel hashes across 5,080
fields. The first 49 compare cycles differ, and both runs perform the
last operand read on CPU clock 718,567,698 at 304:85. The reference poll
sequence uses CPU read
watches at the renderer's compare and counts the interrupt-handler reads
that precede each compare. The final counter value also agrees with the
independent per-field counter snapshots.

## Isolating CPU and blitter timing

Synthetic PAL OCS workloads replay two Voxel queue entries using the same
source, destination, masks, modulos, minterm and DMA channel controls. The
CPU restores the queue entry from chip RAM, renders a slow-RAM to chip-RAM
loop during the blit and polls busy before signaling completion.

- The B+D job issues 1,000 transfers per channel in the same address order.
  Its final D transfer is 3,075 CCK after `BLTSIZE` with display DMA off,
  in both emulators. With four bitplanes enabled and starts two CCK apart,
  its final D and CPU completion marker land on the same normalized beams.
- The four-bitplane B+C+D job initially has different launch beams and a
  12-CCK difference in start-to-final-D duration. With both launches at
  96:137, all 3,000 B/C/D transfers agree in address and beam, and all 2,097
  CPU accesses agree in address, value and beam after accounting for the
  inserted alignment instructions and masking the busy read to bit 6.

The controls reproduce the first missed submission and show how the
relative phase of the CPU and the blitter changes subsequent render timing.
A specific faulty CPU instruction or DMA transition remains unconfirmed. The
foreground phase already diverges by 75 CCK relative to the clear's launch
before its first queued submission. The source of that earlier CPU/bus
phase difference and the full-pass drift that sustains the exit mismatch
remain open.

CopperScreen source is `a5a6ca4` with Copper68k 1.5.27 and opt-in
instrumentation. The reference is WinUAE 6.0.3 in PAL OCS cycle-exact
mode with the startup TOD rollover disabled. The debugger's broad history
captures truncate near the end. The first two music callbacks and the
first-render queue measurements lie in complete fields. These are
emulator comparisons. The reproducible evidence, scripts and guarded
instrumentation are retained locally under
`artifacts/demo-accuracy/rocklobster-voxel-drift-retained/`.
