$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
Import-Module (Join-Path $PSScriptRoot '../qualification/CopperScreen.Qualification.psm1') -Force
. (Join-Path $PSScriptRoot '../agnus-g6-host-load.ps1')
# Recorded lores, hires, and Lemmings identities from the 2026-10-12 baseline.
# Keep them here as parser fixtures so CI can run without the historical report.
$identities = @(
    'engine=lightweight-a500 workload=paula-dma-wide executionMode=Interpreter cpuMode=conservative-batch warmup=600 frames=7200 completed=7800 cycle=1108395730 cpu=0x61B8E8E422AA0567 hardware=0x2F1CDAE2DDCFA737 output=0x516B826B90FE2CD7 pixels=284204 audioSamples=1924 pcm=real allocated=0 adf=False unsupported=none'
    'engine=lightweight-a500 workload=paula-dma-wide-hires executionMode=Interpreter cpuMode=conservative-batch warmup=600 frames=7200 completed=7800 cycle=1108395726 cpu=0x9453D8C5C72902D3 hardware=0x09554374C200BE7A output=0x342F83A04C3EBCF6 pixels=284204 audioSamples=1924 pcm=real allocated=0 adf=False unsupported=none'
    'engine=lightweight-a500 workload=image executionMode=Interpreter cpuMode=conservative-batch warmup=14520 frames=3600 completed=18120 cycle=2574756850 cpu=0x505451D28DF1C053 hardware=0x20084440BFE4BC5A output=0x9DE548805866DC63 pixels=284204 audioSamples=1922 pcm=real allocated=0 adf=True unsupported=none'
)
$checks = 0
$contracts = @{
    'PERFORMANCE_BASELINE_2026-10-12.json' = 'BA7A5977E0F3F2E2B984F393220CECAA3393E326E458A452F9DBF7BA4803FF00'
    'LEMMINGS_CORRECTNESS_2026-11-02.json' = '663D84DEFAFEA783AA7353EAF50D21F35E9DBD1CAB734AFEA1F850967E7FAEA9'
    'INTERRUPT_BOOKKEEPING_2026-11-02.json' = 'D8AFA045BF53A81CD3E738829BF8D8FE42DE1CA15519193913E0CE7C74720AE8'
}
foreach ($contract in $contracts.GetEnumerator()) {
    $path = Join-Path $PSScriptRoot "../../docs/engine/$($contract.Key)"
    if ((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -cne $contract.Value) {
        throw "Retained measurement contract differs from its protocol hash: $($contract.Key)"
    }
    $checks++
}
function Reject([scriptblock]$Action) {
    $rejected = $false
    try { & $Action | Out-Null } catch { $rejected = $true }
    if (-not $rejected) { throw 'An invalid qualification control was accepted.' }
    $script:checks++
}
foreach ($identity in $identities) {
    $line = $identity.Replace('cycle=', 'fps=123.45 cycle=')
    $sample = Read-CopperScreenBaselineSample $line $identity
    if ($sample.Fps -ne 123.45 -or $sample.Fingerprint -cne $identity) { throw 'Valid complete identity rejected.' }
    $checks++
    if ((Read-CopperScreenBaselineSample ($line.Replace('fps=123.45','fps=123,45')) $identity).Fps -ne 123.45) { throw 'Comma decimal FPS was not parsed consistently.' }; $checks++
    foreach ($change in @(@('allocated=0','allocated=1'),@('pcm=real','pcm=none'),@('pixels=284204','pixels=1'),@('cpu=0x','cpu=0x0'),@('fps=123.45','fps=0'),@('fps=123.45','fps=NaN'),@('fps=123.45','fps=123,45,67'))) {
        $invalid = $line.Replace($change[0],$change[1])
        if ($invalid -ceq $line) { throw "Qualification control did not change $($change[0])." }
        Reject { Read-CopperScreenBaselineSample $invalid $identity }
    }
}
$root = Join-Path ([IO.Path]::GetTempPath()) ('copperscreen-qualification-' + [Guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $root
try {
    $path = Join-Path $root 'capsule.bin'
    [IO.File]::WriteAllBytes($path,[byte[]](1,2,3))
    $frozen = Get-CopperScreenQualificationFile $path
    Assert-CopperScreenQualificationFiles @($frozen); $checks++
    [IO.File]::WriteAllBytes($path,[byte[]](1,2,4))
    Reject { Assert-CopperScreenQualificationFiles @($frozen) }
    Remove-Item -LiteralPath $path
    Reject { Assert-CopperScreenQualificationFiles @($frozen) }
} finally { Remove-Item -LiteralPath $root } # Empty, uniquely owned fixture; no recursive deletion.
Reject { Get-G6HostLoad ([pscustomobject]@{Cores=@{}}) ([pscustomobject]@{Cores=@{}}) 0 @(0) }
Reject { Update-G6HostLoadState @{} ([pscustomobject]@{Seconds=10;Selected=25;Sibling=0;Package=0;Workloads=@()}) 25 25 10 }
Reject { Update-G6HostLoadState @{} ([pscustomobject]@{Seconds=10;Selected=0;Sibling=25;Package=0;Workloads=@()}) 25 25 10 }
Reject { Update-G6HostLoadState @{} ([pscustomobject]@{Seconds=10;Selected=0;Sibling=0;Package=25;Workloads=@()}) 25 25 10 }
Reject { Update-G6HostLoadState @{} ([pscustomobject]@{Seconds=1;Selected=0;Sibling=0;Package=0;Workloads=@('testhost[123]')}) 25 25 10 }
$before = [pscustomobject]@{Cores=@{0=[pscustomobject]@{Time=100;Idle=10}};TimeSeconds=0;BenchmarkSeconds=0;Workloads=@()}
$gap = [pscustomobject]@{Cores=@{0=[pscustomobject]@{Time=200;Idle=20}};TimeSeconds=11;BenchmarkSeconds=0;Workloads=@()}
Reject { Get-G6HostLoad $before $gap 0 @(0) }
$stale = [pscustomobject]@{Cores=@{0=[pscustomobject]@{Time=100;Idle=10}};TimeSeconds=1;BenchmarkSeconds=0;Workloads=@()}
Reject { Get-G6HostLoad $before $stale 0 @(0) }
$state = @{}
Update-G6HostLoadState $state ([pscustomobject]@{Seconds=6;Selected=26;Sibling=0;Package=0;Workloads=@()}) 25 25 10
Update-G6HostLoadState $state ([pscustomobject]@{Seconds=1;Selected=0;Sibling=0;Package=0;Workloads=@()}) 25 25 10
Update-G6HostLoadState $state ([pscustomobject]@{Seconds=6;Selected=26;Sibling=0;Package=0;Workloads=@()}) 25 25 10
if ($state.Selected -ne 6) { throw 'Sustained threshold did not reset below the limit.' }; $checks++
"Qualification tooling controls: $checks passed. These are harness controls, not native or performance acceptance."
