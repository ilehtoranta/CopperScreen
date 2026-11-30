[CmdletBinding()]
param([string]$PackagePath)

$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$packageName = 'CopperStart.FileSystem.Service.0.5.0-dev.16.nupkg'
$releaseUrl = 'https://github.com/ilehtoranta/CopperScreen/releases/download/filesystem-service-0.5.0-dev.16'
$expectedHash = 'FD0E2B3C7137E92D25B5E9667F56E795811B295F12F6F4849306F3468A5C5413'

if ($PackagePath) {
    $bytes = [IO.File]::ReadAllBytes((Resolve-Path -LiteralPath $PackagePath).ProviderPath)
} else {
    $client = [System.Net.Http.HttpClient]::new()
    try {
        $client.Timeout = [TimeSpan]::FromSeconds(60)
        $bytes = $client.GetByteArrayAsync("$releaseUrl/$packageName").GetAwaiter().GetResult()
    } finally {
        $client.Dispose()
    }
}
if ([Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([byte[]]$bytes)) -cne $expectedHash) {
    throw "Package SHA-256 does not match the pinned $packageName."
}

$feed = Join-Path $root 'artifacts/filesystem-service-feed'
New-Item -ItemType Directory -Force -Path $feed | Out-Null
[IO.File]::WriteAllBytes((Join-Path $feed $packageName), $bytes)
Write-Output "Staged the verified filesystem service package in $feed"
