# Engine diagnostic probes

These are separate, bounded development executables. They are not in the
production solution and must not run during formal retention measurement.
Their assembly name uses the engine's existing runner friend boundary so probes
can select scalar/batched execution or call a gateway without widening public APIs.
They reference this repository's engine and its exact pinned CPU package.

## Copper interrupt and polling timing

```powershell
dotnet run --project scripts/probes/CopperPollingTiming -c Release -- artifacts/new-polling-timing
```

Use a new output directory. This needs no commercial ROM or game media. It
generates an independently authored test ROM and runs 100 fields in scalar and
normal execution, checking chip/slow RAM parity. A Copper interrupt sets a flag;
the CPU loop clears and tests that flag with the addressing forms implicated in
Lotus III. The handler records interrupted PCs in slow RAM `$C09100` and the
consumed-edge count at `$C09008`. The generated ROM includes the interrupt-vector
bytes needed for a separate PAL OCS 512+512 KiB WinUAE comparison.

The count and PC distribution are diagnostic observations, not hardware golden
values or a gameplay test. The independent four-clock CPU-transfer regression
lives in `LightweightCpuBusSpacingTests`. See the
[investigation](../../docs/engine/LOTUS_III_CPU_BUS_TIMING_2026-09-25.md).

## Paula period reload at a byte boundary

```powershell
./scripts/generate-paula-period-latch-probe.ps1 -Path artifacts/paula-before.adf -WritePhase Before
./scripts/generate-paula-period-latch-probe.ps1 -Path artifacts/paula-after.adf -WritePhase After
```

Boot each image from DF0 with Kickstart 1.3 on a PAL OCS A500 with 512 KiB
of Chip RAM. The guest starts AUD1 with period 269 and uses the Copper to
write period 404 around the first low byte. Trace AUD1DAT DMA grants,
AUD1PER writes and DAC byte transitions. Rasters and CCKs below are aligned
to the common AUD1 grants.

| Event | Before | After |
| --- | --- | --- |
| First playable word `$1122` fetched | 102:16 | 102:16 |
| First high byte `$11` | 102:17 | 102:17 |
| Period 404 written | 103:47 | 103:75 |
| First low byte `$22` | 103:59 | 103:59 |
| Next high byte `$33` | 105:9 | 104:101 |
| Fetch of `$5566` | 106:16 | 105:16 |

These are Lightweight and WinUAE 6.0.3 trace results. The 269-CCK
interval from the first high byte to its low byte holds in both runs.
The low byte starts a new interval and uses the period present at that
transition. The guest stops audio DMA at raster 112.

## OCS sprite CTL at the bitplane fetch start

```powershell
./scripts/generate-ocs-sprite-ctl-probe.ps1 -Path artifacts/sprite-early.adf -FetchWindow Early
./scripts/generate-ocs-sprite-ctl-probe.ps1 -Path artifacts/sprite-normal.adf -FetchWindow Normal
```

Boot each image from DF0 with Kickstart 1.3 on a PAL OCS A500 with 512 KiB
of Chip RAM. Both runs keep the blitter disabled, reset the DMA pointers
each field and use a four-plane lores display. The CPU writes
`DDFSTRT=$0030` in the Early case and `$0038` in the Normal case.
Trace sprite 6 at raster 25 once its POS fetch reads `$2858` from
`$062000` at CCK 46.

| Fetch window | Lightweight at 25:48 | WinUAE 6.0.3 at 25:48 |
| --- | --- | --- |
| Early | No sprite transfer | No sprite transfer |
| Normal | CTL `$2C00` from `$062002` | CTL `$2C00` from `$062002` |

With the early window, both engines cancel CTL at the address phase as the
OCS bitplane sequencer starts. The sprite pointer stays at `$062002`, and
the first bitplane fetch is at 25:50. These timings describe the emulator
traces.

## CPU trace regression

```powershell
dotnet run --project scripts/probes/Copper68kTrace -c Release
```

No ROM or game media is needed. The synthetic ROM installs vector 9, enables T
and executes a NOP. The handler sets D0=42 and stops. The required 68000 exception
frame reduces A7 from `$70000` to `$6FFFA`. Development pin `1.4.1-trace.1` passes
in both execution modes. The earlier `1.4.1-boundary.1` instead executed the
failure marker D0=1 without a frame; that behavior remains a failure.

The earlier source's [ExecuteSingleInstruction](https://github.com/ilehtoranta/CopperMod/blob/713ad6c1bc1bc31efc038996c50faccec31208d6/Copper68k/M68kCore.cs#L2768)
has no architectural trace dispatch. Its exception-entry code clears T, but that
does not implement tracing at instruction retirement. The repair is committed in
the shared CPU project and covers trace/other-exception/STOP/RTE ordering and batch
admission. See [development source and restore instructions](../../docs/engine/CPU_TRACE.md).
This repository does not patch
the CPU DLL, duplicate an interpreter or simulate trace through an interrupt API.

## Active hardfile service throughput

```powershell
dotnet run --project scripts/probes/CopperHdfThroughput -c Release -- artifacts/new-disposable.hdf
```

The path must not exist. The probe creates a disposable 4 MiB file, warms up
sector read/write requests, then measures 131,072 requests per direction. It
checks error/actual counts, content and Update, and requires zero measured
steady-state allocations. Creation, JIT warmup and final flush are outside the
reported interval. Normal OS file caching applies. This measures synchronous
gateway service, not complete guest FPS, physical drive speed or retained-workload
acceptance. Record placement/host conditions and keep its result separate from
the unchanged retention protocol.

## Utility compatibility collection

The [Amiga utility collection](../../docs/UTILITY_TEST_CORPUS.md) supplies pinned
downloads and manual scenarios for CopperStart/native Kickstart A/B exploration.
Run `./scripts/get-utility-test-media.ps1` from the repository root to collect the
inputs under ignored `media/utilities/`, or add `-VerifyOnly` to check them.
Acquisition is not a native replay or performance acceptance result.
The [initial native exploration](../../docs/UTILITY_VALIDATION_2026-10-27.md)
records the four ADF scenarios, audio controls, unresolved visual observations
and missing/oversize CopperStart ROM blocker. Use
`./scripts/test-utility-boot.ps1 -NativeRomPath <ROM> -OutputDirectory <new-directory>`
to reproduce the diagnostic captures.
The [2026-10-28 paired follow-up](../../docs/UTILITY_AB_2026-10-28.md) rebuilds
the fixed-size Classic ROM, records both ROMs' outcomes and resolves the earlier
ROM-size blocker for this diagnostic comparison.
