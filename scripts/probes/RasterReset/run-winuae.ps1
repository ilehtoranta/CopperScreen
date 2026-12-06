param(
    [Parameter(Mandatory)] [string] $WinUae,
    [Parameter(Mandatory)] [string] $Rom,
    [Parameter(Mandatory)] [string] $Output,
    [uint32] $Seed = 1796567001
)

$ErrorActionPreference = 'Stop'
$romPath = (Resolve-Path -LiteralPath $Rom).Path
$directory = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Output)
if (Test-Path -LiteralPath $directory) { throw "Use a fresh output directory: $directory" }
New-Item -ItemType Directory -Path $directory | Out-Null
Copy-Item -LiteralPath $WinUae -Destination "$directory/winuae64.exe"
Copy-Item -LiteralPath "$PSScriptRoot/capture.lua" -Destination $directory
'[WinUAE]' | Set-Content "$directory/run.ini"
@"
quickstart=a500,0
use_gui=no
kickstart_rom_file=$romPath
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
joyport0=none
joyport1=none
win32.logfile=true
win32.active_nocapture_pause=false
win32.inactive_pause=false
win32.iconified_pause=false
rndseed=$Seed
eclockphase=0
eclocksync=default
warp=true
lua=$directory\capture.lua
"@ | Set-Content "$directory/run.uae"

$arguments = '-datapath "{0}" -ini "{0}\run.ini" -f "{0}\run.uae"' -f $directory
$process = Start-Process "$directory/winuae64.exe" -WindowStyle Hidden `
    -WorkingDirectory $directory -ArgumentList $arguments -PassThru
try {
    if (!$process.WaitForExit(45000)) { throw 'WinUAE did not finish the probe' }
    if ($process.ExitCode -ne 0) { throw "WinUAE exited with code $($process.ExitCode)" }
    if (!(Select-String -Quiet -LiteralPath "$directory/winuaelog.txt" -Pattern 'Raster reset probe steady-state refresh reference')) {
        throw 'WinUAE did not reach the end of the capture'
    }
} finally {
    if (!$process.HasExited) { Stop-Process -Id $process.Id }
    $process.Dispose()
}
