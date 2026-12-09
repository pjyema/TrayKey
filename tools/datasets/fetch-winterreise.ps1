#!/usr/bin/env pwsh
# SPDX-FileCopyrightText: 2026 TrayKey contributors
# SPDX-License-Identifier: GPL-3.0-or-later
# With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

<#
.SYNOPSIS
    Downloads the Schubert Winterreise Dataset (voice and piano, full songs, with their keys) and writes a key manifest for --eval.

.DESCRIPTION
    The Schubert Winterreise Dataset (Weiß, Zalkow, Arifi-Müller, Müller, Koops, Volk and Grohganz, ACM JOCCH 2021; Zenodo 10839767, v2.1,
    CC BY 3.0) is Schubert's 24 songs, with audio, score, chords, local keys and a global key. Of nine recorded performances only two
    ship, as WAV (HU33 and SC06: 48 recordings of 24 songs, 342 MB); the SC06 performance may not be redistributed in modified form,
    which is no concern here since nothing is redistributed.

    Pinned: the zip (517 MB) by the MD5 Zenodo publishes. The global key of each recording comes from 02_Annotations\ann_audio_globalkey.csv
    ("C:min", "Eb:maj"); the same song in the two performances has the same key. Writes:

      manifest.txt   audio\<song>_<performance>.wav | <tonic> <major|minor>   the 48 recordings
      localkey\      one <recording>.csv each, "start;end;key" from the first annotator: --eval --local-keys

    Both performances of a song carry one key, so score them as 24 songs when a confidence interval is wanted (resample by song).
    A song that changes key is labelled by its global key only; the local keys (ann_audio_localkey-ann1..3) stay in the zip for a finer reading.

    Everything stays outside this repository (docs/LICENSES.md section 6).

.PARAMETER Destination
    Folder to download into (created if missing): the datasets folder, outside this repository.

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

$Zip = 'Schubert_Winterreise_Dataset_v2-1.zip'
$Uri = "https://zenodo.org/records/10839767/files/${Zip}?download=1"
$Md5 = '591c377c6d3db522fd159b8b70180978'

New-Item -ItemType Directory -Force -Path $Destination | Out-Null
$Destination = (Resolve-Path $Destination).Path
Write-Host "Fetching the Schubert Winterreise Dataset into $Destination" -ForegroundColor Cyan

$zipPath = Join-Path $Destination $Zip
if ((Test-Path $zipPath) -and -not $Force) {
    Write-Host "  skip  $Zip (already downloaded)"
}
else {
    Write-Host "  get   $Zip"
    $part = "$zipPath.part"
    if ($Force -and (Test-Path $part)) { Remove-Item $part }
    & curl.exe --fail --location --silent --show-error --continue-at - --retry 5 --retry-delay 5 --speed-limit 10000 --speed-time 60 --output $part $Uri
    if ($LASTEXITCODE -ne 0) { throw "Download of $Zip failed (curl exit $LASTEXITCODE). Run the script again to resume." }
    Move-Item -Force $part $zipPath
}

$actual = (Get-FileHash -Path $zipPath -Algorithm MD5).Hash.ToLowerInvariant()
if ($actual -ne $Md5) {
    Remove-Item $zipPath
    throw "MD5 mismatch for $Zip (expected $Md5, got $actual). Deleted it; refusing an unexpected file."
}
Write-Host "  ok    $Zip"

# Only the audio and the global-key table are unpacked; the rest stays in the zip.
Add-Type -AssemblyName System.IO.Compression.FileSystem
$audioDir = Join-Path $Destination 'audio'
$keyFile = Join-Path $Destination 'ann_audio_globalkey.csv'
$localDir = Join-Path $Destination 'localkey'
if ($Force -or -not (Test-Path $keyFile) -or -not (Test-Path $audioDir) -or -not (Test-Path $localDir)) {
    New-Item -ItemType Directory -Force -Path $localDir | Out-Null
    New-Item -ItemType Directory -Force -Path $audioDir | Out-Null
    $archive = [System.IO.Compression.ZipFile]::OpenRead($zipPath)
    try {
        foreach ($entry in $archive.Entries) {
            if ($entry.FullName -like '01_RawData/audio_wav/*.wav') {
                [System.IO.Compression.ZipFileExtensions]::ExtractToFile($entry, (Join-Path $audioDir $entry.Name), $true)
            }
            elseif ($entry.FullName -like '02_Annotations/ann_audio_localkey-ann1/*.csv') {
                # The first annotator's local keys ("start;end;key"): --eval --local-keys <dest>\localkey.
                [System.IO.Compression.ZipFileExtensions]::ExtractToFile($entry, (Join-Path $localDir $entry.Name), $true)
            }
            elseif ($entry.FullName -eq '02_Annotations/ann_audio_globalkey.csv') {
                [System.IO.Compression.ZipFileExtensions]::ExtractToFile($entry, $keyFile, $true)
            }
        }
    }
    finally { $archive.Dispose() }
}

$lines = [System.Collections.Generic.List[string]]::new()
foreach ($row in Import-Csv -Path $keyFile -Delimiter ';') {
    $id = "$($row.WorkID)_$($row.PerformanceID)"
    if (-not (Test-Path (Join-Path $audioDir "$id.wav"))) { continue }   # the seven performances that do not ship
    $tonic, $mode = $row.key -split ':'
    $lines.Add("audio/$id.wav | $tonic $(if ($mode -eq 'min') { 'minor' } else { 'major' })")
}
if ($lines.Count -eq 0) { throw 'No recording matched a key label.' }
Set-Content -Path (Join-Path $Destination 'manifest.txt') -Value ($lines | Sort-Object)

Write-Host ""
Write-Host "OK - $($lines.Count) recordings with a global key." -ForegroundColor Green
Write-Host "Manifest: manifest.txt in $Destination"
