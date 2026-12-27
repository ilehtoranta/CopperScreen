# CopperStart standalone ROM in CopperScreen

The **ROM** row shows the active ROM for the selected Amiga model. CopperStart
Mini is available on A500, A500+, A600 and A1200 in bundled builds.
**Choose ROM…** selects an original Kickstart or a local CopperStart image. **Use built-in ROM** switches
back to Mini on these models. Recommended Kickstarts are 1.3 for A500,
2.04 for A500+ and 3.1 for A1200. For the [A600 and A600HD](../PLAYING.md#a600-and-a600hd)
use a native ROM for IDE. The verified IDE boot used 2.05 revision 37.350.
For a [CD32](../PLAYING.md#cd32-and-the-fmv-cartridge) supply console
firmware and, if fitting the FMV module, its own ROM.

The launcher and Configure Amiga share these controls and restore saved setups
for each model and ROM.

## Full desktop boot matrix

### A1200 with 4 MiB Fast RAM

The December 27 Full ROM (`4377C1BC…`) passed all seven A1200 cases on
the unchanged CopperOS disk (`B9803652…`). The 68EC020, 68020, 68030,
68040, both 68040 JIT speeds and 68060 reached the idle desktop in
348–880 fields. Set `COPPERSCREEN_DESKTOP_A1200_4M=1` for this replay
and leave `COPPERSCREEN_DESKTOP_8M` unset.

On the preceding ROM (`54F466FE…`), all seven boots stopped at
`$00FBE3EE`. The 4 MiB RAM board occupied `$200000–$5FFFFF`. The
bootstrap placed CopperHDF next at `$600000`, inside Gayle's PCMCIA
common-memory window. Its diagnostic read at `$604000` returned
`$FFFFFFFF`. The fixed bootstrap keeps I/O boards out of that window
on the A1200. All seven replays retained the RAM bank and read
`$90001000` at `$E94000` on the controller mapped at `$E90000`.

### 8 MiB Fast RAM fix

On December 27 the Full ROM (`54F466FE…`) passed all 139 previously
failing 8 MiB CopperHDF boots on the unchanged disk (`B9803652…`).
The replay matched the original configuration keys exactly. It covered
48 A500 PAL, four A500 NTSC, 80 A500+ and seven A1200 cases. The desktop
reached the idle home view in 352–1,080 fields.

The old bootstrap stopped enumerating boards when the RAM window filled.
The new bootstrap places eligible 64 KiB Zorro II I/O boards in the
seven slots from `$E90000` through `$EFFFFF` if the ordinary window is
full. Each replay confirmed the 8 MiB bank at `$200000` and CopperHDF
at `$E90000`. Set `COPPERSCREEN_DESKTOP_8M=1` for the focused replay
using the command below. Leave it unset for the full sweep. A600 uses
IDE and is excluded from this focused test. The other configurations
in the historical matrix have not been requalified by this replay.

### Original desktop sweep

The December 26–27, 2026 run used the previous Full ROM (`F2B20078…`)
and CopperOS FFS disk (`B9803652…`). The external Full launch path with
one writable DH0 disk preserved the same 1,448 configurations as the
floppy matrix. Each session used its own fresh disk copy. This covers
guest startup through the Lightweight session. The managed desktop menu
has separate preset restrictions.

| Profile | Native desktop ready | Configurations |
| --- | ---: | ---: |
| A500 PAL | 434 | 498 |
| A500 NTSC | 19 | 24 |
| A500+ PAL | 734 | 830 |
| A600 PAL | 0 | 12 |
| A1200 PAL | 70 | 84 |
| Total | 1,257 | 1,448 |

All 12 A600 launches were rejected before execution by the IDE driver
requirement. Of the remaining cases, 179 timed out at 1,200 fields and
again at 2,000 fields. None had the desktop port at the second deadline.
The captured screens showed the following outcomes.

- 139 with exactly 8 MiB Fast RAM stayed at the insert-boot-disk prompt.
- 33 with only 512 KiB Chip RAM reported desktop startup failure and retained the console.
- All seven A1200 cases with 4 MiB Fast RAM had a black screen at PC `$00FBE3EE`.

These are observed symptoms. The floppy and Exec sweeps do not exercise
hard disk startup or the desktop.

To replay, stage the [pinned firmware](#pinned-firmware), set
`COPPERSCREEN_DESKTOP_REPORT` to a new JSON Lines file in an existing
directory, and run
`dotnet test CopperScreen.Lightweight.Tests -c Release -p:CopperScreenEnableCopperStart=true --filter FullyQualifiedName~FullBootsCopperOsDesktopAcrossConfigurations`.
The test checks the desktop port, open screen and window, idle task,
input worker, empty port queue and home view twice, four fields apart.
It reports every case before failing if any launch failed.

`COPPERSCREEN_MATRIX_WORKERS` controls independent sessions. Set
`COPPERSCREEN_DESKTOP_CAPTURES` to an existing directory for failure PNGs.
To resume, use a new report path and point `COPPERSCREEN_DESKTOP_PRIOR`
at the original report. Raising `COPPERSCREEN_DESKTOP_FIELDS` from the
default 1,200 to 2,000 also retries earlier timeouts. The new report
contains only the cases run on that invocation.

## Pinned firmware

Mini retains the December 20 build from CopperStart `f5fec34d` with the
`TypeOfMem` header fix. The December 27 Universal Full build uses CopperStart
`89d4fec6034da09397cbbf3c996b7180dbf9a6a2` on local branch
`codex/full-aga-4m`. It extends the Zorro II I/O placement in `d496d193`
to avoid the A1200 PCMCIA window. Make this revision available to builders
before distributing the updated bundle. The other input revisions are
CopperSharp68k `917c4af4d`, CopperFS `b2e92ed` and CopperOS `cfc05e9`.
The [Mini 1.1 digest](../CopperScreen/Firmware/CopperStartMini.sha256)
and [Universal Full 1.0 manifest](../CopperScreen/Firmware/CopperStartA1200.json)
identify the images. Full uses the same bytes for the bundled desktop, floppy and CD32 resource
(`CopperStart-A1200.rom`) and the WHDLoad bundle (`CopperStart-Full.rom`).
The HDF and WHDLoad guest modules retain their own pins.

Full's boot Intuition V33 publishes the NUL-terminated ID `CSBoot:1` in
`lib_IdString`. The [updated disk](../CopperScreen/Firmware/CopperOsA1200.json)
uses this exact ID to recognize the replaceable library. Replacement also
requires zero open clients and an empty `IntuitionBase.FirstScreen`. The
identifier is an ownership convention, independent of vector count, private
storage and library name placement. Older unmarked Full ROMs cannot launch
this disk. CopperHome and Desktop name the updated residents by digest.

Stage the enabled build with
`scripts/prepare-copperos-bundle.ps1 -CopperStartA1200Rom <new-full> -CopperOsHdf <pinned-disk>`.
To convert a pinned RC2 or Intuition71 seed, build the Full ROM first.
In CopperStart run `build/Build-CopperGuiOwner.ps1 -ArtifactRoot <fresh-directory> -CopperSharpRoot <compiler-checkout>`
using CopperSharp68k `917c4af4d`. Pass the resulting `-CopperGuiOwner <fresh-directory>/CopperGuiOwner.bin`
to the staging script with a separate output directory. It links the
compiled guest routine into the existing file and verifies the whole disk.
Set `COPPERSCREEN_INTUITION71_HDF` to an unmodified Intuition71 seed to
exercise both previous disk migrations in the desktop suite.
Existing managed writable disks from these releases receive
the three recognized files with a full backup. Read-only disks, disks with
snapshot journals and customized system files are left untouched and may
still report a startup failure until upgraded.

On 2026-12-23 the pinned Mini and Full images each passed 1,448 physical
RAM boots and 1,448 Exec memory boots in the Release build with CopperPlay
0.1.0. All four reports covered the same distinct configurations per image,
including 522 A500, 830 A500+, 12 A600 and 84 A1200 combinations.
With both A501 slow RAM and Zorro II Fast RAM, Exec now classifies the
slow bank's 32-byte header as public Fast memory. The header stays outside
the allocation range. See [the replay commands](#floppy-boot-and-memory-tests).
These results cover boot and memory management. Historical game and
WHDLoad results apply to the firmware recorded in those reports.

## ROM identification

Rescan the ROM library after replacing an image. The library and settings
read the product version and UTC build date from CopperStart format 1
at reset-bank offset 8. Mini has a 512 KiB image with `CSMI`. Full has
a 1 MiB image with `CSFL` in the second bank. See the CopperStart README
for the byte layout. Older Mini images appear as legacy. Older Full images
remain usable through the existing CopperStart setup without a version.
Choosing Mini or Full in the picker, ROM library or floppy launcher keeps the
selected A500, A500+, A600 or A1200 configuration. The same applies to
`--rom` and `--kickstart` with a native machine profile. Without a profile
the default machine is used. Neither image forces an A1200. CPU upgrades,
RAM, RTC, video standard and floppy layout follow the usual machine limits.
Guest support for a particular configuration depends on the ROM build.

- Mini boots floppies. Selecting it disconnects hard disks and shared folders.
- Full maps the first 512 KiB as the extension and the second as the reset
  ROM, with zeroed Chip RAM at power-up. One compatible HDF can stay attached.
  Shared folders, A600 IDE and multiple hard disks are disconnected.
- Managed CopperOS and WHDLoad launches retain their dedicated requirements.
  The separate CD32 launcher accepts Full or CD32 firmware.

The selected file is reopened at launch. Daily builds of the same product
can replace it in place. Choose the file again when switching products.
The identity does not qualify a release or replace bundled image and
CopperOS workspace integrity checks.

The library matches SHA-256 after archive extraction and ROM key decoding.
The catalog covers 34.5, 37.175, 37.350, 39.106, 40.63, 40.68 and both
CD32 40.60 banks. Six hashes come from the [qualification inventory](../scripts/qualification/README.md).
Additional decoded local dumps cover a second 34.5, two 39.106 variants,
A500 40.63 and A4000 40.68. The A4000 image is identifiable but has no
machine preset. Unlisted Kickstarts retain header and carry-checksum
detection during indexing. Direct opening retains its header fallback.
Multi-image ZIPs with up to 128 ROM candidates prefer recognized matches
for the requested version, then apply the existing naming rules. Selecting
a specific archive entry bypasses ranking.

## Floppy boot and memory tests

To replay the floppy boot checks, set `COPPERSCREEN_COPPERSTART_PAIR` to a
directory containing `CopperStart-Mini.rom` and `CopperStart-Full.rom` and run
`dotnet test CopperScreen.Lightweight.Tests -c Release --filter ExternalCopperStartBootsTakeoverDisk`.
Each case checks that a guest boot block runs on the selected model.

For a longer check, set `COPPERSCREEN_COPPERSTART_PAIR` as above and set
`COPPERSCREEN_MATRIX_REPORT` to a new JSON Lines file in an existing directory.
Run `dotnet test CopperScreen.Lightweight.Tests -c Release --filter FullyQualifiedName~CopperStartConfigurationTests`.
The default is one session at a time. `COPPERSCREEN_MATRIX_WORKERS` controls
how many independent sessions can run at once. Allow for up to 1 GiB of
Fast RAM per session, plus emulator and JIT memory.

Both sweeps require 1,448 configurations per image. If desktop availability
changes, review the affected combinations before updating that count.
The test uses the desktop CPU and memory choices and startup validation.
It covers PAL motherboard combinations, the NTSC A500 profile and both
68040 JIT speed settings. Each cold boot gets a fresh synthetic DF0 disk.
The guest writes a different pattern to the last longword of each fitted
Chip, slow and Fast RAM bank, copies the values to Chip RAM and signals
completion. The test checks those values, the Fast RAM mapping and the
completion marker within 300 fields. Each completed case writes one row
with ROM hash, settings and outcome. A null `Error` indicates success.
This tests boot and bank access. It does not test every RAM address, desktop
audio pacing, sustained performance, or software compatibility.

### Exec memory verification

With the same ROM directory, set `COPPERSCREEN_EXEC_REPORT` to a new JSON
Lines file and run
`dotnet test CopperScreen.Lightweight.Tests -c Release --filter FullyQualifiedName~ExecDetectsAndAllocatesFittedRam`.
This uses the same configurations and worker setting as the CPU and memory
sweep. Each boot runs a guest program through the installed Exec vectors.

- Inspect the memory list, including each header's attributes, allocation
  bounds and free count. Check the physical end against the fitted bank.
  Query `TypeOfMem` at both ends (address 4 for low Chip RAM).
- Check `AvailMem` totals and free counts for Chip and Fast. Exec groups
  A501 slow RAM with Fast RAM, so the test also checks each header separately.
- Repeatedly request the largest available block of each class using
  `AllocMem`, retaining all blocks together. Check the non-overlapping ranges
  and the patterns the guest wrote at both ends of each allocation.
- Require zero free bytes in every header while the blocks are held.
  Call `FreeMem` in reverse order and require the original counts to return.

The report includes the raw headers, allocations, address types and free
counts even when a check fails. System reservations, memory headers and live
allocations are excluded from the free-byte target. The test does not write
every byte. To isolate slow RAM classification, run the same command with
`--filter FullyQualifiedName~ExecClassifiesSlowRamHeader`. That shorter test
needs only the ROM directory and queries every byte from `$C00000` through
`$C00020` with no expansion, two Zorro II sizes and a Zorro III control.

## CopperStart Mini bundle

Press **Start Amiga** to boot the default 512 KiB Mini ROM with its two-stage
startup screen.
Its splash appears at reset. With DF0 empty, Mini then shows **Insert boot disk**
and waits for a compatible disk. With a bootable disk already inserted, Mini
hands off directly after the splash. The launcher offers Mini on A500,
A500+, A600 and A1200. The boot matrix includes the NTSC A500 profile.
The earlier PAL A500, A500+ and A1200 tests covered takeover, OFS and
FFS startup disks.

On a PAL A1200, Mini was verified with 2 MiB of Fast RAM.
The guest ROM configures the bank through Zorro II Autoconfig and
enables the 68EC020 instruction cache during CPU initialization.

You can select the experimental Motorola 68060 in **Configure Amiga…** with
any model or ROM selected. To start a 68060 session, use a PAL A1200 with
CopperStart Mini, Full or original Kickstart 3.1. The FPU starts disabled. Mini was
verified on this profile with 2 MiB Chip RAM through the splash, empty-drive
prompt, OFS and FFS startup commands, and reboot with each floppy still inserted.

Stage the qualified binary and its binary license before building a bundle.

```powershell
./scripts/prepare-copperstart-mini-bundle.ps1 -Rom 'C:\path\CopperStart-Mini.rom' -License 'C:\path\LICENSE.txt'
dotnet build CopperScreen.slnx -c Release
./scripts/package.ps1
```

The default staging directory is `artifacts/copperstart-mini-bundle`. Its
inputs stay outside Git. The build copies `ROM/CopperStart-Mini.rom` and
`ROM/LICENSE.txt` beside the application. The build and the Mini boot path
check the ROM against [the pinned SHA-256](../CopperScreen/Firmware/CopperStartMini.sha256).
A different staging location can be set with `CopperStartMiniBundleDirectory`.
The ZIP packaging script requires the staged ROM. MSIX can include it with
`-IncludeCopperStartMini` for noncommercial builds.

The official `main` GitHub Actions builds package the same qualified ROM and
license for macOS and Linux. To configure those build inputs, run
`scripts/set-ci-copperstart-mini-bundle.ps1` with the same `-Rom` and
`-License` arguments. It verifies the ROM and stores the archive in the ten
`COPPERSTART_MINI_BUNDLE_V4_01` through `COPPERSTART_MINI_BUNDLE_V4_10`
repository Actions secrets. Pull request and fork builds omit the bundle.

Builds without the bundle use **Choose ROM…** for an original Kickstart.
Use `-p:CopperScreenIncludeMiniRom=false` to omit the bundle with staging
present. The `--minimal-disk-boot` flag and existing minimal disk boot profiles
select CopperStart Mini in bundled builds. The original [minimal floppy
firmware](https://github.com/ilehtoranta/CopperScreen/blob/265d6601888818e07800cfb25936f3773b1b940e/docs/engine/MINIMAL_DISK_BOOT.md) is retired.

### Development build with trackdisk unit discovery

Some direct boot blocks look up DF0–DF3 in the unit pointer table beginning
36 bytes into `trackdisk.device`. The released Mini used the same space for
private DMA buffers. The development firmware moves the buffers and installs
the table. The fixed Spooky Town disk now finds DF0 on all three Mini models.
Original Kickstart also works with that disk.

The separate
[development pin](../CopperScreen/Firmware/CopperStartMini.Trackdisk.sha256)
is for the standalone firmware built from CopperStart `e6d7296` with the
`NativeTrackDiskDevice` unit-table fix on `codex/copperscreen-trackdisk-units`.
Use the matching CopperSharp68k `c9b5c0994`, CopperFS `5664744` and CopperOS
`3ba5a0e` sources for that firmware build. Run `build/Build-DiskBootRom.ps1 -Mini`
in the CopperStart checkout, then stage the resulting 512 KiB file and the
CopperStart binary license from the CopperScreen checkout.

```powershell
./scripts/prepare-copperstart-mini-bundle.ps1 -UseTrackdiskMini -Rom 'path/to/CopperStart-Mini.rom' -License 'path/to/LICENSE.txt'
dotnet build CopperScreen.slnx -c Release -p:CopperScreenUseTrackdiskMini=true
```

This stages in `artifacts/copperstart-mini-trackdisk`. Each build embeds
one digest, verifies it during the build and verifies it again at launch.
Switching firmware changes the machine identity of a saved state. Keep the
matching executable and ROM for existing slots.


## CopperStart ROM and CopperOS

CopperStart is disabled by default. Build or publish with
`-p:CopperScreenEnableCopperStart=true` to show its option and embed the qualified
ROM/HDF pair. `scripts/package.ps1` and `scripts/package-msix.ps1` expose this as
`-EnableCopperStart`. Disabled builds omit both payloads and reject CopperStart
launches, including saved profiles and command-line requests. Personal setups and
disks are retained. The flag selects a distribution capability; it does not verify
license ownership. Existing CopperStart qualification commands need the enabled
build property; `scripts/test-copperstart.ps1` supplies it automatically.

Desktop tests use the capability in the referenced CopperScreen assembly. The
ordinary suite runs native ROM, model/settings and disabled-CopperStart controls;
CopperStart-only facts and theories report an explicit unavailable-coverage skip
when the capability is disabled:

```powershell
dotnet test CopperScreen.Desktop.Tests/CopperScreen.Desktop.Tests.csproj -c Release -p:CopperScreenEnableCopperStart=false --artifacts-path artifacts/desktop-native-tests
```

For CopperStart coverage, stage the qualified ROM/HDF pair with
`scripts/prepare-copperos-bundle.ps1`, then use separate build outputs:

```powershell
dotnet test CopperScreen.Desktop.Tests/CopperScreen.Desktop.Tests.csproj -c Release -p:CopperScreenEnableCopperStart=true --artifacts-path artifacts/desktop-copperstart-tests
```

The enabled build validates the bundle hashes. Missing or invalid embedded payloads
are failures, not skips. Historical seed and external workspace replays also need
their documented environment variables; their absence remains unavailable coverage.
Mixed native/CopperStart scenarios have separate tests so the native portions run
in both builds. Do not use a default-build skip as evidence of a CopperOS replay.

For CopperOS, select a model, press **Use CopperOS** on the launcher,
and press **Start CopperOS**. A500 and A500+ selection is experimental:
the current A1200 ROM/desktop pair is admitted for compatibility testing, not
claimed compatible. Guest boot and application testing for these combinations
is deferred. A500 uses 68000/OCS with 512 KiB Chip + 512 KiB slow RAM;
A500+ uses 68000/ECS with 1 MiB Chip RAM and RTC disabled. No chipset timing
or CPU semantics are changed. Both original A500 and current bundled ROM hashes
remain checked; arbitrary ROMs are not admitted as CopperStart.
Existing custom A500 ROM paths and media remain loadable without replacement.
Each model has its own writable disk: `A500-Desktop`, `A500Plus-Desktop`, or
`A1200-Desktop` under the CopperOS user-data folder.
The qualified **CopperStart A1200 ROM pair (1 MiB)** and **8 MiB CopperOS FFS HDF**
are embedded in the application. The HDF starts the native **CopperOS Desktop**
with Home, Files, Editor and About. No ROM, HDF or ADF picker is needed.
The current [Full filesystem qualification](COPPERSTART_FULL_FILESYSTEMS_V2_2026-11-05.md)
adds native OFS/DOS0, FFS/DOS1, classic SFS and SFS2 boot/read/write/quick-format support through
explicit partitions and RDB. OFS/FFS DD and HD DF0 writes, MFM export and fresh
protected reboot are also qualified. Choose a matching DD/HD drive type and
insert formatting targets before boot. DOS2-DOS5 remain read-only. The 512 KiB reset bank
contains graphics; the matching 512 KiB E00000 extension supplies SFS/SFS2 and the
shared filesystem task. Both banks are admitted as one hash-pinned file.
The previous [single-bank qualification](COPPEROS_BLTCLEAR_REGISTER_HOMES_2026-11-05.md)
and [follow-up BltClear qualification](COPPEROS_BLT_CLEAR_OVERHEAD_2026-11-06.md)
retain their own graphics and performance evidence. The Full pair has separate
storage and desktop checks and makes no host-throughput claim.
The launcher creates `CopperOS/A1200-Desktop/CopperOS.hdf` in the user's app-data
directory once, mounts it writable with `DH0:2:32:0:255`, and reuses it across
launches, reselection and updates. The embedded seed is immutable. An existing
workspace with a missing disk reports recovery guidance instead of replacing
it. Saved custom profiles retain their own paths and write settings; advanced
storage controls remain in Configure Amiga.

The earlier app-created Shell proof workspace under `CopperOS/A1200` is retained
with all user edits. Its saved launcher configuration switches to the separate
desktop workspace on reopen or reselection. Explicit custom disks/profiles stay
unchanged. See [desktop image and native A1200 verification](COPPEROS_DESKTOP_A1200.md).

Developer builds stage the two qualified outputs with
`scripts/prepare-copperos-bundle.ps1`; see the README. Their SHA-256 identities
are pinned in `Firmware/CopperStartA1200.json`, `Firmware/CopperOsA1200.json`
and the build gate. CopperStart-enabled publish/MSIX outputs carry the embedded bundle;
diagnostic-only A500 floppy assets remain separate.

For the older A500 CopperStart setup, load **A500 + CopperStart
standalone ROM (experimental)** in Settings > Profiles. In Setup, choose the
qualified ROM and a startup disk or an RDB/explicit FFS hard disk. Without a hard disk,
a missing floppy leaves the ROM waiting for DF0;
insert a disk to continue.

Command-line equivalent:

```powershell
CopperScreen.exe --copperstart --rom C:\Firmware\CopperStart-DiskBoot.rom C:\Disks\demo.adf
```

`--profile copperstart` and `--profile lightweight-a500-copperstart` select the
same bundled preset. Personal profiles and last-session settings preserve the
explicit source and ROM path in the user-data directory. Keep the supplied ROM
in a stable user-owned folder when updating the installed app.

## Qualified artifact and machine

The following contract is the existing A500 qualification. A1200 CopperOS HDF
boot uses a [separate ROM and machine contract](COPPEROS_HDF_A1200_2026-10-22.md).
Selecting Amiga 1200 and CopperOS selects this A1200 configuration. Existing
custom profiles, including A500 floppy workspaces, remain loadable; their
ROM row shows the saved ROM and the launcher retains each profile's model.

The embedded [artifact contract](../CopperScreen/Firmware/CopperStart.json) pins:

| Property | Required value |
| --- | --- |
| Consumer qualification ID | `diskboot-2026-10-19-ffs-td64-frontend.1` (development qualification, not a released producer version) |
| Producer base commit | `b45c2e4e50860f87e81e21d2a6e5c2a08e2631ad`, plus the source snapshot recorded with the proof |
| Size | 524,288 bytes |
| SHA-256 | `d21e5223150a8837739e08acc65af52f483b5789c077a32e071f824bc14b7a86` |
| Machine | PAL, 68000 interpreter, 8371 Agnus, 8362 Denise |
| Memory | 512 KiB Chip + 512 KiB slow at `$C00000`; no Fast RAM or RTG |
| Devices | One DD/HD DF0, read-only by default; writable only for an admitted owned CopperOS workspace. Optional existing image on hard disk unit 0: RDB-discovered DOS1/FFS partitions or one explicit 512-byte FFS partition, including TD64 offsets above 4 GiB; RTC disabled; no host directories |

This development ROM adds native wide seek handling, corrected unsigned
file-position arithmetic and shared MODE_OLDFILE writes with actual file and
device protection retained. Full-ROM checks overwrite and read files above
2 GiB and near the 32-bit FFS file-size limit on a 4.125 GiB volume, flush through
the guest device and verify fresh protected-boot readback. It retains sequential
bitmap traversal, validated bitmap cache spans, aligned internal block copies,
buffered range flushing with partial-write retention, range-limited overwrite
preflight with on-demand bitmap checks,
TD64 partition extents above 4 GiB, RDB discovery, multiple
native FFS mounts, signed boot priorities, DD/HD trackdisk support, the early
packet-reply fix and packed font data. No NSD changes are included.
See the [TD64 app and runner qualification](COPPERSTART_TD64_FRONTENDS_2026-10-19.md)
for the refreshed firmware pin and frontend evidence. The [producer FFS qualification](COPPERSTART_FFS_OVERWRITES_2026-10-19.md)
and its dependency-fix follow-up record the native filesystem work. See [previous DOS large-file qualification](COPPERSTART_DOS_LARGE_FILES_2026-10-19.md)
for wide seek and buffered-write coverage, [prior FFS bitmap qualification](COPPERSTART_FFS_BITMAP_2026-10-18.md)
for allocation coverage, [earlier TD64 qualification](COPPERSTART_TD64_2026-10-18.md)
for the addressing continuation, and [RDB configuration and qualification](COPPERSTART_RDB_2026-10-18.md) for
settings, command-line examples and exact provenance. The earlier
[explicit-partition qualification](COPPERSTART_HARDDISK_2026-10-18.md) is historical. Writable floppies
remain limited to owned CopperOS workspaces; explicitly selected writable HDFs
save directly to their backing file. The earlier
[CopperOS storage continuation](COPPEROS_STORAGE.md) retains its own exact ROM
and installed-package evidence.

FFS guest writes and flushing through the normal app runtime and command-line
runner have their own [restart and fresh-readback checks](COPPERSTART_HARDDISK_WRITES_2026-10-18.md).
The [multiple-partition RDB write continuation](COPPERSTART_RDB_WRITES_2026-10-18.md)
adds both-volume writes, pre-shutdown flush evidence, boot-priority reversal,
app reset/replacement and runner restart/fresh protected readback.
The [installed RDB continuation](COPPERSTART_RDB_INSTALLED_2026-10-19.md) repeats
both-volume writes, boot selections and restart/fresh readbacks through a signed
MSIX desktop app, and fixes duplicate hard-disk entries when opening saved profiles.
The [installed-update qualification](COPPERSTART_RDB_UPDATE_2026-10-19.md) preserves
both RDB images and saved settings across a signed in-place update, then verifies
both boot selections, new writes/flushes and fresh protected readbacks.

The [original read-only boot proof](COPPEROS_BOOT_PROOF_2026-10-16.md) and prior
`dev.1` [producer provenance/Desert Dream record](https://github.com/ilehtoranta/CopperScreen/blob/265d6601888818e07800cfb25936f3773b1b940e/docs/engine/COPPERSTART_DESERT_DREAM_2026-10-16.json)
remain historical evidence. The selected ROM supports custom boot blocks and
bounded DOS0/DOS1 startup, native console and boot CLI. General operating-system
compatibility requires separate evidence.

The selector displays the qualification ID and requirements. The loader accepts
the exact raw ROM, or a ZIP containing exactly one `.rom`, `.bin` or `.kick` file.
It checks bounded size and SHA-256 before creating the machine. Missing,
truncated, damaged, older and foreign ROMs report which artifact to choose.
There is no automatic native-ROM substitution. The profile's historical
`kickstart.version: "1.3"` describes its compatibility target; firmware identity
comes from the artifact contract, never from the CopperScreen Git revision.

Other hardware combinations remain unavailable for this boot choice. Model
changes retain the explicit CopperStart source and explain unsupported
configurations; they do not silently change firmware. The old Legacy presets
are retained as historical settings, not restored implementations. Use the new
standalone preset to return to the supported configuration.

## WHDLoad with CopperStart Full

The Universal Full ROM pinned for CopperScreen 1.2.2 has two separate blockers
on the PAL A1200 WHDLoad path.

- **HDF boot with 128 MiB Fast RAM.** The guest bootstrap sees the Zorro III
  RAM board's `$A3` type through the `$E80000` alias and treats it as a 256 KiB
  Zorro II board. Its Zorro II writes leave the board at the head of the chain,
  so the first pass records the same board eight times. The Zorro III pass then
  correctly maps the 128 MiB bank at `$10000000` and exposes the Zorro II
  CopperHDF board. The guest has already ended its Zorro II pass, so CopperHDF
  remains unconfigured. On the same 68040, controls with zero and 4 MiB Fast RAM
  configured CopperHDF at `$200000` and `$600000`, respectively.
- **WHDLoad startup.** On a stock A1200 booted from the FFS HDF, the Shell
  loaded and entered WHDLoad. WHDLoad opened `dos.library` and `graphics.library`
  before requesting `intuition.library` version 37. The tested Full A1200 boot
  path had no registered Intuition library. Exec returned zero and WHDLoad
  exited with code 10 before it ran the Highway 1930 slave.

The development Full ROM checks both Zorro apertures after each board
assignment so the Zorro II CopperHDF board remains discoverable behind Zorro
III Fast RAM. On a PAL A1200 with a 68040, it booted the FFS HDF to CopperShell
with the guest registering all 128 MiB at `$10000000`.

The replay HDF provides `L:CopperShell` and `L:CopperDesktop`. CopperShell
loads the disk desktop, which supplies the full Intuition, GadTools, Keymap and
native timer dependencies. After those libraries opened, WHDLoad called
`timer.device/ReadEClock` and attempted to read its executable's overlay data.
The development timer reads the CIA E-clock and native DOS retains the HUNK
overlay file handle until `UnLoadSeg`.
WHDLoad also requests an eight-byte-aligned `AllocAbs` address while loading
the slave. Zorro III Fast RAM uses the classic Exec allocator so it can honor
that address.

The disk desktop supplies `ObtainBestPenA` for the startup splash. Its display
rebuild merges the frame-start moves from the game's linked user Copper list
into the hardware list. WHDLoad looks up one of these moves before it hands
control to the slave.

WHDLoad's Shell-launched splash opens a window on the Workbench screen and
subscribes to Intuition's `IDCMP_INTUITICKS` messages. The old disk desktop
opened the window and its message port with no input task to post the ticks.
The disk desktop now starts its existing input task when a window subscribes
to ticks and no input owner is active. It releases the console keyboard when
the last tick subscription ends. The Workbench screen opened on demand over
the boot console is retired when its final window and public-screen lock are
gone, which lets the console become visible again.

A headless run of the rebuilt Full ROM and native desktop booted an RDB FFS
HDF on PAL A1200 with a 68040, 2 MiB Chip RAM and 128 MiB Fast RAM. From
CopperShell, WHDLoad 20.1.7190 ran `Highway1930.slave` with its unpacked game
data on the HDF. The command used `Preload NoNetwork NoReq QuitKey=88` and
the default splash timing. The splash closed without input and the game
reached the animated Fraxion intro. F9 restored the visible Shell with return
code 0. A subsequent `CD SYS:` completed and the prompt showed `WHDSystem:`.

CopperScreen's WHDLoad launcher uses the [current Full pin](#pinned-firmware) and stages
the game and the two native modules on one RDB FFS HDF. Launcher builds copy
`CopperStart-Full.rom`, `CopperShell`, and `CopperDesktop` from a locally staged
`artifacts/copperstart-whdload-bundle` directory to `ROM/WHDLoad`. To use another
staging directory, set the `CopperStartWhdLoadBundleDirectory` MSBuild property.
The launcher checks the ROM against the Full manifest and the modules against
`CopperScreen/CopperScreenWhdLoadFirmware.cs`. The bundle stays outside source
control. The general CopperStart machine profiles have their own firmware and
machine requirements.

The desktop replay `DesktopLaunchesHighwayWithFullAndF9RestoresShell` opens the
installed slave through CopperScreen, confirms the A1200 profile and its RDB
HDF, waits for the intro with the default splash timing, then presses F9 and
checks the restored Shell and return code 0. To run it, stage the bundle and set
`COPPERSCREEN_WHDLOAD_TEST_GAME` to the installed slave beside its game data,
`COPPERSCREEN_WHDLOAD_TEST_WORKBENCH` to the Workbench 3.1 system disk, and
`COPPERSCREEN_WHDLOAD_TEST_LOADER` to the WHDLoad executable or user package.

## Execution and qualification

The host loads bytes through `LightweightA500Machine.LoadKickstart`. Guest 68000
code owns Exec/DOS/trackdisk behavior and reaches emulated chipset and CIA
registers. Host display, PCM delivery, keyboard, mouse, joystick, reset, media
insertion and session replacement use the existing standard app adapter. No
hardware scheduling changes, host OS traps, sibling project references or Legacy
fallback were added. CopperBench/clipboard host services remain unavailable.

Run the reproducible diagnostic pipeline with locally supplied inputs:

```powershell
./scripts/test-copperstart.ps1 `
  -RomPath C:\Firmware\CopperStart-DiskBoot.rom `
  -LotusDiskPath 'C:\Disks\Lotus2.zip#/Lotus Turbo Challenge 2 (Magnetic Fields + Gremlin).adf' `
  -OutputDirectory artifacts/copperstart-qualification
```

The Lotus entry must match SHA-256
`82dc1faf56823653cd3b0b299e179932c1fae117b03cae220e121d96ae8b3a06`.
The committed `corpus-lotus2.json` input is also hash checked. No ROM/media is
downloaded, rebuilt from producer source, or committed. A clean environment also
needs the repository's pinned CPU package/feed; use `-AdditionalPackageSource`
when required.

Without `-LotusDiskPath`, boot/lifecycle qualification runs and the game replay
is explicitly unavailable. Without the ROM environment variable, ordinary host
tests skip both optional native cases; skips are unavailable coverage.

The original generated disk checks boot-block entry, live mouse/joystick
registers, cold start, reset-button restart, Ctrl + both Amiga reset,
paused-session replacement, disposal/reopen and disk insertion after waiting.
The 14,000-field Lotus test runs the production session against an independent
scalar machine with the same ROM, media, memory and recorded input. PCM is
compared every field; selected checkpoints compare CPU registers, Chip RAM and
all pixels, including the app's doubled presentation rows. Captures and the
binary/input identities are written under the chosen output directory. Review
loading, menu and input-driven play in the captures before recording compatibility.
Successful replay completion alone is not a title qualification or performance result.

## Release boundaries

The A1200 CopperStart/CopperOS pair is now bundled using the pinned development
artifacts. Native Kickstart, Workbench and game media remain user supplied.
This does not publish a package or turn the development qualification into a
producer release.
General DOS compatibility, full-game completion, audio listening/fidelity,
other titles and hardware are unverified by this bounded slice. CopperOS native
storage has its own [contract and qualification](COPPEROS_STORAGE.md). Existing producer evidence for Arte and Desert Dream retains its
own exact configurations and scope; it is not relabeled as standard-app evidence.

Installed MSIX boot and update qualification must use the signed installed
pipeline. See [MSIX packaging](../scripts/package-msix.ps1) and the
[installed application tests](../scripts/test-msix-installed.ps1). Source-session qualification
does not establish a Store installation result. The
[2026-10-17 signed diagnostic continuation](COPPEROS_MSIX_VALIDATION_2026-10-17.md)
passes installed boot, process restart and package-update readback for the exact
CopperOS writable-storage pair; this is not Store acquisition or the wider
compatibility matrix. P1-04's
[CopperOS integration contract and artifact inspection](COPPEROS_INTEGRATION.md)
retain the earlier inspection; subsequent boot/storage evidence records the
implemented native handoff and workspace support. P1-04 remains
open, and P1-07 owns the wider frozen compatibility matrix.

## RDB disk backups and reinstall recovery

Stop the Amiga, then open Settings > Storage > Backups and choose
**Export hard-disk backup…**. Save the `.copperhdf` file outside app data.
It contains every complete configured hard disk image and the machine profile, including
RDB metadata, every partition, boot priorities, explicit partition geometry
and disk write protection. Existing backup files are never replaced.
VHD backups preserve the complete container. Restored disk names use `.hdf` and
CopperScreen recognizes VHD contents from their metadata.

After reinstall, open the same settings page and choose **Restore hard-disk
backup…**. Integrity checks finish before new working disks are published.
Restore preserves the profile settings and write protection, updates the disk
paths, selects the restored machine and remembers it for the next launch.
It never replaces existing disks or mounts the backup itself. Check the
firmware path, then start the Amiga. Firmware, floppy media and shared-folder
contents are external dependencies and are not included in this backup.
Workspace/ADF export remains separate.

The [app settings backup/restore qualification](COPPERSTART_RDB_APP_BACKUP_2026-10-19.md)
records the installed UI flow. The earlier
[manual backup qualification](COPPERSTART_RDB_BACKUP_RESTORE_2026-10-19.md)
retains its historical scope.

[Writes on restored RDB disks](COPPERSTART_RDB_RESTORED_WRITES_2026-10-19.md)
separately cover new guest writes, flushing, re-export, process restart and fresh
settings restore/readback with either partition selected as SYS:.

[Backup/restore failure handling](COPPERSTART_HDF_BACKUP_FAILURES_2026-10-19.md)
qualifies corrupt/truncated inputs, paused/running session rejection and existing
backup preservation through settings, including unchanged disks and saved/unsaved
settings and a fresh full-ROM readback of both partitions.

[Backup/restore I/O failures and interruption](COPPERSTART_HDF_BACKUP_IO_2026-10-19.md)
covers injected disk-full errors, real unwritable destinations/settings, four
forced terminations and fresh native readback. Restore now saves machine selection
before committing its form and rolls back new copies if that save fails.
Interrupted copies created by current builds have an ownership journal and are
automatically cleaned at the next startup or backup/restore. Active operations,
published objects and untracked older files are preserved. The
[automatic cleanup qualification](COPPERSTART_HDF_BACKUP_CLEANUP_2026-10-20.md)
covers four forced interruptions, long installed-app paths, preserved originals
and fresh full-ROM readback of both partitions.
