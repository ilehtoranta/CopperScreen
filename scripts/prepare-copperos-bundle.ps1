[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$CopperStartA1200Rom,
    [Parameter(Mandatory)][string]$CopperOsHdf,
    [string]$CopperGuiOwner,
    [string]$OutputDirectory
)
$ErrorActionPreference = 'Stop'
$repository = Split-Path $PSScriptRoot -Parent
if (-not $OutputDirectory) { $OutputDirectory = Join-Path $repository 'artifacts/copperos-bundle' }
$inputs = @(
    @{ Source = $CopperStartA1200Rom; Name = 'CopperStart-A1200.rom'; Contract = 'CopperStartA1200.json' },
    @{ Source = $CopperOsHdf; Name = 'CopperOS.hdf'; Contract = 'CopperOsA1200.json' }
)
# Convert only the exact immutable RC2 and Intuition71 seeds. Personal disks use the FFS
# file updater in CopperScreen and never pass through these offsets.
$converted = $null
$sourceHash = (Get-FileHash -LiteralPath $CopperOsHdf -Algorithm SHA256).Hash
if ($sourceHash -in @('aa6f7c315018a4841c0739a7d1f9ece310f3442d4c61bc123ee017f444107f61',
                      '4e7dcc9644582c522fec59a0592d1078d19c17ca4b22abbc74ae2f8e57059e5b')) {
    if (!$CopperGuiOwner) { throw 'Converting a previous seed requires -CopperGuiOwner from Build-CopperGuiOwner.ps1.' }
    $predicate = [IO.File]::ReadAllBytes((Resolve-Path -LiteralPath $CopperGuiOwner).Path)
    if ($predicate.Length -ne 124 -or (Get-FileHash -LiteralPath $CopperGuiOwner).Hash -ine '0d7180596026db18b01b9036a46b00a36b1a73aff931c93bb6b60eb05498d990') {
        throw 'Unexpected CopperGUI ownership predicate.'
    }
    $converted = [IO.File]::ReadAllBytes((Resolve-Path -LiteralPath $CopperOsHdf).Path)
    # Replace the entire old CanSupersedeBootLibrary routine with the
    # relocation-free guest implementation. Leave all other entry points fixed.
    [Array]::Clear($converted, 154066, 134)
    $predicate.CopyTo($converted, 154066)
    # Both resident lookups include the GUI digest. Desktop also names Home.
    $files = (Get-Content -Raw (Join-Path $repository 'CopperScreen/Firmware/CopperOsA1200.json') | ConvertFrom-Json).Files
    $gui = ($files | Where-Object Path -eq 'L/CopperGUI').Sha256.ToUpperInvariant()
    $homeHash = ($files | Where-Object Path -eq 'L/CopperHome').Sha256.ToUpperInvariant()
    [Text.Encoding]::ASCII.GetBytes($gui).CopyTo($converted, 4689)
    [Text.Encoding]::ASCII.GetBytes($gui).CopyTo($converted, 43487)
    [Text.Encoding]::ASCII.GetBytes($homeHash.Substring(0,16)).CopyTo($converted, 4646)
}
# Validate both inputs before staging either. Binaries stay outside source control.
foreach ($inputFile in $inputs) {
    $contract = Get-Content -LiteralPath (Join-Path $repository "CopperScreen/Firmware/$($inputFile.Contract)") -Raw | ConvertFrom-Json
    if ($null -ne $converted -and $inputFile.Name -eq 'CopperOS.hdf') {
        $sha = [Security.Cryptography.SHA256]::Create()
        try { $digest = [BitConverter]::ToString($sha.ComputeHash($converted)).Replace('-', '') }
        finally { $sha.Dispose() }
        if ($digest -ine $contract.Sha256) { throw 'Converted CopperOS seed checksum mismatch.' }
        continue
    }
    if ((Get-Item -LiteralPath $inputFile.Source).Length -ne $contract.Bytes -or
        (Get-FileHash -LiteralPath $inputFile.Source -Algorithm SHA256).Hash -ine $contract.Sha256) {
        throw "Bundle input does not match $($inputFile.Contract): $($inputFile.Source)"
    }
}
New-Item -ItemType Directory -Path $OutputDirectory -Force | Out-Null
foreach ($inputFile in $inputs) {
    $destination = Join-Path $OutputDirectory $inputFile.Name
    if ($null -ne $converted -and $inputFile.Name -eq 'CopperOS.hdf') {
        if ([IO.Path]::GetFullPath($inputFile.Source) -ieq [IO.Path]::GetFullPath($destination)) {
            throw 'Choose a different output directory to preserve the original seed.'
        }
        [IO.File]::WriteAllBytes($destination, $converted)
        continue
    }
    if ([IO.Path]::GetFullPath($inputFile.Source) -ine [IO.Path]::GetFullPath($destination)) {
        Copy-Item -LiteralPath $inputFile.Source -Destination $destination -Force
    }
}
Write-Output "Verified CopperOS bundle staged at $OutputDirectory"
