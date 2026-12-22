# Single-PC Windows Sunshine tests

This experimental client uses [moonlight-common-c](https://github.com/moonlight-stream/moonlight-common-c/tree/ab8181cabaea5deb69d4c7d3911a04ecdfa4e114)
on 127.0.0.1. It launches the existing CopperScreen probes through Sunshine,
decodes H.264 and stereo Opus in memory and sends input over Moonlight.
CopperScreen stays in the foreground. No Moonlight Qt, second PC, shared
folder, virtual display or client controller driver is needed.

## Set up once

Use one unlocked Windows x64 display, SDR, default Sunshine ports and an
idle trusted [Sunshine installation](https://docs.lizardbyte.dev/projects/sunshine/latest/md_docs_2configuration.html).
Configure Sunshine for stereo and H.264. Use its DS4 gamepad backend for
controller tests. Close other controllers, remote sessions and overlays.
Sunshine captures the desktop and playback audio. Keep other audio quiet,
center CopperScreen and the pointer over the guest, and leave the PC alone
during input trials. Use the regular app first to dismiss initial dialogs.

Extract the kit to a private, permanent location. Open PowerShell there.
Use x64 CPython 3.12+ with pythonw. Replace the ROM path with your licensed
Kickstart 1.3. Keep the identity directory private and outside the checkout.
The example uses a new local directory on D for credentials and status.

```powershell
$tools = "packaging\wolf\measure"
$rig = "D:\CopperScreenRig"
New-Item -ItemType Directory $rig
py -3 -m venv "$rig\venv"
$py = "$rig\venv\Scripts\python.exe"
& $py -m pip install --only-binary=:all: -r "$tools\windows-requirements.txt"
& $py "$tools\sunshine.py" apps --exe desktop\CopperScreen.exe --disk reference\stream.adf `
  --rom D:\Media\Kickstart_1.3.rom --status "$rig\session.json" --audio-fields 2 3 4 10 --out "$rig\apps-fragment.json"
```

With Sunshine stopped, back up apps.json and merge the eight probe entries
from the fragment into its apps array once. Keep existing settings. Restart
Sunshine. Pair the headless identity once by entering the printed PIN in
Sunshine's local PIN page. Pairing never imports Moonlight Qt credentials.
If pairing fails, use a fresh identity path. Protect key.pem as a password.

```powershell
$core = @("--dll", "native\moonlight-common-c.dll", "--identity", "$rig\identity")
& $py "$tools\loopback.py" pair @core
```

## Run unattended after pairing

```powershell
$trial = @("--status", "$rig\session.json", "--fps", "50", "60", "--policy", "a4-v0")
& $py "$tools\loopback.py" run @core @trial --repeat 1 --warmup 5 --seconds 15 --presses 5 --out "$rig\smoke"
& $py "$tools\loopback.py" run @core @trial --require-nvenc --out "$rig\mouse"
& $py "$tools\loopback.py" run @core @trial --input gamepad --require-nvenc --out "$rig\pad"
```

Use new output directories. Add 100 and 120 fps only on a sufficiently
fast display. Omit --require-nvenc for hosts without NVIDIA session data.
The default series runs three trials per rate with 30 s warmup, 300 s
measurement and 30 presses each. Controller trials send arrival, assignment,
fire, a zero active-controller mask while held, and reattachment. Host DS4
inventory and guest bands must confirm disappearance, neutral and recovery.

See WINDOWS.md for limits and reports. Exit 0 means the configured checks
passed, 1 means a failed limit or recovery and 2 means invalid evidence.
Inspect results.json, summary.csv and each session.json. After interruption
check Sunshine is idle before restarting. No live result is implied by a
successful DLL build or offline test.

The client samples the latest decoded center strip at host refresh using
QPC. Latency runs from protocol dispatch to the first sample showing a
response. Pacing measures visible field changes on that sampling grid.
Audio uses the Phase 10 clock below. Shared CPU/GPU load,
local transport and sampling quantization affect results. Compare like
runs only. Use the independent Phase 6 client for network and playback
measurements. The emulator clock and Windows output settings are unchanged.

## Phase 13 NTSC presentation pacing

The opt-in a2-v2 probe keeps Phase 11's two-field PCM reserve, 5 ms
device period request, FIFO presentation and decoded picture queue.
The host leaves one UI notification pending until Avalonia's next
animation callback. It takes one completed field in that callback, then
rechecks the queue. An animation callback is not proof of a physical
display refresh. The emulator continues to follow audio demand without
waiting for the UI. No marker is synthesized or interpolated.

Use the Phase 13 executable and supervisor. Generate the single new NTSC
entry and merge only that entry into Sunshine as described above. Keep
the a2-v0 control. Pair once, then use an unlocked 60 Hz desktop.

```powershell
& $py "$tools\sunshine.py" apps --exe desktop\CopperScreen.exe `
  --disk reference\stream.adf --rom D:\Media\Kickstart_1.3.rom `
  --status "$rig\session.json" --audio-fields 2 --paced --out "$rig\paced.json"
& $py "$tools\loopback.py" run @core --status "$rig\session.json" --policy a2-v2 a2-v0 `
  --fps 60 --repeat 1 --focus-retries 1 --require-nvenc --warmup 30 `
  --seconds 600 --presses 60 --min-transitions 59.5 --out "$rig\phase13"
```

Compare unobserved fields, transitions per second and longest holds
together. Fewer missing fields alone can conceal slower playback. Check
signed audio minus video, absolute A/V p95 and input latency for added
video delay. A negative offset means the tone precedes the flash.
An invalid session stops the matrix. Retain the evidence and use a
fresh output directory for a full retry.

## Phase 12 NTSC input and pacing

The opt-in a3-v1 and a2-v1 hosts present the newest completed picture when the UI
falls behind. A frame already in use stays leased. The host still produces
all guest fields and submits PCM in order. This can discard unseen video
when the UI stalls. The a3-v1 policy uses three audio slots for refill
headroom and samples the latest decoded picture. To isolate host presentation,
compare a3-v1 with a3-v0 or a2-v1 with a2-v0. Both two-slot variants retain
the Phase 11 client queue.

Generate a separate fragment for the additional entries using the Phase 12
host. Merge only the four new probe entries as above. Keep the a2-v0 entries
for the control. On a 60 Hz desktop run ten minutes per policy.

```powershell
& $py "$tools\sunshine.py" apps --exe desktop\CopperScreen.exe `
  --disk reference\stream.adf --rom D:\Media\Kickstart_1.3.rom `
  --status "$rig\session.json" --audio-fields 2 3 --latest --out "$rig\latest.json"
& $py "$tools\loopback.py" run @core --status "$rig\session.json" --policy a3-v1 a2-v0 `
  --fps 60 --repeat 1 --focus-retries 1 --require-nvenc --warmup 30 `
  --seconds 600 --presses 60 --min-transitions 59.5 --out "$rig\phase12"
```

The optional 59.5 visible transitions/s floor is an NTSC test threshold
below the Phase 11 reference of 59.776. It catches sustained slowdown even
when no counter values are skipped. Omit it for PAL. It never sets guest speed.

During measured capture only, a Normal-priority headless client uses
Above Normal priority and limits Python's thread switch interval to 1 ms.
The recorder restores both settings on exit, including failed attempts.
The host and Sunshine keep their original priorities. Session metadata
records the client priority class and switch interval. Run both policies
with the same recorder and keep unrelated builds off the rig when possible.

In mouse trials, `decoder_input` in session.json reports dispatch to the
first decoded pressed marker during each hold. Missing observations stay
null. The client keeps up to 32 decoded strips per press for offline
analysis. Display-sampled input latency remains the acceptance metric.
Inspect both counts and compare medians and display p95 in summary.csv.
In analysis/report.json, `minute_windows` assigns transitions to the ending
sample and responses to the dispatch minute. The final partial window
includes the end guard. Keep invalid attempts separate and use fresh output
directories for reruns.

## Phase 11 NTSC pacing and two-field audio

Use the Phase 11 host and supervisor for the two a2-v0 entries. Keep the
display at 60 Hz. For a five-minute trial per standard run

```powershell
& $py "$tools\loopback.py" run @core --status "$rig\session.json" --policy a2-v0 `
  --fps 60 50 --pal-transport 60 --repeat 1 --focus-retries 1 --require-nvenc `
  --warmup 30 --seconds 300 --presses 30 --out "$rig\phase11"
```

The Windows fixed-clock A500 host requests 5 ms callbacks and queues two
complete PCM fields. This reduces refill headroom. Compare with a3-v0
if the endpoint or host stalls. Audio timestamps use the Phase 10 clock.

For a2-v0 NTSC mouse trials at 60 fps on a 60 Hz desktop, headless
Moonlight can retain one additional decoded picture. When two arrive
between ticks, it presents the older one first if still unseen and at
most 25 ms old. It never waits for a new picture. PAL, gamepad and other
policies continue to sample the latest picture.

Inspect `video_queue` in session.json. It reports deferred display ticks,
mean extra picture age across ticks and skipped decoded pictures compared
with selecting the newest picture at the same ticks. Decoded pictures
can include repeats. Check unobserved guest fields in analysis/report.json
separately. Extra picture age can reduce measured audio lag while adding
input latency. Compare both metrics before selecting a policy.

## Phase 10 audio delay and clock stability

Use the Phase 10 executable and supervisor for both new a3-v0 entries.
On a 60 Hz desktop run both five-minute trials with the paired identity.

```powershell
& $py "$tools\loopback.py" run @core --status "$rig\session.json" --policy a3-v0 `
  --fps 50 60 --pal-transport 60 --repeat 1 --focus-retries 1 --require-nvenc `
  --warmup 30 --seconds 300 --presses 30 --out "$rig\phase10"
```

The fixed-clock A500 host keeps three full PCM fields and requests a 5 ms
device period. Windows may negotiate a different period. This leaves less
room for stalls. Compare against a4-v0 on the same display and recorder.
Check tone counts alongside signed A/V delay and drift. If audio drops
out, retain the failed evidence and try four fields. Ordinary playback
still uses ten slots. No guest cycles, samples or field rates change.

For all loopback policies the v2 clock projects up to 200 prior decoded
packet times onto the first recorded sample using their 48 kHz positions.
The median sets the initial QPC timestamp. With fewer than 20 packets it
falls back to the first decode. Warmup contributes no recorded PCM.
The Phase 8 slew and rejection limits still apply, including on the first
recorded packet. Compare raw clock offsets separately from modeled sync.
This measures decoded audio relative to video, excluding speaker latency.

## Phase 9 PAL pacing and focus

On a 60 Hz desktop use a 60 fps transport for the PAL application. The
50 fps selector still picks the PAL preset and probe title. Only the
requested Sunshine encoder rate and Moonlight transport change. A 60 Hz
desktop presents about five unique PAL fields in six refreshes. Sampling
that desktop at 50 fps can discard unique fields as well as duplicates.
Repeated pictures are expected. Compare unobserved fields, field p95 and
longest holds at equal duration. The transport rate is recorded separately
from the standard in the plan, session and analysis.

Use the Phase 9 sunshine.py supervisor on the host. Existing entries that
reference an older kit must be updated. On the local paired rig, run one
five-minute test with the shell variables defined above.

```powershell
& $py "$tools\loopback.py" run @core --status "$rig\session.json" --policy a4-v0 `
  --fps 50 --pal-transport 60 --require-nvenc --focus-retries 1 --repeat 1 --out "$rig\pal-60"
```

For a control, change the output directory and use --pal-transport 50.
Use --fps 60 alone for NTSC. The override accepts 50, 60, 100 or 120 and
requires exactly one PAL selector. The existing display checks still apply.

During the trial Windows is asked to keep the display and system awake.
The runner respects locking and manual window switches. Keep CopperScreen
in front and the desktop quiet. A focus interruption during capture ends
that attempt and releases any held button. An interrupted recording and
input trace are kept under interrupted-N with an INVALID result. With
--focus-retries 1 through 3, return to the same unchanged guest window
within 90 seconds. After stable focus, advancing neutral markers, session
checks and a fresh warmup, the mouse trial starts over with a new clock.
Only a continuous full recording can pass. Session evidence lists earlier
interruptions. Default retries are zero. Gamepad trials and other capture
errors remain fail-fast. No change is made to the display mode, system
power plan or guest timing.

## Phase 8 audio and recorder

Use the Phase 8 executable for the four-field probes. Existing Phase 7
binaries ignore the environment setting. The default remains ten fields.
Use `--policy a10-v0 a4-v0` for paired comparisons with the same recorder.
The host sets COPPERSCREEN_SUNSHINE_AUDIO_FIELDS only for the child.
Four slots reduce queued host audio by six guest fields at full reserve,
leaving less headroom for host stalls. Windows keeps the ordinary frame
presentation policy. Neither the guest rate nor PCM generation changes.

The Phase 8 client anchored the first decoded packet to QPC. Once per
second it compares the median packet arrival offset against elapsed sample
time at 48 kHz. It applies one quarter of the remaining error per second,
limited to 250 ppm, to subsequent packet timestamps. All samples are
retained. A residual above 30 ms invalidates capture. Video timestamps
and flash events never feed the clock estimator. The signed A/V results
and --max-drift refer to modeled playout. Inspect raw_drift_ms_per_minute,
raw_peak_ms and the per-second offsets in session.json separately. A
positive raw slope means audio arrives progressively later than nominal.
Phase 7 used an uncorrected first-packet clock. Keep results separate.

The Windows sampler joins the MMCSS Capture task only for the recording
and reverts on exit. This does not change the process priority or
emulator scheduling. The sampler passes original timestamps and owned pixel and PCM buffers
to a FIFO encoder worker bounded to 120 strips. A missed sampling period,
backlog overflow or write failure invalidates the run. No catch-up
frames are inserted. The Phase 6 physical Windows client retains WASAPI
timestamps and synchronous encoding.

## Build and test from source

Use the Windows publish instructions in WINDOWS.md, create reference and
run `& $py "$tools\probe.py" reference\stream.adf`. Build the pinned DLL
with PowerShell 7.4+, Git, CMake 4, Visual Studio x64 C++ tools and tar with
zstd support. Use new build and output directories. The build downloads
Moonlight, its submodules, Expat and a hash-checked OpenSSL binary.
The ctypes layouts are specific to this revision.

```powershell
& "$tools\build-moonlight.ps1" -Work D:\Codex\MoonlightBuild -Out native
$env:COPPERSCREEN_MOONLIGHT_DLL = (Resolve-Path native\moonlight-common-c.dll).Path
& $py -m unittest discover -s scripts/tests -p "test_sunshine*.py" -v
```

The tests use encoded synthetic signals and simulated host responses.
The native pairing test requires the DLL environment variable.
