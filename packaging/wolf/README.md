# CopperScreen on Wolf and Moonlight

This experimental recipe runs the ordinary Linux x64 desktop app in a
single Wolf session. Gamescope provides XWayland for Avalonia. Wolf supplies
the virtual display, PulseAudio sink, input devices and Moonlight encoder.
No monitor, Sunshine installation or separate desktop session is required.
See the [measurement guide](measure/README.md) for a bootable signal generator,
the PAL and NTSC run matrix, and offline analysis of client recordings.
The [automated live runner](measure/LIVE.md) drives a paired Linux Moonlight
client and compares presentation and audio settings across fresh sessions.
Its [gamepad mode](measure/LIVE.md#gamepad-latency-and-hotplug) also checks
port 2 fire, removal while held and automatic recovery on reconnect.

## Prepare the host

Use a trusted x86-64 Linux host with Docker Engine, Buildx and a Vulkan GPU.
Start with Intel or AMD graphics and VAAPI. Follow the
[Wolf quickstart](https://games-on-whales.github.io/wolf/stable/user/quickstart.html),
including its virtual device rules. Pair Moonlight, launch **Test ball** and
confirm video, audio and the selected hardware encoder before adding CopperScreen.

Wolf itself needs extensive host access, including the Docker socket. Its
documented Proxmox setup requires a privileged LXC. Prefer a dedicated host
or VM with GPU access if those permissions are unsuitable for your NAS.
The CopperScreen app container uses a private network namespace with no
external networking. Keep the Docker socket and host input directories out
of its mounts.

## Build the local image

With a source checkout, go to [Publish from source](#publish-from-source).
With the transfer archive, extract it and run this command from the
directory containing `desktop/` and `packaging/`.

```bash
docker buildx build --load --platform linux/amd64 \
  --build-context desktop="$PWD/desktop" \
  -t localhost/copperscreen-wolf:local packaging/wolf
```

Use the Docker daemon that Wolf uses. The image build starts the packaged
app under Xvfb as an unprivileged user. A Mini build also has to reach the
guest insert-disk screen. This checks desktop startup independently of the
GPU, Wolf, input and audio. Keep the image local, especially if it includes
licensed firmware.

## Add the Moonlight entry

1. Stop Wolf and back up the host copy of `/etc/wolf/cfg/config.toml`.
2. In [Wolf's v7 configuration](https://github.com/games-on-whales/wolf/blob/stable/src/moonlight-server/state/default/config.v7.toml),
   locate `[[profiles]]` with `id = "moonlight-profile-id"`. Paste
   [app.toml](app.toml) after the last app in that profile, **before** the
   next `[[profiles]]`. Preserve the existing pairing and encoder entries.
3. For a gamepad, set `controllers_override = ["PS"]` in the relevant
   paired client's existing `[paired_clients.settings]` table. For two
   controllers use `["PS", "PS"]`. This applies to all apps on that client.
   Wolf creates a virtual DualSense via `/dev/uhid` and passes its hidraw
   node to the app. CopperScreen's HidSharp provider needs that node.
   An Xbox controller exposed only through evdev won't appear in Inputs.
4. Start Wolf and refresh the Moonlight app list. Select **CopperScreen**.
   Begin at 1280×720 and 50 fps for PAL if available. Use **Alt+Enter** to
   toggle fullscreen. Close CopperScreen normally to finish the session.

With no media configured the launcher opens. In a Mini build, select
**Amiga 500** and **Start Amiga**. Otherwise supply your own ROM as below.
Wolf persists settings and saves under the session home, including
`/home/retro/.local/share/CopperScreen`. Direct Moonlight launches use the
paired client's `app_state_folder` under Wolf's state directory. Avoid
running two sessions against the same home.

## Boot a game

Stop Wolf. Replace `mounts = []` in CopperScreen's runner with a dedicated
read-only directory on the Docker host. Give the session user read access.

```toml
mounts = ["/srv/amiga:/media/amiga:ro"]
```

For automatic PAL A500 boot, add the following entries **inside the existing
runner's `env` array**, then restart Wolf. Use paths inside the container.

```toml
    "COPPERSCREEN_KICKSTART=/media/amiga/Kickstart 1.3.rom",
    "COPPERSCREEN_DISK=/media/amiga/Game.adf",
```

Omit the disk to boot Kickstart alone. Omit the Kickstart entry to boot a
compatible disk with bundled Mini. Remove both entries to use the launcher.
For an NTSC A500 with 8372A and native Kickstart, also set
`"COPPERSCREEN_STANDARD=ntsc"`. The default is `pal`. Remove this override
when returning to the launcher. Stream fps alone never changes the guest board.
Use save states for progress on read-only media. Keep private ROMs and games
outside both build contexts.

## Tune streaming latency

For a PAL or NTSC A500 with the accurate 68000, open **Settings → Streaming**,
select **Wolf**, then start or restart the Amiga. **Off** keeps the original
10-field buffer and queued video inside Wolf. Rebuild older Wolf images to
pick up the launcher that reads saved preferences by default.

To override both saved choices, uncomment either or both lines in the runner's
`env` array in [app.toml](app.toml) and restart Wolf. An omitted option uses
its default below.

```toml
    "COPPERSCREEN_WOLF_AUDIO_FIELDS=4",
    "COPPERSCREEN_WOLF_LATEST_FRAME=1",
```

- **Audio** accepts 4 through 10 guest fields. The default is 10. A smaller
  reserve shortens the amount of PCM waiting for the device. It leaves
  less time to recover from scheduling stalls. Increase it if audio breaks
  up. Startup, refill and device reopening use the same capacity.
- **Video** accepts 0 (default) or 1. With 1, the desktop keeps one pending
  picture and replaces it on successful publication. A slow viewer can miss
  intermediate pictures. A frame already in use stays intact. A running
  session still produces each guest field and its audio. Under sustained
  overload this can cost more host work than retaining an older picture.

The options leave the guest clock, device sample rate, recording and input
mapping alone. They require a working audio output for audio-driven pacing.
Other machine profiles and adaptive CPU modes retain their normal policy.
Remove both entries to use the saved desktop choices. Use the
[controlled comparisons](measure/README.md#compare-host-output-settings)
before choosing settings for a particular client.

## Verify a live session

With a game running and unpaused, find the app container in `docker ps`.
Replace `CONTAINER` below with its ID. Omit `--pad` for keyboard and mouse.

```bash
docker exec --user retro CONTAINER check-copperscreen --pad
docker logs CONTAINER
```

The check looks for the app's active stereo stream on the named session
sink and, with `--pad`, an accessible virtual DualSense. Verify actual
delivery at the client separately.

| Test | What to verify in Moonlight |
| --- | --- |
| Video | Launcher and guest display are visible. Check scrolling at 50 fps and optionally 100 fps. |
| Stereo | Play a known left/right sample or tracker channel test. Check both channels, mute and resume. |
| Keyboard | Focus the display. Test held keys and release. Num Lock switches keyboard joystick mode. |
| Mouse | Click the guest display, move and click both buttons. Press F10 to release. Check travel near the edges, since Linux lacks the Windows pointer recentering path. |
| Controller | In Inputs, centre the pad then move right to assign port 2. Check directions and fire in a game. Unplug and reconnect, then check for stuck buttons and repeat. |
| Persistence | Close normally, relaunch from the same client and check saved settings. |

If the screen stays black, inspect the app logs for the session dimensions,
Pulse connection, Vulkan adapter and XWayland startup. For a missing pad,
check Wolf's virtual device rules, the client override and Wolf logs for
hidraw creation. Record host GPU, encoder, Wolf version, client, display
refresh and any failures. A desktop smoke pass alone doesn't establish
end-to-end playback, latency or cadence.

## Publish from source

From the repository root, follow the [build prerequisites](../../README.md#build-and-run)
and stage the filesystem service. Use a fresh output directory. The following
build uses your own Kickstart at runtime. To include Mini, first stage the
[qualified bundle](../../docs/COPPERSTART_APP.md#copperstart-mini-bundle)
and set `CopperScreenIncludeMiniRom=true`.

```bash
set -e
mkdir -p artifacts/wolf
mkdir artifacts/wolf/desktop
dotnet publish CopperScreen/CopperScreen.csproj -c Release -r linux-x64 \
  --self-contained true -p:PublishTrimmed=false -p:CopperScreenIncludeMiniRom=false \
  -p:DebugType=None -p:DebugSymbols=false --artifacts-path artifacts/wolf/out \
  "-p:NuGetLockFilePath=$PWD/artifacts/wolf/runtime.packages.lock.json" \
  -o artifacts/wolf/desktop
cp LICENSE THIRD-PARTY-NOTICES.md artifacts/wolf/desktop/
docker buildx build --load --platform linux/amd64 \
  --build-context desktop="$PWD/artifacts/wolf/desktop" \
  -t localhost/copperscreen-wolf:local packaging/wolf
```

Continue at [Add the Moonlight entry](#add-the-moonlight-entry).
