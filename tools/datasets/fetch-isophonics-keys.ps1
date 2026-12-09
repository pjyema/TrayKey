#!/usr/bin/env pwsh
# SPDX-FileCopyrightText: 2026 TrayKey contributors
# SPDX-License-Identifier: GPL-3.0-or-later
# With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

<#
.SYNOPSIS
    Downloads the Isophonics key annotations (The Beatles, Queen, Carole King, Zweieck) and writes a manifest for audio you already own.

.DESCRIPTION
    Isophonics (Queen Mary, University of London; Harte, Mauch and others) publishes tonality regions for 224 songs as
    "keylab\<artist>\<album>\<NN title>.lab": tab-separated onset, offset, "Key" and a label such as "C:minor" or "Eb" (a bare tonic is major).
    The site states no licence for them, and the pages say to use the keys with care: the Beatles' main key is always given but key changes
    may be missing; the Queen, Zweieck and Carole King keys were checked by one person.

    The audio is commercial CDs and cannot be downloaded. This script fetches the four annotation archives (about 3.4 MB, from
    isophonics.net) and, if -AudioRoot is given, writes manifest-isophonics.txt in --eval's "<path> | <key>" format for every audio file whose
    name matches a song's title (letters and digits only, a leading track number or "Artist - " ignored). The key is the main key: the one covering the most time. It also writes localkey\<audio name>.csv with every key region, for --local-keys.
    A song whose main label is "modal" or has no key is left out; "dorian" and "aeolian" count as minor, "mixolydian" as major.

    Everything stays outside this repository (docs/LICENSES.md section 6).

.PARAMETER Destination
    Folder to download into (created if missing). Must be outside this repository.

.PARAMETER AudioRoot
    A folder holding your own copies of the songs (any depth; wav, flac, mp3, m4a). Without it only the annotations are fetched.

.PARAMETER Force
    Download and unpack again even if the files are already there.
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

$Base = 'https://isophonics.net/files/annotations'
$Archives = @('The%20Beatles%20Annotations.tar.gz', 'Queen%20Annotations.tar.gz', 'Carole%20King%20Annotations.tar.gz', 'Zweieck%20Annotations.tar.gz')
$UserAgent = 'Mozilla/5.0 (Windows NT 10.0; Win64; x64)'

New-Item -ItemType Directory -Force -Path $Destination | Out-Null
$Destination = (Resolve-Path $Destination).Path
Write-Host "Fetching the Isophonics key annotations into $Destination" -ForegroundColor Cyan

$unpacked = Join-Path $Destination 'annotations'
New-Item -ItemType Directory -Force -Path $unpacked | Out-Null
foreach ($name in $Archives) {
    $file = Join-Path $Destination ([uri]::UnescapeDataString($name))
    if (-not (Test-Path $file) -or $Force) {
        Write-Host "  get   $([uri]::UnescapeDataString($name))"
        & curl.exe --fail --location --silent --show-error --retry 5 --retry-delay 5 --user-agent $UserAgent --output $file "$Base/$name"
        if ($LASTEXITCODE -ne 0) { throw "Download of $name failed (curl exit $LASTEXITCODE)." }
    }
    # tar ships with Windows 10 and later; the archives hold chordlab, keylab and seglab folders.
    & tar.exe -xzf $file -C $unpacked
    if ($LASTEXITCODE -ne 0) { throw "Could not unpack $name." }
}

$keyFiles = @(Get-ChildItem -Path (Join-Path $unpacked 'keylab') -Filter '*.lab' -Recurse | Sort-Object FullName)
if ($keyFiles.Count -eq 0) { throw 'No key files found in the archives.' }

function Get-MainKey {
    param([string]$Path)

    $invariant = [System.Globalization.CultureInfo]::InvariantCulture
    $time = @{}
    foreach ($line in Get-Content $Path) {
        $cols = $line -split "`t"
        if ($cols.Count -lt 4 -or $cols[2] -ne 'Key') { continue }
        $label = $cols[3].Trim()
        $span = [double]::Parse($cols[1], $invariant) - [double]::Parse($cols[0], $invariant)
        $time[$label] = [double]$time[$label] + $span
    }
    if ($time.Count -eq 0) { return $null }
    $main = ($time.GetEnumerator() | Sort-Object Value -Descending | Select-Object -First 1).Key

    $parts = $main -split ':'
    $tonic = $parts[0]
    $mode = if ($parts.Count -gt 1) { $parts[1] } else { 'major' }
    switch -Regex ($mode) {
        '^(major|mixolydian)$' { return "$tonic major" }
        '^(minor|dorian|aeolian)$' { return "$tonic minor" }
        default { return $null }
    }
}

$songs = foreach ($file in $keyFiles) {
    $key = Get-MainKey -Path $file.FullName
    if ($key) {
        [pscustomobject]@{
            Match = ($file.BaseName -replace '^CD\d[\s_-]+', '' -replace '^\d+[\s_-]*', '' -replace '[^A-Za-z0-9]', '').ToLowerInvariant()
            Key   = $key
            Name  = $file.BaseName
            Path  = $file.FullName
        }
    }
}
Write-Host "  $(@($songs).Count) of $($keyFiles.Count) songs have a major or minor main key."

if (-not $AudioRoot) {
    Write-Host "Annotations unpacked in $unpacked. Run again with -AudioRoot <your songs> to write the manifest." -ForegroundColor Green
    return
}

# One "start;end;key" file per matched song, named like the audio, for --eval --local-keys: the key of each moment, not only the main one.
function Write-LocalKeys {
    param([string]$LabPath, [string]$OutPath)

    $rows = foreach ($line in Get-Content $LabPath) {
        $cols = $line -split "`t"
        if ($cols.Count -lt 4 -or $cols[2] -ne 'Key') { continue }
        $parts = $cols[3].Trim() -split ':'
        $mode = if ($parts.Count -gt 1) { $parts[1] } else { 'major' }
        $short = switch -Regex ($mode) { '^(major|mixolydian)$' { 'maj' } '^(minor|dorian|aeolian)$' { 'min' } default { $null } }
        if ($short) { "$($cols[0]);$($cols[1]);$($parts[0]):$short" }
    }
    if ($rows) { Set-Content -Path $OutPath -Value (@('start;end;key') + $rows) }
}

$localKeyDir = Join-Path $Destination 'localkey'
New-Item -ItemType Directory -Force -Path $localKeyDir | Out-Null
$audio = Get-ChildItem -Path $AudioRoot -Recurse -File | Where-Object { $_.Extension -in '.wav', '.flac', '.mp3', '.m4a' }
# "The Beatles - Misery.mp3" and "07 Misery.mp3" both name the song Misery.
function Get-AudioMatch {
    param([string]$BaseName)
    ($BaseName -replace '^(The Beatles|Queen|Carole King|Zweieck)\s+-\s+', '' -replace '^\d+[\s_-]*', '' -replace '[^A-Za-z0-9]', '').ToLowerInvariant()
}
$lines = [System.Collections.Generic.List[string]]::new()
foreach ($song in $songs) {
    $hits = @($audio | Where-Object { (Get-AudioMatch $_.BaseName) -eq $song.Match })
    if ($hits.Count -eq 1) {
        $lines.Add("$($hits[0].FullName) | $($song.Key)")
        Write-LocalKeys -LabPath $song.Path -OutPath (Join-Path $localKeyDir "$($hits[0].BaseName).csv")
    }
    elseif ($hits.Count -eq 0) { Write-Host "  no audio for $($song.Name)" }
    elseif ($hits.Count -gt 1) { Write-Warning "$($song.Name): $($hits.Count) audio files match; left out." }
}
Set-Content -Path (Join-Path $Destination 'manifest-isophonics.txt') -Value $lines
Write-Host "OK - $($lines.Count) of your files matched. Manifest: manifest-isophonics.txt, key of each moment in localkey\ in $Destination" -ForegroundColor Green
