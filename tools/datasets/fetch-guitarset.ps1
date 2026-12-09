#!/usr/bin/env pwsh
# SPDX-FileCopyrightText: 2026 TrayKey contributors
# SPDX-License-Identifier: GPL-3.0-or-later
# With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

<#
.SYNOPSIS
    Downloads GuitarSet (acoustic guitar excerpts with chord annotations) and writes its chords as .lab files and a manifest for --eval --chords.

.DESCRIPTION
    GuitarSet (Xi, Bittner, Pauwels, Ye and Bello, ISMIR 2018; Zenodo 3371780, v1.1.0, CC BY 4.0) is 360 excerpts of 14-46 s,
    recorded by six guitarists in five styles over 30 progressions, each with a close microphone. Half are "comp" (accompaniment:
    the chords, strummed or picked) and half "solo"; the chord evaluation scores the 180 comping excerpts, where the chords
    are what is played and nothing else carries the tune.

    Each excerpt's JAMS file holds two chord annotations, in this order in every one of the 360 files:

      the lead sheet   the chords the player was asked to play: major and minor triads and sevenths, the **reference**
      the played       the chords as played, transcribed semi-automatically and verified by hand: extensions, inversions,
                       power chords ("(1,5)"), a second view of the same music

    Pinned: both zips by the MD5 Zenodo publishes (Zenodo lists no other hash). Writes, in --eval's "audio | reference" format:

      manifest-comp.txt      audio\<id>_mic.wav | lab\<id>_mic.lab          the 180 comping excerpts, scored against the lead sheet
      manifest-comp-played.txt  the same audio against lab-played\<id>_mic.lab
      lab\ and lab-played\   one <id>_mic.lab each (start, end, Harte label; tab separated), which any mir_eval script reads

    Everything stays outside this repository (docs/LICENSES.md section 6).

.PARAMETER Destination
    Folder to download into (created if missing), e.g. $env:USERPROFILE\datasets\guitarset. Must be outside this repository.

.PARAMETER Force
    Download, unpack and write again even if the files are already there.
#>

[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [string]$Destination,

    [switch]$Force
)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

$Record = 'https://zenodo.org/records/3371780/files'
$Zips = @(
    @{ Name = 'annotation.zip'; Md5 = 'b39b78e63d3446f2e54ddb7a54df9b10' }
    @{ Name = 'audio_mono-mic.zip'; Md5 = '275966d6610ac34999b58426beb119c3' }
)
$UserAgent = 'Mozilla/5.0 (Windows NT 10.0; Win64; x64)'

function Get-Verified {
    param([string]$Uri, [string]$OutFile, [string]$Md5)

    $label = Split-Path $OutFile -Leaf
    if ((Test-Path $OutFile) -and -not $Force) {
        Write-Host "  skip  $label (already downloaded)"
    }
    else {
        Write-Host "  get   $label"
        # A .part file that curl resumes on the next run, as fetch-fmakv2.ps1 does.
        $part = "$OutFile.part"
        if ($Force -and (Test-Path $part)) { Remove-Item $part }
        & curl.exe --fail --location --silent --show-error --continue-at - `
            --retry 5 --retry-delay 5 --speed-limit 10000 --speed-time 60 `
            --user-agent $UserAgent --output $part $Uri
        if ($LASTEXITCODE -ne 0) {
            throw "Download of $label failed (curl exit $LASTEXITCODE). Run the script again to resume."
        }
        Move-Item -Force $part $OutFile
    }

    $actual = (Get-FileHash -Path $OutFile -Algorithm MD5).Hash.ToLowerInvariant()
    if ($actual -ne $Md5) {
        Remove-Item $OutFile
        throw "MD5 mismatch for $label (expected $Md5, got $actual). Deleted it; refusing an unexpected file."
    }
    Write-Host "  ok    $label"
}

New-Item -ItemType Directory -Force -Path $Destination | Out-Null
$Destination = (Resolve-Path $Destination).Path
Write-Host "Fetching GuitarSet into $Destination" -ForegroundColor Cyan

Add-Type -AssemblyName System.IO.Compression.FileSystem
foreach ($zip in $Zips) {
    $path = Join-Path $Destination $zip.Name
    Get-Verified -Uri "$Record/$($zip.Name)?download=1" -OutFile $path -Md5 $zip.Md5
}

# annotation.zip holds the 360 .jams files at its root; audio_mono-mic.zip the 360 "<id>_mic.wav".
$jamsDir = Join-Path $Destination 'annotation'
$audioDir = Join-Path $Destination 'audio'
foreach ($unpack in @(@{ Zip = 'annotation.zip'; Into = $jamsDir }, @{ Zip = 'audio_mono-mic.zip'; Into = $audioDir })) {
    $zipPath = Join-Path $Destination $unpack.Zip
    $archive = [System.IO.Compression.ZipFile]::OpenRead($zipPath)
    try { $expected = $archive.Entries.Count } finally { $archive.Dispose() }

    # Unpacked once: every file of the zip is there (a run that was cut off leaves fewer, and is done again).
    if ((Test-Path $unpack.Into) -and (@(Get-ChildItem -Path $unpack.Into -File).Count -eq $expected) -and -not $Force) {
        Write-Host "  skip  unpacking $($unpack.Zip)"
        continue
    }

    Write-Host "  unpack $($unpack.Zip)"
    New-Item -ItemType Directory -Force -Path $unpack.Into | Out-Null
    [System.IO.Compression.ZipFile]::ExtractToDirectory($zipPath, $unpack.Into, $true)
}

# One chord annotation per .lab: the lead sheet (no data source) and the played (a "transcription" source), in start, end, label lines.
function Write-Lab {
    param($Annotation, [string]$Path)

    $invariant = [System.Globalization.CultureInfo]::InvariantCulture
    $lines = foreach ($row in $Annotation.data) {
        $start = [double]$row.time
        $end = $start + [double]$row.duration
        "{0}`t{1}`t{2}" -f $start.ToString('0.######', $invariant), $end.ToString('0.######', $invariant), $row.value
    }
    # LF, as mir_eval and the repository both read it.
    [System.IO.File]::WriteAllText($Path, ($lines -join "`n") + "`n")
}

$labDir = Join-Path $Destination 'lab'
$playedDir = Join-Path $Destination 'lab-played'
New-Item -ItemType Directory -Force -Path $labDir, $playedDir | Out-Null
Get-ChildItem -Path $labDir, $playedDir -Filter '*.lab' | Remove-Item

$reference = [System.Collections.Generic.List[string]]::new()
$played = [System.Collections.Generic.List[string]]::new()
$excerpts = Get-ChildItem -Path $jamsDir -Filter '*_comp.jams' | Sort-Object Name
foreach ($file in $excerpts) {
    $id = $file.BaseName
    $wav = "audio/${id}_mic.wav"
    if (-not (Test-Path (Join-Path $Destination $wav))) {
        throw "No audio for $id ($wav). Run the script again with -Force."
    }

    $chords = @((Get-Content -Raw $file.FullName | ConvertFrom-Json -Depth 20).annotations | Where-Object { $_.namespace -eq 'chord' })
    if ($chords.Count -ne 2) {
        throw "$($file.Name) has $($chords.Count) chord annotations; GuitarSet's have two."
    }

    # The played one names its source; the lead sheet does not.
    $leadSheet = $chords | Where-Object { [string]::IsNullOrEmpty($_.annotation_metadata.data_source) }
    $performed = $chords | Where-Object { -not [string]::IsNullOrEmpty($_.annotation_metadata.data_source) }
    if (@($leadSheet).Count -ne 1 -or @($performed).Count -ne 1) {
        throw "$($file.Name): cannot tell the lead sheet from the played chords."
    }

    # A chord file is named after the audio it describes, which is how --score finds it ("<id>_mic.wav" has "<id>_mic.lab").
    $stem = "${id}_mic"
    Write-Lab -Annotation $leadSheet -Path (Join-Path $labDir "$stem.lab")
    Write-Lab -Annotation $performed -Path (Join-Path $playedDir "$stem.lab")
    $reference.Add("$wav | lab/$stem.lab")
    $played.Add("$wav | lab-played/$stem.lab")
}

Set-Content -Path (Join-Path $Destination 'manifest-comp.txt') -Value $reference
Set-Content -Path (Join-Path $Destination 'manifest-comp-played.txt') -Value $played

Write-Host ""
Write-Host "OK - $($reference.Count) comping excerpts with their lead-sheet and played chords." -ForegroundColor Green
Write-Host "Manifests: manifest-comp.txt (lead sheet), manifest-comp-played.txt (played) in $Destination"
