# AI longplay (development branch)

Open **Help → AI longplay**. The general workflow does not select games from a
catalog or require named titles, disk checksums, game-specific controls, or
fixed levels. The Lemmings qualification example is a separate test workflow.

1. Enter a free-form gameplay goal, such as “reach the first checkpoint.”
   Continue from the current emulator frame, or select game media and boot it
   in a private machine. A new Amiga floppy game can use the configured profile
   even when no session is running. You can also choose a raw HDF or an installed
   WHDLoad archive or slave and use the standard system-file settings. For optical media, first open a CD32
   profile in the main window. The active machine and original media are not
   changed. The base media are read-only; guest hard-disk writes stay in the private run.
2. Select a local output folder and create the private run. At this point no
   OpenAI request has been sent. Use **Manual guest controls** or opt in and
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

## Gameplay context and verification

- Pause and pan or navigate with **Manual guest controls**. Use **Remember
  current view** to label a visible area or an important result. The four most
  recent saved views survive save/resume. These are views of the guest at named
  points, not an automatically stitched map.
- Record what happened in **Previous attempt notes**. Write observed outcomes,
  not just the intended moves. The notes stay in this checkpoint; copy them
  into a separate retry if you want to carry them over. CopperScreen does not
  read other runs automatically.
- If the next phase depends on something you can see, set a **Verification
  criterion**, such as "the counter is at least one." With extra context
  enabled, the model can stop for review. Check the actual guest picture and
  choose **I verified the criterion** before continuing. This is a supervised
  check, not an automatic assertion about the game. It does not prevent manual
  inputs. Confirmation is cleared when the criterion changes or a run is
  reopened.

## Verified trials (experimental)

Enable **Try actions privately and keep only visually verified progress**.
This mode is currently available for floppy and CD32 sessions, not HDF,
WHDLoad or shared folders. It uses a fresh guest-state copy for each short
probe: at most four guest inputs, 650 emulated fields including releases.
The planner states one observable expected change. A separate model request
compares only the before and after guest screenshots against that criterion;
it does not see or execute the actions. A visual judgment can be mistaken, so
review the actual result before declaring a game complete.

The app discards failed, uncertain and canceled trials instead of modifying the
accepted game. Only accepted controls are recorded for export. The planner can also see the last discarded picture at this anchor, clearly
marked as historical and kept only in memory. The private checkpoint stores
bounded trial observations so the next planning request can
change its approach; they are not included in the exported guide or input
journal. An unchanged picture is rejected locally, no checker call required.
After two rejected probes, a suitable single-click plan can seed a bounded
local sweep of click timing and nearby pointer positions. Each candidate is
compared with an otherwise identical non-click branch; only a separate visible
effect is sent for checking. The sweep does not use a game-specific script.
A repeated input sequence or four inconclusive probes at the same anchor stops
automatic playback. Planning and checking share the existing request and
estimated cost limits. Mark video and guide starts manually in this mode.

## Gameplay milestones

With **Work toward visible gameplay milestones**, the planner derives the next
intermediate objective and its visible proof from the current guest and the
player's overall goal. It can group up to eight inputs in one disposable test
(up to 1,400 emulated fields). The checker evaluates the whole sequence:
toolbar selection, incidental counters and ordinary animation are not
progress on their own. A distinct nonterminal state may count as partial
progress, but only three such advances can be kept for a given milestone.
After that, completion evidence is required before keeping more inputs.
The active milestone stays fixed until its proof is seen. Milestones and
trial notes stay in the private checkpoint, not the exported replay.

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
  includes the extra text and reference images only if **Include extra
  gameplay context in AI requests** is checked for this session. A request
  includes at most four remembered views and one before-move image in
  addition to the current view. Additional images may use more API quota.
  It does not send ROMs, mounted files, host paths, state files, or credentials as
  prompt text. Never put private information in the free-text fields.
- The local checkpoint, origin and .media folder contain guest state or local media, and the checkpoint also
  contains any explicitly swapped ADF copies. Keep those files private. The
  input JSON is a relative input journal, not a standalone boot script; a
  saved run uses its corresponding checkpoint and matching original media.
  The Markdown and MKV contain only the selected replay output.
