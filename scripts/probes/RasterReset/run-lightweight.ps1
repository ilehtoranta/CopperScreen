param(
    [Parameter(Mandatory)] [string] $Rom,
    [Parameter(Mandatory)] [string] $Output,
    [string] $Python = 'python'
)

$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path "$PSScriptRoot/../../..").Path
$romPath = (Resolve-Path -LiteralPath $Rom).Path
$directory = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Output)
$source = Join-Path $directory 'native-source'
if (Test-Path -LiteralPath $source) { throw "Use a fresh Lightweight source directory: $source" }
New-Item -ItemType Directory -Path $source | Out-Null

$revision = git -C $repo rev-parse HEAD
if ($LASTEXITCODE -ne 0) { throw 'Could not identify the engine revision' }
$revision | Set-Content "$directory/engine-revision.txt"
git -C $repo archive -o "$directory/engine.zip" $revision Directory.Build.props global.json NuGet.Config `
    CopperDisk CopperMod.Amiga.Lightweight CopperMod.Amiga.Lightweight.Runner
if ($LASTEXITCODE -ne 0) { throw 'Could not archive Lightweight' }
tar -xf "$directory/engine.zip" -C $source
if ($LASTEXITCODE -ne 0) { throw 'Could not unpack Lightweight' }
& $Python "$PSScriptRoot/instrument.py" lightweight $source
if ($LASTEXITCODE -ne 0) { throw 'Could not instrument Lightweight' }

$project = Join-Path $source 'CopperMod.Amiga.Lightweight.Runner'
dotnet build "$project/CopperMod.Amiga.Lightweight.Runner.csproj" -c Release -p:LightweightDiagnostics=true *> "$directory/native-build.log"
if ($LASTEXITCODE -ne 0) { throw "Lightweight build failed. See $directory/native-build.log" }
$runner = Join-Path $project 'bin/Release/net10.0/CopperMod.Amiga.Lightweight.Runner.dll'
dotnet $runner --rom $romPath --cpu 68000 --agnus 8371 --denise 8362 --chip-ram-kib 512 --slow-ram-kib 512 --frames 2 `
    1> "$directory/native.out" 2> "$directory/native.csv"
if ($LASTEXITCODE -ne 0) { throw "Lightweight run failed. See $directory/native.csv" }
