# SPDX-FileCopyrightText: 2026 TrayKey contributors
# SPDX-License-Identifier: GPL-3.0-or-later
# With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

<#
.SYNOPSIS
    Measures what the tray app costs while it is idle: CPU, memory, handles, GDI objects and wake-ups.

.DESCRIPTION
    Starts the app, waits for it to settle, samples it for a while, prints a summary against the budget and stops the
    copy it started. Run it on a Release build, and on a quiet machine: it lists every process above 1 % of a core first
    and refuses to start if there is any, since a measurement taken next to a busy process (an orphaned search, an
    antivirus scan, an evaluation run) measures that process.

    Three states are measured, one per run:
      Nothing      No player holds the audio device. The app should cost nothing.
      SilentStream A stream of digital silence is held open, as a paused player does. Silent blocks must
                   not wake the analysis loop.
      Paused       The app is paused from its tray menu, so nothing is captured. Pause it during the
                   settle time.

    Wake-ups are context switches per second, summed over the app's threads: the closest thing Windows
    offers without tracing to "how often does the app wake itself". A .NET process is never at exactly
    zero (the runtime keeps a few threads of its own), so the figure is judged against a build's own
    history and against Nothing, not against zero.

.PARAMETER Exe
    The tray executable to measure, from a Release build or publish.

.PARAMETER State
    Nothing, SilentStream or Paused.

.PARAMETER Minutes
    How long to sample. Default 10.

.PARAMETER IntervalSeconds
    Seconds between samples. Default 10.

.PARAMETER SettleSeconds
    Seconds to wait after starting the app before sampling. Default 30.

.PARAMETER Out
    Where to write the samples as CSV. Default: a file in the temp folder.

.PARAMETER Force
    Measure even though the machine is not quiet. The result is then not a measurement of the app.

.EXAMPLE
    dotnet publish src/TrayKey.Tray -c Release -r win-x64 --self-contained -o $env:TEMP\traykey-measure
    pwsh tools/measure-idle.ps1 -Exe $env:TEMP\traykey-measure\TrayKey.exe -State Nothing
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Exe,
    [ValidateSet('Nothing', 'SilentStream', 'Paused')][string]$State = 'Nothing',
    [ValidateRange(1, 1440)][int]$Minutes = 10,
    [ValidateRange(1, 600)][int]$IntervalSeconds = 10,
    [ValidateRange(0, 600)][int]$SettleSeconds = 30,
    [string]$Out,
    [switch]$Force
)

$ErrorActionPreference = 'Stop'

# The CPU budget. The working set is recorded, not judged: there is no memory limit.
$CpuBudgetPercentOfCore = 0.5

Add-Type -Namespace TrayKey -Name Native -MemberDefinition @'
[System.Runtime.InteropServices.DllImport("user32.dll")]
public static extern uint GetGuiResources(System.IntPtr process, uint flags);
'@

function Get-BusyProcesses {
    # CPU used by every process over five seconds, as a percentage of one core.
    $before = @{}
    foreach ($p in Get-Process) { try { $before[$p.Id] = $p.TotalProcessorTime.TotalSeconds } catch { } }
    Start-Sleep -Seconds 5
    foreach ($p in Get-Process) {
        if ($p.Id -eq $PID -or -not $before.ContainsKey($p.Id)) { continue }
        try { $used = ($p.TotalProcessorTime.TotalSeconds - $before[$p.Id]) / 5 * 100 } catch { continue }
        if ($used -gt 1) { [pscustomobject]@{ Name = $p.ProcessName; Id = $p.Id; Percent = [math]::Round($used, 1) } }
    }
}

function Get-ContextSwitches([int]$ProcessId) {
    # Cumulative, per thread; threads that exit take their count with them, so a delta is clamped at zero.
    $threads = Get-CimInstance Win32_PerfRawData_PerfProc_Thread -Filter "IDProcess=$ProcessId"
    ($threads | Measure-Object -Property ContextSwitchesPersec -Sum).Sum
}

function Get-Median([double[]]$Values) {
    $sorted = $Values | Sort-Object
    $middle = [int][math]::Floor($sorted.Count / 2)
    if ($sorted.Count % 2 -eq 1) { $sorted[$middle] } else { ($sorted[$middle - 1] + $sorted[$middle]) / 2 }
}

if (-not (Test-Path $Exe)) { throw "No such executable: $Exe" }
if (-not $Out) { $Out = Join-Path $env:TEMP ("traykey-idle-{0}-{1:yyyyMMdd-HHmmss}.csv" -f $State, (Get-Date)) }

if (-not $Force) {
    Write-Host 'Checking that the machine is quiet (5 s)...'
    $busy = @(Get-BusyProcesses)
    if ($busy.Count -gt 0) {
        Write-Host 'Not quiet: these processes each use more than 1 % of a core.' -ForegroundColor Yellow
        $busy | Sort-Object Percent -Descending | Format-Table -AutoSize | Out-String | Write-Host
        Write-Host 'Stop them (or wait for them) and run again. -Force measures anyway, but it will not be a measurement of the app.'
        exit 2
    }
}

$silence = $null
$app = Start-Process -FilePath $Exe -PassThru
try {
    Write-Host "Started $($app.ProcessName) (pid $($app.Id)); settling for $SettleSeconds s."
    if ($State -eq 'Paused') { Write-Host 'Pause the app from its tray menu now.' -ForegroundColor Cyan }
    if ($State -eq 'SilentStream') {
        # A looping stream of zeros through the default output device, as a paused player leaves open.
        $wav = Join-Path $env:TEMP 'traykey-silence.wav'
        $rate = 8000; $bytes = $rate * 10
        $stream = [IO.File]::Create($wav)
        $w = New-Object IO.BinaryWriter($stream)
        $w.Write([Text.Encoding]::ASCII.GetBytes('RIFF')); $w.Write([int](36 + $bytes)); $w.Write([Text.Encoding]::ASCII.GetBytes('WAVEfmt '))
        $w.Write([int]16); $w.Write([int16]1); $w.Write([int16]1); $w.Write([int]$rate); $w.Write([int]$rate); $w.Write([int16]1); $w.Write([int16]8)
        $w.Write([Text.Encoding]::ASCII.GetBytes('data')); $w.Write([int]$bytes); $w.Write([byte[]](@(128) * $bytes))
        $w.Dispose()
        $silence = New-Object System.Media.SoundPlayer $wav
        $silence.PlayLooping()
    }

    Start-Sleep -Seconds $SettleSeconds
    $app.Refresh()
    if ($app.HasExited) { throw 'The app exited during the settle time. Is another copy already running? Close it and run again.' }

    $samples = New-Object System.Collections.Generic.List[object]
    $count = [math]::Max(1, [int][math]::Floor($Minutes * 60 / $IntervalSeconds))
    $lastCpu = $app.TotalProcessorTime.TotalSeconds
    $lastSwitches = Get-ContextSwitches $app.Id
    $lastTime = [Diagnostics.Stopwatch]::GetTimestamp()

    Write-Host "Sampling $count times, $IntervalSeconds s apart ($Minutes min)."
    for ($i = 1; $i -le $count; $i++) {
        Start-Sleep -Seconds $IntervalSeconds
        $app.Refresh()
        if ($app.HasExited) { throw "The app exited after $i samples." }

        $now = [Diagnostics.Stopwatch]::GetTimestamp()
        $elapsed = [Diagnostics.Stopwatch]::GetElapsedTime($lastTime, $now).TotalSeconds
        $cpu = $app.TotalProcessorTime.TotalSeconds
        $switches = Get-ContextSwitches $app.Id
        $samples.Add([pscustomobject]@{
            Seconds       = [math]::Round($i * $IntervalSeconds)
            CpuPercent    = [math]::Round(($cpu - $lastCpu) / $elapsed * 100, 3)
            WorkingSetMB  = [math]::Round($app.WorkingSet64 / 1MB, 1)
            PrivateMB     = [math]::Round($app.PrivateMemorySize64 / 1MB, 1)
            Handles       = $app.HandleCount
            GdiObjects    = [TrayKey.Native]::GetGuiResources($app.Handle, 0)
            WakeupsPerSec = [math]::Round([math]::Max(0, $switches - $lastSwitches) / $elapsed, 2)
        })
        ($lastCpu, $lastSwitches, $lastTime) = ($cpu, $switches, $now)
    }

    $samples | Export-Csv -Path $Out -NoTypeInformation
}
finally {
    if ($silence) { $silence.Stop() }
    if ($app -and -not $app.HasExited) { Stop-Process -Id $app.Id }
}

# Summary. "Trend" is the median of the last third minus the median of the first third: what a leak looks like.
function Get-Trend([string]$Column) {
    $third = [math]::Max(1, [int][math]::Floor($samples.Count / 3))
    $first = Get-Median ([double[]]($samples | Select-Object -First $third | ForEach-Object { $_.$Column }))
    $last = Get-Median ([double[]]($samples | Select-Object -Last $third | ForEach-Object { $_.$Column }))
    $last - $first
}

$cpuMedian = Get-Median ([double[]]($samples | ForEach-Object { $_.CpuPercent }))
$cpuMax = ($samples | Measure-Object CpuPercent -Maximum).Maximum
$wsMedian = Get-Median ([double[]]($samples | ForEach-Object { $_.WorkingSetMB }))
$wsMax = ($samples | Measure-Object WorkingSetMB -Maximum).Maximum
$wakeMedian = Get-Median ([double[]]($samples | ForEach-Object { $_.WakeupsPerSec }))

Write-Host ''
Write-Host ("State {0}, {1} samples over {2} min, machine {3}" -f $State, $samples.Count, $Minutes, $(if ($Force) { 'NOT checked (-Force)' } else { 'quiet' }))
Write-Host ("  CPU            median {0:N3} %, max {1:N3} % of one core   (budget under {2} %)" -f $cpuMedian, $cpuMax, $CpuBudgetPercentOfCore)
Write-Host ("  Working set    median {0:N1} MB, max {1:N1} MB           (recorded; no limit)" -f $wsMedian, $wsMax)
Write-Host ("  Private bytes  trend {0:+0.0;-0.0;0.0} MB   Handles trend {1:+0;-0;0}   GDI objects trend {2:+0;-0;0}   (all should be flat)" -f (Get-Trend 'PrivateMB'), (Get-Trend 'Handles'), (Get-Trend 'GdiObjects'))
Write-Host ("  Wake-ups       median {0:N2} per second (context switches over all threads)" -f $wakeMedian)
Write-Host ("  Samples        $Out")

$failed = $cpuMedian -ge $CpuBudgetPercentOfCore
if ($failed) { Write-Host 'Over budget.' -ForegroundColor Red; exit 1 }
Write-Host 'Within budget.' -ForegroundColor Green
