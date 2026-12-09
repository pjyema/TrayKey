# SPDX-FileCopyrightText: 2026 TrayKey contributors
# SPDX-License-Identifier: GPL-3.0-or-later
# With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

<#
.SYNOPSIS
    Measures what the tray app's animation and start-up cost on this machine, and writes the numbers down so two runs can be compared.

.DESCRIPTION
    Runs the copy of TrayKey.exe it is given:
      * --self-test five times: wall time, median;
      * --motion --theme dark --seconds 20 three times with the key tile's beat light and three times with --no-light: frames a
        second, the time between frames, what each view's step and each paint cost, the process's CPU, the Desktop Window Manager's
        CPU, the display's refresh rate; the median of each figure over the three runs;
      * with -Idle, tools/measure-idle.ps1 -State Nothing (ten minutes, on a quiet machine).
    Writes TestResults/perf/<Label>.json and prints the figures as a Markdown table; with -Compare, a before/after/delta table
    against an earlier file.

    --motion shows windows on the screen for about 50 seconds a run: do not use the machine while it runs, and plug a laptop in
    (a laptop on battery runs about 1.4 times slower, so the figures are not comparable). The script refuses on battery unless
    -AllowBattery says the numbers are only a smoke test. It also stops if Windows' Animation effects is off, because then the
    panel does not move: turn it on yourself in Settings > Accessibility > Visual effects; this script never changes it.

.PARAMETER Exe
    The tray executable to measure, from a Release build or publish.

.PARAMETER Label
    A name for this run (letters, digits, dots, dashes, underscores): the file is TestResults/perf/<Label>.json.

.PARAMETER Compare
    An earlier TestResults/perf/<other>.json: print a before/after/delta table against it.

.PARAMETER Idle
    Also measure the idle cost with tools/measure-idle.ps1 (-State Nothing, ten minutes).

.PARAMETER AllowBattery
    Run on battery anyway. The figures are then a smoke test of this script, not a measurement.

.PARAMETER ParseMotion
    Reads a saved --motion report and prints the facts in it as JSON, then exits. The tests use this to check that the script reads what
    --motion prints.

.EXAMPLE
    dotnet build -c Release src/TrayKey.Tray
    pwsh tools/measure-perf.ps1 -Exe src/TrayKey.Tray/bin/Release/net10.0-windows10.0.19041.0/TrayKey.exe -Label baseline
#>
#requires -Version 7
[CmdletBinding()]
param(
    [string]$Exe,
    [string]$Label,
    [string]$Compare,
    [switch]$Idle,
    [switch]$AllowBattery,
    [string]$ParseMotion
)

$ErrorActionPreference = 'Stop'
$invariant = [Globalization.CultureInfo]::InvariantCulture
$repository = Split-Path -Parent $PSScriptRoot

# A number as the tools print it: with a point, or (measure-idle.ps1 formats with the current culture) a decimal comma.
function ConvertTo-Number([string]$Text) {
    $Text = $Text.Trim()
    if ($Text.Contains(',') -and -not $Text.Contains('.')) { $Text = $Text.Replace(',', '.') }
    [double]::Parse($Text, $invariant)
}

# What one --motion run printed, as facts. A fact the report does not state is $null: nothing is guessed.
function ConvertFrom-MotionReport([string[]]$Lines) {
    $run = [ordered]@{
        theme = $null; seconds = $null; scalePercent = $null; logicalProcessors = $null; refreshHz = $null
        fpsMedian = $null; fpsLowest = $null; fpsHighest = $null; fpsMean = $null
        cpuPercent = $null; dwmCpuPercent = $null; layouts = $null
        tileFramesDrawn = $null; framesStepped = $null; notesBarsDrawn = $null; allocatedBytesPerFrame = $null
        animationEffectsOff = $false
        timings = [ordered]@{}
    }
    foreach ($line in $Lines) {
        if ($line -match "Animation effects is off") { $run.animationEffectsOff = $true }
        elseif ($line -match '^Motion, (?<theme>\S+) theme, (?<seconds>\d+) s measured after a \d+ s warm-up, (?<scale>\d+) % display scale, (?<processors>\d+) logical processors') {
            $run.theme = $Matches.theme; $run.seconds = [int]$Matches.seconds
            $run.scalePercent = [int]$Matches.scale; $run.logicalProcessors = [int]$Matches.processors
        }
        elseif ($line -match '^\s*display refresh rate: (?<hz>\d+) Hz') { $run.refreshHz = [int]$Matches.hz }
        elseif ($line -match '^\s*frames per second: median (?<median>[\d.]+), lowest (?<low>\d+), highest (?<high>\d+) \(mean (?<mean>[\d.]+)\)') {
            $run.fpsMedian = ConvertTo-Number $Matches.median; $run.fpsLowest = [int]$Matches.low
            $run.fpsHighest = [int]$Matches.high; $run.fpsMean = ConvertTo-Number $Matches.mean
        }
        elseif ($line -match '^\s*CPU: (?<cpu>[\d.]+) % of one core') { $run.cpuPercent = ConvertTo-Number $Matches.cpu }
        elseif ($line -match '^\s*dwm\.exe CPU: (?<dwm>[\d.]+) % of one core') { $run.dwmCpuPercent = ConvertTo-Number $Matches.dwm }
        elseif ($line -match '^\s*layouts during the measurement: (?<n>\d+)') { $run.layouts = [int]$Matches.n }
        elseif ($line -match '^\s*key tile frames drawn: (?<drawn>\d+) of (?<stepped>\d+) frames stepped') {
            $run.tileFramesDrawn = [int]$Matches.drawn; $run.framesStepped = [int]$Matches.stepped
        }
        elseif ($line -match '^\s*notes bars drawn: (?<n>\d+)') { $run.notesBarsDrawn = [int]$Matches.n }
        elseif ($line -match '^\s*allocated per frame: (?<n>\d+) bytes') { $run.allocatedBytesPerFrame = [int]$Matches.n }
        elseif ($line -match '^\s*timing (?<what>.+?): n (?<count>\d+), p50 (?<p50>[\d.]+) ms, p95 (?<p95>[\d.]+) ms, max (?<max>[\d.]+) ms') {
            $run.timings[$Matches.what] = [ordered]@{
                count = [int]$Matches.count
                p50 = ConvertTo-Number $Matches.p50
                p95 = ConvertTo-Number $Matches.p95
                max = ConvertTo-Number $Matches.max
            }
        }
    }
    $run
}

if ($ParseMotion) {
    ConvertFrom-MotionReport (Get-Content -LiteralPath $ParseMotion) | ConvertTo-Json -Depth 5
    exit 0
}

if (-not $Exe -or -not $Label) { throw 'Give -Exe (the TrayKey.exe to measure) and -Label (a name for this run).' }
if ($Label -notmatch '^[A-Za-z0-9._-]+$') { throw "-Label may hold letters, digits, dots, dashes and underscores only: '$Label'." }
if (-not (Test-Path -LiteralPath $Exe)) { throw "No such executable: $Exe" }
if ($Compare -and -not (Test-Path -LiteralPath $Compare)) { throw "No such file to compare with: $Compare" }
$Exe = (Resolve-Path -LiteralPath $Exe).Path

Add-Type -AssemblyName System.Windows.Forms
$power = [string][System.Windows.Forms.SystemInformation]::PowerStatus.PowerLineStatus
if ($power -eq 'Offline' -and -not $AllowBattery) {
    Write-Host 'This PC is running on battery, and it then runs about 1.4 times slower: plug it in, or pass -AllowBattery for a smoke test whose figures are not a measurement.' -ForegroundColor Yellow
    exit 3
}

function Get-Median([double[]]$Values) {
    if ($Values.Count -eq 0) { return $null }
    $sorted = $Values | Sort-Object
    $middle = [int][math]::Floor($sorted.Count / 2)
    if ($sorted.Count % 2 -eq 1) { $sorted[$middle] } else { ($sorted[$middle - 1] + $sorted[$middle]) / 2 }
}

# Runs the app (a GUI program, so only a redirected start waits for it) and returns its exit code, its output and how long it took.
function Invoke-App([string[]]$Arguments, [int]$TimeoutSeconds) {
    $out = [IO.Path]::GetTempFileName()
    $err = [IO.Path]::GetTempFileName()
    try {
        $quoted = $Arguments | ForEach-Object { if ($_ -match '\s') { '"' + $_ + '"' } else { $_ } }
        $watch = [Diagnostics.Stopwatch]::StartNew()
        $process = Start-Process -FilePath $Exe -ArgumentList $quoted -PassThru -RedirectStandardOutput $out -RedirectStandardError $err
        $null = $process.Handle        # without this, a process started with -PassThru can lose its exit code
        if (-not $process.WaitForExit($TimeoutSeconds * 1000)) {
            Stop-Process -Id $process.Id -Force
            throw "TrayKey.exe $($Arguments -join ' ') did not finish in $TimeoutSeconds s."
        }
        $watch.Stop()
        [pscustomobject]@{ ExitCode = $process.ExitCode; Seconds = $watch.Elapsed.TotalSeconds; Lines = @(Get-Content -LiteralPath $out) + @(Get-Content -LiteralPath $err) }
    }
    finally {
        Remove-Item -LiteralPath $out, $err -Force -ErrorAction SilentlyContinue
    }
}

$cpuName = (Get-CimInstance Win32_Processor | Select-Object -First 1).Name.Trim()
$commit = try { (git -C $repository rev-parse --short HEAD 2>$null) } catch { $null }
Write-Host "Measuring $Exe as '$Label' on $cpuName ($([Environment]::ProcessorCount) logical processors), power: $power."

# --self-test, five times.
Write-Host 'Self-test x5 ...'
$selfTest = 1..5 | ForEach-Object { Invoke-App @('--self-test') 120 }
$selfTestFailures = @($selfTest | Where-Object { $_.ExitCode -ne 0 }).Count
$selfTestSeconds = [double[]]($selfTest | ForEach-Object { [math]::Round($_.Seconds, 3) })

# --motion, three runs with the light and three without.
$scratch = Join-Path ([IO.Path]::GetTempPath()) "kft-perf-$Label"
function Measure-Motion([bool]$Light) {
    $kind = if ($Light) { 'light' } else { 'no-light' }
    $runs = foreach ($n in 1..3) {
        Write-Host "Motion, $kind, run $n of 3 (about 50 s; windows show on screen) ..."
        $folder = Join-Path $scratch "$kind-$n"
        $arguments = @('--motion', $folder, '--theme', 'dark', '--seconds', '20') + $(if ($Light) { @() } else { @('--no-light') })
        $result = Invoke-App $arguments 300
        Remove-Item -LiteralPath $folder -Recurse -Force -ErrorAction SilentlyContinue
        $run = ConvertFrom-MotionReport $result.Lines
        if ($run.animationEffectsOff) {
            Write-Host "Windows' Animation effects is off on this PC, so the panel does not move and there is nothing to measure. Turn it on in Settings > Accessibility > Visual effects (this script never changes it), then run again." -ForegroundColor Yellow
            exit 4
        }
        if ($result.ExitCode -ne 0 -or $null -eq $run.fpsMedian) { throw "--motion ($kind, run $n) did not report a frame rate (exit code $($result.ExitCode)):`n$($result.Lines -join "`n")" }
        $run
    }

    # The median of each figure over the runs; a timing slot's median is taken per field.
    $scalars = 'seconds', 'refreshHz', 'fpsMedian', 'fpsLowest', 'fpsHighest', 'fpsMean', 'cpuPercent', 'dwmCpuPercent', 'layouts', 'tileFramesDrawn', 'framesStepped', 'notesBarsDrawn', 'allocatedBytesPerFrame'
    $median = [ordered]@{ scalePercent = $runs[0].scalePercent; logicalProcessors = $runs[0].logicalProcessors }
    foreach ($name in $scalars) {
        $values = [double[]]@($runs | Where-Object { $null -ne $_.$name } | ForEach-Object { $_.$name })
        $median[$name] = Get-Median $values
    }
    $median.timings = [ordered]@{}
    foreach ($what in ($runs | ForEach-Object { $_.timings.Keys } | Sort-Object -Unique)) {
        $slot = [ordered]@{}
        foreach ($field in 'count', 'p50', 'p95', 'max') {
            $slot[$field] = Get-Median ([double[]]@($runs | Where-Object { $_.timings.Contains($what) } | ForEach-Object { $_.timings[$what][$field] }))
        }
        $median.timings[$what] = $slot
    }
    [ordered]@{ runs = @($runs); median = $median }
}
$motionLight = Measure-Motion $true
$motionNoLight = Measure-Motion $false
Remove-Item -LiteralPath $scratch -Recurse -Force -ErrorAction SilentlyContinue

# Idle, if asked: ten minutes, on a quiet machine (measure-idle.ps1 refuses otherwise).
$idleResult = $null
if ($Idle) {
    Write-Host 'Idle (State Nothing), ten minutes ...'
    $lines = @(& pwsh -NoProfile -File (Join-Path $PSScriptRoot 'measure-idle.ps1') -Exe $Exe -State Nothing 2>&1 | ForEach-Object { "$_" })
    $exitCode = $LASTEXITCODE
    $lines | ForEach-Object { Write-Host "  $_" }
    $idleResult = [ordered]@{ exitCode = $exitCode; quiet = $exitCode -ne 2; cpuMedianPercent = $null; cpuMaxPercent = $null; workingSetMedianMB = $null; wakeupsMedianPerSecond = $null; privateMBAfter60s = $null; workingSetMBAfter60s = $null }
    foreach ($line in $lines) {
        if ($line -match 'CPU\s+median ([\d.,]+) %, max ([\d.,]+) %') { $idleResult.cpuMedianPercent = ConvertTo-Number $Matches[1]; $idleResult.cpuMaxPercent = ConvertTo-Number $Matches[2] }
        elseif ($line -match 'Working set\s+median ([\d.,]+) MB') { $idleResult.workingSetMedianMB = ConvertTo-Number $Matches[1] }
        elseif ($line -match 'Wake-ups\s+median ([\d.,]+) per second') { $idleResult.wakeupsMedianPerSecond = ConvertTo-Number $Matches[1] }
        elseif ($line -match 'Samples\s+(.+\.csv)\s*$') {
            # The sample 30 s into sampling is 60 s after the app started (measure-idle settles for 30 s first).
            $csv = $Matches[1]
            if (Test-Path -LiteralPath $csv) {
                $row = Import-Csv -LiteralPath $csv | Where-Object { [int]$_.Seconds -ge 30 } | Select-Object -First 1
                if ($row) { $idleResult.privateMBAfter60s = ConvertTo-Number $row.PrivateMB; $idleResult.workingSetMBAfter60s = ConvertTo-Number $row.WorkingSetMB }
            }
        }
    }
}

$result = [ordered]@{
    label = $Label
    date = (Get-Date).ToString('s')
    commit = $commit
    exe = $Exe
    machine = [ordered]@{
        cpu = $cpuName
        logicalProcessors = [Environment]::ProcessorCount
        os = [Environment]::OSVersion.VersionString
        power = $power
        refreshHz = $motionLight.median.refreshHz
        scalePercent = $motionLight.median.scalePercent
    }
    smokeTest = [bool]($power -eq 'Offline')
    selfTest = [ordered]@{ runs = 5; failures = $selfTestFailures; seconds = $selfTestSeconds; medianSeconds = Get-Median $selfTestSeconds }
    motion = [ordered]@{ light = $motionLight; noLight = $motionNoLight }
    idle = $idleResult
}
$folder = Join-Path $repository 'TestResults/perf'
New-Item -ItemType Directory -Force -Path $folder | Out-Null
$path = Join-Path $folder "$Label.json"
$result | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $path -Encoding utf8
Write-Host "Wrote $path"

# The figures, as a Markdown table. A row is a name and a function of one result file; a missing figure is a dash.
function Format-Figure($Value, [string]$Format) { if ($null -eq $Value) { '-' } else { ([double]$Value).ToString($Format, $invariant) } }
function Get-Slot($File, [string]$Set, [string]$What, [string]$Field) {
    $slots = $File.motion.$Set.median.timings
    if ($slots -and $slots.PSObject.Properties[$What]) { $slots.$What.$Field } else { $null }
}
$rows = [ordered]@{
    'Self-test wall time, median of 5 (s)'               = { param($f) Format-Figure $f.selfTest.medianSeconds '0.00' }
    'Display refresh rate (Hz)'                           = { param($f) Format-Figure $f.machine.refreshHz '0' }
    'Motion: frames per second, median (lowest)'          = { param($f) "$(Format-Figure $f.motion.light.median.fpsMedian '0.#') ($(Format-Figure $f.motion.light.median.fpsLowest '0'))" }
    'Motion: frame interval p50 / p95 (ms)'               = { param($f) "$(Format-Figure (Get-Slot $f 'light' 'frame interval' 'p50') '0.0') / $(Format-Figure (Get-Slot $f 'light' 'frame interval' 'p95') '0.0')" }
    'Motion: tick p50 / p95 (ms)'                         = { param($f) "$(Format-Figure (Get-Slot $f 'light' 'Tick' 'p50') '0.00') / $(Format-Figure (Get-Slot $f 'light' 'Tick' 'p95') '0.00')" }
    'Motion: CPU work per frame, derived (ms)'            = { param($f) $m = $f.motion.light.median; if ($m.fpsMean) { Format-Figure ($m.cpuPercent / $m.fpsMean * 10) '0.00' } else { '-' } }
    'Motion: app CPU, % of one core, light on / off'      = { param($f) "$(Format-Figure $f.motion.light.median.cpuPercent '0.0') / $(Format-Figure $f.motion.noLight.median.cpuPercent '0.0')" }
    'Motion: dwm.exe CPU, % of one core'                  = { param($f) Format-Figure $f.motion.light.median.dwmCpuPercent '0.0' }
    'Motion: key tile frames drawn / stepped'             = { param($f) "$(Format-Figure $f.motion.light.median.tileFramesDrawn '0') / $(Format-Figure $f.motion.light.median.framesStepped '0')" }
    'Motion: allocated per frame (bytes)'                 = { param($f) Format-Figure $f.motion.light.median.allocatedBytesPerFrame '0' }
    'Idle: CPU median, % of one core'                     = { param($f) Format-Figure $f.idle.cpuMedianPercent '0.000' }
    'Idle: wake-ups per second, median'                   = { param($f) Format-Figure $f.idle.wakeupsMedianPerSecond '0.00' }
    'Idle: working set / private after 60 s (MB)'         = { param($f) "$(Format-Figure $f.idle.workingSetMBAfter60s '0.0') / $(Format-Figure $f.idle.privateMBAfter60s '0.0')" }
}
# Round-trip through JSON so that the figures are read the way a later -Compare reads them.
$now = $result | ConvertTo-Json -Depth 8 | ConvertFrom-Json
Write-Host ''
if ($Compare) {
    $before = Get-Content -LiteralPath $Compare -Raw | ConvertFrom-Json
    Write-Host "| Measure | $($before.label) | $Label |"
    Write-Host '|---|---|---|'
    foreach ($name in $rows.Keys) { Write-Host "| $name | $(& $rows[$name] $before) | $(& $rows[$name] $now) |" }
    Write-Host ''
    Write-Host 'Delta of the single figures (after minus before; negative is cheaper):'
    $single = @(
        @('Frames per second, median', { param($f) $f.motion.light.median.fpsMedian }),
        @('App CPU with the light, % of one core', { param($f) $f.motion.light.median.cpuPercent }),
        @('Tick p50 (ms)', { param($f) Get-Slot $f 'light' 'Tick' 'p50' }),
        @('Frame interval p50 (ms)', { param($f) Get-Slot $f 'light' 'frame interval' 'p50' }),
        @('dwm.exe CPU, % of one core', { param($f) $f.motion.light.median.dwmCpuPercent })
    )
    foreach ($pair in $single) {
        $a = & $pair[1] $before; $b = & $pair[1] $now
        $delta = if ($null -ne $a -and $null -ne $b) { '{0:+0.00;-0.00;0.00}' -f ($b - $a) } else { '-' }
        Write-Host "  $($pair[0]): $delta"
    }
}
else {
    Write-Host "| Measure | $Label |"
    Write-Host '|---|---|'
    foreach ($name in $rows.Keys) { Write-Host "| $name | $(& $rows[$name] $now) |" }
}
if ($power -eq 'Offline') { Write-Host "`nOn battery (-AllowBattery): a smoke test of this script, not a measurement." -ForegroundColor Yellow }
if ($selfTestFailures -gt 0) { Write-Host "`n$selfTestFailures of 5 self-tests failed." -ForegroundColor Red; exit 1 }
