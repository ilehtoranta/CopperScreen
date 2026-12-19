# CopperScreen development qualification

This is the December 2026 development build. Start with the [player
guide](../../PLAYING.md). The [native replay log](REPLAYS.md) records
the exact editions, checksums, controls, hardware probes, fixes and
remaining questions for the four regression titles and Cannon Fodder.

## Copperzoid gameplay smoke test

The [local Copperzoid test](copperzoid/README.md) checks boot, title-to-game
transition and joystick response from captured frames. Supply your own ROM
and Aminet floppy image; it does not use a network or an AI model.

## Copper68k 1.5.37 release check

Current builds restore [Copper68k 1.5.37](https://www.nuget.org/packages/Copper68k/1.5.37)
from NuGet. Only the filesystem service needs local staging. A fresh locked
restore matched the signed download. The NuGet repository signature and
[tagged revision](https://github.com/ilehtoranta/Copper68k/commit/fc7e5cb95e8aa169cbcf074d0791896ec542aeca)
were verified. All ten package entries matched the
[CI artifact](https://github.com/ilehtoranta/Copper68k/actions/runs/50481956530)
before signing.

The [posted-write probe](../probes/ChipInstructionCache/README.md#ec020-posted-writes)
checks that a cached EC020 store loop cannot advance two video fields in one
call to the engine. With 1.5.36 the cached scalar PAL case completed two fields.
With 1.5.37 all eight combinations of PAL or NTSC, scalar or batch execution,
and cache enabled or disabled completed one field each.

The Release solution and all nine affected probes built on Windows x64.
The 17 lock files changed only for Copper68k. The desktop, host, disk and
engine suites passed 545, 474, 186 and 2,205 tests respectively, with 42,
60, 0 and 9 skipped. No tests failed.

## Copper68k 1.5.36 release check

This release restored [Copper68k 1.5.36](https://www.nuget.org/packages/Copper68k/1.5.36)
from NuGet. Only the filesystem service needs local staging. A fresh restore
verified the NuGet repository signature and [tagged source](https://github.com/ilehtoranta/Copper68k/commit/dff4edabf8bea0584734381b2cfdb1cd10975c24).
All ten package entries matched the [validated artifact](https://github.com/ilehtoranta/Copper68k/actions/runs/49154186572)
before signing. The 17 lock files changed only for Copper68k.

On Windows x64, the Release build passed without warnings and all nine
affected probe projects built. The default suites passed 522 desktop,
474 host, 186 disk and 2,165 engine tests. The corresponding skips were
42, 60, 0 and 9. There were no failures. The separate Copper68k run
passed 7,508 tests and skipped 109.

The public package also passed all 11 CPU and JIT checkpoint comparisons
and the [five startup picture checks](REPLAYS.md#check-startup).
The broader media results below describe the earlier development candidate.

## Reference and packages

The reference was [fc7e5c1](https://github.com/ilehtoranta/CopperScreen/tree/fc7e5c161b9bb52a64df1fe93717c346b093f0a2)
with Copper68k 1.5.35 and two pre-existing local video edits. A separate
source copy was built before implementation. The local diff SHA-256 was
`8e80ddd76cd7061fc11c0fd51d53e5ae043085f6f67e2d0f0fafb6b49953b1bc`.
The actual reference file hashes were
`0b7e83823895cf96b3cd4b02658206e0d6e14609366ed02684d6e6b41d5cea08`
for LightweightVideo.cs and
`28cdda38a4c0566a27ae9f92328e812227685d08951b868952c4a2c007496fd4`
for LightweightVideo.Aga.cs. A clean checkout of the commit alone omits these edits.

Tests ran on Windows 11 Home x64, build 26300, Ryzen 5 5600X (6 cores,
12 logical processors), .NET SDK 10.0.401, runtime 10.0.12. The app
uses the standalone Copper68k package, CopperStart.FileSystem.Service
0.5.0-dev.16, CopperPad and CopperPad.HidSharp 2.0.0-preview.2,
NLayer 3.0.1 and SharpCompress 0.50.12. Use [the staging procedure](../../README.md#build-and-run)
and the checked-in NuGet locks.

- Copper68k 1.5.36-dev.6 is a local, unpublished build based on
  [b31211c](https://github.com/ilehtoranta/Copper68k/tree/b31211c31ddb3f9c4fa083de89674bcd41a573ef).
  Package SHA-256 `e909b55b22c5adfaf058a07353293dae39ee332b1f3217590109378c42c6396f`.
  It supplies CPU checkpoints, including hidden execution state, inspection,
  disassembly and stepping. The standalone tests passed 7,432 and skipped 109.
  The skips were 90 opt-in synthetic checks, 14 WinUAE CPU Tester
  cases, four Musashi comparisons and one external single-step case.
  A native Kickstart 1.3 boot exposed an invalid 68040 JIT exception path
  for a logical operation with a memory operand. The isolated regression
  and native boot passed with this package.
- The package was tested as a local candidate before changing the pin.
  The staging check rejected a different build. A cold locked restore,
  Release build and local publish passed. No CPU source reference or
  feed publication is required. The nine probes with affected locks
  built in Release. The engine package retained the four exact
  dependency versions and the decoder license. Staged CPU and
  filesystem feeds remained visible with an extra command-line feed.
- The desktop tests use Avalonia Headless. There was no physical HID
  gamepad here. HID provider discovery and button changes were supplied
  to the real host in the tests. macOS, Linux and physical display
  cadence are unverified.

## Build and suites

Use a working copy under `D:\Codex` on this Windows host. Set TEMP and
TMP before running the build. Keep engine diagnostics in their own output
tree. Run from the checkout after staging the filesystem service.

```powershell
$work = Join-Path 'D:\Codex' ('CopperScreen-' + [guid]::NewGuid().ToString('N'))
$env:TEMP = $env:TMP = (New-Item -ItemType Directory -Path "$work\tmp" -Force).FullName
dotnet restore CopperScreen.slnx --locked-mode
dotnet build CopperScreen.slnx -c Release
dotnet test CopperScreen.Desktop.Tests/CopperScreen.Desktop.Tests.csproj -c Release --no-build --no-restore
dotnet test CopperScreen.Lightweight.Tests/CopperScreen.Lightweight.Tests.csproj -c Release --no-build --no-restore
dotnet test CopperDisk.Tests/CopperDisk.Tests.csproj -c Release --no-build --no-restore
dotnet test CopperMod.Amiga.Lightweight.Tests/CopperMod.Amiga.Lightweight.Tests.csproj -c Release --artifacts-path artifacts/diagnostic-tests
```

The frozen build had zero warnings and errors. Without optional inputs it
passed 496 desktop, 373 host, 186 disk and 1,919 engine tests. The
corresponding skip counts were 33, 57, 0 and 7. A skipped case provides
no evidence of a successful replay.

### Development results

Both Release builds completed with zero warnings and zero errors.
Neither run had a failed test. The columns describe overlapping runs.
Some tests produce several cases when their inputs are available and
one skip otherwise.

| Suite | Default passed | Skipped | With media passed | Skipped |
| --- | ---: | ---: | ---: | ---: |
| Desktop | 522 | 42 | 571 | 8 |
| Host | 474 | 60 | 518 | 36 |
| CopperDisk | 186 | 0 | 186 | 0 |
| Engine diagnostics | 2,165 | 9 | 2,211 | 0 |
| **Total** | 3,347 | 111 | 3,486 | 44 |

The default build used no optional firmware or media. The second run
included licensed ROMs and Workbench disks, generated test media, the
standard Mini, A1200 CopperOS, Full, WHDLoad, CD32 and MPEG checks.
The [private Windows package](#additional-checks) uses the separately
tested development Mini.

The media run still skipped the following cases.

- Eight desktop cases needed five frozen CopperOS upgrade images and
  the earlier A500 workspace pair.
- Of 36 host cases, 26 needed the original CopperStart, CopperOS,
  RDB or CopperHDF fixtures. Available replacements differed from
  those fixtures. One unrelated Lotus 2 replay lacked its original
  disk and two multi-gigabyte write and allocation checks were opt-in.
- The other seven host cases use diagnostic callbacks or a child
  process. See the separate diagnostic build below.

### Additional checks

- The Windows x64 development ZIP includes the qualified A1200 CopperOS
  pair, Full for WHDLoad and the separate [Mini development firmware](../../docs/COPPERSTART_APP.md#development-build-with-trackdisk-unit-discovery).
  The ZIP, both local copies of the 281 files, the licenses and the two
  staged package hashes matched. The extracted app started twice using
  `--desktop-smoke <new data directory> --boot-mini`. Both desktop and
  Mini tests exited successfully. This was a private local build with
  the checkout's 1.2.2 file version. No release or package was published.
- Five additional local setup files opened with the packaged Copper
  assemblies in an isolated Avalonia Headless session. The files used
  the [import settings](../../PLAYING.md#import-a-configuration) and
  [media library](REPLAYS.md#private-inputs). The launcher reported
  no warnings or errors. Sleepwalker mounted four protected floppies
  and Spooky Town one. The CD32 checks verified the CUE inside Brian's
  ZIP, the extracted Gods CUE and the cartridge for Cannon Fodder.
  Each case ran at least ten fields, checked the remembered entry and
  stopped. See the [five picture comparisons](REPLAYS.md#check-startup)
  for startup coverage.
- The [Mini tests](../../CopperScreen.Lightweight.Tests/CopperStartMiniRomTests.cs)
  and model checks passed 28 cases with that firmware. They included two
  [native boot checks](../../CopperScreen.Lightweight.Tests/MinimalBootNativeReplayTests.cs)
  of the fixed Spooky Town disk. Of the first 3,000 fields, 2,482 on
  A500+ and 2,541 on A1200 had non-silent audio. The standalone
  CopperStart floppy suite passed 57 focused cases. The source change
  makes trackdisk units discoverable to boot blocks. The normal Mini
  build pin is unchanged. Use the same firmware when restoring a slot.
- Reapplying the separate Copper68k and CopperStart source patches to
  clean copies of their base revisions and rebuilding produced the same
  CPU package and Mini firmware byte for byte. The standalone firmware
  build used the older CopperSharp68k and CopperStart sources specified
  in the [Mini build instructions](../../docs/COPPERSTART_APP.md#development-build-with-trackdisk-unit-discovery).
  Those sources still report nullable and unused-variable warnings.
- Self-contained Release builds with the standard Mini compiled on
  Windows for Linux x64 and Arm64 and macOS x64 and Arm64. The runtime
  target, launcher format, A600 preset, CPU, decoder and archive
  dependencies and Mini identity were checked. Running those builds
  on their respective systems remains unverified.
- An isolated `-p:CopperScreenInstalledTests=true` build passed eight
  installed-media, backup fault and audio checks. The ninth entry runs
  as a child of the abrupt-restore test. This exercise used local
  binaries without installing an MSIX. The helper scripts also passed
  37 Python checks and 41 qualification, 13 soak and 64 MSIX control
  checks. The ten-field synthetic smoke completed.

### Existing controls

The [Workbench 3.1 checks](../../CopperScreen.Lightweight.Tests/Kickstart31Tests.cs)
found older OCS expectations failing on the frozen source. The earlier
captures predate the final visible PAL line and the 15 low-resolution
samples after horizontal wrap. The checks now assert the whole current
raster and separately reconstruct the previous extent and require its
original SHA-256. The updated floppy timings include the short initial
OCS field. Mixed ECS Agnus and OCS Denise keep their previous picture.

For the host input replay, set `COPPERSCREEN_LIGHTWEIGHT_NATIVE_PROTOCOL`
to `control-2026-12-13` and use the [CPU-bus input script](../../CopperScreen.Lightweight.Tests/Workloads/lemmings-cpu-bus-timing-v1.json).
Both keyboard paths reached cycle 2,574,710,472 with CPU fingerprint
`312A90F58D6D1165` and output `653AA21AF4FB35A9`. All 3,600 measured
fields contained audio after 14,520 warm-up fields. This is a correctness
check. The September timing references keep their own inputs and expected
values.

The pinned CopperStart Full firmware read the uninitialized word at
`$78000` as part of its check for installed Exec vectors. On a cold
AGA start this could send the CPU to `$FFFFFF6E`. The qualified Full
WHDLoad configuration now starts with cleared Chip RAM. Other AGA
starts retain the original power-on pattern. The [Highway 1930 test](../../CopperScreen.Desktop.Tests/WhdLoadLaunchTests.cs)
reached the splash and demo, sent F9 and verified control returned to
the guest shell.

## Local replays

Use Python 3.11 or later. The reference checks used Python 3.12 with
amitools 0.10.1 for IDE media, PyAV 19.1.0 and NumPy 2.5.5 for independent
decoder comparisons. The emulator does not call these packages.
The launcher and runner read licensed Amiga Forever images using the
matching `rom.key` beside the ROM or ZIP. The scripts compare hashes of
the decoded bytes. Leave the key in the private firmware folder. No
decoded copy is needed. Use a new child directory for each run. Output
may contain ROM-derived data or copyrighted media.

```powershell
$q = 'scripts/qualification'
$runner = 'CopperMod.Amiga.Lightweight.Runner/bin/Release/net10.0/CopperMod.Amiga.Lightweight.Runner.dll'
$media = 'D:\DATA\Images'
$roms = 'D:\DATA\ROM'
$kick13 = Join-Path $roms 'Kickstart_13.rom'
$env:PYTHONDONTWRITEBYTECODE = '1'
dotnet $runner --rom-sha256 (Join-Path $roms 'amiga-os-310-cd32.rom')
```

| Firmware | File | SHA-256 of decoded image |
| --- | --- | --- |
| 1.3, 34.5 | `Kickstart_13.rom` | `ee05862d8102a08436ac4056da7d549db31625c7d47b24dfb7b3c9a5c113ca53` |
| 2.04, 37.175 | `amiga-os-204.rom` | `d0b70e8a1772614b897f92c33cb299bed3fc8e3de488fc12f67f97fc2486eb79` |
| 2.05, 37.350 | `amiga-os-205.rom` | `8d57d6e9d976df42d91ff9d10a5eedaede1a00e3b4b34cad750ca5ff7229f28a` |
| A1200 3.1, 40.68 | `amiga-os-310-a1200.rom` | `6d43840d4099a74170ea0f0425b6257c3891ebcaa39c4d1840075a9ab22b5707` |
| CD32 3.1, 40.60 | `amiga-os-310-cd32.rom` | `3586355514947b5ab48c8755dc004fab94f188b19e7bce491c8f9693499e830b` |
| CD32 extended 40.60 | `amiga-ext-310-cd32.rom` | `d964826432559994ffe329f643fd4e42dbbff313362d9434945725d7119cae87` |
| MPEG module 40.30 | `amiga-ext-310-cd32-fmv.rom` | `680e654880c891a3b03e6107ed30b10903efca16c1dac1b4c8e7835f4e37acb6` |

See the [library layout and replay commands](REPLAYS.md#private-inputs).

## States and storage

```powershell
python "$q\verify-machine-states.py" --runner $runner --media $media --roms $roms --kick13 $kick13 --directory "$work\states" ide cores native cd-audio fmv-game
```

[The proof](verify-machine-states.py) starts an uninterrupted control and
a second run saved at the indicated field. A third process restores the
slot and repeats the remaining fields. It compares all signal rows,
cycle count, CPU, hardware and output fingerprints, then the SHA-256 of
the **entire final state**, including RAM and device state. All rows
below matched. The test measures continuity at these checkpoints. CPU
rows cover firmware execution and do not certify every CPU and operating
system combination.

| Machine | Workload | Save field + continuation |
| --- | --- | --- |
| A500 | 1.3, OCS, Spooky Town | 391 + 32 |
| A500+ | 2.04, ECS, Spooky Town | 847 + 21 |
| A600 | 2.05, ECS, Spooky Town floppy | 1204 + 23 |
| A600HD | 2.05, native IDE during a write | 236 + 364, then a 750-field cold boot of the live disk |
| A1200 | 40.68, four Sleepwalker drives | 7481 + 54 |
| CD32 PAL and NTSC | Brian, drive activity | 1044 + 72 each |
| CD32 | Gods CDXL and Gods CD audio | 1723 + 61, 2950 + 50, 4450 + 80 |
| CD32 FMV | Video CD playing and paused | 936 + 104, 968 + 165 |
| CD32 FMV | Cannon Fodder, both sequence changes and return to track 1 | 4420 + 4400 |
| 68000, 68010, 68EC020, 68020, 68030, 68040, 68060 | Interpreter, 2 MiB Fast RAM | 181 + 24 each |
| 68040 JIT | 1× and 4× clocks, rebuild derived code | 1 + 6 and 181 + 24 each |

The [desktop slot tests](../../CopperScreen.Lightweight.Tests/CopperScreenLightweightSessionTests.cs)
also drive the adaptive 68040 JIT clock with identical host observations.
After saving with three of four qualifying fields at 10×, the next field
previously stayed at 10× after a restart. Restoring the ramp advances both
machines to 12× and produces the same machine bytes. The two-field ramp
for compiled work uses the new core's JIT counters as its baseline. Future
adaptation depends on real host load, audio reserve and JIT activity.

**A600 and A600HD.** The 68000 uses ECS, Gayle and an empty PCMCIA slot.
The [disposable IDE test](prepare-a600-ide.py) creates an RDB disk,
a native 68k AmigaDOS file test and no Workbench installation. Kickstart
2.05 **37.350** boots the disk through its own driver. The guest read
status `$58` at cycle 33,426,302 during WRITE SECTORS. At the end of field
236 (cycle 33,463,514), the entire sector was buffered, the drive was busy
(`$80`) and the next drive event was due at cycle 33,536,632. The runner
checks both the last guest status read and the actual drive state at the
save. Restoring finished the request and matched the control without
changing the journal or either base. A second cold boot compared 1,200 bytes through dos.library.
Independent extraction of the flattened disk verified both the file and
the guest's success marker. Eight distinct sectors changed.
In a separate desktop session, a CPU watch on `$DA2000` stopped the
guest **during** the data transfer after field 235. The [desktop proof](../../CopperScreen.Lightweight.Tests/CopperScreenLightweightSessionTests.cs)
saves there, opens the inspector, checks the register view and resumes.
It boots a second time through the [shipped profile](../../CopperScreen/Presets/a600-ecs-pal.json)
and `--hdf-rdb-writable` before loading the older slot in a new session.
The [profile checks](../../CopperScreen.Lightweight.Tests/MachinePresetTests.cs)
also cover the bare machine and the protected `--hdf-rdb` option.
Both continuations produce identical machine bytes at field 600. The
desktop disk reader checks both guest files and the test checks that the
later sector journal remains unchanged after closing the restored branch.
The [desktop launcher test](../../CopperScreen.Desktop.Tests/HardDiskSetupFlowTests.cs)
starts the A600HD with a bootable RDB, saves a slot, stops the machine,
closes the window and creates a new window. It launches the remembered
configuration with DF0 empty. The guest verifies 1,200 bytes from the
first boot. Each test works on its own copy of this fixture.
A separate settings test covers a path replacement followed immediately by
Start. Write protection is re-enabled synchronously before the draft can
be read. Switching from CopperOS restores the A600's own ROM and disk.

```powershell
$env:COPPERSCREEN_KICKSTART205_ROM = "$roms\amiga-os-205.rom"
$env:COPPERSCREEN_A600_IDE_PROOF = "$work\ide-seed"
python "$q\prepare-a600-ide.py" --create $env:COPPERSCREEN_A600_IDE_PROOF
dotnet test CopperScreen.Lightweight.Tests/CopperScreen.Lightweight.Tests.csproj -c Release --no-build --no-restore --filter FullyQualifiedName~NativeA600HdSlot
dotnet test CopperScreen.Desktop.Tests/CopperScreen.Desktop.Tests.csproj -c Release --no-build --no-restore --filter FullyQualifiedName~A600HdDesktop
```

[ATA tests](../../CopperMod.Amiga.Lightweight.Tests/LightweightStorageTimingTests.cs)
cover the final sectors, protection, invalid requests, IRQ, abort and
reset. A500+, A1200 and stock CD32 have separate controls above.

**Storage isolation.** The [engine storage tests](../../CopperMod.Amiga.Lightweight.Tests/LightweightStorageStateTests.cs),
[host session tests](../../CopperScreen.Lightweight.Tests/CopperScreenLightweightSessionTests.cs),
[launcher tests](../../CopperScreen.Desktop.Tests/GameDialogTests.cs)
and [WHDLoad tests](../../CopperScreen.Desktop.Tests/WhdLoadLaunchTests.cs)
exercise separate generations. The guest sees its earlier disk or save
drawer on restore. Closing that session and reopening the live media
retains the later generation. The host checks the selected ZIP member,
per-drive media order and external edits. The runner also rejects an
existing restored export target, a slot/output filename collision and a
truncated checkpoint without changing the later disk. See
[what happens to disk changes](../../PLAYING.md#what-happens-to-disk-changes)
before moving a base, its journal or an archived WHDLoad save.

**Failed loads and media swaps.** The [desktop session tests](../../CopperScreen.Lightweight.Tests/CopperScreenGameLibraryTests.cs)
block the live CD32 save directory while loading an ordinary or recovery
slot. The active machine and slot bytes survive both failures. Restoring
write access and retrying saves the later EEPROM before exchanging slots.
A [workspace test](../../CopperScreen.Lightweight.Tests/CopperScreenLightweightSessionTests.cs)
writes a full track through Paula. With the drive motor on, a rejected
checkpoint leaves the cycle, slot and disk unchanged. Once the drive
stops, the two generations can be restored independently. This test uses
a synthetic ROM loop and test seed.

[Storage tests](../../CopperMod.Amiga.Lightweight.Tests/LightweightStorageStateTests.cs)
also change media in a synchronous CopperHDF unit. Before the fix a
restore could recreate a deleted startup image or write through to a
second disk. The tests now cover the empty drive interval, switching
write protection, two private images through a fourth machine launch,
later live writes to both bases, missing and changed media, and a load
during an RDB rewrite.

**Preparing a launch.** Under overlapping storage tests, copying a
directory from FFS to SFS2 hit the UI test's 30-second limit. The source
still contained the empty directory and bytes 01 03 05. The destination
remained empty. WHDLoad preparation also exceeded its 60-second limit.
A separate diagnostic copy counted 102 filesystem flush requests,
1,138 reads and 126 writes on the private SFS2 staging file. Forcing
each flush to physical storage consumed 4.56 seconds of a 5.27-second
copy. With [buffered staging](../../CopperDisk.FileSystem/DiskImport.cs)
the same operations took 0.78 seconds in that run. This observation
depends on host load. The importer still remounts the result and
flushes it to disk before and after sparse compaction, before replacing
the original. Live emulated disk writes are unchanged.

The [launcher tests](../../CopperScreen.Desktop.Tests/WhdLoadLaunchTests.cs)
also cancel through the button, Esc and window close, including while
choosing a slave. No runtime starts and the last usable settings and
original game remain intact.

**Guest saves.** The [two-slave LHA proof](../../CopperScreen.Desktop.Tests/WhdLoadGuestSaveTests.cs)
starts an original 68k test program with the actual WHDLoad loader.
It uses the [WHDLoad development kit](https://www.whdload.de/whdload/)
API. The launcher selects the second slave. The guest writes L002,
then reads and advances it to L003. A new session loads the earlier
slot, reads L002 and writes and reads back L004. After shutdown the
host file and a third guest boot both report L003. The same test ran
on a PAL 68040 with 128 MiB Fast RAM in both configurations.

| Test input | Value and SHA-256 |
| --- | --- |
| COPPERSCREEN_WHDLOAD_TEST_ROM | A1200 40.68 · 6d43840d4099a74170ea0f0425b6257c3891ebcaa39c4d1840075a9ab22b5707 |
| CopperStartWhdLoadBundleDirectory | [Qualified Full bundle](../../CopperScreen/CopperScreenWhdLoadFirmware.cs), ROM ae45fb580798983f10b6cbdedddc64a4f2e482d16d8be178383cfc1c003c1c57 |
| COPPERSCREEN_WHDLOAD_TEST_LOADER | WHDLoad 20.1 user LHA · 725b9255e6f55c57a57b2dd52dec221b223df5560d29153607088ffff6ae1bc1 |
| COPPERSCREEN_WHDLOAD_TEST_WORKBENCH | Workbench 3.1 ADF · a8f167bad2897e8c7f2cfe73de7a9f8dad10c7a5b1f78ca17f818ab17278b985 |

Set these before building the desktop tests. Run with the filter
FullyQualifiedName~WhdLoadGuestSaveTests. The development kit is only
a reference. The tests build their own slave and use temporary storage.

The Full export tests also change a host file externally while retaining
its size and timestamp. The original exporter replaced the edit both
with and without guest changes. It now skips unmodified saves. A conflict
keeps the host edit and exports the guest version to a recovery directory.

**CD32 inspection.** The [desktop session test](../../CopperScreen.Lightweight.Tests/CopperScreenGameLibraryTests.cs)
pauses the cartridge player at field 950 of the PAL Video CD. The CD32
view shows a 352 × 288 picture and the configured board at `$200000`.
Reading memory at `$250008` after opening the view leaves the device view and SHA-256
of the full machine state unchanged. Ejection shows **No disc**.
[Board tests](../../CopperMod.Amiga.Lightweight.Tests/LightweightCd32FmvTests.cs)
check both status registers with the L64111 interrupt asserted.
[Console tests](../../CopperMod.Amiga.Lightweight.Tests/LightweightCd32Tests.cs)
distinguish live inputs from the two serial latches and inspect a
two-byte EEPROM write before and after the board finishes it.

**Moved CD32 game.** To exercise [the desktop test](../../CopperScreen.Desktop.Tests/GameDialogTests.cs),
supply the indexed CD32 and cartridge ROMs and the 2018 CD audio game ZIP.
The test works on its own temporary copy.

| Variable | Local input |
| --- | --- |
| `COPPERSCREEN_CD32_ROM_DIR` | ROM collection, including matching keys for encoded ROMs |
| `COPPERSCREEN_CD32_GAME_ZIP` | `Games\CD32\Gods (2018)(JOTD)[CD audio].zip` under the library root |

The launcher selected the embedded CUE, detected all three ROMs and
rejected the conflicting 8 MiB board. With the cartridge fitted and no
Fast RAM it saved and restored a paused session in a new window. The CPU
summary, guest field and thumbnail matched. After relocating the ZIP,
Play again and a fresh drop used the original slots and current tracks.
The same desktop check also passed with the original Cannon Fodder ZIP
(Zstandard) as `COPPERSCREEN_CD32_GAME_ZIP`. A separate [archive test](../../CopperMod.Amiga.Lightweight.Tests/LightweightCd32Tests.cs)
checks central-directory CRCs for both a CUE and a data track.

**Boundary.** The owner stops at an instruction or completed field. A load
prepares a replacement against the current configuration and approved
media. The session switches only after validation. The versioned files
are local development formats. They do not promise interchange with third
party states, earlier in-development layouts or arbitrary future builds.

## Video CDs

Use FFmpeg and GNU VCDImager on PATH, or pass their absolute paths with
`--ffmpeg` and `--vcdimager` to [the generator](prepare-fmv-vcd.py).
The local discs used FFmpeg 9.0.2 and VCDImager 2.0.1. The emulator
decodes MPEG internally. These programs only author the input discs.

```powershell
python "$q\prepare-fmv-vcd.py" "$work\pal"
python "$q\prepare-fmv-vcd.py" "$work\ntsc" --ntsc
python "$q\prepare-fmv-vcd.py" "$work\short-pal" --unterminated
python "$q\prepare-fmv-vcd.py" "$work\short-ntsc" --ntsc --unterminated
$cd = @('--runner', $runner, '--rom', "$roms\amiga-os-310-cd32.rom",
        '--extended-rom', "$roms\amiga-ext-310-cd32.rom", '--fmv-rom', "$roms\amiga-ext-310-cd32-fmv.rom")
python "$q\verify-fmv-vcd.py" @cd --pal "$work\pal" --ntsc "$work\ntsc" --unterminated-pal "$work\short-pal" --unterminated-ntsc "$work\short-ntsc" --directory "$work\player"
```

The [native player check](verify-fmv-vcd.py) matched picture placement
and 24 measured flash/tone offsets on each disc. It also checked pause,
resume, forward and reverse searches, stop, restart, track end and eject.
The [game check](REPLAYS.md#cannon-fodder-and-the-optional-cartridge)
includes natural playback, early stop and the stock control.

| Disc / console | Pictures | Cue offsets |
| --- | --- | --- |
| PAL / PAL | 600 | −6.50 to −6.37 ms |
| NTSC / NTSC | 720 | −1.17 to −1.14 ms |
| PAL / NTSC | 576 shown, 24 late B pictures skipped | −0.79 to +36.57 ms |
| NTSC / PAL | 720 | −10.54 to +9.36 ms |
| PAL with pause and resume | 600 | −10.10 to −9.19 ms |

The authored discs end on a whole decoder word with a sequence end code.
The PAL BIN SHA-256 was
`dd77ac475e430d2228b081d2d8f709dd1a09b8bd2656bfae29d9c78dc94bca39`,
the NTSC BIN was
`2a4257d1e8afd77d90f4b49e136805ac665ea655d7db7e5c4557fe9c1272eae0`.
The two additional controls intentionally retain the original odd-length
payload without that end code. The native player delivered 598 and 718
pictures and left a partial packet. The checks distinguish underflow from
completion. See [the hardware notes](../../CopperMod.Amiga.Lightweight/CD32.md)
for the implemented interfaces and limits.

## Desktop and controller checks

| Feature | Evidence and result |
| --- | --- |
| Controllers | [Profile tests](../../CopperScreen.Lightweight.Tests/CopperScreenControllerTests.cs) and [desktop assignment](../../CopperScreen.Desktop.Tests/GamepadAssignmentTests.cs) cover fresh processes, two same-name devices, reversed order, remapping, live activity and disconnect. [Serial pad tests](../../CopperMod.Amiga.Lightweight.Tests/LightweightCd32Tests.cs) read all seven buttons through both ports. |
| Drop and start | [Desktop game tests](../../CopperScreen.Desktop.Tests/GameDialogTests.cs) cover starting, reordering, swapping and reopening a set. Drive insertion is a separate action. |
| Per-game settings | [Game library](../../CopperScreen.Lightweight.Tests/CopperScreenGameLibraryTests.cs) and restart tests retain distinct ROM, controller and media choices, including case-distinct ZIP entries. Two sets sharing a boot disk keep separate profiles and save slots. A reordered drop and relocation preserve the selected set. A cancelled review preserves the manual setup. |
| ROM and WHDLoad checks | The library tests check individual ZIP members, missing keys, cartridge identity, CD companions and slave-specific dependencies. [WHDLoad](../../CopperScreen.Desktop.Tests/WhdLoadLaunchTests.cs) covers multiple slave choices and private save generations. |
| WinUAE and FS-UAE | The [supported subset](../../PLAYING.md#import-a-configuration) goes through a read-only preview. The library covers mixed separators, ZIP entries and missing companions, duplicate keys, supported memory and disabled external storage. The [desktop tests](../../CopperScreen.Desktop.Tests/GameDialogTests.cs) start both formats with disks in DF0 and DF2, keep DF1 and DF3 empty on review after restart, preserve a spare and check cancellation and missing media. |
| Debugger | [Engine tests](../../CopperMod.Amiga.Lightweight.Tests/LightweightDebuggerTests.cs) cover breaks, data watches, stepping over prefetched calls, out through nested interrupts, reset and read-sensitive registers. Reading DSKBYTR twice leaves the guest's data available. [Graphical tests](../../CopperScreen.Desktop.Tests/DebuggerGraphicsTests.cs) cover shortcuts, register edits, Copper writes over the picture, DMA, colors and four Paula channels. |

The pad provider identifies devices by their system path and reported
model. A stable path survives a new process. A sole matching model can
recover its mapping after a path change. Two devices reporting identical
model information and trading the exact same paths cannot be distinguished
reliably. Verify assignments manually in that case.

The [desktop session checks](../../CopperScreen.Lightweight.Tests/CopperScreenLightweightSessionTests.cs)
also run to an instruction with and without a persistent stop at the same
address. A desktop test selects the second four-word instruction at
`$FC0108` with the mouse, toggles it with F9 and a button, follows the PC
and runs there once with Ctrl+F10. The host can record across subroutines, pause on a register write that crosses the
end of a field and repeat the same watch before the boundary. Only completed
fields contribute to the movie. Thirty stops before the first field leave
the delayed floppy change and the fire pulse pending. The startup delay
checks include the last valid motherboard cycle on 312-line 8371 and
8372A boots and 313-line 8375 and Alice boots.

## Capture

```powershell
$env:COPPERSCREEN_CAPTURE_PROOF = (New-Item -ItemType Directory -Path "$work\capture").FullName
dotnet test CopperScreen.Lightweight.Tests/CopperScreen.Lightweight.Tests.csproj -c Release --no-build --no-restore --filter FullyQualifiedName~CopperScreenCaptureTests
python "$q\verify-capture.py" $env:COPPERSCREEN_CAPTURE_PROOF
$env:COPPERSCREEN_CAPTURE_PROOF = $null
```

[Independent decoding](verify-capture.py) checked all 1,001 PNGs and
stereo PCM blocks per region. The runs contained 962,492 PAL and 803,127
NTSC sample pairs. Picture and audio timestamps agreed. Maximum rounding
error was 50 µs with no accumulating drift. [Runtime tests](../../CopperScreen.Lightweight.Tests/RuntimeAudioPacingTests.cs)
verified start while paused, resume, recording during a refill, pause,
stop, errors and a subsequent PNG. All ten pictures were recorded in order
when only two survived in the presentation queue.
[Writer tests](../../CopperScreen.Lightweight.Tests/CopperScreenCaptureTests.cs)
also check unsupported output, overload, empty recordings and failure to
publish over an occupied name.

A media-enabled run lost the recording while other work was active.
The original Stop result hid the cause. The runtime now returns the
encoder's error even when it arrived just before Stop. An isolated
scheduling test held the only thread pool worker busy and submitted
25 small frames at 50 Hz. The old queue overflowed. The dedicated
consumer wrote all 25 with the same ten-field limit. It runs only
during capture. Overload still fails explicitly before dropping a field.

To include the native player, use a fresh output directory and the two
[authored discs](#video-cds). `COPPERSCREEN_CD32_ROM_DIR` can be a
directory with the encrypted ROMs and their matching key. Use the same
directory for the headless control.

```powershell
$env:COPPERSCREEN_CAPTURE_PROOF = "$work\player-recordings"
New-Item -ItemType Directory -Path $env:COPPERSCREEN_CAPTURE_PROOF
$env:COPPERSCREEN_CD32_ROM_DIR = $roms
$env:COPPERSCREEN_FMV_VCD = "$work\pal\signals.cue"
$env:COPPERSCREEN_FMV_VCD_NTSC = "$work\ntsc\signals.cue"
dotnet test CopperScreen.Lightweight.Tests/CopperScreen.Lightweight.Tests.csproj -c Release --no-build --no-restore --filter "FullyQualifiedName~CopperScreenCaptureTests|FullyQualifiedName~NativeRecordingTests"
python "$q\verify-capture.py" $env:COPPERSCREEN_CAPTURE_PROOF --live --control "$work\recording-control" --check-rasters --runner $runner --roms $roms --pal "$work\pal" --ntsc "$work\ntsc"
$env:COPPERSCREEN_CAPTURE_PROOF = $null
```

[The native capture test](../../CopperScreen.Lightweight.Tests/NativeRecordingTests.cs)
used 180 logical display ticks at 60 Hz with five presentations withheld
each second. It paused and resumed at tick 90. Every decoded RGB picture
and stereo block matched the owner's output. The last picture matched the
separate PNG. Both sets of interlaced scanlines were examined for the
first bright field. The independent runner boot used a released CD32
pad on port 2. All PCM blocks and flash fields matched. With
`--check-rasters`, the verifier also rebuilt the interlaced pictures
from unprocessed chipset fields. Field duration determined each parity.
The check accounts for horizontal blank and the short NTSC lines.
All 331 RGB hashes matched. Omit `--check-rasters` to skip this extra
check and its 1.4 GB of private memory and raster dumps.

| Player | Recorded fields | Stereo pairs | Maximum timestamp error | Three picture minus tone offsets |
| --- | ---: | ---: | ---: | --- |
| PAL | 151 | 144961 | 41.67 µs | −10.08, −10.08, −10.08 ms |
| NTSC | 180 | 144144 | 50.00 µs | −1.00, 0.00, +1.00 ms |

The player tests above with no attached serial pad enter playback at a
slightly different phase. Their cue measurements are reported separately.

## Release execution cost

The default A500 interpreter allocated zero managed bytes over both
stable-geometry windows below in the reference and the development
build. Cycles, CPU, hardware and output fingerprints were identical.
The startup window and diagnostic runs do not establish this result.

| Runner case | Warm-up + measured fields | Final cycle | CPU | Hardware | Output |
| --- | --- | ---: | --- | --- | --- |
| `--synthetic-paula-dma --wide-output` | 600 + 7200 | 1104854472 | `B989900F07DAE585` | `B24A04FB4540ECA0` | `01A590DC26B10161` |
| Spooky Town fixed, Kickstart 1.3 | 3600 + 1640 | 744434196 | `ACFFBA524E425C72` | `0202A75C47A7B1B8` | `F4B8C14B4E9CCB7B` |

For a separate optimized-code comparison, tiering was disabled and
JIT disassembly captured on the Spooky Town boot (300 + 320 fields).
The normal OCS specialization contained no inspector, debugger or trace
calls. With `--inspect-field 592` the distinct inspector specialization
was present. Both runs produced `BF74803A58D05FD9`. The unarmed path
keeps OCS as the first dispatch. The dispatchers have more choices.
The generated ExecuteFrameCore grew from 1140 to 1195 bytes, GrantCpuWord
from 959 to 1033 and the OCS AdvanceToCpuGrant specialization from
956 to 965. Code size is not a speed measurement.

**Throughput retention is unmeasured.** This CPU has no hybrid P-core
topology. It cannot satisfy the historical placement protocol. The
existing [performance procedure](https://github.com/ilehtoranta/CopperScreen/blob/265d6601888818e07800cfb25936f3773b1b940e/docs/engine/PERFORMANCE.md),
Normal priority, host-load policy v2 and historical inputs remain
unchanged. No runner smoke-test FPS was used for acceptance.
