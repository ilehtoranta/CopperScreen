# AGA audio DMA startup probe

Boot the **native** disk in DF0 on a stock A1200 with a 68EC020 and 2 MiB of
Chip RAM. Use a Gotek or write the ADF to a spare DD floppy. The boot block
takes over the machine, masks interrupts and uses fixed Chip RAM. Save open
work first. It writes no files and needs no Workbench or game. Reset to exit.

Photograph the stable 20-row chart, including the first and last rows.
Repeat from cold boot and record the computer, board and Alice revision if
known, Kickstart, native video standard and image name. Run **ntsc100** and
**ntsc101** with a display that accepts 60 Hz. They select NTSC timing and
probe adjacent raster numbers to exercise opposite long-line phases.
A PAL machine running switched NTSC timing is a separate observation from
a native NTSC machine. A CD32 requires a compatible floppy boot expansion.

Repeat with **nopnative**, **nop100** and **nop101** in the same order.
They insert a single Copper no-op between WAIT and the enable. The row
labels stay the same. Keep the disk name with each photo, especially rows
6–8 where the two NTSC phases can differ.

## Reading the chart

Columns from left to right are AUD0, AUD1, AUD2 and AUD3. Ignore the narrow
vertical tick at the left of each cell. The channels are muted.

- **Solid white** means the startup request was visible on the target line.
- **Striped** (gray on some monitors) means it first appeared by the next line.
- **Empty** means a stale flag or a missing follow-up request. Reject that cell.

The first row should be solid and the last striped. If either control fails,
retain the photo and report the run as inconclusive. Record the last solid
and first striped row for each channel. Keep any non-monotonic rows.

| Rows, top to bottom | Copper WAIT vertical position | Horizontal compare values in hex |
| --- | --- | --- |
| 1–8 | Target minus one | A0 D0 D4 D6 D8 DA DC DE |
| 9–20 | Target | 00 02 04 06 08 0A 0C 0E 10 12 14 30 |

A shared transition suggests a common request sample. A staircase suggests
channel-specific acceptance. WAIT operands specify when the Copper can
proceed. Instruction fetches, refresh and arbitration determine the actual
DMACON write. Several rows can produce the same write slot. A photo brackets
the transition by Copper sequence. For an exact clock boundary capture
the custom register bus with a logic analyzer, referenced to horizontal
sync and CCK. Identify the Copper write of $800F to DMACON ($096) and the
first audio DMA transfers to AUD0DAT through AUD3DAT ($0AA, $0BA, $0CA,
$0DA). Report the latest observed enable accepted on that line and earliest
deferred enable, including any unsampled interval. The Alien 3 case of
interest is an enable eight motherboard clocks (four CCK) before AUD0's
address slot. Confirm the capture covers that phase before drawing a conclusion.

## Measurement

Each trial starts with master DMA enabled, all four audio channels off,
period 161, length 64 words and a silent buffer. The CPU clears any old
audio requests twice, records INTREQR, and starts the Copper well before
the target. A single Copper MOVE enables all four channels simultaneously.
No display DMA or CPU interrupt handler participates during acquisition.
The CPU reads sticky INTREQR in the middle of the target and following lines,
then stops the channels and Copper. An intervening field separates trials.
The chart is drawn only after acquisition. This measures startup IRQ timing,
including the initial discarded fetch. It does not measure continuous playback
or the time of the first audible sample.

A monitor or emulator can read the big-endian results at $70000. The four
header words are $4147, 20, $600D on completion, and 18 bytes per record.
Each record at $70008 + 18 × zero-based row has nine words.

| Byte offset | Value |
| --- | --- |
| 0, 2 | Encoded WAIT word, pre-enable INTREQR |
| 4, 6, 8 | VHPOSR before, INTREQR, VHPOSR after the target sample |
| 10, 12, 14 | Same triple on the following line |
| 16 | Following-line VPOSR, including LOL in bit 7 |

Check both beam brackets against the requested raster. Mask INTREQR with
$0780 and shift right seven places. Bit zero then represents AUD0.
For NTSC compare the recorded LOL bits between runs.

## Rebuild from the repository root

```powershell
./scripts/generate-aga-audio-startup-probe.ps1 -Path D:/Codex/native.adf
./scripts/generate-aga-audio-startup-probe.ps1 -Path D:/Codex/ntsc100.adf -Standard NTSC -Line 100
./scripts/generate-aga-audio-startup-probe.ps1 -Path D:/Codex/ntsc101.adf -Standard NTSC -Line 101
./scripts/generate-aga-audio-startup-probe.ps1 -Path D:/Codex/nopnative.adf -CopperNop
./scripts/generate-aga-audio-startup-probe.ps1 -Path D:/Codex/nop100.adf -CopperNop -Standard NTSC -Line 100
./scripts/generate-aga-audio-startup-probe.ps1 -Path D:/Codex/nop101.adf -CopperNop -Standard NTSC -Line 101
```

## Emulator comparison

Each row below applies to the three original images, booted from PAL with Kickstart
3.1 on an emulated A1200 with 2 MiB Chip RAM and no Fast RAM. WinUAE used
cycle-exact CPU, memory and blitter timing with JIT off. Each hexadecimal
digit represents one target-line mask, starting at the top of the chart.

| Build | Target masks | Last solid row for AUD0, AUD1, AUD2, AUD3 |
| --- | --- | --- |
| CopperScreen 9cb8f48 | `FFFFFFFFFFFFFEC80000` | 13, 14, 15, 16 |
| WinUAE 6.0.3 | `FFFFFFFF000000000000` | 8, 8, 8, 8 |
| WinUAE 6.1.0 Public Beta 24 | `FFFFFFFF000000000000` | 8, 8, 8, 8 |
| CopperScreen 9cb8f48 with experimental AGA startup cutoff at CCK 1 | `FFFFFFFF000000000000` | 8, 8, 8, 8 |
| CopperScreen 9cb8f48 with experimental AGA startup cutoff at CCK 0 | `FFFFFFFF000000000000` | 8, 8, 8, 8 |

Pre-enable audio flags were clear and all four following-line flags were
set. The following-line LOL bit was clear on ntsc100 and set on ntsc101.
WinUAE's transition falls between WAIT $DE on the previous line and WAIT
$00 on the target line. Neither operand gives the DMACON write clock.

### Resolving the two candidate cutoffs

The extra Copper instruction separates the two candidates. Each cell gives
the last solid row for AUD0 through AUD3. Both experiments changed only
the initial discarded AGA fetch, accepting requests up to and including
the indicated CCK relative to CopperScreen's line start.

| Build | nopnative | nop100 | nop101 |
| --- | --- | --- | --- |
| CopperScreen 9cb8f48 | 11/12/13/14 | 11/12/13/14 | 11/12/13/14 |
| WinUAE 6.0.3 and 6.1.0 Public Beta 24 | 6/6/6/6 | 6/6/6/6 | 7/7/7/7 |
| Experimental CCK 1 | 7/7/7/7 | 7/7/7/7 | 8/8/8/8 |
| Experimental CCK 0 | 6/6/6/6 | 6/6/6/6 | 7/7/7/7 |

In CopperScreen, row 7 of nopnative and nop100 issues the request at
CCK 1. On nop101, row 7 reaches line start and row 8 reaches CCK 1.
The best match is to defer a request already at CCK 1. The experiment
cannot separate a physical sampling edge from differences in Copper
write timing or same-clock ordering. Capture the bus before treating
these emulator clock labels as Alice measurements.

The [Hardware Reference Manual, chapter 5](https://www.theflatnet.de/pub/cbm/amiga/AmigaDevDocs/hard_5.html)
describes one request transfer per line to Agnus. WinUAE collects all four
channels in [audio_dmal](https://github.com/tonioni/WinUAE/blob/master/audio.cpp#L1463-L1477).
The [vAmigaTS timing suite](https://github.com/dirkwhoffmann/vAmigaTS/tree/master/Paula/Audio/timing)
includes DMA interrupt timing tests. These sources leave the exact Alice
startup boundary unresolved. Physical results are pending.

### Workload cross-checks

With the initial CCK 1 experiment, in paired A1200
signal replays, Turrican 2 AGA disk 1 matched for 1,300 fields. 4th Dimension
also matched for 1,300 fields but was silent throughout. Cubic Dream disk 1
matched all 2,000 video hashes and sample counts. PCM hashes differed on
15 fields starting at 1315, and field-end cycle counts differed on three
fields starting at 1316.

In Cubic Dream, AUD1 starts at CCK 9, 3, 1 and 11 on fields 1315, 1404,
1429 and 1746 respectively. Sweeping inclusive cutoffs of 0, 1, 3 and 9
CCK changed the corresponding five-field PCM windows independently.
CCK 0 differs from stock on all four windows (20 fields), with identical
video and sample counts. Only fields 1316, 1747 and 1749 end on different
CPU cycles. Field 1429 is the discriminator between CCK 0 and CCK 1.

Alien 3 CD32 Edition on NTSC enables all four channels at cycle 112569802
on field 943, CCK 9. Both early cutoffs defer the first fetch one line.
They give identical field-end cycles, sample counts, audio and video hashes
over 3,500 fields. Against stock, 735 audio hashes and five video hashes
change. The video differences occur at 1033, 1234, 1849, 2872 and 3490.

Against the earlier 6fcdf47 PCM capture, the longest newly quiet runs per
channel on fields 3472 and 3478 shrink from 12 and 8 samples to 4 and 4.
Field 3472 also has one isolated newly quiet sample. For this comparison
count absolute PCM values up to 16 where the aligned reference exceeds
128. Reference sample indices for the start of those fields are 2753001
and 2757815 for stock, 2752998 and 2757812 for the early cutoff, aligned
by the later waveform in each field. This historical comparison measures
a remaining discrepancy. It cannot certify the audio or video as correct.
