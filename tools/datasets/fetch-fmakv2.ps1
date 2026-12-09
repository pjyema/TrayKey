#!/usr/bin/env pwsh
# SPDX-FileCopyrightText: 2026 TrayKey contributors
# SPDX-License-Identifier: GPL-3.0-or-later
# With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

<#
.SYNOPSIS
    Downloads FMAKv2 (full songs from the Free Music Archive with expert key labels) and writes --eval manifests.

.DESCRIPTION
    FMAK (Stella Wong and Gerardo Hernandez, Zenodo 10719860, 2024) labelled 5,489 full-length songs from the Free Music
    Archive, 17 genres, by ear; FMAKv2 (Yuexuan Kong, Zenodo 12759100) revised 200 of the labels, and is the version
    the S-KEY paper scores on. Its audio comes as ten zips of FMA's own folders (000-019 ... 110-124), 1.7-5.0 GB each.

    Two of them are the **test** split, the only full songs the key detector is measured on: 040-049 and 110-124, 640 songs,
    about 5 GB. They were chosen as the smallest pair, before any result was seen. The other eight (4,849 songs, 34 GB) are
    the training split, fetched only when needed.

    Pinned: fmakv2.csv and the two test zips by SHA-256; the other eight zips by the MD5 Zenodo publishes, since
    they have never been downloaded here.

    Writes, in the "<path> | <key>" format --eval reads:

      manifest-test.txt   the songs of 040-049 and 110-124 that are present
      manifest-train.txt  the songs of every other part that is present
      manifest.txt        both

    The labels are CC BY 4.0; each song keeps its artist's Creative Commons licence. Everything stays outside this
    repository (docs/LICENSES.md section 6).

.PARAMETER Destination
    Folder to download into (created if missing): <datasets>\fmakv2. Must be outside this repository.

.PARAMETER Parts
    Which audio zips to fetch, by their names. Default: the test split, '040-049', '110-124'.

.PARAMETER Force
    Download and extract again even if the files are already present.
#>

[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [string]$Destination,

    [string[]]$Parts = @('040-049', '110-124'),

    [switch]$Force
)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

$LabelsUrl = 'https://zenodo.org/records/12759100/files/fmakv2.csv?download=1'
$LabelsSha256 = '4c1f4ba1c651dee8bba35db56654cd0c91bcad60316c909f96a8e3098e06eaff'
$AudioRecord = 'https://zenodo.org/records/10719860/files'
$TestParts = @('040-049', '110-124')

# Every part Zenodo lists, with its size and a pinned hash: SHA-256 where it was downloaded here, else Zenodo's MD5.
$AudioParts = @{
    '000-019' = @{ Bytes = 4150442299; Md5 = 'b86f6414820c1422b2c6cdf87be1ef3a' }
    '020-039' = @{ Bytes = 4556521374; Md5 = 'a2da8377fdbc1d3a1f54dd60aa7b8f9b' }
    '040-049' = @{ Bytes = 3250881628; Sha256 = '896aa99580330586125950456acb36787a7184e5b5164a93d35cbad32960091e' }
    '050-059' = @{ Bytes = 3902617703; Md5 = 'f53fcba704fce27e5c7f3ec2532dcb44' }
    '060-069' = @{ Bytes = 3615294610; Md5 = '1520f067d7caaf0813780ff69bc4ba85' }
    '070-079' = @{ Bytes = 3433068795; Md5 = '186643746fcb1f4722a28d3eb9c6b99c' }
    '080-089' = @{ Bytes = 5024802097; Md5 = '8cf882609fc2f301621c2e9f9da03214' }
    '090-099' = @{ Bytes = 4825903776; Md5 = '84f0f036e3778ffd97c10b591f803d06' }
    '100-109' = @{ Bytes = 4767776779; Md5 = '4a307f019d3354064814f05d1dffa1e2' }
    '110-124' = @{ Bytes = 1734477426; Sha256 = '1bb8a883957a26e997c680f670ba93923ec8ebf3a89e3c90be31f8d9e3139ed6' }
}
$UserAgent = 'Mozilla/5.0 (Windows NT 10.0; Win64; x64)'

function Get-Verified {
    param([string]$Uri, [string]$OutFile, [string]$Algorithm, [string]$Hash)

    $label = Split-Path $OutFile -Leaf
    if ((Test-Path $OutFile) -and -not $Force) {
        Write-Host "  skip  $label (already downloaded)"
    }
    else {
        Write-Host "  get   $label"
        # A .part file that curl resumes on the next run, as fetch-gtzan.ps1 does.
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

    $actual = (Get-FileHash -Path $OutFile -Algorithm $Algorithm).Hash.ToLowerInvariant()
    if ($actual -ne $Hash) {
        Remove-Item $OutFile
        throw "$Algorithm mismatch for $label (expected $Hash, got $actual). Deleted it; refusing an unexpected file."
    }
    Write-Host "  ok    $label"
}

# "pwsh -File fetch-fmakv2.ps1 -Parts a,b" hands the list over as one string; split it here, so both ways work.
$Parts = @($Parts | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ })
foreach ($part in $Parts) {
    if (-not $AudioParts.ContainsKey($part)) {
        throw "No part '$part'. The parts are: $(($AudioParts.Keys | Sort-Object) -join ', ')"
    }
}

New-Item -ItemType Directory -Force -Path $Destination | Out-Null
$Destination = (Resolve-Path $Destination).Path
$audioDir = Join-Path $Destination 'audio'
New-Item -ItemType Directory -Force -Path $audioDir | Out-Null
Write-Host "Fetching FMAKv2 into $Destination" -ForegroundColor Cyan

$labelsPath = Join-Path $Destination 'fmakv2.csv'
Get-Verified -Uri $LabelsUrl -OutFile $labelsPath -Algorithm SHA256 -Hash $LabelsSha256

Add-Type -AssemblyName System.IO.Compression.FileSystem
foreach ($part in $Parts) {
    $pin = $AudioParts[$part]
    $zip = Join-Path $Destination "$part.zip"
    if ($pin.ContainsKey('Sha256')) {
        Get-Verified -Uri "$AudioRecord/$part.zip?download=1" -OutFile $zip -Algorithm SHA256 -Hash $pin.Sha256
    }
    else {
        Get-Verified -Uri "$AudioRecord/$part.zip?download=1" -OutFile $zip -Algorithm MD5 -Hash $pin.Md5
    }

    # The zip holds FMA's folders ("110/110983.mp3"); a part is unpacked once its first folder exists.
    $first = Join-Path $audioDir $part.Substring(0, 3)
    if ((Test-Path $first) -and -not $Force) {
        Write-Host "  skip  unpacking $part.zip"
    }
    else {
        Write-Host "  unpack $part.zip"
        # Not Expand-Archive, which is slow on thousands of files and trips over some names with -Force.
        [System.IO.Compression.ZipFile]::ExtractToDirectory($zip, $audioDir, $true)
    }
}

# fmakv2.csv: ",key_and_mode,track_id,spotify_uri"; a track's file is audio/<first three of six digits>/<six digits>.mp3.
$test = [System.Collections.Generic.List[string]]::new()
$train = [System.Collections.Generic.List[string]]::new()
$unparsed = 0
# The first column (a row number) has no name, which Import-Csv warns about; it is not used.
foreach ($row in Import-Csv $labelsPath -WarningAction SilentlyContinue) {
    $id = '{0:D6}' -f [int]$row.track_id
    $relative = "audio/$($id.Substring(0, 3))/$id.mp3"
    if (-not (Test-Path (Join-Path $Destination $relative))) {
        continue
    }

    $words = $row.key_and_mode.Trim() -split '\s+'
    if ($words.Count -ne 2 -or $words[1].ToLowerInvariant() -notin @('major', 'minor')) {
        $unparsed++
        continue
    }

    $line = "$relative | $($words[0]) $($words[1].ToLowerInvariant())"
    $folder = [int]$id.Substring(0, 3)
    $isTest = ($folder -ge 40 -and $folder -le 49) -or ($folder -ge 110 -and $folder -le 124)
    if ($isTest) { $test.Add($line) } else { $train.Add($line) }
}

Set-Content -Path (Join-Path $Destination 'manifest-test.txt') -Value $test
Set-Content -Path (Join-Path $Destination 'manifest-train.txt') -Value $train
Set-Content -Path (Join-Path $Destination 'manifest.txt') -Value (@($test) + @($train))

Write-Host ""
Write-Host "OK - $($test.Count) test songs and $($train.Count) training songs with audio here; $unparsed labels not major or minor." -ForegroundColor Green
Write-Host "Manifests: manifest-test.txt, manifest-train.txt, manifest.txt in $Destination"
