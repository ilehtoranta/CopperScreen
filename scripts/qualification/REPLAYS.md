# Native replay record

These are bounded PAL replays on the Lightweight interpreter. A pass covers
the boot, checkpoints and inputs below. It does not imply completion of a
whole game. See the [build and test record](README.md) for the source, tested
environment, other machines and limitations.

## Private inputs

Keep media outside the checkout. The default library is `D:\DATA\Images`.
Use `--media` to change it. The source links identify editions. No download
or installation is part of the proof. The archive SHA-256 values below are
for the original containers. The verifier checks the actual ADFs, ROMs,
disc tracks and, where used for track positions, CUE sheets against
[the firmware and floppy manifest](qualification_media.py),
[the disc tracks](cd32-tracks.json) and the [scene definitions](verify-title-regressions.py).

| Library subfolder | Source and edition | Layout |
| --- | --- | --- |
| `Games\AGA` | [Amiga Museum](https://amigamuseum.emu-france.info/Fichiers/ADF/S/), Sleepwalker, Ocean 1993 AGA Comic Relief, disk 1 marked `[cr FLT]`, no alternate tags | Four individual ZIP files with one 901,120-byte ADF each |
| `Demos\OCS` | [Ghostown, Spooky Town fixed, Xenium 2026](https://files.scene.org/view/parties/2026/xenium26/demo_amiga/amiga_demo_ghostown_spooky_town_fixed.zip) | Fixed release ZIP with one DD ADF |
| `Games\CD32` | [Redump](https://archive.org/details/REDUMP_Commodore_-_Amiga_CD32), Brian the Lion (Europe) (En,Fr,De,It) (Gameplay CD-ROM) | MODE1/2352 then 28 audio tracks |
| `Games\CD32` | [TOSEC ISO](https://archive.org/details/noaen-tosec-iso-commodore-amiga-cd32), Gods (2015-12-31)(Renegade)[f www.cd32.co.uk] | Single MODE1/2048 ISO and CUE |
| `Games\CD32` | [Redump](https://archive.org/details/REDUMP_Commodore_-_Amiga_CD32), Cannon Fodder (Europe) | MODE1/2352 then MODE2/2352 |
| `Games\CD32` | [JOTD's 2018 Gods conversion](https://www.amigafrance.com/forums/topic/gods/), saved as `Gods (2018)(JOTD)[CD audio].zip` | ISO, CUE and ten MP3 tracks in ZIP |

For the extended probes, use an extracted subfolder with the exact title
above for each Redump disc and the 2015 Gods. Keep CUE line endings and
track names. The startup check can read Brian directly from its original
ZIP. Both Redump ZIPs use Zstandard (method 93). Keep the 2018 Gods in
its ZIP for the CD audio proof.

| Container | SHA-256 |
| --- | --- |
| Sleepwalker 1 | `fe4ba6b7c3e3d3db0b3be8b01092208d62ca660afe722556d394e2c0d5b8179f` |
| Sleepwalker 2 | `7929986e3674b3fded9b1eb7a379b28292551f95cc344db66559ee5b1f1979c3` |
| Sleepwalker 3 | `23832ee220d0e7d7db15f1f91080573df2a0393dc48f1d0146a84da274d88dc6` |
| Sleepwalker 4 | `27b8c0b1dea5be209d5b8e1811c66a3f71b624e6d7693a8337a3fe486a77d666` |
| Spooky Town fixed | `7b740f5c3d556ec2c377b9934be8c1ba99f02b1c87d1e32be090561df86cafa2` |
| Brian the Lion | `625f561cd0f3cf979c9ac8bfa245ef965d0c8562c9cd29ff3ba59be06446ffb6` |
| Gods 2015 (7z) | `007352e1b0cff7c9f846b4b2b77a90011c8d3a136824b4359c2c6857a8f24133` |
| Cannon Fodder | `5fa64d91116389d1223710d2642014d618ea84205edf140511ec4c12809b85ca` |
| Gods 2018 | `ed7d6b3319922b905ae2e245d2f0a386994dcc8b99f28ba45d8bebb9c6cd3e4f` |

## Check startup

Set `$runner`, `$roms`, `$kick13`, `$media`, `$q` and `$work` as in
[the qualification guide](README.md#local-replays). Give each invocation
a fresh output directory. The programs retain input scripts, local RAM
dumps, pictures and private saves there. Choose only the scene names you
need to reduce space. Do not publish these directories.

```powershell
$local = @('--runner', $runner, '--media', $media, '--roms', $roms, '--kick13', $kick13)
python "$q\verify-title-regressions.py" @local --directory "$work\startup" startup
```

The **startup** check stops at the Sleepwalker moon over the city (4500),
the Spooky Town title on OCS and ECS (1250), Brian's title (2808) and the
Gods CDXL intro (1758). It checks each complete picture against the
previously verified run and requires full field completion. Brian uses a
new, private EEPROM. See [the save menu note](#brian-the-lion) for the
first launch. No extended gameplay is required for this check.

All five startup pictures matched with the original library paths and
the licensed ROM key. This run used the compressed Brian disc directly.

| Startup | Field | Runner output |
| --- | ---: | --- |
| Sleepwalker AGA | 4500 | `11D5DD5BB283CDB5` |
| Spooky Town OCS | 1250 | `9456FD9F8E6EA30C` |
| Spooky Town ECS | 1250 | `BB45C4F0E16EA5A0` |
| Brian the Lion | 2808 | `4E7660EE31200D31` |
| Gods | 1758 | `6127CB14C707A365` |

## Optional diagnostics

Use the following individual scenes only when investigating a change.

```powershell
python "$q\verify-title-regressions.py" @local --directory "$work\titles" sleepwalker spooky-ocs spooky-ecs brian gods gods-cartridge gods-level-three
python "$q\verify-title-regressions.py" @local --directory "$work\movie" cannon-fmv cannon-stop cannon-stock
python "$q\verify-cannon-mpeg.py" --media $media --reference "$work\reference" --replay "$work\movie"
python "$q\verify-machine-states.py" @local --directory "$work\audio" cd-audio fmv-game
python "$q\verify-cd32-seeks.py" --runner $runner --media $media --roms $roms --directory "$work\seeks"
```

[NativeProof](native_proof.py) runs a fresh process for each segment. Use
the standard speed drive. Inputs in the [scene script](verify-title-regressions.py)
and [floppy manifest](qualification_media.py) refer to emulated fields,
independent of host presentation rate. Field numbers below are one-based.

## Desert Dream on PAL OCS

Use the [1.4.0 reference](../../CopperScreen.Lightweight.Tests/Workloads/desert-dream-1.4.0.json)
for this case only. The media directory must contain
`Desert Dream (Kefrens).zip` with both disk images named in the manifest.
Use a fresh output directory and the native Kickstart 1.3 ROM.

```powershell
dotnet build CopperScreen.slnx -c Release
python scripts/native_regression.py run --cases desert-dream --rom "$rom" --media-root "$media" --output "$out" --baseline CopperScreen.Lightweight.Tests/Workloads/desert-dream-1.4.0.json
```

The September six-case baseline is preserved. The release comparison used
v1.3.1 (`87c1b2d`), `a9372b5` and a diagnostic copy of the latter with only
`LightweightCopper.cs` restored from v1.3.1. On the 8371, commit `749bfdd`
allows a blitter-dependent WAIT to wake when the blitter finishes its main
work. The queued final destination write still owns its bus slot. The old
path held WAIT until that write drained. The synthetic
`CopperBfdWaitPreservesLastWriteAndFetchesAtTheFittedSlot` check covers both
8371 and 8372A fetch placement and verifies every destination word.

Across 72,000 fields the first end-of-field PC difference was at 23,850.
Full PCM hashes differed on 79 fields starting at 23,922. The runner's
sampled output differed on 17 fields starting at 24,725. Every one of
these fields differed in PCM and matched in full framebuffer SHA-256.
The cumulative output changed from `89244BE8A45E26B3` to `35BD01E01FD2A528`.

Full framebuffer hashes across the same 72,000 fields also exposed two
changes outside the runner's pixel samples. At 908 × 313, field 43,699
differed at 6,184 pixels and field 43,923 at 5,424 pixels, within rows
256–304. The following field matched in each case. Reverting just the
WAIT change restored both pictures and every recorded end-of-field PC,
PCM hash and per-field sampled output to v1.3.1.

The reference checks the normal and scalar summaries and all 365 checkpoint
files. The files, final cycle, CPU and hardware checksums matched v1.3.1.
The extra per-field probes ran only in diagnostic copies. The standard
1,000-field capture interval does not cover those two transient pictures.
This is a release compatibility control. Exact agreement with physical
hardware remains unverified.

## Sleepwalker AGA

The four disks booted on a 68EC020 with 2 MiB Chip RAM, Alice, Lisa and
Kickstart 3.1 (40.68). Pressing fire through the menus reached the level.
At field 7500 the Copper programmed DIWSTRT/STOP `$2E91/$00A1`, DDFSTRT/STOP
`$0040/$00BC`, BPLCON0 `$3200` and zero modulos. The 16 lines from 46
through 61 have 17 words on each of three planes. The first pointers were
`$0F7196`, `$0F73B6` and `$0F75D6`. Every pointer advanced by 34 bytes
per line including the last fetch at CCK 200, 196 and 198 respectively.
The verifier reconstructed 272 pixels per line using the actual DMA words
and executed palette changes, checked every output sample and both black
edges, then found seven planes on line 64. The frozen replay already
passed this scene. The 12,500-field output hash stayed the same.

## Spooky Town

Booted hands-off with Kickstart 1.3, first on the A500 OCS control and
then with 8375 Agnus, ECS Denise, 1 MiB Chip RAM and no Slow RAM. In the
reference, OCS reached the ending and ECS lost the picture and failed
to finish. The ECS fetch count for BPU=7 was wrong. The corrected
non-AGA path transfers four planes while preserving the two static data
latches. On both machines the trace at field 5000 has BPLCON0 `$7A00`,
BPL5DAT `$7777`, BPL6DAT `$CCCC` and no fifth or sixth fetch. Both HAM
scenes (5000, 10250), ending (17750) and final frame (21000) passed the
picture checks. The OCS control retained its original hash.

## Brian the Lion

The original mapping left the game at the map when the script pressed
Red. The guest sampled the wrong serial bit. The fix latches the buttons
on entry to serial mode and shifts them in the [pad's order](https://www.mrdictionary.net/PSCD32/diary/sites/CD32Gamepad_gerdkautzmann_de.html).
Both ports were exercised across all 128 button combinations. No level-six
interrupt workaround was needed.

The original ZIP failed to mount before Zstandard support. The ZIP and
extracted CUE now produce identical signal records for all 2,808 fields
of startup. Both have the same title picture and output `4E7660EE31200D31`.

On a stock 40.60 CD32 the title and patterned separator matched at 2808
and 7196. The player reached the jungle, went left and right, fell and
respawned. The marker moved through x=672, 628, 572, 1128, 964, 976 and
544. The check covers the entire outer border of those seven pictures,
blitter activity and sound in fields 7700–9000. The independent Lisa
border-blanking tests exercise [BRDRBLNK](https://www.amigawiki.org/lib/exe/fetch.php?media=de%3Aparts%3Aaa_lisa_specification.pdf).
Those sampled pictures already had clean borders before the blanking fix.

- **Empty EEPROM.** The guest reported RAM FULL for the save slots on
  first launch. Three Down presses at 4050, 4160 and 4270 selected Game 4
  (No Save). The same gameplay checks passed. This remains a visible limit.
  The game reads again roughly 0.85 ms after a page write. The
  [24C08](https://ww1.microchip.com/downloads/en/devicedoc/21081g.pdf)
  does not acknowledge while programming. The exact write time on this
  board is unmeasured. The emulated write interval remains 5 ms.
- **Persisted EEPROM.** Two 1600-field starts initialized the guest's
  save area. The third start read all three slots. Retrieving the cold
  slot in a new process preserved the more recent 1024-byte NVRAM file.
  A separate export matched the cold bytes. Previously the runner could
  overwrite the later file on exit from a restored session.

## Gods

**2015 stock disc.** The unmodified ISO SHA-256 is
`3d20151840bb8668e8c29e62002cc0ef9defa7646472931c5aab95bdfe73649a`.
The opening is [CDXL](https://www.indieretronews.com/2015/12/gods-full-blown-amiga-cd32-release-with.html),
with 320 × 180 HAM8 pictures and audio. For fields 1758, 3758, 6758,
8758, 9758 and 10758, the verifier decoded the corresponding source
pictures 120, 318, 615, 813, 912 and 1011 directly. All 180 lines matched
on every picture. At 3758 the fetch mode changed from 0 to 3 with
BSCAN2 clear. Each plane fetched six 64-bit words and advanced 320 bytes
per line. Sound and the field 16250 game picture passed. Fitting the
FMV board gave the same six pictures and game checkpoint. Only two
firmware probe accesses reached the cartridge. This edition never played
an MPEG stream in that run.

**Stock level three.** A separate run from power-on used only [port 1
input](gods-stock-three.txt) and the unmodified disc. The replay checked
35 sets of level, reserve lives, position and health observations. The
level word was 2 at field 56356 and 3 at 135902. Health reached zero at
137069. A reserve life was consumed at 137126. Health recovered to 24 by
137255. The player moved from (64,48) to (288,208). There was audio DMA at
137490 and PCM peaks over 1000 in 93/100 fields before the life change,
146/200 immediately after and 234/397 later. Sound and movement continued.
This is the longest optional diagnostic, invoked separately.

```powershell
python "$q\verify-title-regressions.py" @local --directory "$work\full-gods" gods-stock-three
```

**Shorter level three fixture.** The factory score table contains no passwords. The
[fixture generator](verify-title-regressions.py) stored one four-byte
password entry in `hiscores.bin` on a private copy and checked both hashes.
The executables are unchanged. The resulting ISO SHA-256 is
`ff396b499f1b0e3e09e3b6f91a95e9f51e69cec5ffa95634ab2b368a8c31a2fe`.
The input script used the game's MGB entry screen, left the shop and
played through a death. This tests the death sequence without playing
levels one and two. The level word at `$1D4` stayed 3. Reserve lives at
`$224` went from 2 to 1 by field 9350. There was audio DMA at 9400.
Counts of fields with PCM peaks over 1000 were 71/100 before death,
182/200 immediately after and 171/400 later. Animation and sound
continued through 9950. The reported Paula hang did not reproduce.

**2018 CD audio.** A separate stock CD32 replay reproduced a resume
error in every one of 50 PCM fields at the menu. A random MP3 seek can
omit earlier reservoir and synthesis data. With sequential reconstruction
the menu (2950 + 50) and first level (4450 + 80) each matched after a
fresh-process restore. The two paths test ZIP auto-selection and an
explicit CUE entry. They exercise CD audio independently of MPEG video.

## Cannon Fodder and the optional cartridge

This disc supplies the game proof for the [FMV board](../../CopperMod.Amiga.Lightweight/CD32.md).
Booted with both 40.60 ROMs, first with the cartridge and then without it.
The cartridge run issued real guest commands, moved MPEG data over the
board interfaces and delivered interrupts. The movie ended at LBA 39909
on field 8772 after 4137 pictures. Playback stopped at 8773 and the game
read LBA 25655 at 8791. Before the Akiko lead-out change the sleeping
guest never received the expected completion with its data error.

Pressing Red at 8600 stopped the movie at 8601 after 4051 pictures. The
stock run had no board traffic. All three reached the title and mission
one. The pointer moved right and left at fields 19200, 19300 and 19400.
The full movie and stock runs gave x=1355, 1775, 1235. Early stop gave
1143, 1563, 1023.

**Cartridge reset.** The original implementation cleared the display to
black. The [CL450 Reset() specification](https://3dodev.com/_media/documentation/manuals/cl450_mpeg_video_decoder_users_manual.pdf)
on page 11-27 retains the current border. At field 500 the full PAL
window showed the driver's programmed `$111111`. After the movie the
same color covered fields 8773–8789, or 8601–8619 after Red. The board
then stopped overlaying the console output. The two output fingerprints
below include this correction. All movie pictures and PCM matched the
preceding cartridge implementation.

**Save during playback.** Saved at field 4420, picture 1957. The resumed
process displayed picture 1958 at field 4421, crossed the sequence ends
at 1963 and 3518 and returned to track 1. All 4,400 continuation fields
matched the uninterrupted run. Both final states had SHA-256
`69ae49b39b8a66be88bfdd22e7ea57750ce145a5afabc43f7402e272805296e6`.

The [independent decoder check](verify-cannon-mpeg.py) demuxed 12,448
packs from track two with PyAV. Across 84 picture comparisons the mean
absolute RGB error was 0.3184 levels and the largest was 9. Twelve audio
windows had a minimum correlation of 0.99932 and a constant 0.77 ms lag.
Player controls and the PAL/NTSC cue discs are covered [separately](README.md#video-cds).

## Disc timing control

The [native seek probe](verify-cd32-seeks.py) builds a private, mostly
empty disc from the 2015 boot layout and runs its own 68k program through
the resident driver. Compare the PAL observations with the
[hardware probe](https://github.com/CopperlineHQ/Copperline/tree/main/tools/cd32-probe).
At 150 sectors per second the original model took about 80 ms for +500
and 680 ms for +200000. With `cd32-data-seek-v2` the minima of three
trials for +500, +1000, +10000, +100000 and +200000 sectors were 252.70,
366.55, 579.91, 1019.91 and 1366.57 ms. A sequential 64-sector read
remained 426.57 ms. This is a fitted data-seek model. It has no new
measurements for short seeks or audio positioning. The revised transit
time moved some scene checkpoints, including Brian from 2800 and 7200 to
2808 and 7196. The original picture hashes still matched at those fields.

## Completed run fingerprints

These are the runner's 64-bit fingerprints in hexadecimal. They describe
the bounded runs above. Picture, memory, sound and interaction checks
are separate assertions.

| Scene | Fields | CPU | Hardware | Output |
| --- | ---: | --- | --- | --- |
| Sleepwalker | 12500 | `87AB2B31247FF5C4` | `C5136EBFA32BADED` | `AFBB41C4D4E98E17` |
| Spooky Town OCS | 21000 | `BAA6A83CF130B91D` | `12721B6D959F69EE` | `FD7B8177BB9005C3` |
| Spooky Town ECS | 21000 | `A13CE51B9A11CC1D` | `11371FB2D9844662` | `9248A6BCEBCC6A54` |
| Brian cold | 9250 | `89E87849BE95EC69` | `1C3A7B34B6454DA5` | `2D424F41585BDA3C` |
| Brian warm | 9250 | `89E87849BE95EC69` | `1C3A7B34B6454DA5` | `84AA2DDD03AC6D89` |
| Gods | 19500 | `0BB2CB2B9C0A6D2A` | `6D5776A9D7D75F6E` | `F1CFD9C452B92A6B` |
| Gods with cartridge | 19500 | `91C12FFBFA6F488C` | `2E98AAFC4135EBDF` | `6DA36BB3404FFD7D` |
| Gods stock through level three | 137723 | `4D2F7AE6E29E7A0F` | `8BE2F2213D97D965` | `682EBA4B3D8C0C93` |
| Gods score fixture | 9950 | `56A181A9167187BA` | `AAA0CAEA431A8D6E` | `B885210CC7955672` |
| Cannon Fodder FMV | 21100 | `5F7B00708C70B134` | `F6A19EF0B71E533D` | `F6BD0BB336FE55A9` |
| Cannon Fodder early stop | 19600 | `3C1A20F3CF2C9CBB` | `042075E58D64FA92` | `A33CA5AEFEFE22FF` |
| Cannon Fodder stock | 19600 | `A884B0196556EC93` | `EA3C66C7B3483581` | `F6F6920BC0F6A23C` |
