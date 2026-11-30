# CPU support and Copper68k package scope

CopperScreen pins Copper68k 1.5.20 from NuGet.org. The filesystem service accepts
Copper68k 1.x from 1.5.19 onward. The application locks its tested CPU version
for builds and replays.

The 68040 records the starting address of a split operand and retains pending
writeback data when a translated MOVE.L or MOVE16 write fails on the bus.
The 68060 distinguishes physical read and write failures and records the
MOVE16 line transfer. Both models check write permission before a locked
CAS operand read and identify locked faults in the frame.

Compiled 68040 longword data
accesses retain the full address, and an aligned timed subroutine push uses one
longword transfer. On a 68040, a translation fault on the second page of a split
operand sets the format-7 MA bit. The CD32 bus groups the wrapped Chip RAM byte
lanes of an EC020 operand in the same transfer. For an odd non-cacheable 68040
longword, the AGA bridge uses byte, word, and byte transfers in address order.

The 68040 JIT preserves the absolute JSR target and saves the decremented base
register in predecrement MOVEM. The interpreter runs from logical PCs that would
alias a different address in the JIT trace index. Access-error frames preserve
the original operand size and the MOVES address space. The 68040 distinguishes a
physical bus rejection from a translation fault. The 68060 retains the original
address and indicates a later faulting transfer on a split operand.

The 68040 JIT decodes signed 32-bit relative branch displacements. The
interpreter handles an instruction when its relative branch target or next PC
would alias a different address in the trace index. For a translated operand
that crosses a page boundary, the 68040 repeats the first page's partial
access. The bus model issues the repeat before the second page and uses
the repeated read's value. Successful CAS2 writes destination 2 before
destination 1.

MOVES operands use their selected address space,
memory bit fields use sized transfers, and MOVE16 starts each burst at the
addressed longword within the line. On 68000/68010, arithmetic
and logical longword writeback stores the low word first. The 68010 clears
memory without reading the destination. On 68040/68060, memory ADDX.L and
SUBX.L use native longword transfers. The 1.5.7 correction for unimplemented
68060 floating-point memory operations is retained. See the [SysInfo and 040 JIT report](SYSINFO_040_JIT_2026-11-21.md)
for the 1.5.5 performance baseline.

Copper68k 1.5.14 corrects the MC68040 FSAVE frame that FPSP consumes after
an integer FMOVE operand error.

A no-input Smoke & Mirrors replay used the NuGet.org 1.5.14 DLL with PAL AGA,
Kickstart 3.0, 68040 JIT and 128 MiB of Zorro III Fast RAM. The demo ran from
a read-only hardfile and returned to the AmigaDOS prompt by field 16,500. The
prompt was still visible at field 18,000. The clockwork frame at field 7,500
matched the gallery capture byte for byte.

The 2026-10-23 published baseline used Copper68k `1.5.4`
from NuGet.org. It retains the qualified integer suite, general logical handler
including Detroit's reached `EORI.B #$9E,(A0)+`, and the merged memory BTST
prefetch correction. No private qualification feed is required. Publication and
exact-package checks are in the [release record](COPPER68K_1_5_4_RELEASE_2026-10-22.md).
The shared CPU source
is maintained in CopperMod; no sibling project reference is used.
The preceding `1.5.3` release retained the earlier 1.5.2 integer corrections and
was authorized on 2026-10-07; publication of `1.5.4` was authorized on 2026-10-22.
Advanced CPU features retain the experimental scope below.

## Availability and scope

| Facility | Implemented behavior | Remaining limits |
| --- | --- | --- |
| 68010 | Engine, runner, profile persistence and experimental desktop choice. Direct motherboard bus with forwarded timing; VBR/SFC/DFC/USP, SR privilege, MOVE from CCR, MOVES, RTD, format-0 exceptions and 58-byte format-8 address-error frames/RTE consumption. | Internal format-8 continuation/retry state is incomplete. Loop-mode and exact physical timing are not qualified. |
| 68040 FPU | Existing CopperFloat ext80 arithmetic is retained and checked through guest instructions. | Full FPSP and exceptional operand conformance is not certified. External 68881/68882 for 020/030 is outside this slice. |
| 68060 FPU | Arithmetic uses shared ext80 with 12-byte NULL/IDLE/EXCP frames. The A1200 starts with PCR.DFP set for Kickstart 3.1. SetPatch with MuLib 46.4 enables the FPU and preserves state across blocking waits and preemption. The tested software-emulated instructions include postincrement and predecrement memory operands. | Native coverage is limited to the tested MuLib configuration, operand values and instruction forms below. |
| 040/060 MMU | Enabled three-level translation, 4/8 KiB pages, indirect page descriptors, supervisor/write protection at all applicable levels, U/M updates, transparent translation, explicit PFLUSH, 040 PTEST and 060 PLPA. Timed physical table walks and translated supervisor fault stacks. | ATC placement and cache attributes are bounded host policies. Full 040 format-7 writeback/continuation and partially completed operand recovery are incomplete. General-purpose virtual-memory OS use is not qualified. 030 PMMU remains open. |
| 68040 JIT | Optional desktop choice and runner `--cpu 68040 --jit`. Compiled execution, immutable snapshots, code/map invalidation, device deadlines, interrupt acceptance and public counters. | MMU/TT contexts execute through the interpreter. JIT is not provided for other models. Broad native gameplay parity and throughput acceptance remain open. Compilation/invalidation may allocate. |

The default 68000 path remains the existing direct interpreter. Accelerator
timing is an approximate execution policy, not certification of a physical card.
The 010 uses one native clock per motherboard clock, 020/030 two, 040 four and
060 eight. See [architecture](ARCHITECTURE.md) for bus ownership and timing.

## Shared core contracts

The desktop now offers CPU upgrades on both A500 and A1200. Fast RAM is capped
at 8 MiB for 24-bit CPUs and 1 GiB for full 32-bit CPUs; banks above 8 MiB use
virtual Zorro III Autoconfig and require native Kickstart 3.x. See the
[2026-10-08 model/CPU/memory verification](CPU_MEMORY_UPGRADES.md). This host
integration does not change the pinned shared CPU package or certify card timing.

### Native A1200 68060 boot

The desktop can start a 68060 on PAL Alice/Lisa with bundled CopperStart Mini or native Kickstart 3.1. Mini supports compatible floppy boot on this profile. The Workbench and MuLib results below use native Kickstart 3.1.
Copper68k's opt-in reset policy sets PCR.DFP before the ROM runs. Guest
software can clear PCR.DFP when it is ready for 68060 FPU frames. The default
engine and runner reset policy still leaves DFP clear.

The desktop session with 2 MiB Chip RAM and native A1200 Kickstart 3.1 booted
Workbench 3.1 rev 40.42 from a write-protected DF0 on cold start and after a
session reset. Both field-2400 screens matched the stock 68EC020 control.
With DF0 empty, the 68060 displayed the original Kickstart insert-disk screen.
With 32 MiB of Zorro III Fast RAM, Kickstart assigned the bank at `$40000000`
and the field-4800 Workbench screen matched a 68020 with the same RAM.
The earlier run with DFP clear stayed in ROM without reaching Workbench.
This verifies the integer-mode boot path. Native 68060 software installation
and FPU-enabled task switching need separate validation.

| A1200 input | SHA-256 |
| --- | --- |
| Decoded Kickstart 3.1 ROM | `6D43840D4099A74170EA0F0425B6257C3891EBCAA39C4D1840075A9AB22B5707` |
| Workbench 3.1 rev 40.42 ADF, Disk 2 of 6 | `A8F167BAD2897E8C7F2CFE73DE7A9F8DAD10C7A5B1F78CA17F818AB17278B985` |

### A1200 FPU replay for Copper68k 1.5.7

CopperScreen Release used the native A1200 Kickstart 3.1 ROM above, SetPatch
45.15, MuLib `68060.library` 46.4, `680x0.library` 46.1 and `mmu.library` 46.18.
SetPatch cleared PCR.DFP. The guest read `$04300002` before SetPatch and
`$04300001` afterwards.

The production build restored Copper68k 1.5.7 and CopperStart.FileSystem.Service
0.5.0-dev.4 into an empty NuGet.org package cache. The desktop and both
replay probes loaded the same .NET 10 Copper68k assembly. The filesystem
service archive retains the 0.5.0-dev.3 service assembly and embedded firmware.
[Copper68k release run](https://github.com/ilehtoranta/CopperMod/actions/runs/45032564185) and
[filesystem service release run](https://github.com/ilehtoranta/CopperStart/actions/runs/45037674306).

| Production artifact | SHA-256 |
| --- | --- |
| Copper68k 1.5.7 .NET 10 assembly | `47591A018421E1C7E4D63117A6B6176BF159D96A1941AA3F7FBC0AE2915799C9` |
| CopperStart.FileSystem.Service 0.5.0-dev.4 signed archive | `FC791BE4D4A18A19D9185614507464F92E918E4BEDD2845E73E0CEC15DD0BC3F` |

| Replay | Observed outcome |
| --- | --- |
| Unimplemented register and indirect memory operations | `FSIN`, `FSINCOS`, `FLOGN`, `FMOVECR`, `FMOD`, `FST` and `FCOS.S (A0),FP1` returned the expected results. |
| `FCOS.S (A0)+,FP1` | A0 remained `$00214E6E` at handler entry. The guest advanced it by four bytes and returned binary32 cosine `$3F60A940`. |
| `FCOS.S -(A0),FP1` | A0 remained `$00214E74` at handler entry. The frame carried the effective address `$00214E70`. The guest applied the single four-byte decrement. |
| Native `FADD` controls | Register and memory arithmetic passed. Native postincrement advanced A0 once. |
| Two tasks blocking in `Delay` | Two distinct tasks preserved FP0, FP7 and FPCR across 64 waits each, both with no Fast RAM and with 8 MiB Fast RAM. |
| Two runnable tasks under timer-driven preemption | With 8 MiB Fast RAM, both tasks progressed concurrently and passed 64 FP0, FP7 and FPCR checks each. |

Both address-mode traces used vector 11, frame word `$202C` and the correct
next-instruction PC. The 1.5.6 baseline had updated A0 once before entering
MuLib, so each operand produced two updates. The 1.5.7 core supplies the
effective address and leaves the operand read and register update to MuLib.
The architectural handoff is described in the
[MC68060 User's Manual](https://www.nxp.com/docs/en/data-sheet/MC68060UM.pdf)
§6.5.1.

All nine native replays passed. The isolated engine suite passed 1,351 tests
with seven optional native cases skipped. The focused desktop and host suites
passed 9 and 32 tests respectively.

The former 040 flat-map translation has been replaced by the documented root,
pointer and page tables. TC enable is bit 15; bit 14 selects 8 KiB pages. Root
and pointer indexes contain seven bits; the final page index contains six or
five. Root/pointer descriptors require the table type bit; resident and indirect
page descriptors use their documented type fields. Upper-level write protection
is retained in cached translations and checked again on writes. Denied writes do
not mark the page modified.

MOVEC TC/SRP/URP changes do not implicitly flush the ATC. Explicit PFLUSH has
address/global and destination-function-code behavior. PTEST replaces the
matching 040 entry and reports MMUSR; PLPA returns the 060 physical address.
Transparent translation applies supervisor matching and write protection even
with paging disabled. Side-effect-free code inspection does not install an ATC
entry or set descriptor U/M bits; actual accesses still perform timed walks.

040 access errors use a 60-byte format-7 frame, and 060 access errors use a
16-byte format-4 frame with fault address/FSLW. Vector fetch and supervisor stack
accesses remain translated; a recursive fault during stacking halts. Frame
construction tests establish the bounded layout, not complete instruction restart.
040 continuation flags requiring internal recovery explicitly remain unsupported.

The 060 FPU always consumes 12 bytes for NULL, IDLE and EXCP. EXCP restoration
retains the exception vector and ext80 operand. FSAVE can retrieve pending
exception state and clears it to IDLE. Arithmetic exceptions destined for FP
registers are deferred until a following FP instruction; removed 060 forms trap
for guest software handling. No 040/68881 frame substitution is used to make an
incompatible OS appear to boot.

Architectural expectations are taken from
[MC68000UM](https://www.nxp.com/docs/en/reference-manual/MC68000UM.pdf),
[MC68040UM](https://www.nxp.com/docs/en/reference-manual/MC68040UM.pdf) and
[MC68060UM](https://www.nxp.com/docs/en/data-sheet/MC68060UM.pdf).
Interpreter/JIT agreement and synthetic tests alone do not establish hardware
conformance.

## JIT ownership and invalidation

The accelerator bus provides mapped RAM/ROM code peeks and immutable snapshots
confined to one 256-byte page. Device registers, unfitted RAM, host gateways,
unaligned code and page-crossing snapshots are rejected. Peeks neither advance
hardware nor read live device registers.

Generations are attached to canonical physical RAM pages. CPU writes, chipset
DMA writes, CopperHDF byte/bulk writes and clears invalidate observed code,
including Chip RAM aliases. Reset, ROM overlay and Fast RAM Autoconfig changes
invalidate mapping context. Guest instruction-cache retention and CINV/CPUSH
remain separate architectural concerns. Architectural CACR bit 15 enables the
040 instruction cache; the old JIT test of bit 0 was corrected.

Only the JIT boundary exposes the pure compiled-slice contract. It clamps slices
to the next device-visible deadline, advances the existing machine clock and
accepts pending interrupts before starting another slice. The regression catches
the original failure where a compiled loop continued despite a visible interrupt.
Enabled paging or transparent translation disables compiled execution so timed
walks, permissions and fault behavior stay on the interpreter path.

On AGA with 68040 JIT, configured virtual Zorro III Fast RAM is accessed directly
at the standard motherboard clock setting. Zero added motherboard wait cycles
approximate fast expansion memory. Chip RAM, ROM and devices use the timed
motherboard bridge at that clock setting.

`LightweightA500Machine.JitStatistics` exposes compiled traces, compiled
instructions, fallback instructions and invalidations. A selected JIT mode or
positive compilation count alone is not proof of compiled execution.

## Restoring the released dependency

From a CopperScreen checkout:

```powershell
./scripts/stage-filesystem-service.ps1
dotnet restore CopperScreen.slnx --locked-mode
dotnet build CopperScreen.slnx -c Release --no-restore
```

The locks pin the Copper68k package from NuGet.org and the matching filesystem
service from the CopperScreen GitHub prerelease. The staging script verifies
the prerelease asset before adding it to the repository-local restore source.

## Verification on 2026-10-07

The following implementation checks were recorded against the unpublished
`1.5.3-cpu.4` candidate before stable release metadata was applied. The release
workflow reruns the CPU suite and AHX consumer tests on the immutable release
commit. Published-package consumer checks are recorded separately below.

- Production Release build: zero warnings/errors.
- Shared `Copper68k.Tests`: 4,433 passed, seven optional seeded/external
  conformance checks skipped. Those checks are unavailable coverage.
- Isolated Lightweight engine suite: 1,163 passed, zero skipped, with the local
  KS1.3 and KS3.1 ROM environment variables set. This includes native RTC and
  additional-format disk tests as well as CPU integration regressions.
- Desktop/host suite: 180 passed, six optional native media tests skipped.
- CopperDisk suite: 74 passed, zero skipped.
- Packaged CPU probe: all 13 checks passed. 000 and 010 minimum bus strobe
  separation is four clocks with 92 timing callbacks; 010 address-error frame
  size is 58 bytes.
- Native CPU boot: unmodified KS1.3 loads original bootblock code for 010 in
  normal/scalar mode and 040 interpreter/JIT. The JIT guest enables architectural
  CACR and executes compiled instructions after native disk boot.
- Guest integration: 040/060 FP multiplication produces integer 9; guest MOVEC
  enables paging and reads/writes a non-identity Slow RAM mapping with U/M
  updates. The JIT-selected paging case runs through interpreter fallback.
- JIT regressions check actual compiled execution, fresh code after guest cache
  maintenance, immutable snapshots, CPU/DMA/hardfile invalidation, reset context,
  architectural interrupt frames and CPU/hardware clock agreement.

CPU DLL SHA-256 consumed by the package probe:
`A1058E319509783DFC897B682EF7AA980B47982EE0613B2268E414AF21318D40`.
Local candidate nupkg SHA-256:
`098FB3BC2460B0E11AEFE97F72A084887142B29DDA9E4996C6D471B3F18D42D4`.
Local native ROM identities:

| ROM | SHA-256 |
| --- | --- |
| A500 KS1.3 (34.5) | `EE05862D8102A08436AC4056DA7D549DB31625C7D47B24DFB7B3C9A5C113CA53` |
| A500 KS3.1 (40.63) | `8C8A0CF04F91B88EAF0C4F1126041987067E2286A8EE590BDBAE447A8000C5EE` |

ROM/media bytes and local packages/results are not committed. Native boot checks
prove the specified bootblock execution, not Workbench/FPSP compatibility or
gameplay. The earlier [060 task-frame trace](CPU_OPTIONS_030_040_060_2026-09-27.md)
remains an OS compatibility blocker. A current 300-field KS1.3/060 diagnostic
reaches ROM failure-loop code, not a validated boot; an `unsupported=none` result
is not success. A500 KS3.1/060 compatibility remains unverified. No 060-aware
installed OS was available for verification.

No new FPS/throughput acceptance was performed. Existing historical native and
performance evidence remains separate and is not relabeled for this release.

## Published release verification

The stable [NuGet 1.5.3 package](https://www.nuget.org/packages/Copper68k/1.5.3)
and symbols were published on 2026-10-07 from commit
`ddc753000b492a15048ba6c16a06e03c0c160a63`, tagged `copper68k-v1.5.3`.
The [release publishing workflow](https://github.com/ilehtoranta/CopperMod/actions/runs/37663704799)
passed all 4,433 CPU tests (seven optional checks skipped), all 18 AHX consumer
tests and package/symbol content validation before publishing. Main CI also
passed. The [GitHub stable release](https://github.com/ilehtoranta/CopperMod/releases/tag/copper68k-v1.5.3)
retains the validated CI package and symbol artifacts.

CopperScreen restored 1.5.3 from NuGet.org alone into an initially empty
`artifacts/published-release/packages` cache. Locked restore and the production
Release build passed with zero warnings/errors. The isolated engine suite was
rerun against the published package: 1,163 passed, zero skipped, including the
native CPU/disk/RTC checks. The published-package host suite passed 180 tests,
with six optional native tests unavailable. All 13 packaged CPU probes passed.
The previous disk-only evidence remains unchanged; it was not relabeled as a
new run.

The downloaded CPU DLL matches the CI release artifact byte-for-byte. SHA-256:
`90D187D1FCB641E5434EA9E2DBDE5B0EC4B1AF08E313990E60762C0367C0ACF3`.
NuGet content identity in the updated package locks:
`6fih4cf+u9nqmFxeFD23nH3XFmuJiWwCZ41WXRR7odcn/x48+O7KzBlo2/78kiH2jpViMHMe1Q4LUSCp847b7w==`.
The remaining architectural/OS/performance limits above still apply.
