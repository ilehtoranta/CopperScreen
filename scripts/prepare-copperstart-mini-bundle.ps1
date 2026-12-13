[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Rom,
    [Parameter(Mandatory)][string]$License,
    [switch]$UseTrackdiskMini,
    [string]$OutputDirectory
)

$ErrorActionPreference = 'Stop'
$repository = Split-Path $PSScriptRoot -Parent
$pin = 'CopperScreen/Firmware/CopperStartMini.sha256'
$bundle = 'artifacts/copperstart-mini-bundle'
if ($UseTrackdiskMini) {
    $pin = 'CopperScreen/Firmware/CopperStartMini.Trackdisk.sha256'
    $bundle = 'artifacts/copperstart-mini-trackdisk'
}
if (-not $OutputDirectory) { $OutputDirectory = Join-Path $repository $bundle }
$expected = (Get-Content -Raw -LiteralPath (Join-Path $repository $pin)).Trim()
$romSource = (Get-Item -LiteralPath $Rom).FullName
$licenseSource = (Get-Item -LiteralPath $License).FullName
if ((Get-FileHash -LiteralPath $romSource -Algorithm SHA256).Hash -ine $expected) {
    throw "The Mini ROM does not match the hash in $pin."
}
if ([string]::IsNullOrWhiteSpace((Get-Content -Raw -LiteralPath $licenseSource))) {
    throw 'Provide the CopperStart Mini binary license.'
}

$staged = (New-Item -ItemType Directory -Path $OutputDirectory -Force).FullName
$romDestination = Join-Path $staged 'CopperStart-Mini.rom'
$licenseDestination = Join-Path $staged 'LICENSE.txt'
if ($licenseSource -ne $licenseDestination) { Copy-Item -LiteralPath $licenseSource -Destination $licenseDestination }
if ($romSource -ne $romDestination) { Copy-Item -LiteralPath $romSource -Destination $romDestination }
"Verified CopperStart Mini bundle staged at $staged"
