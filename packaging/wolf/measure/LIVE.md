# Automated Wolf and Moonlight trials

The runner uses a **dedicated Linux X11 client**. It launches an already
paired Moonlight Qt client, verifies the live CopperScreen container,
recognizes the moving disk pattern, sends timed mouse or gamepad presses, and
records the decoded picture and audio. Each trial starts a fresh session.
No instrumentation runs in the guest or Lightweight. The ordinary desktop
app and the [Phase 2 disk](README.md#prepare-once) provide the signal.

The default mouse result is **client XTEST dispatch to the first captured
response band**. [Gamepad mode](#gamepad-latency-and-hotplug) starts at
client uinput dispatch. Both include Moonlight, Wolf, guest polling and the return video path.
It excludes physical switch travel and panel scanout. Audio is measured at
the client Pulse monitor. Use the [camera procedure](README.md#record-comparable-runs)
for physical button-to-display or speaker timing.

## Prepare the pair once

1. On the host, [build the current image](../README.md#build-the-local-image)
   named `localhost/copperscreen-wolf:local`. Rebuild even if the desktop
   binary is unchanged. The container check now verifies the test disk and
   actual boot arguments. Run Wolf's Test ball first.
2. Put just the generated `stream.adf` and your own `Kickstart_1.3.rom` in
   a dedicated directory such as `/srv/wolf-probe` on the Docker host. The
   kit supplies `reference/stream.adf`. Allow the container user to read
   both files. The generated entries mount the directory read-only.
3. Use a paired, idle, native [Moonlight Qt](https://github.com/moonlight-stream/moonlight-qt)
   installation with the [stream CLI](https://github.com/moonlight-stream/moonlight-qt/blob/master/app/cli/commandlineparser.cpp).
   The executable must own the streaming window and audio stream. Close
   other Moonlight instances. Use one 24-bit X11 screen with XTEST,
   a visible pointer over the guest area, no overlays or screen locking
   and a refresh rate at least as high as the requested fps. The runner
   checks the display mode and never changes monitor settings.
4. Use a client with Python 3.12+, `xrandr`, FFmpeg 6.1+ with
   [x11grab and pulse inputs](https://ffmpeg.org/ffmpeg-devices.html),
   PulseAudio with JSON-capable `pactl` and null sink support, and a Docker
   CLI context already authorized for this Wolf host. A remote context can
   use SSH. Use an account you trust with Docker access. The runner does
   not pair devices, change credentials or start the Wolf daemon.

From the extracted kit or checkout root, prepare the client environment.
The example uses a Docker context named `wolf-rig` and a paired Moonlight
host named `gaming-host`. Replace these names for your installation.

```bash
tools=packaging/wolf/measure
python3 -m venv .venv-wolf
source .venv-wolf/bin/activate
python -m pip install --only-binary=:all: -r "$tools/live-requirements.txt"
docker --context wolf-rig ps
moonlight stream --help
python "$tools/live.py" apps --media /srv/wolf-probe \
  --policy a10-v0 a4-v0 a10-v1 a4-v1 > probe-apps.toml
```

With Wolf stopped, back up its configuration and insert the generated
fragment once [in the paired profile](../README.md#add-the-moonlight-entry).
Restart Wolf and refresh Moonlight's list. The eight distinct titles
identify the board and [output settings](../README.md#tune-streaming-latency).
For a smaller setup use only the desired policies and rates in both commands.
The generator prints a fragment without writing to the host configuration.

## Start a trial

Use an idle test host and an isolated client session. During each trial the
runner injects the selected input, records the central 32-pixel vertical slice
of the display, and captures a temporary audio sink. Do not interact with
the desktop. The runner checks focus before each press, releases the button
even on interruption, and requests that its own player close and end the
session. If the player crashes, check Wolf for a leftover test session
before retrying. It never force-removes a container.

Start with a short PAL check. It exercises all three metrics. Drift
requires a longer run.

```bash
python "$tools/live.py" run --host gaming-host --context wolf-rig \
  --fps 50 --policy a10-v0 --repeat 1 --warmup 10 --seconds 20 --presses 8 \
  --out results/smoke
```

For the full comparison run the following command on a 120 Hz or faster
screen. Alternatively use `--fps 50 100` on a 100 Hz display and
`--fps 60 120` on a 120 Hz display in separate output directories.

```bash
python "$tools/live.py" run --host gaming-host --context wolf-rig \
  --fps 50 100 60 120 --policy a10-v0 a4-v0 a10-v1 a4-v1 \
  --codec H.264 --bitrate 20000 --repeat 3 --warmup 30 --seconds 300 --presses 30 \
  --out results/matrix
```

This schedules 48 sessions with reversed order on alternate repetitions.
Budget at least 4½ hours plus startup and analysis, and several GB of
private storage. The default policy is `a10-v0`. Use `--moonlight` to name
the native executable. Record the client and host versions, GPU, actual
encoder, network and display settings with the run. The requested bitrate
in Kbps and codec stay fixed. A negotiated stream rate does not change the
guest clock.

## Gamepad latency and hotplug

Phase 5 uses the same probe apps. Rebuild the current Docker image so
`check-copperscreen --probe --pad-state` is available. The runner creates
one virtual gamepad **on the client**, after the guest pattern is visible.
Moonlight forwards its events to Wolf. Only the guest's port 2 fire band
counts as a response. The runner never writes input directly to CopperScreen.

1. Use a dedicated test profile with no other pads attached. Set
   `controllers_override = ["PS"]` in the paired client's existing settings
   as described in [Wolf setup](../README.md#add-the-moonlight-entry).
   Keep the default South button binding in CopperScreen. The initial
   neutral and D-pad right gesture can save the pad to port 2. Use a
   separate session home if you want to preserve existing assignments.
2. The client account needs access to `/dev/uinput`, and Moonlight needs
   to see the resulting input event device. Check both on the dedicated
   test display. Leave the app container's device permissions unchanged.
   The test uses [python-evdev](https://python-evdev.readthedocs.io/en/latest/install.html).
   Its source build needs a compiler and Linux and Python development headers.
3. In the client environment above, install the additional dependency and
   run a short trial. Substitute your paired host and Docker context.

```bash
python -m pip install --only-binary=:all: --no-binary=evdev -r "$tools/gamepad-requirements.txt"
python "$tools/live.py" run --host gaming-host --context wolf-rig \
  --fps 50 --policy a10-v0 --input gamepad --repeat 1 \
  --warmup 10 --seconds 20 --presses 8 --out results/gamepad-smoke
```

For the full matrix add `--input gamepad` to the comparison command and
use a fresh directory. Gamepad labels end in `-gamepad`. Mouse runs remain
the default and need no uinput access.

**Latency.** The client creates an Xbox-style SDL device. Wolf exposes
a virtual DualSense to the app through hidraw. The runner requires one
accessible Wolf pad and verifies an initial press and release before warmup.
It measures from the client write of `BTN_SOUTH` to the first captured
fire response. The dispatch check ends when the uinput report is submitted.
The press times, p95 and `--max-input-ms` apply only to the steady recording.

**Recovery.** After recording stops, the runner holds fire until the guest
shows it across advancing fields, then destroys the virtual device without
sending button-up. Moonlight's [multiple-controller mode](https://github.com/moonlight-stream/moonlight-qt/blob/master/app/streaming/input/gamepad.cpp)
lets [Wolf remove the pad](https://github.com/games-on-whales/wolf/blob/stable/src/moonlight-server/control/input_handler.cpp).
The runner requires both visible release and an empty Wolf pad inventory
before reconnecting. It checks neutral again, connects a replacement
without another assignment gesture, and requires a fresh press and release.
The session, container and CopperScreen process must remain the same.

`gamepad.jsonl` records client actions, Wolf inventory and sampled guest
fields on a monotonic timeline. `gamepad_recovery` and `unplug_release_ms`
appear in the summary. Release time runs from the start of device removal
to the first stable neutral response, sampled about every 10 ms. Confirmation
requires three more field advances and at least 150 ms of stability.
Use `--max-release-ms` to impose a shorter budget. Guest transitions have
a two-second observation window and Wolf device changes have a 15-second
polling window. A stuck button, missing removal or failed return of fire
fails recovery. Missing focus, unreadable or frozen video, ambiguous nodes
and inaccessible devices invalidate the trial. A disconnected physical
controller and its radio or USB transport still need separate testing.

## Results and limits

Each run needs a new output directory. `plan.json` contains the requested
matrix. `results.json` tracks completed and interrupted trials.
`summary.csv` contains the analyzed trials with status, missing fields,
interval p95, longest hold, mouse latency, signed audio offset, absolute
offset p95 and drift. Each trial keeps its logs, `capture.nut` (Linux, microsecond video timestamps) or `capture.mkv` (Windows),
`input.jsonl`, session details, `result.json`, `analysis/frames.csv` and
`analysis/report.json` where available. Treat logs and recordings as
private. Use the [interpretation guide](README.md#read-the-results) before
drawing conclusions.

| Exit | Meaning |
| --- | --- |
| 0 | All trials supplied valid measurements and met any specified limits. |
| 1 | At least one valid trial exceeded a limit. The matrix continues for comparison. |
| 2 | Invalid or incomplete evidence. The matrix stops and retains the partial results. |

Set your own numerical limits with `--max-field-ms` (field interval p95),
`--max-hold-ms` (longest visible hold), `--max-missing` (unobserved field
count), `--max-input-ms` (input p95), `--max-av-ms` (p95 of absolute
flash-to-tone offsets) and `--max-drift` (absolute ms/min on trials
lasting at least 70 seconds). Without limits
a pass establishes measurement coverage only. Use separate invocations
for different PAL and NTSC budgets. A missing executable, display or
invalid CLI option fails before a trial starts.

- The runner checks for a unique fresh image container and active stereo
  on both ends. The guest markers must advance before presses start. The
  settings, container and guest app process must still match at the end.
- Both [X11](https://github.com/FFmpeg/FFmpeg/blob/master/libavdevice/xcbgrab.c)
  and [Pulse](https://github.com/FFmpeg/FFmpeg/blob/master/libavdevice/pulse_audio_dec.c)
  inputs use client wall timestamps. FFmpeg subtracts one common epoch,
  retaining their start skew and the original frame intervals. Linux reads
  the stereo monitor in 50 ms fragments and keeps the device timestamps.
  Its NUT recording omits the optional seek index for sequential analysis.
  Each press
  records dispatch and submission or acknowledgement on that clock. Clock jumps or input
  dispatch delays over 5 ms invalidate the trial. Allow for capture
  sampling, millisecond timecode rounding and the audio detector window.
- Presses last about 200 ms with varied intervals. Missing or ambiguous
  responses, stuck input, unreadable fields, capture gaps, missing tones
  or wrong stereo sides invalidate a trial. Sync ignores boundary flashes
  within 450 ms of the clip ends. Trials of 70 seconds or longer require
  a drift estimate. Investigate delivery failures before rerunning.
- CI runs synthetic timing checks and an isolated Xvfb/Pulse device check.
  Only the paired client invocation above exercises the network and codec.
