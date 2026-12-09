#!/usr/bin/env pwsh
# SPDX-FileCopyrightText: 2026 TrayKey contributors
# SPDX-License-Identifier: GPL-3.0-or-later
# With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

<#
.SYNOPSIS
    Downloads the GiantSteps+ key re-annotation and writes manifests over GiantSteps Key's audio.

.DESCRIPTION
    The GiantSteps+ EDM Key Dataset (Angel Faraldo and Daniel G. Camhi, Zenodo 4153506, 2017) is an expert
    re-annotation of 600 of the GiantSteps Key tracks: one or more keys per track with their times, the mode (aeolian,
    dorian, phrygian...), pitch-class sets, comments and a confidence of 1 or 2. It disagrees with 18 % of the original labels,
    so it is the EDM truth.

    It needs no audio of its own: run fetch-giantsteps-key.ps1 first, then point this script at the same folder. It
    writes two manifests there, beside GiantSteps Key's own manifest.txt:

      manifest-gsplus.txt       the tracks with one key that is a major or minor key: 544 of the 604
      manifest-gsplus-sure.txt  the same, where the annotators' confidence is 2: 389

    The rule is the one every number measured on it is made with (tools/research/pilots/common.py, key_index): a track with
    more than one key segment is left out; the label is its key's tonic and major-or-minor, so "F minor aeolian" is
    F minor; "Eb other" and "X" are left out; and where the annotators wrote alternatives ("F major | F minor"), the
    first is kept.

    The annotations are CC BY-SA 4.0 (docs/LICENSES.md section 6); like the audio, they stay outside this repository.

.PARAMETER Destination
    The folder fetch-giantsteps-key.ps1 downloaded into, with its audio/ folder. Must be outside this repository.

.PARAMETER Force
    Re-download and re-extract the annotations.

.NOTES
    Then, with the audio already there:
      dotnet run --project src/TrayKey.Cli -- --eval <Destination>/manifest-gsplus.txt --out docs/eval/giantsteps-plus.json
#>

[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [string]$Destination,

    [switch]$Force
)

$ErrorActionPreference = 'Stop'

$ArchiveUrl = 'https://zenodo.org/records/4153506/files/annotations.zip?download=1'
# Pinned: 408,580 bytes, and the MD5 Zenodo lists for it (603183d92916313c97dae51edac7655f).
$ArchiveSha256 = '5cd9b33338593337933e8b8a9b666269652d64fe9211ce38a957643cd4902b44'
$UserAgent = 'Mozilla/5.0 (Windows NT 10.0; Win64; x64)'

$audioDir = Join-Path $Destination 'audio'
if (-not (Test-Path $audioDir)) {
    throw "No audio folder in '$Destination'. Run fetch-giantsteps-key.ps1 -Destination '$Destination' first."
}

$annotationsDir = Join-Path $Destination 'giantsteps-plus'
$jsonDir = Join-Path $annotationsDir 'new_annotations'
if (-not (Test-Path $jsonDir) -or $Force) {
    $archive = Join-Path $Destination 'giantsteps-plus-annotations.zip'
    Write-Host "Fetching the GiantSteps+ annotations from $ArchiveUrl" -ForegroundColor Cyan
    Invoke-WebRequest -Uri $ArchiveUrl -OutFile $archive -UserAgent $UserAgent -UseBasicParsing -TimeoutSec 120
    $actual = (Get-FileHash -Path $archive -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($actual -ne $ArchiveSha256) {
        Remove-Item $archive
        throw "SHA-256 mismatch for the annotations (expected $ArchiveSha256, got $actual): not using them."
    }

    Expand-Archive -Path $archive -DestinationPath $annotationsDir -Force
    Remove-Item $archive
}

# Every spelling the annotations use for a tonic, as --eval reads it.
$pitchClasses = @('C', 'C#', 'Db', 'D', 'D#', 'Eb', 'E', 'F', 'F#', 'Gb', 'G', 'G#', 'Ab', 'A', 'A#', 'Bb', 'B', 'Cb')

$all = [System.Collections.Generic.List[string]]::new()
$sure = [System.Collections.Generic.List[string]]::new()
$segmented = 0
$notMajorOrMinor = 0
$alternatives = 0
$noAudio = 0

foreach ($file in Get-ChildItem $jsonDir -Filter '*.json' | Sort-Object Name) {
    $annotation = Get-Content $file.FullName -Raw | ConvertFrom-Json
    $keys = @($annotation.key)
    if ($keys.Count -ne 1) {
        $segmented++
        continue
    }

    $words = "$($keys[0])".Trim() -split '\s+'
    $mode = if ($words.Count -ge 2) { $words[1].ToLowerInvariant() } else { '' }
    if ($words.Count -lt 2 -or $pitchClasses -cnotcontains $words[0] -or $mode -notin @('major', 'minor', 'maj', 'min')) {
        $notMajorOrMinor++
        continue
    }

    $audioName = "$($annotation.id).LOFI.mp3"
    if (-not (Test-Path (Join-Path $audioDir $audioName))) {
        # One annotated track (140603) is not among GiantSteps Key's 604.
        $noAudio++
        continue
    }

    if ("$($keys[0])".Contains('|')) {
        $alternatives++
    }

    $line = "audio/$audioName | $($words[0]) $(if ($mode.StartsWith('min')) { 'minor' } else { 'major' })"
    $all.Add($line)
    if ($annotation.confidence -eq 2) {
        $sure.Add($line)
    }
}

$allPath = Join-Path $Destination 'manifest-gsplus.txt'
$surePath = Join-Path $Destination 'manifest-gsplus-sure.txt'
Set-Content -Path $allPath -Value $all
Set-Content -Path $surePath -Value $sure

Write-Host ""
Write-Host "OK - $($all.Count) tracks with one major or minor key ($($sure.Count) of them at confidence 2)." -ForegroundColor Green
Write-Host "Left out: $segmented with more than one key segment, $notMajorOrMinor with no major or minor key, $noAudio without audio here."
Write-Host "$alternatives of the kept labels listed alternatives; the first was kept."
Write-Host "Manifests: $allPath, $surePath"
Write-Host "Run: dotnet run --project src/TrayKey.Cli -- --eval `"$allPath`" --out docs/eval/giantsteps-plus.json"
