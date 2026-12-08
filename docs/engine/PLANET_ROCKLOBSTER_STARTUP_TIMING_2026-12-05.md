# Planet Rocklobster startup timing, 2026-12-05

## The three-tick scene lead

The lead reported in the [earlier timing investigation](PLANET_ROCKLOBSTER_EARLIER_TIMING_2026-12-05.md)
already exists at the launch of the City fade, the effect immediately before
Polygons. Both runs follow the launcher call at `$C05B72` into `$C05C0C`.
That path loads the next file, depacks and relocates its hunks at `$C05C18`,
installs the alternate-effect pointer `$C7D80C` at `$C05C24`, and calls it
through `$C05C26`. The startup at `$C7D810` stores the framework pointer.

| Milestone | CopperScreen framework tick | WinUAE framework tick |
| --- | ---: | ---: |
| City returns to the launcher, which calls `$C05C0C` | `$32CF` | `$32D2` |
| City fade entry `$C7D810` | `$32D3` | `$32D6` |
| City fade stores its exit deadline at `$C7D844` | `$33C8` (value) | `$33CB` (value) |
| Polygons enters at `$C108F0` | `$33C9` | `$33CC` |

The native startup executes at completed field 13,296, physical line 91,
horizontal position 215. The reference watchpoints bracket the same entry and
the deadline store between snapshots `$32D5` and `$32D6`. The store uses the
live framework counter `$32D6`, as confirmed by subtracting `$F5` from `$33CB`.
The reference launcher watchpoints bracket the City return between `$32D2`
and `$32D3`; that row identifies the field boundary around the launcher path.
The loader never arms new disk DMA during that call in either capture.

The lead extends to City itself. At native tick `$2DD6` the launcher calls
the outgoing hook at `$C05C02`, then jumps into City at `$C0BEF0`. The reference
watchpoints bracket both transfers between `$2DD9` and `$2DDA`. City then sets
two relative deadlines, each three ticks apart between the runs:

| City deadline store | Offset added to `GetFrame` | CopperScreen | WinUAE |
| --- | ---: | ---: | ---: |
| `$C0BF16` to `$C0BFAC`, initial wait | `$32` | `$2E20` | `$2E23` |
| `$C0BF5A` to `$C0BFAE`, exit | `$4AB` | `$32CC` | `$32CF` |

Reference memory watches record both deadline stores. The exit value also
appears in both reference RAM snapshots immediately before the City fade.
The three ticks are already present at the transition into City. The cause
of that earlier transition difference remains open.

## The 222-clock CIA phase difference

The earliest captured divergence in the request that affects music occurs
during Kickstart boot. In WinUAE's fixed PAL A500 run, CIA-B TOD advances from
`$000FE5` at Lua snapshot 258 to `$00111E` at snapshot 259. Its alarm is zero
and the alarm interrupt mask is `$04`. In that interval ICR changes from
`$10` to `$F4` and Paula `INTREQ` from `$1000` to `$3000`. An independent DMA
history records `#B` at physical line 26, horizontal position 112. Its raw
history label 260 is a different observation from the Lua snapshot number.

WinUAE's middle-byte rollover comparator allows an alarm as the low 12 bits
carry through zero. A paired run retains the A500 preset values and disables
automatic chipset preset overrides with `chipset_compatible=-`. The two
controls then differ only in effective `cia_todbug`. With the rule on, the
snapshots reproduce the default capture. With it off, TOD still reaches
`$00111E`, ICR remains `$10`, and `INTREQ` remains `$1000`. Attempts with the
compatibility presets active kept the rule enabled and are excluded from the
comparison. See the [WinUAE 6.0.3 comparator](https://github.com/tonioni/WinUAE/blob/6030/cia.cpp#L781-L798)
and [preset application](https://github.com/tonioni/WinUAE/blob/6030/cfgfile.cpp#L9366-L9462).

The request is still in WinUAE's `INTREQ=$3020` immediately before the music
start. CopperScreen reports `$1030` at its enable strobe, with only disk FLAG
pending in CIA-B. At `$C06A20`, the player writes `$E000` to Paula `INTENA`.
WinUAE then vectors to `$C06724` and writes music tick 1 at `$C07C54` at
physical 62:189, before the first Timer A assertion. Turning off the
rollover rule leaves `INTREQ=$1020` before the enable and removes that immediate
callback. The compared Timer A counter snapshots agree across the two
reference configurations.

The first two Timer A assertions align by timer ordinal. WinUAE's raw
positions 61:134 and 61:23 normalize to native 61:131 and 61:20 by subtracting
three CCK. The first Timer A assertion in WinUAE advances tick 1 to 2, whereas
native's second Timer A assertion performs that transition. Comparing that same
callback first shows the **222 CPU clock** phase difference, 111 CCK. It is the
difference between one PAL field (142,102 CPU clocks) and the initial Timer A
period (141,880 CPU clocks). The matched-callback shift observed near Polygons
already exists at this second player tick. The two timer assertions alone would
hide it because they align by hardware ordinal.

A CopperScreen diagnostic control that latches Paula EXT once at `$C06A20`
also produces the immediate callback and preserves the exact first Timer A
assertion cycle. That control keeps City's launcher and City fade deadlines
three ticks early and scores 369/381 exact polygon images. It confirms the
callback mechanism independently of the scene lead. Physical CIA rollover
qualification remains open under [LWA-CIA-002](ISSUES.md).

The baseline capture uses Copper68k 1.5.27 with engine source `01ddca3`. The
13,310-field and 1,311-field observation runs match every qualified pixel
hash, clock and PC in their respective windows. The injected-request run
completes 14,050 fields. The [PAL TOD phase update](https://github.com/ilehtoranta/CopperScreen/commit/5f9324e09ffffb490fff182f7cba31b423aa5ed2)
also leaves the startup request absent in the two observation runs on `d20a6fe`.
Those runs match all 13,310 baseline image hashes, with cycle or PC differences
at two Kickstart fields, 110 and 111. The replay uses the qualified ADF, ROM
and PAL OCS profile. These are emulator
comparisons using local media, with diagnostics outside the production build.

Trace scripts, observations, hashes and the verification script are retained
locally at `artifacts/demo-accuracy/rocklobster-startup-retained/`. The retained
capsule excludes executable build outputs. Production code and package pins
are outside this documentation change.
