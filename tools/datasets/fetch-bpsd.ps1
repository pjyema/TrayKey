#!/usr/bin/env pwsh
# SPDX-FileCopyrightText: 2026 TrayKey contributors
# SPDX-License-Identifier: GPL-3.0-or-later
# With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

<#
.SYNOPSIS
    Downloads the Beethoven Piano Sonata Dataset (BPSD: the first movements of the 32 piano sonatas, in four recordings each) and writes a key manifest for --eval.

.DESCRIPTION
    BPSD (Zeitler, Weiß, Konz and Müller, ISMIR 2024; Zenodo 12783403, v2, CC BY 3.0) is the first movement of each of Beethoven's 32 piano
    sonatas, with chords, local keys and a global key. Its 1_Audio folder holds four public-domain performances (AS35, FG58, FJ62, WK64:
    128 recordings; the other seven performances are not distributed), 2.2 GB unpacked.

    Pinned: the zip (2.1 GB) by the MD5 Zenodo publishes. The global key of each piece comes from
    2_Annotations\ann_score_globalkey\Beethoven_piano_sonatas_globalkey.csv ("F:min", "Eb:maj"); the four performances of a piece share it. Writes:

      manifest.txt   audio\<piece>_<performance>.wav | <tonic> <major|minor>   the 128 recordings
      localkey\      one <recording>.csv each, "start;end;key": the key at each moment, for --eval --local-keys

    There are only 32 distinct keys: resample by piece when a confidence interval is wanted. A sonata exposition modulates (to the dominant or the
    relative major), so the global key is the label for the whole movement and a reading that follows the local key will score below its worth;
    the local keys (ann_audio_localkey, in the zip) are the finer reference.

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

$Zip = 'Beethoven_Piano_Sonata_Dataset_v2.zip'
$Uri = "https://zenodo.org/records/12783403/files/${Zip}?download=1"
$Md5 = '17f73a2d608fd6e6da65d3bd9dda1923'
$Root = 'Beethoven_Piano_Sonata_Dataset_v2'

New-Item -ItemType Directory -Force -Path $Destination | Out-Null
$Destination = (Resolve-Path $Destination).Path
Write-Host "Fetching the Beethoven Piano Sonata Dataset into $Destination" -ForegroundColor Cyan

$zipPath = Join-Path $Destination $Zip
if ((Test-Path $zipPath) -and -not $Force) {
    Write-Host "  skip  $Zip (already downloaded)"
}
else {
    Write-Host "  get   $Zip (2.1 GB; an interrupted run resumes)"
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

# Only the audio and the global-key table are unpacked; the scores and the other annotations stay in the zip.
Add-Type -AssemblyName System.IO.Compression.FileSystem
$audioDir = Join-Path $Destination 'audio'
$keyFile = Join-Path $Destination 'globalkey.csv'
$archive = [System.IO.Compression.ZipFile]::OpenRead($zipPath)
try {
    $wavs = @($archive.Entries | Where-Object { $_.FullName -like "$Root/1_Audio/*.wav" })
    $have = if (Test-Path $audioDir) { @(Get-ChildItem -Path $audioDir -Filter '*.wav').Count } else { 0 }
    $localDir = Join-Path $Destination 'localkey'
    $haveLocal = if (Test-Path $localDir) { @(Get-ChildItem -Path $localDir -Filter '*.csv').Count } else { 0 }
    if ($Force -or $have -ne $wavs.Count -or $haveLocal -ne $wavs.Count -or -not (Test-Path $keyFile)) {
        Write-Host "  unpack $($wavs.Count) recordings"
        New-Item -ItemType Directory -Force -Path $audioDir | Out-Null
        foreach ($entry in $wavs) {
            [System.IO.Compression.ZipFileExtensions]::ExtractToFile($entry, (Join-Path $audioDir $entry.Name), $true)
        }
        # The local keys of each recording ("start;end;key"), named like its audio: --eval --local-keys <dest>\localkey.
        New-Item -ItemType Directory -Force -Path $localDir | Out-Null
        foreach ($entry in $wavs) {
            $local = $archive.GetEntry("$Root/2_Annotations/ann_audio_localkey/$([IO.Path]::GetFileNameWithoutExtension($entry.Name)).csv")
            if (-not $local) { throw "No local-key file for $($entry.Name)." }
            [System.IO.Compression.ZipFileExtensions]::ExtractToFile($local, (Join-Path $localDir $local.Name), $true)
        }
        $keyEntry = $archive.GetEntry("$Root/2_Annotations/ann_score_globalkey/Beethoven_piano_sonatas_globalkey.csv")
        if (-not $keyEntry) { throw 'The global-key table is not where the dataset page says.' }
        [System.IO.Compression.ZipFileExtensions]::ExtractToFile($keyEntry, $keyFile, $true)
    }
    else { Write-Host '  skip  unpacking' }
}
finally { $archive.Dispose() }

$keys = @{}
foreach ($row in Import-Csv -Path $keyFile -Delimiter ';') { $keys[$row.opus] = $row.globalkey }

$lines = [System.Collections.Generic.List[string]]::new()
foreach ($wav in Get-ChildItem -Path $audioDir -Filter '*.wav' | Sort-Object Name) {
    $piece = $wav.BaseName -replace '^Beethoven_', '' -replace '_[A-Z]{2}\d{2}$', ''
    if (-not $keys.ContainsKey($piece)) { throw "No global key for $piece." }
    $tonic, $mode = $keys[$piece] -split ':'
    $lines.Add("audio/$($wav.Name) | $tonic $(if ($mode -eq 'min') { 'minor' } else { 'major' })")
}
if ($lines.Count -eq 0) { throw 'No recording found.' }
Set-Content -Path (Join-Path $Destination 'manifest.txt') -Value $lines

Write-Host ""
Write-Host "OK - $($lines.Count) recordings of $($keys.Count) pieces, each with its global key." -ForegroundColor Green
Write-Host "Manifest: manifest.txt in $Destination"
