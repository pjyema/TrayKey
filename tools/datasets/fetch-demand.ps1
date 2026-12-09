#!/usr/bin/env pwsh
# SPDX-FileCopyrightText: 2026 TrayKey contributors
# SPDX-License-Identifier: GPL-3.0-or-later
# With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

<#
.SYNOPSIS
    Downloads the DEMAND recordings of real rooms, for measuring what the microphone's room floor does.

.DESCRIPTION
    DEMAND (Thiemann, Ito and Vincent, ICA 2013, https://zenodo.org/records/1227121) is 18 environments recorded with 16 microphones. This
    fetches the 16 kHz archive of seven of them and keeps channel 1 of each, 300 s as <Destination>\<ENV>\ch01.wav:

      DLIVING, DKITCHEN, DWASHING, OOFFICE, OHALLWAY   quiet indoor rooms (an office has people in it: the hard case)
      OMEETING, PCAFETER                               rooms with talk, for the sets that are reported and never gated

    Each archive is checked against the MD5 Zenodo lists for it before anything is extracted, and a SHA-256 is printed to pin once one is
    known (the one for OOFFICE is pinned below). The record gives two licences, CC BY 4.0 in its rights and CC BY-SA 3.0 in its description:
    this is development data only, never committed and never shipped.

    About 650 MB is downloaded. Nothing in the application touches the network; this script does only when someone runs it.

.PARAMETER Destination
    Folder to download into (created if missing). Must be outside this repository.

.PARAMETER Force
    Download and extract again even if the environment is already there.

.EXAMPLE
    pwsh tools/datasets/fetch-demand.ps1 -Destination $env:USERPROFILE\datasets\demand
    pwsh tools/datasets/make-mic-proxy.ps1 -Manifest $env:USERPROFILE\datasets\gtzan\manifest.txt -Out $env:USERPROFILE\datasets\gtzan-mic -Rooms
#>

[CmdletBinding()]
param(
    [string]$Destination = (Join-Path $env:USERPROFILE 'datasets\demand'),

    [switch]$Force
)

$ErrorActionPreference = 'Stop'

# MD5 as Zenodo lists it for each 16 kHz archive; SHA-256 taken from a download that matched it.
$archives = [ordered]@{
    DLIVING  = @{ Md5 = '46741384d9e434a0bd8b3ec1830b6052'; Sha256 = '2b1726fe06e41551ce2397f2aaf3e4fb692c912d81914b04708df0bbb5252338' }
    DKITCHEN = @{ Md5 = '7ffbf52d7f4699f96927846103dc8788'; Sha256 = '9d68e46d2709847c59580770e2f8aa160607ebff7475788174aa1080332cc845' }
    DWASHING = @{ Md5 = '7e5ee9437ce9409c5f9a779b6212a240'; Sha256 = 'f687c0806b0e9731b71a9c01c6134a21330efc5fa4aa7ee97cf4df276ad1dae1' }
    OOFFICE  = @{ Md5 = '7b61cc2d182d5a654cb9c3101ddd4041'; Sha256 = '7570c952f621990d0d71b8398107d9a78066254f883a5569abec9c233ffda358' }
    OHALLWAY = @{ Md5 = 'fe918bbb0e63e73d09ba7f4843ef33f1'; Sha256 = '4d5ef858a05954f03340048131f60a2004b7b28afc65f7bd2301636a7002d6cb' }
    OMEETING = @{ Md5 = '62f7cfe7fe6d30b7d8a215fe37c2dfd2'; Sha256 = '512016cad3a42511a0fb7e3c74d6924e6efde4921a6101361f1306bf90bf2e5a' }
    PCAFETER = @{ Md5 = '99927d148128254141a9417d051510bb'; Sha256 = '89be7194b83cd583c4b12f4bf7c19e9cf0e612b95312e9f4aedc968cd811bcd5' }
}

# Downloaded to a .part file and renamed when complete and verified, so an interrupted run is never mistaken for a finished one. curl.exe
# resumes it on the next run, retries, and gives up on a connection that has stalled (Zenodo resets connections now and then).
function Get-Archive {
    param([string]$Name, [hashtable]$Hashes, [string]$File)

    $part = "$File.part"
    $complete = (Test-Path -LiteralPath $part) -and ((Get-FileHash -LiteralPath $part -Algorithm MD5).Hash.ToLowerInvariant() -eq $Hashes.Md5)
    for ($attempt = 1; -not $complete -and $attempt -le 20; $attempt++) {
        & curl.exe --fail --location --silent --show-error --continue-at - --connect-timeout 20 --speed-limit 5000 --speed-time 45 `
            --output $part "https://zenodo.org/records/1227121/files/$($Name)_16k.zip?download=1"
        if ($LASTEXITCODE -eq 0) { break }
        Write-Host "  attempt $attempt did not finish (curl exit $LASTEXITCODE); resuming" -ForegroundColor Yellow
    }

    if (-not $complete -and $LASTEXITCODE -ne 0) { throw "Download of $Name failed. Run the script again to resume." }
    $md5 = (Get-FileHash -LiteralPath $part -Algorithm MD5).Hash.ToLowerInvariant()
    if ($md5 -ne $Hashes.Md5) {
        Remove-Item -LiteralPath $part -Force
        throw "MD5 mismatch for $Name.`n  expected: $($Hashes.Md5)`n  actual:   $md5`nRefusing to use an unexpected file."
    }

    $sha = (Get-FileHash -LiteralPath $part -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($Hashes.Sha256 -and $sha -ne $Hashes.Sha256) {
        Remove-Item -LiteralPath $part -Force
        throw "SHA-256 mismatch for $Name.`n  expected: $($Hashes.Sha256)`n  actual:   $sha`nRefusing to use an unexpected file."
    }

    if (-not $Hashes.Sha256) { Write-Host "  SHA-256 of $Name to pin: $sha" -ForegroundColor Cyan }
    Move-Item -Force $part $File
}

New-Item -ItemType Directory -Force -Path $Destination | Out-Null
$zips = Join-Path $Destination '_zips'
New-Item -ItemType Directory -Force -Path $zips | Out-Null

foreach ($name in $archives.Keys) {
    $wave = Join-Path $Destination "$name\ch01.wav"
    if ((Test-Path $wave) -and -not $Force) {
        Write-Host "$name is already here."
        continue
    }

    $file = Join-Path $zips "$($name)_16k.zip"
    Write-Host "Fetching $name ..." -ForegroundColor Cyan
    Get-Archive -Name $name -Hashes $archives[$name] -File $file

    # Only channel 1 is wanted, and only that entry is read from the archive: nothing else in it is extracted.
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $zip = [IO.Compression.ZipFile]::OpenRead($file)
    try {
        $entry = $zip.Entries | Where-Object { $_.FullName -eq "$name/ch01.wav" } | Select-Object -First 1
        if (-not $entry) { throw "$file holds no $name/ch01.wav." }
        New-Item -ItemType Directory -Force -Path (Split-Path $wave) | Out-Null
        [IO.Compression.ZipFileExtensions]::ExtractToFile($entry, $wave, $true)
    } finally { $zip.Dispose() }
    Remove-Item $file
}

Write-Host "Done: $Destination" -ForegroundColor Green
