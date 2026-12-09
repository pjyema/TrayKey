#!/usr/bin/env pwsh
# SPDX-FileCopyrightText: 2026 TrayKey contributors
# SPDX-License-Identifier: GPL-3.0-or-later
# With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

<#
.SYNOPSIS
    Downloads part of AAM (Artificial Audio Multitracks: algorithmically composed pieces with exact chords) and writes a sample of it as .lab files and a manifest for --eval --chords.

.DESCRIPTION
    AAM (Ostermann, Vatolkin and Ebeling, EURASIP JASMP 2023; Zenodo 5794629, v1.1.0, CC BY 4.0) is 3,000 pieces of 2-3 minutes,
    composed by an algorithm from music theory and rendered from real instrument samples, so every annotation is exact: pieces 0001-1000
    are one part of three. A piece's chords are major and minor triads (and "no chord"), one for each quarter note, in its
    "<id>_beatinfo.arff". It is a synthetic corpus: the chord evaluation uses it for the model's ceiling and the decoder's delay
    over many pieces and many keys, never for the claim that the chord is right on a real recording.

    Fetched by default: the first part's annotations (8 MB) and full mixes (14.7 GB, one zip). The sample is 300 pieces picked
    without a random generator: every piece's number, hashed with a fixed salt, in that order, the first 300, so any machine picks the same
    300. Only those 300 mixes are unpacked.

    Pinned: each zip by the MD5 Zenodo publishes (Zenodo lists no other hash). Writes, in --eval's "audio | reference" format:

      manifest-sample.txt    audio\<id>_mix.flac | lab\<id>_mix.lab    the 300 pieces
      lab\<id>_mix.lab      start, end, Harte label (tab separated), one line for each run of the same chord; "N" for no chord

    Everything stays outside this repository (docs/LICENSES.md section 6).

.PARAMETER Destination
    Folder to download into (created if missing), e.g. $env:USERPROFILE\datasets\aam. Must be outside this repository.

.PARAMETER Parts
    Which of the three parts to fetch, by their names: '0001-1000' (default), '1001-2000', '2001-3000'. A part is 14.7 GB.

.PARAMETER Count
    How many pieces make the sample, over all the parts fetched. Default 300.

.PARAMETER Force
    Download, unpack and write again even if the files are already there.
#>

[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [string]$Destination,

    [string[]]$Parts = @('0001-1000'),

    [int]$Count = 300,

    [switch]$Force
)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

$Record = 'https://zenodo.org/records/5794629/files'
$Salt = 'key-find-tray aam sample 1'
$AudioParts = @{
    '0001-1000' = @{ Annotations = '0001-1000-annotations-v1.1.0.zip'; AnnotationsMd5 = 'fab44c247f53292e7f4c37d4850aed70'; Mixes = '0001-1000-audio-mixes.zip'; MixesMd5 = '55feacbd10405191098f1906174c374b' }
    '1001-2000' = @{ Annotations = '1001-2000-annotations-v1.1.0.zip'; AnnotationsMd5 = '5ad193fc1bbc5987436667371771eecb'; Mixes = '1001-2000-audio-mixes.zip'; MixesMd5 = '35958837ad306a5cf064c775670d7efe' }
    '2001-3000' = @{ Annotations = '2001-3000-annotations-v1.1.0.zip'; AnnotationsMd5 = '61956732ad1751f9491a3ba4983a763e'; Mixes = '2001-3000-audio-mixes.zip'; MixesMd5 = 'cf716165098919cfa1b144705204ebfc' }
}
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

# "pwsh -File fetch-aam.ps1 -Parts a,b" hands the list over as one string; split it here, so both ways work.
$Parts = @($Parts | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim() } | Where-Object { $_ })
foreach ($part in $Parts) {
    if (-not $AudioParts.ContainsKey($part)) {
        throw "No part '$part'. The parts are: $(($AudioParts.Keys | Sort-Object) -join ', ')"
    }
}

New-Item -ItemType Directory -Force -Path $Destination | Out-Null
$Destination = (Resolve-Path $Destination).Path
Write-Host "Fetching AAM into $Destination" -ForegroundColor Cyan

Add-Type -AssemblyName System.IO.Compression.FileSystem
$annotationDir = Join-Path $Destination 'annotation'
New-Item -ItemType Directory -Force -Path $annotationDir | Out-Null
foreach ($part in $Parts) {
    $pin = $AudioParts[$part]
    $annotations = Join-Path $Destination $pin.Annotations
    Get-Verified -Uri "$Record/$($pin.Annotations)?download=1" -OutFile $annotations -Md5 $pin.AnnotationsMd5
    # Unpacked once: every piece of the part has its three files here (a run that was cut off leaves fewer, and is done again).
    $pieces = [int]$part.Substring(0, 4)..[int]$part.Substring(5, 4) | ForEach-Object { '{0:D4}' -f $_ }
    $present = @(Get-ChildItem -Path $annotationDir -Filter '*.arff' -File | Where-Object { $_.Name.Substring(0, 4) -in $pieces }).Count
    if (($present -eq 3 * $pieces.Count) -and -not $Force) {
        Write-Host "  skip  unpacking $($pin.Annotations)"
    }
    else {
        Write-Host "  unpack $($pin.Annotations)"
        [System.IO.Compression.ZipFile]::ExtractToDirectory($annotations, $annotationDir, $true)
    }

    Get-Verified -Uri "$Record/$($pin.Mixes)?download=1" -OutFile (Join-Path $Destination $pin.Mixes) -Md5 $pin.MixesMd5
}

# The pieces of the parts fetched, and the sample: a piece's number hashed with the salt, sorted, the first $Count.
$pieces = Get-ChildItem -Path $annotationDir -Filter '*_beatinfo.arff' | ForEach-Object { $_.Name.Substring(0, 4) } | Sort-Object
$sha = [System.Security.Cryptography.SHA256]::Create()
$sample = @($pieces |
        Sort-Object { [System.BitConverter]::ToString($sha.ComputeHash([System.Text.Encoding]::UTF8.GetBytes("$Salt|$_"))) } |
        Select-Object -First $Count |
        Sort-Object)
if ($sample.Count -lt $Count) {
    throw "Only $($sample.Count) pieces are here, for a sample of $Count."
}

# Unpack just the sampled mixes, from whichever zip holds them (an entry is "<id>_mix.flac").
$audioDir = Join-Path $Destination 'audio'
New-Item -ItemType Directory -Force -Path $audioDir | Out-Null
$wanted = [System.Collections.Generic.HashSet[string]]::new([string[]]$sample)
foreach ($part in $Parts) {
    $zipPath = Join-Path $Destination $AudioParts[$part].Mixes
    $zip = [System.IO.Compression.ZipFile]::OpenRead($zipPath)
    try {
        foreach ($entry in $zip.Entries) {
            if ($entry.Name.Length -lt 4 -or -not $wanted.Contains($entry.Name.Substring(0, 4))) { continue }
            $target = Join-Path $audioDir $entry.Name
            if ((Test-Path $target) -and ((Get-Item $target).Length -eq $entry.Length) -and -not $Force) { continue }
            [System.IO.Compression.ZipFileExtensions]::ExtractToFile($entry, $target, $true)
        }
    }
    finally {
        $zip.Dispose()
    }
}

# A chord, as the arff writes it ("Fmaj", "A#min", "N.C."), as a Harte label ("F:maj", "A#:min", "N").
function ConvertTo-Harte {
    param([string]$Name)

    if ($Name -eq 'N.C.') { return 'N' }
    if ($Name -notmatch '^([A-G][#b]?)(maj|min)$') { throw "A chord this script does not know: '$Name'" }
    return "$($Matches[1]):$($Matches[2])"
}

$labDir = Join-Path $Destination 'lab'
New-Item -ItemType Directory -Force -Path $labDir | Out-Null
$invariant = [System.Globalization.CultureInfo]::InvariantCulture
$manifest = [System.Collections.Generic.List[string]]::new()
foreach ($id in $sample) {
    $audio = Get-ChildItem -Path $audioDir -Filter "$id*" | Select-Object -First 1
    if (-not $audio) { throw "No mix for piece $id in $audioDir. Run the script again with -Force." }

    # beatinfo: "start,bar,quarter,'Chord'", one line for each quarter note; segments: the last line, "end", is where the piece stops.
    $beats = Get-Content (Join-Path $annotationDir "${id}_beatinfo.arff") | Where-Object { $_ -match '^\d' }
    $segments = Get-Content (Join-Path $annotationDir "${id}_segments.arff") | Where-Object { $_ -match '^\d' }
    $stop = [double]::Parse(($segments | Select-Object -Last 1).Split(',')[0], $invariant)

    $runs = [System.Collections.Generic.List[object]]::new()
    foreach ($line in $beats) {
        $fields = $line.Split(',', 4)
        $label = ConvertTo-Harte $fields[3].Trim().Trim("'")
        if ($runs.Count -gt 0 -and $runs[$runs.Count - 1].Label -eq $label) { continue }
        $runs.Add([pscustomobject]@{ Start = [double]::Parse($fields[0], $invariant); Label = $label })
    }

    $lines = for ($index = 0; $index -lt $runs.Count; $index++) {
        $end = if ($index + 1 -lt $runs.Count) { $runs[$index + 1].Start } else { $stop }
        "{0}`t{1}`t{2}" -f $runs[$index].Start.ToString('0.######', $invariant), $end.ToString('0.######', $invariant), $runs[$index].Label
    }
    # LF, as mir_eval and the repository both read it.
    # A chord file is named after the audio it describes, which is how --score finds it ("0001_mix.flac" has "0001_mix.lab").
    $stem = [System.IO.Path]::GetFileNameWithoutExtension($audio.Name)
    [System.IO.File]::WriteAllText((Join-Path $labDir "$stem.lab"), ($lines -join "`n") + "`n")
    $manifest.Add("audio/$($audio.Name) | lab/$stem.lab")
}

Set-Content -Path (Join-Path $Destination 'manifest-sample.txt') -Value $manifest

Write-Host ""
Write-Host "OK - $($manifest.Count) pieces of AAM, with their exact chords." -ForegroundColor Green
Write-Host "Manifest: manifest-sample.txt in $Destination"
