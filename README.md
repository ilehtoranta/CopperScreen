# CopperScreen

CopperScreen is an Amiga emulator with an Avalonia desktop interface,
a lightweight emulation engine, a disk-image library and a headless runner.

For the **development build**, see [Games, saves and inspection](PLAYING.md)
and [Build and run](#build-and-run). The downloads below are the earlier release.

## Download CopperScreen 1.2.2

Download the package for your platform. Each includes CopperStart Mini.
[Release notes](https://github.com/ilehtoranta/CopperScreen/releases/tag/v1.2.2) · [SHA-256 checksums](https://github.com/ilehtoranta/CopperScreen/releases/download/v1.2.2/SHA256SUMS.txt)

| Platform | Download |
| --- | --- |
| Windows x64 | [ZIP](https://github.com/ilehtoranta/CopperScreen/releases/download/v1.2.2/CopperScreen-1.2.2-win-x64.zip) |
| macOS Apple Silicon | [Arm64 archive](https://github.com/ilehtoranta/CopperScreen/releases/download/v1.2.2/CopperScreen-1.2.2-osx-arm64.tar.gz) |
| macOS Intel | [x64 archive](https://github.com/ilehtoranta/CopperScreen/releases/download/v1.2.2/CopperScreen-1.2.2-osx-x64.tar.gz) |
| Linux x64 | [x64 archive](https://github.com/ilehtoranta/CopperScreen/releases/download/v1.2.2/CopperScreen-1.2.2-linux-x64.tar.gz) |
| Linux Arm64 | [Arm64 archive](https://github.com/ilehtoranta/CopperScreen/releases/download/v1.2.2/CopperScreen-1.2.2-linux-arm64.tar.gz) |

## Getting started with 1.2.2

1. Extract the download for your platform and open CopperScreen.
2. Choose **Amiga 500**, **Amiga 500+**, or **Amiga 1200**.
3. Select **Start Amiga**. The bundled CopperStart Mini ROM starts by default and prompts for a bootable floppy image if DF0 is empty.

To run Workbench or attach an HDF, use **Choose ROM…** to select an original Kickstart ROM. Use **Use built-in ROM** to switch back to CopperStart Mini.

CopperScreen saves settings per model and ROM. Input, display, volume, and floppy changes apply live. Select **Restart Amiga** to apply pending hardware changes. See the [onboarding guide](docs/ONBOARDING.md) and [ROM and HDF setup](docs/COPPERSTART_APP.md).

## Development build

- **Game launcher.** [Drop media, review disk order, scan ROMs and import UAE configurations](PLAYING.md#start-a-game). Reopen a game with its own machine and controller assignments.
- **PAL Amiga 500, 500+, 600, 600HD and 1200.** Includes OCS, ECS, and AGA profiles, configurable Chip and Fast RAM, and an optional A501 RTC. [Machine configurations](CopperMod.Amiga.Lightweight/README.md)
- **A600HD.** Start the [A600 with a writable IDE disk](PLAYING.md#a600-and-a600hd) using native Kickstart. The PCMCIA slot is empty.
- **PAL and NTSC CD32.** Play discs, assign [all seven pad buttons](PLAYING.md#controls) and optionally fit the [FMV cartridge](CopperMod.Amiga.Lightweight/CD32.md).
- **CPU upgrades.** Includes an optional 68040 JIT. The 68060 boots on a PAL A1200 with CopperStart Mini or native Kickstart 3.1. [CPU checks](scripts/qualification/README.md#states-and-storage)
- **Floppy drives.** Connect up to four DD or HD drives. Open ADF, ADZ, DMS, extended ADF, IPF, and SCP images, including supported images inside ZIP archives. [Save and export](PLAYING.md#what-happens-to-disk-changes)
- **Hard disks and shared folders.** Attach raw HDFs and WinUAE VHDs, and share host folders with native Kickstart. Browse, copy, and inspect files in Disk Image Manager. [Storage](docs/HARDDISK_SETUP.md) · [Disk Image Manager](docs/DISK_IMAGE_MANAGER.md)
- **WHDLoad launcher.** Open an installed `.slave` or preinstalled `.lha` from the launcher using your own Kickstart, Workbench and WHDLoad files. [WHDLoad setup](docs/ONBOARDING.md#whdload-games)
- **Save states.** [Save and resume](PLAYING.md#save-and-resume) with quick keys and thumbnail slots. After loading, changes to restored disks stay private to that session.
- **Capture.** Save a native PNG or record synchronized pictures and sound. See [the controls](PLAYING.md).
- **Debugger.** [Inspect the CPU and chipset](PLAYING.md#debug-the-running-machine), step through code and compare the executed Copper trace with the list in memory.

See the [qualification record](scripts/qualification/README.md) for the machines, ROMs and scenes exercised in this build. The [replay record](scripts/qualification/REPLAYS.md) includes the observed limits.

## Build and run

Use the .NET 10 SDK and PowerShell 7.3 or later. This development checkout uses
the [standalone Copper68k](https://github.com/ilehtoranta/Copper68k) candidate
`1.5.36-dev.6` for instruction inspection and save states. The package is
unpublished. On a fresh machine, obtain the matching candidate or run
`./scripts/pack-development.ps1 -OutputDirectory <new-directory>` in the
Copper68k source checkout with the checkpoint and debugger changes using SDK
11.0.100. Keep the CPU source and builds separate from CopperScreen.
Clean CI workers also need that exact package staged before restore.

Stage both development packages once. The scripts verify the hashes before
adding packages to the local feeds under `artifacts/`. For an offline copy of
the filesystem package, pass its path to `stage-filesystem-service.ps1 -PackagePath`.

```powershell
./scripts/prepare-cpu-service.ps1 -PackagePath "path/to/Copper68k.1.5.36-dev.6.nupkg"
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
- [Copper68k standalone CPU emulation library](https://github.com/ilehtoranta/Copper68k) uses the pinned development package `1.5.36-dev.6`.

## License

See the [MIT license](LICENSE) and [dependency notices](THIRD-PARTY-NOTICES.md).
