[CmdletBinding()]
param(
    [string]$RuntimeIdentifier = 'win-x64',
    [string]$AdditionalPackageSource,
    [string]$PackagesPath,
    [switch]$EnableCopperStart,
    [switch]$Itch,
    [string]$ItchProjectUrl,
    [string]$CopperOsBundleDirectory,
    [string]$CopperzoidMediaDirectory,
    [string]$CopperzoidClassicDisc
)

$ErrorActionPreference = 'Stop'
$repository = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
if ($Itch) {
    if ($RuntimeIdentifier -ne 'win-x64') { throw 'The itch.io package currently targets win-x64.' }
    if ($ItchProjectUrl -and $ItchProjectUrl -cnotmatch '\Ahttps://[a-z0-9][a-z0-9-]*\.itch\.io/[a-z0-9][a-z0-9-]*/?\z') {
        throw 'Pass an itch.io project URL in the form https://owner.itch.io/project.'
    }
    if (!$CopperzoidMediaDirectory) { throw 'Pass the directory containing the Copperzoid ADF and CD32 ISO.' }
    $EnableCopperStart = $true
    if (!$CopperOsBundleDirectory) { $CopperOsBundleDirectory = Join-Path $repository 'artifacts/copperos-bundle' }
    $romFile = Join-Path $CopperOsBundleDirectory 'CopperStart-A1200.rom'
    if (!(Test-Path -LiteralPath $romFile -PathType Leaf)) { throw "Stage the qualified Universal Full ROM: $romFile" }
    $rom = Get-Item -LiteralPath $romFile
    if ($rom.Length -ne 1048576) { throw 'The itch.io ROM must have both 512 KiB banks.' }
    $header = New-Object byte[] 20
    $stream = [IO.File]::OpenRead($rom.FullName)
    try { $stream.ReadExactly($header) } finally { $stream.Dispose() }
    if ([Text.Encoding]::ASCII.GetString($header, 16, 4) -cne 'CD32') {
        throw 'The itch.io ROM requires the CopperStart CD32 extension.'
    }
    $gameMedia = @('Copperzoid.adf', 'Copperzoid.iso') | ForEach-Object {
        $mediaPath = Join-Path $CopperzoidMediaDirectory $_
        if (!(Test-Path -LiteralPath $mediaPath -PathType Leaf)) { throw "Missing release media: $mediaPath" }
        (Resolve-Path -LiteralPath $mediaPath).Path
    }
    if ((Get-Item -LiteralPath $gameMedia[0]).Length -ne (80 * 2 * 11 * 512)) {
        throw 'The bundled Copperzoid floppy must be a standard double-density ADF.'
    }
}
Import-Module (Join-Path $PSScriptRoot 'CopperScreen.Artifacts.psm1') -Force
$output = Join-Path $repository ('artifacts/package-' + [Guid]::NewGuid().ToString('N'))
$publish = Join-Path $output 'CopperScreen'
$null = New-Item -ItemType Directory -Path $publish
$arguments = @('publish', "$repository/CopperScreen/CopperScreen.csproj", '-c', 'Release', '-r', $RuntimeIdentifier, '--self-contained', 'true', '-p:PublishTrimmed=false', '-p:DebugType=None', '-p:DebugSymbols=false', "-p:NuGetLockFilePath=$output/packages.lock.json", '-o', $publish)
$arguments += "-p:CopperScreenEnableCopperStart=$($EnableCopperStart.IsPresent.ToString().ToLowerInvariant())"
$arguments += "-p:CopperScreenIncludeMiniRom=$((!$Itch.IsPresent).ToString().ToLowerInvariant())"
if ($Itch -and $ItchProjectUrl) { $arguments += "-p:CopperScreenItchProjectUrl=$ItchProjectUrl" }
if ($CopperOsBundleDirectory) { $arguments += "-p:CopperOsBundleDirectory=$((Resolve-Path -LiteralPath $CopperOsBundleDirectory).Path)" }
if ($AdditionalPackageSource) { $arguments += "-p:RestoreAdditionalProjectSources=$AdditionalPackageSource" }
if ($PackagesPath) { $arguments += "-p:RestorePackagesPath=$PackagesPath" }
& dotnet @arguments
if ($LASTEXITCODE -ne 0) { throw 'Application publish failed; evidence retained in artifacts.' }
Copy-Item -LiteralPath "$repository/LICENSE", "$repository/THIRD-PARTY-NOTICES.md" -Destination $publish
if ($Itch) {
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'itch.toml') -Destination (Join-Path $publish '.itch.toml')
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'itch-readme.md') -Destination (Join-Path $publish 'README.md')
    $mediaDirectory = (New-Item -ItemType Directory -Path (Join-Path $publish 'Media')).FullName
    Copy-Item -LiteralPath $gameMedia -Destination $mediaDirectory
    if ($CopperzoidClassicDisc) {
        $classic = (Resolve-Path -LiteralPath $CopperzoidClassicDisc).Path
        if ((Get-FileHash -LiteralPath $classic).Hash -ne "426C0306B631A253069E0D8A019F73D012CE81238FFB3CDD2762ADC2F52146FD") {
            throw "The optional classic disc must be the qualified 1.2.2 Copperzoid ISO."
        }
        Copy-Item -LiteralPath $classic -Destination (Join-Path $mediaDirectory "Copperzoid-Classic.iso")
    }
}
$suffix = if ($Itch) { '-itch' } else { '' }
$archive = Join-Path $output "CopperScreen-$RuntimeIdentifier$suffix.zip"
if ($Itch) {
    [System.IO.Compression.ZipFile]::CreateFromDirectory($publish, $archive)
} else {
    Compress-Archive -Path "$publish/*" -DestinationPath $archive
}
Get-FileHash -LiteralPath $archive -Algorithm SHA256
Write-Host "Local package: $archive"
$compression = Compress-CopperScreenCompletedArtifacts -RepositoryRoot $repository -Path $output
if ($compression.Status -eq 'SKIPPED') { Write-Warning "Completed package output was not compressed: $($compression.Reason)" }
# No release creation, remote push, deletion or credential handling.
