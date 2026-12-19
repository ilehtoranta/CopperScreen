# Copperzoid keyboard-independent controller smoke test

This is a local QA experiment for the Copperzoid Aminet floppy. It uses CopperScreen's Lightweight runner and scripted port 2 input, not a language model, screen sharing, game memory, or a full autoplayer. The two text fixtures contain sparse RGB samples calibrated to the tested PAL profile and ADF. They are not general Amiga screen recognizers.

## Run

In PowerShell 7, pass a built CopperMod.Amiga.Lightweight.Runner.exe from CopperScreen, the matching original Kickstart 1.3 ROM and the matching Aminet ADF. The script checks both file hashes before replay and works on its own copy of the ADF. If needed, build the existing runner in Release from the repository root with the usual dependency setup:

    dotnet build CopperMod.Amiga.Lightweight.Runner -c Release

Then change into this script directory and run:

    ./Run-CopperzoidTest.ps1 -EvidencePath ./fresh-evidence -Runner C:\path\to\CopperMod.Amiga.Lightweight.Runner.exe -Rom C:\path\to\amiga-os-130.rom -Adf C:\path\to\Copperzoid.adf

All five replays write captures and logs to the new evidence directory and return a JSON verdict. The runner includes guest RAM diagnostic snapshots there, but this experiment never reads them; do not share these diagnostics without reviewing them. Only scripts, input sequences and sparse text reference samples are checked into Git. The ROM, ADF, captures, logs and RAM dumps remain local.

The verifier uses the observed logo and a separate stage HUD, then locates the paddle from two adjacent rendered color stripes, not arbitrary picture change. It expects two title samples and an unknown blank boot, and compares fire with no-fire at the same emulated field. With fire at 1500, the stage one HUD is visible by field 1520. Later, 24 fields of left or right move the paddle 100 low-res horizontal pixels from the neutral position in each direction (200 native framebuffer pixels). The repeated right input gives six byte-identical selected BMPs. Swapping the direction labels deliberately makes verification fail. That is a smoke test for boot, starting the first stage and controller input, not a full playthrough, scoring, physical hardware test, or a deployed product feature.

The test schedules inputs at calibrated field numbers for this exact build. A future general-purpose tester would recognize the state online before taking action and adjust to other games or media revisions.
