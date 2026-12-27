# CopperScreen on itch.io

The paid Windows x64 download includes CopperStart Full, CopperOS and Copperzoid. The itch.io desktop app applies updates from a stable butler channel. Website buyers can download and unpack the new ZIP from the same project.

## Produce the inputs

Build the Universal Full ROM with CopperStart's `build/Build-DiskBootRom.ps1 -Universal`. Build the matching CopperOS desktop payloads and keep their native replay results with the exact ROM and GUI hashes. Use CopperStart's `build/Build-Cd32Nonvolatile.ps1 -ArtifactRoot <new-output-directory> -Python <python>` to produce the EEPROM library.

In AmigaSoftware, the Copperzoid build accepts `-CopperStartOnly`, `-ApplicationDirectory` and `-Cd32Output` for the double-density FFS release floppy, native desktop files and CopperStart CD32 disc. Pass the library binary with `-Cd32NonvolatileLibrary`. The disc builder uses `pycdlib` 1.22.0 and adds a CopperStart boot record made for this disc. The sound effects are generated from tones and noise by the asset builder. The stock ROMs and third-party disc used in local testing stay out of the bundle.

Use the desktop manifest and game files to create a fresh FFS image candidate:

```powershell
python scripts/build-copperzoid-desktop-image.py `
  --copperos-root <CopperOS-checkout> `
  --desktop-directory <matching-desktop-payloads> `
  --copperzoid-directory <exported-game-application> `
  --output-directory <new-HDF-output-directory>
```

The image recipe checks the desktop manifest and verifies the filesystem. Native runtime qualification is recorded separately. Replay the exact proposed ROM and media before changing the pinned firmware and HDF identities. The bundled floppy is copied into user data on first use, the HDF uses the existing personal disk workflow, and the CD image is mounted from the installation.

## Package and validate

Before pushing to a public channel, complete the
[CopperStart configuration release gate](RELEASE_QUALIFICATION.md#copperstart-configuration-release-gate)
for the final package. Include the CopperOS desktop sweep for paid Full.
For a Mini demo, run the boot and Exec sweeps with its own ROM.

Use the [guarded publisher](RELEASE_QUALIFICATION.md#automated-publication)
with the final ZIP. It runs the required sweeps before invoking Butler.
Keep the paid channel and demo channels separate.

Stage the qualified ROM and HDF with `prepare-copperos-bundle.ps1`. Put `Copperzoid.adf` and `Copperzoid.iso` in the same game media directory. Build from the CopperScreen repository:

```powershell
./scripts/package.ps1 -Itch -ItchProjectUrl <itch-project-url> -CopperzoidMediaDirectory <game-media-directory>
butler validate <package-output>/CopperScreen
```

The staging folder and direct ZIP include the launch manifest and game media. Install two build versions through a restricted itch.io project to check the app launch and patch. Create files on the HDF and save scores before applying the patch. Verify the HDF, ADF, settings and CD32 EEPROM on reopen. Also unpack the ZIP and open the application from the extracted folder.

Use the same `windows-x64` channel on every release. Set `--userversion` to the numeric CopperScreen release version in the build. With a project URL in the form `https://owner.itch.io/project`, the packaged app offers **More → Check for updates**. This command queries itch.io only when selected and offers to open the store page. A private itch.io project cannot serve the public version query. [itch.io build and update guidance](https://itch.io/docs/butler/pushing.html#looking-for-updates)

Add only replayed CD32 titles and tested ADF/HDF operations and configurations to the listing. Include installation instructions, screenshots from the candidate, the price and the support contact. Confirm the buyer distribution terms for the CopperStart, CopperOS and Copperzoid material with the release owner.

## CopperScreen 1.2.2 native Copperzoid replays

The Universal Full ROM was built with the CSUN SFS2 write policy. Its reset bank shows a floppy loading message and preserves the CD32 startup script's seek result on the 68EC020. The release floppy uses the same game and data files as the RC4 floppy in a DOS1 filesystem. The HDF and CD32 ISO use the RC4 seeds.

| PAL profile | Observed behavior |
| --- | --- |
| A500 | The FFS floppy showed the loading message and title. Escape opened the guest menu, Return relaunched the game, and play scored 50 points. |
| A500+ | The FFS floppy showed the loading message and title. Escape opened the guest menu, Return relaunched the game, and play scored 50 points. |
| A1200 | CopperBench launched Copperzoid, Escape returned to the desktop, and a second launch reached play and scored 50 points. |
| CD32 | The ISO reached the game, Blue opened the disc menu, Red relaunched it, and play scored 50 points. |

| Release input | SHA-256 |
| --- | --- |
| CopperStart Universal Full ROM | `AF5DC7944A5AC1F49BB77D1A8440D0087E4610FD529134D4B8F37EA6808804CE` |
| Copperzoid ADF | `43C57E4BEBD9DE4478CD5F9AD070690BE2DD7710B5E4F25049B75655A7891A2A` |
| CopperOS HDF | `AA6F7C315018A4841C0739A7D1F9ECE310F3442D4C61BC123EE017F444107F61` |
| Copperzoid ISO | `426C0306B631A253069E0D8A019F73D012CE81238FFB3CDD2762ADC2F52146FD` |

## CD32 persistence qualification

Copperzoid uses two named `nonvolatile.library` items for CD32 scores. The disc supplies the guest library and the host retains the 1 KiB console EEPROM. The library stores records alongside the other titles, keeps the factory area, and refuses a write that needs more room. Copperzoid shows **NOT SAVED** if the write fails. Both CopperStart and stock 40.60 read the new 100-byte probe item alongside the stock ROM's existing names and a delete-protected record. The stock ROM also read the actual Copperzoid score of 150. The separate nearly full fixture stayed byte-identical and the game showed **NOT SAVED**. [AmigaOS nonvolatile storage API](https://developer.amigaos3.net/autodocs/nonvolatile.library/)

## Development replay evidence

These are diagnostic replays with the existing Universal Full candidate SHA-256 `661F115E7C6B31EAB300DC6E7B7FA237B5B079CF072406E39AD4EA398A8D3A52`.

| Profile or disc | Observed behavior |
| --- | --- |
| PAL A500 and A500+ | The double-density OFS ADF reached the game. Escape at the title opened the guest menu and Fire relaunched it. A native A500 save wrote score 150 to the floppy. A new A500+ process booted the saved copy and displayed the score. |
| PAL A1200 | The explicit FFS HDF reached CopperBench. Clicking the tile or pressing C launched Copperzoid. Escape returned to the same desktop and a second launch reached the game again. Score 150 appeared after the saved HDF was opened in a new process. |
| PAL CD32, Copperzoid | The Mode 1 ISO 9660 disc booted with 2 MiB Chip RAM, no Fast RAM and normal disc timing. Blue returned to the disc menu and Red relaunched the game. Pad-only play and initials entry saved score 150. A new process showed that score in the table with the prior title records preserved. |
| PAL CD32, Sqrxz v1.2 | The developer's Mode 1 ISO reached the title and gameplay with the same stock-memory settings and scripted pad input. Disc SHA-256 `F3ECFD7F9D8840EE80F59E8EEE3DEE757E3F6E8498B6CD2C9480A3AFE030C988`. [Retroguru's Sqrxz downloads](https://www.sqrxz.de/sqrxz/) |

| Candidate media | SHA-256 |
| --- | --- |
| Copperzoid ADF | `9DA8217F9968C1475850E449A1F94122052D45CD429499B04434F07F7853EA28` |
| CopperOS HDF | `AA6F7C315018A4841C0739A7D1F9ECE310F3442D4C61BC123EE017F444107F61` |
| Copperzoid ISO | `A9743F6170E24F43467FB40AFC64B32153F94E8BA12B8BA2A65D385B497D4C07` |
| Disc EEPROM library | `28A6A46F6126720707D908FB062FE22A52339E04759D16F23028A85F8BF729B4` |

A local butler run validated the Windows launch manifest and patched two copies of a self-contained smoke build. Separate sample user files kept their hashes. CD32 booted an owned mixed data/audio CUE inside a ZIP, and the runner reported disc removal and reinsertion. Engine tests also covered CD audio decoding and playback. The buyer-title replay above used a standalone Mode 1 ISO.

The candidate's PAL A1200 filesystem suite passed all eight owned DD/HD OFS and FFS floppy write cases, including MFM export and a fresh protected boot. The tailored A1200 HDF replay used an explicit 8 MiB DOS1 partition with `DH0:2:32:0:255`. Keep those results tied to the candidate hash above.

The November 28 and November 29 Universal ROM builds both returned `ERROR_DEVICE_NOT_MOUNTED` in the A1200 tagged SFS reformat case on an existing volume. A fresh Universal build from CopperStart `cbbecfc` linked a reset bank, then failed at the CD32/filesystem extension's code limit. The linker needed 532,750 bytes and the bank had 524,236 available. The CopperScreen firmware pins continue to select the earlier qualified bundle. The paid build also needs the restricted itch.io desktop install and update rehearsal.

## Listing draft

Play Copperzoid, an original 100-chamber Amiga brick breaker, in CopperScreen for Windows x64. CopperStart Full and the game are included with the purchase. Start from floppy on Amiga 500 and 500+, open Copperzoid from the CopperBench desktop on Amiga 1200, or boot the included CD32 disc. Each profile gives you a place to return and start a new game. Scores persist across sessions.

Install with the itch.io desktop app to receive updates. If you download the ZIP, extract it, start `CopperScreen.exe` and check this page for new versions. See the tested media list here for the disc editions, disk formats and profile settings you can use with your own images.

Add the tested media list from the accepted build, the screenshots, the price and the support contact before making the page public.
