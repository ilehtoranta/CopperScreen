# CopperScreen

CopperScreen is an open-source Amiga emulator for Windows, Linux and macOS.
It includes a Kickstart-compatible replacement ROM, CopperStart Mini, so you can
boot compatible Amiga floppy games and demos without a separate original Kickstart ROM.
Developed in C# with an Avalonia desktop interface, it combines a lightweight
emulation engine, a game library, disk-image tools, a 68k debugger and a headless
runner for repeatable tests. The focus is accurate hardware behaviour, compatibility
and practical tools for playing, recording and developing Amiga software.

Ordinary emulation, manual longplay recording and debugging work offline without
an API key. CopperPlay's AI assistance is optional and experimental.

[Play Amiga floppy games without an original Kickstart ROM](https://ilehtoranta.github.io/CopperScreen/amiga-games-without-kickstart.html) ·
[Playing guide](PLAYING.md) · [Getting started](docs/ONBOARDING.md) ·
[Longplay guide](docs/AI_LONGPLAY.md) · [Build and run](#build-and-run)

## Download CopperScreen 1.4.0

The self-contained GitHub packages include the .NET runtime and CopperStart Mini for booting compatible floppy images. Extract the entire archive before launching. The Windows executable is unsigned; macOS apps are not Developer ID signed or notarized.
[Release notes](https://github.com/ilehtoranta/CopperScreen/releases/tag/v1.4.0) · [SHA-256 checksums](https://github.com/ilehtoranta/CopperScreen/releases/download/v1.4.0/SHA256SUMS.txt)

| Platform | Download |
| --- | --- |
| Windows x64 | [ZIP](https://github.com/ilehtoranta/CopperScreen/releases/download/v1.4.0/CopperScreen-1.4.0-win-x64.zip) |
| macOS Apple Silicon | [Arm64 archive](https://github.com/ilehtoranta/CopperScreen/releases/download/v1.4.0/CopperScreen-1.4.0-osx-arm64.tar.gz) |
| macOS Intel | [x64 archive](https://github.com/ilehtoranta/CopperScreen/releases/download/v1.4.0/CopperScreen-1.4.0-osx-x64.tar.gz) |
| Linux x64 | [x64 archive](https://github.com/ilehtoranta/CopperScreen/releases/download/v1.4.0/CopperScreen-1.4.0-linux-x64.tar.gz) |
| Linux Arm64 | [Arm64 archive](https://github.com/ilehtoranta/CopperScreen/releases/download/v1.4.0/CopperScreen-1.4.0-linux-arm64.tar.gz) |

CopperStart Mini is a compact, compatible replacement ROM, not a complete Kickstart or Workbench replacement. Original Kickstart ROMs and commercial games are not included. See the [CopperStart Mini compatibility table](https://ilehtoranta.github.io/CopperScreen/copperstart-mini.html#compatibility). In the 22 December development-ROM survey, Lemmings, Lotus Turbo Challenge 2, Alien Breed, Major Motion and Super Cars II reached gameplay; Desert Dream and 9 Fingers showed demo effects. These are boot and early-play observations for the recorded configurations, not full-game or release-specific guarantees.

## Getting started with 1.4.0

1. Extract the download for your platform and open CopperScreen.
2. Choose **Amiga 500**, **Amiga 500+**, or **Amiga 1200**.
3. Select **Start Amiga**. The bundled CopperStart Mini ROM starts by default and prompts for a bootable floppy image if DF0 is empty.

To run Workbench or attach an HDF, use **Choose ROM…** to select an original Kickstart ROM. Use **Use built-in ROM** to switch back to CopperStart Mini.

CopperScreen saves settings per model and ROM. Input, display, volume, and floppy changes apply live. Select **Restart Amiga** to apply pending hardware changes. See the [onboarding guide](docs/ONBOARDING.md) and [ROM and HDF setup](docs/COPPERSTART_APP.md).

See [Compatibility investigations](COMPATIBILITY.md) for tested configurations and workarounds for specific games, demos, and applications.

## Features

- **Game launcher.** [Drop media, review disk order, scan ROMs and import UAE configurations](PLAYING.md#start-a-game). Reopen a game with its own machine and controller assignments.
- **PAL Amiga 500, 500+, 600, 600HD and 1200.** Includes OCS, ECS, and AGA profiles, configurable Chip and Fast RAM, and an optional A501 RTC. [Machine configurations](CopperMod.Amiga.Lightweight/README.md)
- **A600HD.** Start the [A600 with a writable IDE disk](PLAYING.md#a600-and-a600hd) using native Kickstart. The PCMCIA slot is empty.
- **PAL and NTSC CD32.** Play discs, assign [all seven pad buttons](PLAYING.md#controls) and optionally fit the [FMV cartridge](CopperMod.Amiga.Lightweight/CD32.md).
- **CPU upgrades.** Includes an optional 68040 JIT. The 68060 boots on a PAL A1200 with CopperStart Mini or native Kickstart 3.1. [CPU checks](scripts/qualification/README.md#states-and-storage)
- **Floppy drives.** Connect up to four DD or HD drives. Open ADF, ADZ, DMS, extended ADF, IPF, and SCP images, including supported images inside ZIP archives. [Save and export](PLAYING.md#what-happens-to-disk-changes)
- **Hard disks and shared folders.** Attach raw HDFs and WinUAE VHDs, and share host folders with native Kickstart. Browse, copy, and inspect files in Disk Image Manager. [Storage](docs/HARDDISK_SETUP.md) · [Disk Image Manager](docs/DISK_IMAGE_MANAGER.md)
- **WHDLoad launcher.** Open an installed `.slave` or preinstalled `.lha` from the launcher using your own Kickstart, Workbench and WHDLoad files. [WHDLoad setup](docs/ONBOARDING.md#whdload-games)
- **Save states.** [Save and resume](PLAYING.md#save-and-resume) with quick keys and thumbnail slots. After loading, changes to restored disks stay private to that session.
- **Capture and longplay.** Save a native PNG or record synchronized video and audio. Open **Help > Longplay** to record a game in a private machine, save and resume a checkpoint, and export a locally verified replay as video or a control guide. [Longplay guide](docs/AI_LONGPLAY.md)
- **Optional CopperPlay.** Configure your own OpenAI API key to use startup analysis, game hints, guide search and debugger explanations. Explore assisted or autonomous gameplay with local learning, checkpoints, and estimated usage limits. AI requests send selected game pictures and context; API charges may apply. Autonomous play remains experimental and game completion is not guaranteed. [Learning and privacy](docs/COPPERPLAY_MEMORY.md)
- **Low-latency play.** Experimental one- or two-field run-ahead previews the current input on supported fixed-speed OCS 68000 configurations with write-protected floppies. It is off by default; audio, recording and save states stay with the live machine. [Run-ahead and latency](docs/ONBOARDING.md#everyday-controls-and-storage)
- **Streaming.** Experimental Sunshine (Windows) and Wolf (Linux) profiles for use with Moonlight; disabled by default. [Windows](packaging/wolf/measure/WINDOWS.md) · [Linux](packaging/wolf/README.md)
- **Debugger.** [Inspect the CPU and chipset](PLAYING.md#debug-the-running-machine), step through code and compare the executed Copper trace with the list in memory.

Desktop startup and CopperStart Mini boot have been checked on all five release platforms. Emulation compatibility varies with title, machine and ROM; see the [qualification record](scripts/qualification/README.md) for the machines, ROMs and scenes exercised. The [replay record](scripts/qualification/REPLAYS.md) includes the observed limits.

## Build and run

Use the .NET 10 SDK and PowerShell 7.3 or later. NuGet restores the pinned
[Copper68k 1.5.37](https://www.nuget.org/packages/Copper68k/1.5.37) package
for CPU emulation, instruction inspection and save states.

CopperScreen uses [CopperPlay](https://github.com/ilehtoranta/CopperPlay) 0.6.1-luna.5
for game-independent planning and control learning. The package version is
pinned in Directory.Build.props and verified by the NuGet lock files.
New Direct sessions default to scoped recall, saved lessons, objective progress
graphs and adaptive strategy advice. Practice enables automatic control sequence review.
See [learning memory](docs/COPPERPLAY_MEMORY.md) for privacy and replay details.
This branch also includes the GPT-6 Luna feedback driver for Rainbow Islands
and Lotus 2. See [Autonomous play](docs/AI_LONGPLAY.md#autonomous-play) for
the desktop controls, compatible editions and privacy details.

Stage the two dependencies once before a locked restore. The scripts verify
the package hashes before copying them into the local feeds. For CopperPlay,
use PowerShell 7 and an authenticated GitHub CLI to retrieve the
[validation package](https://github.com/ilehtoranta/CopperPlay/actions/runs/51969193145)
from commit `e157c248`. This is an unreleased development build. Keep the
exact `CopperPlay.0.6.1-luna.5.nupkg` from `artifacts/copperplay-feed`
for offline builds and after the Actions artifact expires on March 26, 2027.
Both scripts accept a saved package with `-PackagePath`.

```powershell
./scripts/stage-copperplay.ps1
./scripts/stage-filesystem-service.ps1
```

Restore the locked dependencies, build and open the launcher.

```powershell
dotnet restore CopperScreen.slnx --locked-mode
dotnet build CopperScreen.slnx -c Release --no-restore
dotnet run --project CopperScreen -c Release --no-build
```

To launch with your own Kickstart 1.3 ROM and floppy image, pass their paths.

```powershell
dotnet run --project CopperScreen -c Release --no-build -- --kickstart "path/to/Kickstart_13.rom" "path/to/disk.adf"
```

- [Launcher setup and everyday controls](docs/ONBOARDING.md)
- [CopperStart Mini and CopperOS build options](docs/COPPERSTART_APP.md)
- [Filesystem-service package and offline staging](docs/DISK_IMAGE_MANAGER.md#development-package)
- [Hard disks](docs/HARDDISK_SETUP.md) and [shared folders during restore](PLAYING.md#what-happens-to-disk-changes)
- [Machine, CPU and memory options](CopperMod.Amiga.Lightweight/README.md)
- [Test Sunshine locally with headless Moonlight on one Windows PC](packaging/wolf/measure/LOOPBACK.md)
- [Compare Sunshine audio reserves and measure clock drift](packaging/wolf/measure/LOOPBACK.md#phase-8-audio-and-recorder)
- [Test PAL pacing and recover interrupted five-minute streams](packaging/wolf/measure/LOOPBACK.md#phase-9-pal-pacing-and-focus)
- [Measure five-minute PAL and NTSC audio delay and clock stability](packaging/wolf/measure/LOOPBACK.md#phase-10-audio-delay-and-clock-stability)
- [Test NTSC pacing and two-field Sunshine audio](packaging/wolf/measure/LOOPBACK.md#phase-11-ntsc-pacing-and-two-field-audio)
- [Compare ten-minute NTSC input and pacing trials](packaging/wolf/measure/LOOPBACK.md#phase-12-ntsc-input-and-pacing)
- [Test NTSC presentation pacing with two-field audio](packaging/wolf/measure/LOOPBACK.md#phase-13-ntsc-presentation-pacing)
- [Measure parallel run-ahead allocation and recovery](tools/RunAheadProbe/ECONOMY.md) and [review the CopperPlay integration audit](tools/RunAheadProbe/README.md)
- [Benchmark parallel run-ahead through Sunshine and headless Moonlight](packaging/wolf/measure/PHASE20.md)
- [Measure button prediction readiness on alternating workers](packaging/wolf/measure/PHASE21.md)
- [Compare PAL run-ahead latency and pacing on a 60 Hz desktop](packaging/wolf/measure/PHASE22.md)
- [Test PAL audio refill and input latency with queued presentation](packaging/wolf/measure/PHASE23.md)
- [Measure PAL decoder burst recovery on the queued stream](packaging/wolf/measure/PHASE24.md)
- [Compare guarded PAL audio refill and presentation with Phase 24](packaging/wolf/measure/PHASE25.md)
- [Stream and test native Windows CopperScreen with Sunshine and Moonlight (experimental)](packaging/wolf/measure/WINDOWS.md)
- [Stream the Linux desktop app to Moonlight with Wolf (experimental)](packaging/wolf/README.md)
- [Measure streamed field pacing, button latency and A/V sync](packaging/wolf/measure/README.md)
- [Automate live Wolf and Moonlight trials](packaging/wolf/measure/LIVE.md)
- [Test gamepad latency and recovery after unplugging with fire held](packaging/wolf/measure/LIVE.md#gamepad-latency-and-hotplug)

## Tests and headless execution

After building the solution in Release, run the host and disk tests. Engine diagnostics build separately under `artifacts/diagnostic-tests`.

```powershell
dotnet test CopperScreen.Desktop.Tests/CopperScreen.Desktop.Tests.csproj -c Release --no-build --no-restore
dotnet test CopperScreen.Lightweight.Tests/CopperScreen.Lightweight.Tests.csproj -c Release --no-build --no-restore
dotnet test CopperDisk.Tests/CopperDisk.Tests.csproj -c Release --no-build --no-restore
dotnet test CopperMod.Amiga.Lightweight.Tests/CopperMod.Amiga.Lightweight.Tests.csproj -c Release --artifacts-path artifacts/diagnostic-tests
```

Run a 10-frame synthetic smoke test without supplying a ROM or disk image.

```powershell
dotnet run --project CopperMod.Amiga.Lightweight.Runner -c Release --no-build --no-restore -- --synthetic-rom-loop --frames 10
```

- [Native validation setup](scripts/qualification/README.md#local-replays) and [startup checks](scripts/qualification/REPLAYS.md#check-startup)
- [Release execution cost and measurement limits](scripts/qualification/README.md#release-execution-cost)
- [Engine and hardware support](CopperMod.Amiga.Lightweight/README.md)

## Windows package

Stage the qualified CopperStart Mini ROM and license, then create a local Windows x64 ZIP. [CopperStart Mini staging guide](docs/COPPERSTART_APP.md#copperstart-mini-bundle)

```powershell
./scripts/package.ps1
```

Store packages have their own [MSIX build](scripts/package-msix.ps1) and
[installed validation](scripts/test-msix-installed.ps1).

## Components

- [CopperScreen desktop app](docs/ONBOARDING.md)
- [Lightweight Amiga engine](CopperMod.Amiga.Lightweight/README.md)
- [CopperDisk image library](CopperDisk/README.md)
- [Headless runner](CopperMod.Amiga.Lightweight.Runner/) and [validation workloads](scripts/qualification/README.md)
- [Copper68k standalone CPU emulation library](https://github.com/ilehtoranta/Copper68k) uses the pinned package `1.5.37`.

## License

See the [MIT license](LICENSE) and [dependency notices](THIRD-PARTY-NOTICES.md).
