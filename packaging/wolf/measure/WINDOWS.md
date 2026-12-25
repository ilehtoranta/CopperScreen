# Native Windows streaming and automated trials

## Play on Windows

Extract the win-x64 kit on the Windows host. Start `desktop\CopperScreen.exe`
locally once and configure your own ROM and media. In
[Sunshine](https://docs.lizardbyte.dev/projects/sunshine/latest/md_docs_2configuration.html)
add an application named **CopperScreen**, set Command to the quoted absolute
path of that executable, and Working Directory to its containing directory.
Pair a [Moonlight](https://moonlight-stream.org/) client and launch CopperScreen.
Use stereo and SDR. Try 50 fps for PAL or 60 fps for NTSC, with 100 or
120 fps available for faster displays. The stream rate never changes the
emulated clock. Ordinary play needs no Python, host share or controller driver
on the client for keyboard and mouse.

For an OCS machine with the accurate 68000, choose **Settings → Streaming →
Sunshine** and start or restart the Amiga. Select **?** for buffer and video
options. The saved profile applies to local launches too. Choose **Off** to
return to local playback settings. The measurement launcher's explicit
environment variables override the saved profile for that run.

For a source build, publish to a fresh directory from the repository root.

```powershell
dotnet publish CopperScreen/CopperScreen.csproj -c Release -r win-x64 --self-contained true -p:PublishTrimmed=false -p:CopperScreenIncludeMiniRom=false -o desktop
```

## Prepare automated trials

For a single PC use the [headless loopback runner](LOOPBACK.md).
The following instructions cover independent Moonlight Qt measurements.

Use **two dedicated Windows x64 desktops** on a trusted LAN. Running the
controller and desktop capture on the host itself can feed the stream back
into itself. Testing uses ordinary Windows audio buffering (10 slots) and
presentation by default. Phase 8 also supports four audio slots via the
[optional Sunshine policy](LOOPBACK.md#phase-8-audio-and-recorder).
Phase 10 adds a [three-slot option](LOOPBACK.md#phase-10-audio-delay-and-clock-stability).
Phase 11 adds [two-slot audio](LOOPBACK.md#phase-11-ntsc-pacing-and-two-field-audio).
Phase 12 adds [latest completed frame presentation](LOOPBACK.md#phase-12-ntsc-input-and-pacing)
with two or three slots. Use the same policy on host and client.
Phase 13 offers [animation callback pacing](LOOPBACK.md#phase-13-ntsc-presentation-pacing)
for the NTSC 60 fps two-field host. The decoded video queue applies only
to the headless loopback client.
The Linux output switches are unavailable on Windows.

* Use one unlocked display per PC with matching resolution, at least the
  requested refresh rate and no HDR. Keep the guest centered, unobstructed
  and large enough for the 16 marker bands. Center the host pointer over the
  guest and the client pointer over Moonlight. Close dialogs, competing
  controllers, remote sessions and other Moonlight instances. Leave the rig
  alone while the runner sends real input.
* Use 48 kHz stereo on the client's default playback endpoint. Disable
  enhancements, spatial audio, notifications and other audio sources.
  **Loopback records all playback on that endpoint.** Video captures the
  center 32 pixels across the full display height. Keep results private.
* Use a dedicated test profile with the default mouse and joystick mapping.
  Keep a licensed Kickstart 1.3 ROM on the host only. Give Sunshine's desktop
  user read access to the kit and ROM and write access to an empty status
  directory. Give the client read-only access to just that directory, for
  example through a private SMB share. No clock synchronization is required.
* Install native [Moonlight Qt with the stream CLI](https://github.com/moonlight-stream/moonlight-qt/blob/master/app/cli/commandlineparser.cpp)
  on the client and pair it first. Use an idle Sunshine host. The scripts
  neither configure credentials nor change display settings.

On both PCs run these PowerShell commands from the kit or checkout root.
Use 64-bit CPython 3.12 or newer with pythonw available.

```powershell
$tools = "packaging\wolf\measure"
py -3 -m venv .venv-sunshine
$python = ".\.venv-sunshine\Scripts\python.exe"
& $python -m pip install --only-binary=:all: -r "$tools\windows-requirements.txt"
```

On the host, edit the paths below. The kit includes `reference\stream.adf`.
From source, create the reference directory and run
`& $python "$tools\probe.py" reference\stream.adf` first.

```powershell
& $python "$tools\sunshine.py" apps --exe desktop\CopperScreen.exe `
  --rom D:\Media\Kickstart_1.3.rom --disk reference\stream.adf `
  --status D:\ProbeStatus\session.json --out sunshine-apps.json
```

The generated JSON is a private fragment containing absolute paths. Back
up Sunshine's apps.json. With Sunshine stopped, merge the new entries into
its existing apps array once, omitting CopperScreen if already added. Keep
the other entries and environment settings. Restart Sunshine and refresh
Moonlight. Regenerate entries after moving the kit or virtual environment.
The two probe entries launch a supervisor which checks the generated disk
and [Sunshine launch variables](https://github.com/LizardByte/Sunshine/blob/master/src/process.cpp),
boots the selected A500 preset, and writes session evidence. Use the ordinary
CopperScreen entry for play.

## Run on the client

Start with a short smoke test on a 60 Hz pair.

```powershell
$common = @("run", "--host", "gaming-host", "--moonlight", "C:\Program Files\Moonlight Game Streaming\Moonlight.exe",
            "--status", "\\gaming-host\ProbeStatus\session.json", "--fps", "50", "60")
& $python "$tools\sunshine.py" @common --repeat 1 --warmup 5 --seconds 15 --presses 5 --out smoke
& $python "$tools\sunshine.py" @common --require-nvenc --out mouse-series
```

Replace the example host, share and executable paths. On a 120 Hz pair
use `--fps 50 100 60 120`. Defaults are three trials per rate, alternating
order, 30 s warmup, 300 s measurement plus two seconds on each side, 30
presses, H.264 and 20000 Kbps. Use a new output directory each time.
`--require-nvenc` requires one matching active encoder attributed to a
sunshine.exe PID by NVML at the start and end of capture. Missing driver
telemetry invalidates that check. Without the flag inspect the snapshots
in session.json before making any claim about hardware encoding.

### Gamepad latency and hotplug

Set Sunshine's gamepad type to DS4 with a working Windows virtual gamepad
backend. Verify CopperScreen recognizes the remote pad. On the client use
an existing trusted installation of ViGEmBus and the matching x64
[ViGEmClient library](https://github.com/nefarius/ViGEmClient).
ViGEmBus is retired. The runner does not install drivers. This dependency
is only for automated client controller generation.

```powershell
& $python "$tools\sunshine.py" @common --input gamepad `
  --vigem-client D:\Tools\ViGEmClient.dll --out gamepad-series
```

The runner attaches one virtual Xbox pad and checks for a single host DS4.
It uses right on the D-pad for initial port 2 assignment, verifies guest
fire and measures timed A presses. After capture it unplugs while holding
fire, requires guest neutral and host DS4 disappearance, then reconnects
and verifies another press and release without reassignment. Inspect
`gamepad.jsonl` for the sequence. A retained DS4 cannot pass hotplug.

## Interpret results

`results.json` records outcomes. `summary.csv` compares analyzed trials.
Each trial retains the Moonlight log, input events, session evidence,
FFV1/float PCM capture, frame CSV and analysis report. Video timestamps
mark completed Windows screen reads. Input starts immediately before
SendInput or ViGEm dispatch. [WASAPI packet timestamps](https://learn.microsoft.com/en-us/windows/win32/api/audioclient/nf-audioclient-iaudiocaptureclient-getbuffer)
share the same performance counter. Positive audio offset means the tone
followed the flash. These are client software measurements. Display
sampling, capture scheduling and composition affect precision. Use a
camera for physical button travel, panel scanout and speakers.

Exit 0 means complete measurements and all requested limits passed.
Choose limits in advance using `--max-field-ms`, `--max-hold-ms`,
`--max-missing`, `--max-input-ms`, `--max-av-ms`, `--max-drift`
(ms/min, at least 70 s), or `--max-release-ms` for gamepad.
Exit 1 means a failed limit or recovery. Exit 2 means invalid or missing
evidence. Review focus, stereo routing, display refresh, heartbeat and logs,
end any residual session in Moonlight, then rerun. A smoke run or a pass
without limits establishes no performance target.

Run the offline Windows controls with
`& $python -m unittest discover -s scripts/tests -p 'test_sunshine*.py' -v`.
They use synthetic signals and simulated devices. Live qualification
requires the paired rig above.
