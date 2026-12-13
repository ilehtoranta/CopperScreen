# Games, saves and inspection

These instructions cover the development build. See the [build steps](README.md#build-and-run)
and [qualification record](scripts/qualification/README.md) for the tested versions.
The release downloads on the front page predate these changes.

## Start a game

1. While the emulator is stopped, choose **Scan ROM folder…**. Select the directory containing your own ROMs. The index handles supported ZIP entries and encrypted images. Keep the matching `rom.key` with encrypted firmware. Read any scan warnings and rescan after moving files.
2. Drop the game on the launcher or choose **Open game or setup…**. A drop on a **drive** selects a disk for that drive. A running floppy session keeps running when you change disks.
3. For floppies, choose the machine and ROM. Review the disk list, use **Move up** or **Move down** to set the boot order, then choose the number of drives. Choose **DF0 only** for games that expect disk changes on a single drive. Use **Previous** and **Next** during play. For a game that uses AmigaOS services, choose a compatible original Kickstart.
4. For CDs, select the CUE file for a multitrack disc. Keep all referenced BIN and audio files beside it in their original relative locations. A single ISO works for data-only discs. For WHDLoad, open an installed `.slave` or preinstalled `.lha`, then choose the slave if asked. An installer archive can still lack the game data. See [WHDLoad setup](docs/ONBOARDING.md#whdload-games) for the loader, Workbench, firmware and save locations.
5. After a successful start, use **Play again** to reopen the game with its settings. **Review game…** reopens the choices. Choose a missing floppy and **Locate disk…** to repair its path, including an entry in a ZIP. Cancelling leaves the stored setup intact.

While CopperScreen prepares a WHDLoad launch, choose **Cancel launch** or
press **Esc** to return to the launcher. Closing the window also cancels
preparation. Wait for the temporary disk to close before starting the game
again. Your previous launch settings stay available.

If games share a boot disk, opening just that disk offers the remembered
sets and **Start this disk alone**. Opening the full set in another order
finds its original profile and slots. Use **Locate disk…** inside the saved
game when moving files to keep that association.

Saved game settings are separate from manual profiles. They remember the boot order even after disk swaps. A game launch does not inherit shared directories or hard disks from the previous session. Configure these explicitly in the machine settings. For a hard-disk installation, start the configured machine directly.

## Controls

Use **Inputs** to assign devices to the two ports and see the current bindings.
For remapping, open **Configure Amiga…** and find **Joystick and CD32 controls**.
Select the controller profile and the action, then press the desired key or gamepad control.
Release held controls first. A short code distinguishes gamepads with the
same name. When the assignment prompt appears, centre the stick or release
the D-pad, then move **left** for Port 1 or **right** for Port 2. Either
unassigned pad can go first. Check the highlighted actions under **Input**.
A single matching model can keep its bindings if its device path changes.
When the system reports identical devices at the same paths after a swap,
check the ports manually.
**Num Lock** switches mapped keyboard controls between joystick mode and Amiga keys.
Click the Amiga display to capture the mouse and press **F10** to release it.

| Guest action | Numeric keypad | WASD profile | Gamepad default |
| --- | --- | --- | --- |
| Move | 8, 2, 4, 6 and the four diagonals | W, S, A, D | D-pad or left stick |
| Fire / CD32 red | 5 | Space | South or right trigger |
| Second fire / CD32 blue | Decimal or Delete | Left Ctrl | East or left trigger |
| Green | 0 | Z | West |
| Yellow | Multiply | X | North |
| Play / pause | Divide | P | Start |
| Reverse | Subtract | Q | Left shoulder |
| Forward | Add | E | Right shoulder |

Green through Forward are CD32 controls. On a regular joystick the two fire buttons keep their usual functions.

## A600 and A600HD

Select **Amiga 600 / 600HD**. Both configurations use a PAL 68000, ECS and
1 or 2 MiB of Chip RAM. The PCMCIA slot is empty.

- For the A600, choose native firmware and insert the boot floppy in DF0.
- For the A600HD, use IDE-capable firmware. The native write test used
  Kickstart 2.05 **37.350**. Choose **IDE disk…** on the launcher to open
  **Hard disks & folders**. Choose **Add existing disk…** and select a
  whole bootable RDB hardfile. The A600HD has one master on unit 0.
  **Auto** exposes the whole disk. **RDB** also checks its partition table.
  Leave DF0 empty to boot the hard disk.
- Check the disk name and write access on the launcher. **Browse image…**
  replaces the IDE master and turns **Read-only** back on. Remove the
  current disk to create another one or return to an A600 with no hard disk.
- Keep the disk write-protected until you want the guest to change it.
  Use a disposable working copy for partitioning or formatting. Restart to
  apply the hardware settings.

For a command-line launch use the same PAL A600 profile with or without a disk.
In the extracted Windows build, set the paths to your ROM and media.

```powershell
$rom = 'D:\DATA\ROM\amiga-os-205.rom'
.\CopperScreen.exe --profile a600-ecs-pal --kickstart $rom 'D:\path\boot.adf'
.\CopperScreen.exe --profile a600-ecs-pal --kickstart $rom --hdf-rdb 'D:\path\master.hdf'
```

The second command supplies a read-only IDE master. To let the guest write,
use `--hdf-rdb-writable` with a working copy. Keep the disk's
[sector journal](#what-happens-to-disk-changes) with the image.

## CD32 and the FMV cartridge

Select **Amiga CD32** and choose the CD32 system ROM, plus the extended ROM
for split images. Set the video standard to match the disc. To fit the board,
select the 256 KiB **FMV cartridge ROM** or choose **Use indexed cartridge**.
Leave room for the board by selecting at most 4 MiB of Fast RAM.
Use **Remove cartridge** to start a stock CD32 session.

You can drop a ZIP containing a CD32 disc, including Zstandard ZIPs.
Choose the CUE if offered a choice. Leave enough temporary space for the
unpacked tracks. For a 7z file, extract it first and open the CUE.

When a disc moves, select its original entry under **Recently played**
and choose **Play again**. Browse to the replacement CUE, ISO or ZIP.
Leave **Keep this game’s settings and slots at the new disc location** checked
to keep the original profile. Clear it to start a separate game instead.
The archive title and selected entry appear together in the recent list.
A slot still checks the track layout and contents before restoring.

For a Video CD, choose the BIN/CUE disc with its Mode 2 tracks intact.
The native player uses **Play** for pause and resume, **Blue** to stop and
the two shoulder buttons to search. Press **Play** after stopping to restart.
CDXL animation can run on a stock CD32 without using this board.
See [CD32 and FMV](CopperMod.Amiga.Lightweight/CD32.md) for the tested formats and timing limits.

CD32 games share one EEPROM in `cd32.nvr`. Keep that file for the next
boot. On a fresh EEPROM, **Brian the Lion** can show **RAM FULL** while
setting up its save slots. Choose **Game 4 – No Save** to play immediately.
In the tested edition, starting the game a third time with the same EEPROM
made the three save slots available.

## Import a configuration

Open or drop a local `.uae` or `.fs-uae` file. Review the selected model,
memory, ROMs, active drives, swap list, missing files and ignored settings.
Choose **Import and start** or **Cancel**. The original file stays unchanged.
For CD32, confirm the video standard, memory and optional cartridge in the
next dialog. Missing CUE tracks are reported by name. When reopening a game,
you can repair missing ROM and disc paths before starting.

| Setting | WinUAE | FS-UAE |
| --- | --- | --- |
| Model | `quickstart`, `model`, `chipset_compatible` | `amiga_model`, `model` |
| Fallback chipset | `chipset` | `chipset` |
| Memory | `chipmem_size` × 512 KiB, `bogomem_size` × 256 KiB, `fastmem_size` × 1 MiB or `fastmem_size_k` in KiB | `chip_memory`, `slow_memory`, `fast_memory` in KiB |
| ROM | `kickstart_rom_file` | `kickstart_file` |
| Floppies | `nr_floppies`, `floppy0` … `floppy3` | `floppy_drive_count`, `floppy_drive_0` … `floppy_drive_3` |
| Swap list | `diskimageN` | `floppy_image_N` |
| CD32 | `cdimage0`, `kickstart_ext_rom_file`, `ntsc` | `cdrom_drive_0`, `kickstart_ext_file`, `ntsc` |
| FMV | `cd32fmv`, `cd32fmv_rom_file`, `cart_file` | `uae_cd32fmv`, `uae_cd32fmv_rom_file`, `uae_cart_file` |

The supported models are A500, A500+, A600, A600HD, A1200 and CD32.
The machine uses its standard processor. An A500 with `ecs_agnus` uses the
8372A. Hardfile, host folder and write-access settings require explicit
configuration in CopperScreen.

Use local paths with either slash style. Relative paths and the
[FS-UAE `$config` prefix](https://fs-uae.net/docs/options/floppy_drive_0/)
start at the setup file’s directory. For a ZIP with several disks, specify
the entry, such as `Games/Set.zip#/Disk 1.adf` or `Games/Set.zip/Disk 1.adf`.
Check the spelling and case of the entry. A ZIP with just one floppy can
be named directly.

Repeated keys use the last value and produce a warning. Swap indexes sort
numerically. An explicit drive count keeps later disks in the swap list.
A list with no mounted disks starts with the first disk in DF0. On **Review
game…**, choose **Keep saved layout** to retain empty drives between disks.
The disk list shows which drive each disk will use and which disks are spares.

## Save and resume

Use **More → Quick save** (Ctrl+F5) or **Quick load** (Ctrl+F9).
**More → Save states…** shows a thumbnail, date and field count for Quick,
five numbered slots and **Previous**. Choose **Save**, **Replace** or **Load**
on the appropriate row. Wait for a disk change to complete before using a slot.

To resume after closing the app, start the same game with its saved equipment
and media. Use **Review game…** and **Locate disk…** if you moved a floppy.
A slot can reselect drives from that game's disk list. For manually mounted
media, reinsert the same images before loading. A changed ROM, disk or hardware
configuration can prevent a load. Slots are local files for this build.

Loading first checks the saved machine, then writes the current session to
**Previous**. Loading **Previous** exchanges the two sessions. If a
slot check or a live save fails, both the current session and **Previous**
remain available. If a CopperOS workspace is busy, resume until its floppy
drive stops and retry. The desktop applies your current
keys, pad and mouse buttons when play resumes. With adaptive 68040 JIT speed,
the saved clock ratio and progress towards the next speed increase resume
together. Host load, compiled code and audio pressure still affect later speeds.

### What happens to disk changes

A restored session uses a private copy of changed disk data. **Save to a slot
before closing a restored session if you want to keep those changes.** For
example, save level two to Slot 1, continue to level three and save in the
game. Loading Slot 1 brings back level two. Save that branch to Slot 2 if
you want to continue it later. The ordinary disk still has level three.

- On a live floppy, export a changed ADF when you want the new version on disk.
  In a restored session, export to a **new file**. Keep the `States` folder
  together, including its `Floppies` history.
- After the first snapshot of a writable hardfile, keep the HDF and the
  adjacent `.copper-delta` file together. Later live writes go into that
  journal. Use CopperScreen's disk backup to create a self-contained current
  image before using it elsewhere. Editing the base in another tool can
  invalidate both the journal and the saved sessions.
- WHDLoad snapshots include the private save drawer for original Kickstart
  and the system disk for CopperStart Full. An older restore never exports
  over the newer saves. Keep the `WHDLoad/StateBases` folder with your slots.
  If you change the host saves while Full is open, it leaves those files
  in place. When the game also wrote different saves, **WHDLoad save recovery**
  shows the separate folder containing the guest version. Copy the path
  before closing. Compare the two sets before replacing either one.
  If export failed, keep the indicated system disk and any adjacent journal.
- Other shared folders remain live. A load checks their contents and dates.
  If a folder changed, the message identifies it. Back up your work before
  restoring the expected files and dates. A write to a live shared folder
  can make a previous slot incompatible.
- Disc images must still be present. Keep the same tracks and cartridge
  configuration. A restored session keeps its CD32 nonvolatile memory private.

## Save a picture or record a session

1. Choose **More → Save PNG…** for a screenshot at the emulator's output size.
2. Choose **More → Record video…** and a local `.mkv` destination. The file
   contains lossless PNG pictures and stereo PCM. Leave enough disk space.
3. Play the sequence, then choose **More → Stop recording** and wait for
   completion. Pause suspends the recording timeline. Completed pictures
   reach the recorder before the desktop decides which ones to display.

A slow encoder, unsupported output or failed write stops the recording and
reports the error. A previous file survives a failed replacement. Try another
destination or shorter recording. An existing incomplete file can remain if
the drive disconnects while CopperScreen closes it.

## Debug the running machine

Open **More → Debugger and chipset inspector…** or press Ctrl+Shift+D.
The CPU view shows registers, the instruction at the program counter, stack
and active stops. Select **Commands** for a reference. Use **Copy report** to
copy a paused report, which can include local paths.

Select an instruction in the disassembly with the mouse or arrow keys.
**Break** toggles a breakpoint on that line. **Run to** stops once at the
selected instruction. An earlier breakpoint, watchpoint, manual pause or
reset cancels the temporary stop. **Follow PC** returns to the current
instruction. A dot marks a persistent breakpoint.

| Key | Action |
| --- | --- |
| F11 | Into one instruction or interrupt |
| F9 | Toggle the selected instruction's breakpoint |
| F10 | Over a subroutine call |
| Ctrl+F10 | Run to the selected instruction once |
| Shift+F11 | Out to the caller |
| F8 | Advance to the next completed field |
| F5 | Continue with breakpoints and watches armed |
| Esc | Detach the debugger and resume |

Enter one command per line. Addresses, values and lengths are hexadecimal.

| Example | Effect |
| --- | --- |
| `break 1000` | Toggle a stop just before the instruction at $1000 |
| `until 1000` | Continue to $1000 once, retaining existing breakpoints |
| `watch w dff180 2` | Toggle a stop after a CPU write to COLOR00 |
| `watch w da2000 2` | Stop after the CPU sends data to the IDE drive |
| `watch rw 2000 10` | Toggle a CPU data watch over 16 bytes |
| `clear` | Remove breakpoints and watches |
| `m 2000` | Show the physical memory map at $2000 |
| `m bfed00` | Inspect CIA A interrupt status at $BFED01 without clearing it |
| `m da2000` | Read the Gayle IDE window without consuming data or acknowledging an interrupt |
| `d f80000` | Disassemble at $F80000. Use `d` to follow the PC again |
| `cop 4000` | Read the Copper list in Chip RAM at $4000 |
| `set d1 ffff` | Write D1. D0–D7 and A0–A7 are editable |

For a raster problem, choose **Trace** and then **Frame**. Select **Copper
over picture**, click a marker and use the arrows to move between events.
The marker gives the beam position. For a palette write the tick marks the
first affected display position. Blanking or the active playfield can hide
the change. Compare **Copper trace** to **Copper RAM** to see how executed
instructions differ from the current list. Use **DMA map**, **Chipset**,
**Sprites**, **Color swatches**, **Paula waveforms** and **Blitter** to
inspect the same pause. The CIA panel includes both port registers. On an
A600, A600HD or A1200, check the Gayle and IDE registers and the transfer
position while the drive is active. **PIO** shows progress at the data
port. **Buffered write** shows how many accepted bytes still await the drive.

On the CD32, select **CD32** for Akiko command and reply queues, sector
DMA, CD audio, pending EEPROM writes and both controller ports. The pad
latch shows what the guest is shifting in. **Live** shows the buttons now
held down. With a cartridge fitted, compare the CL450 picture timestamp
with its 90 kHz system clock and check the L64111 audio buffer and
interrupts. Reading this view leaves the guest's interrupts pending.

**Trace** also captures instructions while the game runs. A breakpoint is
optional. During a recording, **Frame**, **Step over** and **Step out**
keep every completed field and its audio, even when a call spans several
fields. A stop partway through a field adds no frame. Disk changes and
short fire presses count guest fields, so repeated pauses do not speed
them up.

Traces hold recent activity in bounded buffers. The CPU trace shows executed
opcodes, including prefetched instructions. Disassembly reads the current
physical memory map. Dashes mark unavailable reads. A watch covers CPU data
accesses. Use the DMA views for chipset transfers. **Detach** clears the
probes and trace buffers.
