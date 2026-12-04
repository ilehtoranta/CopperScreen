# Fraxion Highway 1930 WHDLoad replay

## Inputs and preparation

The supplied `Fraxion_Highway1930.lha` is the 20,383-byte **installer**,
not an installed demo. It contains the slave, installer, documentation and
slave source, but no demo data. The [maintainer's page](https://www.whdload.de/demos/Fraxion_Highway1930.html)
links the original executable and documents the ending scroller and quit keys.
The executable was obtained from the
[amigascne mirror](https://ftpmirror2.infania.net/amigascne/Groups/F/Fraxion/Fraxion-Highway1930).
No ROM, Workbench, loader or demo bytes are committed.

The install script selects the 143,496-byte `Fraxion-Highway1930`, copies it
as `Highway1930`, then runs `xfdDecrunch`. Omitting that last step reproduces
WHDLoad's "data/disk-files are damaged or it is an unsupported version"
message in CopperScreen. This is incomplete installation, not an engine
defect. The original executable has a DefJam Cruncher 3.2 Pro wrapper that
this slave's `resload_LoadFileDecrunch` path does not remove automatically.

The [XFD package](https://aminet.net/package/util/pack/xfdmaster) was extracted
locally. Its `C/xfdDecrunch`, `Libs/xfdmaster.library` and external `Libs/xfd`
decoders were installed in a writable native Workbench staging volume.
`C:xfdDecrunch SYS:Highway1930` ran inside CopperScreen with native Kickstart
3.1. It reported a 466,944-byte relocated image at `$D000`, entry `$2E000`.
That output was placed beside the unchanged `Highway1930.slave`.
The slave subsequently accepted its built-in `$0DBE` CRC check.

| Input | SHA-256 |
| --- | --- |
| Supplied installer | `F2721C03DF00115B054C3257E244AFC8DF934B9BA2DE029AC4A8F4F24CF21D65` |
| Original 143,496-byte executable | `894C81C7BC807F29741B8DB73068ACE605BE4BBC6F929DA581C33E2906999C94` |
| XFD archive | `4147A2B29A7D007AB5B5A5F855C2A8095C6A9D9CADCB4F238D86CD8CA1424D62` |
| Installed 466,944-byte data | `7D9B1A49601B53EFD2EE9EB4EF9802955C192D6CFCD60EB434F6AF9CA9A4E6D6` |
| Slave 1.00, 864 bytes | `7C69B2FE0D27BD4DD74013AC215EFD8A362C8DE3E8327B387F4DF76F0B4C0AD7` |
| Native A500 Kickstart 3.1 | `8C8A0CF04F91B88EAF0C4F1126041987067E2286A8EE590BDBAE447A8000C5EE` |
| Workbench 3.1 system ADF | `A8F167BAD2897E8C7F2CFE73DE7A9F8DAD10C7A5B1F78CA17F818AB17278B985` |
| WHDLoad 20.1 build 7190 executable | `E904DBE9494F85475FEDF926B53EE8597DCDF581209F00122D7BAF7B7DF4CD8E` |

## Machine and replay

The frozen source reference is `ca26c4c4c4fff4cda1ca4606524020c7efff2c77`,
with Copper68k `1.5.20+90c4c2ab875a5d885ac437ed12ec3506749f04c9`.
An isolated clean worktree excludes the main checkout's pre-existing
uncommitted CPU, chipset, storage and host changes.

The fixture uses the existing desktop WHDLoad preparation code: native
Workbench extraction, SetPatch, 16 KiB stack, a writable system volume,
read-only game files and a separate writable save volume. The machine is PAL,
68010 interpreter, ECS 8375 2 MiB Agnus with OCS 8362 Denise, 2 MiB Chip RAM,
no Slow RAM and 8 MiB Fast RAM. The startup command is:

```text
SYS:C/WHDLoad >SYS:whdload-output.txt SplashDelay=0 Slave="Highway1930.slave" SavePath=SAVE0: SaveDir=Game Preload NoNetwork NoReq NoWriteCache QuitKey=88
```

After WHDLoad returns, the native startup sequence writes `failed.txt` on
`If WARN`, or `returned.txt` on success, then runs `LoadWB` and `EndCLI`.
Use a fresh system copy without either marker before each replay.

With `system`, `game` and `saves` pointing to these prepared directories:

```powershell
dotnet $Runner --rom $Kickstart31 `
  --host-dir-rw DH0 WHDSystem $System --host-dir-boot-priority DH0 0 `
  --host-dir GAME0 WHDGame $Game --host-dir-rw SAVE0 WHDSaves $Saves `
  --cpu 68010 --agnus 8375-318069-10 --denise 8362 `
  --chip-ram-kib 2048 --slow-ram-kib 0 --fast-ram-kib 8192 `
  --frames 12000 --input-script scripts/probes/WhdLoad/highway1930-quit.json `
  --boot-probe artifacts/highway1930-replay --boot-probe-interval 500 `
  --boot-probe-extended
```

The script presses F9 at input frame 11,000 and releases it six fields later.
The launcher overrides the slave's default F10 with `QuitKey=88` (F9).

## Observations

CopperScreen progresses through the opening names, the highway panorama,
car and buildings, then the ending starfield, flying car and vertical
scroller. Sampled fields 1,000 through 10,500 contain nonzero PCM.

The 12,000-field replay completes with `unsupported=none`. F9 returns
successfully: `returned.txt` contains `returned`, `failed.txt` is absent,
and `whdload-output.txt` is empty. The field-12,000 capture shows Workbench.
No emulator correction was required. The installation finding above is
retained so that the installer-only archive is not mistaken for a runnable
preinstalled game.

| Checkpoint | Observed state |
| --- | --- |
| 2,000 | Opening `Big RED` name |
| 3,000 | Highway panorama, Fraxion logo and castle |
| 3,500–6,500 | Car, scrolling scenery/buildings and text |
| 7,500–10,500 | Ending starfield, flying car and scroller |
| 11,000 / 11,006 input frames | F9 press / release |
| 12,000 | Workbench after successful WHDLoad return |

WinUAE 6.0.3 used the same ROM, installed game and native Workbench files,
68010, ECS Agnus/OCS Denise, matching memory, and CPU, memory and blitter
cycle-exact settings. Its host-directory boot path differs from CopperScreen's.
The reference ran through field 10,500 and shows the same scene progression.
This is a visual comparison of sampled scenes, not an assertion that whole
frames or transition times match.

One static logo region matches exactly: CopperScreen field 3,500 rectangle
`[396,64,760,95)` against WinUAE's field-3,500 capture rectangle
`[196,72,560,134)`, reduced from 62 to 31 rows by nearest-neighbor sampling.
All 11,284 RGB pixels agree. This checks only that region; animated scenery,
sprites and text have not been established as pixel-exact.

The production Release solution build and all four
`WhdLoadLaunchTests` pass. The isolated build uses the existing local NuGet
cache (`-p:RestorePackagesPath=C:/Users/ilkle/.nuget/packages`) because the
private development filesystem package is unavailable from NuGet.org alone.
No dependency pin changed.

Local logs, selected captures, input hashes, XFD output and the return marker
are retained under `artifacts/fraxion-highway/evidence`. Generated systems,
duplicate inputs, build outputs and intermediate full-memory snapshots can
be removed after checking these observations. The original user-supplied
installer remains at its supplied path.

The capture-inclusive runner rate is not a throughput acceptance result.
Continuous audio fidelity, hardware timing parity, other machine profiles,
and the ending's left-mouse quit path are outside this replay.
