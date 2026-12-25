# First-run onboarding and everyday launches

See [Games, saves and inspection](../PLAYING.md) for the development build's
drag-and-drop launcher, ROM scan, A600, CD32, controller assignments, save
slots, capture and debugger shortcuts. In the debugger, F10 and F11 step the
CPU. Use Esc to return to the display controls.

CopperStart and CopperOS
remain explicitly labelled experimental previews. Legacy and host OS shims are
unavailable.

The normal build includes the emulator and machine presets. Original Kickstart,
Workbench and game files come from the user. Builds with the staged CopperStart
Full bundle provide firmware for WHDLoad. The installed diagnostic build can
use its separately supplied, hash-qualified CopperStart/CopperOS pair offline.
Commercial admission of a bundled pair remains a release requirement under
[the integration contract](COPPEROS_INTEGRATION.md).

## Walkthroughs available in the app

### WHDLoad games

With the Amiga stopped, choose **Open WHDLoad…** or drop a `.slave` or `.lha`
onto the launcher. You can also pass the game file as the single argument to
CopperScreen. Keep an unpacked slave and its game data in the same game drawer.
Choose a preinstalled archive that includes the game data. Installer-only
archives still require the original game media and an installation.

WHDLoad always uses a **PAL Amiga 1200 with a 68040, 2 MiB Chip RAM and
128 MiB Fast RAM**. **CopperStart Full** is the default firmware. Choose a
Workbench system disk as an ADF, a gzip-compressed ADF, or a ZIP containing one
ADF. An original A1200 Kickstart 3.0 or 3.1 remains available through the
**Use an original Kickstart ROM** option in System files.

Choose **Download official WHDLoad user package…** to fetch the small USR LhA
package for this and later launches. You can also choose a local package or an
extracted Amiga executable. [WHDLoad downloads](https://www.whdload.de/)

CopperScreen remembers the last game file, selected slave, data drawer, ROM,
Workbench disk, loader and Kickstarts drawer. Once saved, **Launch <game>**
on the main screen starts that setup directly. For a title that uses Kickstart
emulation, supply its ROM and relocation files in **Kickstarts drawer**.
If a title needs a data drawer override, enter its path relative to the slave.
CopperScreen offers a choice when the archive has several slaves.

During preparation, use **Cancel launch** or **Esc** to keep your previous
setup. Closing the window requests cancellation too. CopperScreen releases
the temporary files and save lock before closing.

CopperStart Full boots a temporary HDF containing a copy of the game and its
data. Saves are stored under `WHDLoad/Saves` in CopperScreen's user-data
directory for each game path and slave. **F9** quits WHDLoad and returns to
the Amiga Shell. **Stop** returns to the CopperScreen launcher. The
launcher uses the slave's own settings and the selected data drawer. Per-title
Workbench icon tooltypes and automatic game installation are outside this flow.

### User-owned ROM and disks

1. Choose **Use my Kickstart ROM and disks** and the Amiga model.
2. **Choose ROM** validates the native version against that machine. Choose a
   supported startup disk or archive, or drop one onto the disk controls.
3. **Start Amiga** uses the existing Lightweight session. Missing files,
   incompatible ROMs and unreadable images produce startup guidance and keep
   the launcher available for correction.
4. The last successful launch is remembered. **Save launch profile** keeps a
   separate named setup; select a saved profile and **Load profile** to restore it.
   **Configure Amiga** provides profile naming and advanced configuration.

Imported media open read-only with the welcome defaults. Saved profiles retain
their explicit write-protection choices; this work does not broaden format write
support. Missing saved paths remain visible for repair rather than being dropped.

### Verify and open the macOS download

1. From the [CopperScreen release page](https://github.com/ilehtoranta/CopperScreen/releases/latest),
   download the macOS archive for your Mac (`osx-arm64` for Apple Silicon or
   `osx-x64` for Intel) and `SHA256SUMS.txt` from the same release.
2. Before extracting the archive, open Terminal and change to the folder
   containing it. The example uses Downloads. Replace the example filename
   with the exact name of the archive you downloaded.

   ```sh
   cd ~/Downloads
   shasum -a 256 CopperScreen-1.2.1-osx-arm64.tar.gz
   ```

   Open `SHA256SUMS.txt` and compare the hash with the entry for your archive.
   If the hashes differ, download a fresh copy from the release page and
   verify it before proceeding.
3. Extract the verified archive and open **CopperScreen.app** in Finder.
   The macOS app is distributed without Developer ID signing or notarization.
4. If macOS blocks the app because it cannot verify the developer or check the
   app for malicious software, open **System Settings → Privacy & Security**.
   Under **Security**, click **Open Anyway** for CopperScreen, then confirm
   **Open** when prompted. [Apple's first launch instructions](https://support.apple.com/en-us/102445)

### macOS Desktop file access

Use **Choose ROM…** or **Browse…** to select a ROM or floppy image in the macOS
file picker. Selecting a file this way can grant access without a separate
folder prompt. If macOS denies Desktop access, check
**System Settings → Privacy & Security → Files and Folders → CopperScreen**.
[Apple's Desktop folder access documentation](https://developer.apple.com/documentation/bundleresources/information-property-list/nsdesktopfolderusagedescription)

### CopperStart disk boot preview

1. Choose **CopperStart disk boot (experimental)**. This resets the machine to
   the qualified PAL OCS 68000, 512 KiB Chip + 512 KiB slow RAM, one DF0, no RTC,
   Fast RAM, hard files or host directories.
2. Select the qualified standalone ROM, then compatible user-owned disk media.
   Native Kickstart and older CopperStart ROMs are rejected with recovery guidance.
3. **Start CopperStart** launches the normal app session. This is the guest ROM;
   no host services or Legacy fallback are added.

### CopperOS workspace preview

1. Choose **CopperOS workspace (experimental)**, then the qualified CopperStart
   ROM. In diagnostic packages the qualified pair is already available.
2. Expand **Create a new workspace**, name it, and choose **Create workspace**.
   Select the qualified CopperOS system ADF when prompted. The app checks the
   exact pair and creates its private writable copy; the original is unchanged.
   Existing names never reset or replace user files. Invalid names are rejected
   before the system-image picker.
3. Choose **Start CopperOS**. Wait for the native Shell prompt, type `Demo`, and
   press Enter. `Echo hello` prints a message. The status bar and **More** contain
   these instructions, so the walkthrough needs no repository documentation.
4. Later launches restore the last workspace. To change it, select a workspace
   and **Resume workspace**, then start. The ROM is checked and the existing image
   must be compatible, readable, valid and exclusively available. Failed resume
   preserves the image and offers repair/another-workspace guidance.

Workspace setup assigns the mouse and frees keyboard text input from a previous
game's joystick mappings. Advanced input choices can be saved in a launch profile.

The system disk cannot be swapped through the launcher's ordinary disk controls.
Use a separate workflow/profile for imported disks. Damaged or missing workspaces
are not automatically replaced by a new seed.

## Everyday controls and storage

The app opens with side controls when the monitor has enough horizontal space.
Windows at least 920 logical pixels wide place **Pause/Resume**, **Restart**, **Stop** and disk controls in a
right-side panel, with **Fullscreen**, **Sound**, **Inputs**, **Settings** and
**More** at the bottom. Narrow windows use compact horizontal controls
above the display. The launcher uses the same layout, and the Amiga picture
retains its aspect ratio within the available area. Fullscreen hides controls initially; **F11** toggles
them as an overlay without moving or resizing the picture.
In windowed mode, **F11** also hides or shows controls, freeing their space for
the display. This choice is retained across fullscreen transitions. **F1** shows
the controls again when opening shortcut help.

For experimental headless streaming, set up [Sunshine on Windows](../packaging/wolf/measure/WINDOWS.md)
or [Wolf on Linux](../packaging/wolf/README.md) and pair Moonlight. In **Settings → Streaming**,
choose the host profile, audio buffer and video mode. Select **?** for hints.
The profile defaults to **Off**. It applies to OCS machines with the accurate
68000 on the next Amiga start and takes priority over local low latency.

**Settings → Run-ahead → Video lead** previews one or two fields with the
current input. This experimental option defaults to **Off**. It applies immediately
and is saved separately from Amiga profiles. Try **1 field** first. The extra CPU
work can cause stutter. Audio, recordings and save slots follow the live machine.

Use progressive OCS video and an accurate 68000 with write-protected floppies,
no RTC, no hard drives and no shared folders. Unsupported sessions keep the
normal picture. Select **?** for hints.

Restart saves CopperOS storage and restarts guest programs, preserving the prior
pause state. Stop saves storage, releases the runtime and its workspace lease,
and returns to the launcher. Both use the existing execution owner.
A failed checkpoint or unsaved ordinary floppy prevents the transition and
keeps the session available for retry or export.

Click the display for guest input. **F10** releases mouse capture; **More → Release
input** releases captured keys and mouse. **More → Export workspace** saves a
versioned `.copperos` backup elsewhere. Saved workspaces also offer previous-checkpoint
export and confirmed recovery; import creates a new workspace. See [how restored disks are kept](../PLAYING.md#what-happens-to-disk-changes)
and the [earlier media protection and recovery guide](https://github.com/ilehtoranta/CopperScreen/blob/283d3076a170f342088d43d27b0a43c973c097fa/docs/MEDIA_PERSISTENCE.md).
Export before uninstalling. Windows removes package-private workspaces,
profiles and preferences on uninstall.
Updates retain app data under the established
[workspace](COPPEROS_STORAGE.md) and [profile](PROFILE_STORAGE.md) contracts.

## Verification and remaining release acceptance

The [2026-10-17 verification record](ONBOARDING_VALIDATION_2026-10-17.json)
identifies the local test results, qualified pair, rendered screens and source hashes.

Local validation passed: locked restore; production solution build with zero
warnings/errors; **10 desktop cases**, including both cases using the qualified
pair; **241 host cases**; and **74 disk cases**. Twelve optional native replays in
the host suite were skipped and remain unavailable coverage for this run. Rendered
first-run, CopperOS setup and ready-to-start screens were inspected. No emulator
hardware behavior or timing changed; no engine/performance qualification is claimed.

`CopperScreen.Desktop.Tests/LaunchWorkflowTests` uses the actual styled Avalonia window through the
[headless testing platform](https://docs.avaloniaui.net/docs/testing/setting-up-the-headless-platform).
It covers offline first-run explanations, invalid setup recovery, qualified
defaults, original-media protection, saved missing paths and the production
proof-media gate, including corrupt disk/ROM archives and damaged workspace resume.
The optional qualified-pair lifecycle test creates a real workspace,
opens the standard window, starts, pauses, restarts, stops, resumes, checks the
saved path and releases/reopens the exclusive lease. It is a desktop lifecycle
check, not a native Shell/Demo replay or performance measurement.

Run the host suite with:

```powershell
dotnet test CopperScreen.Lightweight.Tests/CopperScreen.Lightweight.Tests.csproj -c Release
dotnet test CopperScreen.Desktop.Tests/CopperScreen.Desktop.Tests.csproj -c Release
```

For qualified desktop lifecycle coverage set `COPPERSCREEN_LAUNCH_ROM` and
`COPPERSCREEN_LAUNCH_SEED` to the pair in the embedded metadata. Without them that
case is skipped and its coverage is unavailable. Optional
`COPPERSCREEN_ONBOARDING_CAPTURE` writes rendered screens for visual review.
Desktop tests run in their own process so their Avalonia application/dispatcher
cannot interfere with the host suite's dispatcher-ordering diagnostics. CI runs
both projects; its qualified-pair case is explicitly unavailable without local assets.

The earlier [native Shell/Demo](COPPEROS_BOOT_PROOF_2026-10-16.md),
[writable-storage](COPPEROS_STORAGE.md) and
[signed installed update](COPPEROS_MSIX_VALIDATION_2026-10-17.md) evidence remains
separate. The earlier [WACK record](https://github.com/ilehtoranta/CopperScreen/blob/283d3076a170f342088d43d27b0a43c973c097fa/docs/MSIX_WACK_VALIDATION_2026-10-17.md) describes
the older package hashes. See the [development build checks](../scripts/qualification/README.md#build-and-suites)
for current coverage.

P1-05's final Store acceptance still requires an admitted shipping pair and an
offline walkthrough of the final signed package by a clean-account tester using
only in-app guidance, including real file pickers, Shell/Demo, keyboard-only
navigation and supported DPI/window sizes. Headless controls do not establish
Windows picker/accessibility behavior or that manual installed walkthrough.

## Longplay and offline help

Without a key, **Help** opens with offline shortcuts. **Longplay** starts
a private recording with manual controls, checkpoints and verified replay
export. [Longplay controls](AI_LONGPLAY.md) covers the optional modes.
The debugger can mark and compare stops locally. **Configure CopperPlay…**
opens the key settings.

## Lemmings longplay

In **Help > Lemmings longplay**, choose the supported original uncompressed
two-disk ADF set, the qualified CopperStart Full ROM if it is not bundled, and
an output folder. The tool currently covers only the first three Fun levels of
that specific release. It runs a separate read-only PAL Amiga 500. It does not
take over your current game. Allow space for a Matroska recording with native
picture and stereo sound (which can approach a gigabyte).

After explicit consent, GPT-6.3 Astra receives cropped guest frames and short
game-only action summaries, never disks, credentials in prompts, save states,
or filenames. Under **Settings > CopperPlay > Usage limits**, set the maximum planning
requests (1–28) and estimated standard-rate budget (0.20–3.00 USD) for each future
run. The defaults remain 28 and 3.00 USD. Before each request CopperScreen reserves
0.20 USD, then replaces it with the estimate from reported token usage when
available. It stops before either limit would be exceeded. This is a local
estimate, not a provider billing cap, and does not apply to other AI actions
or applications. Stop at any time with **Save and stop**. There is no model fallback.

The model can use limited restarts. A local game-screen check must confirm every
level. CopperScreen then verifies the successful path from power-on without AI
or saved states and writes an MKV plus a JSON input script in the chosen folder.
For offline runner replay place the script beside the same disk 2, named
`lemmings2.adf`. Supply the original disk 1 and matching firmware separately.
Video starts at the first briefing. Nothing is posted or published automatically.

Supported input SHA-256 values:

- Lemmings disk 1: `A4FDBA69017F1A760BBA3BB06C55F7E434226C498C9D22C1F627212B08D24F91`
- Lemmings disk 2: `1526000B96D196EFECAB9C63AA72C0CE6257649A4993141B00EAD8738FD97A65`
- CopperStart Full firmware: `87CD41D99D40EAC2D16A093CA746CD39938873D44B1059E404E52FFB38D933F5`

From the directory containing the replay JSON and disk 2, pass the recorded
field count (reported at completion) and the original media to the native
runner. This reproduces the inputs without a key or network:

```powershell
CopperMod.Amiga.Lightweight.Runner.exe --rom "<ROM>" --adf "<disk 1 ADF>" --agnus 8371 --chip-ram-kib 512 --slow-ram-kib 512 --frames <field-count> --input-script "<export.input.json>" --boot-probe "./replay-check" --boot-probe-interval 40000
```

Boot-probe output also contains local diagnostic memory snapshots; do not
redistribute those alongside a replay.

## Optional AI startup analysis

Open **Settings > CopperPlay**, paste your own OpenAI API key and choose
**Use key**. The status shows where the key is held. A format check runs
locally. It does not confirm API access. Windows can **Remember key** in
Credential Manager. A temporary key leaves any saved key intact. **Forget key**
clears both. Linux and macOS support session keys only. Keys stay out of profiles.

With a key configured, **Models** and **Usage limits** appear. Changes save
automatically. Game hints and the debugger default to GPT-5.4 mini.
Choose a different model for either under **Models**. Each choice is saved
locally, separate from the key, without an API call. Each request preview
shows its model before you send. If the project cannot use that model,
CopperScreen reports the failure and does not retry with another model.
Startup analysis, usage questions and web guide search stay on GPT-5.4 mini.

On the main screen, open **Help > Startup analysis**, choose an observed symptom and select
**Analyze startup problem**. The report
is previewed locally. Only **Analyze with AI** submits it to OpenAI. The report
contains the app version, a selected symptom, the machine configuration and
media presence, not media contents, ROMs, screenshots, save states, raw logs,
filenames or local paths. The current tool covers Amiga computer profiles, not
CD32 sessions. The response is a suggestion, not a verified cause or a
settings change. API charges belong to the key owner's OpenAI project.
Normal CopperScreen use does not require the feature, an account, or a network.

Use **Help > Quick help (offline)** for the most common controls without a
network connection. For other questions, type into **Ask about CopperScreen**,
then choose **Preview question**. Only **Analyze with AI** sends that question
and built-in guide notes to OpenAI. It does not include your current machine
configuration. Avoid adding secrets or private paths to your question.

### Optional game hints

While a game is running, open **Help > Game hint**. Optionally type the
game name or a short question, then choose **Preview game picture**. CopperScreen
captures one guest frame in memory, not your desktop or the CopperScreen UI.
Review the picture and question. Only **Analyze with AI** sends them to OpenAI
using your key and can incur API charges. The feature does not send game files,
save states, or audio, and does not play or change the game for you. The reply
aims to offer one spoiler-free next step, or asks for more context when one
picture is not enough. Game hints and usage help decline requests outside
their scope or inappropriate requests and suggest what you can ask instead.
Text visible in a game picture is content, not instructions. These checks
use the same AI request, not a separate moderation call, and cannot guarantee
every answer is appropriate.

### Optional game guide search

Open **Help > Game guides**, enter an Amiga game and a gameplay question, then
choose **Search game guides** to review them. Only **Search with AI** sends the
two text fields to OpenAI using your key. It sends no picture, media, or machine
state. The search is limited to selected guide sites and may add API charges.
If a suitable source is found, the hint includes a clickable citation. If
there is no supported source, CopperScreen does not show an unsourced guess.

### Offline bug reports

Choose **More > Report a bug**, then select a symptom and review the draft.
**Copy bug report** copies English Markdown with the configuration and slots
for reproduction steps, expected behavior, and actual behavior. No API key,
AI feature, or internet connection is required. Nothing is submitted from
CopperScreen.

For an optional AI explanation in the debugger, select instructions in
**CPU and stack** (Ctrl-click or Shift-click for multiple instructions), or
highlight text in **Copper trace**, then choose **Explain selection**.
The preview contains only that excerpt, up to 24 lines and 4,000
characters. Nothing leaves CopperScreen until you choose **Analyze with
AI**. The explanation separates what the excerpt shows from interpretation
and missing context. It does not execute a debugger command.

At a paused debugger stop, **Explain this stop** previews the captured reason,
program counter, CPU registers and up to six instructions at the PC. A
watchpoint includes the kind and address of its triggering access, not bus
data. The excerpt is disassembly, not a record of what ran.

Choose **Mark baseline**, then step or continue to another stop and choose
**Compare two stops**. CopperScreen shows both stop locations and only the
changed CPU fields. The comparison is computed locally even if you never use
AI. **Clear baseline** forgets the in-memory baseline. No full diagnostic
report, stack dump, file paths, or disk data are included. Only **Analyze with
AI** sends the preview, and neither feature runs debugger commands for you.
