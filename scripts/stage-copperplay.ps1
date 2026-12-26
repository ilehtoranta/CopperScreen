# Stage the exact validation build until the combined package is released.
# A saved copy works offline and after Actions artifact retention ends.
[CmdletBinding()]
param([string]$PackagePath)

$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$name = 'CopperPlay.0.6.1-luna.5.nupkg'
$sha256 = 'EAE5510787ECDF086B8745AEDBB4E71CA91FBCD01E704191010A458189284F07'
$feed = Join-Path $root 'artifacts/copperplay-feed'
$target = Join-Path $feed $name
if (!$PackagePath -and (Test-Path -LiteralPath $target)) { $PackagePath = $target }
if (!$PackagePath) {
    $fromCI = Join-Path $root 'artifacts/copperplay-validation/51969193145'
    if (!(Get-Command gh -ErrorAction SilentlyContinue)) {
        throw "Supply -PackagePath for $name or install and sign in to GitHub CLI."
    }
    # CopperPlay e157c24816320a89cb8c0e40fef6cfcbd85c7ae9
    gh run download 51969193145 --repo ilehtoranta/CopperPlay --name copperplay-validation --dir $fromCI
    if ($LASTEXITCODE -ne 0) { throw "Download failed. Supply -PackagePath for the verified $name." }
    $PackagePath = Join-Path $fromCI $name
}
$bytes = [IO.File]::ReadAllBytes((Resolve-Path -LiteralPath $PackagePath).ProviderPath)
if ([Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($bytes)) -cne $sha256) {
    throw "Package SHA-256 does not match the pinned $name."
}
New-Item -ItemType Directory -Force -Path $feed | Out-Null
if ([IO.Path]::GetFullPath($PackagePath) -ne $target) {
    [IO.File]::WriteAllBytes($target, $bytes)
}
Write-Output "Verified $name in $feed"
