#!/usr/bin/env pwsh
# SPDX-FileCopyrightText: 2026 TrayKey contributors
# SPDX-License-Identifier: GPL-3.0-or-later
# With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

<#
.SYNOPSIS
    Downloads the Beat This! beat annotations (v1.1) and writes beat manifests over the GTZAN and Ballroom audio already on this machine.

.DESCRIPTION
    CPJKU/beat_this_annotations (Foscarin, Schlüter and Widmer, ISMIR 2024; MIT) holds the beat and downbeat times of a dozen
    corpora, among them GTZAN and Ballroom, whose audio fetch-gtzan.ps1 and fetch-ballroom.ps1 download. The beat the tile's
    light follows is scored on these two: GTZAN for the range of genres, Ballroom for the clear steady beats of dance music.
    There is no corpus of electronic dance music with beats to use.

    The annotations are used only for evaluation and stay outside this repository (docs/LICENSES.md section 6), like the audio.

    It writes manifest-beats.txt into each root it is given: one line for each track whose annotation is in the archive,
    "<audio> | <beat file>", the paths relative to the manifest (the format --eval <manifest> --beats --score reads):

      GTZAN     audio/genres/blues/blues.00000.wav       ->  gtzan/annotations/beats/gtzan_blues_00000.beats    (999 of 1,000;
                the corrupted jazz.00054 has none)
      Ballroom  BallroomData/Samba/Albums-X-02.wav       ->  ballroom/annotations/beats/ballroom_Albums-X-02.beats   (685 of 698)

.PARAMETER Destination
    Where the archive is unpacked (created if missing). Must be outside this repository.

.PARAMETER GtzanRoot
    The folder fetch-gtzan.ps1 downloaded into. Optional.

.PARAMETER BallroomRoot
    The folder fetch-ballroom.ps1 downloaded into. Optional.

.PARAMETER Force
    Download and unpack again.

.NOTES
    Then, with a folder of another tool's beat files (one .beats or .txt for each track, named like its audio):
      dotnet run --project src/TrayKey.Cli -- --eval <GtzanRoot>/manifest-beats.txt --beats --score <folder>
#>

[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [string]$Destination,

    [string]$GtzanRoot,

    [string]$BallroomRoot,

    [switch]$Force
)

$ErrorActionPreference = 'Stop'

$ArchiveUrl = 'https://github.com/CPJKU/beat_this_annotations/archive/refs/tags/v1.1.zip'
# Pinned: v1.1, commit 890407d158078527ab396b49fea3c8a83e5734ee, a 7,241,793-byte archive.
$ArchiveSha256 = 'ad340e267bfc7ca9733d65b84030ca7b3096594cb24ab3d6c251988200408ab0'

New-Item -ItemType Directory -Path $Destination -Force | Out-Null
$unpacked = Join-Path $Destination 'beat_this_annotations-1.1'
if (-not (Test-Path (Join-Path $unpacked 'gtzan')) -or $Force) {
    $archive = Join-Path $Destination 'beat_this_annotations-v1.1.zip'
    Write-Host "Fetching the Beat This! annotations from $ArchiveUrl" -ForegroundColor Cyan
    Invoke-WebRequest -Uri $ArchiveUrl -OutFile $archive -UseBasicParsing -TimeoutSec 120
    $actual = (Get-FileHash -Path $archive -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($actual -ne $ArchiveSha256) {
        Remove-Item $archive
        throw "SHA-256 mismatch for the annotations (expected $ArchiveSha256, got $actual): not using them."
    }

    Expand-Archive -Path $archive -DestinationPath $Destination -Force
    Remove-Item $archive
}

function Write-BeatManifest {
    param(
        [string]$Name,
        [string]$Root,
        [string]$AudioPattern,
        [scriptblock]$BeatFileOf
    )

    $beatDir = Join-Path $unpacked "$Name/annotations/beats"
    $lines = [System.Collections.Generic.List[string]]::new()
    $noAnnotation = 0
    # GTZAN's archive carries a macOS resource fork ("._blues.00000.wav") beside each track: not audio.
    foreach ($audio in Get-ChildItem -Path $Root -Recurse -Filter $AudioPattern | Where-Object { -not $_.Name.StartsWith('._') } | Sort-Object FullName) {
        $beatFile = Join-Path $beatDir (& $BeatFileOf $audio)
        if (-not (Test-Path $beatFile)) {
            $noAnnotation++
            continue
        }

        $relativeAudio = [IO.Path]::GetRelativePath($Root, $audio.FullName).Replace('\', '/')
        $relativeBeats = [IO.Path]::GetRelativePath($Root, $beatFile).Replace('\', '/')
        $lines.Add("$relativeAudio | $relativeBeats")
    }

    $path = Join-Path $Root 'manifest-beats.txt'
    Set-Content -Path $path -Value $lines
    Write-Host "OK - $Name`: $($lines.Count) tracks with beats ($noAnnotation audio files have no annotation). Manifest: $path" -ForegroundColor Green
}

if ($GtzanRoot) {
    # blues.00000.wav -> gtzan_blues_00000.beats
    Write-BeatManifest -Name 'gtzan' -Root $GtzanRoot -AudioPattern '*.wav' -BeatFileOf {
        param($audio)
        $parts = $audio.BaseName -split '\.'
        "gtzan_$($parts[0])_$($parts[1]).beats"
    }
}

if ($BallroomRoot) {
    # Albums-AnaBelen_Veneo-01.wav -> ballroom_Albums-AnaBelen_Veneo-01.beats
    Write-BeatManifest -Name 'ballroom' -Root $BallroomRoot -AudioPattern '*.wav' -BeatFileOf {
        param($audio)
        "ballroom_$($audio.BaseName).beats"
    }
}

if (-not $GtzanRoot -and -not $BallroomRoot) {
    Write-Host "Unpacked to $unpacked. Give -GtzanRoot and/or -BallroomRoot to write manifests over their audio." -ForegroundColor Yellow
}
