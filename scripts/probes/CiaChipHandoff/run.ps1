param(
    [Parameter(Mandatory)] [string] $Vasm,
    [Parameter(Mandatory)] [string] $WinUae,
    [string] $Python = 'python',
    [string] $Output = 'artifacts/jim-power-cracktro/cia-chip-handoff'
)

$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path "$PSScriptRoot/../../..").Path
$outputPath = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Output)
if (Test-Path -LiteralPath $outputPath) { throw "Use a fresh output directory: $outputPath" }
$native = Join-Path $outputPath 'native-source'
$win = Join-Path $outputPath 'winuae'
$rom = Join-Path $outputPath 'probe.rom'
New-Item -ItemType Directory -Path $native, $win | Out-Null

& $Vasm -m68000 -no-opt -Fbin -L "$outputPath/listing.txt" -o $rom "$PSScriptRoot/probe.s"
if ($LASTEXITCODE -ne 0) { throw 'Probe assembly failed' }

$archive = Join-Path $outputPath 'engine.zip'
$revision = git -C $repo rev-parse HEAD
if ($LASTEXITCODE -ne 0) { throw 'Could not identify the engine revision' }
$revision | Set-Content "$outputPath/engine-revision.txt"
git -C $repo archive -o $archive $revision Directory.Build.props global.json NuGet.Config CopperDisk CopperMod.Amiga.Lightweight CopperMod.Amiga.Lightweight.Runner
if ($LASTEXITCODE -ne 0) { throw 'Could not archive the engine' }
tar -xf $archive -C $native
if ($LASTEXITCODE -ne 0) { throw 'Could not unpack the engine' }
& $Python "$PSScriptRoot/instrument.py" $native
if ($LASTEXITCODE -ne 0) { throw 'Could not instrument the isolated engine' }

Copy-Item -LiteralPath $WinUae -Destination "$win/winuae64.exe"
Copy-Item "$PSScriptRoot/capture.lua" "$win/capture.lua"
'[WinUAE]' | Set-Content "$win/run.ini"
@"
quickstart=a500,0
use_gui=no
kickstart_rom_file=$rom
cpu_model=68000
cpu_speed=real
cpu_cycle_exact=true
cpu_memory_cycle_exact=true
blitter_cycle_exact=true
chipset=ocs
chipmem_size=1
bogomem_size=2
fastmem_size=0
ntsc=false
nr_floppies=0
floppy0type=-1
joyport0=mouse
joyport1=none
win32.logfile=true
win32.active_nocapture_pause=false
win32.inactive_pause=false
win32.iconified_pause=false
warp=true
lua=$win\capture.lua
rndseed=1796567001
eclockphase=0
eclocksync=default
"@ | Set-Content "$win/run.uae"

$arguments = '-datapath "{0}" -ini "{0}\run.ini" -f "{0}\run.uae"' -f $win
$process = Start-Process "$win/winuae64.exe" -WindowStyle Hidden -WorkingDirectory $win -ArgumentList $arguments -PassThru
try {
    dotnet build "$native/CopperMod.Amiga.Lightweight.Runner/CopperMod.Amiga.Lightweight.Runner.csproj" -c Release -p:LightweightDiagnostics=true
    if ($LASTEXITCODE -ne 0) { throw 'Lightweight diagnostic build failed' }
    $runner = "$native/CopperMod.Amiga.Lightweight.Runner/bin/Release/net10.0/CopperMod.Amiga.Lightweight.Runner.dll"
    dotnet $runner --rom $rom --cpu 68000 --agnus 8371 --denise 8362 --chip-ram-kib 512 --slow-ram-kib 512 --frames 131 1> "$outputPath/native.out" 2> "$outputPath/native.csv"
    if ($LASTEXITCODE -ne 0) { throw 'Lightweight probe failed' }
    if (!$process.WaitForExit(45000)) { throw 'WinUAE did not finish the probe' }
    if ($process.ExitCode -ne 0) { throw "WinUAE exited with code $($process.ExitCode)" }
    & $Python "$PSScriptRoot/analyze.py" $outputPath
    if ($LASTEXITCODE -ne 0) { throw 'Probe comparison failed' }
} finally {
    if (!$process.HasExited) { Stop-Process -Id $process.Id }
    $process.Dispose()
}
