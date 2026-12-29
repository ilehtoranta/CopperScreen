# Longplay

For Rainbow Islands or Lotus 2, see [Autonomous play](#autonomous-play).

Open **Longplay** on the main toolbar. Choose **New longplay** to record,
**Resume longplay…** to select a checkpoint, or **Video export settings**
to save presentation defaults. The separate **Lemmings longplay** workflow
covers a specific two-disk release.

Manual play, notes, recording, checkpoints and replay export work offline.
Set a key in **Settings → CopperPlay** to reveal the mode selector.
New runs start in **Manual**. Select **AI assisted**, **Direct**,
**Navigation** or **Autonomous** and allow planning before requesting a move. Changing
modes clears consent. Direct, Navigation and Autonomous lock once their state is recorded.
Restoring a locked checkpoint keeps those restrictions, including offline.

**Usage limits** sets the estimated spending limit for new runs and renewals.
Assisted play and Lemmings also use the request limit. Direct, Navigation and
Autonomous use the spending limit alone. Review your selection before authorizing a run.

Astra gameplay requests permit up to 10,000 output tokens (including reasoning);
Luna trial requests retain the 1,800-token cap. The cost estimate reserves the
actual per-request maximum before sending and reconciles reported usage afterwards.
A small spending limit may therefore prevent an Astra request from starting.
For structured trial/direct/navigation requests, a token-limited response with
fully settled usage and a matching response ID is discarded without advancing
the guest, then retried at most once if the spending limit still permits it.
Missing or ambiguous usage, or a request interrupted before a receipt, remains
paused; the application does not guess the charge or resend it automatically.

1. Enter a free-form gameplay goal, such as “reach the first checkpoint.”
   Continue from the current emulator frame, or select game media and boot it
   in a private machine. A new Amiga floppy game can use the configured profile
   even when no session is running. You can also choose a raw HDF or an installed
   WHDLoad archive or slave and use the standard system-file settings. For optical media, first open a CD32
   profile in the main window. The active machine and original media are not
   changed. The base media are read-only; guest hard-disk writes stay in the private run.
2. Select a local output folder and create the private run. At this point no
   OpenAI request has been sent. Use the manual controls or opt in and
   select **One AI move** or **Play with AI**. The guest pauses during requests.
   **Pause** stops the loop at the next safe point. Add or change the current
   gameplay note at any pause. If a floppy game asks for the other disk, use
   **Swap DF0 (.adf)** to select it in the private run.
3. Choose video and guide starts independently. You can enable either from the
   origin, mark the current point while paused, or supply a description of a
   screen to look for. If the model thinks a described screen is visible, the
   run pauses before applying the proposed move so you can check and mark
   the desired output. Only actions from that marker onward are in its output.
4. Use **Save and stop** and reopen the same private checkpoint later with the
   original profile and initial media. Keep its .media folder next to the checkpoint. If you booted fresh, select that boot
   medium again when opening the checkpoint. Resume is paused and does not
   reset either request count or estimated cost.
5. Check the game result and select **Export checked replay**. CopperScreen
   replays the accepted guest moves locally, matches the native framebuffer
   after each accepted move, and writes the selected outputs only on success.
   A model claim that the goal is complete is not a game-wide verification.
   The guide lists confirmed control inputs and waits, not unstated puzzle
   solutions. Video is a local MKV with guest audio and no inference pauses.

## Autonomous play

Choose **Autonomous** in Longplay to let GPT-6 Luna play Rainbow Islands
or Lotus 2. Both games work entirely through the desktop controls. The driver
has been tested on [two specific floppy editions](../tools/LongplayProbe/README.md#starting-position).
CopperScreen checks the extracted DF0 disk contents. Renaming a file has no effect.

1. Choose the PAL **A500 Kickstart 1.3** profile and your own ROM. Configure an
   OpenAI API key under **Settings → CopperPlay**. The autonomous driver uses
   `gpt-6-luna` regardless of your model choice for hints.
2. Open **Longplay → New longplay**. Check **Boot from media**, then **Select game
   media** and choose your ADF or a ZIP with one floppy. Choose an output
   folder. You can leave the objective blank. Select **Create private run**.
3. Switch **Mode** to **Autonomous**. Choose **Prepare opening** to boot on
   a private copy and navigate the menus locally. Rainbow uses Space for a
   credit and F1 for one player. Lotus uses the default one-player game with
   manual gears and Fire to accelerate. The opening is saved only when the
   player is active in round 1 or the car is ready on the Forest grid.
   Cancelling setup leaves the original position intact.
4. Choose **Run limit (USD)**, check **Allow AI planning** and select
   **Play full game**, **Play next round** or **Play next course**. The
   default estimate limit is USD 0.10, capped by the Longplay settings.
   This mode uses a spending limit, including unsuccessful trials. A run
   can require many requests. Your account is billed for actual API use.
5. The preview shows local attempts and independent joystick replays.
   A full run can take hours. The picture can repeat or stay still while
   the simulated field count advances. CopperScreen saves a round or
   course only after replay reaches the next objective in order and
   reproduces the complete machine state. A full game requires 28 rounds
   including seven guardians, or all eight courses ending in Storm.
   The recording includes time to see the ending.

See [desktop verification results](../tools/LongplayProbe/README.md#autonomous-desktop-runs)
for complete runs, example costs and offline replay checks. Your results
and costs can vary.

**Pause** abandons an unfinished stage. An outstanding request can take
time to settle. If you pause or a plan falls short, allow planning again
and choose a Play command to retry from the last verified position.
After **Save and stop**, use **Resume** to re-enable the controls.

To reopen a run later, select the original media and **Open longplay
checkpoint**, then **Restore private run**. Restoration checks the
recorded inputs offline. Play uses the remaining budget. Adding another
budget requires separate authorization. Keep the checkpoint and its
local usage ledger on the same machine.

You can also start from a fresh manual Longplay at the playable opening.
An older Rainbow setup with an empty Direct queue and no AI activity is
supported. Runs with prior planning, queued moves, learning or disk swaps
need a fresh start. Autonomous checkpoints are locked to this mode.
Older CopperScreen versions cannot read these version 3 checkpoints.

**Watch verified replay** replays the accepted gameplay from the opening
without API access. **Export checked replay** rechecks the setup and writes
the private `.origin` and `.input.json` files. For an MKV or a Markdown guide,
enable the corresponding recording option before play. You can also use
**Video from opening** or **Guide from opening** under **Recording** after
play to leave the boot menus out of that output. Clean autonomous video
uses the preview's PAL view with stereo audio. The original interactive
setup limit stays at 30,000 fields. The joystick recording stores up to
500,000 additional fields.

### Playback and privacy

During live play Luna receives selected game images, stage instructions and
readings such as the car position. Private simulations and verification run
locally. ROMs, disk images and saved machine states stay on your computer.
Treat checkpoints and exports as private. For developer diagnostics see
[Autonomous feedback runs](../tools/LongplayProbe/README.md).

### Portable playthroughs

Open **Longplay → Sample playthroughs** and choose **Rainbow Islands · 28 rounds** or
**Lotus 2 · 8 courses** under **Sample playthroughs**. Both work offline
with your own matching game disk and Kickstart 1.3 ROM. You can also use
**Open playthrough** with the standalone `.copperplay` files from the GitHub
release. The same files are in the application's `Samples` directory.

After **Prepare opening** and a complete autonomous run, choose **Save portable
playthrough**. Select the matching Kickstart 1.3 ROM. CopperScreen restarts a
private PAL A500, replays the inputs and checks every stage and the ending
before saving a `.copperplay` file in the run folder.

Choose **Longplay → Open playthrough…** and select a script. Check the
machine summary, chapters and estimated duration. The estimate includes setup
at nominal PAL speed and excludes optional synchronization waits.

CopperScreen checks configured ROMs and floppies, recent disks and up to eight
previously matched pairs. Only these known paths and the files you select are
searched. The matching ROM and ADF can be inside ZIP archives. Missing or
changed files can be replaced with **Choose ROM** or **Choose disk**. The app
checks both SHA-256 hashes again at launch. Matches are remembered locally in
recent-session.json and leave the active machine configuration unchanged.

Choose **Play**, **Verify replay** or **Export video** when ready. Opening a
script alone starts no emulation. The script
contains media hashes, setup actions, joystick inputs, chapter positions,
verification data and a request count. It contains no ROM, disk, snapshot,
API key or spending permission. Playback works offline.

New saves use the [open v2 format](COPPERPLAY_V2.md). It checks game RAM at
chapter boundaries, completion and the end. A late chapter can wait up to
150 neutral fields. For older builds select **Use legacy v1 format** before
saving. To upgrade an existing v1 file, open it and stop or finish playback,
then choose **Save v2 copy** and a folder. This runs a fresh offline replay
and checks both v1 state hashes before writing a separate file.

Playback starts at 1× with emulated audio. Other speeds are silent. Jumping
ahead runs the inputs as fast as the host allows. Jumping back restarts from
the playable opening. **Take control** gives you the joystick using the arrow
keys and Space. **Return to replay** discards your changes and continues the
recorded run.

After stopping or finishing, **Verify replay** runs at full speed. CopperScreen
checks the opening and final states, all stage completions and the chapter
positions. **Export video** uses the recorded run and offers the same framing,
presentation and extended sequence options as full longplay export. Extended
movie holds do not change the original script timing.

### Export a full game

After all 28 rounds or eight courses are verified, choose **Export full
longplay** in the private run. This also works when you restore a completed
checkpoint. No recording marker, new AI request or spending approval is
needed. By default the movie starts at the playable opening and keeps the
recorded ending. Use **Video export** for framing, watermark and cards.
This command only writes movies.
Use **Export checked replay** separately for the private input files,
marked clips or a guide.

For the longer version, select **Include loading, title, menus and extended
ending**. The opening comes from the actual recorded setup. Extra title
time runs the game on a separate copy with no input, so it can play its
music, credits or attract demos. The movie then cuts back to the recorded
menu inputs. The independently verified play starts at the original game
state. After verification, the private replay can keep running to show the
remaining ending and scores. These additions do not increase **Play time**.

- On a prepared **Lotus 2** run the cut follows the cracktro fade. The
  defaults add one cycle of the title music (about 169 seconds) and one
  cycle of the ending music (about 131 seconds). **Press Fire to show
  Lotus high scores** advances past the congratulations screen and includes
  the score table. Uncheck it to finish on the congratulations screen.
- On a prepared **Rainbow Islands** run the loading artwork stays in. The
  title is silent. The extra 22 seconds show the title, credits and scores
  before the first demo. About 52 seconds after the recorded ending cover
  the rest of the story, initials timeout and final score table.

Both extra times are adjustable up to ten minutes. Under **Opening cut and
title position**, **Skip opening fields** drops the first part of the boot
and **Wait after field** sets where to insert the title sequence. Both
positions count from the original recording. On a manual setup no opening
cut or title wait is assumed. Set both the position and duration to insert
a wait. Footage before the recording began cannot be recovered.

The MKV has lossless pictures and the original 48 kHz stereo PCM. Chapters
mark every playable Rainbow round or Lotus starting grid, plus the game
ending. The title and **Replay verified** cards have their own chapters
when enabled. Use **Also save MP4 (FFmpeg)** for an H.264 copy with continuous
stereo AAC and the same chapters. Install FFmpeg 7 with libx264 on PATH or
set `COPPERSCREEN_FFMPEG` to its absolute executable path before launching
CopperScreen. The MKV needs no external programs.

**Pause export** keeps completed work. To continue after closing CopperScreen,
restore the checkpoint and choose **Export full longplay** in the same output
folder with the same presentation, timing and custom title. A private
`.longplay-….resume` folder holds the framing result, lossless picture blocks
of 1,000 gameplay fields and MP4 sections of up to 30 seconds. Allow room
for several gigabytes of working files in addition to the movies.

An interrupted framing pass starts over. During MKV recovery the game
replays from the opening to verify the recording and supply fresh audio.
CopperScreen skips picture compression for intact blocks. Once the MKV is
complete, resuming MP4 uses that master directly. The final join encodes
the audio once. Changed inputs, settings or application builds start a
separate export. Successful export removes its working files. To abandon a
paused job, delete only its resume folder while no export is running.

## Video export

Open **Video export** in the private run before choosing **Export checked replay**. In **Lemmings longplay**, set these options before starting or resuming. Mark a video start as usual. The full-game command uses the same settings for both movie formats and needs no marker.

**Video presentation** selects which exports use the settings.

- **AI runs only** is the default. A run with at least one AI request, including requests before a budget renewal or a resume, uses the settings. Manual runs keep their original picture and audio.
- **All longplays** includes manual play. A manual run never receives AI credit.
- **Clean export** bypasses every addition without resetting the other controls. Select this for an archival copy.

You can turn each feature on or off.

| Option | Default | What changes |
| --- | --- | --- |
| Picture framing | Crop and centre | Fit the visible picture to the frame, centre it at its original size, or keep the original frame. |
| CopperScreen watermark | Below picture, 40% | A narrow strip keeps the game unobstructed. Pick any corner to overlay the framed picture instead. Opacity ranges from 10% to 100%. |
| Opening title card | 3 seconds | Enter an optional public game title of up to 80 characters. A blank title uses a generic label or the known game name. |
| Ending statistics | 5 seconds | Shows gameplay duration and the number of replay checks, plus available run totals and retry information. |
| CopperPlay credit and AI request count | On | Adds CopperPlay to enabled features for AI runs. The opening names the autonomous driver or a model identified by the recorded history. The ending shows the request count. |

**Crop and centre** fits the gameplay picture to the frame while keeping its
proportions. For autonomous runs, the opening and ending screens stay out of
the gameplay measurement. On each edge the scan ignores the widest 2% of
nonblank fields so brief flashes do not shrink the play area. A frame with
visible pixels outside that crop uses its original placement to keep the full
picture visible, including wider menus and scores. The watermark is added
after framing.

**Centre only** measures the whole clip and moves the picture without scaling
it. Both modes use an extra replay. **Original frame** skips that pass and
keeps the original placement with your chosen cards and watermark.

Both cards support 1–10 seconds. They add silent time outside the gameplay. The video clock follows the original stereo audio, including when a start marker skips earlier moves. The below-picture strip adds 26 rows to the 640 × 400 export and 13 rows to the 640 × 200 Lemmings export.

**Play time** excludes both cards. Checks and requests cover the whole run. **Full run** includes play before the marker. **With retries** also counts emulated fields discarded by level or section restarts and rejected verification trials. It excludes planning delays, speculative previews and export verification. Older checkpoints may lack attempt history. The card indicates when tracking started on resume. A successful replay confirms the recorded inputs and pictures. It does not certify victory or imply that every move was autonomous.

CopperScreen remembers presentation settings locally after a video export. It keeps the public title in the current dialog only. Private objectives, notes, file paths and API responses never supply card text. Guide-only exports, input files and ordinary screen recordings are unaffected.

## Gameplay context and verification

- Pause and pan or navigate with the manual controls. Use **Remember
  current view** to label a visible area or an important result. The four most
  recent saved views survive save/resume. These are views of the guest at named
  points, not an automatically stitched map.
- Record what happened in **Previous attempts**. Write observed outcomes,
  not just the intended moves. The notes stay in this checkpoint; copy them
  into a separate retry if you want to carry them over. CopperScreen does not
  read other runs automatically.
- If the next phase depends on something you can see, set a **Verification
  criterion**, such as "the counter is at least one." With extra context
  enabled, the model can stop for review. Check the actual guest picture and
  choose **Confirm criterion** before continuing. This is a supervised
  check, not an automatic assertion about the game. It does not prevent manual
  inputs. Confirmation is cleared when the criterion changes or a run is
  reopened.

## Verified trials (experimental)

Enable **AI assisted → Verification → Verify progress**.
This mode is currently available for floppy and CD32 sessions, not HDF,
WHDLoad or shared folders. It uses a fresh guest-state copy for each short
probe: at most four guest inputs, 650 emulated fields including releases.
The planner states one observable expected change. A separate model request
compares guest screenshots against that criterion without seeing or executing
the actions. A visual judgment can be mistaken, so
review the actual result before declaring a game complete.

The app discards failed, uncertain and canceled trials instead of modifying the
accepted game. Only accepted controls are recorded for export. The planner can also see the last discarded picture at this anchor, clearly
marked as historical and kept only in memory. The private checkpoint stores
bounded trial observations so the next planning request can
change its approach; they are not included in the exported guide or input
journal. If no eligible picture changes, the app skips the checker.
For a final left click, optionally followed by waits and one pointer move
to uncover the target or stop edge scrolling, the app also runs a
comparison with the same setup, pointer movement and elapsed time, omitting
just that press. Milestone trials can also check delayed effects.
Outside autonomous milestone search, after two rejections a missed click
can seed up to ten local timing and
aim variations, limited to 2,400 fields across both sides of the search.
This works with multi-step tool selection and aiming. Only a distinct
visible effect goes to the checker.
A repeated input sequence or four inconclusive probes at the same anchor stops
automatic playback. After four failures, you can revise the gameplay note
and choose **Clear failed trials**. This removes those
observations and their last discarded picture. The guest stays paused,
the milestone stays fixed, and no calls are sent or refunded.
Planning and checking share the existing request and
estimated cost limits. Mark video and guide starts manually in this mode.

## Gameplay milestones

With **Track milestones**, the planner derives the next
intermediate objective and its visible proof from the current guest and the
player's overall goal. It can group up to eight inputs in one disposable test
(up to 1,400 emulated fields). The checker evaluates the whole sequence:
toolbar selection, incidental counters and ordinary animation are not
progress on their own. A distinct nonterminal state may count as partial
progress, but only three such advances can be kept for a given milestone.
After that, completion evidence is required before keeping more inputs.
The active milestone stays fixed except for the autonomous strategy
reset described below. Milestones and
trial notes stay in the private checkpoint, not the exported replay.

For milestone planning the app compares disposable guest copies after
12 fields of idle play and two opposite mouse movements. A matching
translation supplies an estimated cursor location. Compact changes over
two 12-field intervals supply estimates of moving positions and directions.
Only coordinates and estimates from this measurement go to the planner.
The app omits the hints if it cannot identify the cursor. Overlapping objects,
animation, scrolling and changing direction can mislead these estimates.
For a final wait of at least 48 fields, the checker can also see a picture
24 fields before the end to judge movement. This adds no time to the replay.

## Reproducing the Mayhem 30 opening

The general workflow can start from a running game. On the qualified Amiga
disks, choose **New Level**, enter `GINLNNIIJL` and select **1 Player**.
The [Amiga codes](https://www.deveria.com/alexis/lemmings/lemmings/amigacodes.html)
and the guest briefing identify *Rendezvous at the Mountain*. Pause when the
first walker is on the left valley floor, then create a private run with
verified trials and milestones enabled. One useful opening note is

> First contain the stream from the left entrance. Select the blocker (fourth
> skill after the two rate controls) and assign it to the leading walker on
> level ground before it falls. Allow about 300 fields to see the next walker
> turn back at the blocker.

The dedicated Lemmings recorder accepts the bundled Full ROM and the
December 13 Full ROM. It records the firmware digest in each new checkpoint.
Checkpoints without that field require the December 13 ROM. Use the
**CopperStart Full ROM** picker to select it even in a bundled build, then
choose **Use bundled Full ROM** to switch back. Replaying a recording still
requires the original firmware and matching frame checks.

To reproduce the opening offline, set `COPPERSCREEN_LONGPLAY_DISK1` and
`COPPERSCREEN_LONGPLAY_DISK2` to the qualified local ADF files and
`COPPERSCREEN_LONGPLAY_ROM` to the qualified CopperStart Full ROM, or use
a build with that ROM bundled. Run

```powershell
dotnet test CopperScreen.Desktop.Tests/CopperScreen.Desktop.Tests.csproj -c Release --filter FullyQualifiedName~Mayhem30Opening
```

The test boots the real guest and supplies recorded planner and checker
responses locally. It checks the measured target, comparison pictures,
five accepted inputs, final native picture and guide replay. It uses no
API key. This covers the opening blocker only. Full-level victory and
autonomous strategy remain unverified.

For the separate Fun 1–3 cancellation, manual takeover, restart and cold
export check, use the same media and filter on `AiLongplayResumeTests`.
The original December 13 route starts Fun 2 at field 17,206. The December 20
Full ROM reaches the same decision at 17,211, one readiness poll later.
The fixture selects exact fields by ROM digest. Recording and playback keep
the original field numbers and all six picture checks.

## Scope and privacy

- Supported sources are floppy, CD32, raw HDF and installed WHDLoad games. HDF
  bases are copied locally; only the private in-memory changes are writable by
  the guest. CopperStart and original-Kickstart WHDLoad setups use the app's
  regular system files. The original-Kickstart option makes local copies of
  the game drawer and restores a private save drawer. A new WHDLoad run uses
  a fresh private save drawer; use Continue to include the active progress.
- Direct HDF boot uses the selected machine profile and accepts raw HDF files
  up to 8 GiB per disk. For an HDF with a live delta journal, open it normally
  and continue from that run. VHD, arbitrary host folders, CopperOS workspaces
  and adaptive CPU timing are not isolated in this workflow. Mid-run floppy
  swaps support standard ADF in DF0. The AI can still need help in any game.
- The model only supplies bounded guest inputs (keyboard, mouse, joystick or
  CD32 pad). It cannot open files, change media, reset the real machine, or
  execute host commands. The session stops at its configured request/estimated
  budget limits and also has a fixed limit of 256 moves and 30,000 fields.
- After opt-in, each API request includes the paused guest picture, free-form
  goal, current note, active output cues, and a short history of controls. It
  includes the extra text and reference images only if **Share extra context** is checked for this session. A request
  includes at most four remembered views and one before-move image in
  addition to the current view. Additional images may use more API quota.
  It does not send ROMs, mounted files, host paths, state files, or credentials as
  prompt text. Never put private information in the free-text fields.
- The local checkpoint, origin and .media folder contain guest state or local media, and the checkpoint also
  contains any explicitly swapped ADF copies. Keep those files private. The
  input JSON is a relative input journal, not a standalone boot script; a
  saved run uses its corresponding checkpoint and matching original media.
  The Markdown contains the selected controls. The MKV can also include the
  public title and run totals described in [Video export](#video-export).

## Whole-level exploration

In **AI assisted → Verification**, enable **Verify progress** and **Explore whole level**, then use **Play with AI**.
The checkbox is optional. **One AI move** still uses the short trial path.
This mode uses the existing planning consent and private floppy or CD32
guest. Clear or complete any supervised verification first. The desktop
pauses the accepted game and shows the attempt and route duration.

CopperPlay proposes experiments from measured controls, short beam paths,
aligned numeric labels, moving targets, landmarks, waits and input variants.
The host can ask Luna for competing objective and control predictions using
the current picture, available options, and recent evidence. The solver
chooses the next branch, including when a prediction proves unreliable.
It keeps exact input histories so that an experiment with no immediate
reward can be followed by another action. A branch can also be abandoned
and another earlier position expanded. A wall clock pause does not consume
emulated time. Every recorded action includes its release field.

When cursor detection fails after recent mouse input, the host privately
tests a short wait and up to four diagonal moves. Each test starts from
the same snapshot and checks the cursor again using opposing translations.
The host runs one successful setup locally before requesting advice and
surveys the resulting position. If the cursor is still missing, fallback
inputs remain available without chaining more repairs. The setup consumes
route time and the usual trial budget. Recovery motion
and counter changes are excluded from control effects. A large scene
change still requires independent review. Working keyboard and joystick
actions on the route can remain available when the cursor returns.

CopperPlay compares repeated failures by control, target, timing and
observed conditions. Every third ordinary action favors an untested
control if one is available. The host groups button experiments by
starting coordinate, and keys and joystick inputs by name. Direct
targeting, waits and camera moves remain ordinary choices. Coordinates
can shift or change meaning as the view changes. The adviser receives
per-control attempt counts, activation-only counts and observed effects.
Four ordinary decisions without a new effect favor an earlier fork.

Selection, OCR labels and counter changes are activation evidence. Local
experiments omit each of the last two active inputs separately at matched
timing. The host samples immediate and delayed differences and supplies
candidate structure and motion effects. It filters changed OCR labels
and number fields corroborated by the earlier view or a paired branch.
It looks for differences outside the initial selection at both later
samples. A fading highlight alone earns no motion credit. An actual
change that is very brief or overlaps a label may also be missed.
These are visual heuristics.
Animation, cursor changes and a scrolling interface can confuse them.
A scene change or an adviser claim only nominates a candidate. The host
replays from the original guest, checks every input's native picture, then
asks a fresh reviewer for a verdict supported by replay frames. The review
includes a later stability view outside the recording. Only verified
completion replaces the accepted guest. The usual output markers apply.

The private `.game-longplay.episode` file accompanies the checkpoint. It
holds proposed strategies, observations, option menus, input paths and
picture digests. Treat it as sensitive. The host matches origin, goal and
accepted input prefix and can reconstruct private positions on resume.
Keep the original media available. Old checkpoints work without a sidecar.
If the archive is unreadable, inconsistent or from a different origin, a
fresh search can start from the accepted game. No failed branch is added to
the guide or video.

The search stops at 512 positions, 2,048 trial copies, 500,000 budgeted
fields or 256 decisions. The field count covers trials, matched omissions
and menu surveys. Restoring prefixes and checking a final replay take
additional work. Six recent snapshots accelerate rewinds. Archive writes
stop at 8 MiB. The existing journal still limits the selected route to
256 inputs and 30,000 fields, including any accepted prefix. A bounded
search can stop without finding a solution.

### Planning and camera movement

The adviser receives the selected route's recent actions, its current
subgoal, the most recent measured milestone and detected camera shifts.
The original episode archive contains the facts needed to reconstruct
these plans. Archived effects keep their original interpretation. A new
trial can extend a sequence even if several intermediate actions show no
visible change. Selection, text and camera position alone do not count
as milestones.

For matched trials CopperPlay checks for broad translation of textured
patches and compensates each sampled view independently. Newly exposed
strips are excluded. Small initial difference regions on movement-only
trials are masked to reduce false changes from cursor animation. This
can also hide a real change near the pointer. The host checks a large
frame change for translation before nominating a scene transition.
The reviewer still receives the original replay images.

### Offline episode validation

Build the probe and pass a new report path, the original ROM and the
matching media. Use an optional final count of 1–511 private experiments.

```powershell
dotnet build tools/LongplayProbe/LongplayProbe.csproj -c Release
dotnet tools/LongplayProbe/bin/Release/net10.0/CopperScreen.Benchmarks.dll --offline-episode <checkpoint> <new-report.json> <ROM> <disk> 6
```

This dispatches before credential or HTTP setup. Each of two independent
restores strips old notes, milestones, context and recorded control advice.
The solver tries fresh branches before a separate comparison replays
historical active trials at the opening. The command checks identical
reports, unchanged accepted steps, picture, time and output markers, and
zero model requests. An identical report establishes repeatability.
Inspect the effects independently. The offline mode cannot validate a live
model's ability to recognize victory.

To inspect an existing search, keep its matching `.episode` beside the
checkpoint and run the offline resume probe.

```powershell
dotnet tools/LongplayProbe/bin/Release/net10.0/CopperScreen.Benchmarks.dll --offline-resume <checkpoint> <new-report.json> <ROM> <disk> 6
```

This mode retains the archived observations, menus and earlier adviser
predictions. It never requests more advice. An optional position number
after the experiment count truncates the private history in memory and
clears that position's menu and predictions for a fresh survey. All
retained forks remain eligible. The report lists new experiments, the
menu available at each parent and cumulative search costs. Both restores
must agree. Missing or incompatible sidecars fail the probe. Neither
input file is rewritten.

Append `--audit-advice` to either offline command to exercise the
consultation schedule with a local recorder. It returns no predictions,
marks reviews uncertain, and fails if a menu still contains a measured
recovery when advice is requested. The report lists each mock menu's
size and click count, plus the available control identities for each
experiment. No key or network service is used. Archived observations
retain their original classifications. Only new trials are remeasured.

To remeasure one recorded experiment, use the position number in the
private search. The probe reconstructs its parent, repeats the original
inputs and horizon and checks the input picture digests on two restores.
It reports the old and new effects, camera translation, scene flag,
localized change, spatial plans and waypoint score. For older positions
without routes it surveys the parent on the private copy before the trial.
Ordinary episode reports include pre-trial forecasts. Only actions aimed
at a mapped motion track receive spatial forecasts. Unmatched actions
remain available through the normal search. A positive waypoint score
does not identify the level objective or authorize publication.

```powershell
dotnet tools/LongplayProbe/bin/Release/net10.0/CopperScreen.Benchmarks.dll --offline-recheck <checkpoint> <new-report.json> <ROM> <disk> <position>
```

## Adaptive control windows

Without a measured pointer or a pending recovery, episode search offers
simultaneous joystick directions and button combinations alongside single
inputs. CopperPlay chooses an additional hold duration from the current
route's observations. The menu retains 12-field joystick and 8-field
keyboard probes. The respective limits are 240 and 120 fields. Each
recorded input still has one release field. This is feedback between
bounded holds, with no mid-hold interrupts or changes to emulator timing.
The offline episode report records the selected action's Hold and Window.

## Autonomous live experiments

The optional LongplayProbe console uses the Windows credential configured
in CopperScreen. Each invocation with --live sends paid requests. Run it
from the repository with a fresh A500 Kickstart 1.3 floppy checkpoint.

```powershell
dotnet run -c Release --project tools/LongplayProbe -- --live <checkpoint> <objective> <private-output-folder> <ROM> <disk> <total-USD>
```

The runner replaces the opening journal with the supplied objective and
blank guidance. It retains the original request and cost caps. It saves the opening picture, search archive and private checkpoint in a new folder. Whole-level runs use GPT-6 Luna for advice and review. Planning and checking share the same request and estimated cost limits.

Milestone planning can send hypothetical idle views at 120 and 240 fields.
After an ineffective final click the next plan can receive the picture just
before the missed press in place of the discarded end picture. All these
observations are from disposable guest copies.

Use --next-batch in place of --live with a previous autonomous run.game-longplay
from the same output folder and the identical objective to authorize a new
paid batch. This replays the accepted journal and preserves trial observations.
Each folder holds its own spending and a continuation records its parent.
Keep all batches together. The runner sums estimated usage in this directory
and requires room for a full batch under the supplied total before dispatch.
These are estimates, not a provider billing cap. Desktop resume limits are unchanged.

When resuming a legacy checkpoint with `--next-batch` and no episode archive, the short trial path remains available. After four ineffective probes, the runner can backtrack within the current
history or resume a different saved decision. It ranks confirmed prefixes
by depth, distinct continuations and downstream stalls. A fork records
its source in `parent.txt` and its input and picture prefix digest in
`fork.txt`. The archive excludes previously selected forks when ranking
alternatives. A replay checks every recorded picture before planning.
No experiment joins the exported inputs without ordinary trial verification.

Use `--continuous` with the same arguments as `--next-batch` to run consecutive
paid batches immediately. The runner holds an exclusive experiment lock,
saves each batch separately and counts earlier batches against the total.
It resumes an episode that runs out of advice or review budget when another full batch fits. It stops on verified success, search limits, cancellation, errors or insufficient funds. Press Ctrl+C to cancel. Legacy planner claims no longer trigger automatic export. Spending in a different output folder must be accounted for separately.

For milestone trials with an active button, key or joystick input, the app
samples the immediate result and up to three later results after 60, 180 and
360 additional idle fields. Each has a control with the same timing and
pointer path, omitting only the last active input. Both continuations run
in private copies. The checker receives all sampled pairs in one request,
which can increase image token use. A result identical to the initial
picture or its matched control cannot be accepted. If every pair fails this
test the app skips the checker. A bare wait or pointer movement can still
have a 60-field stability preview that cannot be selected.

The checker selects the earliest visible proof of meaningful progress.
Choosing a later result requires room for an explicit wait, including
release time, or for extending the final wait within the existing input
and field limits. The app replays the extended trial from the original
position and compares both the native raster digest and the preview with
the selected sample before accepting it. Only that elapsed time enters
the journal. Later samples are discarded. A rejection leaves the guest
at the original position.

The episode solver can revisit earlier decisions. Create an empty file named
`pause.request` in the output folder to stop after the current trial is saved.
Remove the file before starting another run.

### Offline experiments

To check the time samples in saved trials, run

```text
dotnet tools/LongplayProbe/bin/Release/net10.0/CopperScreen.Benchmarks.dll --offline-horizons <checkpoint> <new directory> <ROM> <disk>
```

Each recorded active trial starts from its original accepted input prefix.
The probe replays the action and control independently at every sampled
time, checks both pictures, elapsed fields and isolation, and writes PNG
pairs and `report.json`. The `eligible` flag only means a visual difference
could be evaluated. It does not certify progress or invoke a model.

Build the probe and pass a private A500 floppy checkpoint with trial history.
Use a new report directory outside the experiment directory.

```powershell
dotnet build tools/LongplayProbe -c Release
dotnet tools/LongplayProbe/bin/Release/net10.0/CopperScreen.Benchmarks.dll --offline <checkpoint> <report-directory> <ROM> <disk> 12 90
```

This mode returns before key lookup, HTTP client creation or budget dispatch.
It restores the prefix preceding the latest recorded active input. It varies
timing, duration and pointer aim, runs a matched control with that input
removed, repeats the first pair and checks that the original guest, journal
and request count stay unchanged. The last two arguments are the maximum
number of pairs (1–256) and the additional observation horizon (2–600 fields).
Search stops at 160,000 simulated fields or the existing per-run bounds.
For a checkpoint in a probe experiment, offline mode also reads sibling
checkpoints and replays the highest-ranked available decision prefix.

* `report.json` contains each input sequence and measured pixel differences.
  The three samples cover the input endpoint, midpoint of the continuation
  and final field. Stable and moving regions use a 32 by 20 grid, numbered
  from zero in row order. Small persistent patches are possible counter
  regions. They can also be scenery or interface changes. The separate
  `Counters` array contains matched numeric OCR differences.
* `outcomes.png` shows up to four distinct groups in representative order.
  Columns show the immediate result, delayed result and delayed control.
  Interest ranks differences for inspection. It cannot certify progress.
* `strategy.json` lists the fork candidates, observed counter readings from
  checker text, predictions, support, failures and inconclusive tests.
  Confidence uses (confirmed + 1) / (confirmed + failed + 2). A contradiction
  can reflect different starting conditions. Readings are heuristic English
  text extractions, not independent numeric recognition. `fork.png` shows
  the replayed prefix when one was available.

During paid probe runs a failed active input can trigger eight local pairs
with a 90-field horizon before the next planner request. The planner sees
the contact sheet, alternatives and up to five hypotheses. The checker
does not see planner history. These additions can increase input token usage.
The runner saves trial observations alongside the checkpoint so bounded
in-memory history can expire. Keep experiment folders private and separate
by objective. Archive imports require matching serialized origin, opening
picture and objective, with blank player guidance. Desktop playback and
the emulator execution loop are unchanged.

### Reusable planning library

[CopperPlay](../README.md#build-and-run) contains the raster route finder and
bounded beam search. It targets .NET 8 and runs independently of CopperScreen.
The host supplies simulation, inputs, OCR, checkpoint ownership and model calls.
The desktop milestone planner uses the library's route analysis.

### Strategic exploration and candidate objectives

Autonomous milestone planning uses CopperPlay to suggest up to five
locations near the first available route origin. It checks continuous
support limits, compact enclosed features and local maxima of free-space
path distance. Suggestions are spread across different directions.
The host excludes the measured pointer neighbourhood. All suggestions
are hypotheses. An isolated feature can be decoration and a reachable
grid cell can require unavailable movement mechanics.

At the same accepted input prefix, two failed or uncertain attempts with
the same spatial method and targets within 24 pixels on each axis flag a
repeated strategy. The most recent such region is excluded from discovery.
When no partial progress was accepted, an autonomous failure repeating that
strategy releases the uncompleted milestone. The next planner schema and
local validator exclude that method inside that region. An indirect route
can still target the same landmark if it has separate evidence. Non-spatial
goals do not trigger this rule. This is a temporary exploration policy,
not evidence that the underlying objective was wrong. The final goal,
accepted inputs, completion history, trial limit and budget stay intact.

The offline routes report includes an exploration entry for each prefix
of current-position trial history. The wouldBlockNext field compares the
next recorded proposal with the repeated strategy using only the preceding
notes. It tests the rule on historical data, without generating alternative
model decisions.

### Autonomous beam search

Choose **Play with AI** with both verified trials and gameplay milestones
enabled. The autonomous runner also enables this search. **One AI move**
keeps the existing single-proposal workflow. Pending player verification
skips the search.

The host tries up to eight initial choices from observed controls. If
none responded it tries aligned numeric controls or basic joystick
inputs. A branch replays its complete input prefix on a disposable guest.
Its matched control omits the final active input while preserving timing.
The host measures animation, persistent differences and counter effects
over 24 additional fields. It can retarget moving objects from each
branch's own forecast or compose a second control with the first.

CopperPlay retains up to four alternatives per depth, expanding up to two
continuations per retained setup. An intermediate decision can have zero
effect. The local search stops at three decisions, 24 transitions or
3,200 simulated fields including matched comparisons. The existing eight
input, 1,400 field and whole-run limits still apply. Control discovery,
forecasting and independent verification have separate costs.

The planner receives up to three speculative `beamOptions` with local
sequence IDs. The shortlist favors distinct setups and depths. When
available, rows of a preview show the result, the result after 24 fields
and its delayed control. Rejected sequences are filtered on retries.
Search results are cached at the current position. This work adds local
latency and can increase planner input tokens. It adds no model requests.

Only the selected branch is considered for acceptance. The host checks
the full picture digests of the replay and its control against the search
before independent verification. Pixel and counter differences rank
options for inspection. Only a checker-confirmed outcome that passes
the existing spatial and milestone checks can enter the journal.
Lookahead fields remain private unless a separate verified continuation
is chosen.

Run the production search and replay its shortlist on two disposable
restores without model access using

```text
dotnet tools/LongplayProbe/bin/Release/net10.0/CopperScreen.Benchmarks.dll --offline-beam <checkpoint> <new report.json> <ROM> <disk>
```

The probe clears stalled attempts only on the private copies. It checks
search limits, deterministic menu selection, exact matched replay,
unchanged accepted steps and preview, and zero recorded requests.
For a scripted planner rejection followed by approval, use the sequence
checkpoint variables described below with a checkpoint showing two
immediately distinct beam choices. Run the desktop test filtered by
`AutonomousBeamSelectionIsCheckedBeforeCommitAndReplaysExactly`.

### Isolated control pair experiment

Run the integration exercise with a checkpoint showing a moving target, a
measurable pointer and a row or column of numeric controls.

```text
dotnet tools/LongplayProbe/bin/Release/net10.0/CopperScreen.Benchmarks.dll --offline-search <checkpoint> <new report.json> <ROM> <disk>
```

The adapter tries up to ten candidate selections and up to two motion
targets per surviving selection. The first press must have no measured
counter effect. The second must show a stable change relative to both
matched replays, one omitting each press. The 30-transition limit counts
search edges. The host separately limits candidate and control rollouts
to 3,200 fields per search, excluding pointer measurement and replay.

Two independent restores must agree on the result, including the final
picture digest for a successful sequence. The report's Found field
describes the joint counter test only. The command can return a reproducible
negative result. Accepted inputs and the guest remain unchanged.

### Route planning and obstacle analysis

Verified milestone trials use the current 640 × 400 picture and samples
at 60 and 120 fields from the existing private idle forecast. No extra
model request or emulation pass is needed. A pixel must agree in at least
two frames. The map abstains when more than a tenth of pixels change.
At each origin it estimates the local background from the most frequent
stable colour in a 41 × 41 neighbourhood. This requires at least one third
of the neighbourhood and enough matching tiles across the scene (4%).
A 4 × 4 tile is open if 11 or more pixels match. These are conservative
image heuristics. Textures, decorations, interface regions and moving
cameras can obscure geometry or create false obstacles.

The planner gets local route options near up to two motion samples.
SampleAtFields locates each sample in the idle forecast. It also gets
a route for the last approach or detour proposal at this exact input
anchor, if available. The checker gets geometry for the newly proposed
landmarks without the chosen actions. A coordinate from an earlier
camera view is never reused as a current destination. An avoidance
target is not a destination.

- ClearPixels measures unobstructed distances along the four axes.
- Surface follows continuous support to each side, allowing a one-tile
  step up or down. Staging is the closest supported point to the target
  on the initial span. A rise or a break in support ends that span.
  Up to four successive transitions are reported on each side. Each
  further ledge depends on crossing the previous obstacle. A possible
  landing requires a clear approach under the grid model.
- Open checks a straight segment, then uses a four-neighbour breadth-first
  search around obstructions. It simplifies the path using line-of-sight
  checks that include both sides of corners. At most eight waypoints are
  reported. If disconnected it reports the closest connected cell and
  sets TargetCellReached to false.

These are alternate movement assumptions. Neither tests actual collision
rules, avatar dimensions, input feasibility or the role of a landmark.
Only trial evidence can establish progress. The route map cannot commit
a move or override a spatial veto.

Run two independent offline restores with

```text
dotnet tools/LongplayProbe/bin/Release/net10.0/CopperScreen.Benchmarks.dll --offline-routes <checkpoint> <new directory> <ROM> <disk>
```

The command writes the original picture and a JSON report. It checks
repeatability, accepted inputs, elapsed fields, unchanged preview and
zero recorded API requests. Old checkpoints without spatial proposals
can still provide local options from motion.

### Objective-relative progress

For verified milestone probes, the planner declares a spatial relationship
before simulation. All positions use the full 640 by 400 image including
borders, with (0,0) at top left. The planner uses `from` for the entity
or route frontier and `to` for the objective or hazard. The pointer grid
remains separate. Motion tracks are also projected into the scene grid.

For `approach` and `avoid` the checker verifies landmark relevance and a
stable frame of reference. In its reply `from` is the observed result
position and `to` is the corresponding same-time control position.
The harness measures Euclidean distance to the declared landmark. A
positive judgment requires at least four pixels of improvement relative
to the start and, when matched, to the control. Avoidance reverses the
sign. For waits without a matched control only the start is available.

At each matched endpoint the harness groups pixels differing from both
the initial and control frames into 8 by 8 tiles. At least three changed
pixels in a tile are required. The checker sees the 12 closest changed
centres to the starting point and their signed distance gains. The local
check requires a changed centre within 14 pixels of the claimed result,
using all qualifying tiles. These tolerances allow for imprecise visual
locations. A changed tile can contain animation or interface elements.
The checker still has to establish identity, benefit and lasting change.

An indirect route uses `detour` and requires visual evidence of newly
available access or a prevented loss. Non-spatial goals and scenes
without stable landmarks use `other`. Both depend on visual judgment.
The checker cannot convert a direct claim into a detour to pass the gate.
A spatial veto discards the proposed wait and milestone completion. A
vetoed first proposal leaves room for a different milestone. Existing
milestones remain subject to the autonomous strategy reset. Trial notes retain spatial intent
for retries, including automatic click variants at the same anchor.

The offline horizons command accepts an optional final JSON file of
observations for replaying older checkpoints. Key the outer object by
zero-based experiment index and each inner object by `spatial` (planner)
and additional field count (checker response containing `spatial`).
Each spatial object contains `mode`, `from` and `to`, with integer
`x` and `y` coordinates in each point. The report tests whether a
scripted positive judgment survives the spatial gate. It cannot verify
that a model would identify the landmarks correctly.

### Automatic control discovery

Before planning a verified milestone or autonomous experiment, the harness
tests controls in disposable copies of the current guest. It looks for
aligned numeric labels, samples inputs from available trial history and
tries common joystick and keyboard controls when no labelled pointer
controls are apparent. A survey tests at most 12 candidates and simulates
up to 3,200 fields for initial discovery and up to 3,200 additional fields
for an alternate direction, excluding pointer measurement. Retries reuse the result
until the accepted input history advances. A new accepted position incurs
another survey, which can add noticeable local planning time.

Each press of five or nine fields has a paired replay with the same timing
and pointer movement but no press. A response requires at least four pixels
with the same transition against both controls. Direct counter effects must
match across both durations. For a responsive left click, the harness can
also try a second click on a predicted moving object. A joint counter change
must persist across two samples and agree against two controls, one omitting
each press. Both controls must finish at the original counter reading.

The idle pointer probe samples every 12 fields through field 144 when
available. Three successive motion centres must match uniquely in both
directions and move consistently along at least one axis. The first
immediate track takes priority over an unconfirmed moving target. The
survey can test a second heading, including an initial wait if necessary.
The verified action ID includes the measured heading when available.
Selecting it replays the exact tested wait and inputs. These are screen
motion estimates. Animation can mimic movement, and a later track may
belong to a different object. Facing and action effects remain unverified
until assessed from the resulting frames.
If cursor localization fails, the planner can still see tracks in the
sceneMotion grid. Automatic pointer sequences require a located cursor.

The planner receives observed responses and absolute pointer locations.
These measurements do not
assign names to controls or establish progress. A missing response can
mean that the control was already selected, motion prediction missed, or
the effect was outside the sampling window. Only the ordinary verified
trial path can accept inputs into the replay.

To compare two independent offline restores without an API key, run

```text
dotnet tools/LongplayProbe/bin/Release/net10.0/CopperScreen.Benchmarks.dll --offline-controls <checkpoint> <new report.json> <ROM> <disk>
```

The command checks matching survey results, cache reuse, unchanged preview
and accepted steps, and zero recorded API calls. It selects and replays
every available sequence twice, checking exact inputs, duration, final
picture and a different outcome without the last press. At the retry
limit it filters the menu against the original history before clearing
the stall on the disposable copy. The report records this as `stalled`.

### Persistent control evidence

The private checkpoint holds up to 24 control records. Old checkpoints
start with an empty collection. Pointer positions, button or key, and the
affected counter identify the control within a checkpoint lineage. A new
opening starts fresh. A rollback in the same journal can retain earlier
observations even when its failed input history is cleared.

The OCR reader looks for changed, bright uppercase bitmap words of 3 to
16 letters. It has no word list. Direct controls need the same word against
matched controls at two press lengths. For a two-press sequence the word
must agree at two sample times against both single-press replays. An
ambiguous result supplies no new label. Conflicting readings suppress the
label. A status may refer to an object under the cursor. Font, animation,
and timing can all affect recognition.

For joint effects the planner sees the counter delta, stable and changing
pixel counts around the target, and past progress verdicts and the latest
checker observation for the tested inputs. For direct responses the stable
count describes the repeated screen change. These measurements do not
establish what the control does in every situation. They never authorize
an input, replace visual verification or count as progress. The checker
does not receive the planner's control memory.

The offline control report includes the records and checks checkpoint
serialization. To inspect raw OCR candidates separately, use

```text
dotnet tools/LongplayProbe/bin/Release/net10.0/CopperScreen.Benchmarks.dll --offline-labels <baseline.png> <picture.png> ...
```

This image comparison alone does not establish a causal association.

### Resuming adaptive recovery

The default CopperPlay 0.5.0 build enables adaptive recovery in the app
and LongplayProbe. Set `CopperPlayAdaptiveRecovery=false` to opt out.
Keep the original skills folder with the checkpoint. A recovery in progress
requires the matching demonstration, policy and an adaptive build.

The route position can differ from the input journal length. A correction
can insert a second hold and visual alignment can revisit an earlier input.
The checkpoint retains the pending hold, timing offset, recent observations,
remaining allowances and the start of any final follow-through. Resume in
continuous mode. A restored run still needs independent outcome verification.

For local verification, append `--continuity` to `--offline-teacher` with
a new output directory. It compares a fresh checkpoint restore against the
uninterrupted journal, final picture, field count and correction count.
Keep the generated checkpoint, policies and images private.

### Measuring progress in direct practice

Each comparison samples four branches at three matching times. The host
offers up to eight numeric counters and gauges that differ across branches.
For a transparent gauge it can recover the fill from other frames when
the outline stays intact and the fill remains anchored at one end.

The existing visual assessment can nominate up to four objective readings
or proxies, specifying whether higher or lower helps. It references measured
values by instrument ID or supplies twelve visible readings for a separate
quantity. A shared trend, disagreement on identical images, or conflicting
directions cannot establish benefit. The experiment may retain a qualitative
observation even when no quantitative measure qualifies.

CopperPlay 0.5.0 ranks direct outcomes first and scores persistent differences
between matched interventions. It avoids comparing raw magnitudes across units
and requires no extra API request. Set `CopperPlayProgress=false` to use the
earlier scoring method.

The offline probe includes cold search by default. See the
[search and replay guide](https://github.com/ilehtoranta/CopperPlay/blob/copperplay-v0.5.0/ColdSearch.md)
for its evidence requirements. Keep checkpoints and reports in private storage.

### Cross-horizon practice

During Direct practice, CopperScreen can study a switch between two controls
when their measured indicator readings separate for two consecutive samples.
It uses the original private snapshot and the two constant holds as references.
Only the candidate's images through the forecast field enter the prediction.
Recordings from earlier approach snapshots and trials with the candidate's
input prefix are excluded from the comparison pool.

CopperPlay can select up to three recorded comparisons, request three new
ones and, when the timing remains ambiguous, request up to six additional
trials. The latter move the last three observation times by one or two
emulated fields. They require room for both extra fields. A longer hold
can reveal whether a release interrupts an effect. It never supplies the
outcome label for the shorter input.

When the observation extends beyond the input duration, the candidate
releases its controls on schedule. If nearby transition times disagree
or a reading could not be classified, CopperPlay can spend up to four of
the six extra trials comparing a one-field earlier and later change on
matched clocks. This works even when motion differs between the two
references. Only consistent indicator differences at both later horizons
can nominate a neighbouring action for verification. The adjustment
stays with its own sequence, including any actions after a release.

The candidate prefix and verification are separate from these budgets.
CopperPlay can study one additional promising sequence from the same
snapshot with its own held-out forecast. Up to six verification replays
compare proposed actions, including duration-matched constant holds, on
the original observation clock. Every plan leaves time for recovery.
A replacement must improve the time-weighted mean, preserve or improve
the reference's final reading and finish in a comparable scene.
The capture's `switchPractice.Selection` records the checks and winner.
Forward performance runs never open these branches.

### Whole-section timing review

In continuous Direct practice with a retry point, CopperScreen keeps local
timing wins as proposals. It plays the incumbent control to record a real
continuation. After a retry, private machines start at the same section
boundary and replay the recorded inputs to a common deadline. The original
must reproduce every recorded picture. Edits are bound to their source
pictures and input indices. An extended hold replaces fields on the existing
clock. It cannot consume a pointer impulse or move later controls.

CopperPlay tests up to twelve eligible proposals. With none, CopperScreen
probes earlier and later switches around two transitions with high
accumulated pace loss. The review requires at least 120 recorded fields.
It samples the same changing gauge throughout the section, weights readings
by emulated time, rejects a slower exit interval and checks the final scene
and available visual route evidence. Ambiguous gauges and incomplete traces
can cause an abstention. Gauge changes alone never establish an objective.

Only individually beneficial changes are considered for combination.
CopperPlay retests each addition and requires an independent replay from
the section boundary to reproduce the measurements and picture fingerprint.
On success the next practice attempt replays through the last changed hold
and checks its pictures. The remaining failed continuation is evidence only.

### Returning to section practice

CopperScreen stores timing history under `CopperPlay.skills/*.timing.json`
in the selected knowledge directory. Reopen continuous Direct practice with
the same knowledge directory, origin, control device, objective and verified
route to the section. The file is separate from completed performances.
Forward play does not start these trials or replay a practice gain.

Each section keeps up to 64 distinct proposals. A proposal is eligible only
after the same preceding inputs and picture digests, including its source
picture. A retry saves the reference recording, the next batch of matching
edits and the exploration round together. Closing during evaluation leaves
that review available to restart from its boundary. Practice recordings
contain controls and picture fingerprints and should stay in private storage.

One confirmed improvement is retained per section. A failed trial or a
weaker gain on the same baseline cannot replace it. On a later visit,
CopperScreen rechecks the reference and the winning changes on private
machines. Both measured outcomes and their fingerprints must reproduce.
If practice resumed mid-replay, every previous control and picture must
match before the remaining prefix can run. Control returns after the last
changed hold so the next attempt can explore a different continuation.
Incompatible or malformed timing files are ignored and left intact.

Run the LongplayProbe command below for a private comparison from a matching
opening and section recording. No provider or API key is needed.

```text
--offline-route-timing <opening> <recording> <ROM> <disk> <fresh-report.json> [edits.json]
```

Omit the edits file to generate experiments automatically. An optional JSON
array of `TimingEdit` records uses zero-based recording indices in `Step`,
the preceding picture digest in `Source` and held input segments in `Plan`.
The report summary uses recording indices. The detailed review uses
section-relative indices, normalized pace and a zero milestone count.
A confirmed gain applies to that recording and measurement only. Keep the
report private because it contains inputs.

### Offline encounter comparison

Objective progress, adaptive encounters and cold progress are enabled by default with CopperPlay 0.5.0. Cold progress scores repeated gains against matched controls during cold search. Run the encounter probe with

```text
--offline-encounters <opening> <recording> <ROM> <disk> <boundary> <fresh-folder>
```

To retest unresolved cases, append the original attribution directory
and its audit JSON to the command. The probe selects only rows whose
decision has no cause, checks the recorded source and first input,
and reuses the saved alternative even if candidate discovery has changed.
Use the same boundary to restore the observation history. The probe
requires a fresh output directory and checks for a reproduced place
effect at every requested step. The audit reports timing separately
from object attribution. A supported timing result describes the effect
of changing input order within this local comparison.

The boundary counts recorded inputs to replay before testing. The probe starts
a fresh practice memory, compares routes on private snapshots and then
executes the original input regardless of the comparison. It verifies every
recorded step and checks that the preview, elapsed fields and queue survive
each comparison. Proximity matches count retained track comparisons.
Attributed effects count place records with a consistent responder and
target across both the original and reordered input comparisons. The
`attribution` subdirectory stores one JSON file per tested place with
the initial tracks, four sampled paths, optional short comparison, decision
reason and place evidence. Reassess a saved directory offline with
`--offline-attribution <attribution-folder> <fresh-report.json>`.
The report includes switch studies, fresh trials (including extended trials),
extended trials, inferred extended windows and verified switches. Old captures
without switch evidence contribute zero to those counts.
For a new capture append `--retrack` after the report path to reassociate
the saved detections. The capture includes the visual memory and sampling
interval at the fork and up to 192 components per sample in execution
order. This costs extra disk space. The report retains the original
primary diagnostics for comparison. Older captures without detection
lists support the standard audit only.

This reads the observations without restoring the emulator or changing
the original evidence. It cannot generate missing interventions. Inspect
each comparison's outcome and counts for lost tracks, shared contact,
uncertain motion, uncertain bypass and absent contact. Counts refer to
object pairs and can include many bystanders per observed effect.
These files are written only by this offline probe.
Place effects count retained differences in sustained pace with comparable
final views. These categories may overlap and each memory holds 64 records.
A choice may favour the original input. Proposed changes count only choices
that differ from the recording. The probe does not execute those changes or
establish an improvement in completion time.

### Offline manoeuvre measurements

CopperPlay 0.5.0 enables sustained pace measurement by default through
`CopperPlaySupportsSustainedPace`. Run LongplayProbe with

```text
--offline-manoeuvres <direct.game-longplay> <first-step>
```

The first step is the one-based index of the first input to include.
Keep the numbered PNG observations beside the recording. The probe reads
the recording and observations offline and writes a JSON array with the
ending step and measurements for each eligible hold. Missing samples,
ambiguous gauges and incomplete holds can leave gaps. Weight hold means
by Fields and report coverage when comparing runs.

The loss estimate compares the observed pace with keeping the entry pace
through the entire hold. It assumes the gauge is proportional to speed.
It can include necessary slowing. Practice separately estimates potential
savings against matched alternatives. Neither estimate establishes that
the player reached an objective.

### Selectable verified actions

The planner can choose one entry from `verifiedActions` by returning a
single action with `kind` set to `sequence` and `control` set to the current
entry's `Id`. Each entry describes the aim and target in the pointer grid,
the total fields including releases, and verified joint counter effects.
The menu omits duplicates, previous attempts at this position, and
sequences that exceed the input or field limits. When both menus are empty
the schema offers only ordinary inputs.

The harness expands the ID locally. Mixing a selection with other actions
or adding timing or coordinate overrides invalidates the response. A
selected sequence bypasses aim calibration to preserve its tested timing.
The independent visual checker still has to verify progress. Replays and
checkpoints contain the expanded guest inputs. The live probe also writes
the selected ID to the trial's `.sequence.txt` file for analysis.

For the offline planner and checker integration test, set
`COPPERSCREEN_SEQUENCE_CHECKPOINT`, `COPPERSCREEN_SEQUENCE_ROM` and
`COPPERSCREEN_SEQUENCE_DISK` to a checkpoint and its matching media.
The click sequence tests require a detectable pointer and a selectable
action that changes a counter. A joystick-only opening can exercise
the autonomous beam test separately. Run the desktop test filtered by
`VerifiedSequenceUsesLocalInputsAndAnIndependentCheckerCanRejectIt`.
It uses a scripted in-process HTTP handler and a test key.

### Automatic pointer targeting and click calibration

Verified milestone trials and the autonomous probe calibrate the final left
press when movement and pressing are separate. A disposable guest replays
the setup before the last aim. The harness measures cursor translation in
both directions and retries horizontally if vertical clipping prevents a
match. It projects nearby moving objects to press time, then tests bounded
changes to aim, settling time and press duration. Without a measured cursor
it can still test timing, but leaves the requested coordinates alone.

Each candidate has a control with the same mouse path and timing, omitting
only the final button press. An effect at any of the three sample times
preserves the original input. A replacement needs a difference at both
the end of the sequence and 16 fields later. The sweep tests at most nine
pairs including the original, with a combined cap of 2,400 simulated fields
for those pairs. Setup and cursor measurement are separate. The normal
visual verifier must still confirm progress before accepting any input.

Replay the recorded click attempts without API access using

```text
dotnet tools/LongplayProbe/bin/Release/net10.0/CopperScreen.Benchmarks.dll --offline-aim <checkpoint> <new-report.json> <ROM> <disk>
```

Each attempt starts at its saved input prefix with an empty trial history.
The tool runs calibration twice, checks deterministic results, unchanged
preview and steps, and zero requests. The report includes the original
inputs, cursor and motion measurements, matched effects and any correction.
It contains no verdict about whether that correction helps the player.

### Numeric OCR and tracking

Run the probe against an existing checkpoint and its recorded images without
starting the emulator or opening the API key vault.

```powershell
dotnet tools/LongplayProbe/bin/Release/net10.0/CopperScreen.Benchmarks.dll --offline-ocr <checkpoint> <new-report.json>
```

The reader processes `start.png` when present, then the numbered accepted
pictures. Discarded trials never advance the tracker. Pictures are read
from the checkpoint directory and assumed to be the original probe outputs.
This mode does not authenticate the images or replay inputs. Use `--offline`
for a deterministic replay and matched input experiments.

The same reader runs directly on full preview rasters in the probe. It
searches bright and dark connected components, normalizes bitmap glyphs,
and matches decimal shapes. It needs no game profile or predefined region.
The output includes candidate bounds in picture pixels, original digits
with leading zeros, numeric value and a heuristic shape quality score.
Letters, icons, scenery and partially covered digits can be misread.
Decimal points, signs, separators, units and labels are not interpreted.
Minutes and seconds can appear as separate numbers, so rollover can
produce a positive delta even while a timer counts down.

Each run starts a new tracker. It matches repeated fields by position,
size and digit count. A change in digit count starts a new track. Missing
or ambiguous readings never imply a zero value. Only consecutive accepted
observations can produce a delta. Per-step `*.counters.json` files record
those readings. Local experiment results report an effect only when the
same nonzero numeric difference from a matched control appears at both
the midpoint and end of the continuation. These measurements help rank
distinct experiments and inform planning. They never authorize a move
or certify a win. The text-derived readings in `strategy.json` remain
separate from the pixel measurements.

### Predictive input comparison

The episode planner caps newly generated adaptive holds at 36 fields.
After an effect-bearing hold, it can simulate four available controls
and an idle baseline from the same private snapshot. It compares 320 by
200 samples at fields 28, 32 and 36. Each preview includes a release
field in the budget. The adviser and offline episode reports receive the
preview metrics. A recommendation for feedback at 12 fields favors the
shorter menu entries. The simulator still executes and verifies the
actual selected sequence separately. Exploration and predictions may
select other controls. No probe runs during pointer recovery or across
a recognized scene transition.

Episode control previews expose Matched, ForwardGain, Drift and Assessment.
They measure common visual tracks after broad shift removal. The planner
withholds positive motion scores for unmatched samples and broad scenery
flow, and suppresses the sustained hold bonus for unstable or background
motion. An input may still be explored. The independent completion check
is unchanged.

### Visual memory in autonomous episodes

Each search position retains CopperPlay visual memory on its own branch.
Older positions initialize from their restored image. The host supplies
640 by 400 frames, numeric OCR and estimated camera displacement. Scene
cuts reset the observations. Sampling occurs at action endpoints, so
brief events between observations may be missed.

The private 36-field control and idle probes compare gauges, numbers and
tracked displacements from a common parent. The adviser receives measured
differences and recurring visual evidence. Unclassified changes grant no
automatic progress or completion credit. The offline episode probe includes
visual snapshots for review. See the CopperPlay package README for units and limits.

### Listening during private trials

CopperPlay observes stereo output on the same fields as the action,
matched omissions, delayed probes and continuous-control previews.
No additional emulation fields or model requests are required for
capture. Shared events and unexplained transients receive a follow-up
pixel count and numeric readings from an already sampled frame. These
observations are temporal correlations. They may include scrolling or
timer changes and cannot establish attribution. The adviser receives
recent cues, follow-ups and summaries of recurring sounds. The model
receives no audio samples.

The episode sidecar retains sound fingerprints. Older saves start with
empty audio evidence. Offline episode reports expose each trial's Sounds,
preview cues and aggregate soundHistory. Independent verification still
requires exact replay and visual evidence.

### Consequence learning and recovery

Episode search relates observed setbacks to earlier actions on the same
route. It can revisit an exact private snapshot when controls become
unresponsive, repairs repeatedly fail to change the world or a route
regresses. A retry is recorded as `recover at earlier fork`. This is a
new experiment and does not roll back the accepted recording. Advisory
evidence includes the suspected control, observed sign and delay in
fields. Offline reports expose the inferred consequences and each
trial's parent. See the CopperPlay package README for thresholds and limitations.
