#!/usr/bin/env pwsh
# SPDX-FileCopyrightText: 2026 TrayKey contributors
# SPDX-License-Identifier: GPL-3.0-or-later
# With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

<#
.SYNOPSIS
    Downloads audio and tempo annotations for the Ballroom dataset.

.DESCRIPTION
    698 30-second excerpts across eight ballroom dance genres (ChaChaCha, Jive, Quickstep, Rumba,
    Samba, Tango, VienneseWaltz, Waltz), with tempo ground truth from Gouyon et al.'s ISMIR 2004
    tempo induction contest. Alongside fetch-giantsteps-tempo.ps1 (EDM), this is the tempo accuracy
    benchmark, here for non-EDM genres, where the octave-error risk from the 120 BPM preference is
    least tested.

    This is a public research dataset with its own licence (docs/LICENSES.md section 6): it is
    downloaded to a path you choose, outside this repository, and must never be committed.

    Both archives are hosted at mtg.upf.edu; the server 403s a bare curl/PowerShell request, so
    every request here sets a browser User-Agent. Ballroom carries no key annotations at all, so
    the manifest this writes is tempo-only ("-" in the key field).

.PARAMETER Destination
    Folder to download into (created if missing). Must be outside this repository.

.PARAMETER Force
    Re-download and re-extract both archives even if already present.

.NOTES
    Status: working; the matching logic (ground-truth basename -> audio file, since the two
    archives use unrelated internal layouts) was verified against a small sample. The full ~1.5 GB
    audio download itself was not re-run start to finish in this environment - the first real run
    should be watched for download or extraction failures.

    Needs `tar` on PATH (bundled with Windows 10 1803+ and every recent macOS/Linux).

    Writes <Destination>/manifest.txt as "<path> | - | <bpm>":
      dotnet run --project src/TrayKey.Cli -- --eval <Destination>/manifest.txt --out docs/eval/ballroom.json
#>

[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [string]$Destination,

    [switch]$Force
)

$ErrorActionPreference = 'Stop'

# Pinned: the audio archive is 1,453,888,083 bytes and the annotations 13,563 (the server's files date from 2023 and 2006).
$AudioUrl = 'https://mtg.upf.edu/ismir2004/contest/tempoContest/data1.tar.gz'
$AudioSha256 = 'e2f85f5ac230523498ca3b9addf225de19f1d4d1cb7d8724a40bc0044b7c5947'
$TempoUrl = 'https://mtg.upf.edu/ismir2004/contest/tempoContest/data2.tar.gz'
$TempoSha256 = 'e862906fc9c0b7500d052bb8ff997ef217387cf7a1d5ac5ca7437fd9044dc131'
$UserAgent = 'Mozilla/5.0 (Windows NT 10.0; Win64; x64)'

# Windows' own bsdtar (System32\tar.exe) is required, not GNU tar (e.g. Git for Windows' bundled
# usr\bin\tar.exe): GNU tar parses a "C:\..." path as a remote "host:file" spec and fails with
# "Cannot connect to C: resolve failed". If Git's tools sit ahead of System32 on PATH - as they do
# in a Git Bash shell - `Get-Command tar` would silently pick the wrong one, so this looks in
# System32 explicitly first.
$systemTar = Join-Path $env:SystemRoot 'System32\tar.exe'
$tarExe = if (Test-Path $systemTar) { $systemTar } else { (Get-Command tar -ErrorAction SilentlyContinue)?.Source }
if (-not $tarExe) {
    throw "tar was not found. It ships with Windows 10 1803+ at %SystemRoot%\System32\tar.exe; install it (or 7-Zip/bsdtar) and retry."
}

# Downloaded to a .part file and renamed when complete, so an interrupted run is never mistaken for a
# finished one. curl.exe (bundled with Windows 10 1803+) resumes it on the next run, retries, and gives
# up on a connection that has stalled; Invoke-WebRequest has no stall timeout and hangs on a big file.
function Get-Download {
    param([string]$Uri, [string]$OutFile, [string]$Sha256)

    $part = "$OutFile.part"
    & curl.exe --fail --location --silent --show-error --continue-at - `
        --retry 5 --retry-delay 5 --speed-limit 10000 --speed-time 60 `
        --user-agent $UserAgent --output $part $Uri
    if ($LASTEXITCODE -ne 0) { throw "Download of $Uri failed (curl exit $LASTEXITCODE). Run the script again to resume." }

    # The file takes its name only once its hash is the pinned one.
    $actual = (Get-FileHash -LiteralPath $part -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($actual -ne $Sha256) {
        Remove-Item -LiteralPath $part -Force
        throw "SHA-256 mismatch for $Uri.`n  expected: $Sha256`n  actual:   $actual`nRefusing to use an unexpected file."
    }

    Move-Item -Force $part $OutFile
}

New-Item -ItemType Directory -Force -Path $Destination | Out-Null
$resolvedDestination = (Resolve-Path $Destination).Path

$audioDir = Join-Path $Destination 'BallroomData'
if (-not (Test-Path $audioDir) -or $Force) {
    $audioArchive = Join-Path $Destination 'data1.tar.gz'
    Write-Host "Fetching audio (~1.5 GB) from $AudioUrl - this takes a while" -ForegroundColor Cyan
    Get-Download -Uri $AudioUrl -OutFile $audioArchive -Sha256 $AudioSha256
    Write-Host "Extracting..." -ForegroundColor Cyan
    & $tarExe -xzf $audioArchive -C $Destination
    if ($LASTEXITCODE -ne 0) { throw "tar failed to extract $audioArchive (exit $LASTEXITCODE)." }
    Remove-Item $audioArchive
}

$tempoDir = Join-Path $Destination 'BallroomAnnotations'
if (-not (Test-Path $tempoDir) -or $Force) {
    $tempoArchive = Join-Path $Destination 'data2.tar.gz'
    Write-Host "Fetching tempo ground truth from $TempoUrl" -ForegroundColor Cyan
    Get-Download -Uri $TempoUrl -OutFile $tempoArchive -Sha256 $TempoSha256
    & $tarExe -xzf $tempoArchive -C $Destination
    if ($LASTEXITCODE -ne 0) { throw "tar failed to extract $tempoArchive (exit $LASTEXITCODE)." }
    Remove-Item $tempoArchive
}

Write-Host "Indexing audio files by name..." -ForegroundColor Cyan
$audioByName = @{}
Get-ChildItem $audioDir -Recurse -Filter '*.wav' | ForEach-Object {
    # Ground-truth basenames (e.g. "Albums-AnaBelen_Veneo-01") do not encode which genre folder
    # holds the matching audio, and the two archives use unrelated naming schemes for different
    # parts of the corpus - so tracks are matched by basename after extraction, not by path.
    if ($audioByName.ContainsKey($_.BaseName)) {
        Write-Warning "  duplicate audio basename '$($_.BaseName)' - keeping the first one found"
        return
    }

    $relative = $_.FullName.Substring($resolvedDestination.Length + 1).Replace('\', '/')
    $audioByName[$_.BaseName] = $relative
}

$groundTruthDir = Join-Path $tempoDir 'ballroomGroundTruth'
$bpmFiles = Get-ChildItem $groundTruthDir -Filter '*.bpm'

Write-Host "Matching $($bpmFiles.Count) tempo annotations to audio files..." -ForegroundColor Cyan
$manifestLines = [System.Collections.Generic.List[string]]::new()
$missing = 0

foreach ($bpmFile in $bpmFiles) {
    if (-not $audioByName.ContainsKey($bpmFile.BaseName)) {
        Write-Warning "  no audio found for '$($bpmFile.BaseName)'"
        $missing++
        continue
    }

    $bpm = (Get-Content $bpmFile.FullName -Raw).Trim()
    $manifestLines.Add("$($audioByName[$bpmFile.BaseName]) | - | $bpm")
}

$manifestPath = Join-Path $Destination 'manifest.txt'
Set-Content -Path $manifestPath -Value $manifestLines
Write-Host ""
Write-Host "OK - $($manifestLines.Count) tracks in the manifest, $missing annotation(s) with no matching audio." -ForegroundColor Green
Write-Host "Manifest: $manifestPath"
Write-Host "Run: dotnet run --project src/TrayKey.Cli -- --eval `"$manifestPath`" --out docs/eval/ballroom.json"
