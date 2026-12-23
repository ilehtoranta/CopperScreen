# CopperScreen

CopperScreen is an Amiga emulator with an Avalonia desktop interface,
a lightweight emulation engine, a disk-image library and a headless runner.

For release features and controls, see the [1.3.0 playing guide](https://github.com/ilehtoranta/CopperScreen/blob/v1.3.0/PLAYING.md).
To build from the current source, see [Build and run](#build-and-run).

## Download CopperScreen 1.3.1

The GitHub packages include CopperStart Mini for booting compatible floppy images.
[Release notes](https://github.com/ilehtoranta/CopperScreen/releases/tag/v1.3.1) · [SHA-256 checksums](https://github.com/ilehtoranta/CopperScreen/releases/download/v1.3.1/SHA256SUMS.txt)

| Platform | Download |
| --- | --- |
| Windows x64 | [ZIP](https://github.com/ilehtoranta/CopperScreen/releases/download/v1.3.1/CopperScreen-1.3.1-win-x64.zip) |
| macOS Apple Silicon | [Arm64 archive](https://github.com/ilehtoranta/CopperScreen/releases/download/v1.3.1/CopperScreen-1.3.1-osx-arm64.tar.gz) |
| macOS Intel | [x64 archive](https://github.com/ilehtoranta/CopperScreen/releases/download/v1.3.1/CopperScreen-1.3.1-osx-x64.tar.gz) |
| Linux x64 | [x64 archive](https://github.com/ilehtoranta/CopperScreen/releases/download/v1.3.1/CopperScreen-1.3.1-linux-x64.tar.gz) |
| Linux Arm64 | [Arm64 archive](https://github.com/ilehtoranta/CopperScreen/releases/download/v1.3.1/CopperScreen-1.3.1-linux-arm64.tar.gz) |

CopperStart Full is included in the separate [paid Windows edition on itch.io](https://copperworx.itch.io/copperscreen).

## Getting started with 1.3.1

1. Extract the download for your platform and open CopperScreen.
2. Choose **Amiga 500**, **Amiga 500+**, or **Amiga 1200**.
3. Select **Start Amiga**. The bundled CopperStart Mini ROM starts by default and prompts for a bootable floppy image if DF0 is empty.

To run Workbench or attach an HDF, use **Choose ROM…** to select an original Kickstart ROM. Use **Use built-in ROM** to switch back to CopperStart Mini.

CopperScreen saves settings per model and ROM. Input, display, volume, and floppy changes apply live. Select **Restart Amiga** to apply pending hardware changes. See the [onboarding guide](https://github.com/ilehtoranta/CopperScreen/blob/v1.3.0/docs/ONBOARDING.md) and [ROM and HDF setup](https://github.com/ilehtoranta/CopperScreen/blob/v1.3.0/docs/COPPERSTART_APP.md).

See [Compatibility investigations](COMPATIBILITY.md) for tested configurations and workarounds for specific games, demos, and applications.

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

Use the .NET 10 SDK and PowerShell 7.3 or later. NuGet restores the pinned
[Copper68k 1.5.37](https://www.nuget.org/packages/Copper68k/1.5.37) package
for CPU emulation, instruction inspection and save states.

CopperPlay is a standalone .NET 8 library. This branch pins the unpublished
`CopperPlay.0.1.0-dev.1.nupkg` built from CopperPlay commit `3c33279`.
For a new checkout, stage the original package from the offline build before
restore. Use the same archive so locked restores verify the same content hash.

```powershell
$package = 'path/to/CopperPlay.0.1.0-dev.1.nupkg'
if ((Get-FileHash -LiteralPath $package -Algorithm SHA256).Hash -ne
    'C278D9A308B9E8CFF635DD6FDF54D7EB4841D499B5358455D1DC7C4E0E9DF3A7') {
    throw 'Unexpected CopperPlay archive'
}
New-Item -ItemType Directory -Force artifacts/copperplay-feed | Out-Null
Copy-Item -LiteralPath $package -Destination artifacts/copperplay-feed
```

Stage the filesystem service once. The script verifies its hash before
adding it to the local feed. For an offline copy, pass the package path
with `-PackagePath`.

```powershell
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
- [Copper68k standalone CPU emulation library](https://github.com/ilehtoranta/Copper68k) uses the pinned package `1.5.37`.

## License

See the [MIT license](LICENSE) and [dependency notices](THIRD-PARTY-NOTICES.md).
