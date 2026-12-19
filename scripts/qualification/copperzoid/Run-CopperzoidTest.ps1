[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$EvidencePath,
    [string]$Runner, [string]$Rom, [string]$Adf,
    [switch]$VerifyOnly,
    [string]$LeftCase = 'left', [string]$RightCase = 'right'
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$caseNames = 'no-fire','neutral','left','right','right-repeat'
$expectedAdf = 'C52EFCE245E21BBD8534CBD5381B8243BEB88F358089D15D2D66FD4F9111DE61'
$expectedRom = '9EFE395C93364E9D48E67140FC5678C18CA7B53AEB55A5B73254366A0826CB15'
$evidence = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($EvidencePath)
function Demand([bool]$Condition, [string]$Why) {
    if (!$Condition) { throw "$Why. Evidence: $evidence" }
}
if (!$VerifyOnly) {
    Demand ($Runner -and $Rom -and $Adf) 'Set -Runner, -Rom and -Adf, or use -VerifyOnly'
    $Runner = (Resolve-Path -LiteralPath $Runner).Path
    $Rom = (Resolve-Path -LiteralPath $Rom).Path
    $Adf = (Resolve-Path -LiteralPath $Adf).Path
    Demand ((Get-FileHash -LiteralPath $Rom).Hash -eq $expectedRom) 'Unexpected Kickstart ROM'
    Demand ((Get-FileHash -LiteralPath $Adf).Hash -eq $expectedAdf) 'Unexpected Copperzoid ADF'
    Demand (!(Test-Path -LiteralPath $evidence)) 'Choose a new evidence directory'
    New-Item -ItemType Directory -Path $evidence | Out-Null
    $copy = Join-Path $evidence 'scratch.adf'
    Copy-Item -LiteralPath $Adf -Destination $copy
    foreach($test in $caseNames) {
        $runs = @('--rom',$Rom,'--adf',$copy,'--agnus','8371','--chip-ram-kib','512','--slow-ram-kib','512',
            '--frames','1620','--boot-probe',(Join-Path $evidence $test),'--boot-probe-interval','20000',
            '--boot-probe-fields','1400,1490,1520,1555,1579,1580,1590,1600,1604,1610')
        if ($test -ne 'no-fire') {
            $inputName = if ($test -eq 'right-repeat') { 'right' } else { $test }
            $runs += @('--input-script',(Join-Path $PSScriptRoot "inputs\$inputName.json"))
        }
        & $Runner @runs *> (Join-Path $evidence "$test.log")
        Demand ($LASTEXITCODE -eq 0) "Runner exited $LASTEXITCODE in $test"
    }
    Demand ((Get-FileHash -LiteralPath $copy).Hash -eq $expectedAdf) 'The disposable ADF copy changed'
}
if (!('CopperzoidScreenProbe' -as [type])) {
    Add-Type -TypeDefinition @"
using System;
using System.IO;
using System.Collections.Generic;

public static class CopperzoidScreenProbe
{
    const int Width = 908, Height = 313;
    public static byte[] Read(string path)
    {
        byte[] b = File.ReadAllBytes(path);
        if (b.Length != 54 + 4 * Width * Height || b[0] != 66 || b[1] != 77 ||
            BitConverter.ToInt32(b, 10) != 54 || BitConverter.ToInt32(b, 18) != Width ||
            BitConverter.ToInt32(b, 22) != -Height || BitConverter.ToInt16(b, 28) != 32)
            throw new InvalidDataException("Expected a native top-down 908 x 313 CopperScreen boot-probe BMP: " + path);
        return b;
    }
    static int Rgb(byte[] b, int x, int y) => BitConverter.ToInt32(b, 54 + 4 * (y * Width + x)) & 0xFFFFFF;

    // Fixtures contain sparse RGB samples in row-major order, not game images.
    public static double Similarity(string fixture, byte[] actual, int x, int y, int width, int height)
    {
        string[] samples = File.ReadAllText(fixture).Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
        int expected = ((width + 7) / 8) * ((height + 3) / 4);
        if (samples.Length != expected)
            throw new InvalidDataException("Incorrect reference sample count: " + fixture);
        int count = 0, match = 0;
        for (int yy = y; yy < y + height; yy += 4)
            for (int xx = x; xx < x + width; xx += 8)
            {
                if (Convert.ToInt32(samples[count], 16) == Rgb(actual, xx, yy)) match++;
                count++;
            }
        return (double)match / count;
    }

    // Stage-one paddle highlight under the ball. Require its next stripe too,
    // a contiguous span and a single candidate; a single yellow pixel is not evidence.
    public static int? PaddleX(byte[] b)
    {
        var centers = new List<int>();
        for (int x = 290; x < 738;)
        {
            if (Rgb(b, x, 229) != 0xFFFFBB || Rgb(b, x, 230) != 0xFFAA55) { x++; continue; }
            int start = x++;
            while (x < 738 && Rgb(b, x, 229) == 0xFFFFBB && Rgb(b, x, 230) == 0xFFAA55) x++;
            if (x - start >= 28 && x - start <= 36) centers.Add((start + x) / 2);
        }
        return centers.Count == 1 ? centers[0] : (int?)null;
    }
}
"@
}
function FramePath([string]$Case, [int]$Field) { Join-Path $evidence ("$Case\frame-{0:D6}.bmp" -f $Field) }
function Frame([string]$Case, [int]$Field) { ,([CopperzoidScreenProbe]::Read((FramePath $Case $Field))) }
$logo = Join-Path $PSScriptRoot 'reference\title-rgb.txt'
$hud = Join-Path $PSScriptRoot 'reference\gameplay-rgb.txt'
function Screen([byte[]]$Bmp) {
    $title = [CopperzoidScreenProbe]::Similarity($logo,$Bmp,281,80,600,48)
    $game = [CopperzoidScreenProbe]::Similarity($hud,$Bmp,754,51,124,145)
    if ($title -ge 0.95 -and $game -lt 0.85) { return 'Title' }
    if ($game -ge 0.95 -and $title -lt 0.85) { return 'Stage 1' }
    return 'Unknown'
}
Demand ((Screen (Frame 'no-fire' 1)) -eq 'Unknown') 'A blank boot frame was misidentified'
foreach ($case in $caseNames) {
    $final = Get-Content -LiteralPath (Join-Path $evidence "$case\frame-001620.json") -Raw | ConvertFrom-Json
    Demand ($final.frame -eq 1620 -and $final.unsupported -eq $null -and $final.videoUnsupported -eq $null) "Incomplete or unsupported replay: $case"
    Demand ((Screen (Frame $case 1400)) -eq 'Title' -and (Screen (Frame $case 1490)) -eq 'Title') "No stable title in $case"
}
Demand ((Screen (Frame 'no-fire' 1520)) -eq 'Title' -and (Screen (Frame 'no-fire' 1610)) -eq 'Title') 'No-fire control did not stay on the title'
foreach($case in @('neutral',$LeftCase,$RightCase,'right-repeat')) {
    Demand ((Screen (Frame $case 1520)) -eq 'Stage 1' -and (Screen (Frame $case 1610)) -eq 'Stage 1') "Gameplay HUD was not found after fire in $case"
}
$center = [CopperzoidScreenProbe]::PaddleX((Frame 'neutral' 1610))
$left = [CopperzoidScreenProbe]::PaddleX((Frame $LeftCase 1610))
$right = [CopperzoidScreenProbe]::PaddleX((Frame $RightCase 1610))
Demand ($null -ne $center -and $null -ne $left -and $null -ne $right) 'Paddle could not be located uniquely'
foreach($case in @('neutral',$LeftCase,$RightCase)) {
    Demand ([CopperzoidScreenProbe]::PaddleX((Frame $case 1579)) -eq $center) "Paddle was not centered before directional input in $case"
}
Demand ($left -lt ($center - 80) -and $right -gt ($center + 80)) 'Paddle did not move away from neutral in both expected directions'
foreach ($field in 1490,1520,1579,1590,1600,1610) {
    Demand ((Get-FileHash -LiteralPath (FramePath 'right' $field)).Hash -eq (Get-FileHash -LiteralPath (FramePath 'right-repeat' $field)).Hash) "Right replay differs at field $field"
}
[ordered]@{
    result='pass'; target='Copperzoid Aminet ADF'; profile='PAL A500 OCS 8371, 68000, 512 KiB Chip + 512 KiB Slow, stock Kickstart 1.3'
    adfSha256=$expectedAdf; romSha256=$expectedRom; titleObserved=@(1400,1490); fireAt=1500
    stage1Observed=1520; noFireAt1610='Title'; steeringField=1610; nativeFramebufferPaddleX=@{left=$left; neutral=$center; right=$right}
    withoutDirectionBefore1579=$true; bitIdenticalRepeatedRightScreens=6
} | ConvertTo-Json -Depth 4
