# Planet Rocklobster polygon raster follow-up, 2026-12-05

All eleven residual polygon images are explained by the arrival times of the
guest's CPU palette writes. A reconstruction using the captured bitplane words,
palette values and write positions reproduces **all 2,198 differing pixels**,
with zero prediction errors in either image. The source of the earlier execution
phase differences remains unqualified. The unmodified replay remains **370/381**
exact images; this investigation establishes a cause, rather than a new timing fix.

This follows the [polygon CPU correction](PLANET_ROCKLOBSTER_POLYGONS_2026-12-04.md)
and [Copper68k 1.5.27 release validation](COPPER68K_1_5_27_RELEASE_2026-12-04.md).
Source `6fc42ac`, published CPU 1.5.27 and the existing qualified PAL A500 OCS
profile are used: 68000, Agnus 8371/Denise 8362, 512 KiB Chip plus 512 KiB slow,
Kickstart 1.3, protected original ADF, no input/Fast RAM/RTC, 908 by 313 output.
ROM/media hashes are unchanged from the release record.

## The visible divergence

The loaded executable writes colours 9-14 directly to `$DFF192-$DFF19C` at
`$C116D4`. These writes occur during visible scanout after polygon rendering
and the sync check, before paging. The palette values and order agree between
the paired executions. Different arrival times expose the old colour for a
different portion of a polygon face.

The doubled rows of each reference screenshot are byte-identical. Normalization
to 708 by 284 therefore does not select different content from alternate rows.
The differences occupy narrow colour bands within aligned polygon outlines.

| Reference label | Nearest native field | Differing pixels | Palette-only prediction errors |
| ---: | ---: | ---: | ---: |
| 13,879 | 13,876 | 144 | 0 |
| 13,883 | 13,880 | 766 | 0 |
| 13,887 | 13,884 | 2 | 0 |
| 13,967 | 13,964 | 36 | 0 |
| 13,969 | 13,966 | 298 | 0 |
| 13,976 | 13,973 | 16 | 0 |
| 13,978 | 13,975 | 146 | 0 |
| 14,029 | 14,026 | 170 | 0 |
| 14,031 | 14,028 | 340 | 0 |
| 14,033 | 14,029 | 24 | 0 |
| 14,038 | 14,035 | 256 | 0 |

For label 14,033, the nearest native image is the preceding presentation field,
which contains no palette update; the reference updates during its displayed
field. A fixed screenshot-field offset is not used as a hardware clock mapping.

## Discriminating evidence

Separate diagnostic builds log accepted bitplane words, CPU transfers, DMA writes
and custom-register writes. Reference DMA history comes from the same retained
WinUAE 6.0.3 binary and profile used for the earlier comparisons. The full capture
verifies **4,525 requested history windows**, retaining 176,686 unique transfers.

Matching bitplane addresses and values in the first three cases establishes the
beam mapping: native line equals reference history line; native CCK equals its
history hpos minus three. The history's separate virtual vertical label is not
used for that mapping. On this basis, the first two palette batches are about
572 and 898 CCK late, respectively; the third is 12 CCK early.

The reconstruction decodes the captured four-plane words into palette indices,
uses the native palette history for initial values, and applies each execution's
actual palette writes at its measured beam positions. Unchanged background pixels
are retained. It predicts both captured images and the complete difference mask
for every table row, including the two-pixel case. Assertions check zero errors
and the original residual count in every case. This is a diagnostic reconstruction;
the framebuffer, guest and golden outputs are not changed.

The offset already exists before the palette routine: 70 matched earlier CPU
Chip-RAM writes in the first case remain roughly 570-575 CCK late. The next two
cases also retain their earlier rendering phase through the palette writes.
The remaining investigation therefore belongs before palette publication; these
captures do not justify adjusting Denise colour latency or bitplane fetch timing.

## Music interrupt phase control

The independent CIA-B music interrupt is a demonstrated contributor. In one
paired field, reference level-6 vector reads occur around line 147, while native
reads occur around line 217. Both select the music handler at `$C06724`.
Their different placement and handler work interrupt the polygon loop at different
points. The timer-A latch agrees at `$3350` (13,136), and paired counter snapshots
show about 32,000 CPU clocks of phase difference. This observation does not
establish a CIA period defect or locate the original phase divergence.

A separate control uses the frozen public-package engine and adjusts only the
live CIA-B timer-A epoch by **-32,000 CPU clocks** after native field 13,860.
Its latch and control remain unchanged. The preceding 13,860 fields match the
qualified replay exactly. The control changes the colour bands, but yields
**369/381** exact images, leaves all eleven original labels unmatched and adds
label 13,980. It is not a correction. Timer phase alone does not establish a
complete explanation of the upstream execution differences; music state,
interrupt service work and CPU/DMA contention remain to be aligned.

## Newer CPU controls

The concurrent Rampage investigation supplied local development packages
`1.5.28-dev.immediate-tail.1` and `1.5.28-dev.short-alu-ipl.1`, covering the
long-immediate tail correction and register-ALU IPL sampling respectively.
Each is replayed through the frozen qualified engine using its NuGet package
boundary, with loaded CPU and engine DLL hashes recorded.

Both complete 14,050 fields and retain **370/381** exact polygon images with
the same eleven unmatched labels. The immediate-tail build changes no field's
pixel hash, while 222 cycle/PC observations change. The short-ALU build changes
62 pixel hashes and 1,937 cycle/PC observations over the complete early replay;
its changes do not resolve this residual set. Neither candidate changes a pixel
hash in native fields 13,620-14,050. These are bounded consumer checks of private
candidate binaries, not new release qualification. Their package and
assembly metadata retain the earlier baseline source identity; the evidence
records the actual payload SHA-256 rather than inferring source identity from it.

## Validation and disposition

Each of three unmodified diagnostic replays matches the qualified baseline at
**all 14,050 fields**, including pixel SHA-256, canonical CPU cycle and PC. All
finish without a CPU halt or unsupported feature. The final diagnostic and phase
consumer builds pass with zero warnings/errors. The independent all-eleven
palette predictor passes every assertion.

Instrumentation is confined to the diagnostic build and removed from the source
worktree after capture. Production engine behaviour and the 1.5.27 CPU pin are
unchanged. No physical A500 timing, throughput or allocation qualification is
claimed. The release's historical 119/120 full-demo result is not rerun here.

Local evidence is retained in
`artifacts/demo-accuracy/planet-rocklobster-raster-retained/`: the verified evidence
capsule, manifest/proof, comparison scripts, diagnostic patch and consumer source,
DMA/CPU traces, timer snapshots, captures and phase-control results. Guest media
and build artifacts remain local. Temporary builds and the task worktree are
removed after the findings are committed.
