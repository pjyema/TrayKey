#!/usr/bin/env pwsh
# SPDX-FileCopyrightText: 2026 TrayKey contributors
# SPDX-License-Identifier: GPL-3.0-or-later
# With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

<#
.SYNOPSIS
    Downloads the Harmonix Set's metadata (BPM per song) and writes a tempo manifest for audio you supply.

.DESCRIPTION
    The Harmonix Set (Nieto, McCallum, Davies, Robertson, Humphrey and Ewert, ISMIR 2019; github.com/urinieto/harmonixset, MIT) has 912 full pop,
    rock, dance, hip-hop and metal songs with a BPM, time signature, beats, downbeats and segments, and **no key**. The repository holds no
    audio: youtube_urls.csv names a video for each song and youtube_alignment_scores.csv says how closely it matched the original. This script
    does not fetch that audio (a question of YouTube's terms that the maintainer decides); it fetches the three small csv files and, with -AudioRoot,
    writes manifest-harmonix.txt ("<path> | - | <bpm>") for the files you have named "<File>.<ext>" after the first column of metadata.csv.

    Everything stays outside this repository (docs/LICENSES.md section 6).

.PARAMETER Destination
    Folder to download into (created if missing). Must be outside this repository.

.PARAMETER AudioRoot
    A folder holding your own copies, named like "0001_12step.mp3" (any depth; wav, flac, mp3, m4a).

.PARAMETER Force
    Download again even if the files are already there.
#>

[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [string]$Destination,

    [string]$AudioRoot,

    [switch]$Force
)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

$Raw = 'https://raw.githubusercontent.com/urinieto/harmonixset/main/dataset'
$Files = @('metadata.csv', 'youtube_urls.csv', 'youtube_alignment_scores.csv')

New-Item -ItemType Directory -Force -Path $Destination | Out-Null
$Destination = (Resolve-Path $Destination).Path
Write-Host "Fetching the Harmonix Set metadata into $Destination" -ForegroundColor Cyan

foreach ($name in $Files) {
    $path = Join-Path $Destination $name
    if ((Test-Path $path) -and -not $Force) { Write-Host "  skip  $name"; continue }
    Write-Host "  get   $name"
    & curl.exe --fail --location --silent --show-error --retry 5 --retry-delay 5 --output $path "$Raw/$name"
    if ($LASTEXITCODE -ne 0) { throw "Download of $name failed (curl exit $LASTEXITCODE)." }
}

$songs = @(Import-Csv -Path (Join-Path $Destination 'metadata.csv'))
Write-Host "  $($songs.Count) songs in metadata.csv, $(@($songs | Where-Object { $_.BPM }).Count) with a BPM."

if (-not $AudioRoot) {
    Write-Host 'Metadata only. Run again with -AudioRoot <your audio> to write the manifest.' -ForegroundColor Green
    return
}

$audio = @{}
Get-ChildItem -Path $AudioRoot -Recurse -File | Where-Object { $_.Extension -in '.wav', '.flac', '.mp3', '.m4a' } | ForEach-Object { $audio[$_.BaseName] = $_.FullName }
$lines = foreach ($song in $songs) {
    if ($song.BPM -and $audio.ContainsKey($song.File)) { "$($audio[$song.File]) | - | $($song.BPM)" }
}
Set-Content -Path (Join-Path $Destination 'manifest-harmonix.txt') -Value $lines
Write-Host "OK - $(@($lines).Count) of your files matched. Manifest: manifest-harmonix.txt in $Destination" -ForegroundColor Green
