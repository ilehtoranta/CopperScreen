# A500 issues and limitations

The [1824 Overture closing-screen investigation](#1824-overture-closing-screen)
traces the blank ending under the 1 MiB Chip RAM profile to the demo’s
depacker overlapping its AmigaDOS task stack. The local ADF repair moves
the stack clear of the unpacked image.

The [Expiration cube investigation](#expiration-cube-vblblitter-race) reproduces
a race in the demo between its foreground blitter wait and its vertical blank
handler. The one-shot wait retry was a diagnostic control.

The [Planet Rocklobster polygon follow-up](PLANET_ROCKLOBSTER_POLYGONS_2026-12-04.md)
identifies an indexed `MOVE.W` destination timing defect in the shared CPU.
The correction, published in Copper68k **1.5.27**, reproduces both reported polygon images
and 370/381 dense reference images; eleven dense polygon images remain open.
That revision completes the full demo with 119/120 standard reference images
exact. See its [release validation](COPPER68K_1_5_27_RELEASE_2026-12-04.md) and
the report for remaining unqualified physical bus phases.
The [remaining raster investigation](PLANET_ROCKLOBSTER_RASTER_2026-12-05.md)
reproduces all 2,198 residual pixels through measured CPU palette-write timing.
The [earlier timing follow-up](PLANET_ROCKLOBSTER_EARLIER_TIMING_2026-12-05.md)
locates the three-tick scene lead in the preceding effect's computed exit deadline.
A smaller matched-framework CIA phase offset is already present after music startup
and stays stable through the tempo changes. Diagnostic deadline/scene and timer
controls reach 379/381, with one original and one newly unmatched image. Their earlier
execution origin remains open; no additional hardware timing adjustment is established.
The [startup trace](PLANET_ROCKLOBSTER_STARTUP_TIMING_2026-12-05.md) follows the
scene lead back through City and City fade. A separate boot-time CIA-B TOD
rollover leaves EXT pending in WinUAE, adding a callback at music enable.
The 222-clock phase difference first appears when pairing timer-driven music
callbacks by player tick. Physical rollover qualification remains open.
The [City handoff trace](PLANET_ROCKLOBSTER_CITY_HANDOFF_2026-12-05.md) places
the lead before City loads. Voxel adds two ticks at its foreground exit
poll, and the last three track reads narrow the inherited lead. A controlled
City load at the reference framework tick reaches its City entry bracket.
The [Voxel exit trace](PLANET_ROCKLOBSTER_VOXEL_EXIT_2026-12-05.md) verifies
the actual compare reads and the different foreground pass counts. It places
the first large phase separation at a music IRQ and the following queued
blit opportunity. Controls for the initial music phase leave both exit
counts intact. The [queue timing follow-up](PLANET_ROCKLOBSTER_VOXEL_QUEUE_TIMING_2026-12-05.md)
pairs the music by callback and Voxel interrupt count. The first large phase
split then occurs before either music callback, when a busy poll skips the
third queued blit for one render column. Advancing that job changes the first
threshold poll while leaving the final 1,201 versus 1,203 counts intact.
The isolated CPU and B+C+D replay agrees at the same launch beam. The
[initial-clear trace](PLANET_ROCKLOBSTER_VOXEL_CLEAR_TIMING_2026-12-05.md)
identifies MC68000 immediate-tail and word address-arithmetic bus timing
defects. With the corrected development CPU package and matched clear
launch, all CPU and destination slots agree through the first queued
blit. The normal patched replay exits Voxel after 304 passes at 1,203.
CopperScreen now pins Copper68k **1.5.28**. The [public-package replay](COPPER68K_1_5_28_RELEASE_2026-12-05.md)
matches all 5,080 fields of the qualified Voxel replay.

Updated 2026-09-19 for accepted `67c13f6`, the current OCS gap audit and the
ERSY optimization follow-up, accepted on 2026-09-19 with a scoped hires
performance exception recorded in [PERFORMANCE.md](PERFORMANCE.md).
Storage acceptance remains incomplete; see [STORAGE.md](STORAGE.md).
The [experimental CD32 profile](CD32.md) has synthetic board, media and input
coverage. The CD32 qualification matrix tracks the open WinUAE parity work.
The 2026-11-24 native replay uses the verified Amiga Forever 40.60 ROM pair
and [Retroguru's Sqrxz disc](https://www.sqrxz.de/sqrxz/), ISO SHA-256
`F3ECFD7F9D8840EE80F59E8EEE3DEE757E3F6E8498B6CD2C9480A3AFE030C988`.
The stock PAL and NTSC profiles reach the Sqrxz title after the Akiko EEPROM
strobe correction. The [Sqrxz boot timing investigation](CD32.md#sqrxz-boot-timing)
records the earlier guest reboot and the remaining ROM execution timing gap.
An earlier NTSC replay reproduced a host spin when the
bounded output deadline expired mid-rasterline. The clock now waits for the
line boundary that retires that output. The corrected PAL and NTSC replays
each completed 1,900 fields.
The [Alien 3 NTSC intro audio comparison](CD32.md#ntsc-intro-audio) traces
the Paula ring starvation to EC020 instruction and bus timing. The
CopperScreen Release build with published Copper68k 1.5.13 restores the
affected passage in a stock NTSC replay against WinUAE 6.0.3. The follow-up
traces the short gaps to NTSC write/playback drift in the guest's PCM ring.
Published Copper68k 1.5.15 removes two multi-field gaps and reduces the
longest later gap to two fields. WinUAE's area-averaged reference accounts
for most of the quiet-cue peak difference. Later gaps, small stereo
differences and full decoder timing parity remain open.

**Alien 3 tick 2526 is deferred.** The
[stock NTSC stereo regression check](CD32.md#stock-ntsc-stereo-regression-check)
retains four near-silent samples per channel at tick 2526, clear windows
at 2529, 2532 and 2535, and zero early samples. Reopen with a repeatable
physical NTSC CD32 onset capture or a hardware-backed test that explains
the missed Paula fetch.

The [CD buffer and task trace](CD32.md#first-cd-buffer-return-and-late-read-wakeup)
places both first buffer returns after LBA 416 around movie tick 50.
An Akiko response during an Exec task switch delays the later LBA 2081
read by a field. A scanline-timed response removes that wait and increases
the stereo gaps earlier in the passage. The [paired PCM and sector-copy
traces](CD32.md#effect-of-the-earlier-akiko-response-on-the-pcm-ring) show
the tick 2532 decoder starting 4.32 ms later when more CD copies run before
it. The [sector backlog trace](CD32.md#sector-backlog-before-movie-tick-2532)
identifies the earlier video return and task preemption that let WinUAE
drain LBAs 2093–2095 sooner. Giving a pending CPU bus request priority over
sector DMA clears both target windows in a local Release candidate and
introduces a window at tick 2526 in each channel. The follow-up sector
clock and command timing correction clears all three one-millisecond
windows in both channels in the [Release replay with published
Copper68k 1.5.16](CD32.md#copper68k-1516-release-verification).
The [sample deadline trace](CD32.md#tick-2526-sample-deadline) ties the
remaining four samples in each channel to one pair of Paula DMA reads
that precedes the decoder's writes. The [CIA bus timing trial](CD32.md#cd32-cia-bus-timing-and-the-level-2-interruption)
avoids a level-2 interrupt during that refill and introduces a gap at tick
2535, where the ROM handles LBA 2102 just after vertical blank.
The [sector phase trace](CD32.md#lba-2102-and-the-vertical-blank-boundary)
attributes the boundary crossing to the later movie boot phase. Restoring
the control phase reduces the tick 2535 gap to four samples per channel
with the CIA trial still enabled. The [decoder startup trace](CD32.md#decoder-startup-after-restoring-the-lba-2102-phase)
ties the remaining delay to CIA register accesses. A CPU timing trial
recovers 28 of the 178 motherboard cycles and still misses the Paula
deadline. The stock Release rerun reproduces the four-sample miss at
tick 2526 in both channels, with no misses at ticks 2532 and 2535.
The [CIA synchronization trace](CD32.md#cia-synchronization-waits-at-tick-2535)
accounts for the remaining 150 clocks and shows where ROM fetches push
CIA reads past their synchronization point. Allowing CPU execution
during bus release introduces an early signal at tick 2526.
The [Paula and CD worker trace](CD32.md#early-pcm-with-split-cia-release-at-tick-2526)
ties that signal to LBA 2081 interrupting after the decoder's initial
writes. Advancing that sector in the diagnostic replay replaces the
early signal with a gap because the decoder resumes too late to meet
the refill deadline.
The [LBA 2081 instruction trace](CD32.md#rom-and-cpu-timing-before-the-lba-2081-copy)
attributes most of the pre-copy delay to ROM fetch timing. Shorter ROM
fetches recover 1,819 motherboard clocks in a controlled trace, with
847 still outstanding and stereo regressions in the trial.
The [blocking read follow-up](CD32.md#cpu-bus-waits-after-the-rom-timing-correction)
removes a second charge on the long register loads and recovers another
136 clocks in the fixed-boot trace. The [instruction timing and bus completion follow-up](CD32.md#instruction-timing-and-write-completion-before-the-lba-2081-copy)
recovers a further 126 clocks in that trace, with 585 remaining. The
status-register timing trials regress the stereo replay at fixed WinUAE
positions. The stock Release replay reproduces four near-silent samples
per channel at tick 2526 and zero at ticks 2532 and 2535. Grouping the
[posted stores with the next instruction](CD32.md#register-transfer-boundaries-in-the-remaining-lba-2081-delay)
reduces two apparent per-instruction losses to 5 and 3 clocks for the
respective groups. Moving `MOVEM.L` load setup before the bus reads changes
their phase and still regresses the stereo replay. The [blocking operand read trials](CD32.md#blocking-operand-reads-before-the-lba-2081-copy)
recover another 38 clocks in the fixed-boot trace. Changing both
instruction groups together moves the tick 2526 onset early and
reintroduces a gap at tick 2535. Correcting immediate logical status
timing recovers another 16 clocks in that diagnostic, leaving 531.
The [cached instruction trace](CD32.md#cached-instruction-timing-before-the-lba-2081-copy)
recovers 18 clocks with the narrower word-shift change, leaving 513 in
the fixed-boot trace. The development Release replay preserves the same
four low samples per channel at tick 2526. The broader branch and quick
instruction overlap trial shifts the onset four samples early.
The [exception-return and arithmetic trace](CD32.md#exception-returns-and-displacement-arithmetic-before-the-lba-2081-copy)
recovers 15 more clocks with the combined CPU transfer changes, leaving
498 in the controlled replay. Both stereo channels retain the four
near-silent samples at tick 2526 and stay clear at ticks 2532 and 2535.
The [posted subroutine-call trial](CD32.md#posted-return-address-writes-before-the-lba-2081-copy)
recovers four clocks in the fixed-boot trace and reintroduces a stereo
gap at tick 2535. The [displacement AND correction](CD32.md#displacement-and-timing-and-multiply-prefetch-before-the-lba-2081-copy)
recovers eight clocks with the same audio onset, leaving 490 in the
controlled trace. The multiply-prefetch trial moves the four quiet
samples to tick 2529.
The [successor-fetch trace](CD32.md#successor-fetch-ordering-in-the-490-clock-trace)
finds 15 waits where the instruction could use its fetched word before
later bus work finishes. Correcting those waits in the diagnostic
preserves the 490-clock difference. Limiting prefetch to the first
successor longword during word multiply keeps tick 2529 clear and plays
four samples early per channel at tick 2526.
The [ERSY and Paula trace](CD32.md#boot-raster-phase-and-the-early-stereo-pair-at-tick-2526)
ties the early playback to the preceding ring words reaching Paula
before its reads. Earlier Kickstart ERSY release shifts the DMA slots
before audio starts. Restoring the control phase in a diagnostic keeps
tick 2529 clear and still plays three samples early at tick 2526.
The [Kickstart beam polling trace](CD32.md#beam-polling-before-the-cia-countdown)
locates 2,287 excess clocks before CIA setup. Accounting for the VHPOSR
read and cached branch overlap reduces this to 55 clocks, with the CIA
countdown already within 28 clocks of WinUAE. The change shifts downstream
DMA deadlines and still fails the stereo checks at ticks 2529 and 2535.
The [sector acknowledgement trace](CD32.md#sector-acknowledgement-before-the-decoder)
places both delays before the decoder, during vertical-blank work.
The [CD32 TOD trace](CD32.md#cia-time-of-day-clocks-during-external-sync)
also shows that stopping both CIA TOD clocks with the beam makes
Kickstart select the longer timer.device E-clock routine. Restoring
the strobes changes the boot read schedule with the published CPU.
The [sector phase trace](CD32.md#sector-phase-with-the-tod-clocks-running)
finds that the ROM acknowledges LBA 2102 before vertical blank.
Exec then runs `input.device` during the decoder's DMA window.
The experimental sector timing changes still miss the stereo
reference at one or more ticks.
The [input timer trace](CD32.md#input-timer-rearm-during-cd32-boot)
locates the phase change at boot, when `input.device` waits on
the CD32 boot UI semaphore and then calls `WaitTOF` before
submitting its next E-clock timer request.
The [boot UI trace](CD32.md#boot-ui-semaphore-and-the-flipper-exit)
ties the later intro to the `Flipper` task's three-field signal
polling interval. WinUAE observes the same interval. The shorter
CopperScreen control handoff depends on the earlier animation phase.
The [tick 2526 deadline trace](CD32.md#tick-2526-deadline-with-the-flipper-phase-fixed)
confirms that both DMA requests were pending before horizontal sync.
The writes miss the reads by 82 and 94 clocks. The uninterrupted
decoder loop is already slightly faster than the matching WinUAE
trace, leaving startup and interrupt placement to account for
the missed deadline.
The [CIA-A Timer B trace](CD32.md#cia-a-timer-b-at-tick-2526) confirms
that the stock interrupt suspends the decoder before Paula's reads.
WinUAE services Timer B later in the same field. The reload
correction preserves the four Flipper milestones and leaves the
stereo gap. Reproducing WinUAE's late interrupt phase in a
diagnostic makes the cue begin early in both channels. The
Timer B rollover also takes a longer Kickstart vector in CopperScreen.
The [early-cue trace](CD32.md#why-the-winuae-timer-b-phase-plays-the-cue-early)
identifies three preceding word pairs that Paula fetches before the
intended onset. Moving LBA 2081's DMA earlier leaves the nine early
samples if the interrupt stays late. Moving its interrupt with the
transfer stalls the decoder long enough to miss 96 samples per channel.
The [full LBA 2081 pause trace](CD32.md#lba-2081-interrupt-through-decoder-resume)
measures 12,878 clocks in CopperScreen and 9,024 in WinUAE.
Most of the excess precedes the payload copy or lies in the
dispatch back to the decoder. The final exception return takes
26 clocks in both traces. The current decoder entry leaves
insufficient time even with the reference interrupt duration.
The [decoder entry trace](CD32.md#decoder-entry-after-the-lba-2081-command)
puts the 23-line difference before the staging copy. In the
line-24 WinUAE run, the ROM has already armed the read at vertical
blank. CopperScreen is still processing the command and its
response. Advancing only the ROM command path preserves the
Flipper timestamps and makes the cue play early, while a faster
transmit trial moves response interrupts into the movie task.
The [cached-sector trace](CD32.md#cached-sectors-before-the-lba-2081-arm)
follows the arm back to the preceding video return. Stock CopperScreen
enters the 32 KiB read 67 scanlines later, crosses vertical blank
before the first cached copy and takes 19,258 extra clocks between
the first and last copy entries. Accelerating this ROM path alone
leaves the first sector arrival fixed and plays the cue early.
The [preceding video trace](CD32.md#vertical-blank-preemption-in-the-preceding-video-decode)
attributes 18,302 clocks to the longer vertical-blank pause. The
E-clock request is due in CopperScreen and Exec dispatches
`input.device`. The matched WinUAE deadline is still in the future.
Moving the wakeup by one field makes the video return earlier and
puts `input.device` in the following cached copy burst.
The [input phase trace](CD32.md#input-timer-phase-from-boot-to-the-intro)
finds seven fields between E-clock requests in both emulators through
the intro. The phase differs from the first movie requests and varies
across cold WinUAE boots with different movie start fields.
The [early interrupt timing trace](CD32.md#timing-of-the-earlier-lba-2081-interrupt)
locates 2,624 of the 3,812 excess clocks before the sector copy and
972 after it. CopperScreen and WinUAE execute the same interrupt
and worker path through the start of the copy.
The [shortened interrupt trace](CD32.md#remaining-timing-in-the-shortened-lba-2081-interrupt)
locates the remaining 1,338 clocks in the worker, payload transfer,
and movie task dispatch. The sampled arithmetic and register-restore
intervals account for part of the remaining pre-copy time.
The [combined interrupt trace](CD32.md#the-932-clock-residual-after-combining-the-timing-trials)
places the largest remaining interval before the copy and records
distinct costs in the CD worker, transfer loop, and decoder return.
The [Paula deadline trace](CD32.md#decoder-writes-at-the-tick-2526-paula-deadline)
measures both CPU interruptions, compares the decoder at the same
instruction boundaries and establishes the write margin on stock NTSC.
The [ROM timing trials from reset](CD32.md#five-clock-rom-timing-from-reset)
move the first boot read and Flipper's shutdown handoff, and
regress the stereo comparison beyond tick 2526.
The [stock Timer B budget](CD32.md#stock-timer-b-interrupt-budget-at-tick-2526)
measures the 192- and 188-clock misses against accepted Paula
requests and records the common timer.device prefix before the
guest interrupt paths diverge.
The [rollover vector trace](CD32.md#timer-b-rollover-vector-selection)
connects the longer path to the held-beam CIA-A TOD probe and
records the shared selection of the rollover and vertical-blank
vectors in both emulators.
The [Chip RAM grant trace](CD32.md#chip-ram-grants-after-the-shorter-timer-b-rollover)
shows both decoder stores arriving after Paula's fetches even
before bitplane DMA adds another 16 clocks to the right store.
The [matched decoder checkpoints](CD32.md#decoder-progress-before-the-tick-2526-stores)
measure the smaller budget from decoder entry to Paula's fetch
and locate 446 clocks of the remaining delay across the
transition into active display DMA.
The [CD worker timing trace](CD32.md#cd-worker-timing-before-decoder-entry-at-tick-2526)
follows the video return through the LBA 2081 arm in one WinUAE
run. The work between cached-sector payloads accounts for 16,066
of the approximately 19,000 extra clocks in that copy burst.
The [inter-copy bus budget](CD32.md#bus-budget-between-cached-sector-copies)
accounts for the ROM refills, Chip RAM grants and register
writes across all 13 intervals. The nominal ROM transfer
difference accounts for 9,880 clocks at the same refill count.
The [remaining inter-copy trace](CD32.md#the-6104-clock-inter-copy-remainder)
measures 2,356 excess clocks in six intervals with no bitplane or
Copper waits. Posted payload stores occupy the first 30 clocks of
the apparent register restore in the matched LBA 2073 interval.
The [LBA 2069 Timer B trace](CD32.md#cia-a-timer-b-and-the-lba-2069-copy)
places the extra interrupt in the gap between LBA 2069 and 2070
after two CPU trials move the copy burst into the next NTSC field.
The [stock write deadline trace](CD32.md#stock-paula-fetch-and-decoder-write-deadlines)
places the two low-byte CPU requests 191 and 188 clocks after
the first Paula fetches. Neither request waits on another DMA owner.
The [full Timer B service trace](CD32.md#full-timer-b-interrupt-service-and-return)
finds the same rollover vector in WinUAE and CopperScreen, with
640 extra clocks across 111 shared instruction intervals and a
148-clock Exec reschedule check on the CopperScreen path.
The [matched bus activity](CD32.md#bus-activity-in-the-640-clock-matched-difference)
accounts for 1,149 clocks of serialized transfers and 265 clocks outside
transfers. It groups the prologue's posted stack writes with the following
ROM fetch so those writes can be traced across the instruction boundary.
The [ROM fill trace](CD32.md#rom-longword-fills-in-the-445-clock-estimate)
counts 89 complete aligned fills in the matched intervals and identifies
the Chip RAM trampoline that displaces two ROM cache lines.
The [Flipper startup trace](CD32.md#the-earlier-flipper-handoff-starts-in-the-kickstart-checksum)
finds the first large timing shift in the cache-disabled Kickstart checksum.
The eight-field lead is present by the first Flipper signal.
The [cache-enabled startup trace](CD32.md#from-the-cache-enable-to-flippers-five-field-advance)
preserves the checksum and finds the first timing difference immediately
after cache enable. The CD and UI phases move early enough for the stop
request to miss Flipper's current signal check.
The [queued ROM trace](CD32.md#why-the-younger-fetch-rule-recovers-zero-clocks-at-tick-2526)
finds zero eligible younger-fetch waits in the Timer B handler.
The [decoder return and grant trace](CD32.md#decoder-return-and-chip-ram-grants-after-the-eor-credit)
places the first Paula reads during the preceding byte's stack return.
Both final writes reach arbitration after the corresponding Paula fetch.
The [matched decoder block trace](CD32.md#decoder-entry-sets-the-preceding-rts-phase)
places most of the preceding return's phase difference before decoder entry.
The [OCS completion record](OCS_COMPLETION.md) retains earlier evidence and scoped
performance exceptions. Scope is the [supported PAL A500 profiles with OCS/ECS Denise](../../CopperMod.Amiga.Lightweight/README.md).
This is a focused follow-up register, not an exhaustive emulator conformance audit.
The retired [minimal floppy firmware](MINIMAL_DISK_BOOT.md) had a separately
bounded service contract. Bundled builds now default to the
[standalone CopperStart Mini ROM](../COPPERSTART_APP.md#copperstart-mini-bundle).
The 2026-11-03 model extension verifies guest boot/services on standard PAL A500+
and A1200, including a 3,000-field Desert Dream startup on both. Arte's A1200
`disk FIFO overrun timing` stop was traced to Copper SKIP bypassing illegal-MOVE
protection. Checking protection before suppressing the write fixes the unwanted
ERSY write and the downstream overrun; the original disk now completes 3,000
fields with animated output and audio on A1200. The subsequent
[full Arte replay](MINIMAL_DISK_BOOT.md#arte-full-a1200-replay--2026-11-03) verifies
the ending credits and automatic restart on A1200 and A500+, with 40,000 fields
per profile and no captured CPU exception or fault; no further fix was needed.
See the
[Copper SKIP follow-up](MINIMAL_DISK_BOOT.md#arte-a1200-copper-skip-correction--2026-11-03)
for evidence and limits. It is separate from the historical A500 exception below.
The [Arte minimal-boot investigation](ARTE_MINIMAL_BOOT_CRASH_2026-10-08.md)
reproduces SOS exception 3 after 22,008 completed fields; native Kickstart 1.3
progresses through 40,000 fields on the same engine/media. The firmware's nonzero
RAM location zero led an empty guest list into ROM code; initialization now clears
that sentinel, with a discriminating regression and all 18 minimal-boot tests
passing. Corrected minimal boot also completes 40,000 diagnostic fields with no
captured address exception or unsupported-feature stop. The separately reported
Avalonia/CLR termination remains open.
For the broader ECS/AGA, CPU, storage and host transition, see the
[product completion roadmap](ROADMAP.md), which separates missing implementation
from verification and integration work.

Native A500 Kickstart 3.1 (v40.63) is available as of 2026-09-30, with bounded
68000 Workbench 3.1 floppy boot and desktop-session parity at 0 and 2 MiB Fast RAM.
See [the floppy boot record](KICKSTART_31_2026-09-30.md) and the subsequent
[native FFS hard-disk boot/write/reopen correction](KICKSTART_31_HD_2026-09-30.md).
The [Agnus/Chip RAM follow-up](AGNUS_CHIP_RAM_2026-10-01.md) adds explicit PAL
8371, 8372A and 8375 (318069-10) layouts. The subsequent
[ECS display record](ECS_DISPLAY_2026-10-01.md) adds explicit 8373 Denise,
SuperHires, DIWHIGH, programmable timing and DOFF. The [initial AGA profile](AGA_INITIAL_2026-10-01.md)
adds native PAL A1200 boot and eight-plane RGB24 output. The
[HAM/dual-playfield follow-up](AGA_HAM_DUAL_2026-10-01.md) implements HAM6/HAM8
and two four-plane playfields in all three resolutions, with native stock HAM
screens and a programmed DPF probe. The [sprite follow-up](AGA_SPRITES_2026-10-01.md)
adds 16/32/64-bit DMA, 140/70/35 ns sprite output, fine positions, palette banks
and eight-plane collisions, with original native probes. The [palette/scan-doubling
follow-up](AGA_READBACK_SCAN2_2026-10-02.md) adds RDRAM, BSCAN2 and SSCAN2 with
original native guest readbacks and pixel checks. CPU/Copper page-mode sprite bus residue, active sprite
resolution/fetch transitions, combined HAM/DPF, nonstandard HAM/DPF modes, physical genlock,
A2024 external scan conversion and the 68060 OS/FPU validation remain open.
Palette readback electrical bus residue, active scan-control/position rewrites
and physical scan-doubled monitor timing also need independent hardware evidence.
Stock NTSC/VGA-driver coverage needs a supplied Storage/monitor-driver fixture.
The [ECS-required media replay](ECS_REQUIRED_MEDIA_2026-10-01.md) covers Final
Fight: Enhanced — Final Edition's opening level, 2 MiB Chip RAM and ECS border
blanking with matching normal/scalar captures and OCS Denise/1 MiB controls.
Third-party SuperHires/programmable-raster coverage remains open.
The 8373 SuperHires output path decodes palette pairs (0, 2) and (1, 3),
combines hires sprite samples per four-pixel group, and clocks collision
inputs at lores speed. Sprites 4–7 retain lores collision timing with their
color output disabled. The diagnostics cover the four-pixel order, sprite
priority and attachment, and CLXDAT sampling. Exact priority and collision
edges on a physical 8373 remain open. The
[WinUAE SuperHires research](https://github.com/tonioni/WinUAE/commit/24abfe8cb8458ab29103c23d2c1d7ccf7facd5e5)
reports possible temperature sensitivity in collision timing.

The [native ECS sprite probe](../../scripts/probes/EcsDisplay/README.md#superhires-sprites-and-clxdat)
initially differed from WinUAE 6.1 beta 25 at six pixels across the
behind-playfield and invisible sprite 4 cases, and at CLXDAT bit 0 in three
cases. The 8373 path now clears playfield codes from raw sprite occupancy,
including masked and invisible sprites. The palette and the
playfield-to-playfield latch use the cleared codes. Sprite-to-playfield
collisions use the original first playfield code. The same fixture now
matches all 474,320 shared RGB pixels and all 32 guest CLXDAT words against
beta 25. Physical 8373 comparison of these cases remains open.
[Reference composition and collision sampling](https://github.com/tonioni/WinUAE/blob/334f090bcd189151867a604d836418f806d9135b/drawing.cpp#L4800-L4890)

Attachment on either hires sample selects the four-pixel group's palette
input. The mixed-pair diagnostic places an unattached pair on the left
sample and toggles attachment on the right, checking both decoded colors.
This edge follows the emulator reference and still needs a physical capture.
[Reference attachment and palette selection](https://github.com/tonioni/WinUAE/blob/334f090bcd189151867a604d836418f806d9135b/drawing.cpp#L4759-L4832)

The extended PAL SuperHires floppy exposed a missed ECS DDF hard-start edge.
With `BPLEN` clear at horizontal `$18`, the inactive bitplane scheduler
could miss the release. Setting `BPLEN` before `DDFSTRT` then left the first
test line unfetched. Lightweight now schedules the release independently of
`BPLEN` and retains the existing fetch start at `DDFSTRT`. The focused
diagnostic enables DMA at `$20` and checks the first output at `$3A` with
`DDFSTRT=$38`. With the original Copper schedule, all 474,320 shared RGB
pixels and all 54 saved CLXDAT reads match WinUAE 6.1 beta 25 in both
Lightweight interpreter paths. Physical ECS timing remains unverified.
Evidence is retained under `artifacts/ecs-superhires-pal-ddf-release-2026-12-06`.
[WinUAE ECS hard-limit handling](https://github.com/tonioni/WinUAE/blob/334f090bcd189151867a604d836418f806d9135b/custom.cpp#L9129-L9144)

The [PAL ECS live-scroll probe](../../scripts/probes/EcsDisplay/README.md#mid-scanline-superhires-scroll-writes)
compares timed Copper writes to `BPLCON1` with DPF clear and set. The writes
requested at horizontal `$44` leave the DMA stripe unchanged and affect
both manual reloads. The `$6E` writes affect the second reload only, and the
reset case restores its zero-scroll pattern. Lightweight and WinUAE 6.1
beta 25 agree on the RGB output and 122 CLXDAT reads from 61 rows.
The Copper writes land at CCK 105 and 121 respectively in Lightweight
beam coordinates after alignment. Physical 8373 verification remains open.

The 8373 SuperHires renderer now applies the STRLONG output phase. An NTSC
long line delays the composed output by one lores sample, including the
last CCKs rendered after the beam has advanced to the next line. The
diagnostic covers the phase reversal across fields, LOLDIS, and programmable
228-CCK lines. Both field phases of the programmed NTSC probe match the
shared raster from cycle-exact WinUAE 6.1 beta 25 using the same integer
raster origin for both fields. [Reference output timing](https://github.com/tonioni/WinUAE/blob/334f090bcd189151867a604d836418f806d9135b/genlinetoscr.cpp#L729-L750)

The Lisa manual-data probe uses the PAL A1200 profile, an original reset ROM,
and a Copper list with bitplane and sprite DMA off. The pinned WinUAE 6.1
beta 26 capture and Lightweight agree on 64 sampled lores pixels in each
of ten cases, covering all four manual load formats via Copper writes and
a 64-bit to 16-bit to 64-bit switch during both kinds of output. The sprite
switch drops the bits that reach the shifter link while it is closed. In
the probed bitplane case, the loaded group finishes with the width selected
by its BPL1DAT write. Separate diagnostics drive CPU word writes to BPL1DAT
and SPR0DATA at each mode. The comparison and probe sources are retained
under `artifacts/lisa-fmode-2026-12-06`. Physical Lisa comparison remains
open for bitplane mode-switch edge timing, sprite transitions across blanking,
and the residue source when other DMA masters share the write interval.
[Load format research](https://github.com/tonioni/WinUAE/commit/695cee064f91bbb8a76fc52a36bb97a69080ef66) ·
[Shifter research](https://github.com/tonioni/WinUAE/commit/bf48850c112da3669827a1919f89bc0962164f28) ·
[Engine diagnostics](../../CopperMod.Amiga.Lightweight.Tests/LightweightAgaFmodeTests.cs)

The [supplied-game follow-up](AGA_GAMEPLAY_2026-10-02.md) verifies bounded native
UFO: Enemy Unknown strategy gameplay on the stock PAL A1200 profile: new game,
difficulty selection, base placement/naming, advancing Geoscape and interception
menu. Normal/scalar runs match all 139 captures through 22,000 fields. Alien
Breed 3D II renders the opening level and responds to movement, turning and
firing through 72,000 fields, with all 871 captures matching. Continuous visual
stability remains open under LWA-AGA-001. The shared Copper68k 1.5.2 candidate implements full indexed effective
addresses for admitted forms and further operand gaps reached by these games.
These fixes are now included in the Copper68k 1.5.3 release. The
[original startup failures](AGA_GAMES_2026-10-02.md) remain historical evidence.

Native Lemmings gameplay, live digger assignment, disk replacement and a separate
same-build boot-path reset check were accepted in the bounded 2026-09-15 session.
Hired Guns menu/initial training replays and live music, sound effects and graphics
have recorded evidence and bounded acceptance. Full game completion, every disk
transition and every timing edge are not certified. The [acceptance record](https://github.com/ilehtoranta/CopperScreen/blob/f83c9092efa9e75d930cb602415a2b8da1637db5/docs/history/amiga/LIGHTWEIGHT_A500_SUPPORTED_V1_READINESS.md)
preserves scope and the one-off performance waiver. These checks are not pending
merely because an earlier paragraph in the [historical register](https://github.com/ilehtoranta/CopperScreen/blob/f83c9092efa9e75d930cb602415a2b8da1637db5/docs/history/amiga/LIGHTWEIGHT_A500_ENGINE_ISSUES.md)
said so.

The [CopperStart/native Kickstart 1.3 Lemmings follow-up](COPPERSTART_LEMMINGS_2026-10-23.md)
adds supplied Skid Row ADF boot and disk swapping, P pause/resume, live digger
assignment and terrain removal, Fun 1 completion with 100% rescued, and the
Fun 2 briefing. Normal/scalar captures match and each final reset replay
matches its discovery run. No ROM or engine correction was established;
later levels and pristine original media remain unqualified. Historical
performance workloads and acceptance records are unchanged.

## Status and next work

The [Nitro follow-up](COPPERSTART_NITRO_2026-10-23.md) corrects admission of its
166-track extended ADF and zero-bit raw entries in CopperDisk, then fixes an
independently traced memory-BTST IPL sample phase in shared Copper68k. Both
CopperStart and native Kickstart 1.3 reach human-driver selection and bounded
first-race acceleration/steering. The ROM and engine hardware source remain
unchanged. Race completion, later tracks, multiplayer and other releases remain
unqualified; historical performance protocols are unchanged.

Confirmed bugs contradict a supported contract; unverified behavior records an
assumption requiring evidence; unsupported features are implementation gaps.
Missing hardware proof is not itself a demonstrated bug or a blanket blocker.
Performance is assessed separately using the [measurement guide](PERFORMANCE.md).

The Major Motion graphics issue is LWA-NATIVE-015 after branch integration;
its branch-local LWA-NATIVE-011 label collided with Nitro's existing mainline ID.

| ID | Subsystem / subject | Category and current status | Next action or trigger |
| --- | --- | --- | --- |
| LWA-HOST-005 | CopperOS capture review | CLOSED — review false positive; diagnostic validation hardened | The [pixel audit and correction](../COPPEROS_CAPTURE_VALIDATION_2026-10-20.md) proves that signed 43 start/midpoint/end and signed 31 midpoint PNGs are byte-identical, each with 2,962 visible proof-text pixels; hashes match the original hour record. The earlier blank classification was an incorrect visual review. Original dated reports and images remain unchanged. Separate signed native probes compare guest framebuffer/Shell memory, session pixels, presenter and window captures. Diagnostic captures now record hashes and reject absent fixed-proof text, with positive/negative controls. No renderer or engine defect is established by the original images; physical display/pacing remains a separate open gate. |
| LWA-HOST-004 | Installed audio producer / display-off | Warmup and blocked UI publication corrected in bounded controls; release continuity OPEN | [Low-intrusion timeline and signed 43 controls](../AUDIO_WARMUP_REFILL_2026-10-19.md) support optimized first-use JIT and keeping rendered-field PCM production independent of UI dispatch/presentation waits, including command publication. A measured WASAPI catch-up burst requires ten reserve blocks instead of eight (about 40 ms additional queued PAL audio); latency budgets remain OPEN. Both native paths and both processes have zero cumulative missing values, including 120-second native reopen follow-ups, with native save/export/readback. The original 37 CopperOS 748-value episode has no retrospective owner trace; its exact cause is unassigned. First-incident retention preserves future recurrence context; the exact 42 warmup cause remains unassigned where rolling coverage was lost. Earlier [display recovery](../AUDIO_DISPLAY_RECOVERY_2026-10-18.md) and [EventPipe observations](../AUDIO_REFILL_TRACE_2026-10-18.md) remain unchanged. [Signed 42-to-43 install/update persistence](../AUDIO_MSIX_VALIDATION_2026-10-19.md) now passes for the unchanged 43 hash, including recovery/reinstall. [Fresh exact-hash 43 WACK](../AUDIO_MSIX_WACK_VALIDATION_2026-10-19.md) reports overall PASS with all 13 required checks passing; the optional blocked-executable scan retains its 24 messages. Final production/Store-identity WACK and dependency review remain open. [Exact-hash installed hours](../INSTALLED_SESSIONS_2026-10-20.md) now complete both 3,600-second sessions and fresh-process save/readback with zero cumulative missing samples in all four timelines. Physical display/S3/PnP remain open; the separate [capture audit correction](../COPPEROS_CAPTURE_VALIDATION_2026-10-20.md) closes the mistaken blank-image finding. Sampled memory is descriptive. Loaded-host timing is INVALID / RERUN for formal performance acceptance; release budgets remain OPEN. |
| LWA-NATIVE-014 | YEET 1.0.4 / CopperStart | Main integrated; first Rune Trial board, rune push and reset qualified | Fresh 512 KiB ROM; 53,000-field interaction replay plus a 49,000-field normal/scalar pair matching all 1,230 files. Direct Copper takeover, boot Workbench reuse and CPU-only workspace memory fixed. Later rounds and levels remain unverified. See [gameplay evidence](COPPERSTART_YEET_GAMEPLAY_2026-10-23.md). |
| LWA-NATIVE-013 | F17 Challenge / CopperStart memory detection | False one-megabyte rejection corrected in native boot metadata; bounded driving verified | Publish the detected A501 physical range without freeing the private arena. Fitted/absent native probes pass; each 26,000-field F17 CPU-mode pair matches all 1,305 captures. Lemmings retains 100% rescue and Apidya its opening stage. Full races, save paths and other layouts remain unverified. See [source fix and fresh-ROM evidence](COPPERSTART_F17_2026-10-17.md). |
| LWA-NATIVE-012 | Lemmings / CopperStart intro exit | Missing empty-display Intuition service implemented in firmware; first level completed | Both ROMs rescue 100% in level one; each 24,000-field CPU-mode pair matches all 605 captures. Nitro retains all 71 earlier screenshots. General Intuition services and full-game coverage remain unavailable. See [fresh-ROM correction and evidence](COPPERSTART_LEMMINGS_2026-10-17.md). |
| LWA-NATIVE-011 | Nitro / media, boot and race-start wait | Media admission, CIA startup, IPL sampling and BTST prefetch corrected; bounded racing verified | Both ROMs pass the former wait and render the first race; each 14,000-field batch/scalar pair matches all 355 files. A neutral-input control separates the player's driving response. Full races/game completion and physical timing remain unverified. See [race correction and validation](NITRO_RACE_START_2026-10-17.md) and the retained [boot-fix record](COPPERSTART_NITRO_2026-10-17.md). |
| LWA-HOST-003 | Shared folders | Native DOS folder mounts and optional boot implemented | KS1.3/3.1 folder and exchange tests, 040 JIT, metadata and confinement checks are in [the shared-folder record](HOST_DIRECTORIES.md). Hot mounting, notifications, links, ExAll, 64-bit files and equivalent non-Windows concurrent-replacement qualification remain outside this version. |
| LWA-HOST-002 | Interlace steadiness | Blackout repaired; residual symptom OPEN / deferred | On a repeatable report, distinguish host cadence, field sequencing and inherent flicker. |
| LWA-NATIVE-001 | North & South CP release / Copper restart with DMA off | Corrected; combined candidate accepted 2026-09-21; bounded CopperStart play added | Defer the DMA-disabled frame restart's pointer load until its retained bus output. Untouched CP menus/borders and four hardware-photo probe patterns now agree. Earlier release-blame inference withdrawn; see [investigation](NORTH_SOUTH_INVESTIGATION.md). Combined performance acceptance is recorded with Super Cars II. The [CopperStart continuation](COPPERSTART_NORTH_SOUTH_2026-10-23.md) separately initializes native BPLCON2=$0024 to restore its hidden pointer, then verifies 1861 army movement, battle/unit controls and retreat. Campaign completion and fort/train sequences remain unqualified. |
| LWA-NATIVE-002 | Super Cars II / CPU chip-RAM mirrors | Boot Guru corrected; bounded driving verified; accepted 2026-09-21 | Reaches race 1, responds to driving input and completes one lap. Valid six-pair upper bounds: lores +2.2310% (scoped owner exception), hires +0.2671%, native +0.6240% (both pass). See [investigation](SUPER_CARS_II_INVESTIGATION.md). Disk 2/full race remain unverified. |
| LWA-NATIVE-003 | Inside the Machine v1.0.1 / effect corruption | Final-row area-blitter modulo corrected; scoped performance exception accepted | Chained C2P blits continued from pointers missing the final modulo. Six new regressions and the 18,000-field replay verify the correction and closing logo. See [investigation](BLITTER_FINAL_MODULO.md); no full hardware-frame certification. |
| LWA-NATIVE-004 | Miami Chase / overlapping menu text | Visual symptom repaired by the same blitter correction; scoped performance exception accepted | Unchanged disk-2/menu replay now clears text between screens. The [CopperStart/Kickstart 3.1 follow-up](COPPERSTART_MIAMI_CHASE_2026-10-23.md) reaches opening gameplay, radar, pause/resume and return to menu with the supplied mixed-release ADFs; mission completion and pristine original media remain unqualified. See [investigation](BLITTER_FINAL_MODULO.md). |
| LWA-NATIVE-005 | Lotus III / disk-2 prompt | CPU bus-spacing correction; bounded 68000 player racing verified; scoped historical performance exception accepted | The existing Copper68k timing contract prevents adjacent-CCK CPU transfers. Untouched disks and input pass the earlier prompt; all 72 historical normal/scalar files through 18,000 fields match. See [correction](LOTUS_III_CPU_BUS_TIMING_2026-09-25.md) and [original diagnosis](LOTUS_III_INVESTIGATION_2026-09-25.md). The [CopperStart/native 1.3 follow-up](COPPERSTART_LOTUS3_2026-10-23.md) adds supplied cracked ADFs, disk swapping, one-player Arcade driving, automatic gears, steering/braking, F10 pause/resume and timeout through scores back to setup; 1165 normal/scalar files match through 23,200 fields. Native 1.3 needs one additional Fire pair before setup; later input is shared. No new correction or completed-stage claim. Historical [performance verification](LOTUS_III_PERFORMANCE_2026-09-25.md) is unchanged; the owner accepted its exact lores/hires bounds on 2026-09-25. Statistical dispositions and the default 1% limit remain unchanged. |
| LWA-NATIVE-006 | Alien Breed Special Edition '92 / black boot | CPU byte alignment corrected; bounded disk loading and opening play verified | Received WORDSYNC aligns DSKBYTR bytes without DMA. The [original correction](DISK_BYTE_WORDSYNC_2026-09-24.md) retains its 716-test and boot/menu evidence; [combined throughput](NATIVE_CORRECTIONS_VALIDATION_2026-09-25.md) remains valid with the lores gate unmet. The [SE92 continuation](COPPERSTART_ALIEN_BREED_SE92_2026-10-18.md) adds 22,000-field native/CopperStart opening movement/firing, complete normal/scalar parity and independent idle controls using a fresh Overdrive-corrected ROM. Later levels and physical coincident edges remain unverified. The [original failure](NATIVE_CORPUS_2026-09-21_BATCH2.md) is retained. |
| LWA-NATIVE-007 | Desert Dream / late execution failure | Live area-pointer correction; main and hidden endings verified | Pointer writes reach the running area blit, preventing the wrapped-zero clear of vector $78. Normal/scalar 72,000-field main replays match all 288 files; the 30,000-field hidden sequence matches all 120 files through final greetings. See [correction](DESERT_DREAM_LIVE_POINTERS_2026-09-25.md) and [follow-up validation](NATIVE_CORRECTIONS_VALIDATION_2026-09-25.md). Active restart and exact hardware timing remain unverified; combined throughput is valid with the lores gate unmet. |
| LWA-NATIVE-016 | Desert Dream / gaps in the opening spaceship | Corrected in the pinned CopperStart Mini ROM and verified in the local Windows x64 bundle | The previous Mini ROM handed off with `BLTAFWM` and `BLTALWM` at `$0000`, reproducing the fault on PAL OCS with a 68000, including scalar execution. The fixed ROM sets both masks to `$FFFF` before enabling blitter DMA. A 3,800-field cold boot of the original Disk A through the extracted Windows x64 bundle matched the verified standalone ROM replay pixel-for-pixel at fields 3,000, 3,075, 3,150 and 3,225. |
| LWA-BLITTER-001 | Active blitter reprogramming | Area pointer, modulo, minterm, source-latch, shift, channel-enable, direction and Alice A+D size corrections verified in bounded cases. Remaining edges OPEN | CPU/Copper pointer-half writes reach an active area blit. [Pointer writeback](CHALLENGING_GAMES.md#pointer-writeback-during-an-accepted-area-transfer) uses the accepted area DMA address. [Modulo](CHALLENGING_GAMES.md#active-area-blitter-modulo-writes), [minterm](CHALLENGING_GAMES.md#live-area-minterms-and-fill-carry), [data](CHALLENGING_GAMES.md#manual-area-data-writes), [shift](CHALLENGING_GAMES.md#live-area-shifts-and-fill-carry), [A enable](CHALLENGING_GAMES.md#live-a-source-enable), [B, C and D enables](CHALLENGING_GAMES.md#live-b-c-and-d-channel-changes) and [direction changes](CHALLENGING_GAMES.md#active-area-direction-changes) cover later transfers after register writes. [Alice size writes](CHALLENGING_GAMES.md#alice-area-copy-size-writes) cover a Copper BLTSIZE write during an active A+D copy. Specific Copper pointer conflicts, remaining source-only schedules, active BLTCON1 mode changes and other active size writes need discriminating hardware evidence. See also [the area pointer tests](DESERT_DREAM_LIVE_POINTERS_2026-09-25.md). |
| LWA-BLITTER-002 | Alice area blitter completion and final D | Destination pipeline and arbitration covered by focused probes | Source reads lead destination writes, BUSY and the final D drain are separate, and the CPU request observing Alice's interrupt yields to the final write. Absolute Copper start timing, live in-game reprogramming and physical signal measurements remain OPEN. See [Zool 2 investigation](CHALLENGING_GAMES.md#area-blitter-pipeline). |
| LWA-DISK-014 | Live WORDSYNC changes / IPF boot blockers | Running reads and initial wait implemented; physical edges OPEN | Established reads preserve partial/FIFO/accepted words on toggles. Initial-wait toggles retain the latched start gate and input word phase; only live-enabled received matches realign it. See [initial-wait semantics and validation](DISK_INITIAL_WORDSYNC.md). Superfrog, F17 Challenge and Overdrive passed their former boot stops in the earlier [running-read correction](DISK_LIVE_WORDSYNC.md); no additional compatibility gain or physical coincident-edge verification is claimed. |
| LWA-NATIVE-008 | Desert Strike / disk-2 drive-range stop | End-stop correction implemented; bounded coastal flight and weapon use verified | WinUAE reproduces the stale guest track cache but continues after over-seeking. Lightweight clamps at its existing drive limit without stopping execution or patching guest memory. See [the original correction](DESERT_STRIKE_END_STOP_2026-09-24.md) and [October 19 takeoff/flight/landing](COPPERSTART_DESERT_STRIKE_2026-10-19.md). The [October 23 follow-up](COPPERSTART_DESERT_STRIKE_2026-10-23.md) uses the later rebuilt ROM and frozen Nitro-qualified runtime for coastal flight, turning, chain-gun/Hydra use and map/status/mission interaction through 38000 fields. No new correction; enemy destruction, rescue and objective/campaign completion remain unverified. The [original failure](NATIVE_CORPUS_2026-09-21_BATCH2.md) remains historical evidence. |
| LWA-NATIVE-009 | Alien Breed II / black loader state | Reclassified: supplied AGA edition, outside current profile | All three supplied SPS 44 disks match the AGA catalog by size/CRC/SHA1. Loader clearing overlaps its mirrored code in 512 KiB chip RAM. This is not evidence of an OCS engine defect; OCS SPS 278 media is unavailable locally. See [investigation](ALIEN_BREED_II_INVESTIGATION.md); original failure captures remain preserved. |
| LWA-NATIVE-010 | Alien Breed: Tower Assault / boot Guru | Absent OCS DENISEID corrected; optimized candidate accepted 2026-09-24 | Zero register-storage readback selected the AGA stack outside fitted RAM. Bounded undriven-bus readback reaches disk-2 loading and the opening level; 335 state/image/RAM checkpoints match scalar execution. The [scoped-local candidate](SCOPED_LOCALS_2026-09-24.md) retains all 1005 captures and passes every retained workload under the unchanged 1% upper-bound limit, without an exception. Earlier comparison results remain separate evidence; physical bus uncertainties remain open. The [CopperStart continuation](COPPERSTART_TOWER_ASSAULT_2026-10-18.md) independently verifies the original disks through opening movement/firing and Game Over on a freshly compiled Overdrive-corrected ROM, with complete normal/scalar parity and idle controls; no new engine correction is needed. See [investigation](TOWER_ASSAULT_INVESTIGATION.md); original [corpus failure](NATIVE_CORPUS_2026-09-23.md) is retained. |
| LWA-NATIVE-015 | Major Motion / Kickstart 3.1 graphics | OPEN; clean CopperStart/Kickstart 1.3 gameplay verified | The same supplied ADF has corrupt title/attract graphics with Kickstart 3.1 through a 36000-field no-input diagnostic. Cause is not assigned to game, ROM or engine. CopperStart and Kickstart 1.3 separately pass bounded driving/fire, pause, abort/restart and sound-toggle replays; CopperStart loading is much slower. See [evidence and limits](COPPERSTART_MAJOR_MOTION_2026-10-23.md). |
| LWA-BUS-001 | OCS undriven custom-register reads | DENISEID bounded digital model; physical edges OPEN | Previous-CCK DMA data and idle pull-ups are implemented for absent `$DFF07C`. WinUAE retains the prefetched CPU word following refresh in the Rampage fixture. The physical refresh result, electrical decay, dummy cycles, coincident edges and other write-only register side effects remain unverified. See [evidence boundary](TOWER_ASSAULT_INVESTIGATION.md#hardware-evidence-and-model-boundary). |
| LWA-RUNNER-001 | Scripted ZIP-entry media paths on Windows | Corrected 2026-09-26 | Resolve the host archive path separately while preserving `#/` and the entry. Four discriminating tests and the six-title [native regression suite](NATIVE_REGRESSION.md) verify direct ZIP-entry swaps. The [original reproduction](NATIVE_CORPUS_2026-09-21.md#runner-scripted-zip-entry-paths-on-windows) remains historical evidence. |
| LWA-DISK-001 | Request sampling / slots | OCS read grant positions measured; coincident edges OPEN | Stable read occupancies of one, two and three request the last one, two and three slots on the line. Six phase cases cover deferred arrivals and exact grants. Capture FIFO arrivals coincident with the H1 sample and DMA enables on hardware. ECS and write request sampling remain open. See [Paula bus capture](https://www.techtravels.org/2026/08/from-flux-to-filenames-335ms-inside-paula/). |
| LWA-DISK-002 | Final word / completion IRQ | OCS final disk slot verified against WinUAE | Knin Peaks confirms the early completion case. Physical interrupt propagation and ECS slot timing remain open. |
| LWA-DISK-003 | Cancel / rearm | Unverified; OPEN | Check accepted transfers across cancellation/disable/rearm. |
| LWA-DISK-004 | Non-WORDSYNC alignment | Partial receive word retained; physical phase OPEN | Vary the start strobe across all bit positions and measure the receiver through drive transitions. |
| LWA-DISK-005 | Partial words / drive transitions | Unverified; OPEN | Investigate a transition-related read failure. |
| LWA-DISK-006 | DMAON readback | Active-latch correction implemented; physical phases OPEN | First-strobe/completion status and zero-length sync gating have focused coverage; see [disk control edges](DISK_CONTROL_EDGES.md). |
| LWA-DISK-007 | Sync / byte status / reset | Unverified; OPEN | Obtain reset and coincident-write expectations. |
| LWA-DISK-008 | Ideal-ADF mechanics | Bounded model; OPEN | Add an effect only when supported content demonstrably needs it. |
| LWA-DISK-010 | Receiver-window phase | Approximation; OPEN | Measure FAST changes, window completion and readback phases. |
| LWA-DISK-013 | Preserved IPF receiver / native compatibility | Implemented bounded model; OPEN | Full Contact completes a disk-two fight replay; Beast responds to outdoor game controls after a correctly timed swap. Thunderbolt now passes protection and enters gameplay; disk-two handling remains unverified. Verify density/weak/no-flux against independent hardware traces; bounded native success is not receiver certification. |
| LWA-CPU-001 | 68000 trace exception in pinned Copper68k | Fixed in stable pin | Stable Copper68k `1.4.1` retains the trace correction and validated locality changes. `1.4.1-trace.1` passed scalar/batched vector-9 integration and Thunderbolt protection. Source belongs to CopperMod; the current package is on NuGet.org. See [CPU_TRACE.md](CPU_TRACE.md) for package history, architecture and coverage. |
| LWA-CPU-002 | CPU bus-transfer spacing / prefetch order | Published CPU fixes integrated. Broader ordering remains open. | The shared core fetches aligned instruction longwords for the A1200 and advances the queue before immediate MOVE stores. The [ZooL 2 EC020 follow-up](CHALLENGING_GAMES.md#ec020-fetch-order-around-the-pointer-write) verifies that order independently of custom DMA. For the 68000, the shared core also [orders JSR target fetches around return-address writes](https://github.com/ilehtoranta/CopperMod/commit/db4b6e622348228c45c1952a56d0900fbf0a3324) and [samples IPL between the operand word reads for CLR.L, NEG.L, NEGX.L and NOT.L](https://github.com/ilehtoranta/CopperMod/commit/6056949e08ad984eb6709dd72821efeef08aa8b5). The Copper68k 1.5.21 pin incorporates these fixes. See [the four-clock bus spacing correction](LOTUS_III_CPU_BUS_TIMING_2026-09-25.md) for the original discrepancies. |
| LWA-CPU-003 | Additional CPU models / pinned dependency readiness | Experimental 68EC020/68020 prerelease published; broad conformance OPEN | Copper68k `1.4.2-ocs020.52` corrects Chip RAM instruction caching and extended MOVE source decoding, with tested continuation forms. Both models complete the original 18,000-field Lotus III script through a driving demo and menus; 95 captured files match across 68020 normal/scalar and EC020 normal. The 68000 replay retains all 95 baseline files. See the [correction, release and limits](LOTUS_III_020_CACHE_2026-09-26.md), retained [lost-edge investigation](LOTUS_III_020_INVESTIGATION_2026-09-26.md) and [initial implementation](CPU_OPTIONS_IMPLEMENTATION_2026-09-26.md). Player-controlled racing, full compatibility and physical timing remain unverified. Experimental 030/040 are now available with the cache corrections and native checks in [the newer CPU record](CPU_OPTIONS_030_040_060_2026-09-27.md). 68010 and 040 JIT are now integrated through the Copper68k 1.5.3 release; 060 desktop OS validation remains open. See [current CPU support](CPU_SUPPORT.md). |
| LWA-CPU-004 | 68060 guest FPU and OS task frames | VERIFIED for the native Kickstart 3.1 fixture | SetPatch and MuLib 46.4 enable the FPU and preserve task state across waits and preemption. Copper68k 1.5.7 fixes the double address update on the tested unimplemented `FCOS.S` postincrement and predecrement forms. See the [A1200 FPU replay](CPU_SUPPORT.md#a1200-fpu-replay-for-copper68k-157) and [earlier native frame evidence](CPU_OPTIONS_030_040_060_2026-09-27.md). |
| LWA-CPU-008 | MMU/fault continuation and physical CPU conformance | OPEN: translation implemented; recovery incomplete | 040/060 three-level paging, 4/8 KiB pages, permissions, timed U/M updates, PFLUSH/PTEST/PLPA and translated fault stacks are implemented. Complete 010 internal format-8 restart, 040 format-7 writeback/continuation, partial operand recovery, 030 PMMU, external 68881/68882 and physical cache/pipeline timing remain open. General-purpose virtual-memory OS operation is not qualified. See [scope and tests](CPU_SUPPORT.md). |
| LWA-CPU-010 | Detroit AGA intro exit | Fixed in published Copper68k `1.5.4` | Mainline's general logical handler supports the reached `$0A18` postincrement EORI form. The qualified candidate and stable review package each repeat 34,000 fields in normal/scalar modes with all 1,027 captures and final fingerprints matching, completing January 1908 into February with the report/back-button interaction inspected. No guest/media patch or unsupported bypass was used. Saves, later gameplay and physical CPU timing remain unverified. See the [stable release and exact-package checks](COPPER68K_1_5_4_RELEASE_2026-10-22.md), the historical [candidate qualification](COPPER68K_QUALIFIED_CANDIDATE_2026-10-11.md), [dedicated correction](DETROIT_AGA_FIX_2026-10-08.md) and [original failure](DETROIT_AGA_2026-10-08.md). |
| LWA-CPU-009 | JIT breadth and native performance qualification | OPEN: optional 040 JIT integrated | Compiled execution, immutable snapshots, CPU/DMA/hardfile/map invalidation and interrupt/device boundaries are integrated and checked; native Kickstart loads original guest code that executes compiled instructions. MMU/TT uses the interpreter. Broad native gameplay parity, host-throughput acceptance and JIT on other CPU models remain open. See [scope and tests](CPU_SUPPORT.md). |
| LWA-CPU-CAS2 | CAS2 operand order | Reference behavior reproduced, physical trace open | Copper68k 1.5.19 writes destination 2 before destination 1 on a match, following WinUAE and Motorola's 68060 integer support routine. On a 68040 mismatch, Motorola identifies destination 1 as the writeback target and says it was read second. Copper68k reads destination 2 first on the 68040 and the regression tests check both outcomes. [WinUAE generator](https://github.com/tonioni/WinUAE/blob/2654722122bad6374e9aacfe3555c138723b0493/gencpu.cpp#L8714-L8746) · [Motorola 68060 integer support routine](https://cos.googlesource.com/third_party/kernel/%2B/refs/heads/main-R125-cos-6.12/arch/m68k/ifpsp060/src/isp.S#3347) · [Programmer’s reference, p. 4-68](https://www.nxp.com/docs/en/reference-manual/M68000PRM.pdf) · [MC68040 user’s manual, §7.4.5](https://www.nxp.com/docs/en/reference-manual/MC68040UM.pdf). |
| LWA-CPU-005 | 68040 / Lotus III disk-two prompt | Uncached instruction-fetch defects corrected; original replay passes; full 040 timing OPEN | Aligned longword fetches and a half-line holding register replace per-word fetches; integer fallback uses the same frontend. The original field-6,500 press is consumed and the unchanged replay reaches a driving demo; all 95 normal/scalar captures match. See [correction and limits](LOTUS_III_040_FETCH_2026-09-27.md). The [earlier failed replay and phase variant](LOTUS_III_040_INVESTIGATION_2026-09-27.md) remain historical evidence. Speculative prefetch, pipeline overlap and physical timing remain unverified. |
| LWA-CPU-006 | 4th Dimension / Kick Off 3 native A1200 startup | Fixed in Copper68k 1.5.3 | CopperMod PR #19 implements the initial CMP/MOVE blockers and further reached MOVE, EOR, ADDI, OR, byte ADDQ and byte immediate ASL forms. 4th Dimension reaches effects with audio; both 12,000-field modes match all 151 captures. Kick Off 3 loads disk 2 and accepts joystick selection into Practice options; both 15,000-field modes match all 367 captures. Football gameplay and continuous visual stability remain unverified. The Copper68k 1.5.3 release retains these corrections. See [correction and identities](AGA_ADDITIONAL_MEDIA_FIXES_2026-10-03.md); the [eight original failures](AGA_ADDITIONAL_MEDIA_2026-10-03.json) remain historical evidence. No guest/media patch or unsupported continuation was used. |
| LWA-CPU-007 | Brian the Lion native installation / level entry | Reached blockers fixed in Copper68k 1.5.3 | CopperMod PR #19 implements sixteen reached operand families and corrects byte/word absolute MOVE decoding. The supplied native unpacker installs the hard-disk rip; both corrected 15,000-field runs reach the jungle level with all 367 captures matching. A control confirms input-dependent guest position state, but visible movement, sound and later gameplay remain unverified. The Copper68k 1.5.3 release retains these CPU fixes. See [identities, original failures and limits](BRIAN_THE_LION_2026-10-03.md). |
| LWA-CPU-011 | Stock AGA 68EC020 interrupt recognition | VERTB polling verified against WinUAE | Prepare the pending interrupt after the pin is stable and enter after the next instruction boundary. The synthetic poll and original Alien Breed 3D fade and first room pass. Physical 14 MHz sampling and mask-transition cases remain open. See [the game and probe evidence](CHALLENGING_GAMES.md#alien-breed-3d). |
| LWA-AUDIO-004 | CPU-fed word after DMAOFF | Fixed bounded transition | Queued AUDxDAT now survives the last DMA word and raises its manual-playback IRQ. Four discriminating channel/byte-phase cases and Thunderbolt gameplay pass. Exact physical interrupt phase remains within the audio uncertainties above. |
| LWA-MEM-001 | True Fast RAM | Implemented; bounded native validation | Optional 512 KiB–8 MiB Zorro II RAM, guest Autoconfig, CPU-only mapping, settings and runner support. Published CPU `.54` includes `.53`'s PC-indexed LEA and the subsequent [020/EC020 native allocation and OFS proof](COPPERHDF_020_2026-09-27.md). See [initial evidence and limits](FAST_RAM_2026-09-27.md). Virtual Zorro III RAM up to 1 GiB is now available with full 32-bit CPUs on A500 and A1200; see [CPU/memory upgrade verification](CPU_MEMORY_UPGRADES.md). Physical accelerator-local topology remains unmodeled. |
| LWA-MEM-002 | Explicit Agnus / configurable Chip RAM | Implemented; native boot and bounded DMA validation | PAL 8371 / 512 KiB, 8372A / 512 KiB or 1 MiB, and 8375 part 318069-10 / 1 or 2 MiB. The 8372A with 1 MiB Chip RAM also supports 512 KiB of CPU-visible Slow RAM at `$C00000`. Native KS 3.1 discovers correct memory and boots/writes/reopens seven configurations from the original qualification. KS 1.3 OFS controls and unchanged default captures pass; see [evidence](AGNUS_CHIP_RAM_2026-10-01.md). ECS display and DOFF are implemented in the [subsequent record](ECS_DISPLAY_2026-10-01.md). Electrical unfitted-bank readback and revision-specific 8372A internal A20 rollover remain unverified. Generic unspecified ECS profiles remain unavailable. |
| LWA-ECS-001 | ECS display | Implemented; bounded native and diagnostic coverage | Explicit 8373, SuperHires palette/sprites/DMA, DIWHIGH, programmable blank/sync/beam, DOFF and safe host resizing. Native stock PAL SuperHires (progressive/interlaced), guest-programmed NTSC SuperHires, HD boot/write/reopen and programmed 640x480 have evidence. Stock NTSC/VGA monitor launchers are absent from supplied media; analog genlock, A2024 and broad silicon-edge coverage remain outside this record. See [ECS evidence](ECS_DISPLAY_2026-10-01.md). |
| LWA-AGA-001 | Alien Breed 3D II completed-raster intermittence | Observed; cause and continuous visual stability OPEN | The 2 MiB opening level responds to movement, turning and firing. Some completed rasters omit most of the viewport or HUD in both modes; field 70,000 has the scene/HUD, while 69,500 and 72,000 are incomplete. Retain the original captures and establish guest/Copper/window/IRQ ordering against an independent reference before changing timing. See [bounded gameplay evidence](AGA_GAMEPLAY_2026-10-02.md). |
| LWA-AGA-002 | Kick Off 3 completed-raster intermittence | Historical cause OPEN; current bounded Practice replay stable | The [October 3 replay](AGA_ADDITIONAL_MEDIA_FIXES_2026-10-03.md) showed Practice at field 9,500 and mostly blank output at 12,000. Its original input/captures are unavailable. The [October 8 investigation](KICK_OFF_3_BLANK_FIELDS_2026-10-08.md), using current source and Copper68k 1.5.3, confirms guest palette blanking for 11 transition fields followed by visible Practice through field 15,000; all 907 capture files match the production scalar runner. WinUAE also renders Practice, without field alignment. No engine timing change was made; changed input/build prevent attribution of the historical observation to a specific fix. Football gameplay remains unverified. |
| LWA-AGA-003 | Brian the Lion visible player / gameplay | Scene rendered; player visibility OPEN | The corrected native hard-disk rip renders the jungle and advancing timer, but sampled rasters do not establish a visible player or correct locomotion. Input changes the guest position state; sampled PCM remains zero. Obtain an independent reference for player rendering, direction/displacement and sound before declaring gameplay verified. No CD32-specific device blocker has been demonstrated. See [replay and control](BRIAN_THE_LION_2026-10-03.md). |
| LWA-HDF-001 | CopperHDF integration | Implemented; bounded native OFS and FFS proof | Native KS 3.1 FFS/RDB boot/write/dispose/reopen passes at 0 and 2 MiB Fast RAM after correcting the initial DOS lock; see [evidence and limits](KICKSTART_31_HD_2026-09-30.md). Retain KS 1.3 OFS partition/RDB evidence; other filesystem handlers need supplied media. Physical IDE/SCSI and host directories are separate features. The 020 indexed-JSR blocker at `$FC4E28` and subsequent reached operand gaps are [resolved in published CPU `.54`](COPPERHDF_020_2026-09-27.md): 020/EC020 native boot and OFS I/O pass with and without Fast RAM. |
| LWA-VIDEO-002 | Hires transitions | Unverified; OPEN | Investigate supported raster/scroll/mode-transition failures. |
| LWA-VIDEO-005 | HAM edges | Modes implemented; physical edges OPEN | See [narrow Lisa HAM](#narrow-lisa-ham). Establish hold reset, mid-line mode and sprite interaction phases. |
| LWA-VIDEO-006 | Sprite sequencing edges | Vertical match and partial field reload repaired | The Superfrog and Worms fixes cover early blanking, direct-position writes and fixed slot allocation. Interference verifies the vertical DMA latch and individual POS/CTL transfers. Physical timing around simultaneous writes and DMA arbitration remains open. |
| LWA-VIDEO-008 | Dual-playfield edges | OCS/ECS dual HAM and priority codes 5–7 modeled. Lisa priority codes 5–7 have pixel tests and priority 7 has native game coverage. Physical phases OPEN. | See [nonstandard OCS modes](NONSTANDARD_OCS.md) and [Lisa priority verification](#lisa-dual-playfield-priorities-57). |
| LWA-COPPER-001 | WAIT wake-up under bitplane DMA | Confirmed early colour write; repaired 2026-09-18 | WAIT wake-up now yields to higher-priority DMA. Six-plane Beast border starts at x288 instead of x272; see the [native record](../NATIVE_VALIDATION.md#copper-wait-wake-up-correction-2026-09-18). Other undocumented control-state edges remain unverified. |
| LWA-CIA-001 | Board TOD pulse phase | Fixed PAL A500 timing calibrated. OPEN | Measure exact pin, counter and interrupt phases across revisions and raster modes. |
| LWA-CIA-002 | TOD comparator / reset | A500 CIA-B rollover verified and repaired. Write-trigger and latch/reset edges OPEN. | See [TOD comparator, writes and reset](#lwa-cia-002--tod-comparator-writes-and-reset). |
| LWA-CIA-003 | CIA-to-Paula synchronization | Lost held IRQ repaired; sub-CCK edges OPEN | Obtain acknowledgement/INTREQR/IPL phase evidence. |
| LWA-IRQ-001 | Paula software request bit 14 | Implemented; bounded propagation | Software INTREQ bit 14 latches, reads back, acknowledges and asserts IPL6 under the existing master gate and one-CCK visibility model. Enabling the master alone creates no request; ordinary hardware source scheduling is unchanged. Four discriminating tests cover the latch, gate, delayed Copper set/clear and stopped-CPU wakeup. Brian's title input handler now runs. Physical propagation remains unverified; see [evidence](BRIAN_THE_LION_2026-10-03.md). |
| LWA-INPUT-001 | Keyboard startup / resync | Digital protocol implemented; MCU/electrical detail OPEN | See [keyboard/CIA record](KEYBOARD_CIA.md); verify physical scan/reset timing. |
| LWA-INPUT-002 | Keyboard / CIA serial pins | Serial/CNT/port modes implemented; physical edges OPEN | Verify CIA pipeline and pin/IRQ phases against hardware. |
| LWA-INPUT-003 | Controller pins / analog input | Digital controls and ideal paddle counters implemented; physical edges OPEN | Establish pin/RC timing; see LWA-INPUT-005. |

The MC68000 longword timing follow-up covers arithmetic and logic
read-modify-write, paired memory operands, memory-source arithmetic and
compares, and longword moves to registers and memory. Regression tests cover
the word phases, IPL sampling and delayed fetches. A move into its own
successor address also verifies that the replacement opcode executes.
Stack regressions cover LINK and PEA write order, UNLK and RTR state after
rejected reads, and both target fetches on RTS and RTR. CopperScreen's
Release build and 1,713 diagnostics passed with the local Copper68k
1.5.21-dev.access-errors.62 package on host commit `1ce3d83`. Five
optional diagnostics were skipped. With the published Copper68k 1.5.21
pin, the locked Release build and 1,719 diagnostics passed on host
commit `d216000`. Five optional diagnostics were skipped.
[Destination arithmetic](https://github.com/ilehtoranta/CopperMod/commit/c6270d1495e7a24d80e575fb2cf5485264649237)
[Paired operands](https://github.com/ilehtoranta/CopperMod/commit/84cfa19b34d00d79e75f5fa9ffb8b33d475ce354)
[Source arithmetic and compares](https://github.com/ilehtoranta/CopperMod/commit/6f30b418a387857aa63dab7f46d48f9879369b6b)
[Register moves](https://github.com/ilehtoranta/CopperMod/commit/745cca5fa4305c54a948fac5a592e3549cf93d3a)
[Memory moves](https://github.com/ilehtoranta/CopperMod/commit/3867e7d6203105adf191d0d8ba692d47362abb9b)
[Stack transfers and returns](https://github.com/ilehtoranta/CopperMod/commit/e4e45e869c0e3ad3f9783310c5a4bc5c8c1ad662)

Prioritize a demonstrated failure in the supported profile first. Residual
interlace is a disclosed non-blocking follow-up. Hardware research should start
from the smallest discriminating case, not from reopening all completed stages.
Benchmark portability remains separate tooling work in the performance guide.

## Remaining PAL OCS completion work — 2026-09-19

Ordinary dual playfield, collisions, Paula UART, DF0–DF3 and standard-ADF writes
are implemented. The following source-backed gaps prevent an unrestricted OCS
completeness claim; undocumented combinations are separate from ordinary mode support.

| Area | Missing implementation |
| --- | --- |
| Beam and synchronization | VHPOSW and VPOSW beam repositioning beyond LOF; external genlock source/pulse qualification and physical display synchronization. ERSY absent-source hold/recovery is implemented as a bounded first slice; see LWA-VIDEO-009. |
| Nonstandard display and blitter modes | HAM/BPU combinations and priority codes 5–7 have a bounded display implementation. Line mode supports widths above two with all four channels disabled. Width one and other nonstandard combinations remain rejected. See [the investigation](NONSTANDARD_OCS.md). |
| Disk-controller edge behavior | Active DSKLEN reprogramming without cancellation, WORDSYNC changes while waiting for first sync, FIFO overrun behavior and physical pulse overlap on the shared read line. Preserved-track writes and fully physical write splices/precompensation are absent. |
| A500 board I/O | Digital keyboard startup/recovery, physical key state/reset chord, CIA serial/CNT and timer-port modes are implemented. MCU scan/debounce, reset electrical timing and CIA silicon pipelines remain unverified. Host parallel transports remain separate. |
| Undocumented bus data | The 227-CCK wrap-dummy bus-data case remains explicitly unsupported. |

Implemented behavior still needs independent physical verification at display
mode/reload, HAM, sprite/collision, Copper/bus, disk FIFO/sync/completion, CIA TOD/IRQ,
Paula audio/UART interrupt and analog input boundaries. The IPF receiver is a
bounded model, not a silicon-certified separator. Residual interlace instability
still needs a reproducible host-versus-engine diagnosis. These are verification
gaps or disclosed approximations, not proof that each feature is broken.

Host paddle/light-pen mapping, optional serial/parallel transports, interactive
storage-dialog checks and Thunderbolt disk-two replay remain integration/native
coverage work. They should not be counted as missing collision, UART, four-drive
or ADF-write implementations. See [storage](STORAGE.md) for the exact evidence.

Next hardware work is remaining beam/synchronization and CIA pin/pipeline evidence,
then the explicitly rejected disk and nonstandard register cases,
prioritizing any demonstrated native failure. Each slice needs focused hardware
expectations and its own unchanged-work performance comparison. The latest scoped
performance acceptance does not close these gaps. NTSC is also missing for a
broader motherboard profile; implemented ECS display on a PAL oscillator, AGA, newer CPUs and expansion/storage devices are separate
capabilities beyond the agreed PAL OCS/68000 scope.

### Rampage on PAL OCS

TEK's CeBIT 1994 release was replayed from the ADF decoded from the
[original DMS archive](https://archive.scene.org/pub/mirrors/amigascne/Groups/T/The_Electronic_Knights/TEK-Rampage.DMS).
The ADF SHA-256 is `470DF16CF52DC7B028E850CAF7F2EE7C1992C764EF821F31DEEE9BA1CBC6C08E`.
The comparison used WinUAE 6.0.3 and CopperScreen with Copper68k 1.5.12,
Kickstart 1.3, a PAL A500, 512 KiB Chip RAM, 512 KiB Slow RAM and one
normal-speed floppy drive. Both runs started from reset without input.
The [WinUAE beta notes](https://github.com/tonioni/WinUAE/blob/6ae6fb6b84bb9517e0245a80fc9bdca1a8580dde/od-win32/winuaechangelog.txt#L2735)
record a historical Copper SKIP regression in this demo.

The initial terrain failure began when a short active `BLTSIZE` write
left a larger area operation running. The destination wrapped through
Chip RAM and cleared the interrupt vectors. The OCS correction reloads
the counters while retaining accepted writes and live shifter stages.
CPU and Copper `DMACON` writes reach active blitter DMA on distinct
clock phases, and the Copper's live area `BLTSIZE` write takes effect
on the next CCK. Guarded destination memory matches WinUAE at five
Copper write positions, including cases that retain an old D write.

In the credits, the two emulators wrote the same Copper control words
and held identical bitplane source data. CopperScreen started fetching
the ribbon one raster late because its OCS hard-limit release was
skipped while the plane count was zero. The hard-limit
release at CCK `$18` now remains scheduled when the plane count is
zero, so a later Copper `BPLCON0` write can start fetching on that
raster. The PAL output also includes border raster 311.

In the earlier acknowledgements scene, the Copper completed a
`COLOR00` MOVE five CCKs early. Paired traces agree on the terminal
bitplane addresses and show that the post-decode WAIT phase advanced
through a slot owned by bitplane DMA. That phase now waits for an
available Copper slot. A standalone regression verifies the MOVE
at the final CCK of the PAL raster, and all 27 sampled acknowledgements
fields match the reference.
[Commodore Hardware Reference Manual, chapter 2](https://amigadev.elowar.com/read/ADCD_2.1/Hardware_Manual_guide/node0048.html)

CopperScreen completes 38,028 fields with live PCM and valid level-three
and level-four vectors in the credits loop. All 161 credits captures,
all 31 distinct terrain images and all 216 captures in eight other
windows match WinUAE pixel for pixel. The windows align at four fields,
with one terrain request returning a repeated WinUAE image. The final
Lotus III run also matches all 95 captures from the clean `ff8e015`
mainline in the existing 18,000-field normal-mode workload. Both builds
diverge from the historical Lotus III baseline at the field-1,000 Chip
RAM capture. Physical timing and general active blitter behavior
outside the exercised paths require further evidence.

Later runs with Copper68k 1.5.19 exposed a left-edge difference in the
credits. The same 211 native captures match byte for byte before and
after the floppy timing change. With `DIWSTOP=$22C7`, the WinUAE DMA
trace shows an OCS horizontal-window stop at Denise count `$1C7`
before rollover. CopperScreen now includes `$1C6` and `$1C7` in the
rollover decision beyond the rendered raster. A stop written after
its comparison point leaves the window open across that rollover.
Focused tests cover the last rendered count, both tail counts, the
first unreachable count and the late write.

The corrected replay with Copper68k 1.5.19 reaches the active credits
loop at 38,028 fields with live PCM. All 161 credits captures, all
216 scene-window captures and all 31 distinct terrain images match
WinUAE pixel for pixel. The common offset for the credits and scene
windows is zero fields in this replay. The Hardwired control also
completes 42,000 fields with identical tracker records, all 149
screenshots and the overlapping PCM window.

The unmodified `60eb72d` Release engine with the published Copper68k
1.5.20 package completes 38,028 consecutive fields and reaches the
active credits loop with live PCM and level-three and level-four
vectors `$034522` and `$FC0D6C`. The 56 terrain requests, including
31 distinct images, all 161 credits captures and all 216 requests in
the eight scene windows match WinUAE at the same field. All 166
focused Copper and blitter diagnostics pass.

The opening recording keeps its alignment to within three stereo
sample frames across the measured 120 seconds after first sound.
The eight WinUAE scene clips correlate with the native soundtrack
in each window. The native offset measured from the clip end is
974–975 stereo samples in the six earlier clips and 13 in the two
credits clips. A single continuous WinUAE recording from fields
23,050 through 24,100 confirms that the relative lag decreases by
962 stereo samples (20.04 ms) across the quiet passage.

The register traces already differ at the guest writes. The player
clears the channel 0 DMA bit at `$0294C0` on field 23,565 in WinUAE
and 23,567 in Lightweight. The all-channel clear at `$02900A` occurs
on field 23,577 in WinUAE and 23,578 in Lightweight. The diagnostic run's
field trackers match the Release run through field 24,106. The cause
of the differing guest write timing is open. The images, PCM,
register traces and comparison scripts are retained under
`artifacts/demo-accuracy/rampage/main-60eb72d-endurance/`.

The `8891b3c` replay reaches field 23,585 with audio and no
unsupported features. All 849 CPU audio-register writes in the
two retained trace windows match the earlier native run by
field, raster, CCK, instruction address, register and value.
The channel-0 and all-channel DMA clears still land on native
fields 23,567 and 23,578. The player's DMA-enable handler
reads CIA-B ICR and writes CRA before updating DMACON at
`$0293B6`.

The preceding backward copy loop exits at guest PC `$028488`
in WinUAE field 23,570 and CopperScreen field 23,571. Both runs
then publish the same `$028DE8` initialization callback at
`$028AAC` in those fields. Seven fields later each installs the
same level-six vector, programs CIA-B Timer A for one-shot mode
with latch `$0180`, reads ICR and clears all four Paula DMA
channels. The one-field difference is already present at the
copy loop's exit. Its source remains open.

The final copy iteration through the return fetch has the same
106 ordered CPU transfers and costs 247 CCK in both runs.
Forty-six transfers occur in different relative slots.
The guest publishes the initialization callback 75 CCK
after the return fetch in WinUAE and 76 CCK after it in CopperScreen.
The preceding copy work already differs in how many 64-byte
iterations each engine completes per field.

At field 23,549 both runs issue the same 45 CPU BLTSIZE writes.
The level-one handler fetches its return at raster 301 CCK 73
in WinUAE and CCK 72 in CopperScreen. Both then fetch 14 copy
iterations. In fields 23,550 and 23,551, WinUAE skips the two
scroller blits at PCs `$03B136` and `$03B16A`. CopperScreen
first skips those writes at field 23,552. WinUAE fetches 50
copy iterations across the two earlier fields and CopperScreen
fetches 27. The sampled WinUAE slots at rasters 297–312 contain
726 blitter transfers in field 23,549 and zero in field 23,550.
The extra copy work coincides with a change in what the guest
requests from the blitter.

All 32 ordered CPU BLTSIZE sequences from WinUAE fields
23,541–23,572 agree with the native sequences two field labels
later. Matching the guest script counter pairs all 3,765
scroller-state checkpoints, from before initialization through
the copy window. The text pointer, countdowns and coordinates
agree in every pair. The WinUAE state is sampled before the
field's watched handler and the native state after the field,
so matching the snapshots uses the adjacent native field
label. The remaining phase difference is already visible in
the script counter before the scroller initializes.

A cold replay at `410e7a4` traced copy-loop entry and return,
then the guest's reset of the script counter to zero. The
guest takes the same branches and sets the next script pointer
to `$0369FE` in both emulators. Calibrating the field labels
with WinUAE's saved CPU clock and beam registers places the
three corresponding events within about 1,100 CPU clocks.
The entry-to-return interval
is 246,676 CPU clocks in CopperScreen and about 246,942 in
WinUAE. Both engines issue the two reset writes four CPU
clocks apart. The reference slot clocks are reconstructed
from the preceding PAL field and the DMA trace.

Near the later soundtrack transition, a WinUAE saved state and
a native instruction fetch with the same copy-loop registers
place CopperScreen about 8,200 CPU clocks ahead at that point.
The scheduler traces, WinUAE saved states and comparison scripts
are retained under `artifacts/demo-accuracy/rampage/script-start-410e7a4/`.

Fresh traces at `f559915` match all four sampled sequences of
guest audio and DMA-control writes through script count `$5A3E`.
At `$5A3F`, a WinUAE memory watch places the player's `$0DBA`
read before the backward copy overwrites that music pattern row.
CopperScreen has copied the row by the end of field 23,569. The
following handler reads `$00` from it and takes the nonnegative
branch at `$0290CE`. WinUAE reads the preceding `$80` and takes
the negative-byte path. The guest writes and row pointers diverge
before the next song is initialized.

The 140,000-byte copy enters at WinUAE watch field 23,479 and
native field 23,481. With the two labels aligned, CopperScreen
fetches the iteration entry once more in the first field and 20
more times cumulatively by WinUAE watch field 23,549. Saved
destination pointers confirm that the lead grows across the copy.
The two engines typically fetch 27 iterations per field in the
early steady interval, with CopperScreen periodically reaching 28.
The CPU and DMA slot difference behind that gain remains open.
The copy entry traces and saved states are retained under
`artifacts/demo-accuracy/rampage/copy-entry-23550/`.

Paired DMA traces place the first handler's `RTE` fetch at
raster 281, CCK 13 in WinUAE and raster 280, CCK 114 in
CopperScreen. The copy entry is 203 CCK earlier relative to the
native beam. In the steady field twelve fields later, both engines
fetch `RTE` at raster 289, CCK 202. Their first copy iterations
resume at CCK 158 and 156 of raster 290, respectively. The sampled
uncontended iterations span 189–191 CCK in both engines. The
existing byte and word predecrement corrections in the local
Copper68k development package reproduce all 16,315 native trace
records in those windows and the same `$0DBA` read at `$5A3F`.

An independent slow-to-Chip RAM copy reproduces the prefetch-order
difference with both Copper and bitplane DMA active. The no-DMA
and bitplane-only runs match all 695 CPU transfers in order and
all 256 destination words. With both DMA channels active, all 128
destination words match. In the variant that saves registers
before the copy, WinUAE refills before the first `MOVEA.L` source
read. CopperScreen refills after that read. The traces and
standalone fixtures are under
`artifacts/demo-accuracy/rampage/copy-bus-slot-23479/`.

The fixture also isolates a two-CPU-clock error before the first
operand read of `MOVEA.L -(An),Am` in Copper68k 1.5.20. Moving
the address formation clocks ahead of the read aligns the no-DMA
fixture's first operand at raster 96, CCK 59 and matches the full
1,529-CCK interval. The control with a register save and three
bitplanes also matches its 855-CCK interval. Under Copper and
bitplane contention, the traces still differ in prefetch order.
WinUAE refills `$031108` during `SUBQ.W` before the first source
read. CopperScreen refills it during `MOVEA.L`, after reading both
words. Later in the same iteration, CopperScreen can fetch the
successor before the `MOVEM.L` stores, and WinUAE fetches it after
the final store.
[MC68000 User's Manual, Table 8-1](https://www.nxp.com/docs/en/reference-manual/MC68000UM.pdf)

Copper68k main contains the address-formation correction.
The production build used Copper68k 1.5.20 when this comparison was recorded.
[Copper68k source correction](https://github.com/ilehtoranta/CopperMod/commit/776818ecb9277aae90adc53a94f3f59f19fef7b1)

The native PCM also shows constant levels that change with
volume writes during the quiet interval, with audio DMA off.
The waveform becomes dynamic again at native field 23,584.
The WinUAE WAV stays at zero until its waveform restarts. The
CPU trace, Chip RAM snapshots and PCM analysis are retained
under `artifacts/demo-accuracy/rampage/audio-player-23568/`.

The `MOVEA.L` candidate reads the original `$80` at `$0DBA` at
script count `$5A3F`, agreeing with WinUAE. The ordered audio
writes now agree for WinUAE watch fields 23,565–23,569. The first
remaining mismatch is the length written to `AUD0LEN` at PC
`$0294CC` in WinUAE watch field 23,570 and native field 23,572.
WinUAE writes `$0689` to Paula before the foreground track
initializer at `$028E30` writes `$0536` to the sample table at
`$02A7BA`. In CopperScreen the preceding field's copy has already
returned, and the initializer updates the table before the player
reads it. The watch logs are retained under
`artifacts/demo-accuracy/rampage/aud0len-23570/`. The
24,110-field PCM replay still measures a 962-sample lag change
across the quiet interval. All 7,691 differences from the previous
native capture in the PCM comparison window fall within the
held-level interval.

The candidate completes all 38,028 fields with live PCM and an
RGB match to the retained native credits frame. All 547 focused
CPU tests and 1,676 engine diagnostics pass, with seven optional
engine cases skipped. The production solution builds after staging
the exact filesystem service package from its release archive.
The candidate replays and comparisons are retained under
`artifacts/demo-accuracy/rampage/copy-bus-slot-23479/movea-candidate/`.

The MC68000 predecrement `MOVEM.L` fix makes the final queue
refill follow the register writes even when those writes cross the
nominal retirement cycle. The next `SUBQ.W` then fetches `$031108`
before `MOVEA.L` reads the source. The later `MOVEM.L` writes all
16 words before fetching `$03111C`, in the same order as WinUAE.
[WinUAE cycle-exact MOVEM generator](https://github.com/tonioni/WinUAE/blob/6030/gencpu.cpp#L4641-L4746)
[Copper68k source correction](https://github.com/ilehtoranta/CopperMod/commit/b1b852c4d68c0447574b9c41a669449681e9009c)

All five standalone fixtures match the observed WinUAE CPU transfer
sequences, including all 361 transfers captured in the control with
a register save and both DMA channels. The three-bitplane control
and the Copper plus three-bitplane control without the register
save match every bus slot across 695 and 351 transfers, respectively.
Three other fixtures retain slot offsets. The no-DMA copy spans
1,530 CCK in CopperScreen and 1,529 in WinUAE. The candidate passes
550 focused CPU tests and 1,676 engine diagnostics, with seven
optional engine tests skipped. Comparison scripts and traces are
retained under `artifacts/demo-accuracy/rampage/copy-bus-slot-23479/`.

The local `MOVEM.L` candidate completes all 38,028 fields with
nonzero PCM and matches all 908 × 313 credits pixels from the
`MOVEA.L` candidate. The copy still begins at native field 23,481,
raster 282, CCK 10. The player still reads `$80` at script `$5A3F`.
The foreground initializer writes `$0536` to `$02A7BA` at raster
308, CCK 15 of native field 23,571, and Paula receives `$0536` at
raster 2, CCK 118 of the next field. The `AUD0LEN` race against
the WinUAE write of `$0689` remains open. This replay used a local
development package. The production build used Copper68k 1.5.20 when this replay was recorded.

The wider cold WinUAE trace reproduces all 922 CPU slots in the
earlier copy-entry capture. At script `$59E6`, CopperScreen reads
the level-one vector and increments the script counter four CCK
ahead. Both Copper lists request the interrupt at raster 0, CCK 5.
The stacked return PC already differs when the interrupt arrives.
The first change to the offset within the handler is the high-word read of
`TST.L -(A1)` at `$028D5E`. It requests its source two CPU clocks
early. The gap grows to 126 CCK at the handler's `RTE` and 203 CCK
at the copy entry. The probe uses the same one-drive PAL configuration
and ADF SHA-256 `470DF16CF52DC7B028E850CAF7F2EE7C1992C764EF821F31DEEE9BA1CBC6C08E`.

In the control at script `$59E4`, the vector and script count
transfers occupy the same slots. An `ADD.W D0,(A0)` at `$02907C`
reads `$029070` at raster 1, CCK 37 in both engines. WinUAE refills
`$029080` before writing `$029070`. CopperScreen reverses the two
transfers. The regression checks a following immediate operand that
is overwritten by the add. Both dispatch tables and the scalar
interpreter preserve the prefetched value after the correction, with
zero and ten wait clocks on the operand read.
[WinUAE cycle-exact arithmetic generator](https://github.com/tonioni/WinUAE/blob/6030/gencpu.cpp#L5611-L5681)

The `TST.L` correction moves address formation ahead of the high-word
request and keeps the existing low-word and IPL phases. Without it,
the request occurs at CPU clock 16 instead of 18 in all three
interpreter paths. The regression verifies that the low-word read and
subsequent fetch each follow four CPU clocks apart. The bus traces
for both fields are under
`artifacts/demo-accuracy/rampage/copy-handler-23479/`.

The standalone A500 fixture isolates both operations. The baseline
uses the updated immediate value `$0005` after `ADD.W` and reads the
first `TST.L` word two CCK after the queued opcode fetch. The candidate
uses the prefetched `$0004` and waits three CCK, matching the WinUAE
result and all 30 recorded transfer identities. The fixture and
comparison are under `copy-handler-23479/operand-fixture/`.

The local package with both corrections completes 38,028 fields
with nonzero PCM and a byte-identical credits BMP. The first copy
entry moves 16 CCK later to native raster 282, CCK 26, which is
187 CCK ahead of WinUAE. The sample length mismatch persists.
The player writes `$0536` to `AUD0LEN` at native field 23,572,
raster 2, CCK 110. The reference still writes `$0689`.
The candidate passes 559 focused CPU tests and 1,676 engine
diagnostics, with seven optional cases skipped. The production
Release build passes with the published Copper68k 1.5.20 package.
[Copper68k source correction](https://github.com/ilehtoranta/CopperMod/commit/c44648f742abc14e098796df7d9533cfec51d12c)

Under contention, `MULU.W (4,A0),D3` at `$03F63E` could fetch
`$03F644` before reading `$03F08A` when the instruction started
without its displacement in the queue. The corrected MC68000
sequence reads the operand first and matches all six observed
WinUAE transfers. All 9,584 CPU access types and addresses match
in order from the script update through the interrupt return
fetch. The bus phase offsets and the read from `$DFF066` still
differ in the capture. [Copper68k source correction](https://github.com/ilehtoranta/CopperMod/commit/ba23d5e1bed62475f99b5fa640d7e5b046395aa4)

The local development package completes all 38,028 Rampage
fields with nonzero PCM, a byte-identical credits BMP, and the
same final CPU and hardware checksums as the preceding candidate.
The copy starts 187 CCK early. The later `AUD0LEN` write of
`$0536` still differs from WinUAE's `$0689`. The candidate passes
579 focused CPU tests and 1,676 engine diagnostics, with seven
optional engine tests skipped. The production Release build
uses the published Copper68k 1.5.20 package.

The paired Hardwired replays use the same PAL A500, ROM, disks,
media changes, and engine build. Both complete all 42,000 fields
with the same per-field CPU clock, PC, and audio sample count.
PCM, the captured disk and instruction traces, Paula state, and
seven scene captures match exactly. Comparisons are retained under
`artifacts/demo-accuracy/rampage/copy-handler-23479/mulu-candidate/`
and `artifacts/demo-accuracy/rampage/copy-handler-23479/hardwired-mulu-control/`.

The per-field copy trace records 22 more loop-entry fetches in
CopperScreen by the end of aligned fields 23,568 and 23,570.
The native counts include four repeated destination pointers.
CopperScreen fetches the return instruction at field 23,571,
raster 305, CCK 54. The WinUAE return belongs to the next aligned
field. In the 23,491 and 23,493 comparison window, measured
loop spans in both runs range from 189 to 195 CCK. CopperScreen
fetches the interrupt return instruction 88 CCK earlier and the
first copy-loop instruction 14 CCK later. The progress trace is
retained in `copy-handler-23479/mulu-copy-progress/`.

The paired DMA window for those fields shows 77 CCK from the
WinUAE RTE fetch to the restored PC fetch and 142 CCK in
CopperScreen. The complete return-to-loop window contains 42
observed bitplane slots in CopperScreen and nine in WinUAE.
The stacked PC resumes CopperScreen at the `MOVEM.L` at `$028456`.
WinUAE resumes at `$02845A` after that store. The first subsequent
loop fetch takes 143 CCK from the resumed PC in CopperScreen and
106 CCK in WinUAE. The aligned
bus comparison is in `copy-handler-23479/mulu-copy-resumption/`.

The first copy-count lead reappears in WinUAE field 23481
and CopperScreen field 23483. Both take 196 CCK from the RTE
opcode fetch to the resumed opcode fetch. WinUAE resumes at
`$02845A` and runs the second half of a copy iteration.
CopperScreen resumes at the `DBRA` at `$02846E`. All 30 full
iterations observed in both captures have identical ordered
CPU transfer addresses and values. The first common iteration
starts 237 CCK earlier in CopperScreen. The lead settles at
128–132 CCK after the first six common iterations. In the
preceding field, the first four common iterations start one
raster earlier in CopperScreen and take exactly the same
number of CCK. The captures use the same guest script counter
to align the two field numbers.

The first field with a copy-count lead has 42 CPU writes to
`BLTSIZE` in the same order with the same values. The second
blit starts and ends in the same CCK in both traces. The first
CPU timing difference after that blit is the replacement
prefetch of the indexed `LEA` at `$03F5C4`. WinUAE fetches
`$03F5C8` at raster 81, CCK 103. CopperScreen fetches it
at CCK 101. The third `BLTSIZE` write follows two CCK earlier
in CopperScreen. The slot and instruction comparisons are
in `copy-handler-23479/mulu-copy-first-drift/`.

The [Copper68k indexed LEA correction](https://github.com/ilehtoranta/CopperMod/commit/58b88ece3fcf6c1861d038c147de04e0c2b49a31)
places two internal 68000 clocks before each of the two refills
and lets each previous transfer retire before the next delay.
The address register and PC-relative forms retain 12 clocks
without contention. The fixture checks both refills with chip
bus timing and with early instruction-word publication, including
an injected 12-clock wait.

With the corrected development package the first copy-loop
fetch in the sampled field matches WinUAE at raster 283, CCK 209.
The complete 313-raster reference recovers the fetch at raster 312,
CCK 71. It normalizes the final write duplicated at the next field
boundary to raster 312, CCK 225. The retained development build
matches all 31 loop-entry slots and all ordered copy reads and writes.
The current Copper68k development source matches all 31 copy blocks
with the first fetch seven CCK earlier. The published 1.5.20 build
performs 32 fetches in that field. All three builds reach the same
credits image at field 38,028. The final blit in the retained indexed
LEA build begins and ends in the same reference slots. At the aligned
soundtrack switch, CopperScreen writes
`AUD0LEN=$0689` on field 23572, then writes `$0536` to the
track table at `$02A7BA` later in that field. WinUAE records
the same values in the same order on its field 23570.
The prior build updates the table the preceding field and
writes `AUD0LEN=$0536` at the switch. The corrected replay
completes 38,028 fields with real PCM, the same credits image
as the prior build, and no unsupported feature flags.
Captures are in `copy-handler-23479/lea-bus-tail-candidate/`.
A separate correction handles CPU reads of the four OCS/ECS blitter
modulos. Agnus writes the full chip bus word to the selected modulo
register. The CPU sees the undriven-bus readback. The standalone PAL
A500 fixtures confirm that word reads and both byte lanes write
`$33C0`, with the same destination data as explicit writes. Rampage's
first `$DFF066` read in the sampled handler returns `$FFFF` as in
WinUAE. A later DMA-adjacent read still differs in value and beam
position. With Copper68k 1.5.20, the corrected build completes 38,028
fields with the same replay fingerprints and all five final-field
files byte-identical to the pinned control. The paired Flexible Zoom
retention captures match all 4,889 state rows and 1,890 images through
the return to the selector. The full-field trace and fixture evidence
are in
`artifacts/demo-accuracy/rampage/current-stack-timing/`.

A bootable PAL OCS fixture then sampled 1,024 CPU reads of `$DFF066`
and absent `$DFF07C` on `e59f937` with Copper68k 1.5.21 and stock
WinUAE 6.0.3. It used the same Kickstart 1.3 ROM, 512 KiB Chip RAM,
512 KiB Slow RAM and one DF0 in both runs. Two loop cadences sampled
each register with bitplane DMA disabled and with a plane filled with
`$5A5A`. The reference trace pairs each read with the guest's subsequent
store of the returned word. At the same raster and CCK, all 138 reads
after bitplane transfers returned `$5A5A` in both emulators, and all 231
reads after idle returned `$FFFF`. At the eight shared locations after
refresh, WinUAE returned the prefetched opcode `$32C0` and CopperScreen
returned `$FFFF` while its latch still held `$32C0`. All 26 such WinUAE
opcode returns followed refresh, spanning all four refresh slots.

In the recorded Rampage handler at PC `$03F664`, WinUAE field 23,479
reads `$2D46` at raster 261 CCK 5 immediately after refresh. `$2D46`
is the instruction word fetched at `$03F668`. The older native 1.5.20
replay with the modulo strobe reads `$0676` on the corresponding field
23,481 at raster 260 CCK 106, after the Copper writes that word to
`$DFF188`. In WinUAE's next field the same instruction returns `$FFFF`
after an idle slot. The retained indexed LEA development replay reaches
the reference read in the identical beam slot. In the 1.5.20 replay the
first of the 40 `$3481` blits starts two CCK early and the last starts
40 CCK early. The `$03F5F0` `DBRA` fetch after the final blit is 163 CCK
early.

The fresh `e59f937` replay with published Copper68k 1.5.21 matches all
40 `$3481` blit start positions and reaches both modulo reads at the
reference beam positions. The first read still returns `$FFFF` in both
emulators. The second returns `$FFFF` in CopperScreen with `$2D46` in
its latch, isolating the refresh readback difference with the CPU phase
aligned. The later soundtrack switch writes `AUD0LEN=$0689` on native
field 23,572, the corresponding WinUAE field 23,570. The replay reaches
the credits on field 38,028 with real PCM and no unsupported flags.
The final image, that field's PCM and both RAM snapshots are byte-identical
to the archived current-CPU replay. Continuous audio alignment was outside
the scope of this capture.

WinUAE's write-only read checks the timestamp of the last RGA operation,
which includes refresh. The refresh path leaves its 16-bit data latch
untouched. This explains the reference result without evidence that
OCS hardware returns the prefetched word after refresh. The physical
case remains open under LWA-BUS-001.
[WinUAE 6.0.3 readback](https://github.com/tonioni/WinUAE/blob/6030/custom.cpp#L7255-L7305)
and [refresh handling](https://github.com/tonioni/WinUAE/blob/6030/custom.cpp#L12056-L12087).
The fixture, comparison scripts,
source patches and captures are in
`artifacts/demo-accuracy/rampage/modulo-beam-residue-e59f937/`.

The paired Hardwired replay reaches `$03D308` at field 42,000
with the same final image and 40,382,634 captured samples per
channel on both builds. Five of seven sampled images are byte
identical. Fields 19,902 and 38,700 and the full PCM differ
from the previous build. The paired evidence is in
`copy-handler-23479/hardwired-lea-bus-tail-candidate/` and
`copy-handler-23479/hardwired-mulu-control/candidate/`.

Starting a stopped CIA one-shot by writing the high latch byte
now fills the E-clock input pipeline used by a force-load start.
With latch `$0004`, the boot fixture measures 80 CPU clocks from
the accepted start write to IRQ for timers A and B on each CIA
in WinUAE. The previous high-byte path took 44 clocks in all
four cases. The corrected high-byte path and the force-load
control both take 80 clocks in all four cases. The two timer
regressions fail on the old engine and pass with the fix.
[WinUAE 6.0.3 high-latch timing](https://github.com/tonioni/WinUAE/blob/6030/cia.cpp#L1522-L1564)

In Rampage the corrected CIA-B Timer A asserts IRQ 3,880 CPU
clocks after the high-byte write in the sampled transition,
matching the WinUAE interval for latch `$0180`. The Release
replay reaches the credits at field 38,028. All 838 native
images match the previous run byte for byte, including all
433 same-field WinUAE comparisons in the aligned viewport.
The soundtrack lag still changes by 962 stereo samples
across the quiet passage. The Lightweight diagnostics pass
1,676 tests with seven optional skips.

The continuous audio replay on `2079c5e` and published Copper68k
1.5.21 completes 24,110 fields. Compared with the retained WinUAE
6.0.3 WAV, the lag is 1,294 stereo samples before the quiet passage
and 333 after it at 48 kHz. The change is 961 samples (20.021 ms).
The instrumented and uninstrumented native PCM and field markers
are byte-identical. Native images at fields 23,980 and 24,100 also
match the prior replay pixel for pixel.

A fresh cold WinUAE trace pairs the guest's all-channel DMA clear
at `$02900A` on field 23,577 with native field 23,579. The earlier
track table write at `$028E30` also has this two-field offset.
The foreground initializer at `$028F78` sets the player countdown
at `$029F16` to six at raster 290 CCK 196 on the WinUAE clear
field. On CopperScreen it sets six at raster 312 CCK 134 in field
23,578, before the next field's player call at `$0290A0`. That call
decrements the new value to five before CopperScreen reaches
the clear, while WinUAE reaches its clear with six remaining.
The countdown reaches zero in native field 23,584 and reference
field 23,583. Both calls then write `$8003` to `DMACON` from
`$0293B6`, and the first 16 DMA transfers match by raster, CCK,
channel, address and data. The phase difference is already present
at the foreground countdown reset. Its earlier execution on the
native replay remains open. The PCM and cold-boot traces are in
`artifacts/demo-accuracy/rampage/main-2079c5e-audio-transition/`.

The paired cold initializer traces on `dd3bfbc` and WinUAE 6.0.3
put the lead at the return from the preceding copy. The final
`$028446` fetch and the `$028488` return fetch are each 303 CCK
early in CopperScreen on field 23,572, paired with WinUAE field
23,570. The first initializer fetch at `$028DF0` is 304 CCK early.
That lead narrows to 229 CCK by the first fetch of the last loop at
`$028F66`, which fills the 256-byte table at `$02A616`. The first
249 same-field loop fetches differ by 227–229 CCK. The native run
reaches the countdown reset before vertical blank. WinUAE resumes
the loop after its display interrupt, at raster 290 of the next
field, and resets the countdown there. That interruption expands
the lead from about one scanline to nearly a field.

A diagnostic control delays only the first `$028DF0` fetch by
608 CPU clocks, placing it at WinUAE's beam position. The countdown
store moves to native field 23,579, raster 291 CCK 61, after the
display interrupt. The PCM through the preceding field is identical
to the baseline. In the 24,110-field control, all six measured windows
on each side of the quiet passage correlate at the same lag of
1,294 stereo samples. The baseline changes from 1,294 to 333.
The recorded copy prefetch counts first differ on paired fields
23,498 and 23,500, with 27 in WinUAE and 29 in CopperScreen.
The cause of the earlier copy completion remains open. The control
and paired trace are in
`artifacts/demo-accuracy/rampage/main-dd3bfbc-initializer/`.

Cold traces on `a986494` and WinUAE 6.0.3 resolve the first unequal
copy prefetch count. On the preceding paired fields 23,497 and
23,499, both fetch `$028446` 27 times. CopperScreen nevertheless
completes the common block at `$019B20` 112 CCK earlier. It finishes
the following 64-byte block at `$019AE0` at raster 312 CCK 226.
WinUAE finishes the first half of that block before servicing the
interrupt and writes the last word after `RTE` at raster 290 CCK 208
of field 23,498. Its exception frame returns to `$02845A`, whereas
CopperScreen returns to `$028446` after already completing the block.

On paired fields 23,498 and 23,500 both complete 27 captured blocks.
CopperScreen's 29 entry fetches include the refetch at the same
destination `$019AE0` after the interrupt and a final fetch at
raster 312 CCK 223 for a block that completes in the next field.
The same native fetch pattern repeats on field 23,520. All 80 common
complete blocks across the three captured fields have identical
words. The full-field trace also matches the 42 ordered `BLTSIZE`
values and the blitter, bitplane and Copper transfer counts. The
timing lead therefore predates the first unequal prefetch count.

With the same engine and media, the retained
`1.5.21-dev.rampage-lea.2` CPU package matches every copy-fetch
position and the `RTE` fetch in all four sampled reference fields
23,497–23,499 and 23,518. The published CPU differs on these fields.
It also matches the reference bus order of the indexed `JSR` at
`$0299E2`: the target fetch precedes the high and low return-address
writes. The retained package fetches the fall-through and writes
the low word first. The matched copy positions in that control
cannot establish the accuracy of its individual CPU cycles.

At the original copy entry on WinUAE field 23,479 and published
CPU field 23,481, the interrupt frame writes and vector reads use
the same beam positions. WinUAE saves `$028DA2`, the `BEQ` after
the foreground longword read. The published CPU saves `$028DE0`,
the target of that branch. The RTE fetch matches at raster 281
CCK 13, then the native foreground skips the branch already taken
and reaches the first copy fetch seven CCK earlier. The cause of
the earlier foreground phase at interrupt entry remains open. The
paired traces and package control are in
`artifacts/demo-accuracy/rampage/main-a986494-copy-opportunity/`.

The published Copper68k 1.5.22 replay on the same machine and media
matches 1.5.21 at the first copy entry in field 23,481 and at every
copy and RTE fetch in the four paired fields above. All recorded CPU
transfers and observed DMA slots in native field 23,500 match between
the two packages. The first copy fetch remains seven CCK ahead of the
WinUAE reference. The focused run reached field 23,523.

The preceding field already enters the level-one handler with a
different return address. In WinUAE field 23,478 and native field
23,480, the low PC word is stored at raster 0 CCK 22. WinUAE stacks
`$0281A2` and CopperScreen stacks `$02819E`. Both fetch `RTE` at raster
283 CCK 13 and perform the same following bus addresses at the same
positions through the low PC read. WinUAE executes the short
back branch and reaches `$02819E` six CCK after CopperScreen. The
phase difference is already present before the copy loop and its
first foreground `MOVE.L` interrupt.

A standalone PAL OCS disk uses the same displaced longword read and
taken `BEQ`, with 16 Copper-triggered level-one interrupts. The
debugger records 15 request slots, all matching CopperScreen. Across
22 cross-run pairs with identical CPU transfers in the preceding
20 CCK, both CPUs stack the same PC. The case numbers themselves
can differ because the foreground loop reaches the same request
slot at a different phase. This fixture leaves the earlier demo
phase difference open.

The full Release replay at `f58fbd3` completes 38,028 fields with
Copper68k 1.5.22 and 36,563,866 stereo sample frames. All 433 sampled
WinUAE images match at the same field in the aligned viewport. All
838 native images, including the full credits image, match the
retained `60eb72d` run byte for byte.
Eight soundtrack windows correlate between 0.99610 and 0.99962.
The inferred soundtrack lag changes from about 974 samples before
the quiet passage to 13 samples after it. The replay, fixture and
cycle traces are retained under
`artifacts/demo-accuracy/rampage/main-f58fbd3-endurance/`.

#### Current Rampage soundtrack transition replay

The PAL OCS one-drive control uses the same engine and original
Rampage ADF for published Copper68k 1.5.24 and development CPU source
`50239ab`. Both cold boots complete field 24,110 at CPU clock
3,425,898,886. The 1,033,646 captured stereo frames and all field
markers are byte-identical across the two packages. Compared with
retained WinUAE 6.0.3 PCM, the six accepted windows before the quiet
passage lag by 1,294 stereo samples and the five accepted windows
afterward lag by 333. The shift is still 961 samples (20.021 ms) at
48 kHz. The current waveform differs from the archived 1.5.21 capture
in 305,835 stereo frames. The two longest digital-silence intervals
and both median lags agree with that archive.

The current register trace preserves the PCM and field markers. Its
countdown writes and DMA clear/re-enable writes through the sampled
transition match the archived 1.5.21 trace. The foreground code at
`$028F78` stores six in `$029F16` on native field 23,578, raster 312
CCK 134. WinUAE stores it after vertical blank on reference field
23,577, raster 290 CCK 196. With the two-field scene alignment,
CopperScreen has already decremented the new value to five when it
clears audio DMA. Its first `$8003` re-enable at field 23,584, raster
15 CCK 173 is one field earlier in the aligned sequence. The
foreground timing before the countdown reset remains open. The
current captures and comparison scripts are under
`artifacts/demo-accuracy/rampage/current-50239ab-audio-window/`.

The expanded predecessor trace pairs WinUAE fields 23,473–23,480
with native fields 23,475–23,482 using the script counter at
`$0289CA`. The repeat matches all 7,314 overlapping archived WinUAE
CPU transfers from fields 23,478–23,480. Both Copper lists write
`INTREQ=$8004` at raster 0 CCK 5 on all eight paired fields.
At the first captured pair, WinUAE stacks `$028D9A` at CCK 16 and
CopperScreen stacks `$0281A2` at CCK 20. The difference is already
present five fields before the previously traced return-address split.

On the last three rasters of the six polling fields, all 81 sampled
WinUAE and 80 native complete 39-CCK polls within a single raster
have the same 18 bus addresses, access types and relative slots.
The two executions reach those polls at different absolute slots.
On paired fields 23,477 and 23,479, the 36 transfers from `RTE`
through the stacked PC read share the same slots and addresses.
The following fetch uses `$02819E` in WinUAE and `$028D9A` in
CopperScreen, following the different PCs saved at the interrupt.
Each trace captures 12 complete polls crossing raster 310 or 311.
The two with matching start slots, 310/214 and 311/222, match at
every CPU transfer. The earlier phase difference remains open.
The comparison is in `aligned-spindle/raster-crossings-comparison.log`.

The wider diagnostic run through field 24,110 preserves all PCM
and marker bytes from the uninstrumented capture. The retained
reference, native bus events and analysis are in
`reference-predecessor/`, `handoff/` and `predecessor-comparison.txt`
under the current soundtrack capture directory.

The expanded cold-boot watch pairs 700 consecutive script ticks from
one through 700, with the native field marker two higher throughout.
Both runs first save PC `$028D9A` and SR `$0008`. At the second tick,
WinUAE saves `$02C8C4` and `$0011`, while CopperScreen saves `$02C8D6`
and `$0010`. The first interrupt's low return-address word is written
at raster 236 CCK 52 in WinUAE and raster 232 CCK 50 in CopperScreen.
The cold watch preserves the baseline audio samples and field markers.

The loader had already transferred control to `$028000` 905 CCK
before WinUAE at the same point in the script sequence. The last disk
decode exits at `$00176E` 957 CCK early. The intervening beam wait
counts 193 raster changes in both runs. The raw disk captures also
show different rotation positions within the read buffer. Matching
track 9 sectors 4–7 places the same sector headers 3,262 bytes apart
in the two buffers. WinUAE randomizes the insertion position and its
motor-ready delay. Changing only its seed from 1795535325 to
1795535326 moves script tick one from field 326 to 327 and changes
tick two's saved PC and SR to `$02C8D6` and `$0000`. The early replay
comparison remains sensitive to the floppy starting state.
[WinUAE 6.0.3 insertion](https://github.com/tonioni/WinUAE/blob/6030/disk.cpp#L1662-L1669)
and [motor-ready delay](https://github.com/tonioni/WinUAE/blob/6030/disk.cpp#L1301-L1309).

The initialization loop at `$028B92` also exposes a separate MC68000
address timing error in `CLR.W -(A1)`. With the fetch at `$028B94` as
slot zero, WinUAE issues the operand read, queue refill, write and
next fetch at offsets 3, 5, 7 and 10 CCK. The baseline uses 2, 4, 6
and 10. Copper68k `a26f6e0` places the two CPU clocks of address
formation before the byte or word predecrement read for `CLR`,
`NEGX`, `NEG`, `NOT` and `TST`. The ten new opcode cases fail on the
baseline and pass with the correction. The corrected native loader
matches WinUAE at all five relative slots. It enters `$028000` at
the same beam position as the native baseline.
[WinUAE 6.0.3 68000 CLR.W](https://github.com/tonioni/WinUAE/blob/6030/cpuemu_13.cpp#L114615-L114652).

With the local `1.5.25-dev.predecrement-unary.1` package, Rampage
reaches the credits at field 38,028 and Hardwired reaches its
field 42,000 checkpoint. The final images, PCM, registers and RAM
dumps match the prior development package in both replays. Rampage's
continuous 48 kHz soundtrack-window PCM and field markers are also
byte-identical to the prior replay, with the same 961-sample change
in lag against WinUAE. The Release production solution builds and the
separate Lightweight diagnostic suite passes 1,720 tests with seven
optional skips. The published package pin is 1.5.24. Evidence is under
`artifacts/demo-accuracy/rampage/current-50239ab-audio-window/`,
including `predecrement-unary/` for the corrected replay and the
alternate WinUAE seed.

For track 9 sectors 4–7, the three sector-header intervals are
61,061, 60,838 and 61,061 CCK in both emulators. The alternate
WinUAE seed also moves the `AUD0LEN=$0689` write and the all-channel
DMA clear one field later. All 63 uniquely paired audio register
writes in the two sampled windows move by one field. The alternate
run saved the register trace and ended without a WAV, leaving the
alternate-seed PCM lag unmeasured. The focused MC68000/MC68010
and interpreter suite passes 1,026 tests with four optional skips.

The complete interrupt watches for the two WinUAE seeds agree on
saved PC and SR at every aligned script field from 22,000 through
23,595. Both cold handoff traces reset the countdown to six at
raster 290 CCK 196 on script tick `$5A48`, clear audio DMA at
291/218 on that tick, then restart it at 15/175 on tick `$5A4E`.
The first 16 audio DMA transfers match by beam position, channel,
address and data. Two cross-raster foreground polls in the earlier
WinUAE and native captures share entry slots, at raster 310 CCK 214
and 311 CCK 222. Both pairs agree on all operand and instruction
transfer slots and on the next loop entry.

A native replay control sets the parked floppy position once after
reset, before motor activation. The same Copper68k `50239ab` build
and original ADF boot at all eight sampled positions. Three alternate
positions were replayed through field 24,110. At 591,149 CCK, the
soundtrack window is byte-identical to the zero-position replay and
its median lag changes from 1,294 to 333 stereo samples. At 354,689
and 667,838 CCK, the countdown reset moves from script tick `$5A47`
to `$5A48`, matching both WinUAE runs. Their median lags are constant
across the transition at 333 and 2,256 stereo samples, respectively.
The native soundtrack shift is sensitive to the boot phase. How the
native and reference execution paths diverge before the initializer
remains open. The phase controls, scripts and captures are in
`seed-handoff/` under the current soundtrack capture directory.

Four additional WinUAE seeds repeat the same six-tick interval from
DMA clear to restart. All six clear DMA on script tick `$5A48` with
no intervening countdown decrement after the reset. The cold native
bus watches preserve the PCM and field markers of their respective
phase controls. At tick `$5A48`, the zero-position run saves PC
`$028FBA`, past the table fill. The 354,689 and 667,838 CCK runs save
`$028F68` and `$028F6A` inside the table loop. WinUAE saves `$028F66`.

The 354,689 CCK run fetches the preceding copy return at `$028488`
on raster 306 CCK 138, exactly matching the retained WinUAE trace.
The zero-position run fetches it 303 CCK earlier, at 305/62. Later,
both native runs resume `$028F3A` at 290/86 after the interrupt on
script tick `$5A47`. The first operand read uses `$02A210` in the
zero-position run and `$02A1FE` in the shifted run. The latter
enters the final table loop 317 CCK later and resets the countdown
after the next display interrupt. Across the 70 retained reference
fields from 23,480 through 23,549, the shifted run matches the
reference count of `$028446` fetches on 67 fields. The zero-position
run matches on 52. This places the difference upstream of the final
initializer loop and the Paula DMA restart.

The complete copy-write watches align all 92 script fields. Each run
writes the same 69,984 words at the two regular copy stores, covering
2,187 complete 64-byte blocks. Counting the final write of each
block, the zero-position run completes 118 blocks one aligned field
early. The 354,689 CCK run completes 12 blocks one field early.
Both diagnostic runs preserve their respective PCM and field markers.

The first early completion in the zero-position run is block 560,
ending at `$019AE0`. It writes the last word at raster 312 CCK 226
in native field 23,499. WinUAE finishes the same block in field
23,498 at raster 290 CCK 208 after its interrupt returns to
`$02845A`. The shifted native run finishes at raster 0 CCK 28 in
field 23,499, before it stacks `$02846E`. That run matches the
reference completion field for this block after alignment, with
substantially earlier bus timing.

At the last 352 timed destinations in the retained WinUAE tail,
the shifted native run matches every write by beam position and
value, including `$000420=$0536` at raster 305 CCK 113. The
zero-position run makes that write 303 CCK early at 304/37.
At the first copy entry, the original and repeated WinUAE traces
agree on all 3,348 overlapping CPU slots. WinUAE and the default
native run agree on the 36 transfer positions through the `RTE`
stack read. They resume different PCs, `$028DA2` in WinUAE and
`$028DE0` in CopperScreen. The taken branch at `$028DA2` leaves
WinUAE's first copy fetch seven CCK later. During rasters 282–309,
all 552 bitplane and 774 Copper DMA transfers occupy identical
positions. The cause of the incoming foreground phase difference
remains open. Evidence is under `copy-blocks/` in the current
soundtrack capture directory.

#### Rampage cold floppy startup control

WinUAE 6.0.3 seed 1795535325 parks the original ADF at bit 73,628
of a 101,344-bit track with the motor off. Its preloaded drive
starts with `/CHNG` cleared. Matching the parked bit in CopperScreen
requires 515,375 color clocks at the native revolution rate. With
the native power-up latch asserted, the first 212 CIA-B port and
direction writes match WinUAE by address, value and PC. Kickstart
then reads CIA-A PRA as `$E0` at `$FE9622`, pulses STEP at `$FE9678`
and `$FE967E`, and starts the motor on cylinder 1 with `$75` at
`$FEA112`.

A diagnostic run with the latch cleared reads `$E4` at the same
cycle. All 231 CIA-B writes through motor start match WinUAE. The
ROM starts the motor on cylinder 0 with `$77` at `$FEA112`. WinUAE
save-state controls differing only in the initial drive-change flag
reproduce both branches at the same parked bit. In the asserted
case, the selected pulse clears the latch and leaves the drive on
cylinder 1 until the ROM seeks back to cylinder 0. Both native
controls reach the first script tick at field 328.

All eleven disk reads match by track and order in each matched
latch pair. The first Kickstart arm is within 20 bit cells of the
reference with the latch cleared and within nine with it asserted.
Across all reads, the maximum angular differences at arm and
completion are 40 and 26 bit cells for the cleared pair and 82 and
34 for the asserted pair. The final destination pointers can still
differ by one or two words. The additional disk trace preserves
the complete 450-field native checkpoint table in each control.

Both WinUAE restores reset and clear on tick `$5A48` and restart
on `$5A4E`, reproducing the cold reference. The two native replays
through field 24,110 have identical sample markers and all 1,033,646
captured stereo samples match byte for byte. Both still reset the
countdown on `$5A47` and retain the same 961-sample soundtrack lag
change. The initial latch explains the extra startup seek. The
later handoff difference persists in the matched-latch comparisons.

The [Amiga Hardware Reference Manual, Appendix E](https://www.theflatnet.de/pub/cbm/amiga/AmigaDevDocs/hard_e.html)
specifies that the change latch is set on power-up and clears after
insertion and a selected step. The [WinUAE drive reset](https://github.com/tonioni/WinUAE/blob/6030/disk.cpp#L819-L832)
initializes the flag from whether an image is already present. The
native power-up behavior is retained. The control traces and scripts
are under `aligned-spindle/` in the current soundtrack capture directory.

#### Rampage final track and loader handoff

At the matched parked angle, the final track 9 read places complete
sectors 8–10 at the same offsets in both emulators. Beyond the gap,
the six shared complete sectors in the stock WinUAE buffer start
16 bits earlier. They decode to the same original ADF payloads.
Sector 0 decodes in the native buffer. With WinUAE's random gap-bit
skips disabled, the reference also decodes sector 0 and the complete
6,528-word buffer matches the cleared-latch native run byte for byte.
The WinUAE setting controls the diagnostic reference's synthesized
gap behavior. [WinUAE drive gap and jitter implementation](https://github.com/tonioni/WinUAE/blob/6030/disk.cpp#L3890-L3896).

A native control substitutes the complete reference buffer at the
first loader read, after the physical transfer has completed. Copying
back the native buffer or substituting the fixed-gap buffer preserves
the captured execution. Substituting the stock WinUAE bytes makes the
final decode exit at `$00176E` 25 CCK earlier, changes one of the 330
field checkpoints and moves the first demo fetch at `$028000` only
one CCK earlier. The loader's raster wait absorbs most of the decode
timing change. The first three script fields retain their reported
program counters, status registers and field-end clocks.

Comparing the fixed-gap WinUAE run with the identical native buffer,
85 consecutive CPU transfers at the end of the decode agree by
address, value and relative slot. On script-aligned fields, the
native loader already reads the buffer's first word 672 CCK early.
It enters the paired decode window 662 CCK early, starts the raster
wait with the same lead and fetches `$028000` 685 CCK early.
The outstanding beam-phase difference precedes the decode.

Both native runs through field 24,110 agree on all soundtrack
markers and 1,033,646 captured stereo samples, including the
961-sample change in lag. The WinUAE fixed-gap run retains the
stock six-tick interval from the DMA clear at `$5A48` to the
restart at `$5A4E`. The final read buffer content accounts for
the measured decode change, while the soundtrack timing difference
persists. Evidence is under `aligned-spindle/` in the current
soundtrack capture directory.

#### Rampage first track and reset phase

On script-aligned fields, the cleared-latch native run leads the
fixed-gap reference by 368 CCK at the first Kickstart arm and about
681 CCK at the final disk completion. The first pair of DSKLEN
writes at `$FEA22A` and `$FEA22E` is separated by six CCK in each
emulator.
The largest inter-read change is between the Kickstart transfer
and the loader's first read, where the native gap is 864 CCK longer.

Both cold boots start with 312-line fields and enter 313-line fields
during the ROM setup. The two `$DFF02A=$8001` writes at `$FCAF90`
occur at rasters 273 and 274. CopperScreen makes each write two CCK
later than WinUAE and the vertical high bit already has the value
being written. Holding native CPU release until the previously
measured WinUAE startup beam changes the first disk arm by 50 CPU
clocks. The final disk completion and the first loader read remain
at the same native beam positions. Estimating the reference motor
clock from the parked angle, running angle and saved sub-bit phase
puts it within 200 CPU clocks of native for both latch conditions.

The original matched-angle run samples the first raw track at an
11-bit offset within the buffer. Moving the parked angle by 20
cells matches WinUAE's reported arm position but shifts that buffer
nine bits in the other direction. Moving the parked angle by 11
cells matches the captured 6,144-word prefix byte for byte.
Reconstructing the initial read from the prefix captured during DMA
and the tail captured before any guest write there gives 7,357
identical words out of 7,358. WinUAE's bus trace writes `$444A` at
`$0059DE`, raster 248 CCK 12. CopperScreen leaves `$AAAA` there.
The receivers reach the end of the read at different raster slots,
so this terminal word comparison leaves the physical completion
edge open. WinUAE checks FIFO occupancy before accepting the last
received word. [WinUAE disk receive completion](https://github.com/tonioni/WinUAE/blob/6030/disk.cpp#L4042-L4066).

All three native controls arm and complete the first read at the
same clocks. The sample-matched control arms the next read 900 CCK
earlier than the original native control, reducing the 864 CCK
gap difference to 36 CCK. The final disk completion stays at the
original native beam position. The sample-matched run through
field 24,110 preserves all soundtrack samples and markers. The
961-sample change in lag remains. The disk, ROM and audio control
captures are under `aligned-spindle/` in the current soundtrack
capture directory.

#### Rampage terminal word and third script interrupt

In the sample-matched first read, the native controller receives
`$444A` at raster 246 CCK 46 after outputting the prior word at CCK
12. The controller drops the word when the FIFO is empty and
completes the read. WinUAE drains the last two words at raster
248 CCKs 10 and 12. A physical PAL A500 capture independently
records a 7,358-word request delivering 7,357 words, with the last
accepted word preceding the completion interrupt. [A500 disk bus capture](https://www.techtravels.org/2026/08/from-flux-to-filenames-335ms-inside-paula/).
Putting `$444A` in native RAM at the observed completion preserves
the 450 boot checkpoints, the subsequent disk and stack traces,
and the complete sampled soundtrack through field 24,110.

A separate diagnostic holds the first demo fetch at `$028000` for
685 CCK to place it at the fixed-gap reference's raster 221 CCK 49.
The second interrupt then stacks `$02C8D2`, SR `$0010`, at raster
0 CCK 82 in both runs. Across the next 7,720 CPU transfers, the
addresses, data and beam positions match. The third Copper interrupt
request, `$DFF09C=$8004`, lands at raster 0 CCK 9 in both. The native
pin changes at CCK 10. Its `MOVEA.L D7,A4` at `$02C8C4` polls at
CCK 13 and accepts the interrupt. At CCK 22, it stacks `$02C8C6`.
WinUAE instead fetches `$02C8CA` in that slot and stacks `$02C8C8`
at CCK 28. The reference register MOVEA handler polls before the
successor refill on both the 68000 and 68010. [WinUAE 68000 MOVEA](https://github.com/tonioni/WinUAE/blob/6030/cpuemu_13.cpp#L99383-L99396) · [WinUAE 68010 MOVEA](https://github.com/tonioni/WinUAE/blob/6030/cpuemu_13.cpp#L17994-L18007)

The entry-phase control improves the first 700 script ticks from
374 to 381 matches by saved PC and SR. Its captured soundtrack
through field 24,110 is byte-identical to the ordinary run, with
the same 961-sample change in lag. The first local CPU difference
remains independently reproducible from the aligned trace. Evidence
is under `aligned-spindle/` in the current soundtrack capture directory.

The Copper68k correction samples register-to-address `MOVEA.W` and
`MOVEA.L` at the queued opcode before fetching its successor. Four
regression cases cover data and address register sources across the
interpreter dispatch modes. Each previously sampled one bus cycle late.
In the matched Rampage trace, the first MOVEA now samples at CCK 11
and defers the interrupt to the next instruction. CopperScreen and
WinUAE both stack `$02C8C8` at CCK 28 and match all 418 overlapping
CPU transfers in the subsequent capture. The matching trace and
baseline are in `aligned-spindle/movea-application-comparison.log`.
[Copper68k source correction](https://github.com/ilehtoranta/CopperMod/commit/30bc36a18c26432bb3e1bac778bc0a2a8974a0d9)

In paired ordinary cold boots, the candidate and the unmodified CPU
source `a26f6e0` match all 481 saved checkpoints, all field markers,
and all 1,033,646 captured stereo frames through field 24,110. The lag
still changes from 1,294 to 333 stereo samples across the quiet passage
against WinUAE. The comparison is in
`aligned-spindle/movea-audio-comparison.log`.

A Release runner using local Copper68k `1.5.25-dev.movea-ipl.1`
reaches the credits at field 38,028 from an ordinary cold boot, with
live PCM and no unsupported flags. The final image, that field's PCM,
and both RAM snapshots match the unmodified CPU baseline byte for byte.
The engine diagnostic suite passes 1,722 tests with seven optional
tests skipped. The published CopperScreen package pin remains 1.5.24.
The replay comparison is in `aligned-spindle/movea-credits-comparison.log`.
The full Copper68k suite for this correction passes 6,736 tests with
109 skipped tests.

#### Rampage word-indirect TST refill

With the same fixed-gap reference and aligned guest entry, the MOVEA
candidate matches 145,890 successive CPU transfers in the expanded
capture. At raster 117 CCK 15, both CPUs read `$0003` from `$02B854`
for `TST.W (A1)` at `$02BC3E`. WinUAE fetches `$02BC42` at CCK 17
while CopperScreen defers that refill until the following `BMI.B` and
gets the bus at CCK 21. The 68000 reference polls IPL before the
operand read and refills the queue within `TST.W`.
[WinUAE TST.W (An) and (An)+](https://github.com/tonioni/WinUAE/blob/6030/cpuemu_13.cpp#L39364-L39448).

The Copper68k correction uses that ordering for word address-indirect
and postincrement `TST`. Six regression cases cover both addressing
modes across the interpreter dispatch modes and reproduce the missing
refill on the previous source. The candidate replay matches the refill
slot and extends the matching prefix to 154,844 CPU transfers.
[Copper68k word-indirect TST correction](https://github.com/ilehtoranta/CopperMod/commit/a471441aa60fc1dd02c8fa1525d11706655e307f).

The next difference is `ADD.W D4,$20(A0)` at `$02BD42`. Both read
`$02B16A` at CCK 176 of raster 213. WinUAE refills at CCK 178 and
writes at CCK 180. CopperScreen writes at 178 and refills at 180.
[WinUAE ADD.W with a displaced destination](https://github.com/tonioni/WinUAE/blob/6030/cpuemu_13.cpp#L74070-L74120).

The ordinary cold boot and the beam-aligned control both reach field
24,110. Their 1,033,646-sample stereo windows are byte-identical to one
another and differ from the paired baseline windows in two stereo
frames. Field markers agree with the baselines. The measured lag still
changes from 1,294 to 333 samples across the quiet passage. All 715
interpreter behavior tests pass, as do 1,724 engine diagnostics, with
seven optional engine tests skipped. These runs use the local
Copper68k `1.5.25-dev.tst-indirect.1` package. CopperScreen main uses
published package 1.5.24. A Release cold boot reaches the credits at
field 38,028 with active PCM and no unsupported flags. The credits
image, that field's PCM and Chip RAM match the previous qualified
capture. Eight Slow RAM bytes differ within `$C04A27`–`$C04A2F`.
Evidence is under
`current-50239ab-audio-window/aligned-spindle/next-ticks/`.

#### Rampage word arithmetic and logic writeback

Copper68k now refills the 68000 instruction queue between the read and
write of a word memory destination for data-register `ADD`, `SUB`,
`AND`, `OR`, and `EOR`. The reference handlers use that order for all
seven memory addressing forms and poll IPL before reading the operand.
The predecrement and brief-indexed forms spend two clocks before their
first addressing transfer. The CPU fixture checks all 35 forms across
the three interpreter dispatch settings, with a delayed operand and
successor fetch. On the baseline 99 of the 105 cases fail. All 105 pass
with the correction. [Copper68k change](https://github.com/ilehtoranta/CopperMod/commit/1290d2d935d4c550e269ff0736f0f070f2d6a471),
[WinUAE 68000 ADD.W](https://github.com/tonioni/WinUAE/blob/6030/cpuemu_13.cpp#L74070-L74166).

The beam-aligned Rampage trace now reads `$02B16A` at CCK 176 of
raster 213, fetches `$02BD48` at 178 and writes `$02B16A` at 180,
matching WinUAE. The full matching prefix grows from 154,844 to
155,425 CPU transfers. The next difference follows `ADD.W $20(A0),D0`
at `$02BDEC`. Both runs read `$02B16A` at raster 229 CCK 1. WinUAE
fetches `$02BDF2` at CCK 3. CopperScreen fetches it at CCK 5 as part
of the following instruction.

The ordinary and beam-aligned replays preserve all 1,033,646 stereo
frames and the field markers in the soundtrack transition window.
The measured lag still changes by 961 samples across the quiet
passage. The ordinary replay reaches the credits at field 38,028
with active PCM and no unsupported operations. Its final image,
PCM, Chip RAM and Slow RAM match the qualified TST capture byte for
byte. All 838 sampled screens match the native archive and all 433
WinUAE image comparisons match at the same fields.

All 820 interpreter behavior tests and 1,724 engine diagnostics pass,
with seven optional diagnostics skipped. These runs use the local
Copper68k `1.5.25-dev.word-alu-rmw.1` package. The Release solution build
passes with the published 1.5.24 package pinned in CopperScreen main.
Evidence is under
`current-50239ab-audio-window/aligned-spindle/word-alu/`.

#### Rampage word arithmetic and logic memory reads

For `ADD`, `SUB`, `AND`, `OR` and `CMP` with a word memory source,
the 68000 polls IPL before reading the operand and refills its
instruction queue after the read. Predecrement and brief indexed
addressing spend two clocks before their first transfer. The 135
dispatch and addressing cases cover waits on the data read and the
refill. The prior revision fails 120 of these cases. All pass with
the correction. A second fixture verifies that a subsequent `MOVE.W`
uses the captured extension even if memory changes between instructions.
[Copper68k change](https://github.com/ilehtoranta/CopperMod/commit/4f5654e12929291ddd909fb76b90276883a0babe),
[WinUAE 68000 ADD.W](https://github.com/tonioni/WinUAE/blob/88e3c2c6eac57d6dfc2ed688455a35e2e3a86a59/cpuemu_13.cpp#L73155-L73201).

In the beam-aligned Rampage trace, `ADD.W $20(A0),D0` reads `$02B16A`
at raster 229 CCK 1, then fetches `$02BDF2` at CCK 3. WinUAE matches
both transfers. The native diagnostic replay uses an entry delay of
691 CCK to align the first opcode at raster 221 CCK 49. The previous
candidate used 685 CCK. The 158,430 transfers in the original six
comparison fields agree, up from a matching prefix of 155,425. An
additional full field and the first 69 complete rasters of the next
field bring the continuous match to 173,102 transfers. The WinUAE
debugger dump fails at raster 69 of field 173 on both attempts.
Starting the dump at raster 70 recovers the remainder of that field,
where another 21,349 transfers agree. On the following raster 0,
CopperScreen begins stacking `$02BF6E` at CCK 22 after `SWAP D7`.
WinUAE instead fetches `$02BF72`, executes the intervening `MOVE.W`,
and starts stacking `$02BF72` at CCK 32.
[WinUAE 68000 SWAP](https://github.com/tonioni/WinUAE/blob/88e3c2c6eac57d6dfc2ed688455a35e2e3a86a59/cpuemu_13.cpp#L38508-L38528).

The ordinary PAL OCS replay on engine revision `617585f` reaches
the credits at field 38,028 with active PCM and no unsupported
operations. All 838 sampled screens match the native archive and
all 433 shared-viewport WinUAE comparisons match at the same fields. The final
image and Chip RAM match the previous qualified build byte for byte.
Ten Slow RAM bytes differ. Final PCM is active and contains 961
stereo samples, compared with 962 in the previous build.

The ordinary and beam-aligned soundtrack transition windows contain
the same 1,033,645 stereo samples, one fewer than the previous build.
448,202 stereo frames differ at the same phase-window sample index.
Relative field markers differ by at most one sample from the previous
replay. The measured lag against WinUAE still changes from 1,294 to
333 samples across the quiet passage.

The 961 interpreter behavior tests and 176 additional CPU tests pass.
The candidate uses a locally packed Copper68k `1.5.25-dev.word-alu-source.1`.
After the Alice update `41a11f8`, a paired 5,000-field PAL OCS replay
with the same CPU build preserves CPU, hardware and output checksums.
Images, PCM, RAM and guest state snapshots match at both checkpoints.
On that revision, the Release solution build passes with the published
1.5.24 package pinned in CopperScreen main. The candidate passes 1,726
engine diagnostics with seven optional diagnostics skipped. Evidence is under
`current-50239ab-audio-window/aligned-spindle/word-source/`.

#### Rampage SWAP and EXT interrupt sampling

On the MC68000, `SWAP`, `EXT.W` and `EXT.L` sample IPL when the
queued successor opcode is selected, before the final queue refill.
The focused test places an IPL edge inside the setup interval and
delays that refill. All 12 baseline cases sample IPL at the delayed
refill. All 12 pass with the correction across scalar and
planned dispatches. [Copper68k change](https://github.com/ilehtoranta/CopperMod/commit/47247a5766b3b0dc52b8f44f68eccbe1598f0412),
[WinUAE SWAP](https://github.com/tonioni/WinUAE/blob/6030/cpuemu_13.cpp#L38508-L38528),
[WinUAE EXT.W](https://github.com/tonioni/WinUAE/blob/6030/cpuemu_13.cpp#L38890-L38912),
[WinUAE EXT.L](https://github.com/tonioni/WinUAE/blob/6030/cpuemu_13.cpp#L39304-L39327).

With the same 691 CCK diagnostic entry delay, the level-one
interrupt after `SWAP D7` agrees with WinUAE. Both executions fetch
`$02BF72` at raster 0 CCK 22 and start stacking `$02BF72` at CCK 32.
The 173,102-transfer prefix before the uncaptured raster still
matches. After that raster, the matching range grows by 603
transfers to 21,955. At raster 6 CCK 78 both read `$040002` for
`BCHG D1,(A4)` at `$02C1E8`. WinUAE refills at CCK 80 and writes at
82. CopperScreen writes at 80 and refills at 82. The next regression
fixture detects ordering failures in 148 of 168 cases for memory
`BCHG`, `BCLR` and `BSET` with waited byte reads and successor fetches.

Rampage reaches the credits at field 38,028 with active PCM and no
unsupported operations. All 838 sampled screens match the native
archive, and all 433 shared-viewport WinUAE comparisons match at the
same fields. The final image, PCM and Chip RAM match the previous
qualified replay. Three Slow RAM bytes differ. In the soundtrack
transition window the ordinary and beam-aligned captures each differ
from the previous build in the same four stereo frames, with matching
field markers. The lag against WinUAE still changes by 961 samples
across the quiet passage.

Paired Hardwired runs with the prior package and the candidate both
reach the silent `$03D308` ending at field 42,000 and CPU cycle
5,968,040,156. All 13 sampled screens, the music callback tracker and
the PCM field markers agree. Both runs produce 40,382,634 stereo
frames, of which 401,194 differ in value. Across 99 changed audio
windows, the measured lag relative to the control is at most three
samples and the median waveform correlation is 0.99577.

On engine revision `46d5965`, the Release solution build passes with
published Copper68k 1.5.24. The local `1.5.25-dev.unary-ipl.1` package
passes 1,149 selected CPU tests, 104 additional JIT and interrupt
tests, and 1,726 engine diagnostics with seven optional diagnostics
skipped. Evidence is under
`current-50239ab-audio-window/aligned-spindle/swap-ipl/`.

#### Rampage byte bit-modify refill and writeback

The MC68000 memory forms of `BCHG`, `BCLR` and `BSET` poll IPL
before the operand read, refill the instruction queue after the
read and then write the byte back. Postincrement completes on the
read. Predecrement and brief indexed addressing spend two internal
clocks preparing the address, and `BCLR` spends two more between
the refill and writeback. All 42 reference handlers agree on the
transfer order. The 177 focused tests cover all forms and scalar
and planned dispatches, including a write into the prefetched word,
a refill fault and the extra `BCLR` clocks. The baseline fails 157
of these tests. All 177 pass with the correction.
[Copper68k change](https://github.com/ilehtoranta/CopperMod/commit/6d58e9b1c87d8faeea089d016343e60c052d2036),
[WinUAE BCHG](https://github.com/tonioni/WinUAE/blob/6030/cpuemu_13.cpp#L1902-L1935),
[WinUAE BCLR](https://github.com/tonioni/WinUAE/blob/6030/cpuemu_13.cpp#L2277-L2312).

The diagnostic entry delay is 689 CCK for this build, aligning the
first opcode at raster 221 CCK 49. In the corrected Rampage trace,
`BCHG D1,(A4)` at `$02C1E8` reads `$040002` at raster 6 CCK 78,
fetches `$02C1EC` at 80 and writes `$02` at 82, matching WinUAE.
The trace still matches 173,102 transfers before the uncaptured
raster. After it, the matching range grows by 2,695 transfers to
24,650. At raster 34 CCK 224 both systems read `$DFF002`, with
WinUAE returning `$03` and CopperScreen returning `$23`. `BTST`
tests the busy bit of that byte, while the returned value differs
in the blitter zero bit. The preceding single-dot line reads
`$2000`, writes `$0000`, and takes three more C reads with the D
writes suppressed. This isolates an independent blitter status
difference. A standalone PAL OCS line test reproduces it through the
CPU-visible DMACONR read after completion, with the expected destination
words and BZERO still set. [Amiga Hardware Reference Manual, Zero Flag](https://www.amigascene.nl/AmigaDevDocs/Hardware_Manual/Hardware_Manual_guide/node0126.html).

Rampage reaches the credits at field 38,028 with active PCM and no
unsupported operations. All 838 sampled screens match the native
archive and all 433 shared-viewport WinUAE comparisons match at the
same fields. The final image and PCM match the preceding qualified
build. Two Chip RAM bytes and 12 Slow RAM bytes differ. In the
ordinary and beam-aligned soundtrack captures, all 1,033,645
stereo frames and the field markers match the preceding build.
The 961-sample change in lag across the quiet passage remains.

Hardwired reaches the same silent `$03D308` ending at field 42,000
and cycle 5,968,040,156, with all 13 paired images matching. Both
captures have identical PCM field markers and contain 40,382,634
stereo frames. Of those, 351,552 differ in value. In the late
passage, a high-correlation match to the archived WinUAE recording
has an onset-aligned lag of 9,620 samples, up from 8,658 in the
control. The preceding steady lag is 12,504 samples in both builds.
The candidate starts the late passage 962 samples later than the
control. The audio at field 38,704 has 256 nonzero stereo frames
where the control is silent.

The Release solution build on engine revision `2453987` passes
with published Copper68k 1.5.24. The local package
`1.5.25-dev.byte-bit.1` passes 1,430 selected CPU tests and 1,726
engine diagnostics, with seven optional diagnostics skipped.
Evidence is under `current-50239ab-audio-window/aligned-spindle/byte-bit/`.

#### Rampage line-mode blitter zero status

For supported two-word OCS lines, the C read feeds the minterm and updates
`BZERO` even when single-dot mode suppresses the D transfer. The following
internal phase can also clear the flag. It evaluates the held C word with
the advanced A and B shifts, while the D slot retains the result of the C
phase. This accounts for a one-dot line that writes `$0000` and clears
`BZERO` before the write. The two suppressed-write regression cases cover
static texture and B DMA. The one-dot test checks the flag and destination
word on either side of the internal phase and D output.
[Amiga Hardware Reference Manual, Zero Flag](https://www.amigascene.nl/AmigaDevDocs/Hardware_Manual/Hardware_Manual_guide/node0126.html),
[WinUAE line pipeline](https://github.com/tonioni/WinUAE/blob/6030/blitter.cpp#L1568-L1635).

Rampage now matches all three previously differing `BZERO` reads in WinUAE
field 174. The trace matches 173,102 CPU transfers before the uncaptured
raster in field 173 and 29,371 after it, including the first 8,022 of field
174. The first remaining difference is the write-only `BLTAMOD` read at
raster 87 CCK 15. WinUAE returns `$8000` and CopperScreen returns `$0000`.
The first later transfer-slot difference is the fetch of `$02C1D8` at
raster 178, CCK 23 in WinUAE and 22 in CopperScreen. The preceding
`ORI.L #$0B4A0003,D0` needs four internal CPU clocks after its final
prefetch. A separate local CPU trial preserves that tail under DMA wait
and matches the transfer slots throughout field 174. The eleven readbacks
from write-only blitter modulo registers still differ.
[WinUAE ORI.L](https://github.com/tonioni/WinUAE/blob/6030/cpuemu_13.cpp#L847-L884).

Flexible Zoom visits all 128 angles and returns to the selector by
field 4,915. The paired run preserves every per-field execution record
and all 1,916 captured images. Holding the grid for seven more fields
to align the exit input gives 451 of 451 dense and 233 of 233 extended
WinUAE grid images at the same seven-field offset.

Rampage reaches the credits at field 38,028 with active PCM and no
unsupported operations on published Copper68k 1.5.24. Its final image
matches the preceding development build's credits image. Paired replays
with `1.5.25-dev.byte-bit.1` preserve all 838 sampled native images and
match all 433 WinUAE visual checkpoints at the same fields. The final
image, PCM, Chip RAM and Slow RAM match the paired control. All 1,033,645
stereo samples in the soundtrack transition window and all field markers
match the control with both ordinary and beam-aligned startup. The
961-sample change in lag across the quiet passage remains. The Release
solution build passes on Copper68k 1.5.24, and 1,729 engine diagnostics
pass with seven optional diagnostics skipped. Evidence is under
`current-50239ab-audio-window/aligned-spindle/line-zero/`.

#### Rampage long-immediate register timing under DMA contention

For `ORI.L`, `ANDI.L` and `EORI.L` to a data register, the MC68000
executes four internal CPU clocks after the final instruction refill.
`CMPI.L` to a data register executes two. The timed interpreter now
measures those clocks from the refill's retirement, including DMA waits.
The focused regressions exercise scalar and both planned dispatchers
and the batched entry point. The published 1.5.27 source fails 14 cases
with the contended refill. The corrected source passes all 23 cases.
[Copper68k change](https://github.com/ilehtoranta/CopperMod/commit/e6bd9efe307ad75641a5d61893f242d692c86ab1) ·
[WinUAE ORI.L](https://github.com/tonioni/WinUAE/blob/6030/cpuemu_13.cpp#L847-L884) ·
[WinUAE CMPI.L](https://github.com/tonioni/WinUAE/blob/6030/cpuemu_13.cpp#L10950-L10986).

In Rampage field 174, the refill at raster 178, CCK 19, is followed by
the fetch of `$02C1D8` at CCK 23, matching WinUAE. The published
build fetches it at CCK 22. All 28,923 CPU transfers in this field
now occur in the same slots as WinUAE, with eleven differing values
from reads of write-only blitter modulo registers. In field 175, both
traces first see IPL1 at raster 0, CCK 10. CopperScreen takes the
interrupt after the contended refill from `SUB.W D4,D2`, stacking
`$02C082`. WinUAE executes the following subtract and stacks `$02C084`.
The next standalone regression reproduces the late sample with byte
and word register arithmetic across dispatch modes. A separate local
trial moves the sample before the contended refill and matches all
26,879 CPU transfer slots in field 175, with seven differing readbacks
from write-only blitter modulo registers.

With `1.5.28-dev.immediate-tail.1` and the published 1.5.27 control,
Rampage reaches the credits at field 38,028. All 838 paired images and
all 433 shared-viewport WinUAE images match at the same fields. The
1,033,645 stereo samples and field markers in the soundtrack transition
window match between the two native runs. The 961-sample change in lag
across the quiet passage remains. Over the full run, 189,370 of
36,563,864 stereo sample values differ between the native runs.

Hardwired completes all 42,000 fields to the silent `$03D308` ending,
with all 13 paired images matching. Its PCM values change in 2,628,688
of 40,382,634 stereo frames, while all PCM field markers and the measured
lag in 71 closely matching WinUAE audio windows agree between both builds.
Flexible Zoom completes all 128 angles and returns to the selector.
All 1,916 paired images match. At the seven-field reference offset there
are 451 of 451 dense and 232 of 233 extended WinUAE grid matches. The
last differing reference image corresponds to a field after the native
exit click.

The production Release solution builds with its published 1.5.27 pin.
The development package passes 1,187 CPU behavior and MC68010 tests and
1,737 engine diagnostics, with seven optional engine tests skipped.
The published build passes 368 host, 494 desktop and 186 disk tests,
with 87 optional host and desktop tests skipped. Evidence is under
`current-50239ab-audio-window/aligned-spindle/line-zero/on-1527/`.

#### Rampage IPL sampling during register arithmetic

MC68000 byte and word `OR`, `SUB`, `CMP`, `EOR`, `AND` and `ADD`
with data-register operands sample IPL when the queued successor is
selected, before the final refill can stall on DMA. All 48 focused
cases reproduce a late sample on the preceding CPU source and pass
with the correction. They cover scalar and planned dispatch and
both operand sizes.
[Copper68k change](https://github.com/ilehtoranta/CopperMod/commit/a817bf948b99f529a5945761c040af0978d5d2e6) ·
[WinUAE SUB.W timing](https://github.com/tonioni/WinUAE/blob/6030/cpuemu_13.cpp#L60062-L60089).

In Rampage field 175, IPL1 arrives at raster 0 CCK 10. `SUB.W D4,D2`
polls before IPL1 meets the setup interval and refills at CCK 22. The
following `SUB.W D5,D1` refills at CCK 24 and recognizes IPL1. The
interrupt stacks `$02C084` at CCK 30, matching WinUAE. All 26,879 CPU
transfer slots in the field agree, with seven write-only modulo
readback values still different. In the next field, all 12,117
captured transfers agree. WinUAE's debugger fails at raster 278,
leaving one uncaptured raster between the two matching windows.

Field 177 matches its first 16,402 transfers. The following fetch
at `$02BF2E`, after `CMP.L A0,D2` and during the untaken `BLT.B`,
occurs at raster 301 CCK 5 natively and CCK 7 in WinUAE. Six standalone
cases for contended `CMP.L` with register sources reproduce a missing
two-clock internal phase after the refill.
[WinUAE CMP.L timing](https://github.com/tonioni/WinUAE/blob/6030/cpuemu_13.cpp#L65197-L65226).

The paired replays with the private `1.5.28-dev.short-alu-ipl.1`
package and the preceding long-immediate fix both reach the Rampage
credits at field 38,028. All 838 paired images and all 433 sampled
WinUAE viewport images match. The paired soundtrack transition and
its field markers match. The change in lag across the quiet passage
remains 961 samples. Outside that window, the full recordings differ
in 244,479 of 36,563,864 stereo sample values.

Hardwired completes to the silent ending at field 42,000, matching
all 13 paired images and the audio field markers. The paired PCM
values differ in 220,877 stereo frames. The measured lag in 72 closely
matching WinUAE audio windows agrees between the builds. Flexible
Zoom visits all 128 angles and returns to the selector, matching all
1,916 paired images. The 68010 Made in Croatia replay reaches the
silent ending at field 34,000, matching the archived image, CPU cycle
and PC. The development package passes 1,235 CPU tests and 1,737 engine
diagnostics, with seven optional engine tests skipped. CopperScreen
still pins published 1.5.27. Evidence is under
`current-50239ab-audio-window/aligned-spindle/line-zero/on-1527/`.

### Flexible Zoom on PAL OCS

The [Cool Fridge archive](https://archive.scene.org/pub/mirrors/amigascne/Groups/U/Upfront/Upfront-CoolFridge.dms)
contains Upfront's Flexible Zoom. The decoded ADF has SHA-256
`51D7780F4691595E8C02643CFDD21FEF43D7595B97073249E98C5977BC0C31E9`.
CopperScreen with Copper68k 1.5.12 and WinUAE 6.0.3 used Kickstart 1.3,
a PAL A500, 512 KiB Chip RAM, 512 KiB Slow RAM and one normal-speed
floppy. Both selected Flexible Zoom with the mouse from the disk menu.

The B-enabled line trace shows B, C, idle, B, D, idle. Both B reads
address the same word. The first supplies the texture for C and the
second advances the B pointer by the signed even BLTBMOD. The texture
starts at the selected bit and proceeds toward lower bit numbers.
The final second B read clears BUSY one CCK before the last D write.
A four-pixel probe checks the channel phases, texture, writeback and
BUSY. A 32-pixel probe matches all WinUAE destination words with odd
values in both slope modulos. Line setup masks off their unused low
bits before stepping the error accumulator.

The demopart advances its grid once per PAL field with the corrected
sequencer. Before the change, the next redraw interrupt arrived while
the previous redraw handler was still running, and every other request
was lost. All 451 consecutive grid captures and all 233 extended grid
samples match WinUAE pixel for pixel at a constant offset of 163
fields. Both runs visit all 128 grid angles and return to the Cool
Fridge selector after a mouse click. The selector animation runs at a
different phase in those captures. Physical bus measurements, active
line register changes and other channel combinations remain open.

The repeat on `55bec05` with Copper68k 1.5.27 preserves all 1,916
retained native framebuffers, visits all 128 angles and returns to the
selector at field 4,915 without unsupported features. All 451 dense
WinUAE grid images and 232 of 233 extended samples match with the
native capture seven fields later. Moving the exit input from field
4,764 to 4,771 confirms the remaining extended grid image at the same
offset. The alternate input schedule, with selection at 1,500 and exit
at 4,765, matches all 161 samples against the separately matched WinUAE
selector run at the same field labels. Those samples span the grid
tail, exit blanking, composite transition and settled selector.

Both standalone line fixtures match all 36 destination words from
their WinUAE reference dumps. The bounded transfer traces also match
all 144 ordered B, C and D transfers by channel, address, data and CCK
relative to the `BLTSIZE` write. The two fixtures put the first B and C
reads at +5 and +6 CCK, the second B read at +8 CCK and the first D
write at +9 CCK. The full sequence includes raster crossings in the
32-pixel fixture.

The live grid trace pairs 3,086 of 3,101 sampled transfers in order by
channel, address and data across five raster windows. Their absolute
slot offsets vary between and within those windows. The source of
those live timing differences and physical PAL OCS measurements
remain open. The production Release build succeeds and diagnostics
pass 1,748 tests with seven optional tests skipped. Capture scripts,
reference comparisons and traces are under
`artifacts/demo-accuracy/flexible-zoom/main-55bec05-qualification/`.

A separate PAL OCS probe starts four-pixel line blits from the Copper
at 13 positions around refresh and raster wrap. It runs both ordinary
and B-enabled lines with the CPU stopped and with the CPU polling VPOS.
The `BLTSIZE` slots agree across both emulators. In five of the
contended starts in each line mode, the previous engine clocks the
first C or B transfer one CCK early and carries that lead through the
line. Line startup now uses the same CPU yield rule as area startup
when a waiting CPU has earned the slot.
[Commodore blitter DMA priority](https://amigadev.elowar.com/read/ADCD_2.1/Hardware_Manual_guide/node012B.html)
[WinUAE 6.0.3 blitter startup and arbitration](https://github.com/tonioni/WinUAE/blob/6030/blitter.cpp#L1744-L1780)

The correction matches all 624 sampled transfers by raster, CCK,
channel, address and data, including all 120 previously early
transfers. The fixture writes all 208 expected destination words.
The regression test covers both line modes with normal and nasty
priority. The captured live grid bus trace for field 3,308 is
byte-identical across the change. The absolute timing differences
between that live trace and WinUAE remain open. The probe sources,
bus traces and comparisons are under
`artifacts/demo-accuracy/flexible-zoom/main-858dce4-slot-arbitration/`.

All 1,916 Flexible Zoom field images and their execution records
match the preceding replay. The three input schedules still visit
all 128 angles and return to the Cool Fridge selector. The matched
selector schedule preserves all 161 WinUAE images in its exit window.

Hardwired, Rampage and both Interference routes reach their retained
endpoints with identical final captures, CPU and hardware fingerprints.
The full-run sampled output fingerprints also agree for Rampage and
the Interference main route. The Release build passes with 1,752
engine tests, 186 disk tests and 371 host tests passing. Seven optional
engine tests and 57 optional host tests were skipped.

A paired audit of the line-startup correction uses Copper68k 1.5.27 on
both sides and reproduces the original sampled fingerprints. Hashes of
the complete framebuffers match across all 42,000 Hardwired fields and
all 29,500 Interference hidden-route fields. Complete per-field PCM
differs in 980 Hardwired fields and 22 hidden-route fields.

Hardwired first differs at field 12,477, where the line trace first
records the CPU winning a startup slot. The frame and Chip RAM match.
The trace pairs all 18 Paula register writes in that field by
register, value and writer. The write of `$0020` to `AUD3VOL` at
`$C630EE` moves from cycle 1,772,726,790 to 1,772,726,646.
During those 144 CPU clocks, channel three has volume 32 instead of
53. Integrating the new and old DAC levels reproduces the two changed
left-channel samples at indices 717 and 718.

A fresh WinUAE 6.0.3 replay with seed 1795535325 matches all 12
tracked guest words at reference field 12,476 and all 18 Paula
writes by register, value and writer. The `$0020` volume write
occurs at raster 234, CCK 198 in the reference. It is 266 CCK
earlier in the previous native build and 338 CCK earlier after
the startup correction. The two volume writes are 380 CCK apart
in the reference, 387 in the previous build and 371 after the
correction. The 12 later writes occupy the same slots in both
native replays and lead the reference by 434 to 448 CCK.

The paired native bus captures reproduce the retained PCM and
memory dumps. The first changed startup starts from a Copper
`BLTSIZE=$0042` write at raster 71, CCK 177. The C/D transfers to
`$053778` move from CCK 187/189 to 188/190, while the reference
writes size at CCK 169 and transfers at CCK 181/185. Relative to
the size write the correction brings C and D one CCK closer to
the reference. The corresponding CPU fetch of `$3B41` at
`$C6985E` and following write of `$0005` to `$040602` are already
96 and 99 CCK later than the reference before the changed startup.
The earlier CPU phase difference and the later Paula lead remain
open. See `artifacts/demo-accuracy/hardwired/main-2de33ed-paula-reference/`.

In the Interference hidden route, the first field-boundary PC
difference is at field 19,142. The trace records two CPU startup
grants in that field. PCM first differs at field 20,457, where one
left-channel sample changes and the framebuffer remains identical.
The audit scripts, captures and per-field results are under
`artifacts/demo-accuracy/flexible-zoom/main-858dce4-slot-arbitration/output-audit/`.

On main with Copper68k 1.5.19, the grid vector first appears at
native field 3,079 and WinUAE field 3,098. With the exit click aligned
to the end of the grid, all 451 consecutive images and all 233
extended grid samples still match.
The native grid covers all 128 angles in 1,666 fields and returns to
the selector. The image capture offset in this replay is 20 fields.

On `ef77b1e` with Copper68k 1.5.20, the native grid vector first
appears on field 3,088. The exit click was moved from field 4,744 to
4,753 to keep the same grid phase. The replay visits all 128 angles
over 1,666 fields and returns to the selector. All 451 consecutive
grid captures and 233 extended grid samples match WinUAE at a fixed
11-field offset. The selector and transition samples still differ
at that offset.

Both line-mode fixtures match all 36 destination words in the
retained WinUAE dumps. All 121 focused blitter diagnostics pass.
The replay and fixture logs are retained under
`artifacts/demo-accuracy/flexible-zoom/main-ef77b1e/`.

The indexed `LEA` development package replays the same disk through
field 4,889 and returns to the selector. The grid begins at field
3,090, advances once per field and visits all 128 angles. All 451
consecutive grid images and 233 extended samples match WinUAE at
a nine-field capture offset. The replay keeps the published-package
exit input at field 4,753, two grid fields earlier than the preceding
qualification. Selector and transition images still differ at the
grid offset. The evidence is in
`artifacts/demo-accuracy/flexible-zoom/lea-bus-tail-candidate/`.
Dense selector captures after the modulo read correction distinguish
its phase from the grid phase. WinUAE fields 4,755–4,764 match the
native grid at an eleven-field lead, and all 120 captures from 4,781
through 4,900 match the native selector one field earlier. Searching
within 27 fields of the grid alignment recovers 142 of the 146
captures. Four transition images still differ, at WinUAE fields
4,765 and 4,778–4,780. The native run reaches field 4,915 at the
selector with level-three vector `$000F08`. The dense replay and
comparison are in `artifacts/demo-accuracy/rampage/current-stack-timing/`.

Aligning the selector and exit inputs reproduces the final grid image.
The selector switches its text bitplane from `$033000` to `$033780`
on the third rendered field in both emulators. Changing the native
mouse counter to the saved WinUAE value leaves the three remaining
composite frames unchanged.

A PAL OCS probe isolated the selector's indexed `OR.B` source fetch.
WinUAE takes three CCK from the extension fetch to the successor fetch
on all seven measured iterations. Copper68k previously took two CCK
with zero bus wait. CopperMod commit `6c566a1` places the two 68000
index clocks before the replacement fetch and retires the final refill
after the operand. The probe now matches all seven WinUAE timings.

With that development CPU, select at native field 1,506 and exit at
4,764 to reproduce the reference's 1,667 grid fields and all 128 angles.
All 684 sampled grid images match at a one-field capture offset. The
final grid image matches, the replay reaches field 4,915 at the selector,
and all 120 settled selector images match at zero offset. The three
composite frames at WinUAE fields 4,778–4,780 differ in this run.
Selecting at field 1,509 and exiting at 4,764 instead reproduces the
reference's first upper-scene bitplane address `$023CB2`. This run ends
the grid one field earlier in its animation and matches all three
composite frames and all 120 settled selector images one field earlier.
At that selector phase, all 3,923 ordered bus transfers between the
first two blit starts match the reference's addresses, widths and
directions. The interval increases from 10,002 CCK on the `acc5739`
control to 10,085 CCK with the correction. WinUAE takes 10,157 CCK.
The captures and comparison scripts are under
`artifacts/demo-accuracy/flexible-zoom/selector-transition-trace/`.
CopperScreen with the published 1.5.22 package includes the indexed
`OR.B` correction. Both input schedules above replay through field
4,915 at the selector with no unsupported features. All 1,916 grid
schedule images and all 176 selector schedule images match the
corresponding development captures byte for byte. At the grid
schedule offset, the 233 extended WinUAE grid samples still match.

In the retained aligned bus capture, the last first-pass text
store is four CCK ahead of WinUAE relative to the first blit start.
Across the 85 stores in the `$0B3C`–`$0B4C` second pass, the lead
grows from 14 to 62 CCK. The next blit starts 72 CCK earlier relative
to the first. The second pass is the next timing window to isolate.
The published replays and archive comparison are under
`artifacts/demo-accuracy/flexible-zoom/main-f58fbd3/`.

The published 1.5.22 trace reproduces all 3,923 ordered CPU transfers
and the 72 CCK lead. With DMA disabled, the 68000 data-register
`MOVE.B` and `MOVE.W` to an indexed destination reach the successor
fetch in two CCK after the extension fetch. WinUAE takes three CCK.
The longword, displacement and indirect controls match, including
both outcomes of the following `DBRA`. The timing bug shifts bus
requests earlier within the instruction even when the next loop
entry occurs at the same time.

The Copper68k correction places those two CPU clocks before the
successor refill. It passes six regression cases across the three
interpreter dispatch modes, and the DMA-disabled native test matches
every directed bus transfer and slot in the reference.
[Copper68k source correction](https://github.com/ilehtoranta/CopperMod/commit/2aa402f9b3104b3a9b03a08589bd084e54f1ade1)

With the local development package, select at native field 1,506
and exit at 4,764. The grid visits all 128 angles over 1,666 fields
and returns to the selector by 4,915. All 451 consecutive grid
images and all 233 extended samples match at the same field. All
120 settled selector images and the three composite frames match
one native field earlier. The first transition image still differs.

The same run matches the 3,923 ordered reference address, direction
and width tuples between the two selector starts in field 4,777.
The interval is 10,120 CCK native and 10,157 CCK in WinUAE. Using
the native CPU request intervals and WinUAE's recorded DMA owners
reconstructs all 3,922 intervening grants in that capture. The
first native blit starts eight CCK early. The remaining lead in
this interval is explained by recorded contention. Its earlier
origin and the first transition image remain open.

The production build succeeds and the diagnostic suite passes
1,709 tests with seven optional tests skipped. All 719 focused CPU
tests pass. This capture preceded the published 1.5.23 package.
The tests, local package and captures are under
`artifacts/demo-accuracy/flexible-zoom/main-ebb8f27-dma-audit/`.

On the signed Copper68k 1.5.24 package, both input schedules return
to the selector by field 4,915 without unsupported features. The
grid schedule preserves all 157 transition and selector framebuffers
sampled against the 1.5.23 replay. At the old field alignment, 12 of
157 sampled selector-schedule framebuffers match. Both schedules
retain the first blit's eight-CCK lead.

In the grid schedule, Copper sets `INTREQ=$8004` at raster 226/219
in native and reference field 4,777. The CPU stacks `$00124E` at
227/008 native and `$00123A` at 227/018 reference. Before that
interrupt, all 15,924 compared intervals between matched foreground
CPU transfers reconstruct the reference grant when combined with
WinUAE's recorded DMA reservations. The slot divergence is already
present at the preceding field boundary. The native VBlank polling
loop starts 89 CCK early in field 4,776.

The CPU is held by a long A/D blit before it can enter that loop.
In field 4,775, the `BLTSIZE=$C016` write at `$000704` is at
240/202 native and 241/057 reference. The first DMA transfer follows
four CCK later in both traces. The native blit runs four CCK longer
from the size write to the last transfer, and the next CPU fetch
at `$000712` remains 78 CCK early. All 135 ordered CPU transfers
in the sampled approach to the size write already lead by 82–86
CCK at its endpoints.

All 118 blit starts in field 4,775 occur in the same order. The first
short copy starts 96 CCK early, and the lead narrows to 82 CCK by
the long blit. Across the preceding field boundary, all 412 sampled
CPU transfer identities match. The native lead is already 94 CCK at
raster 292 of field 4,774, so the first phase divergence precedes
that window. The signed-package replays and reference captures are in
`artifacts/demo-accuracy/flexible-zoom/main-f5c6df5-selector-lead/`.

The selector loader first drifts in field 4,768. In the 6,383 paired
CPU transfers through rasters 130–195, the first slot difference is a
not-taken `BEQ.B` at raster 164. The repeated differences that follow
are in indexed `CMP.W`. With DMA off, the MC68000 reference places
the two effective-address clocks before the replacement fetch for
address-register and PC-relative indexing or before the predecrement
read. The correction covers byte and word `CMP` and word `CMPA`.
The latter keeps its two-clock tail after the refill.
[Copper68k source correction](https://github.com/ilehtoranta/CopperMod/commit/3de8a1b00bae5dadabb9ee9df3a25a6f298a77f3)

The compact and raster-isolated fixtures match all 398 reference
transfers. An expanded fixture still shows differences around raster
boundaries, in a `CMPA.W` successor and in a `CMPI.L` and branch
sequence. The paired development packages share CopperMod base
`b22cbb1`. The control's 80 early indexed-compare replacement
fetches at two loader instructions fall to two residuals after
projecting the recorded DMA reservations. All 118 blit starts in
field 4,775 now match WinUAE's slots, including the `$C016` write at
241/057. The later selector writes in field 4,777 still lead by
eight and 45 CCK.

Both routes visit all 128 angles and return to the selector at field
4,915 without unsupported features. The grid route preserves all
1,916 sampled framebuffers. The alternate route's settled animation
matches at a different field offset. Lossless frame captures and
field records completed before disk pressure truncated the original
bus logs. A separate bounded replay captured the selector writes.
The Release solution build and all 774 focused CPU tests pass.
Engine diagnostics pass 1,715 tests with seven optional tests skipped.
The packages, both fixtures and replay evidence are under
`artifacts/demo-accuracy/flexible-zoom/main-f5c6df5-selector-lead/`.

The aligned clear blit, VBlank poll and Copper jump expose a separate
MC68000 interrupt timing difference in field 4,777. In both traces
the replacement fetch for `MOVE.B (d16,A3),(d16,A2)` is at 226/218,
the Copper asserts level one at 226/219, and the byte write is at
226/220. Sampling at the replacement fetch lets the following
`CLR.B` retire before interrupt entry. Both emulators now stack
`$00123A` at 227/018 and acknowledge the interrupt at 227/043.
[Copper68k source correction](https://github.com/ilehtoranta/CopperMod/commit/7550fcf198db0ff4cb040a522cb56a12bba6662d).

The standalone PAL A500 byte-write fixture uses a calibrated setup
to place the fetch, Copper request and write at the same slots. Both
run the same following instruction and stack the same relocated return
address at 96/115. The CPU tests also cover aligned word writes. The
standalone word replay reaches the request in different instructions,
so its phase comparison remains open.

The two later blit starts now lead by two and 33 CCK. The first
remaining offset follows a Copper SKIP at the end of raster 228.
WinUAE reserves 228/225 for a dummy cycle and accepts the CPU fetch at
229/008. CopperScreen grants the same fetch at 228/225. The captures
for both routes still cover all 128 angles and return to the selector.
All 1,916 grid images and 176 alternate-route images match the
preceding development package. The alternate route's settled animation
phase still differs from WinUAE.

Made in Croatia reaches field 34,000 silently on the MC68000 and
MC68010. All 18 PCM captures match the preceding package on each
profile. All 18 MC68010 images and 17 MC68000 images match. At field
30,000, the MC68000 image, PC and chip memory differ from the
preceding package. That image differs from WinUAE by 30,464 pixels
instead of 30,466. Both packages match WinUAE's fields 32,000 and
34,000 exactly.

The Release solution build, 437 CPU tests and 1,715 engine diagnostic
tests pass with the local development package. Four optional CPU tests
and seven optional engine tests were skipped. The paired replays and
standalone fixtures are under
`artifacts/demo-accuracy/flexible-zoom/main-f5c6df5-selector-lead/`.

The Copper also reserves the address-zero dummy cycle at the 227-CCK
wrap when a SKIP is ready to compare. The dummy cycle leaves the
comparison for the following normal input. A PAL A500 fixture places
the second SKIP word at raster 96/219. Both the taken and untaken
cases now reserve 96/225 and fetch the first word of the following
MOVE at 96/226, as WinUAE does. The WAIT control already matches.
[WinUAE's Copper DMA reference](https://github.com/tonioni/WinUAE/blob/master/custom.cpp#L8933-L8946).

In the Flexible Zoom grid replay, the Copper now occupies 228/225,
and the CPU fetch of `$0009BC` moves to 229/008. The first selector
blit matches WinUAE at 229/137. The second starts four CCK late.
The first data divergence between those blits is the text-bank
state read at 229/180. Both native routes reach all 128 angles and
return to the selector. The grid enters seven fields later than the
preceding build. Of 1,648 grid images compared at the same recorded
grid state, 1,647 match. The alternate route still has a settled
animation phase difference against WinUAE.

The paired Rampage runs reach field 38,028 with identical replay
fingerprints and all five final-field files equal. The Release
solution and 1,718 engine diagnostic tests pass with the pinned
Copper68k 1.5.24 package and with the local development package.
Seven optional engine tests were skipped in each run. The PAL
fixtures, Rampage retention and Flexible Zoom captures are under
`artifacts/demo-accuracy/flexible-zoom/main-f5c6df5-selector-lead/`.

The selector bank changes with the grid entry field in four input
replay controls. The bank value at `$0012E2` steps down by three per
field. All four runs keep the first blit at 229/137 and read the bank
at 229/180. The following two blits shift with the bank. One input
control reaches the second WinUAE blit slot with different operands
and bus transfers. Timing parity for the text loop remains open.
See the saved bank comparison in the same captures.

The bank value freezes when the loader leaves the menu and stays
fixed throughout the grid. In the equal-input replay, both emulators
issue 28 disk reads of tracks 118 through 145. The last native disk
completion is three field labels later after accounting for the
reference debugger's field numbering. This contributes to the later
menu handoff. Shifting only the selection input in separate diagnostic
replays obtains matching bank values `$001E` and `$001B`. Those pairs
match all 7,848 CPU bus transfers, including their values and absolute
slots, from the first to the second selector blit in field 4,777.

The `$001E` pair exposes a separate MC68000 prefetch difference in
the approach to the third blit. A waited first fetch in the true
`DBPL` fall-through defers the second fetch to the following branch.
The CPU correction commits both fetches before retirement and retains
the IPL sample between them. The second fetch now matches WinUAE at
276/148. The 12-clock uncontended sequence remains unchanged.
[Copper68k source correction](https://github.com/ilehtoranta/CopperMod/commit/428121db6a145bc9c67995e741b60e5d30faedc6).

The traces match again through the byte source read at 277/022 and its
following fetch at 277/024. The baseline then differs at level-three
interrupt entry. WinUAE stacks `$0BE0`, and the baseline executes one
more branch and stacks `$0BE2`. The third blit is four CCK late.
Both traces place the blitter interrupt event at 277/017, two
destination writes before the pipeline drains. The baseline raises
its level-three pin at that event. WinUAE first shows level three at
277/021, after the last destination write. The baseline byte MOVE
samples at 277/017 and misses the new level.

A separate PAL A500 probe reproduces the four-CCK delay from the Agnus
completion marker to Paula IPL across 12 area blits. The independent
masked probe reads `INTREQR` with the blitter bit clear two CCK after
completion and set at the first read at four CCK. The chipset correction
publishes the request and its pin change together at the later clock.
The CPU correction samples at the last denied operand slot when the
MC68000 byte or word postincrement MOVE to a data register waits.
[Copper68k source correction](https://github.com/ilehtoranta/CopperMod/commit/09552801317c2610aff0a614f25f3c7b8a032531).
[WinUAE 6.0.3 operand wait handling](https://github.com/tonioni/WinUAE/blob/6030/custom.cpp#L11955).

Together the changes put the pin transition and the byte MOVE sample
at 277/021. The interrupt stacks `$0BE0` at 277/029, and `BLTSIZE`
`$3DC1` starts the third blit at 277/105 as in WinUAE. The captures
agree on the timing and data of 4,133 transfers from the first blit to
the first handler word. The debugger labels that word a data read and
CopperScreen labels it an instruction fetch. The independent 12-phase
IRQ probe also matches the four-CCK latch delay on the ECS Agnus profile.
Nine exception stack writes agree in value and relative CCK on that
profile. The other three show different foreground phases and return
PCs. Physical hardware measurements and the Alice path remain open.

The 135 settled selector reference images all match a native image
one field earlier. With both fixes, the standard and two alternate
replays reach field 4,915 after visiting all 128 angles and preserve
all 2,268 captured framebuffers against the preceding CPU package.
The published Copper68k 1.5.24 pin also completes the selector replay
with the chipset change. The matched interrupt trace uses the private
development package `1.5.25-dev.waited-move-ipl.1`.

All 12 new CPU sampling cases fail before the correction and pass
after it. The focused CPU suite passes 818 tests. The Release
solution builds and engine diagnostics pass 1,720 tests with seven
optional tests skipped. Captures for the new probes are under
`artifacts/demo-accuracy/flexible-zoom/main-f5c6df5-selector-lead/blitter-ipl/`.

The paired build completes Rampage through field 38,028 and Made in
Croatia through field 34,000. Their final CPU and hardware fingerprints
match the previous build. All 18 Made in Croatia checkpoints agree
byte for byte. Rampage's saved video, PCM, chip RAM and checkpoint state
agree. One final slow RAM byte differs at `$C04A29`. Both sampled
whole-run output fingerprints change. In Made in Croatia the only
changed sampled field out of 34,000 is 3,043. The framebuffer and machine
checkpoint state agree. Thirty PCM samples and six bytes near the
top of chip RAM differ. The preceding field captures agree fully.
The CPU change alone reproduces the PCM difference. At the first
changed bus transfer the new sample takes VERTB after the waited
`MOVE.W` at `$03058A` and stacks `$03058C`. The previous CPU runs
the following `MOVEM` first and stacks `$030592`. Reference alignment
places WinUAE's capture label one field earlier, with the two
source operands at 312/223 and 000/008 in both traces. WinUAE
stacks `$03058C` at 000/022 and acknowledges VERTB at 000/066, both
matching the corrected CPU. The first ten Paula writes after entry
match WinUAE in address, value and raster slot, including `AUD0VOL`
at 001/097. The previous CPU writes it at 001/111. The 30 changed
native samples accompany the corrected audio register timing.
Reference PCM for this specific field remains unmeasured.

The MC68010 replay with the development package reaches the same
silent ending at field 34,000. Both title images and all fourteen
ending images match the one-drive WinUAE reference. All 18 previous
native checkpoints and the full-run output fingerprint agree.

Rampage has 138 different independent sampled fields out of 38,028
with the paired fixes. The first changed outputs are fields 4,219
and 4,220, with two PCM samples changed in each and identical
framebuffers. Those two captures reproduce with the chipset change
alone. In the native trace the first changed transfer is earlier,
at field 4,217, 186/056. The same Agnus completion at 186/048 raises
IPL3 at 186/052 with the fix. The baseline stacks `$035A82` following
the polling branch, and the corrected chipset allows the next
`TST.W` to execute before stacking `$035A88`. The separate WinUAE
capture of the same polling loop, with `$038BF6` still zero and the
same level-three handler at `$038D14`, raises IPL3 four CCK after
blitter completion and also stacks `$035A88`. Its absolute beam
phase and elapsed time to the stack write differ from the native
window. The timing of all 138 affected fields remains open.

The paired Interference replay reaches the silent disk intro at field
36,000. Its shared visible area matches all eight saved WinUAE credits
images. Both builds match 12 of the 13 reference checkpoints and differ
at the final disk-intro image. The full-frame checkpoints and terminal
CPU state also differ between the native builds.

Made in Croatia reaches its silent ending at field 34,000 with
matching checkpoints and whole-run output fingerprint. Rampage reaches
field 38,028 with matching checkpoints and final CPU and hardware
fingerprints. Its sampled whole-run output fingerprint changes from
`0x0DD0900F894BC02B` to `0xA14256B1EE7E684A`. The first differing
sampled field is 1,839. Its framebuffer and PCM length agree, and
three interleaved PCM samples differ. The first changed transfer in
the preceding CPU trace is the second fetch of true `DBCS` at
`$030274`. Both versions fetch `$030278` at 183/003 in field 1,758.
The correction moves the fetch of `$03027A` from 183/008 to 183/005.
The matching operand and opcode sequence uses a two-CCK fetch gap in
all 23 sampled WinUAE occurrences and all 29 candidate occurrences.
The runs reach that sequence at different absolute raster slots.
WinUAE audio alignment at the first differing field remains open.

All six waited-prefetch cases fail before the correction and pass
after it. The focused CPU suite passes 765 tests and engine
diagnostics pass 1,718 tests with seven optional tests skipped.
The Release solution builds with the development package. The
CopperScreen pin stays at the published Copper68k 1.5.24. The traces
and paired replays are under
`artifacts/demo-accuracy/flexible-zoom/main-f5c6df5-selector-lead/bank-lineage/`.

On `a18d9a3` with published Copper68k 1.5.24, selecting at field
1,506 starts the grid at 3,105. Moving the exit input from 4,764 to
4,771 gives the grid 1,667 fields and all 128 angles. The two runs
reach the selector at 4,915 without unsupported features. All 451
consecutive grid comparisons and all 233 extended samples across
the two captures match the WinUAE viewport six native fields later.
The 25 captured fields that precede the original exit input agree
between the two runs.

With the aligned exit, the three composite frames at WinUAE fields
4,778–4,780 and the following six selector frames still differ.
All 114 selector images from field 4,787 through 4,900 match at the
same field. The captures and comparison are under
`artifacts/demo-accuracy/flexible-zoom/main-cd1916b-movea-followup/`.

With the local `1.5.25-dev.stop-wake.2` CPU, the same selector input
starts the grid one field later. Both exit schedules reach field 4,915
at the selector after all 128 angles. Moving the exit input from
4,771 to 4,772 retains the previous grid duration of 1,667 fields.
At that exit phase, 113 of 120 settled selector images match WinUAE
at zero offset. The three composite images and the first seven
settled samples still differ. The two replays and comparisons are
under `artifacts/demo-accuracy/flexible-zoom/stop-v2-selector-transition/`.

A paired replay separates the STOP correction from the earlier local
CPU package that includes the MOVEA correction. With the same menu
click at field 1,506, both development packages start the grid at
3,106 with selector bank `$000C`. The published 1.5.24 package starts
at 3,105 with bank `$000F`. STOP changes early boot and disk phases.
With the exit input at 4,772, the development runs agree at all
1,667 grid checkpoints and all 18 exit checkpoints. All 22,689
captured selector bus transfers and register writes agree byte for
byte. The selector discrepancy is already present before STOP.

A phase-aligned replay selects at native field 1,500 and exits at
4,765. The retained WinUAE run selects at 1,502 and exits at 4,764.
Both exercise selector bank `$001E`, last grid angle `$00FC`, and
1,666 grid fields. All 451 dense and all 233 extended reference grid
samples match at the one-field capture offset. All 176 retained
images across the matched grid tail, transition and settled selector
match at the same screenshot labels. The native run reaches field
4,915 at the selector after all 128 angles.

From the first to the second selector blit in this control, all 3,925
ordered CPU transfers match WinUAE in access, address, width, value,
and color-clock slot. Both issue the first blit at 229/137, read the
bank at 229/180 and start the second blit at 274/087. The raw bus
traces label that interval WinUAE field 4,777 and native field 4,778.
A fresh WinUAE replay also reproduces all 15 overlapping images in the
original reference. The equal-input floppy handoff and selector entry
phase remain open. The traces and replays are in
`artifacts/demo-accuracy/flexible-zoom/selector-bank-after-stop/`.

In the matched-bank control, both versions read tracks 118 through 145
in order. The first and last disk-block completions are on raw native
fields 1,641 and 1,967 and WinUAE fields 1,642 and 1,965. The interval
covers 326 and 323 whole field labels respectively. Matching the bank
therefore aligns the selector test while leaving the disk handoff
phase difference visible.

### Copper68k 1.5.23 on the primary demo profiles

CopperScreen at `a915f9c` pins the signed NuGet.org release, whose ten
payload entries match the package qualified in release CI. The Release
solution builds with the locked CopperStart FileSystem Service package.
The engine diagnostics report 1,715 passed and seven optional skips.
All 17 consumer lock files resolve the same CPU package hash.
[CPU release qualification](https://github.com/ilehtoranta/CopperMod/actions/runs/46725763792).

The PAL OCS indexed MOVE fixture matches WinUAE in all 85 timed
transfers across six byte, word, longword, displacement and indirect
cases. Both Flexible Zoom scripts reach the selector at field 4,915.
All 1,916 grid images, 176 selector images and both state traces match
the retained development replays byte for byte.

Made in Croatia reaches the silent ending at field 34,000 on both the
MC68000 and MC68010. Both runs match their two title and fourteen ending
captures against the corresponding WinUAE reference. The sampled border
stars remain visible on both profiles.

Interference returns to the silent disk intro at field 36,000 on the main
route and reaches field 29,500 with audio active on the hidden route.
All 264 framebuffer, PCM, chip RAM and slow RAM checkpoints match the
retained development captures, as do the sampled PC and cycle values.
The same-engine 1.5.22 control reproduces the four-clock difference at
hidden field 22,750 and the one-sample PCM difference at field 23,250.
The signed release reproduces the development result at both fields.
The existing WinUAE timing and final disk-intro image differences remain
open.

Rampage completes field 38,028 with audio active. All 838 native images
match the retained `f58fbd3` run, and all 433 sampled WinUAE images
match at the same field in the aligned viewport. All eight WinUAE audio
window comparisons retain their previous results. Compared with
`f58fbd3`, 224,858 of 36,563,866 stereo samples differ in the earlier
interval between sample indices 5,635,728 and 6,970,330.
With the same engine source, Copper68k 1.5.22 reproduces the first
7,210,260 stereo samples of `f58fbd3` exactly. Its field 5,859 ends
52 CPU clocks earlier than 1.5.23 at the same PC `$03477E`.
The early waveform difference therefore follows the CPU package.

The native traces for fields 5,853–5,873 contain 438 audio and DMACON
register writes in the same order and with the same values. Sixty-seven
writes move between fields 5,859 and 5,863. All 12,012 Paula DMA reads
retain the same cycle, channel, address, data and reload flags. Both
packages also match the 272 ordered WinUAE writes in the watch trace.

The two complete WinUAE bus fields align through the Copper's
`DMACON=$82A0` write at raster 0, CCK 5. The first changed native audio
write is `AUD0VOL=$0040` at `$0299F0`. At raster 97 it moves from CCK 61
to CCK 67 with 1.5.23. WinUAE writes at CCK 135, leaving a 68-CCK lead
in 1.5.23. The WinUAE debugger stopped during its third field dump. The
first two complete fields and both native traces are retained under
`artifacts/demo-accuracy/copper68k-1.5.23/`.

Hardwired completes both disks and reaches the silent ending at field
42,000 with PC `$03D308`. Four of seven images match the earlier
`e2b8789` replay, including the final image. Three images and the
continuous PCM differ from that older engine replay.

On the same engine with Copper68k 1.5.22, all seven framebuffers, the
tracker and disk event traces, and the final PC and clock match the
1.5.23 replay. At field 22,605 the 1.5.23 run first differs by twelve
CPU clocks at `$C75C5E`. There are 824,952 differing stereo sample
indices across both 40,382,635-sample streams. The three older-engine
image differences are present with either CPU package. Audio from both
packages has the same measured alignment in the validated short WinUAE
windows at fields 25,000, 28,000 and 30,150. In selected windows where
the two native waveforms differ, the continuous WinUAE capture favors
both packages at different points. The underlying audio phase remains
open.

The verified reference comparisons and run logs are under
`artifacts/demo-accuracy/copper68k-1.5.23/`. The same-engine Interference
control is under `artifacts/demo-accuracy/interference/main-12c16fc-published/`.

### MC68000 word-multiply bus timing

The Rampage initializer repeatedly executes `MULS.W (d8,An,Xn),Dn`.
In the published 1.5.23 trace, the instruction at `$034A9E` fetches the
next opcode two color clocks after the index extension. WinUAE takes
three. The address and value of the extension, successor and operand
match in both traces.

A PAL OCS fixture masks interrupts and turns off DMA before exercising
`MULS.W` and `MULU.W` with address-register indexed, PC-relative indexed
and predecrement operands. It also checks displacement and indirect
operands. The paired development packages share the Copper68k baseline
`d354270`. Before the correction, 22 of 194 transfers occur one color
clock early. The fix moves two existing CPU clocks ahead of the indexed
refill or predecrement read. The candidate matches all 194 reference
transfers in slot, order, address and value. The uncontended instruction
duration is the same on both builds. Six focused regression cases fail on
the baseline and pass on the candidate. Both displacement controls pass
on both builds. All 765 focused Copper68k tests pass.
[Copper68k source correction](https://github.com/ilehtoranta/CopperMod/commit/b22cbb1f6e940650490bb20fed94cd7f76200c5e)

With the candidate, the field 5,859 `AUD0VOL=$0040` write at `$0299F0`
moves from raster 97, color clock 67 to the reference slot, color clock
135. In the two reference fields, the number of matching audio and
DMACON write slots rises from two to six out of 35. Both runs match 943
of 1,193 reference Paula read slots. Across rasters 30–110 of field
5,859, 2,160 ordered CPU transfers match the reference slot.

The interrupt entry still leads by six color clocks and stacks
`$0281A2`. WinUAE stacks `$028DA2`. The two preceding end-of-field
foreground windows already differ in absolute phase. Interrupt entry
and foreground timing remain open.

Both Rampage runs reach field 38,028 at the same clock and PC
`$028D9A`. All 12 sampled images match. The correction changes
1,113,403 stereo PCM frames between the two runs while their total
sample counts agree. Both Hardwired runs finish both disks and reach
the silent ending at field 42,000, PC `$03D308`. All field records,
seven sampled images and 40,382,633 stereo PCM frames match the
same-source control. The local development package builds the
CopperScreen Release solution with zero warnings and passes 1,715
engine diagnostics with seven optional tests skipped. The focused CPU
suite also passes on the branch that integrates the source correction
after the published 1.5.24 tag.

The fixture, WinUAE trace, development package results and complete
replay logs are under `artifacts/demo-accuracy/copper68k-1.5.23/`.

### Made in Croatia on PAL OCS

The original Binary ADF has SHA-256
`779844483627A4D98CAC3C0889EF9A3327F697B26587C0E01DAB3155D86482A8`.
The cold-boot replays use WinUAE 6.0.3, Kickstart 1.3, 512 KiB Chip RAM,
512 KiB Slow RAM and one normal-speed floppy. Both CopperScreen CPU
profiles reach the ending loop at `$030CAA` with audio DMA and interrupt
enables cleared. The fourteen ending captures from fields 30,750
through 34,000 match the 68000 WinUAE reference on both profiles.

The Release replay on `55bec05` with Copper68k 1.5.27 reaches
field 34,000 on both CPU profiles. Both runs end at `$030CAA`
with audio DMA and interrupts disabled. Each matches both title
cards and all fourteen ending captures against its corresponding
one-drive WinUAE run. All sampled reference starfield border
locations are visible on both profiles. The MC68000 and MC68010
reference images contribute 6,674 and 6,658 sampled locations, respectively.

The expanded IPL fixture matches all 17 stacked return PCs on
each CPU profile, including the first- and second-word interrupt
cases. At identical field labels, 31 of 136 MC68000 images and
19 of 136 MC68010 images match their references. The WinUAE
MC68010 image at field 7,500 matches native field 7,498. No native
MC68000 image from fields 7,484 through 7,516 matches its WinUAE
field 7,500. Phase alignment for the remaining animation and
physical IPL timing are still open. Replays, fixture results and
the bounded phase comparison are under
`artifacts/demo-accuracy/made-in-croatia/main-55bec05-idle-receive/`.

The title card originally clipped a 96-output-pixel strip. All six guest
bitplanes matched. Its horizontal stop comparator is beyond the PAL
raster, so Denise retains the open window across scanlines. The OCS
renderer now retains the comparator state across line and field
boundaries and resolves changed compare positions when a write takes
effect. Extra Half-Brite also truncates each four-bit component before
expanding it to the host palette. The title card matches exactly at
fields 1,000 and 1,250 on both CPU profiles.

The starfield uses two manually armed sprites for its vertical borders.
Denise displays an armed sprite at each horizontal match. Agnus alone
uses the vertical start and stop fields to schedule DMA. Eight sampled
fields contain 6,674 gray border pixels in the reference. All those
locations are covered by the repaired borders in both profiles, with
some color differences where moving stars cross the edges.
[Commodore Hardware Reference Manual, Sprite Manual Mode](https://www.amigascene.nl/AmigaDevDocs/Hardware_Manual/Hardware_Manual_guide/node00C7.html)

The [WinUAE Beta 12 notes](https://github.com/tonioni/WinUAE/blob/6ae6fb6b84bb9517e0245a80fc9bdca1a8580dde/od-win32/winuaechangelog.txt#L2729-L2735)
describe the related MC68000/MC68010 longword IPL timing problem. A
standalone probe compares stacked return PCs when one of the two
`MOVE.L` writes raises INTREQ. The published Copper68k 1.5.16 package
matches eight of thirteen cases on each CPU. The
[Copper68k source correction](https://github.com/ilehtoranta/CopperMod/commit/a242f707c34706daf3787779a9e2ed74a5772e6e)
matches all thirteen on both with a locally built development package.
CopperScreen retains its published package pin. Animated captures still
differ at some fixed field numbers. Full-frame phase and physical
signal measurements remain open.

Replaying the same fixture on main with Copper68k 1.5.19 matches
all thirteen WinUAE return PCs on both the MC68000 and MC68010.

With the index-aligned ADF and Copper68k 1.5.19, the default-drive
MC68010 replay can take VBlank while the drawing routine uses A7
as a data pointer. The handler overwrites the drawing table and
a subsequent odd-address word read halts the CPU. Two WinUAE
controls pass the affected scene with initial spindle positions of
zero and 73,628 cells.

[The Copper68k correction](https://github.com/ilehtoranta/CopperMod/commit/7f4c07eed0f1b0ba108a87f2e93546d17ecbf1c4)
applies the MC68010's 40-cycle unsigned multiply and its 40- or
42-cycle signed multiply, before effective-address cost. The
corrected local package reaches field 34,000 under default drive
conditions. Both title cards and all fourteen ending captures
match WinUAE. A repeat with the saved WinUAE configuration confirming
only DF0 fitted also reaches `$030CAA` at field 34,000 on the MC68010
and matches all sixteen sampled title and ending images. All 6,674
sampled starfield border positions are
visible, with color differences where stars overlap the edges.
This replay was qualified while the shipped package was 1.5.19. The
CopperStart filesystem service accepted only 1.5.19 at the time.

On `d9c2b6b` with published Copper68k 1.5.20, both CPU profiles
complete 34,000 fields with one drive and the default spindle position.
The MC68010 continues past the earlier halt and reaches the WinUAE
checkpoint PC `$0308AC` on field 7,500. Both runs end at `$030CAA`
with audio DMA and interrupt enables cleared. Each matches both title
cards and all fourteen ending captures against its corresponding
WinUAE CPU profile. All sampled starfield border positions are visible
on both profiles, with color differences where sprites overlap.
An MC68010 control using the 73,628-cell WinUAE parked spindle
position also reaches the ending and matches the same sixteen images.

The extended IPL fixture matches all thirteen WinUAE return PCs on
each CPU. All four engine interrupt-sampling tests and 573 selected
CPU tests at the Copper68k 1.5.20 tag pass. The engine diagnostics
report 1,674 passed and seven optional native tests skipped. All 186
CopperDisk tests pass. The production solution restore could not
resolve CopperStart.FileSystem.Service 0.5.0-dev.16 from the configured
package source. The standalone Release runner builds and runs with
the published CPU package.

The same-field image totals are 29 of 136 on MC68000 and 19 of 136
on MC68010. A dense MC68000 replay finds exact matches for WinUAE
fields 250, 500, 1,750 and 3,500 at native fields 247, 499, 1,748
and 3,481 respectively. The sampled animation has a varying phase
difference. Physical IPL sampling and full audio/video alignment
remain open. See the replay and fixture captures under
`artifacts/demo-accuracy/made-in-croatia/main-d9c2b6b-*/` and the
comparison results under `artifacts/demo-accuracy/made-in-croatia/main-d9c2b6b/`.

The indexed `LEA` development package replays both CPU profiles through
field 34,000 at `$030CAA` with audio DMA and interrupts disabled. Both
title cards and all fourteen ending images match the corresponding
WinUAE run. Each CPU matches all thirteen stacked return PCs in the
extended longword IPL fixture. The full fixed-field image totals are
29 of 136 on the MC68000 and 19 of 136 on the MC68010.

The dense MC68000 opening comparison finds a field of drift before the
demo installs its interrupt handler. Kickstart arms the same 7,358-word
read at PC `$FEA22E` on WinUAE field 193 and CopperScreen field 194.
By field 206 WinUAE is executing the demo loader at `$001722`.
CopperScreen is still in Kickstart at `$FEAA30`. The low word of
the level-three vector arrives at raster 311, CCK 68 on WinUAE field
207 and at raster 311, CCK 74 on CopperScreen field 208. The first
handler clears the Copper interrupt at raster 302, CCK 52 in WinUAE
and CCK 55 in CopperScreen on their following fields. This places
the observed field difference before the handler runs.

Explicitly disabling DF1 through DF3 in WinUAE reproduces all 270
opening images. Starting native DF0 at the previously measured
73,628-cell parked position moves the vector write 22 CCK earlier
within field 208 and preserves all 81 sampled native images.
The early disk-start phase and later animation alignment remain
open. See `artifacts/demo-accuracy/made-in-croatia/current-lea-4fd278e/`
and the accompanying `current-lea-winuae-*` captures.

The boot trace matches the first 211 drive-control writes by ROM
PC and CIA-B port byte. The first different path follows the
CIA-A status read at `$FE9622`. CopperScreen reports disk change,
and Kickstart emits an inward STEP pulse at `$FE9678` and
`$FE967E` before starting the motor. The stock WinUAE snapshot
has the drive's change latch clear. Commodore's A500 interface
specification describes the latch as set at power-up and cleared
by stepping the selected drive with media installed.
[Commodore A500 Technical Reference Manual, CHNG signal](https://manuzoid.com/manuals/nbpbp-Commodore%20Amiga%20A500%20Technical%20Reference%20Manual)

A paired WinUAE restore toggles only that latch in the field-150
snapshot. The asserted variant takes the same inward step and
starts the motor 21,610 CPU clocks later. The corresponding
native control measures 21,620 clocks. The first `DSKLEN` arm
stays in the same field in each pair. The extra seek accounts
for part of the motor-start delay, while the field difference
at the first disk read persists.

The retained Kickstart 1.3 trace from the Demo Mix 05 boot starts
its first opcode at raster 26, CCK 219. The default native boot
starts at raster zero. The ROM polls up to raster 100 before
reaching `$FCB02E`. Its first-opcode elapsed time is 12,412 CPU
clocks later in the default native boot. Holding the CPU until
the matched beam position in a diagnostic run reduces that
gap to 220 clocks. The native disk read still starts in field
194. These controls are retained under
`artifacts/demo-accuracy/made-in-croatia/native-boot-*` and
`artifacts/demo-accuracy/made-in-croatia/winuae-boot-control-*`.

With published Copper68k 1.5.21, both CPU profiles reach field 34,000
at `$030CAA` with audio DMA and interrupts disabled. Both title cards
and all fourteen ending captures match each corresponding WinUAE run.
All sampled starfield border locations are visible. The same-field
full comparisons match 30 of 136 captures on MC68000 and 19 of 136 on
MC68010.

The MC68010 still matches all thirteen interrupt return PCs. The
MC68000 matches twelve. When the first word of `MOVE.L #$80200000,$DFF09C`
asserts level three, WinUAE stacks `$1048`. Copper68k 1.5.21 stacks
`$104A`. A 1.5.20 control on the same engine source stacks `$1048`.
On 1.5.21, the sample occurs four CPU clocks after the pin changes. On
1.5.20, it occurs eight clocks after the pin changes. The evidence is in
`artifacts/demo-accuracy/made-in-croatia/main-235445a-ipl-*`.

The expanded probe distinguishes which word asserts IPL for register,
immediate and memory sources. On the MC68000, register and immediate
sources to an absolute long destination accept an assertion from the
first write at the four-clock setup boundary. A second-write assertion
waits through the following instruction. On the MC68010, a memory
source to an absolute long destination polls immediately after the
second write and fetches both queue words afterward.

CopperMod commit `0857bba` matches all seventeen WinUAE return PCs on
each profile. The development package replays both profiles through
field 34,000 at `$030CAA`. Both title cards and all fourteen ending
captures match the corresponding WinUAE runs. The same-field totals
remain 30 of 136 on MC68000 and 19 of 136 on MC68010. The focused CPU
suite passes 720 tests, and engine diagnostics pass 1,702 with seven
optional tests skipped. CopperScreen still pins the published 1.5.21
package. The probe and full replays are in
`artifacts/demo-accuracy/made-in-croatia/absolute-long-ipl/` and the
adjacent `main-absolute-ipl-demo-*` directories.

The `2aa402f` indexed-destination development package on CopperScreen
`ebb8f27` also matches all seventeen extended interrupt return PCs
on both CPU profiles. Both one-drive cold replays complete 34,000
fields at `$030CAA` with interrupts and audio DMA disabled. Each
matches its two title-card captures and all fourteen ending
captures against the corresponding WinUAE run. All 6,674 sampled
reference starfield border pixels are visible on MC68000 and all
6,658 on MC68010. The full fixed-field totals are 30 of 136 and 19
of 136 respectively.

The MC68000 run still installs the demo vector `$03007C` in field
208 versus WinUAE field 207. Both share the earlier Kickstart
transitions at fields 17 and 58. The subsequent vector change to
`$00011C` also remains one field later, at 1,396 versus 1,395.
All 270 sampled opening viewports match the archived native run.
The first WinUAE viewport difference is at field 17. Of native
fields 208–270, nine match a reference image within eight fields.
All nine matches are at the same field.

The MC68000 audio replay records 28,940,852 stereo sample frames
through field 30,100. Its cycles and PCs match the full replay at
all 121 shared checkpoints. Native output first becomes nonzero
in field 208. Eight sampled WinUAE waveform windows, from fields
500 through 30,000, estimate an end-aligned native lag of
20.292–20.312 ms with three to eight strongly correlated segments
per window. The field-27,500 window has one usable match at 19.854 ms.
The approximately one-field lag persists while the sampled opening,
title and scene images follow their own field alignment.

Captures and comparisons are under
`artifacts/demo-accuracy/made-in-croatia/candidate-2aa402f/`.

On `6503552` with published Copper68k 1.5.24, the expanded fixture
matches all seventeen WinUAE return PCs on both profiles. Both cold
replays reach `$030CAA` on field 34,000 with audio DMA and interrupts
disabled. Both title cards and all fourteen ending images match the
corresponding references. The full fixed-field comparison matches
30 of 136 images on MC68000 and 19 of 136 on MC68010.

Before the drive change-latch paths split, 211 ordered CIA-B writes
match by value and ROM address. Most of the beam-position drift
accumulates between the last `$FC49B6` write in field 105 and the
first `$FEAA9C` write in field 166 of WinUAE and 167 of CopperScreen.
The saved WinUAE state and the current native capture both show the
ROM's nested `DBRA` wait at `$FC3130` on field 150. The reference has
161,058 inner instructions left and CopperScreen has 201,776. This
locates the phase difference before the change-latch check. The wait's
entry phase and contention remain open. The captures and comparisons
are under `artifacts/demo-accuracy/made-in-croatia/main-6503552-ipl-followup/`.

## Disk assumptions

### LWA-DISK-001 — Request sampling and slot ordering

The OCS read model samples queued requests at H1. Stable FIFO occupancy of one,
two or three uses H11, H9/H11 or H7/H9/H11 (decimal). RAM output follows each
accepted address by one CCK. The PAL A500 bus capture supports this slot order
for stable occupancies. Hardware checks of arrivals coincident with H1 and of
DMA-enable edges remain open, along with ECS reads and write request sampling.

### LWA-DISK-002 — Final word, length and completion interrupt

The read model normally decrements length at RAM output. When the final serial
word arrives to an empty receive FIFO with no earlier word pending, it ends the
transfer without queuing that word and latches DSKBLK at serial completion.
The Interference track-149 replay verifies that the final word is omitted in
CopperScreen and WinUAE. The captures exercise different serial and FIFO phases.

On OCS, OUTC can also complete a read when the last serial word is still
queued in Paula. It arrived after the line request sample. The granted word
writes to RAM, the remaining FIFO word is discarded, and DSKBLK is latched
on that output. The tests place the late arrival on both sides of address
acceptance and exercise the same boundary with the slow serial receiver.
[Commodore hardware manual, disk DMA](https://www.theflatnet.de/pub/cbm/amiga/AmigaDevDocs/hard_8.html)
and [WinUAE 6.0.3 final-slot completion](https://github.com/tonioni/WinUAE/blob/857f48fcb09399d4d95527e29a2fdeaedb41f827/disk.cpp#L3729-L3754).

Knin Peaks exposes this case in its 542-word read loop. On the first
track-98 attempt, the old model waits until the first sync of sector 4
has passed before raising DSKBLK. The rearmed read discards the second
sync as its initial match. The raw buffer contains sector 4's data but
its missing sync keeps the guest scanner from finding the sector.
An offline decode recovers all eleven sectors and validates their
checksums after restoring the marker alone.
The corrected PAL OCS replay reads all eleven sectors on the first
attempt. Across tracks 95–119, the loader issues 275 reads, down
from 418 and equal to WinUAE. All 163,840 visible menu pixels match
the reference. The production replay enters the F3 end part. The
6,500 and 10,000 field images match all 201,072 compared pixels,
while some intervening animated frames differ at the sampled indices.
The production solution builds and the engine suite passes 1,674
tests with seven optional native skips. Media provenance, raw buffers
and captures are retained locally under `artifacts/demo-accuracy/knin-peaks/`.

The production Interference regression replay returns to the silent
disk intro at field 36,000. All six sampled late checkpoints from
22,000 through 24,500 match WinUAE. The final intro retains the
previously observed animation phase difference. The replay is retained
locally under `artifacts/demo-accuracy/interference/ocs-disk-early-completion-36000/`.

After the long MOVE IPL correction in CopperMod `0857bba`, the PAL OCS
one-drive Interference replay still returns to the silent disk intro
at field 36,000. Twelve of fourteen sampled images match WinUAE at
the same field, including all eight credits samples. A dense search
matches the spacecraft and skull images exactly at native fields
7,992 and 13,190 for WinUAE fields 8,052 and 13,250. The final intro
differs by 71,058 pixels at the same field. The first nonzero audio
appears on native field 4,897. Across fourteen one-second windows,
the native waveform leads WinUAE by 1,163–1,165 samples at 48 kHz
(24.23–24.27 ms) using the retained recording origin. The captures and
input script details are in
`artifacts/demo-accuracy/interference/croatia-ipl-main-5eac5d5/`.

The PAL OCS replay on `4967be8` with published Copper68k 1.5.27
completes both routes without unsupported features. The main route
is back in the silent disk intro at field 36,000, PC `$0016D8`.
The hidden route reaches field 29,500, PC `$02170C`, with audio active.
At 250-field intervals the main route matches 35 of 144 unwarped
WinUAE 6.0.3 images and the hidden route matches 21 of 118.
The new unwarped reference reproduces all 144 archived main-route images.
All 786 white Sanity logo pixels match at the main-route endpoint.
The dense reference saved images through field 36,006. Requests for
fields 36,007–36,008 produced no image, and WinUAE faulted at shutdown
after logging completion and saving the requested guest state.

The returning intro differs while the guest is populating its
background. Pairing native fields 24,519–24,523 with WinUAE fields
three later gives exact images. The next three pairs differ in the
same 102 gray pixels near the upper left. Native field 24,527 and
WinUAE field 24,530 differ by 192 pixels in the background, and
the differing area grows in the following pairs. For native fields
24,553–24,720, the available WinUAE images within twelve fields
contain no exact match. Near field 24,700, the saved drawing routine is
byte-identical and the 244-byte drawing coordinate table differs in
182 bytes. The terminal reference savestate was written after
the field 36,000 capture request. That sample differs in 15,172 of
51,200 background bitplane bytes and matches all 14,336 bytes in
the separate logo area.
The drawing loop reads the horizontal byte at `$DFF007`
for its delay count and for its choice of coordinate update, then
changes the five interleaved bitplanes directly.

A separate PAL OCS boot fixture brackets each odd-byte read of
`$DFF007` with word reads at `$DFF006` with DMACON enables cleared.
The byte is correct for all 7,772 native and 7,771 WinUAE samples
whose bracketing words are eight CCK apart on one line.

The cold guest bus capture places the initial difference before
background drawing. Starting at the first fetch at `$001564`,
both emulators perform the same first 141 transfers in order with
identical data. At transfer 142, 600 CPU clocks after entry in
both runs, the instruction at `$001738` reads `$35` from
`$DFF007` in CopperScreen and `$2B` in WinUAE. Each value follows
its beam position. They seed the first Y offset with `$8340` and
`$44C0` respectively. A second unwarped cold replay records the
same reference Y offset and reproduces all 13 viewport samples
around the return. Restoring a pre-intro WinUAE savestate produces
a different seed and cannot stand in for the cold replay.

The beam offset is already present when the ROM arms the post-reset
track-zero read, at raster 107 CCK 163 in CopperScreen and raster 47
CCK 158 in WinUAE. Both read 7,358 words into Chip RAM through
`$0059DE`. The time from arming to the final write is 1,648,172 CPU
clocks in CopperScreen and 1,648,182 in WinUAE. From the final write
to the ROM's DSKLEN clear the intervals are 2,536 and 2,534 clocks.
From the clear to the guest entry they are 238,012 and 237,994
clocks. This places most of the beam offset before the read arms.
The preceding `$4000` write to DSKLEN at `$FEA1BE` is already at
raster 81 CCK 38 in the retained CopperScreen trace and raster 21
CCK 19 in WinUAE. From that write to the second `$9CBE` write,
the two traces take 12,054 and 12,066 CPU clocks respectively.
The post-reset register trace agrees on the first 216 CIAB writes,
including all 96 drive-identification writes from `$FC49B6`.
The next write, from `$FC6D86` to `$BFD800`, sets the low TOD byte
to `$F2` in CopperScreen and `$F3` in the cold WinUAE runs.
That instruction copies the vertical beam byte from `$DFF006`
into TODLO. The WinUAE watchpoints show both accesses, placing
the first differing write value upstream of TOD ticking.
The ROM RAM scan near `$FC099C` is within 16 iterations of
WinUAE on an alignment of three output frames after reset.
Kickstart then temporarily selects external sync. During that extended
field, CopperScreen completes a bounded PCM output interval while the
physical raster is still in the same field. The `--boot-probe` records
the physical field count and its start cycle alongside the output-frame count.
In the release replay, output frame 24,408 is captured at raster 308
after 24,406 completed physical fields. The 36,000-frame main replay
retains the prior ending framebuffer, Chip RAM and register capture.
After the hold, the reference field number is two greater than the
corresponding CopperScreen output-frame number.
With that adjustment, the `$FC3130` loop counts in the sampled window
differ by 23 to 54 iterations.

WinUAE's `CYCS` savestate records show 9,618 additional CPU clocks
in the extended field. Counting that interval, the time from the
`$FC09BA` fetch to the `$FE4F86` CIA initialization fetch is 302,560
CPU clocks in WinUAE and 302,514 in CopperScreen. The corresponding
interval to `$FC3128` is 1,031,276 and 1,031,392 clocks. At the wake
from `$FC0F90`, both level-3 vector reads use CCKs 20 and 22 after
normalizing the WinUAE horizontal trace origin. An independent boot
block calling Kickstart's sync-source probe returns zero in both emulators.

A diagnostic-only CIA-A phase control moves the pulse to raster 6
after the warm reset. It shifts two polling milestones in the ROM
timer setup and changes the low timer byte read from `$80` to `$7A`.
The CIA-B control moves its pulse to CCK 112. With either control
or both enabled, the post-reset DF0 read arms at the original cycle.
The captured native intro images still match the corresponding
ordinary replay images byte for byte. The physical TOD phase
difference is tracked separately in [LWA-CIA-001](#lwa-cia-001--tod-pulse-qualification).
Most of the remaining phase difference comes from one extra outward DF0 step
in WinUAE 6.0.3. On the first post-reset write of `$FF` to CIA-B PRB
at `$FC48DC`, WinUAE logs the drive pins changing from `$00` to `$FF`
and moves DF0 from cylinder 74 to 73. CopperScreen holds cylinder 74.
Both versions use the rising STEP edge. The 8520 resets the latch to zero
and clears the data direction register, so the passive pull-ups hold
the input pins high. Kickstart writes PRB before setting DDRB to outputs.
[Commodore 8520 specification, sections 1.3.7 and 1.5.1](https://retro-bobbel.de/zimmers/cbm/documents/chipdata/8520_datasheet.pdf)

A paired WinUAE control changes only the saved PRB byte to `$FF` with
DDRB still zero. WinUAE feeds that saved latch directly into disk selection
on restore. The control suppresses the extra step and keeps cylinder 74
until the ROM recalibrates DF0. Both replays reach the second `$9CBE`
write at `$FEA22E` in the same field.

| Replay | Second write, raster and CCK | Track-zero bit position at arm |
|---|---:|---:|
| WinUAE, original state | 47 / 150 | 7,460 |
| WinUAE, high reset pins control | 107 / 150 | 9,406 |
| CopperScreen before spindle retention | 107 / 163 | 7,791 |
| CopperScreen with spindle retention | 107 / 163 | 41,095 |

The WinUAE CCK values use the same three-CCK normalization as the bus
trace. Suppressing the step moves the arm 27,240 CPU clocks later and
leaves a 26-clock difference to CopperScreen. The paired control also
retains the parked position of 1,653 cells in the reference state.
Two further controls vary only that saved position. A parked position of
zero gives an arm position of 7,753 and the CopperScreen first Y write
of `$8340` at `$001758`, while the subsequent write to `$0000C6`
is still `$0004` in WinUAE and `$000C` in CopperScreen. A parked
position of 38 matches CopperScreen's arm position of 7,791, but gives
an initial Y of `$44C0`. The two controls isolate sensitivity to spindle
phase and leave the remaining ROM-to-intro timing open. The
CopperScreen warm-reset test exercises the CIA latch, the pulled-up
drive pins, and an outward STEP pulse through the machine bus.
[WinUAE 6.0.3 CIA code](https://github.com/tonioni/WinUAE/blob/6030/cia.cpp)
[WinUAE 6.0.3 disk code](https://github.com/tonioni/WinUAE/blob/6030/disk.cpp)

Warm reset now stops DF0 at its current angular position. The
Interference control retains cell 33,303 during the post-reset hold
and arms the first disk DMA at cycle 3,482,513,888 with cell 41,095.
The motor restart and the DMA arm occur at the same cycles as before.
A WinUAE control beginning with a parked cell of 33,342 matches
the cell at DMA arm. It reaches the final ROM drive write at
`$FEAA9C` 1,118 CPU clocks earlier than CopperScreen, using the
aligned raster fields. The first intro Y write is still different.

The captures taken before Kickstart rearranges the read buffer explain
the apparent shift at its end. At the earlier matched arm position
of 7,791, the raw sector stream matches across the gap after an 11-bit
alignment with WinUAE's gap jitter disabled. With ordinary WinUAE
jitter, the alignment starts at 12 bits and ends at 10 bits. The two
bits correspond to a two-cell shortening of the encoded gap. Both
streams have a 14,304-bit interval from the final sector sync to
sector-zero sync with gap jitter disabled. The model still differs
in the alignment of the first word received by Paula. With the new
warm-reset angle matched at cell 41,095, the zero-jitter offset is
13 bits on both sides of the gap.
[WinUAE gap handling](https://github.com/tonioni/WinUAE/blob/6030/disk.cpp#L4239-L4261)

The full replays, dense captures, bus traces and fixtures are under
`artifacts/demo-accuracy/interference/main-4967be8-phase-audit/`.
See `warm-clock-intervals.txt` and `warm-wake-comparison.txt` for the
elapsed-clock comparison and decoded bus events. The paired DF0 runs are
in `warm-drive-stock-comparison/` and `warm-drive-pin-comparison/`. The
corresponding first intro seeds are in `warm-intro-stock-seed/` and
`warm-intro-pin-seed/`. The parked position controls are in
`warm-intro-parked-0/` and `warm-intro-parked-38/`.
The aligned raw buffers are in `warm-intro-buffer-window-38/`
and `warm-intro-buffer-zero-jitter-38/`, with the matched warm-reset
angle in the corresponding `33342` captures and
`warm-reset-spindle-trace/`.

The Release main route returns to the silent intro in the 36,000-frame
capture. The retained angle changes its drawing seed and final image.
The 29,500-frame hidden route retains its original CPU, hardware and
output fingerprints, with its score still active. The Release captures
and comparison are in `warm-spindle-final-main/`,
`warm-spindle-final-hidden/` and `warm-spindle-final-replay-comparison.txt`.
The 42,000-frame Hardwired and 38,028-frame Rampage controls keep their
full-run fingerprints and final framebuffer, Chip RAM and state captures.
See `warm-spindle-final-regression-comparison.txt`.

Physical interrupt propagation and ECS final-slot timing remain open.

### LWA-DISK-003 — Cancellation and rearming

Cancellation drops unaccepted words but preserves an accepted address/data pair
through RAM output. The old write must not decrement or interrupt a newly armed
transfer; reset clears pending work. Actual DSKLEN cancel and DMACON disable phases
remain unverified. Retain accepted-write isolation regressions and add hardware-backed
cancel/disable/rearm cases when a supported loader or LWA-DISK-002 evidence requires it.

### LWA-DISK-004 — Initial alignment without WORDSYNC

The second enabled DSKLEN strobe opens the DMA gate while Paula retains the
partial receive word. `ArmingAnUnsynchronizedReadKeepsTheReceiversPartialWord`
checks that the first DMA word includes bits received before the arm.
The idle-line DMA test verifies the next word boundary across all 16
start phases in the nominal receiver model. Physical phase across
selected, deselected and motor-off intervals still needs qualification.

After the idle receive correction, the two Interference traces arm
track zero at cell 10,637 with WinUAE gap jitter disabled. CopperScreen
starts its buffer at cell 10,633 and WinUAE at cell 10,624. Each
unmodified DMA buffer matches the saved 101,344-cell encoded track
for all 117,728 requested bits from its respective starting position.
The entire 117,719-bit overlap, including the index gap, is identical.
The remaining nine-bit offset is present in the first RAM word
and agrees with the four-bit and 13-bit receiver phases at arm.
See `raw-word-phase-comparison.txt` under the idle receive fixture
directory and the state in `warm-intro-receiver-phase-2884/` in
the Interference audit.

### LWA-DISK-005 — Partial words and drive transitions

DMA disable preserves alignment while dropping incoming enqueue operations.
The motor and head retain their independent spindle position through drive
selection. When the read line has no pulses, the receiver continues shifting
zeros on the canonical clock. DMA input and changing sync comparisons use
scheduled inspection windows. The engine counts stable zero windows together
when applying an observable read or drive or register change.
[Commodore data separator description](https://patents.google.com/patent/US4780844A/en)

The PAL A500 boot-block probe arms an unsynchronized read with DF0
deselected and its motor off. WinUAE 6.0.3 writes four zero words and
asserts DSKBLK. The old CopperScreen path leaves the buffer untouched
and DSKBLK clear. The corrected path transfers all four zero words and
asserts DSKBLK in the same probe. A second version writes `$0000`
instead of `$4000` to stop DMA. It observes new zero bytes before the
arm in both engines with DF0 deselected. WinUAE's selected but
motor-off path supplies synthetic noise during DMA. CopperScreen models
a line with no transitions when the motor is off.
The probe and raw status observations are in
`artifacts/demo-accuracy/interference/main-4967be8-phase-audit/floppy-idle-receive-fixture/`.
Physical phase through drive switching, coincidence with a strobe,
motor-off read-line noise and exact zero-window timing remain open.

The idle-input Release build completes both Interference routes. The main
route returns to the silent intro in the 36,000-frame capture and the
29,500-frame hidden route still has active audio. Both routes change
their output fingerprints. In the main trace, warm reset moves from
output frame 24,303 to 24,300. The elapsed time from the reset to the
first DF0 DMA arm differs by 48 CPU clocks. The intro's starting Y
and animation state become `$5DC0` and `$0004`, values also seen
in the retained stock WinUAE restore. The 42,000-frame Hardwired replay
matches its baseline fingerprints and final capture. The 38,028-frame
Rampage replay matches its ending state, framebuffer and Chip RAM.
Its output fingerprint first differs in frame 207 during an active
disk read. The framebuffers match at the sampled frames 500 and 5,000.
The comparison and both
Interference endings are in `replay-comparison.txt` and
`interference-endings.png` under the fixture directory above.

### LWA-DISK-006 — DMA-active readback

DSKBYTR.DMAON now follows the active transfer latch gated by both DMACON enables;
the first DSKLEN strobe does not enable it, and completion clears it. Waiting for
sync is active; write prefetch completion is not serializer completion. Direction
still reflects raw DSKLEN. Specification/model tests cover start, pause, cancel,
reset and read/write completion; exact physical readback phases remain open.
Zero-length synchronized reads now wait for a qualifying match before DSKBLK.
See [the evidence and limits](DISK_CONTROL_EDGES.md).

### LWA-DISK-007 — Sync, byte status and reset

The live shift register is compared on incoming bits and DSKSYNC writes. A new
match requests a sync interrupt with provisional four-CCK CPU visibility;
DSKSYNC resets to `$4489`. Received WORDSYNC now aligns the CPU byte counter even
without DMA; register-only comparisons retain its phase. The
[Alien Breed correction](DISK_BYTE_WORDSYNC_2026-09-24.md) has focused phase/readback
and native boot/menu coverage. Comparator propagation, reset seed, coincident
read/write phase, combined MSBSYNC/WORDSYNC and IRQ visibility remain unverified.
Retain documented following-word WORDSYNC coverage.

### LWA-DISK-008 — Ideal-ADF mechanics

Standard encoded ADF tracks use nominal 300 RPM for DD or 150 RPM for HD and a new motor/media run starting
at track bit zero after readiness. Insertion phase, coast-down, seek settling and
speed variation are not fully modeled. ADF sectors are not physical flux captures.
Inward over-seeks now clamp without stopping guest execution. Existing model
limits remain 79 for standard sector/empty drives and 83 for preserved IPF/extended ADF/SCP tracks; actual mechanical travel and
media-independent bounds remain unverified. See the
[Desert Strike comparison](DESERT_STRIKE_END_STOP_2026-09-24.md).
Add effects only for demonstrated supported-workload needs with bounded evidence;
broader protection/flux support remains outside scope.

HD sector ADF/ADZ, media-dependent serial drive IDs and 150 RPM index timing
are implemented with bounded CopperStart full-ROM read/write/export/reopen
coverage; see [HD support and qualification](HD_FLOPPY_2026-10-18.md). HD
preserved/flux formats and physical-drive timing remain unqualified.

The PAL OCS Amiga Master replay at field 19,512 combines a Copper68k
`TST.W d16(An)` prefetch fix with the CIA and Copper timing corrections.
The timed CIA interrupt reaches IPL on the following CCK. The adjacent
chip-to-CIA bus phase lets the timer-stop write meet its E-clock edge.
At line 255, CCK 225 in field 19,511, the Copper reserves a dummy read
without advancing its list, leaving the CPU on the WinUAE bus phase.
`COPJMP1` then matches at line 59, CCK 8 in field 19,512. The captured
RGB bytes at that raster counter are identical. The full rerun through
field 33,002 matches 18,895 of 30,490 jointly active fields. The next
ready-word difference occurs at field 19,521. Qualification uses the
local development Copper68k build and the replay harness's ADF phase.
The shipped CPU package pin predates the chip-to-CIA timing query.

At the next ready-word divergence, field 19,521, Lightweight clears
`$03DB16` at line 254, CCK 194. The Copper requests its interrupt at
line 255, CCK 23 and the handler sets the word again. WinUAE takes the
interrupt while the CPU is still polling the blitter. The handler sets
the word at line 256, CCK 206, before the clear at line 257, CCK 136.
The original third fill is 1,258 CPU clocks early, including the time
WinUAE spends handling that interrupt before the third fill starts.

In the rotation loop, the cycle-exact 68000 dispatch in WinUAE refills
before `CLR.L Dn` spends its two internal clocks. At line 106, this
puts the subsequent `MOVEM.W` refill at CCK 101 after the bitplane
transfer at CCK 100. With the internal clocks before refill,
Lightweight could obtain CCK 99. The corrected phase aligns that
sequence. The register `ADD.L` and `SUB.L` paths also need to preserve
four internal clocks after a contended refill. The nearby absolute
byte `ADD` and unsigned divide orderings have independent regressions.

The combined instruction fixes agree on rotation bus transfers
through CCK 193 of line 163. The first blit lead shrinks from 196 to 68 CPU
clocks. The CPU still clears the ready word at line 255, CCK 12,
22 CPU clocks before the Copper interrupt request. The next split is
`MOVEM.W (d8,A1,D4.W),D0-D1` at `$031BC6`. The descriptor read
completes at CCK 193 in both emulators. WinUAE spends two CPU clocks
on the indexed address, requests the next word at CCK 196 and waits
for bitplane DMA. Lightweight requests it at CCK 195. The indexed
MOVEM regression delays the descriptor read so the address clocks
must survive a wait before the successor refill.

With the index clocks anchored after the descriptor read, the ready
word is zero at field 19,521 in both emulators. The captures remain
pixel-exact at field 19,512 and now agree continuously from field
19,512 through field 19,535. The next ready-word difference occurs
at field 19,535 and the next image difference at field 19,536.
The full replay through field 33,002 matches 19,901 of 30,496 jointly
active raster counters. The demo exits at field 32,189 in Lightweight
and field 32,190 in WinUAE.

At field 19,535, the first line blit starts at line 172, CCK 135 in
both emulators. The first CPU request to diverge is the prefetch at
`$031F80`, after `ADDI.L #$2260,D4`. The final refill completes at
CCK 146 in both emulators, but the original Lightweight path absorbs
the four internal clocks into the time already spent waiting for DMA.
The following `BTST #1,D0` similarly loses two clocks between its final
refill and the taken branch. Keeping each instruction's internal
clocks after its refill aligns the subsequent requests and grants.
The same long immediate arithmetic phase applies to `SUBI.L`.

Before the correction, Lightweight clears `$03DB16` at line 255,
CCK 24, before the interrupt handler sets it. The corrected frozen
replay sets the word at line 256, CCK 196 and clears it at line 257,
CCK 88. WinUAE sets and clears it in the same order. Both captures
end the field with zero and match pixels at field 19,536. The third
fill still runs on different sides of the interrupt in the two traces.

Both full reruns use the original raster counters and the same ADF
phase. The frozen engine matches 19,822 of 30,497 jointly active
fields, with the next ready-word and pixel differences at fields
20,047 and 20,048 respectively. The tested merged engine with the
local development CPU package matches 30,494 of 30,497 jointly active
fields through the capture at field 33,002. The three pixel differences
are at fields 1,693, 3,800 and 4,249. Every jointly active ready-word
sample matches, and both leave the demo at field 32,190.

At field 4,249, the first differing bus request follows
`ADD.W (d16,PC),Dn` at `$0321B8`. Both machines read its operand
at line 170, CCK 9. Lightweight originally requested the following
prefetch at CCK 12 and WinUAE requested it at CCK 11. The later grant
adds another CCK before the Copper list switch. The 68000 now samples
IPL before reading the operand and refills the queue as part of the
instruction. The full CPU-only replay matches 30,495 of 30,497 jointly
active fields at the original raster counters. Only fields 1,693 and
3,800 differ. Every other capture row is identical to the field 19,535
qualification.

The field 3,800 trace reaches the first CIA-B access on line 4 at
the same point relative to the raster. The strobe falls six CPU clocks
before WinUAE in the running replay. Correcting the phase in a bounded
diagnostic aligns the later Copper writes, including BPLCON0 at line 178,
CCKs 65, 77 and 113. Thirty pixels still differ after the write that
disables the bitplanes. The OCS decoder now lets already-loaded plane
bits finish shifting. The new plane count still controls reloads.
With both conditions the field is pixel-identical. A fixed CIA phase
added from reset does not reproduce the bounded result.

The field 1,693 mismatch develops during the transition from Kickstart
to the demo. The last track DMA completes at raw line 168 in both
traces. The same depacker color stream is already on a different beam
phase before the guest installs the demo's first interrupt vector.
The disk and depacker traces leave the intervening timing difference open.

The full replay with the PC-relative ADD and OCS shifter fixes matches
30,495 of 30,497 jointly active fields through field 33,002. Only
fields 1,693 and 3,800 differ at the original raster counters. Every
active ready-word sample agrees, and both leave the demo at field
32,190. The fresh WinUAE capture reproduces the prior hashes and
field telemetry byte for byte.

The final floppy DMA in the startup trace completes within four CPU
clocks of the WinUAE position in the corresponding raw raster. The
first copy write at `$030000` is 1,712 clocks later. Kickstart sees
different raw MFM words at `$002064`. Substituting the recorded
WinUAE track buffer at DMA completion reduces the copy-entry lag to
68 clocks in a diagnostic replay. With that buffer, 34 corresponding
Kickstart interrupt pauses still consume 2,836 extra clocks in
Lightweight. At raw field 1,046, the CIA write at `$FC6D7E` misses an
E-clock edge and strobes 12 clocks later than WinUAE. The write to
the demo interrupt vector moves 824 clocks earlier with the
reference buffer. Field 1,693 still differs.

With the CIA and raster phases aligned in a diagnostic build, the
first two CIA-B Timer A assertions in WinUAE are 1,690 CPU clocks
apart for latch `$00A8`. Lightweight asserted the second after 1,680
clocks and sampled it during the final immediate MOVE before DBF.
The continuous E-clock timer now holds its reloaded value for one
E-clock. The counter readback, interrupt deadline, port outputs, and
cascaded forecasts use that cadence. This corrects the second
assertion. The E-clock phase relative to the raster remains a
separate issue in the default replay.

Both full captures use the original raster counters through 33,002.
The timer correction on its own matches 30,495 of 30,497 jointly
active fields and still differs at 1,693 and 3,800. A diagnostic Agnus
resume change gives the reference CIA phase and makes 3,800 exact.
That replay instead differs at 1,693 and 11,709. All active ready-word
samples agree in both captures. Both exit at field 32,190.

The OCS external-sync trace places the hold at reported H0, before
the next vertical strobe. The local clock change resumes from that
point and retires the remaining four internal CCKs of the line.
Repeating the whole line changed the E-clock phase relative to the
beam. In the phase-matched replay, field 3,800 agrees pixel for pixel.
Field 11,709 differs by four pixels on one line. At line 60, the
`CLR.W` read of COPJMP1 and the next prefetch agree with WinUAE.
A bitplane output claims the next free CPU slot in Lightweight.
The write strobe takes three wait CCKs instead of one, and the
Copper's COLOR02 write reaches the display one CCK late.

The startup copy still misses an E-clock edge in Kickstart's interrupt
handler. A diagnostic VPA change lets the CIA access after the ROM
prefetch catch that edge and advances the end of the copy by 732 CPU
clocks. Supplying the reference track in that diagnostic advances
copy completion by another 20,072 clocks. The interrupt-vector write
and the field 1,693 RGB hash are identical with and without the buffer
substitution. The `$030000` entry fetch is already on a different
raster line. From that fetch to the vector write, only six CPU clocks
separate the two elapsed times. Across 1,052 matching stores in the
traced tail of the depacker, Lightweight takes 894 additional CPU
clocks. The full counts use the CPU development
package built from `149c465` and the recorded ADF insertion cell.

In the primary unpacker, `ADDX.L D2,D2` at `$C078D2` can leave only
six or eight CPU clocks between the refill and the taken DBF target.
The WinUAE trace has a minimum of ten clocks at that point. A trial
that preserves the four internal clocks in all three MC68000 dispatch
paths passes the focused CPU tests. In the cold replay it delays entry
from field 1,693 to field 1,694 and introduces scene-wide differences.
The retained replay uses the field 4,249 and OCS shifter corrections.

### LWA-DISK-010 — Recovery-window phase

The implemented slow receiver consumes two/three nominal source cells sequentially
and publishes at window completion. A pending ADF recovery window survives
FAST writes and line or field wraps. Deselection switches the shared receiver
to empty inspection windows while the spindle continues rotating.
A new selected spindle/media run discards an incomplete window; hardware reset also clears
partial bytes. FAST input without a pending window uses the one-cell path.

This is an experimental ideal-ADF approximation, not a general PLL. Pulse aperture,
phase/frequency history, FAST-write phases, motor/media gaps and general GCR remain
unverified or unsupported. MSBSYNC byte alignment now has an ideal-bit-stream
implementation and focused coverage, without physical recovery timing proof.
HRM cell rates, the Commodore receiver patent and pinned
WinUAE comparisons are retained with the [original evidence](https://github.com/ilehtoranta/CopperScreen/blob/f83c9092efa9e75d930cb602415a2b8da1637db5/docs/history/amiga/LIGHTWEIGHT_A500_ENGINE_ISSUES.md).
They do not certify the chosen transition rule. Close with successive-phase writes
around pulse/window boundaries and recovered-bit, DSKBYTR, sync/IRQ and DMA evidence.

### LWA-DISK-011 — Multiple-drive read-line and native verification

DF0–DF3 standard ADF read support is implemented. CIA selects/control fan-out,
combined active-low status, external DD identification, independent spindle phases
and the single Paula receiver/DMA path have deterministic regression coverage.
Selected running drives can contribute pulses to the single receiver. Coincident
pulses in the same CCK are coalesced. Physical pulse overlap, drive-switch recovery
phase and index pulse overlap are unverified.
Native Workbench 1.3 has detected/read media in all four drives and handled external
drive replacements/ejection; see the [native validation record](../NATIVE_VALIDATION.md#four-drive-verification-2026-09-17).
Broad native multi-disk loader compatibility and physical switching phases remain
unverified. Passing synthetic controller tests are separate from that native evidence.
The newer writable-ADF implementation and its validation boundaries are LWA-DISK-012.

A PAL A1200 cold boot with the qualified CopperStart Mini ROM (SHA-256 prefix
`48023D94`) previously stopped in ROM at field 6 with the three *Turrican II AGA*
ADFs in DF0–DF2. Three blank DD ADFs reproduced the same simultaneous-read stop.
With Disk 1 alone and zero Fast RAM, Mini and Kickstart 3.0 both reach the game's
Fast RAM error. Mini now offers 2 MiB Fast RAM on PAL A1200. Synthetic boot
coverage verifies three inserted disks and a guest write to the configured bank
on both supported A1200 CPUs. A replay through the desktop's saved PAL A1200
profile with a 68EC020, 2 MiB Fast RAM and all three ADFs reached the v1.20 intro
by field 10,793 and the title fade with audio by field 12,299. The title palette
was still fading at field 14,500. A 22,000-field runner replay with repeated Fire
inputs remained on the title fade. The Kickstart 3.0 control with the same RAM
and media reached **Press Fire to Start** by field 5,750. The cause of the slower
Mini title sequence was the disabled 68EC020 instruction cache. Kickstart 3.0
entered the game with `CACR=$1` while the former Mini image left it at `$0`.
The rebuilt Mini ROM (`BAD3C2AD`) clears and enables the instruction cache in
its guest bootstrap after detecting a 68020 or 68EC020. On the same PAL A1200
profile and disk set, the rebuilt ROM reached **Press Fire to Start** by field
6,000. Port 2 Fire at field 6,501 opened the menu by field 6,750, and Fire at
field 7,501 selected **Start Game**. The first level showed the player and HUD
at field 11,250, with the timer advancing in subsequent captures.

## Display, interrupt and input edges

### 9 Fingers opening on PAL OCS

The demo opens the vertical window at line 46, then programs a new start
at line 71. Agnus must keep the window open through the first bitplane fetch
at line 70. The OCS DMA and rendering paths now retain their window state
between comparator matches at their respective raster and register-write
phases. ECS and AGA programmable vertical comparator timing remains open.

The original Disk 1 opening matched both row parities of all 111 WinUAE 6.0.3
captures covering CopperScreen fields 2199–2309, including 80 distinct moving
images. Both runs used Kickstart 1.3, a PAL 68000 A500 with 8371 Agnus and
8362 Denise, 512 KiB Chip RAM, 512 KiB Slow RAM and only DF0 fitted. Field
2296 went from 3,526 differing RGB pixels to zero in the common 708 × 284
raster. The noise visible in those fields is also present in WinUAE.

### Expiration cube VBL/blitter race

The 2026-12-06 replay reproduced a race in the demo. The foreground
tests the blitter busy bit before masking vertical blank (VERTB). The VBL
handler can run between those operations, launch another blit, and return
while that blit is active. The foreground then reprograms the blitter using
the result of its earlier poll.

The reproduction uses CopperScreen `3bf8edf` with Copper68k 1.5.28, a PAL
68000 A500 with 8371 Agnus and 8362 Denise, 512 KiB Chip RAM, 512 KiB Slow
RAM, and Kickstart 1.3. DF0 boots the unmodified
`Expiration (1994-04-16)(Mayhem).adf` with SHA-256
`89F2B8EBA8E6B1C3EBA8CF185106DE95903F5ED872D5C799FBAE0ADCCE8146FA`.
Run from the repository root with `$expirationRom` and `$expirationAdf`
set to the local ROM and extracted ADF paths.

```powershell
dotnet CopperMod.Amiga.Lightweight.Runner/bin/Release/net10.0/CopperMod.Amiga.Lightweight.Runner.dll `
  --rom $expirationRom --disk $expirationAdf --slow-ram-kib 512 `
  --floppy-timing-seed 0 8 --frames 5804 `
  --boot-probe artifacts/expiration/seed-8-release --boot-probe-interval 5804
```

Of DF0 timing seeds 8–39, 15 settled into 312-line non-interlaced fields
and 17 settled into 313-line fields. Every 312-line replay reproduced the
same overlap. The sweep stopped the 313-line runs after field-length
classification. Default floppy timing also reproduced the overlap at
beam field 5,797, three fields before the earlier trace window began.

The seed 8 trace records the following events in 312-line beam field 5,801.
Cycles are motherboard CPU cycles, and beam positions are line/CCK.

| Cycle | Beam | Event |
| ---: | --- | --- |
| 822,079,076 | 0/1 | VERTB latches and IPL3 asserts. |
| 822,079,094 | 0/10 | The foreground poll at `$036C44` reads `DMACONR=$03CF` with busy clear. |
| 822,079,138 | 0/32 | The CPU begins the level-3 vector fetch at `$6C` for handler `$035C04`. |
| 822,097,292 | 40/29 | The handler at `$035FDC` starts its final blit with `BLTSIZE=$2D14`. |
| 822,097,854 | 41/83 | After `RTE`, the foreground at `$036C4C` clears the VERTB enable with busy still set. |
| 822,097,872–822,098,206 | 41/92–42/32 | The foreground makes 16 blitter writes while busy, including `BLTADAT`, `BLTDPT`, and `BLTSIZE=$5001` at `$036C8C`. |

The cube loses its fill in runner capture 5,804. The stock Release and
observational trace builds produced byte-identical BMPs for that capture.
The one-shot retry was diagnostic only. At the affected `RTE`, a separate
diagnostic build cleared Z in the restored status word so the guest branch
at `$036C4A` repeated its own busy wait. That control restored the fill
in capture 5,804, changing 680 RGB pixels. The modified replay later
encountered a separate overlap at beam field 5,853. The control isolates
the cause of the first bad capture.

Local evidence is under `artifacts/expiration/`. The sweep results are in
`seed-sweep/results.csv`, the seed 8 trace is in
`seed-8-confirmed/race-trace.txt`, and the cropped visual comparison is in
`seed-8-visual/cube-race-comparison.png`.

### LWA-HOST-002 — Residual interlace instability

Host phosphor decay now stops at one expected field boundary when input pressure
delays presentation, retaining the Background-priority responsiveness repair.
Occasional interlace instability remains accepted as a non-blocking caveat; its
cause is unclassified. Capture a repeatable case distinguishing host cadence,
incorrect field sequencing and normal interlace flicker. Do not assume it is
unfixable or reopen the accepted live session as an exhaustive compatibility check.

### LWA-VIDEO-002 — Hires reload and mode transitions

Normal hires uses 4,2,3,1 fetch cadence, 40 words per plane, lowres scroll units
modulo eight, delayed register/data stages and eight-CCK DDF stop control. Scroll
reloads resolve per physical hires pixel; sprites advance at lowres rate.
Writes adjacent to reloads, resolution/BPU/scroll changes during terminal fetch,
modulo selection and broader cracktro correctness remain unverified. Close with
hardware-backed phase cases; coarse/single-cycle internal equality is not an oracle.

### LWA-VIDEO-005 — HAM transition edges

PAL OCS five/six-plane lores HAM, including interlaced fields, is implemented.
The output stage holds a playfield color, resets to COLOR00 outside the window
and overlays sprites without modifying that hold. Exact reset versus HBLANK/DIW,
off-window fetch/scroll, mid-line HAM toggles without direct-color pixels and
undocumented sprite priority/transparency need evidence. Low-plane/hires HAM,
BPU=7 and dual HAM now have bounded decoding and native probe coverage; see
[the evidence record](NONSTANDARD_OCS.md). Native artwork/menu success does not
verify these transitions, including held colour across resolution changes.

#### Narrow Lisa HAM

The supplied Roots 2.0 AGA disk stopped the native runner at field 22,402
on the PAL A1200 Kickstart 3.0 profile. Its Copper list wrote
`BPLCON0=$4A00` during the late effect, then restored `$6A00` before the
field-end capture. The four-plane interval keeps the HAM bit set.

With one to four active planes, Lisa applies the HAM6 decoder with both
unfetched control bits clear before the palette XOR. The five focused cases
cover direct selection, XOR-controlled modification, raw component data and
the held colour. The [WinUAE HAM decoder](https://github.com/tonioni/WinUAE/blob/ee784914c8d61bb503d137e358b22fcc4758a294/drawing.cpp#L4444)
supports the model. Five- and seven-plane HAM remain explicit limits.

The corrected replay reached the face morph, credits and end screen, then
continued through field 28,500 with nonzero PCM and no unsupported-mode stop.
All 135 shared state, raster and Chip RAM captures before field 22,402 matched
the baseline byte for byte.

### Highway 1930 car dropout under WHDLoad

With Kickstart and Workbench 2.04, PAL 8375 Agnus, OCS Denise, 2 MiB Chip
RAM and 8 MiB Fast RAM, [the Highway 1930 v1.00 slave](https://whdload.de/demos/Fraxion_Highway1930.html)
reaches the road scene using the original demo unpacked with `xfdDecrunch`.
The silver car is visible at field 4,895, loses nearly all 231 sampled car
pixels in each of fields 4,896–4,905, and is fully visible again at field
4,906. In the 401-field comparison window (4,700–5,100), the silver car
matches fewer than half of those pixels in 250 fields, on both the 68000
and 68010. The brown car retains at least 98.5% of its sampled pixels.
The original executable launched directly on the same 68010 profile
retains all 231 silver car samples throughout that window.

The original executable also retains visible flying-car pixels through
all 8,351 sampled starfield fields on the 68000 profile.

WinUAE 6.0.3 reproduces the road dropout using the same Kickstart 2.04 ROM,
staged Workbench 2.04, WHDLoad 20.1 build 7190, slave, unpacked data, PAL
68010 profile and memory sizes. CPU, memory and blitter cycle accuracy were
enabled. In the 401-capture WinUAE window, 253 captures lost more than
half of the silver car samples. A visible-car capture matches the
CopperScreen road crop exactly after translation. Absolute capture numbers
differ across the two host-directory boot paths.

The v1.00 slave replaces the road loop's wait at `$2E060` with its
`WaitRaster` routine, moving the update from raster 255 to just after
raster 303. The guest restores the background over the old car, then
redraws the car into the displayed bitplanes with the blitter. At the
first bad CopperScreen field (4,896), the silver car's background restore
completes at raster 45, CCK 29. The redraw starts at raster 218, CCK 2
(BLTSIZE instruction entry at `$2F326`) and completes by raster 282,
CCK 64. The display fetches most car rows before the redraw reaches
them. The differing car pixels occupy rasters 243–274. This explains
why the car can be present in a Chip RAM snapshot taken after the field.

Restoring only the original wait in guest RAM, with the other slave
patches active, fixes the measured symptom. WinUAE matches all 231 car
samples in every one of the 401 captures. CopperScreen's aligned field
4,896 completes the silver redraw by raster 211, CCK 100, ahead of the
car rows. The stock instruction probe reproduces the previous native
field pixel for pixel. The correction belongs in the WHDLoad slave's road
timing. Local comparison images, traces and probe source are under
`artifacts/highway1930-sprite/`.

A local patched v1.00 slave omits the two patch-list commands that replace
the road wait at offsets `$21060` and `$21066`. The list base, subsequent
code offsets, and remaining patches are preserved. The patched slave has
SHA-256 `F5D11F40723DA94A0122F05C234CE42E4DE72ACC74FF992550B0F240859DE418`.
Both cold replays loaded this installed file together with the same unpacked
demo used above, without an in-memory override. The silver car matched all
231 sampled pixels in each of 2,701 consecutive CopperScreen fields
(4,550–7,250) and all 832 WinUAE captures in two windows (4,550–5,170 and
7,060–7,270). These windows cover the previous dropout and the late road
scene on the matching PAL 68010 profiles. Replay measurements and a visual
comparison are retained as `installed-fix-replay.json` and
`installed-fix-both-emulators.png` in the same artifact directory.

### 1824 Overture closing screen

The supplied Alarm / Warlock ADF overwrites its own closing-screen setup
after the demo's depacker and AmigaDOS task stack share Chip RAM.
The comparison uses a PAL A500, 68000, 8372A Agnus, 8362 Denise, 1 MiB Chip
RAM, zero Slow and Fast RAM, Kickstart 1.3 rev 34.5, and read-only DF0.
CopperScreen uses Release source `0e272b8` with Copper68k 1.5.27. WinUAE
6.1.0 beta 26 uses cycle-exact CPU, memory, and blitter timing.

#### First difference

The depacker writes from the top of `$01F000–$06C2EB` down toward
`$01F000`. The AmigaDOS task stack sits inside that destination in both
original-image runs. During decompression its pointer is `$02F2FC` in
CopperScreen and `$034D04` in WinUAE.

In CopperScreen field 1,037, the depacker writes zero to `$02F2EA`. The
Kickstart task-switch routine at `$FC0F28` writes `$78BC` there in field
1,038 as part of saving CPU state. Later back-references copy those bytes
into music patterns and the length of sample 20. Both emulators decode the
same offset at the sample-length write, but the source byte is `$78` in
CopperScreen and zero in WinUAE. The resulting length is `$1478` words in
CopperScreen and `$1400` words in WinUAE.

The music player adds the sample lengths to locate subsequent samples. The
extra 240 bytes move its final sample initialization to `$046592`, where
`CLR.L (A2)` erases the displacement of the closing routine's `DBF` and the
opcode of the following `LEA`. WinUAE's player clears `$0464A2`. CopperScreen
renders the earlier scenes and plays audio while its closing snapshots are
black. WinUAE shows the ALARM closing screen.

#### Disk repair

The local ADF increases the executable's first Chip RAM allocation in
`HUNK_HEADER` by 320 KiB, from `$40005AA7` to `$40019AA7`. The
`HUNK_CODE` payload retains its original length. AmigaDOS defines the
allocation and the loaded payload as separate sizes.
[Amiga ROM Kernel Reference Manual, DOS §11.2.2](https://www.aminet.net/docs/misc/rkrm-dos.pdf#page=181)

The executable header resides in OFS data sector 884. Repairing the
sector checksum and the allocation longword changes four bytes in the ADF.
The original SHA-256 is
`6428A697C4F9DECA656CD09604D74C586FCC3092F443A99DF068B89FDD9ADEB8`.
The repaired SHA-256 is
`1995192924E9EE51ED9426E31B5AB7E63892BFC4C5C1333A9E19BA8657AFBE39`.

The repaired CopperScreen run places the depacker's task stack at
`$07F2FC`, beyond the unpacked image. Both replays produce the same bytes
throughout the music module at `$02B3C2–$0464A1`, including sample 20's
`$1400` length, and preserve the closing setup words `$FFF4 $41F9`.
The module SHA-256 in both captures is
`167A7528CD0D0920D5C961C0DF3ADAC4C5542074F58A960AF00A6EA32AC313F1`.

#### Replay verification

The original and repaired CopperScreen runs reached field 21,600 with audio.
The original was entirely black at fields 18,000 and 21,600. The repaired
run displayed the ALARM logo, animated background and text at both fields.
WinUAE showed the closing screen with the repaired ADF at fields 17,910
and 23,746. The screenshots use each emulator's output framing and sample
different animation phases.

The Release solution build succeeded. The isolated engine suite passed
1,748 tests and skipped seven optional tests. Local ADF images, the repair
script, traces, and captures are under `artifacts/1824-closing-20261205-221620/`.
Physical hardware behavior and the cause of the initial stack placement
difference remain unverified.

#### Task-stack placement follow-up

Both emulators report ExecBase at `$676`, `MaxLocMem = $100000` and the
same first Chip RAM memory header at `$8C2` with bounds
`[$8E8, $FE800)`. The first 572 traced allocator events agree on the
function, size or result, relevant address registers, caller and stack.

The first difference is the ordering between AmigaDOS process `$A880`
allocating startup data and the Initial CLI task `$1970` exiting through
`RemTask(NULL)` at `$FF4014`. Its `FreeEntry` releases 4,196 bytes at
`$970` and the 24-byte allocation list at `$958`. CopperScreen releases
them in field 296 after seven DOS allocations. The WinUAE access-watch run
logs five allocations before the same free operations. A separate WinUAE
single-stepping trace across allocator entries releases the blocks before
those allocations. The resulting free-list order propagates through
later DOS allocations. The large trace allocates the same `$16AA4` bytes
for the executable at `$178B8` in CopperScreen and `$1D2C0` in WinUAE.

With the original disk inserted at PAL field 200 after an empty-DF0
reset, the CopperScreen depacker uses stack `$E36C`, below its output.
Insertion at field 300 also places the stack below the output. Both
controls preserve sample 20's `$1400` length and the closing setup words.
Insertion at fields 100 and 137 reproduces the cold-mounted corruption.
The successful insertion uses the original ADF and stock engine.
The evidence identifies the startup-task ordering and its effect on the
demo. It leaves the hardware-level source of the phase difference open.

The allocator traces also show a phase shift before the first boot-block
read. The ROM beam-measurement routine at `$FCAF96` enters at raster 265 in
CopperScreen and raster 95 in the matched WinUAE probe. The second probe
returns the same value `$4` at raster 271 on both runs. The first boot-block
DMA start and stop were approximately 43,000 motherboard cycles later
in CopperScreen, with similar elapsed transfer times. The boot-block entry
at `$5C4C` has the same observed `D0`, `A0`, `A1`, `A6` and `A7` values
on both runs, 37,730 motherboard cycles apart.

The field-200 insertion cold replay completes 21,600 fields on the original
ADF. It displays the animated ALARM credits with audio at fields 19,800 and
21,600. The allocation, beam and insertion traces are under
`artifacts/1824-stack-20261205-224055/`.

#### Reset-phase follow-up

On the matched PAL 8372A configuration with 1 MiB of Chip RAM, WinUAE
6.1.0 beta 26 reported LOF clear during the initial Kickstart countdown.
CopperScreen started with LOF set and a 313-line field. Reset now starts
the 8372A ROM boot with LOF clear and a 312-line field. The reset tests
cover the 8371 and both 8372A memory layouts, including the first field
boundary and a guest write to `VPOSW`.

The two countdown traces have the same 18 CPU cycles per decrement.
In the matched reset trace, WinUAE's reported clock was already about
15,034 cycles ahead during the countdown, and both emulators clear 1 MiB
of Chip RAM within two cycles of each other. After the field correction,
the relative clock reading at the end of the Kickstart graphics timing
routine at `$FCB048` moves from 48,748 cycles apart to 1,186 cycles apart.
The source of the remaining startup offset has not been established.

With the original disk present at power-on, the corrected build still
places the AmigaDOS task stack inside the depacker output. Sample 20 ends
up with length `$14EF` instead of `$1400`, and the player's longword clear
now erases the palette move at `$46680` in the closing Copper list. Two
diagnostic runs with delayed CPU release also reproduce the guest stack
corruption. The 21,600-field Release replay with the original disk
present at power-on captures an entirely black closing frame with audio
at fields 18,000, 19,800 and 21,600.

At the first Kickstart `$FE9628` check of CIA-A port A, CopperScreen sees
`D2.B = $E0` and WinUAE sees `$E4`. Bit 2 is the active-low disk-change
signal. Clearing it on initial mount in a diagnostic build reproduces
WinUAE's `$E4`, moves entry to the boot block 26,114 cycles later and
preserves the sample length `$1400` and the palette move at `$46680`.
The depacker's task stack is still `$02F2FC` in that run. Commodore's
drive interface specifies a power-on disk-change indication until the
selected drive receives a step with a disk present. The production
build keeps that behavior. The traces and replays are under
`artifacts/1824-reset-20261205-231320/`.

#### Disk-change and spindle-phase follow-up

WinUAE restores from a common pre-boot save with only DF0's change flag
toggled. CopperScreen uses the corrected 8372A reset with either its
power-on change state or an initial-mount override in a diagnostic build.
Kickstart reads `$E0` for asserted `/CHNG` and pulses STEP at `$FE9678`
and `$FE967E`. Stepping clears the latch and leaves the head on cylinder
1, where the motor starts with CIA-B port value `$75`. With `/CHNG`
clear, the ROM skips those writes and starts on cylinder 0 with `$77`.
The subsequent track-zero seek takes one step in the asserted run and
two steps in the clear run. The later motor start leads to an earlier
first Paula arm and boot-block entry.

| Asserted minus clear, in CPU clocks | CopperScreen | WinUAE |
| --- | ---: | ---: |
| First motor-start instruction at `$FEA112` | +21,580 | +21,620 |
| First DMA arm instruction at `$FEA232` | −5,150 | −5,630 |
| Boot-block entry at `$5C4C` | −26,114 | −28,826 |

The first arm transfers the same length on cylinder 0. The native
asserted and reference clear captures at `$5C4C` contain the same 1,024
boot-block bytes. The raw track buffer starts at a different rotational
position. The first complete native sector is 7 with `/CHNG` asserted
and 8 with it clear. Swapping the raw buffers after DMA completion
advances the clear run's boot-block entry by 20,780 clocks and delays the
asserted run's entry by 17,058 clocks. The DMA completion cycles stay
fixed. The stock runs differ by 20,802 clocks from completion to entry.

A native parked-phase control brings the asserted first arm to within
three bit cells of the asserted reference and its boot-block entry to
within 404 CPU clocks. With both drives initially parked at cell zero,
the asserted boot-block entries are 218 clocks apart. WinUAE also uses
the task stack at `$02F2FC` in that run. The remaining interval
differences do not isolate a disk timing error that explains the ending.

In both emulators, the asserted change flag can cause the original demo
to overwrite its own closing-screen data. Changing only WinUAE's parked
position at the pre-boot save produces different cases on the original
image. Cell 0 produces sample length `$14EF` and erases `$046680`, like
the native cold run. Its reference continuation shows the same black
ending with the standard audio configuration. Cell 20,000 preserves
`$1400` and the palette move.
Cell 50,000 produces `$1479` and erases part of the closing setup at
`$046592`. At the original saved angle of 84,987, the sample becomes
`$1478` and an unused order entry at `$02B7CF` becomes `$5D`. The player
scans all 128 entries to calculate the sample-data start. That extra
entry advances the start by `$AC00`, so the last sample clear lands at
`$051192`. Setting the two already-unpacked bytes to the native values
immediately before WinUAE's player initialization makes the guest clear
`$046680` there as well. This isolates the guest write from the Copper's
subsequent interpretation of the list. Traces and controls are retained
under `artifacts/1824-chng-20261205-234152/`.

#### Repaired ADF cold boot with the reset fix

The December 6, 2026 Release replay used source `cb2f83a` with the
8372A reset fix, Kickstart 1.3 rev 34.5, and a PAL 68000 A500 with
8372A Agnus, 8362 Denise, 1 MiB Chip RAM, and zero Slow or Fast RAM.
The repaired ADF was already in DF0 at power-on and was mounted
read-only. The first captured field shows the ROM startup countdown
with DF0 mounted and the disk-change latch asserted.

The replay completed 21,600 fields. The ALARM closing credits were
visible with nonzero audio at fields 18,000, 19,800, and 21,600. All
three captures retain sample 20's `$1400` length and the closing setup
longword `$FFF441F9` at `$046592`. The runner used the same engine
binary as the desktop Release build. The replay configuration, log,
and screenshots are under `artifacts/1824-repaired-current-20261206-000423/`.

### Ability Demo Disk BOX scroller on ECS

WinUAE 6.0.3 and 6.1.0 beta 26 garble the top and bottom illustrated
member scrollers in BOX when ECS Agnus is enabled. The text scrollers
remain readable. A matched PAL 68000 control uses Kickstart 1.3, OCS
Denise, 512 KiB Chip RAM and 512 KiB Slow RAM. In that pair, changing
WinUAE's chipset from `ocs` to `ecs_agnus` introduces the corruption.
Full ECS in beta 26 also reproduces it with 1 MiB Chip RAM under
Kickstart 1.3 and on the A500+ profile under Kickstart 2.04.

CopperScreen `90d0864` renders the member scrollers clearly in the same
512 KiB Chip plus 512 KiB Slow RAM comparison. Its 1 MiB Chip runs with
8372A Agnus and either Denise model match all 36 sampled images after
accounting for the ECS capture width. Their captured PCM also matches.
The full ECS runs in both emulators can proceed to BAT with a left
click and exit to AmigaDOS with another left click. The initial
comparison is under `artifacts/ability-demo-disk-20261206-003232/`.

#### ECS data-fetch comparator correction

BOX's Copper list writes `DDFSTRT=$30`, `DDFSTOP=$D2` and
`BPL1MOD=BPL2MOD=$76` for both illustrated strips. OCS Agnus ignores
bit 1 of both DDF registers. It compares the stop at `$D0` and fetches
21 words per plane. ECS Agnus compares the stop at `$D2`, so the
terminal fetch unit falls one eight-clock group later and every plane
fetches 22 words. With the same modulo, the next row's pointer advances
162 bytes on ECS instead of the 160 bytes expected by the artwork.
WinUAE's DMA log confirms these counts and increments in both strips,
including rasters 42–43 and 274–275. The vAmigaTS DDF probes document
the comparator difference and include OCS and ECS hardware captures.
[vAmigaTS DDF hardware probes](https://github.com/dirkwhoffmann/vAmigaTS/tree/master/Agnus/DDF/DDF/dmaslots)

CopperScreen now keeps bit 1 in the ECS DDF comparators for both start
and stop, including low resolution. The new tests assert fetch timing
and pointer advancement for the 8371, 8372A and 8375. All three ECS
cases fail before the correction and pass afterwards. The corrected
8372A and A500+ replays reproduce the corrupted member strips in BOX.
All 36 sampled OCS fields match the baseline in image, PCM, Chip RAM
and cycle count. DMA traces, replay logs and captures are under
`artifacts/ability-box-trace-20261206-005636/`.

### LWA-VIDEO-006 — Sprite comparator and control edges

PAL OCS sprite control reload is eligible on the vertical-blank end raster.
Agnus uses a VSTART equality match to enable data DMA and a VSTOP equality
match to select the next control pair. Direct CPU and Copper writes compare
the old and new vertical positions and retain the active data latch until a
stop matches. Data DMA gate changes preserve the vertical comparisons while
suppressing RAM transfers. POS and CTL reach Denise individually through the
same input phase used by sprite data. Enabling DMA after the reload raster
leaves the missed slots elapsed. Enabling between a channel's two control
slots admits the remaining CTL transfer.

Interference's spacecraft panels and skull-scene border exercise this path
with Copper-programmed VSTART and a VSTOP below the current raster. On the
original PAL A500 floppy, the same-phase spacecraft trace matches WinUAE's
968 sprite transfers by raster, destination, address and value. The skull
scene restores a 256-raster strip. Separate boot probes qualify equal start
and stop, rewrites while active, starts already passed, and DMA gates spanning
a match. The partial reload trace matches all 69 transfers when the sprite
enable lands between the same two slots. The native probe uses a Copper
WAIT two CCKs later to match that enable point. The main replay reaches the
credits and returns to the boot intro. All eight sampled credits frames
match WinUAE pixel for pixel. The hidden scene enters and the same joystick
inputs move and turn the camera in both emulators.

The repeat on CopperScreen `5adff37` with Copper68k 1.5.19 ends
at the silent disk intro after 36,000 fields. The initial reference
profile kept an empty DF1 fitted because WinUAE's A500 quickstart
retained its drive type. The effective configuration in the saved
state reports two drives. Explicit `floppy1type=-1`, `floppy2type=-1`
and `floppy3type=-1` produce the intended single-drive reference.

The loader starts 132 DMA reads with identical track and request-length
sequences. With DF1 fitted, the reference probes the empty drive
after its second track-80 read, delaying the first track-82 read
by 52 fields. The level-three music handler starts at fields 4,809
and 4,811 on CopperScreen and WinUAE with one drive. Fitting an
empty DF1 moves those fields to 4,861 and 4,864. This accounts for
the earlier comparison's one-second offset. The remaining startup
alignment varies by a few fields.

The one-drive reference completes 36,000 fields and matches all
eight sampled credits images. Both runs return to the disk intro
with different animation phases at the final checkpoint. With
one drive fitted, the spacecraft capture matches all 968 sprite
transfers in each of two consecutive fields, and the skull capture
matches all 3,132 transfers. Both comparisons use the same two-field
offset as the music handler and include raster, register, address
and data.

The repeat after the idle floppy receive change (`4d1e8e2`) matches
the same 5,068 transfers, including horizontal slots after subtracting
three CCKs from the WinUAE debugger position. The spacecraft fields
7,989 and 7,990 pair with WinUAE fields 7,995 and 7,996. The skull
field 13,190 pairs with WinUAE field 13,196. Registers, addresses,
words and vertical positions agree in all three aligned fields.
The bounded trace and comparison are in
`artifacts/demo-accuracy/interference/main-4967be8-phase-audit/current-sprite-verification/`.

With the matched one-drive profile, the reference stereo RMS envelope
lags by 25.0 ms in 13 windows from fields 5,500 through 23,500.
The last window measures 33.3 ms. Normalized correlations range
from 0.968 to 1.000. These are envelope measurements at 8.33 ms
resolution. They leave the exact startup and sample phases open.

A diagnostic replay starts DF0 at the 73,628th cell measured in
the single-drive WinUAE savestate. CopperScreen then installs the
music handler at the same field as WinUAE and the reference audio
leads by 33.3 ms across all 14 sampled windows. The default drive
position gives the smaller envelope offset. Both comparisons show
a nearly constant soundtrack offset after loading.

A repeat on CopperScreen `2e71df0` measures 48 kHz stereo PCM through
field 24,760. In 13 of 14 one-second windows, the reference waveform
lags the default spindle run by 1,162–1,164 samples (24.21–24.25 ms).
It leads the 73,628-cell diagnostic run by 1,720–1,722 samples
(35.83–35.88 ms). The field-20,000 window correlates more weakly and
shifts by about 0.6 ms from each range. These PCM offsets use the
reference's field-4,700 recording callback as their time origin.

The cold one-drive bus traces agree on all 165 ordered Paula transfers
in the first playback field, comparing raster, channel, address and word
from lines 3 through 308. Both native runs begin with three discarded
zero-address reads on line 18. WinUAE shows the same three reads. The
first nonzero word is AUD0 data `D5DF` from `$00DCBE` on line 24.
Changing only the native parked position moves playback from field
4,897 to 4,900 and moves the last disk completion from field 4,039 to
4,041. WinUAE's first playback field is recorded by Lua callback 4,899.
The initial transfer sequence agrees while the cold-start phase remains
input-dependent. The exact remaining startup discrepancy is open.
The capture and comparison scripts are retained locally under
`artifacts/demo-accuracy/interference/current-2e71df0-waveform/`.

The last track-149 read requests 7,358 words at `$2064` in both
emulators. The WinUAE completion message reports `$59DC` before the
same-slot RAM write. Its DMA trace and RAM samples verify that the read
writes through `$59DC` and leaves `$59DE` at the previous track's
`912A`. Both native spindle starts also write through `$59DC` and
leave their previous word at `$59DE`. The final read writes 7,357
words in all three captures. WinUAE's penultimate read is a control in
which the completion message reports `$59DE` and the RAM write at
that address takes place in the logged slot. The traces expose
different final-word timing without an additional lost RAM transfer
in the last read. See
[WinUAE 6.0.3 DMA output ordering](https://github.com/tonioni/WinUAE/blob/857f48fcb09399d4d95527e29a2fdeaedb41f827/custom.cpp#L5194-L5207).

Aligned to the final read completion, WinUAE's saved clock and the
observed disk and DMACON raster positions put audio enable about
5.72 ms after the default native run's corresponding interval and
2.92 ms before the parked-position run's interval. Cold startup
therefore contributes most of the offsets observed in the PCM captures.
The remaining post-load interval differences are open.
The later Knin Peaks replay qualifies the OCS late-arrival case under
[LWA-DISK-002](#lwa-disk-002--final-word-length-and-completion-interrupt).
The disk traces, RAM probes and clock comparison are retained locally
under `artifacts/demo-accuracy/interference/current-9104c97-disk-tail/`.

On `799b343` with Copper68k 1.5.20, the one-drive main replay returns
to the silent disk intro at field 36,000. Eight credits images and
four other sampled main-route images match WinUAE at the same field.
The hidden input replay reaches the interactive scene and runs through
field 29,500 with audio active. Both runs complete without an
unsupported-feature stop. The final intro and later animated hidden
captures differ at the same field.

The indexed `LEA` development package also completes the one-drive
main and hidden replays on `4fd278e`. The main route returns to
the silent disk intro at field 36,000 with PC `$00165C`. It matches
12 of 14 sampled WinUAE images, including all eight credits samples.
The hidden route reaches field 29,500 with audio active at `$02228E`
and matches 15 of 118 same-field images against the original
WinUAE hidden-route reference with an empty DF1 fitted. The final
animation checkpoints still differ on both routes. The focused sprite and
interrupt-sampling diagnostics pass all 241 tests. See
`artifacts/demo-accuracy/interference/current-lea-4fd278e/`.

The `2aa402f` indexed-destination development package on CopperScreen
`ebb8f27` completes the main route through field 36,000 at the silent
disk intro with PC `$0016A4`. Twelve of fourteen WinUAE images match
at the same field, including all eight credits samples. The panel
image at field 8,000 and the final disk-intro image still differ.

The sprite trace on `c492e6f` with that package preserves all 270
shared image, audio and machine-state files from the plain run.
Against the complete single-drive reference traces, all 968
spacecraft transfers match at native fields 7,993 and 7,994
against reference fields 7,995 and 7,996. All 3,132 skull-border
transfers match at native field 13,194 against reference 13,196.
The comparison uses raster, slot, register, address and data, with
the reference debugger's three-CCK slot offset applied. The remaining
single-drive panel capture has only 580 transfers and was excluded.

The one-drive hidden route reaches field 29,500 with audio active
at `$02435E` and no unsupported features. It matches 20 of 118
same-field WinUAE captures, including field 19,000. Later animated
samples still differ.

The candidate waveform capture matches the main replay PC and cycle
at 100 shared checkpoints. The reference waveform lags native by
1,163–1,165 samples (24.229–24.271 ms) in all fourteen one-second
windows. Correlations range from 0.977 to 0.999. The matched native
control using published 1.5.22 installs the music handler at field
4,808 and starts nonzero audio at field 4,897, as does the candidate.
The first 4,998,740 stereo samples through field 5,200 are identical
byte for byte. The remaining WinUAE audio offset is still open.

Captures are in `artifacts/demo-accuracy/interference/candidate-2aa402f/`.

In the dense camera comparison, the first same-field difference
against the warped WinUAE capture occurs at field 19,026. All 17
reference images in that early window match a nearby native field.
Thirty of 31 later warped images match a nearby field. The one
exception at field 19,208 matches the unwarped reference exactly.

The native candidate matches all 93 distinct unwarped images three
fields earlier, including 35 scroll images, 37 earlier interactive
checkpoints and 21 dense ending images. The replay uses the existing
input control that holds the scripted right turn through field
20,326 and releases at field 20,327. The timing adjustment is in
the replay input. The three-field lead remains open.
The two native probes agree in CPU PC and cycle at all 43 shared
checkpoints before their input scripts diverge. See the
`hidden-dense-audit/` capture and comparison in the directory above.

The `12c16fc` Release build with the published Copper68k 1.5.22
package completes the same two input scripts through fields 36,000
and 29,500. All 264 framebuffer captures match the development
replay byte for byte. Main-route PC, cycle and PCM match at all 145
checkpoints. On the hidden route, the PC and cycle differ at field
22,750, where the published run is four CPU clocks later. One right
PCM sample differs by 47 units at field 23,250. The other 118 hidden
PCM captures and all hidden framebuffers match. Chip RAM differs at
three startup checkpoints on each route, and slow RAM also differs.

Against the one-drive WinUAE references, the published build matches
12 of 14 original main images, 35 of 144 unwarped main images and
20 of 118 hidden images at the same field. All eight credits samples
match. The final disk-intro image and the remaining reference timing
differences are open. The production solution builds with the local
copy of the locked CopperStart FileSystem Service package. The engine
diagnostics report 1,715 passed and seven optional skips. The 186 disk
tests pass. The logs and comparisons are under
`artifacts/demo-accuracy/interference/main-12c16fc-published/`.

Dense visual comparisons match the spacecraft and skull images at
native fields 7,993 and 13,191, 59 fields ahead of these WinUAE image
captures. With the original two-drive reference, hidden-route fields
19,000 and 20,000 match native fields 18,945 and 19,942. Within the
401-field searches around the reference
intro at field 36,000 and the hidden scene at field 29,500, the best
native images differ by 45,334 and 2,502 pixels respectively.

The original WinUAE hidden-route profile left an empty DF1 fitted
through quickstart. Its 54-field fade offset was measured against
a one-drive CopperScreen run. The corrected WinUAE configuration
explicitly disables DF1–DF3. A saved state confirms the fitted
drive count, and all 132 DMA starts and completions match the
retained one-drive WinUAE reference. The music and hidden
interrupt vectors appear 53 fields earlier than in the original
hidden-route reference, at fields 4,811 and 18,607.
The current native replay also installs the hidden vector at
field 18,607 and preserves all 595 checkpoint files from the
previous 29,500-field native run.

With one drive fitted in both emulators, the hidden route matches
30 of 118 same-field images, including 8 of 45 from the hidden
input onward. Field 19,000 now matches pixel for pixel. All 17
reference images sampled from fields 18,920 through 19,000 match
a native image within nine fields. At fields 18,950 and 19,000,
all 130 sampled Copper writes to COLOR00 and COLOR01 match by
raster, CCK, register and value. The 32 sprite control reads
also match by slot, address and value. Later animation already
differs at field 19,250, before the scripted joystick movement.
At field 29,500, 6,535 pixels differ in the compared area.
The reference and captures are under
`artifacts/demo-accuracy/interference/winuae-hidden-traversal-one-drive/`
and `artifacts/demo-accuracy/interference/current-lea-4fd278e/`.

The dense camera-entry capture finds the first same-field RGB difference
at field 19,028. All 17 early reference images and 30 of 31 later images
match a nearby native field. The indexed-LEA replay matches the ordered
`BLTSIZE` values and call sites in all 91 common complete render batches.
The local package with the JSR bus order correction matches all 92
reference batches. Its images generally advance by two fields, leaving
the camera phase difference open.

At `$022E0E` and `$0243AE`, the demo executes `CLR.W $42(A5)`.
The MC68000 reads BLTCON1 before clearing it. The OCS/ECS read strobe
uses the residue from the last chipset bus transfer as a write to
BLTCON1. CPU readback still follows the prior-DMA-slot or pull-up rule.
[Commodore documents the write-only register read side effect](https://www.ikod.se/wp-content/uploads/2020/08/Amiga_Hardware_Reference_Manual_1989.pdf#page=270).

An OCS boot-block fixture prefetches `$33FC` before reading BLTCON1.
WinUAE 6.0.3 traces the read-induced write of `$33FC`. The guest reads
`$FFFF` and the D-only blit writes `$AAAA` to both ascending destination
words. The register strobe and ascending area fill are now modeled.
The native fixture matches the readback and all three destination words
in the read case and both explicit direction controls. The byte-lane
fixtures use a B shift to distinguish the full `$3602` residue from
replicating `$02`. Both reference lanes use the full word. Fixture source,
reference logs and native captures are under
`artifacts/demo-accuracy/interference/current-lea-4fd278e/bltcon1-read-fixture/`.

With the same local JSR package, the correction reproduces the full
BLTCON1 write sequence in 31 of 93 complete camera batches. The earlier
path matches zero. All 123 densely sampled native images are identical
with the correction. The unmatched WinUAE field 19,208 differs from
the closest native image only in the 15 rows of the scrolling text.
Shifting that band by 48 output pixels yields an exact match across all
8,880 overlapping pixels. The scroll timing remains open.

A register and guest-memory trace on the same one-drive configuration
follows the scroll routine at `$02563E` and Copper list publication at
`$0216BE`. Both the pinned Copper68k 1.5.20 build and the local JSR build
match all 299 sampled scroll writes and 127 list publications in order
by address and value. The text offset, buffer selection, fill offset,
list queue and guest VERTB counters match in all 35 field samples after
aligning CopperScreen snapshots two field labels earlier.

The first hidden Copper list write at `$070000` already leads WinUAE by
about 425,500 CPU clocks on the calibrated reset clock. The camera
Copper handoff at `$024CBE` retains that lead and lands at raster 255,
CCK 19 in all three runs. An earlier diagnostic snapshot captures the
native install of the hidden interrupt vector in field 18,605 at
raster 285. The reference observer first sees the vector at its field
18,607 callback. These event and snapshot labels have different capture
phases. The reset-clock evidence places the offset before the camera
handoff. The traces and comparison scripts are under the same fixture
directory.

The paired WinUAE capture uses the original warp setting and a second
run that disables warp before the sample window. All 43 guest scroll
snapshots match between the reference runs. The warped run returns
only six distinct text images and reproduces all 14 older screenshots
in the window. The unwarped run returns 43 distinct text images. At a
fixed three-field alignment, both CopperScreen builds match all 35
compared full images from the unwarped run, including field 19,208.
The earlier irregular screenshot comparisons reflect frame reuse in the
warped reference. The three-field lead from reset remains open.

The build with CopperMod `0857bba` reproduces the warped comparison's
one unmatched nearby image at reference field 19,208. Against the
unwarped control, all 35 full images match three fields earlier,
including field 19,208 at native field 19,205. This confirms the
capture-phase result on the current development CPU. The comparisons
are in `artifacts/demo-accuracy/interference/croatia-ipl-main-5eac5d5-hidden-window/`.

The full unwarped hidden replay still differs by 9,173 pixels at field
29,500. Comparing native field 29,497 reduces that to 2,502 pixels.
Advancing the later scripted joystick and mouse events by three fields
produces the same native ending image. The continuous PCM capture
matches all 264 retained native audio checkpoints across the two
routes. With Copper68k 1.5.20, audio starts at native field 4,897 and
leads the WinUAE waveform by approximately 24.2 ms across all eleven
sampled hidden-route windows and thirteen of fourteen main-route windows.

All 21 dense ending samples from fields 29,488–29,508 retain the same
2,502 differing output pixels at the three-field alignment. No closer
image appears within four fields on either side of that alignment.
Disabling all WinUAE sprite output leaves the sixteen masked samples
pixel-identical to their unmasked controls. The four interleaved upper
bitplanes in chip RAM account for the entire difference. The snapshots
at WinUAE fields 29,486 and 29,510 and their three-field-earlier native
counterparts contain exactly 1,251 differing lores pixels in banks
`$06DBA0` and `$065170`, respectively. Doubling these masks reproduces the
exact output difference in all 21 image pairs. In the first affected
line blits, the guest passes different horizontal coordinates before
the destination write. The right-turn pulse reaches nine guest JOY1DAT
polls in WinUAE and eight in CopperScreen. Its final camera angle at
`$027C6C` is `$04FE` and `$0510`, respectively. The neutral controls end
at angle zero and never set the six watched terrain words. Delaying
only the native right release from field 20,325 to 20,327 supplies the
ninth poll and reaches `$04FE`. The replay matches all 38 shared fields
sampled every 250 fields from 20,250 to 29,500 and all 21 dense ending
fields at the three-field alignment, then terminates at field 29,508
without unsupported behavior. This is a replay input alignment. The
captures and comparison are under `bltcon1-read-fixture/`.

The same input control on CopperMod `0857bba` matches all 38 shared
checkpoints and all 21 dense ending images against the unwarped
reference, with the native images three fields earlier. The probe
continues to native field 29,508. The data are in
`artifacts/demo-accuracy/interference/croatia-ipl-main-5eac5d5-hidden-window/`.

A local package built from CopperMod `3867e7d` preserves the order of
986 of 991 writes sampled between the boot intro's mouse branch and
the following disk arm. The pinned and local JSR builds match 897 and
899 of their 996 writes respectively. All three native controls sample
the mouse press in the same native field, with 2,170 CPU clocks between
the first and last sample. The upstream build reaches the second disk
arm 142,100 clocks before the JSR build. Shifting the upstream input one
field earlier leaves that arm unchanged. Shifting it one field later
moves the arm two fields later and leaves a lead at the final disk read.

All three native builds read the same 132 tracks as WinUAE. Across the
builds, gaps between reads account for 375,130 to 516,280 clocks of the
lead. Transfers themselves account for 10,518 to 13,072 clocks. The
largest shorter gap in each build is the transition from track 81 to
track 80. The final disk completion leads WinUAE by 386,170 CPU clocks
on the pinned package and 533,104 on `3867e7d`. The loader interval
from that completion to the interrupt clear also runs 92,118 clocks
shorter on the pinned package and 51,112 shorter on `3867e7d`. The
replay traces, full PCM and comparisons are under the same fixture
directory. The final visual phase and the cold startup timing remain open.
Six reference seeds retain the first twelve track requests. The
track-81 completion to track-80 arm interval ranges from 750,756 to
754,830 CPU clocks in five runs. Those runs acknowledge three VERTB
and seven SOFT interrupts between the third and fourth drive-status
selections, as does the 729,580-clock native control. The original seed
runs 899,402 clocks and acknowledges four VERTB and six SOFT interrupts
in that interval. Comparing the original seed alone overstates the
usual track handoff difference. The captures and per-seed stages are in
`current-lea-4fd278e/track81-seed-sweep/`.

With the published Copper68k 1.5.20 package and one fitted drive, the
corrected main route returns to the silent intro at field 36,000. The
hidden route completes the scripted traversal through field 29,500 with
audio active. All 1,320 BMP, Chip RAM, slow RAM, PCM and JSON checkpoint
files match the pinned `4269d48` baseline. At the same numbered fields,
12 of 14 main images and 20 of 118 hidden images match WinUAE. The
Release solution builds cleanly, and 1,696 engine diagnostics pass with
seven optional skips.

The spacecraft and skull traces match all 968 and 3,132 transfers
respectively by raster, destination register, address and word. The
aligned native fields are 7,998 and 13,196 against WinUAE fields 8,052
and 13,250. WinUAE's debug hpos is three units above the native CCK
label on every matched transfer. All 270 shared output and state
files from the diagnostic run match the Release run. The 237 focused
sprite tests pass.

The default native soundtrack first produces PCM on field 4,898.
In thirteen of fourteen one-second windows, the WinUAE waveform is
200–203 samples later (4.17–4.23 ms) using the same recording origin
as above. The shorter windows around field 20,000 show a transient
waveform difference that is strongest on the left channel and also
appears in the prior native build after accounting for phase. The
matching lag returns to its earlier range after the passage.

The guest audio and DMA-control trace from fields 19,852 to 20,157
contains the same 6,213 writes in both emulators by register, word and
PC. The DMACON writes at `$03259C` and `$032192` are one field
earlier in Lightweight. They set graphics DMA enables and contain no
audio channel bits. All AUDx and ADKCON writes match by field and
order. The diagnostic PCM exactly matches the Release prefix.
The remaining differences in bus and sample timing are open. See
`artifacts/demo-accuracy/interference/main-799b343/` for the
reference and native comparisons.

The follow-up captured accepted Paula reads through the same passage.
Before the mismatch, all 555 reads in one aligned field match by
raster, channel, address and word. Around field 20,040, the matched
left-channel reads have different raster offsets on channels 0 and 3.
The first differing restart addresses reproduce in a short PAL OCS
boot fixture.

The last read of a DMA block now uses the current pointer and loads
AUDxLC for the next transfer. Paula reloads its length for the next
block. Previously, updating AUDxLC between those two reads could
change the address of the first read after the write. It could also
leave the wrong address for the discarded read when DMA next starts.
The one-word loop and the one-to-two-word loop each match all 23
captured WinUAE reads, including both reloads. The focused engine
test checks the old-word read, the pointer reload and the next word.
[Commodore audio state machine](https://amigadev.elowar.com/read/ADCD_2.1/Hardware_Manual_guide/node00F2.html)
[WinUAE cycle-exact pointer update](https://github.com/tonioni/WinUAE/blob/857f48fcb09399d4d95527e29a2fdeaedb41f827/custom.cpp#L11663-L11676).

The corrected Interference run completes 36,000 fields and preserves
all 145 baseline images. All 24,760 fields of PCM match the baseline
byte for byte. The corrected per-channel address sequences match
WinUAE from field 19,868 through 19,901. The first
remaining differences on all four channels appear at the next sample
retrigger, at field 19,902. The audible transient remains open.

At that retrigger, the guest writes `DMACON=$800F` at raster 18, CCK
160 in WinUAE and raster 27, CCK 154 in Lightweight. Both traces show
300 bitplane fetches across rasters 2–43 in each field from 19,900
through 19,903. The blitter transfers in that window alternate between
fields, with the two runs on opposite fields. Four consecutive batches
of 68, 46, 36 and 29 blits match in order by size, control words and
guest-programmed pointers. Lightweight starts each batch one field earlier.

The drawing routine also begins its raster-312 polling one field
earlier in Lightweight. The first observed poll is at raster 81 of
field 19,895 in Lightweight, and the first WinUAE poll is in field
19,896. The guest increments its fade counter after the raster wait in
those respective fields. The WinUAE custom-register watchpoint exposed
the read events and PC, while its reported read values were all zero.
Captures and comparisons are retained under
`artifacts/demo-accuracy/interference/retrigger-8e40c9d/`.

A longer trace follows three passes through the drawing scene.
It aligns 541 ordered writes by PC, address and value to the
vertical-blank callback pointer, fade state, and final area-blit start
of each drawing batch. Lightweight issues 538 of these writes one
field earlier and three setup writes two fields earlier. The first
matched write initializes the fade counter at PC `$032020` in fields
18,902 and 18,903 respectively. The earlier phase is already present
in scene setup.

The preceding transition matches by field, order, PC and value for
1,074 writes to the guest's vertical-blank counter and 67 writes to
its palette fade level. Both runs set the fade-complete flag at PC
`$0214F2` in field 18,789. During the ensuing decompression, the
backward copy at PC `$021874` writes bytes `01` and `00` to
`$036EAF` and `$036EAE` in field 18,876 in Lightweight and
18,877 in WinUAE. The trace bounds the first observed field shift
between the end of the fade and those writes. The CPU and bus
timing within that interval remains open. The traces and comparisons
are retained under
`artifacts/demo-accuracy/interference/scene-phase-effeb42/`.

The next comparison observes entry to the decompressor at PC
`$0217A8` in field 18,789 on both runs. All 38 sampled decompressed
bytes match by PC, address and value. The sampled writes at
`$04C000` match in field 18,811. At `$048000` the writes fall in
fields 18,821 and 18,822, and the observed field difference persists
through the final output bytes at `$032000`. The isolated Copper68k
1.5.20 core matches all 202 nominal cycle checks for the sampled
68000 instruction forms, including register-controlled shifts and
rotates, `DBRA`, and predecrement byte copies. Chip bus grants and
elapsed timing still require comparison under the scene's DMA load.
[MC68000 timing tables](https://www.nxp.com/docs/en/reference-manual/MC68000UM.pdf).

The first 157 CPU chip-bus transfer addresses after the fade flag
match in order, with WinUAE 9–11 CCK later. By the write to
`$04C003` in field 18,811, the gap has grown to 15,604 CCK, about
4.4 ms. At raster 141, both runs show 16 CCK between two
consecutive iterations of the predecrement byte copy, and the
WinUAE slot trace shows five active bitplanes. The discrepancy
accumulates during the decompression. Its hardware cause remains
open.

A standalone MC68000 fixture repeats 512 predecrement byte copies
with bitplane DMA off and with five low-resolution bitplanes. The
five-plane runs agree on all 3,200 bitplane fetch slots on the full
rasters covered by the copy. Copper68k 1.5.20 requests the first
source byte one CCK early, admitting a slot that the reference
misses. The shared CPU correction spends the two address-formation
clocks before the source read and keeps the required fallthrough
fetch before the predecrement destination write across dispatch
modes. The local development package matches WinUAE at all 503
captured copy writes with DMA off and all 496 captured writes with
five planes. Total elapsed times match at 6,183 and 7,515 CCK.
The correction is on the shared Copper68k main branch. CopperScreen
currently resolves its published 1.5.20 dependency.
[Copper68k source correction](https://github.com/ilehtoranta/CopperMod/commit/173c57b4ed0015b736715daf2cb3d26c770d199f).

The development replay reaches the silent disk intro after 36,000
fields. The eight sampled credits images match WinUAE, and 142 of
145 images match the previous CopperScreen replay. The correction
reduces the lead at the write to `$04C003` from 15,604 to 13,604
CCK. Scene setup still starts one field ahead. PCM is identical
to the previous replay from fields 19,860 through 20,140. The
field-19,902 transient remains open. All 538 CPU behavior tests and
1,674 engine diagnostic tests pass, with seven optional engine
tests skipped. The desktop solution restore still requires
`CopperStart.FileSystem.Service 0.5.0-dev.16`. The fixture, local
package and replay comparisons are under
`artifacts/demo-accuracy/interference/predecrement-dma-bb3fbf3/`.
The Hardwired retry with the same development package completes
42,000 fields at the silent ending. All 408 images, the field
log and the tracker match the retained run. The first attempt
stopped for disk space after capturing 144,769,024 bytes of PCM.
That entire captured prefix matches the baseline.

The word-source follow-up verifies the same two address-formation
clocks before `MOVE.W` predecrement reads. The byte-only candidate's
word-copy fixture ends 588 CCK early with five bitplanes. With the
word correction, all 250 observed writes match WinUAE without
bitplane DMA. In the five-plane run with a one-NOP start adjustment,
all 249 observed writes and the ending marker match by raster and
CCK. The start markers are two CCK apart. The five-plane shift
control matches all 160 sampled writes.
[Copper68k word-source correction](https://github.com/ilehtoranta/CopperMod/commit/4e0bae871c58dbe6b1434fbd699475089b986b08).

With both corrections, the last sampled decompression writes and
scene setup land on WinUAE's fields 18,885 and 18,903. The complete
36,000-field replay reaches the silent intro, and all eight sampled
credits images match WinUAE. Against the retained CopperScreen
baseline, 101 of 145 sampled images change. At one fixed 760-sample
alignment, the left and right waveform correlations at field 19,910
rise to 0.997 and 0.995. The previously observed transient is absent
in the aligned passage. A roughly 15.8 ms soundtrack delay remains.
The first nonzero DMA word still matches the cold WinUAE capture at
raster 24, CCK 14, with a 165-transfer match in its onset field.
The candidate enables DMA in field 4,899 after the last disk read
in field 4,040. Cold-start phase alignment remains open.

The cold-start register trace ties the soundtrack's field shift to
the loader's interrupt clear at PC `$C0040C`. WinUAE writes
`INTREQ=$7FFF` at raster 312, CCK 206 of field 4,809, 21 CCK
before the next field. The byte-only candidate clears at raster
311, CCK 31 of that field. With the word correction, the clear
falls at raster 14, CCK 31 of field 4,810, after VERTB has latched.
Both runs install the same level-three handler in field 4,810.
WinUAE handles the pending VERTB in that field, while the word
candidate handles its first VERTB in field 4,811. The guest's music
gate, first CIA timer start and first `DMACON=$800D` write then
land one field later.

The loader is still executing a decompression loop at the end
of field 4,809 with the word correction. Starting from the retained
73,628-cell parked-position sample moves the clear to field 4,811
and the first audio enable to field 4,900. A separate WinUAE cold
run changes only the seed from 1,795,535,325 to 1,795,535,326.
Its final disk completion moves from field 4,039 to 4,038, and
the loader clear, first handler and audio enable each move one
field earlier. The startup traces and slot comparisons are under
`artifacts/demo-accuracy/interference/cold-audio-4c0a674/`.

The development package passes 541 CPU behavior tests and 1,674
engine diagnostics, with seven optional tests skipped. The Hardwired
control completes 42,000 fields with all 408 images, the field log
and tracker identical to the baseline. Captures and local packages
are under `artifacts/demo-accuracy/interference/decrunch-word-d281d76/`.

The subsequent `4fd278e` replay with Copper68k
`1.5.21-dev.rampage-lea.2` repeats the late interrupt clear at
field 4,810, raster 36, CCK 73. The first VERTB acknowledgement is
in field 4,811, and the first audio DMA enable is in field 4,899.
Across fourteen one-second stereo comparisons through field 24,300,
CopperScreen audio trails by 759–761 samples at 48 kHz, about
15.8 ms. At the same fixed 760-sample alignment, the field-19,910
left and right correlations remain 0.997 and 0.994.

All 132 reads match the reference track order. The final track 149
read takes 144 clocks longer in CopperScreen. Of the 132 read
durations, 130 differ by at most one raster line. The elapsed time
from final disk completion to interrupt clear is 39,758 clocks
shorter in CopperScreen. The clear crosses the local VERTB latch
in the opposite order, which delays the first handler by a field
in the capture alignment.
The full PCM, register slots, disk pairs and comparison scripts
are under `artifacts/demo-accuracy/interference/current-lea-4fd278e/`.

The default first Kickstart disk arm runs 512 CPU clocks earlier
on the reset-clock comparison. The first arm after the input
script's opening click is 928 clocks later. The reference clock
conversion pairs the saved CYCS counters with a cycle-stamped
CIA-B motor write. The savestate logger and active beam logger
have a one-field offset. The final disk completion is 227,248
clocks earlier in the native run on that clock. The field-aligned
PCM measurement uses the recording callback as its time origin.

In the Interference control with disk change cleared before motor
start, the motor-to-arm interval is 3,773,012 CPU clocks, within 268 clocks
of the WinUAE cold run with the same change-latch state. The
native first arm remains in field 194 and is 4,948 clocks later
on the reset-clock comparison. Of those clocks, 4,680 are
already present at motor start. In the
default native replay, Kickstart takes an additional STEP before
motor start, as in the Made in Croatia boot comparison above.

The arm is unchanged when the native READY deadline moves by a
field in either direction or is moved past the arm itself.
The ROM tests disk change at `$FEA1E4` before the arm at
`$FEA22E`. The opening absolute-long LEA takes 12 clocks with
its opcode and first extension word already queued, in agreement with
[Motorola's M68000 User's Manual, Table 9-16](https://www.nxp.com/docs/en/reference-manual/MC68000UM.pdf#page=137).
The 18-clock interval on default startup includes the empty
queue's entry fetches. Preloading the two words before releasing
the CPU at the earlier Kickstart reference beam leaves the first disk arm
at the same clock as the unprimed control at that beam.
The boot traces, drive snapshots and native probes are retained
in the `boot-start-winuae`, `boot-ready-winuae` and
`boot-ready-native` directories of the same capture.

The largest start-to-start change in the matched read sequence
is between track 81 and the following track 80 read. From track 81
completion, the initial deselection, port selections and next arm
follow the same guest PC sequence in the three captures. The two
WinUAE seeds take 899,402 and 754,678 CPU clocks to arm track 80.
CopperScreen takes 729,580. Most of the spread falls between the
third and fourth status selections at `$FE961A`. Across all three
captures, the intervals from completion to initial deselection
span 36 clocks, and from final DMA preparation to arm span 26.
The guest's timing between polls and the accumulated start phase
across the reads remain open. The `a3479d9` replay with the same
development CPU package preserves the disk and loader register
traces through field 4,904. Compare `track81-handoff.csv` and
`cold-disk-reset-alignment.csv` in the same capture.

On CopperScreen `5eac5d5` the published 1.5.21 and development `0857bba`
CPU builds have identical measured handoff intervals. Both arm track 80
754,304 clocks after track 81 completes, within the retained WinUAE
seed range of 750,756–899,402 clocks. There are three VERTB and seven
SOFT clears between the third and fourth status selections, matching
five of the six WinUAE seeds. The preceding selection intervals still
differ. The paired traces are in
`artifacts/demo-accuracy/interference/croatia-ipl-main-5eac5d5/`.

The current startup replay matches both WinUAE seeds' 132 disk reads by
track and order. The final read completes 514,040 CPU clocks earlier
against seed 1,795,535,325 and 353,778 earlier against seed 1,795,535,326.
The sum of inter-read gaps accounts for 497,516 and 340,428 clocks of
those differences. Against the first seed, the loader clears INTREQ
44,286 clocks sooner after disk completion. The native level-three
vector is already in place before the next field, and VERTB is first
acknowledged at native field 4,809.

A pair for each seed disables WinUAE's random gap-bit skips while
preserving the parked spindle positions of 73,628 and 77,431 bits.
Matching those initial positions in CopperScreen does not close the
gap to either reference. The three final track handoffs retain the
same status-poll counts across both stock WinUAE seeds and CopperScreen.
Direct cycle counters confirm that the gap from track 151 completion
through track 150 DMA arm is 654,252 clocks in CopperScreen and
696,746–697,988 in WinUAE. The disk-interrupt acknowledgement is
284 clocks after completion in CopperScreen and 294 in both references.
All 23 CIA-A status reads at `FE9622` return `D4` in each run, and the
spacing of the CIA-B TOD reload writes matches. The first status poll
occurs 26,192–51,172 clocks earlier in CopperScreen. Several later poll
intervals also differ, while DMA preparation to arm spans only 74
clocks across the three runs. The source of the differing intervals
remains open. The reset-clock, spindle-control and handoff evidence is in
`artifacts/demo-accuracy/interference/croatia-ipl-main-5eac5d5/startup-4904/`.

Stack and instruction traces classify those 23 pin reads as 11 before
`CMD_READ`, 11 after `CMD_READ` and one disk-change timer check. Both
WinUAE seeds execute the same sequence of callers and commands. The
CIA-A timer B starts in the final DMA preparation. The interrupt-control
read follows the high-byte latch write by 7,580–7,600 clocks across
all three runs.

The first command's instruction streams diverge in Kickstart's scan of
the raw track. Every complete captured sector on track 151 decodes to
the same 512 ADF bytes in all three runs. The first complete sector
starts 3,835 bits into CopperScreen's buffer, compared with 8,350 and
7,971 bits in the references. The DMA starts at different rotational
positions. Ordinary sector spacing is 8,704 bits in all three buffers.
The spacing across the sector 10-to-0 gap is 14,304 bits in CopperScreen
and 14,301 in both WinUAE samples.

Replacing just the captured DMA buffer at scanner entry in a diagnostic
CopperScreen run leaves the earlier execution identical. Its own buffer
reproduces the baseline exactly. The two WinUAE buffers raise scanner
time from 26,974 to 45,976 and 44,778 clocks. Those totals are within 48
and 18 clocks of the corresponding WinUAE scans. The first poll moves
later by 41,680 and 40,370 clocks, while the next physical DMA arm moves
later by 25,200 and 23,610. This measures the effect of rotational data
alignment at one handoff. The cause of the earlier spindle-phase
divergence and the remaining startup offset are open. Reports are in
`artifacts/demo-accuracy/interference/croatia-ipl-main-5eac5d5/startup-4904/poll-context/`.

With gap-bit skips disabled and the same parked bit, restoring WinUAE
with the power-on disk-change latch asserted brings its first DMA arm
within three and five bit cells of CopperScreen for the two seeds. The
first MOTOR-to-arm intervals differ by 8 and 38 CPU clocks. The motor
then runs for 142,750 and 284,850 more clocks in WinUAE before the
opening-screen restart. The stopped snapshots confirm that WinUAE
parks 9,621 and 19,772 cells ahead. Integrating the two measured run
times at their respective spindle rates predicts the observed second
DMA phase to within five cells. When the second WinUAE seed receives
fire two fields earlier, its motor stop and restart move 284,200
CPU clocks earlier and its second arm moves back 20,300 bit cells.

Restoring only the observed parked bit during CopperScreen's stopped
interval puts the second arm within 22 and 21 cells of those WinUAE
runs. Both diagnostic replays first output audio in field 4,897,
matching the recorded reference field, while the final read still
finishes 259,718 and 145,750 clocks earlier relative to the second arm.
Moving the diagnostic starting angle another 21 or 20 cells to match
the arm within one cell changes the subsequent path again. The first
seed starts audio two fields earlier with that control. The comparison
isolates the effect of elapsed motor time on the earliest large phase
difference. In the closer one-cell control for seed 1,795,535,326,
the first 11 arms from the aligned read stay within 5,640 CPU clocks
of WinUAE.
The track 149-to-80 handoff between reads 17 and 18 increases the lead
by another 114,960 clocks. Both engines make seven status selections
and 34 cylinder steps in the handoff. The first STEP-to-arm interval
is 1,075,242 clocks in CopperScreen and 1,075,244 in WinUAE. The timing
difference is already present at the final status selection. See
`artifacts/demo-accuracy/interference/croatia-ipl-main-5eac5d5/startup-4904/matched-power-on/`.

For seed 1,795,535,326, the reference audio run reproduces the asserted
restore's 132 reads, motor transitions and first audio-DMA field. Its
WAV capture ends without finalizing the header. The retained payload has
3,657,717 complete stereo frames. The parked-position control leads
that reference by 70 samples (1.458 ms at 48 kHz) in all nine sampled
one-second windows through field 8,300. The comparison uses the
field-4,700 recording callback as its time origin. It narrows the
cold-start audio lead and detects no accumulating PCM drift within
those windows.

In the track 149-to-80 handoff from the one-cell control, the sixth
status check is the periodic disk-change timer and the seventh is a
new `CMD_READ`. Those checks are separated by 690,330 CPU clocks in
CopperScreen and 833,030 in WinUAE. Of the 142,700-clock difference,
142,482 are already present when Exec dispatches the file system task.
The new trackdisk status read follows that dispatch by 51,226 and
51,444 clocks, respectively.

Kickstart decreases the pending input-device timer by 20,000 µs per
vertical blank in both traces. The request starts this interval one
tick further along in CopperScreen. A diagnostic adds the missing tick
to the pending request. It moves the input-device wake by one field
while preserving the file system dispatch and first trackdisk status
read at their original clocks. The later physical DMA arm moves by
462 clocks in this control.

The Initial CLI is executing the demo's `WaitTOF` graphics loop.
All 64 observed comparisons at `$00B31A` and `$00B33C` match in
register and operand values and in field number after restoring the
150-field origin. Both exit at D7 `$110` in field 2,040. When counted
from the periodic disk check, the WinUAE interval includes the D7
`$107` iteration and CopperScreen's begins at `$10A`. The longer
interval measures where the disk check falls within the same graphics
sequence. Captures and the timer control are in
`artifacts/demo-accuracy/interference/croatia-ipl-main-5eac5d5/startup-4904/matched-power-on/early-wake/`.

The Hardwired control for the Paula pointer change completes 42,000
fields and matches all 408 baseline images, the field trackers and PCM.
The Release runner builds.
The engine diagnostics report 1,674 passed and seven optional native
tests skipped. All 186 CopperDisk tests pass. Solution restore still
requires CopperStart.FileSystem.Service 0.5.0-dev.16, which the
configured sources did not provide.
The traces, fixture generators and validation logs are retained under
`artifacts/demo-accuracy/interference/paula-slots-dc7d197/`.

The reference configuration uses WinUAE 6.0.3, PAL OCS, a 68000,
Kickstart 1.3, 512 KiB Chip RAM and 512 KiB Slow RAM. The comparator behavior
also follows Commodore's [sprite DMA description](https://www.amigascene.nl/AmigaDevDocs/Hardware_Manual/Hardware_Manual_guide/node00C8.html).
The exact phases when Copper or another DMA owner overlaps a sprite slot
still need physical measurements.

The paired PAL OCS runs before and after the SKIP wrap correction
use the same local Copper68k development package and the retained
input scripts. The main route returns to the silent intro at field
36,000. The hidden route reaches field 29,500 with audio active.
Both routes preserve their replay fingerprints and all 230 sampled
framebuffer, PCM, RAM and state files. The paired captures are under
`artifacts/demo-accuracy/interference/post-skip-ocs/`.

After the Copper SKIP wrap correction, a separate Interference replay
uses PAL with 8372A Agnus, OCS Denise, 1 MiB Chip RAM and no Slow RAM.
The ADF hash is
`4F4D36CA0F363AA5DECD6C3DD52DC70BFED102462CD73155ED24E05CA30FEA3E`.
The original boot intro waits for the left mouse button. With a press
at field 2,101, the main demo installs its level-three handler at field
5,406 in CopperScreen and 5,466 in WinUAE. WinUAE resets at field
24,960. CopperScreen is back in the silent boot intro by field 25,500
and completes the 42,000-field capture with the published Copper68k
1.5.24 package.

The WinUAE scene at field 7,500 matches a nearby native scene at
7,437 across all rows except the last sampled row. CopperScreen
renders that row black and WinUAE renders a dark purple border.
The earlier credits image shows the same row difference with a blue
reference border. The same-field image at 19,500 matches exactly.
The remaining field and border timing require separate verification.
The captures are under `artifacts/demo-accuracy/interference/initial-pal/`.

On `6503552` with published Copper68k 1.5.24, the main route reaches
the silent disk intro at field 36,000 and the hidden route reaches
field 29,500 with audio active. Neither replay reports an unsupported
feature. At the same field labels, 5 of 24 main-route images and 2 of
20 hidden-route images match the unwarped WinUAE captures.

At the final main-route checkpoint, the 786 white Sanity logo pixels
match WinUAE at the same locations. The viewport differs at 46,810
pixels. Among 45 retained reference intro images, the closest to the
native terminal image is field 35,500, with 3,766 different pixels.
The animation phase remains open. See
`artifacts/demo-accuracy/interference/main-6503552-requalification/`.

The current engine also runs the main route through field 6,000 with
the archived development package `1.5.25-dev.move-ipl.1`. It matches
all 25 sampled framebuffer, PCM, RAM and state files from the current
published-package run. Both differ from the earlier archived output at
field 1,500, before the first scripted input.

With that same CPU package, builds immediately before and at
`763393e` isolate the opening change to the OCS and ECS blitter
interrupt visibility correction. The first sampled difference is
at field 250. At field 1,500 the earlier engine matches all five
archived files and the corrected engine matches all five current
files. The paired captures are under `blitter-irq-transition/` in
the same evidence directory.

Field-by-field captures place the first CPU difference at field 205,
the first RAM difference at field 207 and the first framebuffer
difference at field 211. The paired bus traces match 5,481 CPU
transfers before the first difference. Kickstart is stopped at
`$FC0F90` while a sector-decode blit drains. Both native runs mark
completion at raster 291 CCK 180. With the blitter visibility fix,
IPL rises four CCK later, matching WinUAE's completion-to-pin interval.
CopperScreen then writes the low return PC four CCK after IPL, and
WinUAE takes eight CCK. Both save `$FC0F94`.

A Copper-driven PAL OCS probe compares eight stopped-CPU wakeups on
both the MC68000 and MC68010. All stacked return PCs match. WinUAE
starts the exception five CCK after IPL and writes the first stack
word four CCK later. CopperScreen accepts IPL immediately and reaches
the stack write four CCK after the pin changes. Its STOP also fetches
the successor before waiting. The WinUAE bus trace stops after the
status word. The wake-up sampling and the successor fetch are tracked
in `blitter-irq-transition/stop-wake/` under the same evidence directory.
[WinUAE cycle-exact STOP](https://github.com/tonioni/WinUAE/blob/6030/cpuemu_13.cpp#L123266-L123285)

The STOP correction consumes the status word without fetching the
successor and samples IPL on the four-clock phase established by
STOP. A later poll retains the level it sampled through the rest of
that polling interval before starting the exception. The local
`1.5.25-dev.stop-wake.2` package matches the first stack-write
slot in all sixteen held-interrupt cases. A short Copper interrupt
pulse also wakes both CPUs and stacks the same PC at the reference
slot. The earlier prototype rechecked IPL at entry and missed that
pulse. In Interference's actual opening, the revised package removes
both successor fetches and matches WinUAE's eight-CCK interval from
the blitter's IPL assertion to the first stack write.
[Copper68k STOP correction](https://github.com/ilehtoranta/CopperMod/commit/833aa13fc4fa5fa0220f77659cb48970e7106038)

The Release solution build succeeds with the local package. All 713
focused CPU tests and 1,724 engine diagnostic tests pass. Seven
optional engine tests were skipped. The extended Made in Croatia
longword-write probe still matches all 17 reference return PCs on
both CPU profiles. The full MC68010 replay reaches the silent loop at
field 34,000 and matches both title cards and all fourteen sampled
ending images. CopperScreen's published package pin is 1.5.24.

The main route returns to the silent disk intro at field 36,000 and
its hidden route reaches field 29,500 with audio active. Neither
reports an unsupported feature. The same-field WinUAE image matches
hold at 5 of 24 on the main route and 2 of 20 on the hidden route.
All 786 white Sanity logo pixels match at the final main-route
checkpoint. The full viewport differs by 64,356 pixels there, up
from 46,810 with the pinned package. The closest of 45 sampled
WinUAE intro images is still field 35,500. Its difference grows from
3,766 to 24,120 pixels. The background animation and continuous audio
alignment still require phase-aligned verification. The final replay
and comparison files are in `blitter-irq-transition/stop-wake/v2/`.

The `1.5.25-dev.movea-ipl.1` control also returns to the silent disk
intro at field 36,000 on the same engine and input script. This
package predates the STOP correction. The final viewport differs
from the same WinUAE field by 64,398 pixels with that package and
64,356 with STOP. The closest of the 45 retained WinUAE intro images
is field 35,500 in both comparisons, with 24,184 and 24,120 different
pixels respectively. Most of the increase over the published 1.5.24
comparison is already present in the earlier CPU package. All three
runs agree on the 786 white logo pixels. See
`blitter-irq-transition/stop-wake/movea-only-route-control/`.

A CPX Kickstart 3.1 replay exposed a same-cycle collision between a pending
sprite DMA DATAA input and a Copper sprite-register output. The engine now
retires the existing Denise input after the current pixel step and before the
new bus output, preserving both values. A focused DMA/Copper test covers the
two successive inputs; this does not qualify the remaining physical sprite
comparator or stolen-slot edges.

The [Superfrog character follow-up](SUPERFROG_CHARACTER_2026-10-20.md) resolves
the earlier visibility uncertainty. CPU/Copper POS/CTL writes now update
Agnus's vertical controls and reprogram an exhausted channel, while preserving
the mandatory field reload and a pending control pair. The character is
visible during movement, jumping/landing, life loss and checkpoint respawn
under both CopperStart and Kickstart 1.3. Five new cases are included in the
1250-pass engine suite; seven optional native skips remain unavailable.
All 670 final normal/scalar capture files match. This repairs direct-position
DMA programming, not all manual-data or physical comparator/slot edges.

The [Worms DMA follow-up](WORMS_SPRITE_DMA_2026-10-22.md) corrects the fixed
sprite and audio slot phase against HRM Figure 6-9 and removes a conservative
DDF/channel cap in favor of actual physical slot ownership. Worms' stale
sprite-6 data/stop words caused the reported blue bars; the audio correction
also preserves Superfrog's character rendering. Five discriminating new cases
are included in the 1255-pass engine suite, with seven optional native skips
still unavailable. This bounds ordinary audio/sprite/early-DDF interaction;
the comparator, partial-control and undocumented edges above remain open.

### LWA-VIDEO-008 — Dual-playfield verification boundary

Ordinary OCS lores/hires dual playfield is implemented, including interlaced fields,
independent scrolling and sprite masking by both opaque playfields. Priority codes
0–4 follow the Commodore HRM; codes 5–7 and dual HAM now have bounded decoding
and native probe coverage in [NONSTANDARD_OCS.md](NONSTANDARD_OCS.md).
Regression tests preserve existing effective-register and shifter phases without
claiming new physical timing proof. A 3,600-field native Shadow of the Beast PNA
crackintro replay exercises BPLCON0=$4600, separate modulo values and audio. It is
intro coverage, not gameplay or game-completion acceptance. See the
[implementation contract](ARCHITECTURE.md#dual-playfield-output).

### LWA-CIA-001 — TOD pulse qualification

CIA-B follows HSYNC and CIA-A follows VSYNC on the fixed PAL A500 path.
HSYNC ends within each raster line. VSYNC ends on line 5 with a half-line
offset in a long field. The model qualifies both edges on the canonical
CPU-cycle clock, updates the counter, then latches a matching alarm four
E clocks later. Paula-to-CPU visibility retains its eight CPU clocks.
The fixed PAL timing is calibrated from guest observations. The exact
pin-to-counter and counter-to-ICR delays remain open. Programmable sync,
NTSC, external sync and AGA use their existing paths.

The [vAmigaTS CIA-A test](https://github.com/dirkwhoffmann/vAmigaTS/tree/119af0adc097a93ce5b6d3bfd30f72efd44f0fa8/CIA/TOD/tod/todpulse1a)
and [CIA-B test](https://github.com/dirkwhoffmann/vAmigaTS/tree/119af0adc097a93ce5b6d3bfd30f72efd44f0fa8/CIA/TOD/tod/todpulse1b)
encode VHPOSR in Copper color bars after polling the first increment.
In the physical PAL A500 ECS images, the CIA-A vertical byte is
`$05` and the CIA-B horizontal high nibble is `$6`. Before the timing
change, CopperScreen with 8372A Agnus and 8373 Denise gave `$0015`
and `$1115` respectively.
[Commodore's TOD description](https://www.amigascene.nl/AmigaDevDocs/Hardware_Manual/Hardware_Manual_guide/node013C.html)
specifies the rising edge, and the
[A500 schematic](https://amiga.net.au/files/Tech_Amiga/Commodore_A500_System_Schematics.pdf#page=22)
shows the sync connection to TICK. The [vAmigaTS timing suite](https://github.com/dirkwhoffmann/vAmigaTS/tree/119af0adc097a93ce5b6d3bfd30f72efd44f0fa8/CIA/TOD/todtim)
adds averaged horizontal reads and separate alarm handlers. The measured
values are guest VHPOSR reads, which include polling or exception latency.

| Fixture | Physical PAL A500 ECS | Previous CopperScreen | Fixed PAL timing |
|---|---:|---:|---:|
| `todcntA1` | `$05CF` | `$001D` | `$05D2` |
| `todcntB1` | `$0571` | `$051E` | `$0574` |
| `todirqA1` | `$0658` | `$037F` | `$0659` |
| `todirqB1` | `$0669` | `$0571` | `$0669` |
| `toddelay1`, `toddelay2`, `toddelay3` | `$0303` | `$0304` | `$0303` |

The three `toddelay` fixtures record pairs of CIA-B counter reads at
different fixed beam positions. The previous PAL OCS boot fixture also
brackets the change on both engines. CopperScreen and WinUAE both see
CIA-A around raster 5–6 and CIA-B within a line with the first timing
trial. The separated counter and alarm stages improve agreement with
the physical A500 guest tests. The captures and photo decoder are under
`tod-edge/vamigats-physical/` in the Interference audit.

With the staged timing, the native Interference main and hidden replays
complete 36,000 and 29,500 fields respectively. The main path returns to
the silent disk intro and the hidden path retains its active score. Both
final framebuffers, chip-RAM snapshots and captured registers match their
prior native endings byte for byte. The full-run output fingerprints differ.
See `staged-current-main/` and `staged-current-hidden/` in the Interference
audit. The post-reset startup phase remains a separate open issue.

### LWA-CIA-002 — TOD comparator, writes and reset

The model has a binary 24-bit counter and separate write-only alarm. High-byte
read latches until low-byte read; high-byte counter write stops, low-byte write
starts, and middle-byte write preserves running state. Alarm writes do not change
running state. Reset stops/clears; comparison occurs on an accepted pulse.
The [vAmigaTS CIA-B probes](https://github.com/dirkwhoffmann/vAmigaTS/tree/119af0adc097a93ce5b6d3bfd30f72efd44f0fa8/CIA/TOD/tod)
and their PAL A500 ECS captures show an alarm when the low 12 bits wrap to zero
and the alarm matches the previous high 12 bits. For example, an alarm of
`$000000` matches the carry from `$000FFF` to `$001000`. The counter reads
`$001000` after the pulse. The A500 CIA-B path now recognizes both the transient
and settled comparisons at the existing alarm phase. The four probes reproduce
the hardware's observed alarm outcomes in the emulator.

In Planet Rocklobster, the rollover queues Paula EXT during Kickstart. When the
demo enables that interrupt at `$C06A20`, the first music tick runs at beam
62:189, matching the WinUAE 6.0.3 capture. The 30,000-field replay with
Copper68k 1.5.29 matches all 120 standard and all 68 Fractal captures. The exact
polygon count moves from 371/381 to 370/381. Reference field 14,038 resolves and
13,975 and 13,980 differ. The two large polygon differences at 13,883 and
13,887 remain.

Write-trigger comparison, other revisions, power-on behavior and writes during
latched reads remain unverified.

### LWA-CIA-003 — Held interrupt synchronization

The lost held-IRQ/music defect is repaired: each CIA retains its asserted line
until ICR read/reset, and Paula acknowledgement cannot lose a still-held request.
Recording and rebuilt live music/sound effects were accepted. Sub-CCK synchronization,
transient INTREQR and IPL around acknowledgement remain unverified. Retain the
held-source regressions; use physical phase evidence to refine propagation.

### LWA-CIA-004 — E-clock timer startup and request publication

A PAL A500 probe measures the interval from the control-register start strobe
to ICR publication on both timers of both CIAs. WinUAE 6.1 beta 23 reports
five, eight and twelve E-clocks for force-load starts with latches 1, 4 and 8.
A start with latch 4 and no force-load takes seven E-clocks. One-shot and
continuous force-load starts with latch 4 agree. The trace records ICR
publication before Paula exposes the external interrupt request.
[Timer start probe](../../scripts/generate-cia-timer-start-probe.ps1)

The counter now fills the E-clock pipeline when a control write starts a
stopped timer. A simultaneous force-load postpones the first decrement by
another E-clock. Timer underflows publish ICR on the following E-clock.
Paula latches the timed CIA request on the following CCK and retains it
when the guest reads ICR in the intervening phase. Timer counting still
advances arithmetically between observable boundaries.

The high-byte auto-start probe also takes eight E-clocks with latch 4 in
WinUAE. Applying the same cold-start delay to that path on CopperScreen
reproduces a Kickstart disk startup failure in RoboCop 3. Native traces
first diverge in a CIA-A timer high-byte read at field 109. High-byte
auto-start, live force-load, external timer input and their physical
propagation still need phase-level qualification.

### OCS CIA E-clock phase at reset

The PAL 8371 A500's first raster-1 refresh relative to reset release and
E remains unmeasured. The Tracktro traces account for the emulator phase
difference through the first refresh and Kickstart's external-sync hold.
[Reset and CIA phase measurements and sources](OCS_CIA_E_CLOCK_PHASE.md)

### LWA-INPUT-001 — Keyboard startup and recovery

Digital cold synchronization, FD/held-key/FE startup, F9 retransmission, physical
key state, Caps Lock, overflow and A500 reset-chord handling are implemented.
A timeout now recovers instead of parking unsupported. The independently powered
keyboard survives CPU RESET. Native ROM boot/reset and the exact model boundaries
are recorded in [KEYBOARD_CIA.md](KEYBOARD_CIA.md). MCU scanning/debounce, self-test
failure and electrical reset-pulse duration remain unverified/unmodeled.

### LWA-INPUT-002 — Keyboard and CIA serial pins

The 142-cycle keyboard phases and eight-cycle CIA/Paula IRQ model remain. General
CIA serial output, holding buffer, CNT input/gated timers, PB6/PB7 outputs and
FLAG/PC digital interfaces now have focused tests. These are specification/model
checks, not measured pin propagation. The existing timer load/underflow pipeline,
ICR/sub-CCK synchronization and board electrical phases remain open; isolate the
first differing phase before changing execution. See [KEYBOARD_CIA.md](KEYBOARD_CIA.md).

### LWA-INPUT-003 — Controller pins and analog behavior

SubmitInput applies relative mouse counters at the current cycle with 8-bit wrap;
joystick uses JOYDAT XOR encoding and stored digital fire/POTGOR levels. JOYTEST
preserves the low two counter bits; modeled low outputs/buttons pull lines low.
Ideal paddle charge-time counters and light-pen capture now have explicit owner-thread
APIs and focused tests (LWA-INPUT-005). Electrical quadrature/sampling, mixed pin
changes, physical RC/comparator timing, adapters and reset details remain unverified
or missing. Host paddle/light-pen mapping is still absent. Add required behavior with
explicit host-event/pin/counter evidence, without per-cycle polling or generic events.

The [controller-port boot probe](CHALLENGING_GAMES.md#robocop-3) matches
WinUAE 6.1 beta 24 on the two driven PA7 rising edges and the unplugged
control. A rising PRA latch write with PA7 configured as input changes
WinUAE's JOY1DAT bit 8 and leaves CopperScreen's bit steady. Confirm the
input-mode response and transition timing on a physical dongle.

### TLC Lotus II crack intro replay

The bootable repack of the Two Live Crew intro runs on CopperScreen
`1667da7` with Copper68k 1.5.19 and on WinUAE 6.0.3. Both runs use
Kickstart 1.3, a PAL OCS 68000, 512 KiB Chip RAM, 512 KiB Slow RAM
and one floppy drive. The repack and the archived intro executable
retain their recorded hashes.

The guest scroll index traverses all 1,184 positions, advancing every
eight fields. Both engines complete the 9,472-field loop. WinUAE's
observer first records scroll index 1 at field 532 and CopperScreen
first records it at field 533. All 83 consecutive visible rasters
from fields 960 through 1,042 match pixel for pixel once reference
warp is disabled for the capture. Those rasters include all 18 sampled
logo poses. This replay exercises the earlier OCS DDF phase and
blitter destination tail corrections on the original intro code.

Both runs accept a mouse press after the scroll wraps and return to
the AmigaDOS 1.3 prompt by field 11,500. The prompt matches all 201,072
compared pixels. Native PCM varies throughout the full scroll loop
and settles to a constant value after the exit. Reference waveform
alignment remains open because the reference PCM capture produced no
WAV file. Local evidence is under
`artifacts/demo-accuracy/tlc-lotus2/current-1667da7/`.

### Hotbleeps and Eye Qlazer masked Copper WAIT replays

Both titles complete 2,200 sampled fields on CopperScreen `5adff37`
with Copper68k 1.5.19 and on WinUAE 6.0.3. The reference savestates
confirm one PAL OCS floppy drive. The two native traces retain all
115 captured files per title from the uninstrumented replays.

Hotbleeps matches 2,928 sampled Copper reads by address and value
in each of three consecutive native fields, including both words
of all 26 masked WAITs. Each reference read has the same three-CCK
offset in the trace numbering. The rendered fire matches pixel
for pixel at fields 400, 500, 1,800 and 2,200. Other sampled fields
have different effect colors and positions.

A repeat on CopperScreen `f75f9ca` captures consecutive Hotbleeps fire
fields 930–1,042 with WinUAE warp disabled for the reference window.
Seventy of 113 whole rasters match at the same field number. None of
the other 43 match another field in that window. In the first
discriminating bus captures, the engines agree on the addresses and
slots for 2,277 paired COLOR00 reads after the established horizontal
trace alignment. Native field 955 differs in 65 color words and
field 956 in 44. The CPU writes the same new values to those words.
At `$013414` and `$01B11C`, WinUAE has written the new color when the
Copper reads, and CopperScreen still has the previous color.

The first generated-code write to `$0101F8` lands about 122,708 CPU
clocks later against the numbered display fields in the native cold
replay. The two sampled CPU writes to the color operands land about
122,568 and 122,588 clocks later against the same display reference
more than 500 fields into the effect. Starting native DF0 on the 73,628th
cell saved in the cold WinUAE profile changes the sampled launch registers
but produces identical native registers and images throughout the dense
window. The captures are under
`artifacts/demo-accuracy/hotbleeps/current-f75f9ca/`.
[WinUAE 6.0.3 drive-state layout](https://github.com/tonioni/WinUAE/blob/857f48fcb09399d4d95527e29a2fdeaedb41f827/disk.cpp#L5708-L5723).

The numbered fields have different clock origins. Five WinUAE `CYCS`
savestate records anchor the disk and generated-code traces to elapsed
CPU clocks. On CopperScreen `320e5e9` with Copper68k 1.5.19, Kickstart
selects the motor about 24,440 clocks later. During the first seek, WinUAE
steps from cylinder 0 to 1 and back. CopperScreen starts this seek on
cylinder 1 and steps directly to 0. The first native disk DMA finishes
3,210 clocks earlier. Of the six reads, the fourth has the largest
completion gap at 52,402 clocks later. The sixth finishes 15,244 clocks
later. From there to the first generated-code write takes 396,760 clocks
in CopperScreen and 430,592 in WinUAE, so the write occurs about 18,588
elapsed clocks earlier in CopperScreen.

A private diagnostic build with Copper68k development source
`90c4c2a` moves the first native disk completion 2,222 clocks later
and the sixth 162 clocks earlier compared with 1.5.19. Both native
replays complete 420 fields with the same six disk reads. The cold-start
timing and the effect's display-relative write phase remain open.
Clock records and the comparison script are under
`artifacts/demo-accuracy/hotbleeps/cold-read-320e5e9/`.
[WinUAE 6.0.3 savestate clock record](https://github.com/tonioni/WinUAE/blob/857f48fcb09399d4d95527e29a2fdeaedb41f827/savestate.cpp#L933-L947).

The six DMA durations on Copper68k 1.5.19 differ by at most 258 CPU
clocks. Kickstart arms the fourth read 52,378 clocks later and its DMA
takes only 24 clocks longer. One large seek delay falls between pulses 34
and 35 of the preceding 40-cylinder seek. The interval takes 43,940
clocks in CopperScreen and 27,250 in the original WinUAE seed. CopperScreen
services VERTB before writing CIA-A Timer B's high byte. The reference
arms the timer first. Two other WinUAE seeds take 27,270 clocks in this
interval, with vertical blank outside the interval in one seed.

The released Copper68k 1.5.20 on `ccbac51` retains the difference in
Kickstart's processing of the second read. The complete disk DMA output
decodes all 11 track-zero payloads identically to the input ADF on both
emulators. CopperScreen sees sync at bit position 12 of the DMA word
throughout the read. WinUAE changes from position 14 to 11 at its gap
bit skip. At `$FEAF24`, Kickstart issues one alignment blit with
`BLTSIZE=$2F20` in CopperScreen and two with sizes `$0D20` and
`$2260` in WinUAE. The guest writes different B shifts before those
blits. [WinUAE ADF gap bit handling](https://github.com/tonioni/WinUAE/blob/857f48fcb09399d4d95527e29a2fdeaedb41f827/disk.cpp#L4239-L4261).

Both engines use the same last four disk slots on rasters 19 and 20 of
the second read. They reach those slots with different word counts.
WinUAE writes the final word at `$0059DE` in the last slot.
CopperScreen writes `$0059DC` there and completes with its final word
still queued. This replay compares distinct FIFO histories.

An uninstrumented 2,200-field replay on `ccbac51` reproduces all 113
dense and all 22 coarse native captures from the 1.5.19 replay exactly.
Seventy of the 113 dense captures still match WinUAE. The word, slot,
interrupt and raster comparisons are retained under
`artifacts/demo-accuracy/hotbleeps/cold-read-320e5e9/`.

A control on `443e570` presents both engines with the same 160 raw
tracks in a UAE-1ADF image. Each track has 101,344 bits and the round
trip preserves all decoded sectors. WinUAE sees a constant sync phase
throughout the second DMA and still performs two alignment blits.
CopperScreen initially sees sector zero first and needs one blit. In a
diagnostic run with CopperScreen parked at cell 75,388 before startup,
both engines arm the second read at cell 72,746 and see sector eight
first. All 7,357 words written by CopperScreen match the same address
and value in WinUAE's 7,358-word stream. Both engines issue two
alignment blits with sizes `$0D20` and `$2260` and B shift 2. The
read's angular start controls how the sectors wrap through the gap.
WinUAE's sector-ADF gap bit skip changes the shifts used for the two
parts of that read.

With the common raw image, matching the spindle position reduces the
fourth-read completion gap from 52,726 to 6,076 CPU clocks. The final
read completes 1,546 clocks later in CopperScreen. The first `$38C4`
store to `$0101F8` follows 429,050 clocks after that read, against
428,406 in WinUAE. The next two store intervals differ by 36 and 40
clocks. This leaves about 2,190 clocks between the corresponding
stores in the two engines.

Both engines complete the 2,200-field replay on the shared raw image.
With matching spindle positions at the second read, 72 of 113 fire
captures match at the same field and 74 match a field in that window.
The later color-write phase remains open. The raw image, slot traces
and comparison scripts are under
`artifacts/demo-accuracy/hotbleeps/raw-media-443e570/`.

Eye Qlazer matches all 411 masked WAIT fetches across 52 sampled
rasters after the same trace alignment. From fields 900 through
2,200, the sampled red effect occupies the same 12,792 pixel
positions. The rest of the shared view matches throughout those
samples. The red intensity phase varies, with a complete match
at field 1,100.

A matched one-drive Demo Mix 05 replay completes 4,000 sampled
fields with the animated spheres and scrolling text. Five of 20
fixed-field captures match and the native sample contains PCM.

Matching the demo's BLTSIZE beam position gives 11,804 CCK in
both engines and identical addresses and values for all 5,100
writes. Write 39 is the first mismatch in slot timing. WinUAE's
Paula fetches AUD1 at raster 241, CCK 16. CopperScreen services
that channel on the next raster and uses this slot for the
blitter. Only 1,694 demo write slots align across the entire
clear. In a standalone two-plane probe with a Copper-selected
start, the clear and its eight interleaved register writes
match all 5,100 write slots, addresses and values. The probe
completes in 13,264 CCK with the CPU stopped and audio DMA off.

At `d5ded5f`, the field-2,001 difference starts before blitter
arbitration. CopperScreen raises AUD1's request three CCK after the
line's request sample, so it is serviced on raster 242. In WinUAE
6.0.3 the channel raises its request three CCK before the raster-241
sample and is serviced on that line. Comparing CopperScreen field
2,001 with WinUAE field 1,999 matches all 31 sampled AUD1 requests
by cycle and address and all 31 transfers by cycle, address and word.
This comparison covers rasters 238 through 295. The instrumented
CopperScreen replay retains all 60 sampled capture files. The WinUAE
instrumentation retains all 14,995 decoded entries in the stock DMA dump.

The offset is already present in the boot reads. Both engines complete
17 reads and make the same 34 DSKLEN writes with the DMA enable bit
set, in the same order.
CopperScreen's first disk completion is at field 205 and its last is
at 873. WinUAE completes those reads at 204 and 871. The first AUD1
enable is at field 1,010 in CopperScreen and field 1,008 in WinUAE.
Two additional WinUAE seeds retain the first and last disk completion
fields and move the first AUD1 enable to 1,009. The origin of the boot
timing difference remains open. Raw traces, seed controls and the
comparison scripts are in
`artifacts/demo-accuracy/demo-mix-05/main-paula-request-audit`.

All three stock WinUAE seed runs already have DF0's disk-change latch
clear in the field-3 savestate. The native baseline reports a change
on the first selected-drive status read. Clearing the latch only in
the diagnostic build removes a seek and advances motor assertion by
21,570 CPU clocks. The first read still arms in field 194, against
field 193 in WinUAE. The CIA-B drive probe also starts at different
raster positions before the motor turns on.
[WinUAE drive initialization](https://github.com/tonioni/WinUAE/blob/857f48fcb09399d4d95527e29a2fdeaedb41f827/disk.cpp#L874-L878)

A diagnostic READY interval of 5,658 lines leaves the sampled timing
unchanged. Starting DF0 from the original reference's parked cell
73,628 moves the final read completion from field 873 to 872 and the
first AUD1 enable from 1,010 to 1,009. These fields stay the same when
all three controls are combined. In that run the first read arms at
cell 39,080 against 39,101 in the reference. The original reference
still finishes the final read at field 871 and enables AUD1 at 1,008.
The alternate WinUAE seeds enable it at 1,009.

The reference dump also records a write to `$0059DE` on the first
read and the next read, although the completion log reports that
same address as the end pointer. The log can precede the final
accepted RAM write. Transfer counts require the bus trace or a RAM
capture. The first native baseline read writes through `$0059DC`.
Its serial arrival phase differs from the reference, so the observed
endpoints leave the FIFO completion rule open. The savestates, drive
controls and terminal traces are in
`artifacts/demo-accuracy/demo-mix-05/main-drive-startup-audit`.

Kickstart's PAL OCS boot now starts with LOF clear. The first fields
have 312 lines, and the guest's VPOSW write can select 313. WinUAE
6.0.3 begins with LOF clear in the captured savestates and switches
to long fields during ROM startup. ROM-free workloads retain their
initial long field.
[WinUAE hard reset](https://github.com/tonioni/WinUAE/blob/857f48fcb09399d4d95527e29a2fdeaedb41f827/custom.cpp#L6844-L6896)

Measuring from the first Kickstart instruction removes the different
clock origins. The first CIA-B drive probe is still 8,146 CPU clocks
earlier than the reference. The first VPOSW write that sets LOF moves
from 60,922 clocks late to 12,592 clocks late. Motor assertion moves
47,410 clocks earlier in CopperScreen and remains 36,226 clocks late
at the corresponding ROM instruction. The two startup memory-clearing
intervals also have timing differences before the first floppy probe.

The Release Demo Mix 05 replay completes 4,000 fields with live PCM
and five of 20 same-field captures pixel-exact against the retained
WinUAE run. All 105 Release captures match the diagnostic short-field
replay. The ROM reset regression covers the initial short field, the
guest's selection of a long field and the next reset. In the Release
controls, the Deformations closing card still matches WinUAE at
fields 17,500 and 18,000. Rampage reaches the established credits at
38,028 fields with an identical framebuffer and live PCM. ROM traces
and Release comparisons are under
`artifacts/demo-accuracy/demo-mix-05/main-kickstart-probe-audit`.

In the two Kickstart 1.3 RAM clears, CopperScreen and WinUAE 6.0.3
reserve the same four refresh slots per line. The CopperScreen control
delays a contended write but shortens the interval to the next longword
by the same two CPU clocks. The CPU can see the final ROM prefetch word
before its physical data phase. Retiring `MOVE.L Dn,(An)+` at that early
publication lets the next `DBRA` overlap part of the refill.

The Copper68k development fix keeps the final refill's physical data
phase as the retirement boundary for this MOVE form. The regression
checks both halves of the longword in all three interpreter dispatch
modes. With the candidate, the slow-RAM clear takes 2,888,706 CPU clocks
in both emulators. The Chip RAM interval takes 2,887,720 CPU clocks in
CopperScreen and 2,887,718 in WinUAE. The unmodified same-source control
finished those intervals 5,090 and 5,088 clocks early.

The local Copper68k `1.5.20-dev.memclear.1` replay completes 4,000 fields
with live PCM. The visible capture at field 400 now matches WinUAE, for
six exact matches out of 20. Deformations reaches its closing card at
fields 17,500 and 18,000 with the same framebuffer hashes as the previous
WinUAE-qualified replay. The CIA-B probe at `$FC4990` moves from
8,146 clocks early to 2,106 clocks late. Motor assertion at `$FEA112`
still occurs 37,986 clocks late. The production package pin remains
`1.5.19`. The matched return points, word-grant traces, and replays are
in `artifacts/demo-accuracy/demo-mix-05/main-memclear-audit`.
[Copper68k correction](https://github.com/ilehtoranta/CopperMod/commit/d1155bcd49247a52469bc1b54e68451da7eadf07)

### TLC Lotus II live channel transition

An isolated ascending area blit switches from `BLTCON0=$0900`
to `$0FE2` at five matched Copper write positions. The PAL OCS
fixture starts each case with fresh pointers and a destination
prefilled with `$A55A`. CopperScreen writes one extra late
destination word in three cases and misses an early destination
transfer in the other two before the correction. Five words
differ in the final RAM dump, one per case.

After the isolated first blit, WinUAE saves the inactive engine
with a D signal still in its two delay latches. Clearing only
those saved bits removes the early D write on the first startup
slot after restore. CopperScreen now retires the live OCS area
sequencer after its four eligible drain slots, preserving any
D latch contents that have yet to reach the bus. A following
area start can write the retained result through the newly
programmed D pointer before fetching its first source.

The five switch positions match WinUAE in each of the zero-result,
nonzero-result and two-plane DMA controls. These comparisons include
the complete sampled transfer sequences and guarded destination RAM.
The 2,400-field intro preserves all 25 framebuffer, PCM and guest
state snapshots compared with the preceding engine. Thirteen Chip
RAM captures change. The reference coverage is OCS area mode with
the sampled live channel transitions.

The unmodified `d26bcb0` Release runner with Copper68k 1.5.19
also replays the original PAL A500 game disks against the
`30bca13` captures. All 51 paired bitmaps and Chip RAM snapshots
match, as do all three terminal fingerprints in each run.
P.P. Hammer reaches the Trap Dance lower corridor at field
13,446, with six matching pairs. RoboCop 3 passes protection
and reaches the F9 vehicle camera at field 18,293, with 38
matching pairs. The unplugged control still shows Access Denied
at field 3,000, with seven matching pairs. The Release solution
build succeeds without warnings. The separate engine diagnostics
pass 1,668 tests with seven optional skips.
[Trap Dance replay](CHALLENGING_GAMES.md#trap-dance-part-two)
[RoboCop 3 pursuit replay](CHALLENGING_GAMES.md#movie-adventure-pursuit)

### TLC Jim Power cracktro blitter write ordering

The artifact paths in this section identify generated working files
from the investigation. The repository retains the findings and probe
sources.

A PAL OCS A500 replay of the unmodified HUNK from a bootable OFS ADF
renders the same shared viewport in 24 sampled scroller frames on
CopperScreen `3bf8edf` and WinUAE 6.0.3. Denser captures use Copper68k
1.5.28 and pin the reference to its original startup seed. The first
difference in the compared scroller buffer is $051786, paired at
CopperScreen field 578 and WinUAE callback 577 using the guest scroll
state. On raster 309, WinUAE receives BLTDMOD=$002C before its zero-fill
D transfer at $051784 and advances to $0517B2. CopperScreen receives
the write after the same row boundary and clears $051786. At the
earlier sparse checkpoint pair 630/629, WinUAE clears $0519EA before
the live BLTCON0=$0FE2 write. CopperScreen receives that control
write before the corresponding destination transfer and retains
$1C00 at the snapshot.

A CPU and DMA trace aligned to BLTSIZE locates the first shift in
this clear at the raster-288 CIA-A port read at $0614BC. WinUAE
takes four more CCKs of E-clock synchronization before the strobe.
Lightweight subsequently makes one extra $DFF006 poll. Both take
188 CCKs from the successful raster-309 poll to BLTDMOD. Extending
only that Lightweight CIA read's CPU completion by eight CPU
cycles reproduces the destination jump to $0517B2. Forcing the
clear's minterm from $00 to $FF changes the output words while
preserving all 5,518 traced event positions and addresses through
the modulo-write window. The switch to $E2 is two rasters later.
The reset-clock follow-up finds zero configured and internal E-clock
phase offsets in the WinUAE reset and stock replay captures. At the
target read both CPU requests have residue 4 modulo the ten-CPU-clock
E-clock period. The Lightweight consecutive-transfer CIA path
uses sync residue 4 and waits zero clocks. WinUAE's default
uses sync residue 2 and waits eight CPU clocks. A reciprocal
phase control removes the WinUAE wait with the preceding fetch
and BLTSIZE slots held fixed. The CPU request residues were taken
from each emulator's bus API and do not identify the phase of
the preceding Chip RAM fetch.
Local traces and controls are under
`artifacts/jim-power-cracktro/ram-trace/eclock-reset/`.

The published kind-57 measurements on a stock-68000 PAL A500 bracket
a CIA-A PRA read with two VHPOSR reads. Two captures of 1,920 trials
each report 19–23 CCK between the beam samples, with 384 observations
at each duration per capture. The calibration runs from ROM with DMA
disabled. Replaying its four instructions across all five E-clock
phases reproduces that range in Lightweight with Copper68k 1.5.29
and in WinUAE 6.0.3. In an isolated Lightweight diagnostic build,
bypassing the consecutive-transfer adjustment gives 20–24 CCK.
[Physical measurements and probe source](https://github.com/HakatomOy/amiga-hardware-probes/blob/main/docs/cia-phase-investigation-2026-10-19.md)

The ROM measurement supports retaining the consecutive-transfer
adjustment for the measured path. The Jim Power read follows a
contended Chip RAM instruction fetch, so its physical VPA/VMA
phase is still unknown. A stock diagnostic replay on 1.5.29
reaches field 579 and reproduces the original ordering in field 577
on raster 309. Blitter D clears $051784 at CCK 216 and $051786 at
CCK 219, then the CPU writes BLTDMOD=$002C at CCK 222. The
calibration logs and the updated replay are under
`artifacts/jim-power-cracktro/ram-trace/hardware-qualification/`.

The standalone Chip RAM probe reproduces the opening blitter, bitplane
and CPU slots through the fetch at $0614C4. Grouping by the E phase of
that fetch relative to a separate ROM-based CIA strobe gives identical
CIA, following prefetch and VHPOSR timings in Lightweight and WinUAE
in all five groups. In the original replay, the separate Kickstart
`$BFE001` read at $FE5A72 on raster 4 is 64,462 CCK before the fetch
in Lightweight and 64,458 CCK before the fetch in WinUAE. These
intervals give phases 2 and 3. Two CIA-A TOD reads on raster 9 give
the same classifications independently. The probe predicts the
observed 3 and 7 CCK fetch-to-strobe intervals and the 10 and 14 CCK
fetch-to-next-fetch intervals. The reference verification and captures are under
`artifacts/jim-power-cracktro/ram-trace/eclock-reference/`.

The tracker write trace pairs fields by guest music update. Both
replays enter the first call to $062A9E with $063060=$00 and $0630D8=$06.
All 188 writes to those bytes match across the first 84 updates,
with one update per field in each emulator. Lightweight field 577
is update 83 and matches WinUAE field 576, captured by observer
577. On that pairing both fetch $06148C at CCK 17 and grant AUD3
at CCK 20 on raster 287. The CIA phase difference remains at the
shared CCK 83 fetch of $0614C4 and predicts the observed 3 and 7 CCK
waits. On raster 309, WinUAE writes BLTDMOD before the D row boundary
and skips $051786. The paired entries and writes are under
`artifacts/jim-power-cracktro/tracker-origin/`.

The earlier backward comparison matched 8,900 consecutive CPU
addresses and found contention around BPL1 and AUD3. It paired
Lightweight update 83 with WinUAE update 84, where the preceding
tracker work put the CPU at a different beam position. Holding the
Lightweight CPU for three CCK reproduced the AUD3 collision with the
same Paula request and grant. That control isolates the effect of
CPU arrival in the earlier pairing. The traces and control are under
`artifacts/jim-power-cracktro/ram-trace/eclock-origin/` and
`artifacts/jim-power-cracktro/aud3-origin/`.

The cold-reset trace gives both emulators E-clock phase zero.
WinUAE advances VPOS at the hardwired trigger in raw slot 1 of
its startup line. Its first refresh on raster 1 is at CPU clock
6. Lightweight completes a full 227-CCK startup line and
reaches the corresponding slot at clock 454. The difference
is +2 CPU clocks modulo the ten-clock E period. That difference
holds across all 578 paired frame origins. The later Kickstart
raster hold adds 9,470 CPU clocks in Lightweight and 9,740 in
WinUAE, a difference of 27 E periods. At update 83 both grant
$0614C4 at raster 288 CCK 83. The respective board clocks are
81,943,470 and 81,943,292, yielding the measured phases 2 and
3 with the independent CIA reference. Captures and the verifier
are under `artifacts/jim-power-cracktro/raster-clock-origin/`.

#### Physical A500 raster startup

On the Rev. 5 A500, `/RST` is shared by the MC68000 at U1 pin 18
and the 8371 Agnus at U2 pin 16. The schematic establishes the
wiring. Commodore's 8370 Fat Agnus reset description specifies a
known state and leaves the beam counter values and the timing of
the first vertical advance unspecified. Motorola's
68000 manual documents an E divider that can power up in any state,
so the physical E phase alone cannot identify the raster sequence.
[Rev. 5 schematic, sheet 2](https://www.devili.iki.fi/pub/Commodore/docs/books/System%20Schematics%20A500%20Revisions%205%2C%206A%2C%207.pdf#page=7)
[Commodore Fat Agnus specification](https://amiga.net.au/files/Tech_Amiga/Commodore_A500-A2000_Technical_Reference_Manual.pdf#page=198)
[Motorola M68000 User's Manual, section 3.7](https://www.nxp.com/docs/en/reference-manual/MC68000UM.pdf#page=36)

The published One ROM measurements use a PAL A500 with an ECS
8372A. The CIA phase test brackets guest reads after startup and
does not capture the first raster at reset release. The evidence
does not select a startup sequence for the PAL 8371.
[Physical test machine](https://github.com/HakatomOy/amiga-hardware-probes/blob/main/docs/rom-timing-isolation-2026-10-14.md)
[CIA phase measurements](https://github.com/HakatomOy/amiga-hardware-probes/blob/main/docs/cia-phase-investigation-2026-10-19.md)

The discriminating measurement is a cold power-on capture on a
PAL 8371 board. Trigger on `/RST` release and record the 7 MHz
clock, E, `/HSYNC`, and DRAM refresh alongside an early ROM
`VHPOSR` read to label the raster. Measure the first refresh
at VPOS 1 and repeat across power cycles. The emulator reference
points are 454 and 6 CPU clocks from their respective internal
resets. A physical comparison needs the same reset and beam
anchors. The original CIA handoff probe remains a separate test
of what happens once the beam and E phase are known.
[CIA handoff probe and predictions](../../scripts/probes/CiaChipHandoff/README.md)

The 256 KiB raster reset ROM reads `VHPOSR` before any writes and
continues sampling across several lines. It reproduces both VPOS 1
refresh predictions and labels the WinUAE startup burst even when
the seed delays the first CPU read until VPOS 65. Seed 9797 gives
a direct VPOS 1 read with the same refresh burst. Physical timing
remains open.
[Raster reset probe and capture instructions](../../scripts/probes/RasterReset/README.md)

#### Phase sensitivity of the Jim Power clear

An isolated Lightweight replay swept the E-clock alignment of only the
`$0614BC` read at music update 83. The same `$0614C4` fetch and the same
CPU/DMA trace preceded all five trials. With a 3 or 4 CCK fetch-to-strobe
interval, the row ends before the `BLTDMOD` write and the clear writes
zero to `$051786`. At 5, 6, or 7 CCK, the register write precedes the
row end and the next D output goes to `$0517B2`. The latter three cases
match all 2,560 words in the paired stock WinUAE scroller snapshot.

A reciprocal WinUAE 6.0.3 replay started with the stock phase and applied
`eclockphase 8` at observer 576, before the matched clear captured by
observer 577.
It retained the same scroll variables, `BLTSIZE` slot and `$0614C4` slot.
The CIA interval moved from 7 to 3 CCK. The modulo write moved from CCK
191 to CCK 222, the D row end from 215 to 216, and the next D address
became `$051786`. The resulting scroller snapshot matches all 2,560
words in stock Lightweight.

All five Lightweight runs render the same framebuffer at field 578.
The 3 and 7 CCK paths render identical framebuffers on every field from
577 through 630. The first RAM difference is reproducible from the guest's
live modulo write under two E-clock phases. Physical reset timing remains
open. The isolated replays and verifier are under
`artifacts/jim-power-cracktro/one-read-phase/`.

#### Full five-phase cracktro replay

Each replay used the original ADF, PAL OCS, Kickstart 1.3, a stock 68000,
and 512 KiB each of Chip and Slow RAM. The five E-clock offsets were
0, 2, 4, 6, and 8 CPU clocks. Each run completed a full text loop, opened
the trainer on the first click and returned to AmigaDOS on the second.
The diagnostic builds retained a framebuffer and RAM hashes for every
field. Intro comparisons used the guest music-update ordinal and all
five scroller words.

Both Lightweight cold-boot sweeps, `447afb2` with Copper68k 1.5.31 and
`3bf8edf` with 1.5.28, produce identical pixels and Chip RAM across
all 9,104 paired intro updates. The update-83 CIA request moves in
absolute clocks and reaches the same grant slot relative to the raster.
A second sweep on `3bf8edf` applies the offset at the original update-83
CIA request and keeps it through exit. It reproduces both `$051786`
outcomes and varies scroller RAM on 9,020 of those updates, with the
same rendered pixels on all 9,104. The one later framebuffer
difference occurs as the trainer screen changes to the AmigaDOS screen.
All five Chip RAM snapshots agree at that field, and all five images
agree again in the following field.

WinUAE 6.0.3 shows scroller pixel differences at later updates.
Compared with phase 0, phases 2, 4, 6, and 8 differ on respectively
42, 36, 46, and 43 of 9,102 paired intro updates, 95 distinct updates
in total. The largest affected patch covers 408 pixels in its
line-doubled output. The original update-83 `$051786` difference
still has identical rendered pixels. Comparing the shared 708 by 284
viewport against Lightweight finds 22 to 30 visibly different updates
per WinUAE phase. They occur alongside Chip RAM differences and are
localized to the scroller's left edge. In a separate controlled
WinUAE replay at update 1,673, bitplane 2 fetches `$FFFC` versus
`$3FFC` from `$050C10` at raster 189, CCK 55. One low-resolution pixel
on that line changes from gold to black. Which result the PAL 8371 A500
produces remains unresolved.

Captures, frame comparisons, and the update-2922 pixel comparison are
under `artifacts/jim-power-cracktro/full-phase/`.

#### First visible WinUAE scroller difference

In the original cold-phase sweep, phase 6 first differs from phase 0
at guest update 785 (WinUAE fields 1281 and 1282, respectively). The
50 low-resolution pixels start at raster 190 in a single word column.
A new trace reproduces the phase-0 framebuffer byte for byte. The
original phase-6 run starts the intro two fields later than its rerun,
including when rerun with the original executable, and its update-785
glitch does not recur with just the cold-phase setting.

The matching phase-0 trace reads `$003C` from `$050C3E` at the
raster-190, CCK-55 BPL2 slot. The last writer is a glyph blit launched
at `$061854`. Its D transfer at raster 184, CCK 181 replaces `$000C`
with `$003C`. Minterm `$E2` selects A where B is set and C elsewhere.
The shifted inputs `$7FFC`, `$0030`, and `$000C` produce `$003C`.
The preceding clear, launched at `$0614B4`, wrote `$0000` to that word
at raster 292, CCK 213 of the previous field. A diagnostic wait of
1,884 CCKs before the CPU fetch of `$061854` at raster 182, CCK 199
reproduces the archived phase-6 framebuffer byte for byte. The same
glyph inputs produce the same `$003C` D write at raster 193, CCK 28.
BPL2 now samples the clear's `$0000` at its unchanged slot. The live
replay establishes that the write order alone reproduces all 200
changed RGB pixels. The original cold phase-6 capture retained the
framebuffer and snapshots, so its original write timestamps and the
event that delayed the drawing remain unmeasured.

The independently reproduced glitch at update 1,673 directly shows
the race. Both runs launch the final glyph blit at `$061854` and
compute `$FFFC` from the same `$E2` inputs (`$FFFC`, `$C000`, `$3FFC`).
The D write to `$050C10` moves from raster 188, CCK 221 to raster 189,
CCK 78. The BPL2 read at raster 189, CCK 55 lands between those events
and sees the previous glyph's `$3FFC` in the shifted run. The later
BPL1 read from the same address sees `$FFFC` in both runs. Substituting
`$FFFC` only at the affected BPL2 fetch restores the complete phase-0
framebuffer and preserves the shifted run's Chip RAM hash. PAL A500
behavior still needs independent verification.

The diagnostic build, replays, and decoded traces are under
`artifacts/jim-power-cracktro/full-phase/`. The two write chains are
saved in `first-visible-785-chain.txt` and `first-visible-1673-chain.txt`.

#### Glyph launch request and DMA grant

The cold WinUAE phase-0 and phase-6 reruns agree on the beam position
of all 176 glyph launches feeding update 785. For the blit that last
writes `$003C` to `$050C3E`, the CPU requests `BLTSIZE` on raster 184,
CCK 163 and receives the bus grant on CCK 164 in both. The preceding
`$061828` blitter-busy poll returns idle on CCK 98 in both. The
same-executable phase-6 rerun first differs from its archive at the
field-107 CPU sample, during Kickstart's CIA-based video-rate
measurement. The first sampled Chip RAM hash differs at field 110.
Varying floppy speed aligns field 1281 and leaves the image clean.
A live E-clock shift matches the archived
scroller RAM hashes at updates 784 and 785 with a clean image. Adding
the 1,884-CCK CPU wait to that case matches the archived glitch image
and the update-785 scroller hash. The original source of the shift
could be CPU readiness or DMA occupancy, and the archive lacks the
bus trace needed to distinguish them.

The reproducible update-1,673 split provides a measured example. The
shifted CPU executes one more `$061488` raster poll. It samples raster
288 at CCK 20 versus CCK 4, then enters the glyph loop 16 CCKs later.
The sequence of CPU requests from the first to the last glyph launch
matches. The shifted run takes 69 more CCKs and encounters 69 more
occupied slots over that interval. The final `BLTSIZE` request reaches
arbitration 85 CCKs later and receives its grant one CCK after the
request in both runs. The CPU request and DMA breakdowns are in
`glyph-785-cold-origin.txt` and `glyph-1673-origin.txt`.
`glyph-785-archive-check.txt` lists the archived state comparisons
and the startup controls.

#### Kickstart startup and pinned WinUAE replay

At field 107, the archived phase-6 run samples Kickstart at `$FE8F92`
and the same-executable rerun samples `$FE8F98`. Those instructions
alternate between reading CIA-A TOD low at `$BFE801` and Timer B high
at `$BFE701` during video-rate detection. The clean trace sees TOD
advance to 1 at field 107, raster 5, CCK 199 and to 2 at field 108,
raster 5, CCK 208. The ROM reads Timer B as `$C87C` and selects PAL.
The original has already left the polling loop at the field-109
sample. The archive has no timed CIA reads from that interval. The
first distinct common Chip RAM milestone appears at archive field
113 and rerun field 111. The clean run first enables floppy read DMA
via `DSKLEN` at field 192. Temporary E-clock shifts, suppression of TOD
or VBL pulses, and host RTC adjustment did not recover the archived
startup fingerprint.

A cold replay pinned to seed 1796567001 and phase 6 with a diagnostic
142,100-CCK CPU wait at the `$FE8F42` ROM fetch moves the first floppy
read-DMA enable to field 194. The intro starts at the archive's field
497. It matches 13 of 14 sampled Chip RAM hashes at fields
107–120, all 100 logged early `BLTCON0` write positions, and all 804
scroller RAM hashes through the capture. The archived full Chip RAM
hashes still differ during the intro. Two separate cold runs with
this setting produce identical update-785 glyph launch positions,
CPU request sequences and DMA slot counts. Restoring a pre-floppy save
reaches update 785 with a different scroller RAM history.

In that startup replay, the glyph writes `$003C` to `$050C3E` at
raster 184, CCK 181 and BPL2 reads it at raster 190, CCK 55. Adding
the 1,884-CCK glyph wait recovers the archived image. It moves the
same write to raster 193, CCK 28, so BPL2 reads the earlier `$0000`.
That two-wait control matches every captured framebuffer and scroller
hash through update 804. The ROM wait accounts for the two-field
startup offset in the reconstruction.
The original causes of the startup offset and glyph delay remain
unmeasured. The run settings, startup controls, and bus trace are under
`artifacts/jim-power-cracktro/full-phase/` in
`kickstart-pin-verification.txt`, `kickstart-startup-controls.txt`,
and `glyph-785-pinned-reconstruction.txt`.

#### Late CIA phase sweep on the pinned startup

Five fresh phase-6 cold boots used the same ROM wait and seed. The
diagnostic added 0, 2, 4, 6, or 8 CPU clocks to the CIA E-clock phase
starting at the `$062A9E` fetch for update 784. The glyph wait was
disabled. The five runs agree on the full Chip RAM hashes at intro
entry and update 783. The `$BFE001` read request arrives at raster 288,
CCK 91 in every run.

| Added CPU clocks | CIA wait in CCKs | First glyph `BLTSIZE` request at raster 11 | Occupied CPU slots between first and last glyph launch |
| ---: | ---: | ---: | ---: |
| 0 | 4 | 15 | 12,206 |
| 2 | 3 | 11 | 12,210 |
| 4 | 2 | 15 | 12,206 |
| 6 | 6 | 13 | 12,208 |
| 8 | 5 | 15 | 12,206 |

The first changed Chip RAM request is the `$0614C6` prefetch after the
CIA read. Different contention during the drawing loop absorbs the
four- and two-CCK advances at the first glyph. For the glyph that
supplies `$050C3E`, the CPU requests `BLTSIZE` at raster 184, CCK 163
and gets the slot at CCK 164 in all five cases. Blitter D commits
`$003C` at CCK 181, 1,236 CCKs before BPL2 reads it at raster 190,
CCK 55. All five update-785 framebuffers match the clean replay and
differ from the archived phase-6 glitch by the same 200 RGB pixels.
The clean framebuffer SHA-256 is
`CFF905671A83385840CEDF72F92311FD434327092B13DA4B25744C5FA08E4525`.
The archived glitch has SHA-256
`3F2BA78DF79C7FAA7EB3B8F963F408503386B705397451FA5341F2EB07068698`.

### Seeing Is Believing foreground interrupt timing

The PAL OCS 68000 replays use the Anarchy disk with SHA-256
`7EDE55E5468932A6574012203067D5098C87655F2C5015D154552413B76066A2`
and Kickstart 1.3. CopperScreen at `fc097cc` completes 18,000 fields
and its final message capture matches the previous native run
pixel for pixel. The prior comparison aligned that same message
with WinUAE 6.0.3.

Matching Paula DMA addresses, words and slots pairs reference
field 7,501 with native field 7,512. After translating the WinUAE
slot indices to beam CCKs, both engines write INTREQ at CCK 5,
read `$F2` at CCK 12 and fetch the first level-three handler
instruction at CCK 38. All foreground, audio, exception stack
and vector transfers match in this window. In 37 consecutive
audio-aligned fields, 17 complete interrupt paths match. The
other 20 already have a different foreground transfer sequence
before the first exception stack write.

One field earlier in the first observed divergent pair, the full raster-0
capture matches. On rasters 1 and 4, Copper68k 1.5.19 refills
after the index extension of `MOVE.W (d8,PC,D1.W),D7` one CCK
early. Both one-CCK differences reproduce with matching Paula
address, data and slot sequences. The development package
`1.5.20-dev.croatia-68010.1` includes the existing indexed-source
fix. It places the refill three CCK after the extension, as
WinUAE does, and matches the captured transfers on all three
rasters. The development runner also reaches field 18,000 and
matches the pinned runner at all four sampled framebuffer
checkpoints. The CopperScreen production dependency remains at
1.5.19.
[Copper68k source correction](https://github.com/ilehtoranta/CopperMod/commit/7db608568d2bcf20f3c47f87a3796a1ab2f0a14f)

In the development trace, the next difference is on raster 5.
`OR.W D5,(A6)+` reads the operand at CCK 78 in both engines.
WinUAE refills at CCK 80 and writes the word at CCK 82.
Copper68k originally reverses those last two transfers. The
postincrement OR correction matches all 50 sampled transfers
through CCK 110, including the two corrected slots, and preserves
all four sampled framebuffer checkpoints through field 18,000.
[Copper68k OR correction](https://github.com/ilehtoranta/CopperMod/commit/430db87b9bd22fb40d55d4c806adfd925cb08fea)

The stock replays differ at the `$19` write to CIA-B CRA at
`$BFDE00`. Its strobe is at CCK 111 in CopperScreen and CCK 114
in WinUAE. The next shared instruction fetch also differs by
three CCK. This remaining discrepancy affects foreground phase
before later interrupt entries. On raster 14 the two sampled
CIA-B accesses differ by eight CCK, the same phase difference
within the five-CCK E-clock period. Applying `eclockphase 6` in
WinUAE one field before the sample aligns all three strobes and
the instruction fetch following the first write. The control
uses the same disk, ROM and CopperScreen build.

Under that control, `BSET #0,(A6)+` on raster 5 reads the byte
at `$005D48` at CCK 119 in both engines. WinUAE fetches `$005A56`
at CCK 121 and writes the byte at CCK 123. The original Copper68k
order is reversed. The correction matches the complete captured
raster and preserves all four sampled framebuffer checkpoints
through field 18,000. The terminal framebuffer, PCM, guest RAM
and machine-state capture are byte-identical to the prior
development build. [Copper68k BSET correction](https://github.com/ilehtoranta/CopperMod/commit/ec9cef53bfbb39248f84d62cc2d9252c705676a7)

Two further transfer pairs differed in the sampled rasters.
The original `AND.W D6,$6092.L` writes at CCK 208 and refills
at CCK 210. WinUAE refills at CCK 208 and writes at CCK 210.
The original `MOVE.W (d16,PC),$DFF096.L` refills at CCK 82 and
writes DMACON at CCK 84. WinUAE writes at CCK 82 and refills at
CCK 84. The CPU corrections match both sequences across scalar,
kind-table and packed dispatch tests with a queued fetch stall.

The local `1.5.20-dev.sib-bus.1` replay matches all 1,389
captured CPU, Paula DMA and CIA transfers on the 13
phase-aligned rasters. It reaches field 18,000 and matches the
prior build at four sampled framebuffer checkpoints. Its terminal
framebuffer, PCM, Chip RAM, Slow RAM and machine state are
byte-identical to the preceding development build. The
Lightweight diagnostic suite passes 1,668 tests with seven
optional skips. CopperScreen's shipped dependency at the time was 1.5.19.
[Copper68k AND and MOVE corrections](https://github.com/ilehtoranta/CopperMod/commit/de90cde856310af56d78fbd1af20c309a1d61a3f)

On CopperScreen `3fdd5da`, the published Copper68k `1.5.20` and
the local `1.5.21-dev.interference-predecrement.3` both complete
18,000 fields with audio and no unsupported features. The
framebuffer, PCM, Chip RAM, Slow RAM and machine-state
captures match byte for byte at fields 1, 6,000, 12,000 and
18,000. The four framebuffers also match the earlier
`fc097cc` replay. The PCM, RAM and machine-state captures
at the three later checkpoints differ from that older run.
At field 18,000 all 201,072 pixels of the aligned 708 × 284
WinUAE 6.0.3 viewport match the native closing message.

On CopperScreen `8891b3c` the two packages produce byte-identical
bus traces over fields 7,280–7,355, rasters 0–16. Matching the
Paula transfer addresses, words and slots pairs WinUAE field
7,306 with native field 7,316. The first difference on rasters
4–16 is the CIA-B CRA write on raster 5. The native strobe is at
CCK 113 and the stock reference strobe is at CCK 114. The ICR
read and CRA write on raster 14 have the same one-CCK offset.
Setting WinUAE's `eclockphase 2` at the preceding field boundary
aligns those strobes. All 1,385 sampled CPU, Paula DMA, Copper
INTREQ and CIA transfers then agree in slot, address and value.
This isolates the difference to the relative E-clock phase in
those rasters. Absolute cold-start phase remains open.
[WinUAE 6.0.3 CIA timing](https://github.com/tonioni/WinUAE/blob/6030/cia.cpp#L2336-L2391)

Across 37 consecutive Paula-aligned fields, the complete
level-three interrupt path matches in 14 fields with the stock
phase and in 20 with the adjusted phase. The 17 remaining
differences start in foreground transfers before the exception
stack writes. All 41 sampled native entries with matching
pre-entry conditions match a reference stack and vector path
in the phase-adjusted capture. WinUAE's debugger failed during
the last raster of the consecutive dump. Isolated captures of
that field supply the complete comparison window in both phases.
The Lightweight diagnostics pass 1,674 tests with seven optional skips.

### Substance progression after the polygon scene

The Alliance Design and Quartex ADF with SHA-256
`E814C8396FEA30E7AE2187A08694A124A9B40B6B915E63DB7A9E277A0E6A52C0`
runs through field 34,000 on the PAL OCS 68000 profile in WinUAE
6.0.3 and CopperScreen with local Copper68k
`1.5.20-dev.sib-bus.1`. Each engine used a hands-off control and
a run with a left-button press at field 28,020 followed by
release at 28,026. Both hands-off runs remain in the animated
polygon scene at 34,000. The clicked runs show *My Room Demo II*
at 29,000 and three bands of plasma at 34,000. After removing
WinUAE's vertical doubling and aligning the crop, all 30,086
pixels in the static Quartex logo region match at field 29,000.

At the 500-field checkpoints after the press, both engines show
the same level-three vector sequence from `$006068` through
`$0097E6`, `$005FEE` and `$00602E`. CopperScreen produces audio
and reports no unsupported feature in either run. At field
34,000 the clicked CopperScreen run samples PC `$00DB52`.
That branch loops back to `BTST #6,$BFE001` at `$00DB4A` until
the left button is pressed. The replay reaches this second
input gate. The rest of the demo and the historical foreground
INTREQR access remain open.

The local ADF contains the published Substance executable.
Following its 467 OFS data blocks with their original sequence
and block checksums reconstructs the same 227,788 bytes as the
scene archive. The executable SHA-256 is
`0F96C176614B9CED7280FE564012257EDB4A1B53F7ED12351F31A013B5CB1C2C`.
[Archived executable](https://archive.scene.org/pub/mirrors/amigascne/Groups/Q/Quartex/Quartex-Substance)

Repeating the first press and applying a second press at field
34,020 advances both emulators into the flight-simulator
scroller. The diagnostic native replay matches all 345 files
from the first-click run through field 34,000. It reads the
second press at `$00DB52` on field 34,021. All 21 common
level-three vector checkpoints from 34,000 through 44,000 agree
with WinUAE, ending with `$006084`. Both still show the flight
scene with a scrolling caption. CopperScreen reports live PCM
and no unsupported feature at the endpoint.

The native diagnostic records zero guest INTREQR reads through
field 44,000. Seeing Is Believing produces INTREQR hits in the
same build. A boot-block control records a canonical word read, a
mirrored byte read and a mirrored read from the second word of a
longword. This covers guest accesses outside Kickstart through the
custom-register decoder for the replayed inputs.

Three 4,000-field WinUAE trials from the field-44,000 savestate
repeat all 20 sampled frames and level-three vectors from the
hands-off restore. The trials inject the left button, second-port
fire and second-port up respectively. A held-up state confirms
the latter changes JOY1DAT from `$0000` to `$0100`. A separate
probe reads CIA-A PRA as `$FE` with both fire inputs released,
`$BE` with port 1 held and `$7E` with port 2 held.

The restored foreground renderer runs past the end of its polygon
list before the fire-button poll at `$BC24`. Its `A0` has passed
the list base `$0007F3DC` by field 44,020. The saved supervisor
stack still contains the return to `$BC24` at field 56,000, when
`A0=$FFE7A02E`.

The WinUAE savestate's CPU trace replays `$0000` for the indexed
`MOVEM` extension at `$007EBC`, where the saved RAM word is
`$5000`. Changing that one byte in a diagnostic copy of the
trace lets the same fire press reach the closing message. The
original restore remains in the flight scene. The uninterrupted
WinUAE control matches the original save's Chip RAM and sampled
PC at field 44,000 and remains in the normal renderer at field
44,500. The restore controls and prefetch comparison are under
`artifacts/demo-accuracy/substance/second-mouse-gate`.
[WinUAE CPU trace playback](https://github.com/tonioni/WinUAE/blob/857f48fcb09399d4d95527e29a2fdeaedb41f827/newcpu.cpp#L414-L495)

Both cold PAL OCS runs reach the closing message with a left-button
press at field 56,020 and release at field 56,070. CopperScreen
reads `$BE` from CIA-A PRA in the first flight-exit test at field
56,021. At field 56,500 both runs have level-three vector `$00600E`.
The shared 708-by-284-pixel view differs by 118 pixels in the last
few characters. The CopperScreen diagnostic replay uses local
Copper68k `1.5.20-dev.memclear.1` and has live PCM. It consumes all
three presses and reports no unsupported features. Its register trace
contains no guest INTREQR reads through field 56,500. The historical
foreground interrupt case remains open. The cold evidence is in
`reference-flight-cold-56500` and `native-flight-cold-56500` under
the same artifact directory.

### Deformations blitter line drawing and closing card

The PAL OCS replay at `c286cbe` uses the published Copper68k 1.5.19
package, a 68000 and Kickstart 1.3. It completes all 18,000 fields from
the same ADF used by WinUAE 6.0.3. Thirty of 37 sampled checkpoints
have active PCM, and the runner reports no unsupported feature.
The closing card at fields 17,500 and 18,000 matches WinUAE across
all 201,072 overlapping RGB pixels at each checkpoint. The comparison
collapses each duplicated WinUAE scanline and checks the 12 extra
reference columns separately as a black margin.

The retained WinUAE RAM fixtures agree on all 10,240 words for static
line texture rotation (`78335e6`) and all 68 words for successive
BLTSIZE starts (`205031b`). At fields 7,500 and 8,000, the outer 32
columns on each side of both four-plane vector buffers are clear in
both emulators. The vector shapes differ at those field numbers, so
the exact animation phase remains unverified. The replays and
comparisons are under `artifacts/demo-accuracy/deformations`, in
`main-c286cbe-demo`, `main-c286cbe-texture` and `main-c286cbe-line-chain`.

Tracing the byte difference at `$063F50` shows a descending area
clear writing `$0000` four CPU clocks before the pinned runner's
field-7,613 sample. WinUAE still holds `$FC00` at the aligned
field-7,617 sample and clears the word during the next capture
interval. The samples straddle the clear.

The larger difference in the other buffer precedes that clear.
During the line draws to `$072930`, the pinned runner supplies
`BLTCON0=$BBCA` and `BLTCON1=$F049` for the eighth traced write.
WinUAE and the development runner both supply `$CBCA` and `$F009`,
with matching line error and modulo inputs. The development run
matches the values and order of all 34 writes to the traced addresses.

Across fields 7,300 through 8,200, fingerprints of both nonblank
vector buffers pair at 51 fields with Copper68k 1.5.19 and at 199
fields with the local development core. The development offsets are
mostly one or two fields. A package built from `7db6085` already
produces the same fingerprints as both development packages on
either side of the Kickstart RAM-clear fix. The word traces and
phase comparisons are in
`artifacts/demo-accuracy/deformations/vector-word-reference-tail`,
`vector-word-native-cpu-dev` and `vector-phase-cpu-candidate`.
[Copper68k operand and prefetch correction](https://github.com/ilehtoranta/CopperMod/commit/7db608568d2bcf20f3c47f87a3796a1ab2f0a14f)

Both the pinned and development runners at `e0ea63b` complete
18,000 fields and match all 201,072 shared closing-card pixels
at fields 17,500 and 18,000. Both produce PCM in 30 of the 37
captured fields. The replays and comparison use
`vector-current-pinned-18000`, `vector-current-candidate-18000`
and `vector-current-closing-card.txt` in the same artifact directory.

## Resolved defects and implemented gaps

These IDs remain regression references. Full reproductions, build identities and
historical test results are retained in the [original issue register](https://github.com/ilehtoranta/CopperScreen/blob/f83c9092efa9e75d930cb602415a2b8da1637db5/docs/history/amiga/LIGHTWEIGHT_A500_ENGINE_ISSUES.md).
No historical test count is presented as a newly run suite.

The 2026-11-24 *Amiga Master* replay found an OCS display-fetch timing defect.
Agnus must release the DDF start limit with bitplane DMA enabled even while
`BPLCON0` selects zero planes. The demo selects three planes between that edge
and `DDFSTRT`. CopperScreen now fetches on the same raster line, and the logo
matches WinUAE 6.0.3 pixel for pixel at the aligned checkpoint. The regression
`SettingPlaneCountBeforeDdfStartFetchesOnTheCurrentRasterline` checks the first
accepted fetch. WinUAE screenshot timing can repeat an earlier framebuffer
during motion. At the checked scroller, the guest variables, Copper list and
bitplane data matched at aligned fields in both emulators.

The full PAL A500 replay used WinUAE 6.0.3 uncompressed video and aligned the
fields at guest interrupt-vector installation. The common viewport was
724 × 287 pixels. With the DDF correction in place, 17,805 of the first
17,819 fields were pixel-identical and the sampled guest state matched on all
17,819. The rotating object exposed a bitplane-memory difference at identical
geometry. The later scrolling state was 45 fields ahead in Lightweight.

Three bounded OCS line-blitter probes reproduced the causes of specific
differences. Single-dot mode still fetches C when it suppresses a repeated
D write on the same row. The final signed error reaches BLTCON1, so a second
plane can reuse the control word with the correct starting sign. With the B
channel disabled, the first C output is five CCKs after BLTSIZE and the first D
output is two CCKs later. Both outputs were one CCK late in the previous engine.
The focused regressions cover the suppressed write, repeated line, and startup
timing.

The corrected Release replay compared 31,310 fields through the return to
Kickstart. The first six affected 3D frames became pixel-identical. Of the
30,461 fields with both demos active, 18,561 matched at the same elapsed field.
The late scroll lead decreased from 45 to 36 fields. Aligning the late section
by that measured offset yields 11,422 exact images out of 11,425. The current
workspace build with Copper68k 1.5.12 reproduced the full framebuffer and guest
state captures from the controlled 1.5.10 build byte for byte.

The remaining phase difference is open. A larger timing difference begins
around a descending fill spanning the start of display DMA. Four matched
72-row, six-word area-fill probes with four display planes reached their final
D transfers at identical intervals from BLTSIZE. The bounded DBRA and
multiply loops also did not isolate an instruction defect. The full trace,
probe outputs and per-field pixel counts are retained under
`artifacts/the-company/full-parity/`. Release built with zero warnings and
errors. Engine diagnostics passed 1,459 tests with seven optional skips.

A follow-up verified that display DMA also stalls the OCS line-blitter
startup and internal phases. An idle phase and a suppressed single-dot write
still leave the physical bus free. With three display planes, a bounded line
finished 250 CPU clocks early before the correction. All six stopped-CPU line
probes then matched WinUAE's transfer addresses and timing from BLTSIZE.
`ThreeDisplayPlanesDelayInternalLinePhases` preserves the observed timing.

The follow-up Release replay completed 33,000 fields with Copper68k 1.5.12.
The comparison covered 31,310 fields through the return to Kickstart. Both
demos were active in 30,458 fields and 18,543 matched at the same elapsed
field. The late lead changed from 36 to 39 fields. At that measured offset,
11,416 of 11,419 late fields matched. Release built with zero warnings and
errors. Engine diagnostics passed 1,497 tests with seven optional skips.

The remaining drift builds during the rotating object. Masking the CIA music
interrupt in both emulators left the drift in place. A bounded replay of the
demo's rotation, projection and face calculations found the three measured
intervals together took 558 fewer CPU clocks in Lightweight with three display
planes. The two bitplane DMA streams used the same addresses and slot spacing.
The CPU traces exposed bus waits being absorbed into instruction-cycle floors
and a different divide prefetch phase. Three focused CPU tests fail on 1.5.12
and pass on the development build. A local Copper68k candidate preserving the
multiply and shift waits and issuing the divide prefetch after its internal
cycles reduced the isolated gap to 204 CPU clocks and the late demo lead to 19
fields. An additional candidate moved the long register clear and indexed
MOVEM bus phases. It reduced the isolated gap to 128 CPU clocks and left a
25-field lead in the full replay. Both development captures reached Kickstart.
The later candidate passed 335 focused Copper68k tests and the CopperScreen
engine diagnostic suite. The additional demo timing differences are open.
The production build at that stage used Copper68k 1.5.12. Captures and comparisons
are in `artifacts/the-company/drift-investigation/`.

The next investigation started from the 19-field development build. At the
first missed update the emulators wrote the same rotation value only 24 CPU
clocks apart. Lightweight started the second fill 662 clocks early and
cleared the frame-ready word before the Copper interrupt. WinUAE cleared the
word after servicing the interrupt and waited another field.

Development CPU corrections preserve the internal clocks that follow the
required prefetch for long register ADD, SUB and CLR. Indexed memory-to-register
MOVEM now charges two internal clocks after the index extension is ready.
The isolated three-plane calculation was eight CPU clocks early after those
changes, compared with 204 on the starting build. In the live trace the first
frame-ready clear moved 336 clocks later, reaching one CCK before the Copper
interrupt. The full native replay's late lead fell to eight fields. The
development package passed the eight focused CPU regressions and the engine
suite with 1,497 passes and seven optional skips. The trace and per-field
evidence are in `artifacts/the-company/drift-investigation/from-dev2/`.

Preserving post-prefetch execution time for immediate and address arithmetic
reduced the late lead to five fields. The following build also preserved the
register BTST tail and the indexed BCHG read, prefetch and write sequence.
It finished four fields behind the reference. Both bit-operation regressions
failed before their fixes. The combined build passed 346 focused CPU tests and
1,497 engine tests, with seven optional engine skips. A fresh complete WinUAE
run matched the archived capture's Copper interrupt flag in 2,210 sampled
fields and returned to Kickstart at the same elapsed field.

Separate rotation replays attributed the change in direction to register BTST
timing. The indexed BCHG change alone left the five-field lead. The combined
build matched 650 of 887 rotation updates at the same elapsed field, with the
first persistent lag at elapsed field 18,640. The full comparison included
31,310 fields, with 19,788 exact RGB images among 30,497 jointly active fields.
The verified changes are in local development CPU packages.

The first late-field trace used the frozen replay engine and a diagnostic-only
CPU package. The same rotation value was written within four CPU clocks of the
WinUAE trace. Both emulators observed the first area fill ready 7,028 CPU clocks
after BLTSIZE. Lightweight started the third fill about 14 CPU clocks later
than WinUAE. Lightweight's Copper handler set the flag before the guest
cleared it. In WinUAE, the guest cleared the flag before the handler set it.
This accounts for the first extra field in the combined build. The remaining
bus-timing difference before that interrupt is open.

The follow-up started from that same four-field build. During line drawing,
a wait on the first fall-through fetch of a non-taken MC68000 word branch
could let the branch retire before its second fetch. WinUAE performs both
fetches within the branch. Copper68k now completes the second fetch before
retirement, with the IPL sample at the earlier bus phase. The regression
covers scalar, kind-table and packed dispatch. A run that enabled the
correction only after the original rotation write still started the third
fill 14 CPU clocks late and missed the same Copper interrupt deadline.

The accepted blitter transfers agree in order, channel and address for all
16 line blits and three fills in that pass. In particular, the second fill
started 26 CPU clocks late but its final D transfer landed at the same
aligned raster slot. The guest's successful DMACONR poll still landed 12
clocks late, and contention added two more clocks before the third BLTSIZE
write. The traces move the remaining investigation upstream of that write,
to the CPU polling phase and its interaction with DMA grants.

The same trace matched all 9,000 sampled low-resolution OCS bitplane reads
by address. They occupied slots four CPU clocks earlier in Lightweight,
relative to the common Copper interrupt-request edge. A diagnostic shift of
the fetch phase aligned all 9,000 slots. It changed the timing of the first
two fills. The last poll and third fill reconverged to the original timing
with either the display change alone or both timing changes enabled for
that pass. Applying the fetch shift from reset also reduced exact RGB agreement
to 201 of the first 2,508 active fields and still returned at elapsed
field 30,501. A paired correction to the Denise raster cursor restored
2,505 exact images in that prefix. The paired full replay returned at
field 30,501 and matched 19,499 of the 30,497 jointly active images.
The experiments leave qualification of the display path open.

With the word-branch correction enabled from reset on the original display
path, the frozen engine returned to Kickstart at elapsed field 30,497,
matching a fresh WinUAE 6.0.3 run. The pixel comparison against the archived
lossless WinUAE capture covered 31,312 elapsed fields. It found
30,221 exact RGB images in 30,497 jointly
active demo fields. Most of the 276 differences are in the rotating
object sequence. Several differing images exactly matched a nearby
WinUAE field. The original four-field build returned at field 30,501.
The same CPU package with the later working-tree engine returned at
field 30,495. These results leave the local fill deadline and full
frame-by-frame parity open. The captures and comparisons are under
`artifacts/the-company/drift-investigation/from-dev2/fill-deadline/`.

The next follow-up captured CPU requests as well as grants in an instrumented
build of the WinUAE 6.0.3 source. The stock checkpoint that reproduces the
late third fill and the checkpoint from the fresh boot produced different
in-field histories for the same rotation value. In the original checkpoint
pass, all 379 matched `BTST` iterations used the same request spacing on both
emulators. Each emulator's successful `DMACONR` read was granted on its first
requested slot. The 12-clock difference was already present at request time.

Upstream, the trace showed missing internal clocks following a contended final
prefetch in `BCHG #3,D7`, `EXG D1,D3`, and long memory-to-register `ADD`.
Copper68k now retires these instructions with their internal tails after the
final refill. Eleven timing regressions cover those instruction families,
including `SUB` and the other immediate register bit changes, with a modeled
DMA wait. In the corrected trace, all matched intervals from the relevant
final refill to the next request agree for `BCHG`, `EXG`, and `ADD`. The
bit-change correction alone left the original poll slot unchanged. Combining
the CPU corrections and aligned display fetch in that pass moved the
successful request to 16 clocks late, with six more clocks waiting for the
grant. A diagnostic change to the upstream `MOVE` prefetch order moved the
initial rotation-value write four clocks earlier. Both runs reached the
same third fill slot. The original deadline remains open.

Full replays from reset with the CPU corrections returned at elapsed field
30,501, four fields behind a fresh WinUAE run. The bit-change-only replay
matched 19,623 of 30,497 jointly active images against the lossless WinUAE
capture. Correcting all three CPU instruction families matched 19,790. The
combined CPU and display diagnostic build matched 19,853 and returned at the
same field as the CPU-only build. The same-finish baseline above remains the
closest of these full replays. The request traces, fixture and replays are under
`artifacts/the-company/drift-investigation/from-dev2/fill-deadline/poll-followup/`.

The next trace used the same-finish CPU and engine again. It captured each
physical CPU word grant and the DMA owner of a denied request. The first
split with a shared request and preceding grant was at line 0, CCK 13. WinUAE
let the blitter write `$015D16` there and granted the fetch of `$031A02` at
CCK 15. Lightweight had written the same word at CCK 4 and granted the
fetch at CCK 13. The direct WinUAE RGA trace shows that CCK 4 belongs to the
Copper's restart dummy read at the previous list PC. The OCS Copper now takes
that output slot before fetching COP1LC with DMA already enabled. A regression
checks both the bus ownership of the dummy and the first MOVE's output time.
The corrected trace places the write to `$015D16` at CCK 13 and the CPU grant
at CCK 15 in both emulators.
The original CPU traces rejoined at line 4, CCK 18 after executing the same
159 loop-extension fetches since their shared grant at line 0, CCK 11.

The next ten splits before line 111 with a shared request were audio grants.
The first denied the `$031A02` fetch at line 28, CCK 17 in WinUAE. Lightweight
had assigned the channel 0 request at line 27, CCK 7 to that same line's slot.
WinUAE samples the Paula requests at CCK 4 on these aligned coordinates. The
OCS audio scheduler now defers requests raised after that sample to the next
line, while keeping a request raised on the sample clock eligible. Five timing
regressions check CPU contention at the sample boundary and after a late
request. In a controlled trace, the fix aligned all four channels' 541 audio
reservations across 267 lines with WinUAE. With both corrections, the next
observed grant split after a shared request and preceding grant is at line
210, CCK 144. The successful poll moved from eight to six clocks late in
this pass. The traces and full replays are under
`artifacts/the-company/drift-investigation/from-dev2/fill-deadline/grant-followup/`.

The 40kb Tracktro follow-up distinguishes ordinary refill from last-word
restart. OCS Paula makes the restart request visible one CCK later. A restart
raised on the DMAL sample clock therefore uses the next raster. An ordinary
refill raised on that clock can use the current raster. The four-channel boot
probes agree with [WinUAE 6.0.3's restart timing](https://github.com/tonioni/WinUAE/blob/6030/audio.cpp#L1604-L1627)
for all 108 captured transfers. The original Tracktro disk with only DF0
fitted matches all 200,364 normalized RGB pixels of WinUAE frame 6651 with
`BPLCON2=$0072` in both emulators. Independent electrical confirmation of the
restart boundary on an OCS board remains open.

A fresh WinUAE 6.0.3 replay finished at elapsed field 30,497. Compared
field by field against the lossless WinUAE capture, the isolated Copper
restart fix finished at 30,498 with 8,072 of 30,497 active images exact.
The isolated Paula fix finished at 30,501 with 19,609 exact images. Combining
both fixes finished at 30,502 with 7,653 exact images. The same-finish baseline
matched 30,221 at elapsed field 30,497. A diagnostic one-field shift of the
Copper-only replay matched 30,218 of the 30,496 overlapping active images,
which accounts for most of its loss of exact same-field matches. The
individual DMA ordering fixes are covered by the controlled trace and
hardware-phase tests. Full replay qualification remains open.

The Copper-only follow-up traced the one-field difference to the first
guest interrupt. The demo installs vector `$6C` and starts a Copper list
whose first WAIT is `$6001`. The Copper-only build installs the vector at
line 272, after the eight-bit vertical comparator has wrapped. Its first
sampled field still has the initial loop count of 180. The pre-restart
control installs the vector at line 241 and has already decremented the
count to 179 when the capture sees the vector. The disk load and subsequent
depacker reach the launch at different beam positions.

WinUAE 6.0.3 can reproduce either startup under the same machine settings.
With `rndseed=1`, the vector is installed on line 233 and the initial
sampled count is 179. With `rndseed=2`, it is installed on line 298 and the
sampled count is 180, as in the Copper-only build. Leaving the seed open
lets the CPU reset delay and initial floppy position vary between runs.
Record the seed, timing profile and first-IRQ witness for comparisons that
use vector installation as their elapsed-field origin. Pinning the original
capture seed (`1795547020`) reproduced its vector-entry field and all 370
checked RGB images, qualifying the new recorder's field indexing.

The fresh Copper-only capture reproduced the previous capture byte for byte.
The full seed-2 WinUAE replay and Copper-only replay both finished at elapsed
field 30,498 and matched 30,219 of 30,498 active RGB images at identical
elapsed field indices. The strict comparison to the original WinUAE capture
still matches 8,072 of 30,497. Comparing the two WinUAE captures at those
same indices yields 7,986 exact images. The seed controls the startup
field difference. The remaining 279 differing fields leave pixel parity
open. The follow-up captures are under
`artifacts/the-company/drift-investigation/from-dev2/fill-deadline/field-followup/`.

The pixel-parity follow-up kept the frozen Copper-only engine and the same
seed-2 reference. The first sustained rotation lead follows the guest's
frame-ready clear between elapsed field samples 17,842 and 17,843. Both
emulators wrote the same angle `$3B21` at line 107, CCK 86. At the first
indexed `MOVE.W` to an absolute-long destination, Lightweight requested the
source refill one CCK earlier. WinUAE requested the next slot and waited
through a bitplane transfer. Lightweight also fetched the successor opcode
before the destination write. The MC68000 timed path now accounts for the
two index clocks before the source refill and fetches both successor words
after writeback. A contended-fetch regression covers all three interpreter
dispatch modes.

The corrected trace matched the requests and grants for all six indexed
angle-table reads in this rotation. The first line BLTSIZE moved from 72
CPU clocks early to 12 clocks late. The third fill still started 72 clocks
early and the guest still cleared the ready flag before the Copper handler.
The full local development replay recovered elapsed field 18,147 and
introduced no new mismatches. Both emulators finished at elapsed field
30,498, with 30,220 of 30,498 active RGB images exact at the original field
indices. A separate replay using a rebuilt engine with the working-tree line
blitter changes matched 27,568 images at the same finish field. It changed
the earlier display sequence and was dropped as a parity candidate.

A field-local absolute-long MOVE source refill correction aligned the operand
requests in the angle routine. A separate field-local Paula DMAL change
aligned all 144 CPU requests and grants across lines 158 through 161. The
third fill began at the same slot in both experiments as in the indexed MOVE
build. Applying the absolute-long source change from reset moved the vector
entry one raw field earlier and matched 7,921 of 30,497 jointly active images.
Reapplying the independently tested MC68000 register bit-change, EXG and long
memory arithmetic tails only during the affected field aligned the guest's
frame-ready clear with the WinUAE interrupt order. The first changed request
followed the contended final refill of `EXG D2,D3` at `$031EFA`. The guest
sample at elapsed field 17,843 then matched the WinUAE ready flag, angle and
buffer selection. The next divergence in those guest samples was at elapsed
field 18,359, where the third fill was 74 CPU clocks early. The timing window
was an instrumentation control.

Enabling those three corrections from reset with indexed MOVE reduced the
rotation ready-flag disagreements from 80 to six across 813 samples, then
returned four fields late and matched 19,789 of 30,498 jointly active RGB
images. Enabling just the EXG correction with indexed MOVE returned at
elapsed field 30,498 and matched 30,451 of 30,498 active RGB images without
shifting the captures. This recovered 231 additional fields with no new
mismatches. The remaining 47 differences include a second missed rotation
deadline after elapsed field 18,358. Adding either the bit-change or the
long memory arithmetic correction to that build made the demo finish four
fields late. The respective comparisons matched 19,790 and 19,852 active
images. A replay that computed the viewport RGB hashes directly reproduced
all 31,311 comparison rows of the lossless EXG capture.

The indexed MOVE correction is in CopperMod. These replays used local
development CPU packages. Request traces and per-field comparisons are under
`artifacts/the-company/drift-investigation/from-dev2/fill-deadline/pixel-followup/`.

The next trace starts from indexed MOVE plus EXG and keeps the seed-2
WinUAE reference. At angle `$289A`, Lightweight starts the third fill
42 CPU clocks early, at line 254 CCK 222 versus line 255 CCK 16.
The guest clears the ready word before servicing the Copper interrupt.
The first different ready-word sample is elapsed field 18,359.

Both CPUs receive the first `MOVE.W (A7)+,Dn` stack operand at line 182
CCK 8 after a refresh wait. WinUAE refills `$031F5E` at CCK 10 and then
reads the next stack operand at CCK 12. The Lightweight optimized CPU
path read the next operand ahead of the previous refill. Copper68k now
completes the required prefetch before the next instruction can issue
its operand. A unit regression with a waited stack read fails on both
old optimized dispatch paths and passes on scalar, kind-table and packed
dispatch with the correction. In the field-local trace, the prefetch and
operand grants match WinUAE. The third fill remains early.

The next traced split follows `BCHG #3,D7` at `$031ED4`. WinUAE keeps
the two internal clocks after the refill at line 184 CCK 150. Its next
request waits for bitplane DMA, while the starting build requests the
earlier free slot. Enabling that timing correction from reset closes
field 18,359, then finishes four fields late and matches 19,790 of 30,498
active images. Applying the stack-prefetch correction from reset changes
the raw demo entry from field 1,692 to 1,691, finishes three fields late,
and matches 7,679 active images. These results leave full parity open.

With the original startup held fixed, the stack refill, register BCHG
tail and long memory ADD/SUB tail together restore the interrupt order
at this deadline. The ready flag and all ten RGB images from elapsed
field 18,358 through 18,367 match WinUAE. The third fill starts after
the handler in this bounded run. The field-local timing windows are
diagnostic controls. Removing the windows changes the raw demo entry
to field 1,691. The full combined replay finishes one elapsed field
early and matches 7,925 of 30,497 jointly active images against the
fresh seed-2 reference.

A fresh WinUAE replay produced all 31,385 reference viewport hashes
byte for byte. The fresh full indexed-MOVE plus EXG replay reproduced
all 31,311 comparison rows, matching 30,451 of 30,498 active images and
finishing at the same elapsed field without shifting the captures.
The artifacts are under
`artifacts/the-company/drift-investigation/from-dev2/fill-deadline/deadline-18359/`.

The combined startup regression came from the optimized MC68000
`MOVE.W (An)+,Dn` refill. It used the end of the fast-memory bus phase
as the instruction's retirement floor after the fetched word was already
ready. The two edges coincide for the observed chip-memory refill. A
Kickstart table read at `$FC02CA` was the first observed difference
between the original and combined CPU builds. The timing change propagated
through the floppy read sequence. The packed loader started 212,552 CPU
clocks earlier, and the first level-4 handler ran before the first demo
field sample. Its initial countdown dropped from 180 to 179.

Copper68k now waits for publication of the required word and retains
the bus tail for subsequent accesses. The fast-refill regression covers
both optimized dispatch paths. The contended chip-memory regression also
passes. The cold replay restores entry at field 1,692 and initial count
180. WinUAE logs the same field and count. Its Lua capture labels that
sample 1,693 because the callback runs before the emulator increments
its field counter. Comparing equal emulator field counters gives the
same result as pairing equal elapsed indices from the first sample of
vector `$030960`.

The corrected frozen combined build finishes at elapsed field 30,498,
the same as WinUAE. It matches 30,250 of 30,498 active RGB images in
the common 724 by 287 viewport. Elapsed field 18,359 matches in RGB.
The rotation-ready word differs at that sample. The third fill starts 114
CPU clocks before WinUAE in the preceding raster. The next image
differs at field 18,360. The earlier indexed MOVE and EXG build still
has the highest exact-image count. A fresh WinUAE run reproduced all
31,385 reference hashes and the field telemetry byte for byte.

The maintained Copper68k branch contains a different set of CPU timing
changes from the frozen combined build. Its local development package
with the same startup correction enters at field 1,692, up from 1,691 in
the branch control. It finishes 39 fields early and matches 18,541 of
30,459 jointly active images at equal field counters. Artifacts for the
startup follow-up are under
`artifacts/the-company/drift-investigation/from-dev2/fill-deadline/startup-followup/`.

The startup-fixed combined build reaches the target rotation already
ahead of WinUAE. In the preceding raster, the third fill starts 54 CPU
clocks early and the guest writes the next rotation delay 60 clocks
early. The angle write in the target raster is 98 clocks early and the
first line blit is 108 clocks early. The target third fill inherits
114 clocks of lead.

The preceding raster contains a separate MC68000 bus-order error. At
`$031FDC`, `MOVE.W $03A7D0.L,D2` reads the source after fetching the
queued successor's extension. WinUAE fetches the successor opcode,
reads the source, and then refills the queue. Copper68k uses that order
for this timed MOVE form. The waited operand regression fails on the
old scalar, kind-table and packed dispatch paths and passes on all
three with the correction. The full replay reproduces all 31,311
starting capture rows, including the 114-clock fill lead.

In a shared-request comparison later in the preceding raster, the
channel 1 Paula transfer at line 208 CCK 19 displaces a line-blitter
write in Lightweight. The CPU requests `$C31092` at CCK 20 in both
emulators. WinUAE grants it at CCK 20 and Lightweight grants it at
CCK 22. In the WinUAE DMAL trace, channel 1 requests the corresponding
address `$04EC04` on line 209. The isolated Paula startup-discard fix
from `0139fda` corrects the audio addresses in the replay. Its channel 1
request phase still differs from WinUAE.

Applying that Paula correction alone to the frozen engine restores
the ready word at elapsed fields 18,359 and 18,360. Fields 18,355
through 18,366 all match in RGB. The third fill starts 1,208 CPU clocks
late in this replay. The guest services the Copper interrupt before
clearing the ready flag. The full replay finishes four fields late,
with 19,815 of 30,498 jointly active fields exact at equal emulator
counters. The next sustained pixel divergence begins at field 18,640.
Adding the absolute-long word MOVE correction produces the same
capture byte for byte. A control with the indexed MOVE and EXG CPU
also finishes four fields late with the Paula patch. That control
leaves the field 18,359 ready word different and matches 19,850
active RGB fields.

A fresh WinUAE run reproduced all 31,385 hashes and the field
telemetry byte for byte. The timings and full comparisons are under
`artifacts/the-company/fill-114/`.

The field 18,640 follow-up starts from the Paula-corrected combined
build. In the raster ending at sample 18,639, both emulators write
the third fill size at line 255 CCK 12. Their RTS stack reads and
return-target fetches also agree. Lightweight samples IPL after the
second return-target fetch, stacks the return address `$03069C`,
and enters the Copper handler before the foreground MOVE clears
`$03DB16`. WinUAE samples before the second fetch, clears the word at
line 255 CCK 45, and stacks `$0306A4` when it enters the handler.
Lightweight's premature interrupt causes it to clear the flag that
the handler has just set, so the foreground waits for another field.
[WinUAE MC68000 RTS generator](https://github.com/tonioni/WinUAE/blob/857f48fcb09399d4d95527e29a2fdeaedb41f827/gencpu.cpp#L7330)

Copper68k now takes the RTS IPL sample from the returned-to opcode
fetch on the timed MC68000 path. It keeps the existing refill and
bus scheduling. The regression exercises a normal and a waited final
refill. All 137 CPU requests and grants in the two-line trace agree
with WinUAE after the correction. The ready-word clear also lands at
line 255 CCK 45 and the original rotation is visible at field 18,640.

Both full captures enter at emulator field 1,692 and finish at field
32,190, elapsed field 30,498. In the common 724 by 287 viewport,
30,479 of 30,498 active RGB images match at equal emulator field
counters. The correction recovers 10,664 active images with zero new
RGB differences. The four-field finish drift is gone. The 19 remaining
RGB differences are isolated fields, including the two entry fields.
The ready-word samples at elapsed fields 18,146 and 18,147 still differ.
A sparse RGB capture verified the pixel counts for all 19 fields.
The last two disagreements are 38 pixels at field 19,841 and six
pixels at field 22,685.
A fresh seeded WinUAE capture reproduced all 31,385 reference hashes
and the field telemetry. The bus trace and same-counter comparison
are under `artifacts/the-company/field-18640/`.

The next replay traces the two late pixel differences to the timed
MC68000 `CLR.W` with an absolute-long destination. The demo clears
`COPJMP1` at `$03073A` and `$0307A6`. Both the operand read and
the write strobe the Copper. WinUAE refills the instruction queue
between the two strobes. The RTS-fixed Copper68k build writes the
zero before that refill. The correction samples IPL before the
operand read and puts the refill before the write. A waited-refill
regression checks the bus order in scalar, kind-table and packed
dispatch. [WinUAE MC68000 CLR generator](https://github.com/tonioni/WinUAE/blob/857f48fcb09399d4d95527e29a2fdeaedb41f827/gencpu.cpp#L6134)

The frozen RTS replay with the CLR correction matches 30,481 of
30,498 active fields in the common 724 by 287 viewport. Both runs
enter at emulator field 1,692 and finish at field 32,190. Fields
19,841 and 22,685 now match at their original counters and no
previously matching field changes. The WinUAE reference was
recaptured and reproduced all 31,385 hashes and its telemetry.
The current Copper restart timing on its own also fixes field 19,841.
Combining it with the CLR correction produces the same count of
matching fields. The two ready-word differences remain.

The remaining traces identify several different discrepancies.
Fields 7,321, 8,921, 10,017, 12,120 and 13,719 use low chip RAM
from Kickstart's floppy-track buffer during Copper list transitions.
Their sampled bitplane DMA addresses and clocks agree. The data
already differs before demo entry. The cold-boot write trace links
the bytes at `$0019E2` and `$00206A` to the Kickstart trackdisk
routine. WinUAE randomizes the initial position of an inserted
ADF. Lightweight starts each spindle run at bit zero. Changing
only WinUAE's random seed also changes the captured track-buffer
bytes before demo entry. The full comparison retains seed 2.
[WinUAE ADF insertion](https://github.com/tonioni/WinUAE/blob/857f48fcb09399d4d95527e29a2fdeaedb41f827/disk.cpp#L1763)

At fields 10,611 and 12,714 the display reads four and
five words respectively before the guest clears them. WinUAE has
already cleared those words. The steady clearing rate agrees, with
the affected Lightweight writes 98 and 122 CPU clocks later.
Field 17,810 shows the reverse race. Lightweight clears one word
before the display fetch and WinUAE clears it afterward. The
remaining list transition and rotation differences still require
timing fixes. Reports are under `artifacts/the-company/remaining-19/`.

The CLR-fixed follow-up reproduced the 17 mismatches with a new
WinUAE capture. At elapsed field 17,820, both machines write
`BPLCON0=$3200` at line 59 CCK 110. Lightweight then reads plane 3
at CCK 113. WinUAE selected that request under the old plane count
and first reads plane 3 at CCK 121. The difference leaves Lightweight
one word ahead on that plane. The OCS Agnus path now applies the control
after the already selected request. This removes all differences above
row 167 in the shared crop of field 17,820. The field drops from
9,494 differing pixels to 4,680. The follow-up bus trace matches
all 8,033 bitplane fetches from lines 59 through 192. It then finds
364 differing words read at matching addresses and clocks, including
the Kickstart trackdisk data at `$0019E2` and `$00206A`.
Field 16,295 changes from 102 to 112 differing pixels. The other active
fields keep their RGB hashes.
[WinUAE BPLCON0 pipeline](https://github.com/tonioni/WinUAE/blob/857f48fcb09399d4d95527e29a2fdeaedb41f827/custom.cpp#L3788)

Both emulators still enter at raw 1,692 and finish at raw 32,190.
The native build with the revised Agnus phase matches 30,481 of
30,498 active fields without shifting either capture. The reference
reproduced all 31,385 hashes and the recorded field telemetry.
The OCS regression checks the pointer on both sides of the
first newly enabled DMA request.

The boot trace identifies the final trackdisk buffer read as track
110. Lightweight arms it at bit position 86,440 and WinUAE arms it
at bit position 36,203. The resulting
buffer starts at sector 8 in Lightweight, sector 4 in WinUAE with
seed 2, and sector 0 in WinUAE with seed 3. Preserving the model's
spindle position across a motor restart leaves all five affected
demo fields different. Varying the zero-plane sequencer lifetime
also leaves the set of 17 differing fields unchanged. Logs and
same-counter comparisons are under
`artifacts/the-company/remaining-17/`.

The raw DMA capture of track 110, taken before Kickstart decodes it,
contains all 11 original ADF sectors byte for byte on both machines. DMA
starts sampling at different points in the revolution.
The synthetic track gap also follows a different sector, and WinUAE's
revolution boundary changes its bit alignment across the gap. By raw field
1,690 the captured memory differs within `$002064`–`$0059DF` and at one
byte, `$0019E3`, in the first 24 KiB of Chip RAM.

Paula now assembles receive words continuously. Arming or cancelling
`DSKLEN` changes the DMA gate while the receiver keeps its serial phase.
Live WORDSYNC realigns the following bits, and controller reset clears
the phase. `ArmingAnUnsynchronizedReadKeepsTheReceiversPartialWord`
fails before the change because the first DMA word is lost. The full
bootable ADF replay on the Agnus timing build with Copper68k
`1.5.12-amigamaster-dev.62` reaches the demo at raw field 1,692 and returns
to Kickstart at raw field 32,190. The fresh
seed-2 WinUAE comparison uses equal hardware field counters and reports
30,481 exact RGB fields out of 30,498 active. All 17 prior mismatches
remain. Release builds cleanly and engine diagnostics report 1,574 passes
and seven optional skips.
[WinUAE receive and synchronization order](https://github.com/tonioni/WinUAE/blob/857f48fcb09399d4d95527e29a2fdeaedb41f827/disk.cpp#L4254)

The drive-control trace shows that the first disk-change check takes an
extra step before motor-on in Lightweight. Using WinUAE's initial latch
state removes the step in isolation, but changes the demo entry field.
Adding the six-clock CIA bus tail reproduces the reference's recurring
40- and 70-clock write spacings during the earlier drive probe. The first
write remains about 485,000 CPU clocks apart, so the CIA test does not
explain the earlier boot phase difference. Spindle and CIA experiments
remain separate from the Paula fix. The raw captures, decoded sector
checks and field comparisons are retained in
`artifacts/the-company/trackdisk-parity/`.

An isolated replay copied the differing track-buffer bytes and `$0019E3`
from the WinUAE snapshot at raw field 1,690. Entry and exit still match at
the original counters, and five fields become pixel-identical at raw
fields 9,013, 10,613, 13,812, 15,411 and 19,512. Field 11,709 changes but
still differs. The control reaches 30,486 exact fields out of 30,498.
The normal replay keeps its original guest memory and still has 17
mismatches. This establishes which fields the buffer can explain while
leaving spindle and track synthesis parity open.

The 68000 CIA transfer strobes four CPU clocks after synchronization to
the peripheral clock and keeps the CPU bus occupied for six more clocks.
During the Kickstart drive probe the CIA-B writes now alternate 70 and
40 clocks apart, matching WinUAE. The previous timing gave 60 and 30.
In the separate indexed-ADF replay this restores the first Amiga Master
scene transition to the reference field. Full pixel parity is open.
[WinUAE CIA transfer timing](https://github.com/tonioni/WinUAE/blob/857f48fcb09399d4d95527e29a2fdeaedb41f827/cia.cpp#L2488)

| ID | Resolution to preserve | Coverage / remaining boundary |
| --- | --- | --- |
| LWA-EXEC-001 | Advance canonical hardware time through accepted interrupt-entry retirement. | `LightweightInterruptProgressTests`; native stall repaired, not full Hired Guns certification. |
| LWA-HOST-001 | Coalesced presentation runs below Input priority, preventing dispatcher starvation. | Host dispatcher regression and bounded live acceptance; new hangs need host stacks. |
| LWA-HOST-002 | Bound phosphor decay and resume with fresh fields. | Host decay/hold/resume checks; residual symptom remains above. |
| LWA-CIA-003 | Preserve asserted CIA lines across Paula acknowledgement. | `LightweightCiaInterruptLineTests`; exact propagation remains above. |
| LWA-VIDEO-001 | Implement OCS hires fetches and full-width output. | `LightweightHiresTests`; transition uncertainty is LWA-VIDEO-002. |
| LWA-VIDEO-003 | Copper WAIT/SKIP always compares vertical bit 7. | `LightweightCopperTests`; repaired repeated panel/short terrain. |
| LWA-VIDEO-004 | COPJMP reads trigger the shared hardware strobe. | `LightweightCopperReadStrobeTests`; repaired blank output after native progress. |
| LWA-VIDEO-005 | Implement OCS HAM5/HAM6 output. | `LightweightHamTests`; unverified transitions remain above. |
| LWA-VIDEO-006 | Suppress illegal early-blank sprite fetches and schedule first legal input directly. | `LightweightSpriteDmaTests`; broader comparator edges remain above. |
| LWA-VIDEO-007 | Decode OCS DIWSTOP V8 correctly and use host beam-coordinate viewports. | Bitplane and host viewport regressions; historical cracktro ID alias described below. |
| LWA-VIDEO-008 | Implement ordinary OCS dual playfield. | `LightweightDualPlayfieldTests`; undocumented modes and physical phases remain above. |
| LWA-VIDEO-010 | Wrap the Copper horizontal comparison at the nominal line boundary. | Four `LightweightCopperLineWrapTests` cases and paired native/CopperStart Superfrog replays repair the repeated bottom strip; see [investigation](SUPERFROG_VIEWPORT_2026-10-16.md). No crop or firmware workaround; full-game/audio fidelity and physical coincident-edge qualification remain unverified. |
| LWA-DISK-009 | Execute slow-mode ideal-ADF reception with a bounded recovery window. | `LightweightDiskSerialTests` and recorded native replay; rate-switch phases remain LWA-DISK-010. |
| LWA-INPUT-004 | SDR is a holding buffer; reject actual clocked output, not an unclocked handshake write. | `LightweightKeyboardHandshakeTests` and native Return press/release replay. Clocked output is now implemented; see KEYBOARD_CIA.md. |
| LWA-PERF-001 | Keep the cycle-preserving CPU-wait simplification that resolved the input-active retention shortfall. | Historical same-work evidence; not an open hardware defect or a current-host speed claim. |

The historical register used LWA-VIDEO-003 twice. From this consolidation onward,
LWA-VIDEO-003 means the terrain/Copper comparison defect; **LWA-VIDEO-007** means
the cracktro DMA/host-origin repair formerly also called LWA-VIDEO-003. Historical
records retain their original spelling; use the title to disambiguate old citations.

For LWA-INPUT-004, native Enter/gameplay functionality is repaired and the later
bounded live session accepted. The fault-banner fixture was separately verified
in windowed/fullscreen modes. Earlier failed native-window captures do not prove
native fault-banner coverage; that narrower UI check remains unverified, without
reopening accepted gameplay.

Also retain the zero-length second DSKLEN-strobe regression: it is not cancellation.
The H6b2 serial-only retention shortfall was resolved in its historical comparison;
it is not an outstanding performance defect.

## Explicit scope gaps

Dual-playfield HAM and priority codes 5–7 now have bounded decoding coverage.
Line-mode width one and widths above two with any channel enabled remain rejected. The
2026-09-17 collision/UART gaps now have implementations and focused/native
coverage. Their original OCS candidate and later candidates have separate scoped
performance decisions in [PERFORMANCE.md](PERFORMANCE.md); physical verification
remains distinct from that acceptance.

Active DSKLEN reprogramming without cancellation and FIFO overrun currently report
unsupported. Initial-wait WORDSYNC changes have a [bounded implementation](DISK_INITIAL_WORDSYNC.md);
physical start-gate/alignment edges remain unverified. Standard-ADF write DMA and MSBSYNC
byte alignment are implemented in the ideal bit-cell model. Preserved-track/flux
formats, analog precompensation and general GCR media admission remain outside
the standard-ADF scope. Slow-mode input retains the approximation above.

### Lisa dual-playfield priorities 5–7

Alfred Chicken AGA stopped the native runner when it reported
`BPLCON2=$003F` as unsupported in eight-plane dual-playfield mode. The desktop
session also treats that report as fatal. On the supplied HLM disk pair, the
baseline `c245c89` stopped at field 5,607 after swapping Disk 2 into DF0.
The stock PAL A1200 profile used Kickstart 3.0 revision 39.106, 68EC020
and 2 MiB of Chip RAM.

Lisa's existing lookup places all sprite groups ahead of a playfield at
priorities 4–7 and preserves its palette colour and opacity. The
[WinUAE AGA decoder](https://github.com/tonioni/WinUAE/blob/ee784914c8d61bb503d137e358b22fcc4758a294/drawing.cpp#L4522)
and [sprite mask](https://github.com/tonioni/WinUAE/blob/ee784914c8d61bb503d137e358b22fcc4758a294/drawing.cpp#L3239)
support this interpretation. The OCS/ECS colour substitution is specific to
those chipsets. Three pixel tests verify both field orders, sprite overlay,
individual field colours and transparency. The previous guard failed all three
after the pixel checks passed.

The corrected runner matched 114 pre-stop state, image and Chip RAM captures
through field 5,550. It completed 7,300 fields and reached interactive Stage 1
with visible joystick response and nonzero PCM. This replay covers the game
handoff and opening stage. Physical Lisa priority transitions remain open.

### New OCS completion follow-ups

- **LWA-COLLISION-001:** CLXCON/CLXDAT implemented. The 2026-09-18 retry found
  `sprcoll8=$8400`, `sprcoll8d=$840A`, while
  pinned A500 OCS photographs show $8401/$840B. Earlier $8401 coverage preceded
  the BPU-disable guard and does not establish final retention. Border probes
  remain $8020/$8000 as expected. Retaining comparison through the current DIW
  after a midline BPU disable repairs the mismatch: all four native probes now
  match together, with four added focused cases. Exact pixel-phase timing remains
  unverified; see the identified build and evidence in OCS_COMPLETION.md.
- **LWA-SERIAL-001:** Paula transmit/receive, buffering, status, interrupts and
  break implemented. Twelve deterministic tests passed; three native UART probes
  ran. The TBE probe image does not establish a cycle-exact match to the hardware
  photograph. CCK start/receive qualification, period-write, interrupt and held-break
  edge cases need physical timing evidence.
- **LWA-DISK-012:** Guest writes, protection, cancel/completion, strict standard-ADF
  export and desktop save implemented. Native Workbench full format/verify,
  file write/read and separate-machine reopen ran on disposable media. The initial
  native build predates later optimizations. Both the identified retry engine and
  the final measured optimized engine repeat format/write/export and fresh-machine
  reopen fingerprints and visible completion markers; see the active record.
  FIFO request phases and write-splice/clock drift remain bounded models.
- **LWA-INPUT-005:** Ideal paddle charge-time counters and light-pen trigger API
  implemented. Four focused tests passed. Eight-line POT discharge, PAL line-25
  release and no-trigger blank capture are model choices; exact analog/silicon
  boundary timing and host peripheral mapping remain unverified.
- **LWA-VIDEO-009:** ERSY with no external HSYNC now holds H0 and the current V,
  preserves CPU/device time, and resumes DMA at the new beam phase. See
  [the bounded implementation and hardware-probe record](BEAM_SYNC.md).
  VHPOSW/VPOSW counter repositioning beyond LOF, external pulse input/qualification,
  and physical Denise/monitor behavior during lost sync remain open. ERSY1/2
  pre-hold samples still expose a CPU/interrupt/register phase discrepancy versus
  A500 photographs. Hardware certification and the new performance gate remain
  separate; this is not an unrestricted beam/synchronization completeness claim.

Keyboard/CIA digital functionality is recorded in [KEYBOARD_CIA.md](KEYBOARD_CIA.md).
MCU and CIA physical/pipeline accuracy boundaries remain open above.

Legacy boot restoration is outside the current product task, not a timing defect
or a dependency of Lightweight. The [earlier restoration plan](../../CopperScreen/COPPERSTART_RESTORATION.md)
is superseded; full replacement-OS work belongs to CopperStart.
Other chipset/CPU profiles, RTG, physical IDE/SCSI controllers and save-state
compatibility are outside current product scope.

**LWA-RTC-001:** Optional Legacy A501 RTC registers are ported into Lightweight,
with desktop configuration and runner `--rtc`. Host local time plus a guest-set
session offset is retained through resets and enabled restart candidates.
Battery-file persistence, physical HOLD/STOP phases, TEST/adjust behavior and other silicon
models remain unsupported; see [RTC scope and validation](RTC.md).

The storage change also repairs TOD high-byte reads while CRB.ALARM is selected:
they no longer leave a stale persistent TOD latch. Operation Thunderbolt passes
its PAL count check after this correction. The independent CPU trace defect and
subsequently exposed audio transition are repaired in the current mainline build
using public Copper68k 1.5.0. The latch regression and evidence are recorded in [STORAGE.md](STORAGE.md);
this does not close physical TOD/comparator uncertainties above.

For each revisit record the build/profile, minimal reproducer, observed/expected
cycle and state, evidence source, resolution and affected checks. Keep IDs stable
and distinguish repaired symptoms from remaining uncertainty. Implementation and
focused tests are in [the engine](../../CopperMod.Amiga.Lightweight) and
[diagnostic test project](../../CopperMod.Amiga.Lightweight.Tests); host regressions
are in [CopperScreen.Lightweight.Tests](../../CopperScreen.Lightweight.Tests).

## Hardwired PAL OCS replay

Use the two-disk The Party 1991 release with a PAL A500, 512 KiB Chip RAM,
512 KiB slow RAM, Kickstart 1.3, and DF0 at normal speed. Eject after
field 4,600, insert disk two after field 4,660, and hold the right mouse
button after fields 4,750 through 4,764. The reference is WinUAE 6.0.3
with CPU, memory and blitter cycle-exact enabled and seed `1795535325`.

| Input | SHA-256 |
| --- | --- |
| Disk 1 | `C4129BC68A506D3BEB0804BF3D9FE9E41DB91E04E575C41AF6F0ADF84BDB3435` |
| Disk 2 | `E197F632618EF9EFD6BDBFDCBA91A2F051F70A151C20D8D614A0213CE92F0066` |
| Kickstart 1.3 | `EE05862D8102A08436AC4056DA7D549DB31625C7D47B24DFB7B3C9A5C113CA53` |

This change covers PAL beam readback, Copper reload and strobe phases,
Paula audio requests, floppy serial and DMA boundaries, the OCS blitter
restart sequence, and border output through raster 311. Focused synthetic
cases exercise those boundaries. The published Copper68k 1.5.11 pin still
passes the engine diagnostic suite with 1,527 passes and seven skips.

The integrated candidate used a local package built from the [Copper68k
source correction](https://github.com/ilehtoranta/CopperMod/commit/77eaf8fbdc2ee309463d32fa524493b0ebec7bbb).
It completed 39,000 fields and reached the ending loop. The renderer bus
operation order matched all 2,820 traced blocks. The renderer scene lasted
628 fields versus 629 in the reference. All 78 active captures of the ending
matched pixel for pixel at a common 13-field offset with warp disabled. The
second music cue started 19 fields later under the retained drive-ready
model. After the closing audio transition, the audio offset was about 14
fields. The shorter drive-ready experiment altered later scene timing and
remains outside the change.

The native Lemmings adapter replay reaches active gameplay on both clean
`2b47027` and the integrated candidate. Both miss the historical terminal
cycle assertion. All eight sampled gameplay frames from field 13,000 onward
match, both replays consume all 19 scripted inputs, and both produce PCM in
all 3,600 measured fields. The audio and terminal fingerprints differ. The
historical values remain useful for their original configuration and are
retained. The full Hardwired replay uses the combined source candidate and
the development CPU package, whose release and package pin are separate.

The follow-up combines index-aligned ADF tracks, OCS read DMA request
sampling and insertion-time drive READY handling with an unpublished
Copper68k timing candidate. All 393,216 hardware-derived multiply cases
match. The candidate reaches the silent ending loop at 42,000 fields
with both default drive behavior and recorded WinUAE spindle and READY
inputs. Both replays match sampled closing images pixel for pixel.
The sampled late interrupts and first matching closing images align
with the WinUAE soundtrack within 0.14 ms under the recorded inputs.
The default drive advances those cues by about one PAL field relative
to the aligned soundtrack.

Aligning WinUAE's CIA phase reproduces the one-field difference in the
middle music handoff. The 562 transfers from music service entry to the
first beam read then agree at the reference's three-CCK coordinate
offset. The phase alignment is a diagnostic reference condition. The
engine retains its existing CIA phase.

The unmodified `4135e37` Release engine with the published Copper68k
1.5.20 package and default drive timing completes 42,000 consecutive
fields. The replay reaches its ending loop at `$03D308` and produces
zero PCM through the last 101 fields. The nominal 68000 sweep checks
cycle count, product, flags and PC for all 65,536 source words on
`MULS.W` and `MULU.W` with register, address-indirect and immediate
sources. All 393,216 cases match.

All 68 active WinUAE ending captures with seed `1795535325` have an
exact RGB match within the 401 captured native fields. Forty-three
match at the same field label. The last sampled active image is at
field 38,732 in both recordings.

The calibrated continuous WinUAE recording with seed `1795535326`
places the second-song callback within 0.07 ms of the native cue
relative to the soundtrack. The four sampled later callbacks lead
their reference cues by about 20.1 ms relative to the soundtrack,
consistent with the earlier default-drive result. Waveform correlation
falls below 0.7 in several windows around 360 seconds of audio in both
CopperScreen builds. The independent WinUAE seed comparison shows a
similar drop in those windows.

The engine diagnostic suite passes 1,674 tests with seven optional
tests skipped. All 186 CopperDisk tests pass. Input hashes, complete
PCM, tracker logs and comparison scripts are retained under
`artifacts/demo-accuracy/hardwired/main-4135e37-endurance/`.

### Hardwired stock-input replay with current interrupt timing

The published Copper68k 1.5.24 build and the same engine with local
`1.5.25-dev.waited-move-ipl.1` complete 42,000 fields with the original
media and the eject, insert and mouse inputs above. Both use the normal
DF0 spindle and READY behavior. Each reaches the silent `$03D308` loop
at CPU clock 5,968,040,106 with matching final CPU and hardware checksums
and no unsupported modes.

All 85 native images and Chip RAM checkpoints match between the builds.
At field 23,500 the local package changes the sampled CPU and Copper
state, slow RAM and 1,388 PCM values. At field 31,500 it changes 177 PCM
values. The final PCM is zero on both builds. The cumulative sampled
output checksums differ. The measurements cover periodic audio
checkpoints and leave continuous waveform alignment open.

A fresh stock-input WinUAE 6.0.3 replay with seed `1796215821` completes
the same interval. All 84 sampled level-three vectors agree by field
label, including the final `$03D316`. Eleven of thirteen same-field
images match the shared viewport pixel for pixel, including seven of
nine nonblack images and every sampled image from field 30,000 onward.
The 15,000 and 25,000 images differ. The archived WinUAE replay with
seed `1795535325` also differs from the fresh WinUAE replay at field
25,000. The remaining image timing differences and continuous audio
alignment need a phase-aligned comparison. Captures and the comparison
script are under
`artifacts/demo-accuracy/flexible-zoom/main-f5c6df5-selector-lead/blitter-ipl/hardwired-stock-input/`.

The repeat computes a combined framebuffer and PCM checksum for each of
42,000 fields. It reproduces both original cumulative output checksums and
finds 1,062 differing field samples. The first is field 18,479. The
longest consecutive interval is 23,293 through 23,957. The last
difference is at field 34,743.

The native bus traces agree through fields 18,476 to 18,478. At the
next VERTB, level three appears at raster 0 CCK 1 on both builds. A
`MOVE.W D0,2(A3)` has already written `$007D` to `$C76F58` on the
preceding raster. The published package services VERTB after the MOVE
and stacks `$C7873E` at CCK 16. The development package executes
`CMP.W 4(A3),D1` first and stacks `$C78742` at CCK 22. The first Paula volume
write of `$0030` moves from raster 2 CCK 157 to CCK 163.
Exactly three PCM values and two stack-area bytes change in this field.
The full framebuffer and Chip RAM remain byte-identical.

A focused cold WinUAE trace finds the same `$007D` write on reference
field 18,481 after VERTB, at raster 0 CCK 12. It stacks `$C7873E` at
CCK 22. The matching native write is before VERTB at raster 312 CCK
225. This phase difference leaves the displaced MOVE's polling point
unresolved in the native scene comparison.

The later native trace already has a CPU phase difference at the start
of field 23,290, before the next sampled output difference at 23,293.
At field 23,295 the images and Chip RAM match and 602 PCM values differ.
The wider WinUAE debugger run stopped before this second window. The
full-field comparison and bounded traces are in `field-digest/`,
`field-18479-trace/` and `interrupt-reference-short/` under the stock-input
capture.

The local `1.5.25-dev.stop-wake.2` package also completes 42,000
fields on the stock input schedule. It reaches the silent `$03D308`
loop and records 40,382,633 stereo samples. All 75 tracked level-three
vectors match the fresh WinUAE replay. All eleven shared video
checkpoints match the earlier native stock replay. The remaining
same-field visual differences from the fresh WinUAE reference are
14,332 pixels at field 15,000 and 11,804 at field 25,000.

Against the calibrated continuous WinUAE capture, the first sampled
music callback leads by about 0.07 ms. The callback at `$C2E000` leads its
aligned music by 80.227 ms and the three later measured callbacks
lead by about 60.2 ms. The archived native endurance replay had an
approximately 20.1 ms lead at those later cues. This aggregate package
comparison leaves the cause open. Captures and the waveform comparison
are under `artifacts/demo-accuracy/hardwired/stop-v2-stock-audio/`.

The MOVEA-package control and the STOP build use the same engine and
inputs. Both complete 42,000 fields with 40,382,633 stereo samples.
Their complete PCM and callback logs are byte-identical. The later
music lead therefore predates STOP. Both install `$C73FD8` at field
22,593. The earlier 1.5.20 endurance build installs it at 22,595.
The current engine with published Copper68k 1.5.24 and with either of
the two intervening development MOVE packages also installs it at
22,593. The preceding callback clear is at 22,589 in all those runs.
Another field of lead opens by the `$C64C68` handoff. The current
CPU package also matches all 393,216 nominal multiply cases, covering
execution clocks, arithmetic result, flags and successor PC.

In the current traces, the published package and the STOP build fetch
the middle decrunch entry at 22,564/163/111 and install `$C73FD8` at
22,593/006/001. The entry-to-return interval is 3,692 CPU clocks
longer than in the corresponding WinUAE trace. The next tracked
floppy motor start is 475,802 CPU clocks earlier than in the archived
native replay. The final disk block is 422,746 clocks earlier. The
change in timing is already present before that read sequence.

The older engine `4135e37` with published Copper68k 1.5.24 installs
the same callback at field 22,593. Builds immediately
before and after the OCS blitter interrupt visibility correction
and current main all install it at that field with the same sampled
PC and CPU clock at the end of the bounded replay. The archived
`4135e37` run with 1.5.20 installed the callback at 22,595. This
isolates the handoff change to the Copper68k release interval from
1.5.20 to 1.5.24. The exact CPU change and its relationship to the
WinUAE phase remain open.

On the same `4135e37` engine, published 1.5.21 and 1.5.22 place
`$C73FD8` at field 22,595. A private 1.5.24 control with only the
absolute-long `JMP` correction removed reproduces that field and
matches the entire 1.5.22 callback log through field 22,608. The
first difference in the bounded boot window is Kickstart's jump at
`$C001EC` in field 58. The corrected jump takes 12 clocks instead of
14, and the next `SUBQ.B` takes 16 instead of 18 in this trace.
Removing the correction makes all 100,828 captured boot instruction
rows match 1.5.22. The current jump refill agrees with WinUAE's order
and the retained independent Kickstart timing measurement. The JMP
correction remains in place. The remaining work is to locate where
the current boot and scene phase diverge from WinUAE. The private
control package and traces are under `stop-v2-stock-audio/jmp-control/`.
[WinUAE cycle-exact absolute-long JMP](https://github.com/tonioni/WinUAE/blob/6030/cpuemu_13.cpp#L42745-L42781).

A cold WinUAE repeat with seed `1796215821` disables warp for each
of the two sampled visual windows. All 41 consecutive viewports
around reference field 15,000 match the native replay three fields
earlier. All 41 around 25,000 match six fields earlier. The two
same-field image differences are phase shifts across those windows.
The offsets differ across scenes. Waveform alignment and the origin of
the phase shifts remain open. The raw images, full PCM, hashes and
comparisons are in `artifacts/demo-accuracy/hardwired/stop-v2-stock-audio/`.

A cold reset comparison with the same PAL OCS profile and Kickstart
image places the first observed phase difference in the ROM countdown
at `$FC00DE`/`$FC00E0`. Across three beam checkpoints CopperScreen has
performed 719–720 more decrements. Across six later checkpoints of the
ROM memory clear at `$FC060E`/`$FC0610`, its write pointer is ahead by
2,328–2,332 bytes. Advancing the board by 12,962 CPU clocks before
releasing the guest CPU in an external diagnostic aligns the countdown
within one decrement and all six write pointers within 24 bytes. By
the first track-zero read, the two native runs arm the same 7,358-word
transfer at field 194, raster 46, CCK 178 and spindle bit 64,855.
All 18 monitor records around the read agree on beam position, guest PC,
drive position and DMA state. The board clock is 250 clocks apart at
each of these records.

With the same disk-swap and input schedule, the diagnostic run reaches
the silent `$03D308` ending at field 42,000. Its full callback tracker
and eight sampled viewport images are byte-identical to the ordinary
run. The two sampled scenes still lead the unwarped WinUAE capture by
three and six fields. The five callback fields are unchanged and each
measurable cue moves by at most one 48 kHz sample relative to the
soundtrack. The early `$C2E000` cue still leads by about 80.2 ms and the
closing cues by about 60.2 ms. The tested startup phase accounts for the
early ROM alignment. The later display and audio timing still require
investigation. The captures and comparison scripts are under
`stop-v2-stock-audio/cold-reset-anchors/`.

A follow-up uses the same engine, CPU package, media and input schedule
to isolate the drive contribution. Around the first quiet passage, the
default run and the drive-input control both follow the 12 recorded
WinUAE tracker words through field 7,569. At field 7,570 the reference
music counters have stopped advancing. CopperScreen continues to update
them through field 7,582. Measured from the first audible sample, the
first song leaves its final active signal about 260.3 ms later in both
native runs. Applying the reference's parked spindle position and
estimated READY delay to the load during that quiet passage leaves the
second song's `$C64DB6` callback at native field 9,124 in both runs.

Two cold WinUAE runs with identical settings apart from the seed move
the preceding track 87 transfer completion from raw field 7,469 to
7,483. The native monitor also observes completion in field 7,483.
From the following motor-off write to the next motor-on write,
CopperScreen takes 13,693,984 CPU clocks. The two WinUAE intervals
differ from that by fewer than 1,000 clocks. The original seed
reproduces all 34,261 tracker rows of the continuous audio capture.
The alternate seed moves the measured late callback fields by 14–15
fields. WinUAE varies the modeled READY delay at each motor start.
[WinUAE drive motor timing](https://github.com/tonioni/WinUAE/blob/6030/disk.cpp#L1865-L1875).

Matching the recorded spindle position and estimated READY delay for
the load before `$C78F34` moves that callback two fields later and
reduces the closing cue lead from about 60.2 ms to about 20.2 ms.
Controlling only the penultimate load moves `$C2E000` one field later,
and the closing cue fields agree with the default replay. Applying the
recorded drive inputs at all three loads brings all five measured
callbacks within 0.14 ms of the calibrated soundtrack. The first
exact credits and final-image crops align within 0.14 ms after applying
the two-field screenshot delay measured by the separate screen fixture.
All three controls reach the silent `$03D308` ending at field 42,000
and preserve the roughly 260 ms soundtrack offset across the first
quiet passage. These runs constrain the effect of drive input on scene
timing. Exact timing for the default disk model and physical drive
behavior remain open. The captures and comparisons are under
`stop-v2-stock-audio/current-drive-controls/`.

### MC68000 memory MOVE to an absolute-long destination

An earlier Hardwired window compares native field 18,478 with WinUAE
field 18,480. Of the 320 paired CPU transfers across rasters 307–312,
318 occur seven or eight CCK earlier in CopperScreen. One `MOVE.W
(A2)+,$C76F54.L` at `$C786B2` also swaps two bus operations. The older
Copper68k fetches `$C786B8` at raster 311 CCK 29 and writes `$0003` at
CCK 31. WinUAE writes at CCK 37 and fetches at CCK 39. The scene phase
difference is already present before that instruction.

The shared CPU core extends its existing post-write refill sequence to
MC68000 byte and word MOVE with a memory source and an absolute-long
destination. These forms use the queued low address word for the write,
sample IPL at write completion and then refill both instruction words.
The six new regression cases exercise a waited successor fetch across
the three interpreter dispatch paths. All six reproduce the early
fetch before the change and pass with it. The focused CPU suites pass
904 tests. The CopperScreen production build succeeds and the engine
diagnostics with the private package pass 1,720 tests with seven
optional skips.
[WinUAE byte MOVE sequence](https://github.com/tonioni/WinUAE/blob/6030/cpuemu_13.cpp#L16955-L17005)
and [WinUAE word MOVE sequence](https://github.com/tonioni/WinUAE/blob/6030/cpuemu_13.cpp#L29853-L29915).

The corrected Hardwired trace writes `$C76F54` at CCK 29 and fetches
`$C786B8` at CCK 31. Both now lead the corresponding WinUAE transfers by
exactly eight CCK. The later VERTB and its three changed PCM values
relative to Copper68k 1.5.24 retain their previous behavior. Their cause
is outside this write/refill correction.

The local `1.5.25-dev.absolute-move-refill.1` package completes Hardwired
at field 42,000, in the silent `$03D308` loop. All 42,000 sampled output
checksums and all 425 checkpoint files match the preceding development
package. Rampage reaches its existing credits checkpoint at field
38,028, with all 38,028 sampled output checksums and all ten endpoint
files matching the preceding run. The app still references published
Copper68k 1.5.24. Evidence is in `irq-prehistory/` and
`absolute-long-move/` under the stock-input capture.
[Shared CPU correction](https://github.com/ilehtoranta/CopperMod/commit/50239ab7662e475fcd683dc351e8114b5cea150f).

## Storage benchmark follow-up, 2026-11-07

- **LWA-HDF-002 — repaired synthetic read-ahead stream resumption:** after a
  metadata detour, a hit in retained payload could leave background prefetch on
  the abandoned metadata stream. A cached successor could also stop resumption.
  The shared timed-drive model now redirects out-of-stream hits, skips retained
  successors and protects them while filling free space. A failing-before
  regression observes the next fetched sector; the focused allocation check
  passes with zero managed bytes. All 1,323 Lightweight diagnostics pass, with
  seven optional skips. The canonical clock, profile parameters and bus timing
  are unchanged. See [the model contract](TIMED_STORAGE.md) and the
  [CopperFS comparison](../../../CopperFS/docs/kickstart-ffs-hdd-cached-followup-2026-11-07.md).
  This qualifies a synthetic-model correction, not physical HDD/Gayle accuracy.
- **LWA-HDF-003 — OPEN: unchanged-control timing variation:** the CopperFS IDE
  rerun records one original-FFS control workload (Kickstart 3.1, 2 MiB Chip plus
  8 MiB Fast, HDD, 512 B) 1.108% different from the earlier run, with matching
  ROM/handler/probe/payload/timing identities and the same engine/harness hashes.
  The three trials agree within each run; other original controls differ by at
  most about 0.04%. The cause is not established. Preserve the records in
  `CopperFS/artifacts/ffs-ide-regression/qualified-analysis/audit.json` and
  reproduce with fixed RTC input and a hashed, fixed-timestamp boot ADF before
  attributing this difference. Small performance changes of this scale remain
  inconclusive; it is not evidence for changing CPU or device timing.
