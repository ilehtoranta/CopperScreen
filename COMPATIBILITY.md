# CopperScreen compatibility investigations

These results apply to the media and configurations listed below. No physical
Amiga was tested. See the [engine issue register](docs/engine/ISSUES.md) for
unresolved emulation issues.

## Aladdin (AGA), Prodigy +3 trainer - crash before the trainer menu

**2026-12-29 - Confirmed trainer startup defect.**

**Test setup.** The 901,120-byte disk 1 ADF of the 1994 Virgin AGA
release with the Prodigy crack and +3 trainer, SHA-256
`6E76BEBAE7ABD6F453D09762EDBFB99A45BFC9163F065E40C41726C1E0D3732F`,
was cold-booted read-only on a PAL A1200 (68EC020, Alice/Lisa, 2 MiB Chip
RAM, one DD drive). CopperStart Mini 1.2, ROM SHA-256
`5E1BB241D68DD1B664808B5400C27393D9EE2E7E4DC167FB14B5ED583DDA85C5`,
crashed before the trainer menu. Stock Kickstart 3.0 (39.106) reached
the menu with graphics and sound.

**Cause.** After the disk loader has finished, the trainer calls
`FindTask(NULL)` at `$611F6`. Both ROMs return an ordinary Exec Task
(`NT_TASK`), not a DOS Process. The trainer nevertheless accesses
`pr_CLI` at offset 172, outside the 92-byte Task structure, at
`$6120C`. The unowned field happened to contain a nonzero value under
Kickstart 3.0, but zero under CopperStart Mini. On the latter, the
trainer incorrectly takes its Workbench startup path, calling
`WaitPort()` and `GetMsg()` on a nonexistent Process message port at
offset 92. The invalid list links cause `GetMsg()` to overwrite the
ExecBase pointer at address `$4`. Its subsequent `OpenLibrary()` call
jumps through the corrupted base and execution fails.

**Confirmation.** A debugger-only change to the condition flag at the
branch at `$61210` selected the non-Workbench path. The trainer menu
then appeared with sound under the same Mini ROM. Neither the ROM nor
the disk image was modified. This confirms the trainer's invalid
structure assumption, not a disk-loading defect.

**Scope and workaround.** The unmodified tested Prodigy +3 edition
does not start on Mini 1.2. Stock Kickstart 3.0 reaches the trainer
menu, but first-level gameplay was not verified. Other disk editions,
including original retail media, remain untested. No change to Exec
message-port semantics is recommended for this trainer defect.

**Development ROM retest (2026-12-29).** CopperStart now places the
actual initial Exec Task immediately before its installed library vectors
in the reserved system arena, without changing FindTask, the Task's
type, or message-port semantics. The trainer's out-of-structure read
therefore sees nonzero vector data rather than stack contents.
With the unmodified Prodigy +3 disk 1 and matching disk 2
(SHA-256 `E152124BD37251E9AF657AA9F8E48D5AA4F4965DEC58C02658BE589896085F06`),
both new development builds reached the trainer, the game's title menu,
and the first controllable level with graphics, audio and joystick input
on the same PAL A1200 profile. Mini SHA-256:
`2393E58CBA393649D06F189E1C809EE7D53DE6591245789146A5492B05DD0360`.
Full pair SHA-256:
`55A924A18A59130F47674854FA0D0B39A0569CA4EF6046854418049D4D72E731`.
This is a startup and short gameplay test, not a complete playthrough.
The released Mini 1.2 image and original retail edition were not
requalified.


## Personal Paint 7.1c — DataTypes loading and CRYPT passwords

**2026-12-19 · Guest installation and application behavior.**

**Test setup.** Personal Paint 7.1c on a writable HDF with Workbench 3.1
components, PAL Alice/Lisa, 68EC020, 2 MiB Chip RAM and 2 MiB Fast RAM.
The CopperStart Full development ROM had SHA-256
`C590608AEE148A1A87A241CB2C95D51913087752167F66B50B9398D8D72E6114`.

**DataTypes.** Auto opened a saved ILBM triangle, but selecting DType
explicitly failed. The ILBM descriptor was registered. The guest loader
then looked for `LIBS:datatypes/ilbm.datatype`, while the classes were
installed only under `CLASSES:`. Making the matching Workbench
`picture.datatype` and `ilbm.datatype` files available under
`LIBS:DataTypes/` fixed the load. With the pointer aligned, the entire
screen matched the Auto result.

**CRYPT.** Different single-character passwords reopened the same picture
after a cold boot. The guest received distinct characters, but Personal
Paint's own routine produced the same one-byte key. For a reproducible
load test, save with a seven-character test password, preserve the disk
writes and cold boot before reopening. The correct password restored the
saved screen exactly. Changing one character produced “Decryption impossible.”

## Meltdown / Excellence–Absence — red streak on the greetings screen

**2026-12-18 · Confirmed demo defect.**

**Test setup.** Cold boot a read-only copy of
`Meltdown (1991-01)(Excellence - Absence)[h BTTR].adf` on a PAL OCS A500
(68000, Agnus 8371, 512 KiB Chip + 512 KiB Slow RAM, stock Kickstart 1.3).
The tested 901,120-byte ADF has CRC32 `99777B30` and SHA-256
`6C158F1BD6800263B741754F8BF918724708768876CEDFDDEB6ED7A43873D9EE`.

**Symptom.** A red streak extends left from the rotating star for one
displayed field (CopperScreen field 5934 with DF0 only), across rows 99–117
of the star bitmap. This is separate from the temporary gap in the blue
greetings text.

**Cause.** The demo adds the horizontal offset to an address with `ADD.W`.
When the low word wraps at a 64 KiB boundary, the high word is unchanged.
Two outline segments go to `$020008` instead of `$030008` (word-aligned
DMA addresses). The pre-fill outline is already missing an edge. On row 99
its edges are at x=111, 190, and 194 with the fill region beginning at x=32.
The descending exclusive fill (`BLTCON1=$0012`) correctly toggles at each
edge and remains on to the left boundary when the edge count is odd.

**Why drive configuration matters.** Kickstart's filesystem startup
retained another 19,112 bytes of Chip RAM with an empty DF1 connected
(five `$220` allocations plus `$4008`). That shifted the demo and its
star buffer by `$4AA8`, from `$02F7B6` to `$03425E` for the buffer.
The same addition did not cross a 64 KiB boundary in the latter layout.

| Cold-boot configuration | CopperScreen |
| --- | --- |
| DF0 only | Streak in displayed field 5934 |
| DF0 plus connected, empty DF1 | No streak at the corresponding point in the effect (field 5990) |

**Confirmation and workaround.** A diagnostic changed the demo's `ADD.W`
to `ADD.L` in guest RAM for one field, then restored it. Both segments
landed at the intended address, and the streak disappeared. To avoid the
symptom without modifying the ADF, cold boot with a second drive connected
and leave DF1 empty.

## Lethal Formula / Cult — garbled opening logo on OCS Agnus

**2026-12-18 · Confirmed Agnus dependency in CopperScreen.**

**Test setup.** The 1991 party-version ADF, SHA-256
`67691E736E4AEFED14CC764C705648DC0D1DF0312B349CDC7BC08DD894481FCC`,
was cold-booted read-only with one floppy drive on a PAL A500 (68000,
8362 OCS Denise, 512 KiB Chip + 512 KiB Slow RAM). Only the Agnus
(8371 versus 8372A) and the original Kickstart (1.2 versus 1.3) varied.
CopperScreen [`5f2cc14`](https://github.com/ilehtoranta/CopperScreen/commit/5f2cc141536c469fa06e05c2121d63692c7d8a93)
showed the same result for both Kickstarts. OCS Agnus produced colored
horizontal noise where the opening Cult logo should appear. ECS Agnus
displayed the logo and its reflection.

**Cause.** In CopperScreen's field 2130 traces, `CDANG` was set.
Immediately after writing `COLOR31`, the demo's Copper list issued
two `MOVE`s to `$DFF000`. OCS Agnus stopped at the first one and
left `BPL1MOD` and `BPL2MOD` at `$0088`. ECS Agnus accepted both
and reached the intended `$00A0` and later `$FF10` writes to both
bitplane modulos.

**Workaround.** Use a PAL A500 profile with ECS Agnus (8372A).
OCS Denise is sufficient.

## Major Motion — corrupt title and attract graphics with Kickstart 3.1

**2026-12-15 · Confirmed game defect.**

**Test setup.** The 901,120-byte Major Motion (1988, Microdeal) ADF,
SHA-256 `3DBA00F0525C3599ED530C359469FF4E6D7555CDA3B752D2D95E84AA02FD756E`,
was cold-booted from one read-only DD drive on a PAL OCS A500 (68000,
8371 Agnus, 8362 Denise, 512 KiB Chip + 512 KiB Slow RAM). CopperScreen
[`e86e0b8`](https://github.com/ilehtoranta/CopperScreen/commit/e86e0b8458bff1013003a2e582e0703efb4bbf6d)
showed clean title and attract graphics with stock Kickstart 1.3 (34.5)
and corruption with stock Kickstart 3.1 (40.63, A500/A600/A2000).

**Cause and confirmation.** The game sets `BPL1MOD` but never initializes
`BPL2MOD`, the end-of-line stride adjustment for even bitplanes. It
inherits `$0000` under Kickstart 1.3 and `$FFFC` (-4) under 3.1 in the
tested runs. In controlled register tests, setting `BPL2MOD` to zero under
Kickstart 3.1 restored the title pixel-for-pixel and cleared the attract
scene. Forcing `$FFFC` under Kickstart 1.3 reproduced both symptoms without
altering the ADF.

**Workaround.** Use stock Kickstart 1.3 for this ADF. Separately, the
shipped itch.io CopperScreen 1.3.0 Windows package with CopperStart Full
on PAL A500 was verified through boot, driving, and scoring. The test
covered only part of the game and did not include the GitHub Mini package.
