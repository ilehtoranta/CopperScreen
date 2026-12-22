# Windows development measurement only. The probe must already be built.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$OutputDirectory,
    [string]$Binary = "$PSScriptRoot/bin/Release/net10.0/RunAheadProbe.dll",
    [ValidateRange(1,10000)][int]$Samples = 120,
    [int]$OwnerCpu = 2,
    [int]$WorkerCpu = 4,
    [switch]$Paced,
    [switch]$Compare,
    [switch]$Branches,
    [int[]]$ParallelCpus,
    [switch]$Economy
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$parallel = $PSBoundParameters.ContainsKey('ParallelCpus')
if ($Economy -and !$parallel) { throw 'Economy requires ParallelCpus.' }
if (@($Paced,$Compare,$Branches,$parallel | Where-Object { $_ }).Count -gt 1) { throw 'Choose one probe mode.' }
if ($parallel -and ($ParallelCpus.Count -notin 2,4 -or $PSBoundParameters.ContainsKey('WorkerCpu'))) {
    throw 'Specify two or four ParallelCpus instead of WorkerCpu.'
}
if (!$IsWindows) { throw 'Windows PowerShell Core required for native telemetry.' }
$scripts = "$PSScriptRoot/../../scripts"
Import-Module "$scripts/qualification/CopperScreen.Qualification.psm1" -Force
Import-Module "$scripts/qualification/CopperScreen.IdleBuildNodes.psm1" -Force
Import-Module "$scripts/qualification/CopperScreen.AdditionalBenchmarkJobs.psm1" -Force
. "$scripts/agnus-g6-host-load.ps1"
$topology = @(Get-CopperScreenQualificationTopology)
$ids = @($OwnerCpu)
if ($parallel) { $ids += $ParallelCpus } else { $ids += $WorkerCpu }
$selected = @($topology | Where-Object Cpu -In $ids)
if (@($topology.Group | Select-Object -Unique).Count -ne 1 -or $topology[0].Group -ne 0 -or
    @($topology.Efficiency | Select-Object -Unique).Count -ne 1 -or
    $topology.Count -ne @(Get-G6ProcessorCounters).Count -or
    $selected.Count -ne $ids.Count -or @($selected.Core | Select-Object -Unique).Count -ne $ids.Count) {
    throw 'Select distinct physical cores in one homogeneous group.'
}
$mask = [int64]0
foreach ($id in $ids) { $mask = $mask -bor ([int64]1 -shl $id) }
$binary = (Resolve-Path -LiteralPath $Binary).Path
$out = (New-Item -ItemType Directory -Path $OutputDirectory).FullName
$errors = [Collections.Generic.List[string]]::new()
$state = @{}
$record = [ordered]@{
    Protocol = if ($Economy) { 'CopperScreen.RunAhead/7' } elseif ($parallel) { 'CopperScreen.RunAhead/6' } elseif ($Branches) { 'CopperScreen.RunAhead/5' } elseif ($Compare) { 'CopperScreen.RunAhead/4' } elseif ($Paced) { 'CopperScreen.RunAhead/3' } else { 'CopperScreen.RunAhead/2' }
    SelectedCpus = $ids
    Status = 'INVALID / RERUN'
    Violations = $errors
    Cpu = (Get-CimInstance Win32_Processor).Name
    Topology = $topology
    Priority = 'Normal'
    Affinity = $mask
    PowerPlan = (powercfg /getactivescheme)
    Binaries = @(Get-ChildItem (Split-Path $binary) -Filter *.dll -File | ForEach-Object {
        @{ Name=$_.Name; SHA256=(Get-FileHash -LiteralPath $_.FullName).Hash }
    })
}

function Read-ProbeSnapshot($process) {
    $snap = Get-G6HostSnapshot
    $used = $null
    if ($process -and !$process.HasExited) {
        $process.Refresh()
        if ($process.PriorityClass -ne 'Normal' -or $process.ProcessorAffinity.ToInt64() -ne $mask) {
            throw 'Lost probe placement.'
        }
        $used = $process.TotalProcessorTime.TotalSeconds
    }
    $snap | Add-Member Nodes @(Get-CopperScreenBuildNodeSnapshot)
    $snap.Workloads += @(Get-CopperScreenAdditionalBenchmarkJobs)
    $snap.Workloads += @(Get-CimInstance Win32_Process -Filter "Name='dotnet.exe'" | Where-Object {
        (!$process -or $_.ProcessId -ne $process.Id) -and $_.CommandLine -match '(RunAheadProbe|Lightweight\.Runner)\.dll'
    } | ForEach-Object { "Runner[$($_.ProcessId)]" })
    $snap | Add-Member ProbeSeconds $used
    return $snap
}

function Write-ProbeInterval($before, $after, $phase) {
    # Keep the existing single-CPU helper unchanged. Both snapshots have
    # BenchmarkSeconds=0, so these are gross native loads for each chosen CPU.
    $loads = foreach ($cpu in $selected) {
        $siblings = @($topology | Where-Object Core -eq $cpu.Core | ForEach-Object Cpu)
        Get-G6HostLoad $before $after $cpu.Cpu $siblings
    }
    $load = $loads[0]
    $own = 0.0
    if ($null -ne $before.ProbeSeconds -and $null -ne $after.ProbeSeconds) {
        $own = 100 * ($after.ProbeSeconds - $before.ProbeSeconds) / $load.Seconds
        if ($own -lt 0 -or $own -gt (100 * $ids.Count + 10)) { throw 'Invalid probe CPU delta.' }
    }
    # The sum of all residuals conservatively bounds interference on any
    # selected CPU. Charge the full start and exit intervals as external load.
    $load.Selected = [Math]::Max(0.0, ($loads.Selected | Measure-Object -Sum).Sum - $own)
    $load.Package = [Math]::Max(0.0, $load.Package - $own / $topology.Count)
    $load.Sibling = ($loads.Sibling | Measure-Object -Maximum).Maximum
    $idle = @(Get-CopperScreenIdleBuildNodeIds $before.Nodes $after.Nodes)
    $load.Workloads = @($load.Workloads | Where-Object {
        !($_ -match '(?i)^MSBuild\.exe\[(\d+)\]$' -and $idle -contains [int]$Matches[1])
    })
    $load | Add-Member Phase $phase
    $load | Add-Member ProbePercent $own
    $load | ConvertTo-Json -Compress | Add-Content "$out/telemetry.jsonl"
    try { Update-G6HostLoadState $state $load 25 25 10 }
    catch { $errors.Add("$phase $($_.Exception.Message)") }
}

$process = $null
try {
    $before = Read-ProbeSnapshot $null
    foreach ($phase in 'preflight','ntsc','cooldown','pal','cooldown') {
        $start = $before.TimeSeconds
        $process = $null
        if ($phase -in 'ntsc','pal') {
            $arguments = @("`"$binary`"")
            if ($Paced) { $arguments += '--paced' }
            if ($Compare) { $arguments += '--compare' }
            if ($Branches) { $arguments += '--branches' }
            if ($Economy) { $arguments += '--economy' }
            elseif ($parallel) { $arguments += '--parallel' }
            $arguments += @($phase,$Samples,"`"$out/$phase.json`"",$OwnerCpu,($ids[1..($ids.Count-1)] -join ','))
            $process = Start-Process dotnet -ArgumentList $arguments `
                -WindowStyle Hidden -PassThru -RedirectStandardError "$out/$phase.log"
        }
        do {
            Start-Sleep -Seconds 1
            $after = Read-ProbeSnapshot $process
            Write-ProbeInterval $before $after $phase
            $before = $after
        } while (($process -and $null -ne $after.ProbeSeconds) -or
                 (!$process -and $after.TimeSeconds - $start -lt 10))
        if ($process) {
            $process.WaitForExit()
            if ($process.ExitCode -ne 0) { throw "Probe failed. See $phase.log" }
            $result = Get-Content "$out/$phase.json" -Raw | ConvertFrom-Json
            $sampleCount = if ($parallel) {
                $expected = if ($ParallelCpus.Count -eq 4) { 12 } else { 8 }
                if ($Economy) {
                    $expected -= 4
                    if (@($result.Runs | Where-Object { $_.Trial.FullPlanControl }).Count) { throw 'Unpaced control.' }
                }
                if ($result.Runs.Count -ne $expected -or ($result.workerCpus -join ',') -ne ($ParallelCpus -join ',') -or
                    $result.ownerCpu -ne $OwnerCpu -or @($result.Runs | Where-Object { $_.Trial.ForcedStall -or $_.Trial.Samples.Count -ne $Samples }).Count) {
                    throw 'Incomplete parallel comparison.'
                }
                $result.Count
            } elseif ($Branches) {
                if ($result.Runs.Count -ne 8 -or @($result.Runs | Where-Object { $_.Trial.ForcedStall -or $_.Trial.Samples.Count -ne $Samples }).Count) {
                    throw 'Incomplete branch comparison.'
                }
                $result.Count
            } elseif ($Compare) {
                if ($result.Runs.Count -ne 4 -or @($result.Runs | Where-Object { $_.Paced.Samples.Count -ne $Samples }).Count) {
                    throw 'Incomplete transition comparison.'
                }
                $result.Count
            } elseif ($Paced) { $result.Paced.Samples.Count } else { $result.Persistent.Samples.Count }
            if ($result.Protocol -ne $record.Protocol -or !$result.ReplayVerified -or
                $sampleCount -ne $Samples -or $result.Count -ne $Samples -or $result.Standard -ne $phase) {
                throw 'Incomplete probe output.'
            }
        }
    }
    if (!$errors.Count) { $record.Status = 'MONITORED DEVELOPMENT OBSERVATION' }
}
catch {
    $errors.Add($_.Exception.Message)
    throw
}
finally {
    if ($process) { $process.WaitForExit() }
    $record | ConvertTo-Json -Depth 6 | Set-Content "$out/host.json"
}
if ($errors.Count) { throw "INVALID / RERUN. See $out/host.json" }
