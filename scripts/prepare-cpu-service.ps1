#requires -Version 7.3
[CmdletBinding()]
param([Parameter(Mandatory)][string]$PackagePath)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$settings = [xml][IO.File]::ReadAllText((Join-Path $root 'Directory.Build.props'))
$version = $settings.Project.PropertyGroup.Copper68kBoundaryVersion.InnerText
$lockPath = Join-Path $root 'CopperMod.Amiga.Lightweight/packages.lock.json'
$locked = (Get-Content -LiteralPath $lockPath -Raw | ConvertFrom-Json).dependencies.'net10.0'.Copper68k
if (!$version -or $version -cne $locked.resolved -or $version -notmatch '^\d+\.\d+\.\d+-dev\.\d+$') {
    throw 'The project and lock file must reference the same Copper68k development version.'
}

# Validate the bytes being installed. Never replace an existing package.
$inputPath = (Get-Item -LiteralPath $PackagePath).FullName
$content = [IO.File]::ReadAllBytes($inputPath)
if ([Convert]::ToBase64String([Security.Cryptography.SHA512]::HashData($content)) -cne $locked.contentHash) {
    throw "Wrong Copper68k package. Expected $version with the SHA-512 recorded in $lockPath."
}

$feed = [IO.Directory]::CreateDirectory((Join-Path $root 'artifacts/cpu-service-feed'))
$output = Join-Path $feed.FullName "Copper68k.$version.nupkg"
if (Test-Path -LiteralPath $output) {
    $existing = [Security.Cryptography.SHA512]::HashData([IO.File]::ReadAllBytes($output))
    if ([Convert]::ToBase64String($existing) -cne $locked.contentHash) {
        throw "The local package differs from the lock file. Check $output."
    }
} else {
    $stream = [IO.File]::Open($output, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::None)
    try { $stream.Write($content) }
    finally { $stream.Dispose() }
}
Write-Output "Verified $output"
