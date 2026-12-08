# Planet Rocklobster Voxel initial-clear timing, 2026-12-05

## Where the 75 color clocks accumulate

The [queued-blit investigation](PLANET_ROCKLOBSTER_VOXEL_QUEUE_TIMING_2026-12-05.md)
found an extra 75 color clocks (CCK) of CPU phase separation between the
first `BLTSIZE=$3228` clear and the first queued `BLTSIZE=$FA01`.
In the published Copper68k 1.5.27 replay with the music ordinals paired,
CopperScreen starts the clear 10 CCK earlier and reaches the queued write
85 CCK earlier. Both clears take the same time to write 8,000 words.
WinUAE 6.0.3 positions use the established three-CCK normalization.

| Latest paired CPU access through raster line | CopperScreen lead | Accumulated since clear launch |
| --- | ---: | ---: |
| Clear launch (2:133 vs 2:143) | 10 | 0 |
| 14 | 14 | 4 |
| 19 | 31 | 21 |
| 24 | 51 | 41 |
| 29 | 68 | 58 |
| 39 | 85 | 75 |
| 49 | 94 | 84 |
| 79 | 93 | 83 |
| First queued write (89:65 vs 89:150) | 85 | 75 |

A diagnostic delay of 10 CCK before the clear's size write places it at
2:143 on both replays. With 1.5.27, this changes the first queued write to
89:130 and leaves 20 CCK of extra separation. Neighboring 8- and 12-CCK
delays also reach 89:130. The CPU crosses different DMA slots when its
launch phase changes, so the endpoint moves by more than the inserted
delay.

## Two MC68000 instruction timing defects

**At 15:19, `ANDI.L #$FF,D4` at `$C19960` finishes its final refill.**
Both runs fetch `$C19968` at the same beam, after waiting for DMA.
Copper68k 1.5.27 loses the four internal CPU clocks after that contended
refill. The following instruction fetches `$C1996A` at 15:22 instead of
15:24. The existing [Copper68k immediate-tail correction](https://github.com/ilehtoranta/CopperMod/commit/e6bd9efe307ad75641a5d61893f242d692c86ab1)
restores those clocks. The development package moves that fetch to 15:24
and extends the exact CPU access prefix from 1,307 to 1,425 transactions.
[WinUAE cycle-exact ANDI.L handler](https://github.com/tonioni/WinUAE/blob/6030/cpuemu_13.cpp#L3726-L3762)

**At 16:162, after fetching `$C19A44`, `ADDA.W -(A4),A6` at
`$C19A42` is next.** The immediate-tail-only build reads `$C198E0` at
16:164. WinUAE reads it at 16:166. Copper68k places the predecrement
calculation clocks after the operand request. Under contention, the
two-clock correction to the request also changes which DMA slot can
grant it. The same word-sized address arithmetic path can absorb four
post-refill clocks into a wait. The [Copper68k correction](https://github.com/ilehtoranta/CopperMod/commit/42cc9e4fbf15c915fe1b25a24501968879730732)
places the predecrement and indexed calculation clocks before the first
transfer and retains the internal tail after the refill for memory-source
`ADDA.W` and `SUBA.W`. It moves this operand read to 16:166.
[WinUAE ADDA.W predecrement](https://github.com/tonioni/WinUAE/blob/6030/cpuemu_13.cpp#L72939-L72994)
[WinUAE SUBA.W predecrement](https://github.com/tonioni/WinUAE/blob/6030/cpuemu_13.cpp#L60338-L60391)

## Verification

| Replay | Clear starts | First queued write | Extra lead since clear |
| --- | ---: | ---: | ---: |
| Copper68k 1.5.27, music paired | 2:133 | 89:65 | 75 CCK |
| Copper68k 1.5.27, clear also aligned | 2:143 | 89:130 | 20 CCK |
| Immediate-tail development package, clear aligned | 2:143 | 89:130 | 20 CCK |
| Both fixes, normal replay | 2:133 | 89:130 | 10 CCK |
| Both fixes, clear aligned | 2:143 | 89:150 | 0 CCK |
| WinUAE, startup TOD rollover disabled | 2:143 | 89:150 | |

With the fixed package and matched clear launch, all **7,828 CPU accesses**
agree in type, address, value and beam through the first queued size
write. The busy read uses only its documented status bit. All **8,000
blitter destination writes** agree in address, value and beam, ending
at 79:83. This interval precedes either run's first music callback.

The normal patched replay runs 5,080 fields and checks the Voxel threshold
304 times, exiting at interrupt **1,203**, the same count and number of
passes as WinUAE with startup TOD rollover disabled. 275 of the 304 sampled
counter values agree. The immediate-tail-only control performs 303
checks and exits at 1,202. The normal patched replay's audio callback
falls in Voxel interrupt 2 without a startup hold.

All six new CPU regression cases fail on the parent and pass with the
correction across scalar, kind-table and packed dispatch. The filtered
MC68000 and interpreter suite passes 1,541 tests with two optional tests
skipped. A Release CopperScreen solution build and the separate engine
diagnostics pass against the same local development package. The engine
suite passes 1,748 tests with seven optional tests skipped.

The engine baseline for the replays is CopperScreen `167d19e` with
opt-in tracing. The test package is Copper68k
`1.5.28-dev.voxel-address.1`, built from `42cc9e4`. Its source includes the
immediate-tail correction and the upstream short-register ALU IPL
sampling change. The app now uses the [public Copper68k 1.5.28 release](COPPER68K_1_5_28_RELEASE_2026-12-05.md). Captures, fixture metadata, and the proof
script are retained under
`artifacts/demo-accuracy/rocklobster-voxel-clear-retained/`.
