# SPDX-FileCopyrightText: 2026 TrayKey contributors
# SPDX-License-Identifier: GPL-3.0-or-later
# With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

#requires -Version 7
<#
.SYNOPSIS
    Everything a pull request is checked with, run on this machine: the same steps as CI, in the order CI runs them.

.DESCRIPTION
    Build (Release), the test suite with the models and again with an empty models folder (the suite must pass without them), `dotnet format`
    and the four guards (check-style, check-tracked-files, check-notices, check-links). With -AnimationOff the suite also runs once with Windows'
    animation setting forced off, which is how a CI runner's session has it (a test that only passes with animations on is found here). Every
    step runs even if an earlier one failed, so one run shows everything; the exit code is 1 if any step failed.

    -Quick builds, runs the suite once (with the models), then format and the guards: the loop while editing. The suite again without the models
    and with animation off are what a pull request is checked with, so run without -Quick before the push gate. The script runs at below-normal
    priority (the build and the test hosts inherit it) so the machine stays usable meanwhile, and the animation-off pass runs only the tray's tests:
    nothing else reads that setting; the two test projects run one after the other, which is gentler on the machine and keeps timing tests honest.

    -SkipTray leaves out the tray's window tests (tests/TrayKey.Tray.Tests) and runs only tests/TrayKey.Tests: for a machine in use, since
    those tests create windows, and a run on a machine in use has flashed the screen and frozen input. The tray's suite then runs on a
    machine nobody is using, which is where a change to the tray is gated; the gate is not complete without it. It cannot be combined with -AnimationOff.

    The tracked-file guards read `git ls-files`, so files that are new and not yet added are added with `git add -N` (intent to add: nothing is
    staged) before they run. The animation-off step edits MotionPreference.cs for the length of its build and tests and puts it back.

.EXAMPLE
    pwsh tools/check-all.ps1
    pwsh tools/check-all.ps1 -AnimationOff        # for a change to the tray, as CI would see it
    pwsh tools/check-all.ps1 -Quick               # while editing: one suite pass, not the gate
    pwsh tools/check-all.ps1 -SkipTray            # on a machine in use: the gate without the tray's window tests
    pwsh tools/check-all.ps1 -Log TestResults/check-all.log
#>
[CmdletBinding()]
param(
    [switch]$AnimationOff,
    [switch]$Quick,
    [switch]$SkipTray,
    [string]$Log
)

$ErrorActionPreference = 'Continue'
$env:TESTINGPLATFORM_TELEMETRY_OPTOUT = '1'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'

# Children inherit this: a build and a suite of window tests no longer make the person's typing and the rest of the machine sluggish.
try { (Get-Process -Id $PID).PriorityClass = [Diagnostics.ProcessPriorityClass]::BelowNormal } catch { }

$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
Push-Location $root
$results = [System.Collections.Generic.List[object]]::new()
$solution = 'TrayKey.slnx'
if ($SkipTray -and $AnimationOff) { throw '-SkipTray and -AnimationOff cannot be combined: the animation-off pass runs only the tray tests.' }
# The solution's two test projects, or only the one that opens no window.
$testTarget = if ($SkipTray) { @('--project', 'tests/TrayKey.Tests') } else { @('--solution', $solution) }

function Step([string]$Name, [scriptblock]$Body) {
    Write-Host "== $Name" -ForegroundColor Cyan
    $watch = [Diagnostics.Stopwatch]::StartNew()
    $global:LASTEXITCODE = 0
    $output = & $Body 2>&1 | Out-String
    $code = $LASTEXITCODE
    $results.Add([pscustomobject]@{ Step = $Name; Passed = ($code -eq 0); Seconds = [int]$watch.Elapsed.TotalSeconds })
    if ($Log) { Add-Content -Path $Log -Value "=== $Name exit=$code`n$output" }
    if ($code -ne 0) {
        Write-Host (($output -split "`n" | Select-Object -Last 60) -join "`n") -ForegroundColor Yellow
    }
    else {
        Write-Host ("   ok ({0} s)" -f [int]$watch.Elapsed.TotalSeconds) -ForegroundColor DarkGray
    }
}

try {
    if ($Log) { New-Item -ItemType Directory -Force (Split-Path -Parent (Join-Path $root $Log)) | Out-Null; Set-Content -Path $Log -Value "start $(Get-Date -Format o)" }

    # New files are invisible to `git ls-files` until they are known to the index.
    git add -N src tests tools docs installer .github 2>$null

    Step 'build' { dotnet build $solution -c Release }
    Step 'tests, with the models' { dotnet test @testTarget -c Release --no-build --max-parallel-test-modules 1 }

    if (-not $Quick) {
        $empty = New-Item -ItemType Directory -Force (Join-Path ([IO.Path]::GetTempPath()) 'kft-no-models')
        $env:TRAYKEY_MODELS = $empty.FullName
        try { Step 'tests, without the models' { dotnet test @testTarget -c Release --no-build --max-parallel-test-modules 1 } }
        finally { Remove-Item Env:TRAYKEY_MODELS -ErrorAction SilentlyContinue }
    }

    if ($AnimationOff -and -not $Quick) {
        $file = Join-Path $root 'src/TrayKey.Tray/Animation/MotionPreference.cs'
        $original = [IO.File]::ReadAllText($file)
        $forced = $original.Replace('? on != 0 : true;', '? on == int.MinValue : false;')
        if ($forced -eq $original) { throw 'MotionPreference.WindowsAnimates() is not written as this script expects: update -AnimationOff.' }
        try {
            [IO.File]::WriteAllText($file, $forced)
            Step 'build, Windows animation off' { dotnet build $solution -c Release }
            Step 'tests, Windows animation off' { dotnet test --project tests/TrayKey.Tray.Tests -c Release --no-build }
        }
        finally {
            [IO.File]::WriteAllText($file, $original)
            dotnet build $solution -c Release 2>&1 | Out-Null       # leave the binaries as the source is
        }
    }

    Step 'format' { dotnet format $solution --verify-no-changes --no-restore }
    git add -N src tests tools docs installer .github 2>$null
    Step 'style' { pwsh -NoProfile -File tools/check-style.ps1 }
    Step 'tracked files' { pwsh -NoProfile -File tools/check-tracked-files.ps1 }
    Step 'notices' { pwsh -NoProfile -File tools/check-notices.ps1 }
    Step 'links' { pwsh -NoProfile -File tools/check-links.ps1 }
}
finally {
    Pop-Location
}

Write-Host ''
$results | Format-Table Step, @{ Name = 'Result'; Expression = { if ($_.Passed) { 'passed' } else { 'FAILED' } } }, Seconds -AutoSize | Out-Host
$failed = @($results | Where-Object { -not $_.Passed })
if ($failed.Count -gt 0) {
    Write-Host "$($failed.Count) step(s) failed: $(($failed | ForEach-Object Step) -join ', ')." -ForegroundColor Red
    exit 1
}

if ($Quick) { Write-Host 'Quick run: the repeat passes were skipped, so this is not the pull-request gate.' -ForegroundColor Yellow; exit 0 }
Write-Host 'All steps passed.' -ForegroundColor Green
