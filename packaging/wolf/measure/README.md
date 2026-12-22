# Measure Wolf playback · protocol 1

For automated streaming, input, capture and reporting from an X11
Moonlight client, follow the [live procedure](LIVE.md). Phase 5 adds
[gamepad fire and hotplug](LIVE.md#gamepad-latency-and-hotplug).

Use the same boot disk for each run. Its guest program changes a numbered
pattern every vertical blank, reads both fire inputs and plays a stereo
pulse with a flash. Analyze the **client output** offline. There are no
streaming counters in the emulator. These measurements describe the path
through the guest, frontend, network, client and recorder. They cannot
attribute a skipped field to a particular component.

## Prepare once

From the repository or extracted kit root, use Python 3.12 or newer.
The disk builder uses only the standard library. Install the two analysis
dependencies on the machine that reads the recordings.

```bash
tools=packaging/wolf/measure
python3 -m venv .venv-wolf
source .venv-wolf/bin/activate
python -m pip install --only-binary=:all: -r "$tools/requirements.txt"
python "$tools/probe.py" stream.adf
```

The expected SHA-256 is
`c3115c95397aef09c9e1c19aec133e316d81b387c1bbd9ffc0fd6429bfb8a696`.
The builder refuses to overwrite a file. The transfer kit also contains
the identical disk at `reference/stream.adf`. Copy the ADF into the
[read-only media mount](../README.md#boot-a-game). Use the same native
Kickstart 1.3 ROM for both standards. The guest takes over until reset.
Run the Wolf image with the following additions to the app's `env` array.

```toml
    "COPPERSCREEN_KICKSTART=/media/amiga/Kickstart 1.3.rom",
    "COPPERSCREEN_DISK=/media/amiga/stream.adf",
    "COPPERSCREEN_STANDARD=pal",
```

For NTSC, change only the last value to `ntsc` and restart Wolf. Both
setups use a 68000, OCS Denise, 512 KiB Chip and 512 KiB slow RAM. PAL
uses the default 8371. NTSC uses the desktop's explicit 8372A profile and
the existing NTSC oscillator. The menu's ordinary A500 preset is PAL.
Keep the boot profile intact during measurements.

## Record comparable runs

First verify Wolf's **Test ball**, then start CopperScreen, switch to
fullscreen and check the [live audio and pad](../README.md#verify-a-live-session).
Use the same resolution, scaling, codec, bitrate, GPU, client, network and
audio output for every comparison. Disable smoothing, motion interpolation,
notifications and overlays. Use a display refresh divisible by the stream
rate where possible. Record the actual mode. Leave a mode unavailable if
the client cannot negotiate it.

| Guest | Moonlight fps | Preferred display Hz | Run labels |
| --- | ---: | ---: | --- |
| PAL | 50 | 100 | pal50-1 through pal50-3 |
| PAL | 100 | 100 | pal100-1 through pal100-3 |
| NTSC | 60 | 120 | ntsc60-1 through ntsc60-3 |
| NTSC | 120 | 120 | ntsc120-1 through ntsc120-3 |

1. Wait 30 seconds after the pattern appears. Start a fresh five-minute
   recording for each trial. Alternate the low and high rates between runs.
   Save the app revision, Wolf version, encoder, Moonlight client, settings,
   connection, recorder, and any dropped capture frames alongside each clip.
2. For pacing and stereo, record the client or its HDMI output with audio
   on a common timeline, at least at the requested fps. For example, use
   OBS display capture and desktop audio, canvas equal to output, integer
   recording fps matching the display, 48 kHz stereo, no monitoring or
   sync adjustment, and MKV output. Disable other audio. Check the recorder
   for rendering or encoding lag. Keep the original timestamps and avoid
   frame-rate conversion. This excludes the physical panel and speakers.
3. For physical latency, film the **button and display together** at 240 fps
   or faster with locked exposure and a stationary camera. Use real-time
   timestamps, not slow-motion playback. A bright LED driven by the same
   switch gives the best reference. Place it next to the response band at
   the same height to reduce rolling-shutter error. Alternatively mark the
   first visible press frames by hand. A camera with a microphone can also
   measure acoustic sync. Calibrate recorder offset with a known simultaneous
   flash/click. Keep speaker distance fixed. Many high-speed modes omit audio.
4. Assign the controller to port 2. Make 30 distinct fire presses at varied
   intervals over one second apart. Hold each for about 200 ms. Repeat in
   separate clips for mouse left and keyboard joystick fire. Start and end
   released. In a separate recovery clip disconnect while holding fire,
   verify release, then reconnect and repeat. Also try disconnecting the
   Moonlight session and resuming it. Check for an input that stays active
   or a counter restart. Keep deliberate interruptions out of pacing runs.

## Compare host output settings

Use the [Phase 3 options](../README.md#tune-streaming-latency) on the same
build. For each guest and negotiated mode, alternate control and candidate
in the trials above. Include the setting in every label, for example
`pal50-a4-v0-1`. Recreate the session after each change and check the
requested settings in the container log.

| Label | Audio fields | Latest frame | Comparison |
| --- | ---: | ---: | --- |
| a10-v0 | 10 | 0 | Desktop control |
| a4-v0 | 4 | 0 | Audio reserve alone |
| a10-v1 | 10 | 1 | Pending picture alone |
| a4-v1 | 4 | 1 | Interaction of the two changes |

Compare absolute flash-to-tone offset, drift and missing tones alongside
the field interval and input p95s. Listen for gaps under ordinary host
load and repeat the recovery check. Prefer the control if a benefit does
not repeat or comes with unacceptable dropouts, lost fields or worse
sync. A shorter queue can also move sound *ahead* of video.

### What the local checks measure

Each of the 260 native reference fields contributes one variable-length
stereo PCM block at 48 kHz. Summing consecutive whole blocks gives these
full queue durations, before the device, server, encoder and client.

| Signal | 10 fields, stereo pairs | 4 fields, stereo pairs | Mean duration change |
| --- | ---: | ---: | --- |
| PAL | 9615–9616 | 3846–3847 | 200.32 ms to 80.13 ms |
| NTSC | 8023–8024 | 3209–3210 | 167.15 ms to 66.86 ms |

Reproduce the calculation from the kit root after installing the analysis
dependencies. Use only the original reference clips, since a recorder can
repacketize PCM. A callback can partially consume the oldest block.

```bash
python - <<'PY'
import av, statistics
for board in ("pal", "ntsc"):
    with av.open(f"reference/{board}.mkv") as clip:
        blocks = [frame.samples for frame in clip.decode(audio=0)]
    assert len(blocks) == 260
    for n in (10, 4):
        windows = [sum(blocks[i:i+n]) for i in range(len(blocks)-n+1)]
        print(board, n, min(windows), max(windows), round(statistics.mean(windows)/48, 2))
PY
```

In the host test `DelayedPresentationWithSteadyAudioDemand`, the UI holds
the initial frame while four slots fill and eight more are consumed and
refilled. On resuming, it gets field 1 by default or field 12 with the
latest-frame option. Both runs deliver the same 12 PCM blocks in order.
This models a delayed consumer. Only live recordings can establish the
effect on input latency, audio sync and pacing at the client.

## Decode a capture

Pause the clip at its original resolution. In a column inside the guest
picture, find the two permanent white bars on black. Supply their **outer**
edges as `--strip x,top,bottom` in decoded pixels, starting at zero in the
top left. Bottom is exclusive. Use landscape orientation without rotation
metadata and at least 80 pixels between the outer edges. Avoid clipping,
letterbox edges, the pointer and any UI. The examples below use illustrative
coordinates. Adjust them for each camera setup.

```bash
python "$tools/analyze.py" pal50-1.mkv --source client --label pal50-1 \
  --fps 50 --display-hz 100 --strip 640,100,580 --out results/pal50-1
python "$tools/analyze.py" pad120.mkv --source camera --label ntsc120-pad \
  --fps 120 --display-hz 120 --strip 900,160,800 --button fire \
  --led 180,660 --out results/ntsc120-pad
python "$tools/compare.py" results/*/report.json > comparison.csv
```

The LED coordinate is the centre of a 5×5 patch. Adjust `--threshold`
(default 128, in decoded luma) between off and on. Without an LED, use
`--press-frames presses.txt` instead. Enter one zero-based decoded video
frame number per press, increasing, from this same recording. Use
`--button mouse` for left click or `--button fire` for port 2 including
keyboard joystick fire. A capture without a physical reference cannot give
button-to-screen latency. Input latency remains empty in that case.

## Read the results

Each new run directory contains `frames.csv` (original video timestamps,
field IDs and input states) and `report.json` (settings, file hash, metrics,
warnings and individual matched timestamps in seconds). The comparison CSV
keeps sources and runs separate. Review each run before comparing results.
The standard label follows the requested fps in the table. Confirm the
correct board in CopperScreen before recording.

- **Pacing.** Count guest transitions per second, unobserved IDs and long
  holds. Compare median and p95 intervals between visible changes. The first
  and last partial intervals are excluded from that distribution. Repeated
  samples include expected repeats at double rate or on a faster camera.
  A counter jump measures what was absent from the capture. A fixed stream
  and a real guest clock can differ slightly even in an ideal run.
- **Input.** The delay runs from the observed press to the first newly lit
  response band. Only unique matches in 0–500 ms count. Check matched count
  against physical presses, inspect the raw edges and check the final held
  state. The sampling uncertainty alone can approach one camera interval
  (4.17 ms at 240 fps). A manual button observation adds switch travel error.
- **Sync.** Positive offsets mean audio arrived later than the visible flash.
  The detector looks for approximately 1 kHz energy above 0.02 full scale
  for at least 16 ms, in roughly 4 ms blocks. Use a quiet recording. Only
  unique pairs within ±450 ms count. Pairs list flash time, tone time,
  expected side and observed side. Mono supports timing only. Drift is the
  least-squares slope of offset in ms/min, with at least ten pairs spanning
  60 seconds and continuous audio timestamps. Check early and late events.
- **Rerun** clips with incorrect framing, camera blending, unrelated sound,
  unexplained marker errors, timestamp gaps, ambiguous matches or recorder
  overload. Investigate genuine delivery failures separately. A blank
  result is unavailable coverage. Never interpret it as zero latency or
  zero drift. The 8-bit counter cannot resolve long freezes, restarts or
  gaps of 128 or more fields reliably.

## Check the signal without Wolf

The pattern occupies guest lines 60–219. From top to bottom the 16 equal
bands are white, black, eight field bits (least significant first), even
parity, mouse, fire, flash, black and white. Every 64 fields the flash and
tone start together for five fields, alternating left and right. Their
guest origins are in the same field. Scanout and audio buffering affect
the observed offset.

The transfer kit includes short reference clips from the native boot
test. For example, from the kit root run the following command.

```bash
python "$tools/analyze.py" reference/pal.mkv --source reference --label pal-control \
  --fps 50 --strip 160,60,220 --out results/pal-control
```

Expect 260 observed fields, no missing IDs and four matched flashes. The
first flash is already on at the start. Use `reference/ntsc.mkv` and
`--fps 60` for the other board. These clips use emulated timestamps.
They check decoding and provide no evidence about live streaming.

From a source checkout, reproduce the input and signal checks as follows
after building the solution. The native test needs your own ROM. The
reference output directory is optional and its files must not exist.

```bash
python -m pip install --only-binary=:all: --no-binary=evdev -r "$tools/gamepad-requirements.txt"
python -m unittest discover -s scripts/tests -p 'test_wolf*.py' -v
export COPPERSCREEN_WOLF_ROM=/srv/amiga/Kickstart_1.3.rom
export COPPERSCREEN_WOLF_ADF="$PWD/stream.adf"
export COPPERSCREEN_WOLF_REFERENCE="$PWD/artifacts/wolf/reference"
mkdir -p "$COPPERSCREEN_WOLF_REFERENCE"
dotnet test CopperScreen.Lightweight.Tests/CopperScreen.Lightweight.Tests.csproj \
  -c Release --filter FullyQualifiedName~WolfSignalTests
```

The native test names the clips `default.mkv` and
`lightweight-a500-ntsc-kickstart13.mkv`. It replays both sequences with
four audio slots, simulated sink demand and no video consumption until the
end. It compares all 260 field-end CPU cycle counts, complete framebuffer
hashes, stereo block lengths and sample hashes against direct execution.
The Python tests include a muxed
control with one omitted field, a 60 ms button delay and 40 ms of audio lag.
