#!/usr/bin/env pwsh
# SPDX-FileCopyrightText: 2026 TrayKey contributors
# SPDX-License-Identifier: GPL-3.0-or-later
# With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

<#
.SYNOPSIS
    Downloads audio and key annotations for the GiantSteps Key dataset.

.DESCRIPTION
    604 two-minute EDM previews with key labels corrected by Beatport forum users
    (Knees et al., "Two data sets for tempo estimation and key detection in electronic dance
    music annotated from user corrections", ISMIR 2015). The S-KEY paper reports 71.7-72.1 mean
    MIREX on this exact set, so it is the direct comparison point for this project's own number.

    This is a public research dataset with its own licence (docs/LICENSES.md section 6): it is
    downloaded to a path you choose, outside this repository, and must never be committed.

    Audio comes from the CP-JKU mirror (https://www.cp.jku.at/datasets/giantsteps/backup/) that
    the dataset's own download script (audio_dl.sh) tries first - the original Beatport preview
    links a 2015 dataset relies on have since rotted. Track names and key annotations come from
    the dataset's own GitHub repository (github.com/GiantSteps/giantsteps-key-dataset), fetched
    once as a zip rather than one API call per file.

.PARAMETER Destination
    Folder to download into (created if missing). Must be outside this repository.

.PARAMETER Limit
    Only fetch this many tracks, earliest by name - for a quick check before the full ~850 MB.

.PARAMETER Force
    Re-download audio already present, and re-fetch the annotations archive.

.NOTES
    Status: working, verified against a small sample. Writes <Destination>/manifest.txt in the
    "<path> | <key>" format --eval already reads:
      dotnet run --project src/TrayKey.Cli -- --eval <Destination>/manifest.txt --out docs/eval/giantsteps-key.json
#>

[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [string]$Destination,

    [int]$Limit = 0,

    [switch]$Force
)

$ErrorActionPreference = 'Stop'

# Pinned: the repository's last commit (2025-03-19), as an archive of that commit and not of a branch, and the SHA-256 of the 1,624,343-byte archive.
$RepoCommit = '6bcd492c825ac9b8597bc650a5f6fd18b6c43d2b'
$RepoZipUrl = "https://github.com/GiantSteps/giantsteps-key-dataset/archive/$RepoCommit.zip"
$RepoZipSha256 = '91697797f4b22ea1cb49ec00324397de8c3acde830357d866b7a9b8ba46d088b'
$AudioBaseUrl = 'https://www.cp.jku.at/datasets/giantsteps/backup'
# cp.jku.at accepts a bare request, but Invoke-WebRequest's default UA has been seen 403'd by
# other MTG/JKU-hosted mirrors this project uses (see fetch-ballroom.ps1) - set one everywhere
# for consistency rather than relying on per-host defaults.
$UserAgent = 'Mozilla/5.0 (Windows NT 10.0; Win64; x64)'

New-Item -ItemType Directory -Force -Path $Destination | Out-Null
$audioDir = Join-Path $Destination 'audio'
New-Item -ItemType Directory -Force -Path $audioDir | Out-Null

$repoDir = Join-Path $Destination "giantsteps-key-dataset-$RepoCommit"
if (-not (Test-Path $repoDir) -or $Force) {
    $repoZip = Join-Path $Destination 'giantsteps-key-dataset.zip'
    Write-Host "Fetching track list and key annotations from $RepoZipUrl" -ForegroundColor Cyan
    Invoke-WebRequest -Uri $RepoZipUrl -OutFile $repoZip -UserAgent $UserAgent -UseBasicParsing
    $actual = (Get-FileHash -LiteralPath $repoZip -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($actual -ne $RepoZipSha256) {
        Remove-Item $repoZip
        throw "SHA-256 mismatch for the annotations archive.`n  expected: $RepoZipSha256`n  actual:   $actual`nRefusing to use an unexpected file."
    }
    Expand-Archive -Path $repoZip -DestinationPath $Destination -Force
    Remove-Item $repoZip
}

$names = Get-ChildItem (Join-Path $repoDir 'md5') -Filter '*.md5' |
    ForEach-Object { $_.BaseName } | Sort-Object
if ($Limit -gt 0) {
    $names = $names | Select-Object -First $Limit
}

Write-Host "Fetching $($names.Count) tracks into $audioDir" -ForegroundColor Cyan
$manifestLines = [System.Collections.Generic.List[string]]::new()
$failures = 0
$i = 0

foreach ($name in $names) {
    $i++
    $mp3Path = Join-Path $audioDir "$name.mp3"
    $md5Path = Join-Path $repoDir "md5/$name.md5"
    $keyPath = Join-Path $repoDir "annotations/key/$name.key"

    if (-not (Test-Path $keyPath)) {
        Write-Warning "  [$i/$($names.Count)] $name : no key annotation, skipping"
        continue
    }

    if ((Test-Path $mp3Path) -and -not $Force) {
        Write-Host "  [$i/$($names.Count)] skip  $name (already present)"
    }
    else {
        Write-Host "  [$i/$($names.Count)] get   $name"
        try {
            # Into a .part file first, so a hung or cut-off download is never mistaken for a finished
            # track on the next run; the timeout stops one dead connection stalling the whole loop.
            Invoke-WebRequest -Uri "$AudioBaseUrl/$name.mp3" -OutFile "$mp3Path.part" -UserAgent $UserAgent -UseBasicParsing -TimeoutSec 120
            Move-Item -Force "$mp3Path.part" $mp3Path
        }
        catch {
            Write-Warning "    download failed: $_"
            $failures++
            continue
        }

        if (Test-Path $md5Path) {
            $expected = (Get-Content $md5Path -Raw).Trim()
            $actual = (Get-FileHash -Path $mp3Path -Algorithm MD5).Hash.ToLowerInvariant()
            if ($actual -ne $expected) {
                Write-Warning "    MD5 mismatch (expected $expected, got $actual), discarding"
                Remove-Item $mp3Path
                $failures++
                continue
            }
        }
    }

    $key = (Get-Content $keyPath -Raw).Trim()
    $manifestLines.Add("audio/$name.mp3 | $key")
}

$manifestPath = Join-Path $Destination 'manifest.txt'
Set-Content -Path $manifestPath -Value $manifestLines
Write-Host ""
Write-Host "OK - $($manifestLines.Count) tracks in the manifest, $failures failure(s)." -ForegroundColor Green
Write-Host "Manifest: $manifestPath"
Write-Host "Run: dotnet run --project src/TrayKey.Cli -- --eval `"$manifestPath`" --out docs/eval/giantsteps-key.json"
