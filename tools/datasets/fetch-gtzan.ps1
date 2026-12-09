#!/usr/bin/env pwsh
# SPDX-FileCopyrightText: 2026 TrayKey contributors
# SPDX-License-Identifier: GPL-3.0-or-later
# With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

<#
.SYNOPSIS
    Downloads GTZAN audio with key and tempo annotations, and writes an --eval manifest.

.DESCRIPTION
    1,000 thirty-second excerpts, 100 each from ten genres (blues, classical, country, disco,
    hiphop, jazz, metal, pop, reggae, rock), mono 22,050 Hz. Three sources, each pinned:

      Audio    marsyas/gtzan on Hugging Face (data/genres.tar.gz, ~1.2 GB). The original host,
               opihi.cs.uvic.ca, no longer answers. The archive is verified against a pinned SHA-256.
      Key      Alexander Lerch's annotations, audiocontentanalysis/dataset-gtzan-key (MIT), pinned
               to a commit. 837 excerpts carry a key; the other 163 are marked modulating or
               unknown (-1), and all 100 classical excerpts are among them. That is the protocol
               the S-KEY paper scores on ("837 songs from 9 genres": 70.9 with the 60k model, 74.4
               with the 1M model, madmom 67.9), so results here compare directly.
      Tempo    GTZAN-Rhythm v2 (Marchand, Fresnel and Peeters, IRCAM, 2015): every excerpt's beats
               annotated by hand, then averaged into a tempo. Its "tempo mean" column is the BPM
               label. The archive is verified against a pinned SHA-256.

    GTZAN has known faults (Sturm 2013, arXiv:1306.1461): 50 exact repeats, 21 more from the same
    recording, 13 versions of the same song, and some distorted excerpts. None of that changes a
    key or a tempo label, but the repeats count twice, and jazz.00054.wav is not a valid WAV (it
    has no header), which --eval reports as unreadable. See tools/datasets/README.md.

    This is a public research dataset with its own licence (docs/LICENSES.md section 6): it is
    downloaded to a path you choose, outside this repository, and must never be committed.

    The manifest lists paths as audio/genres/<genre>/<genre>.NNNNN.wav, so the genre is the
    parent folder.

.PARAMETER Destination
    Folder to download into (created if missing). Must be outside this repository.

.PARAMETER PerGenre
    Put only the first N excerpts of each genre in the manifest, for a quick stratified check.
    The whole archive is still downloaded.

.PARAMETER Force
    Download and extract again even if the files are already present.

.NOTES
    Writes <Destination>/manifest.txt in the "<path> | <key> | <bpm>" format --eval reads:
      dotnet run --project src/TrayKey.Cli -- --eval <Destination>/manifest.txt --out docs/eval/gtzan.json
    A key of "-" means Lerch marked the excerpt unknown; those are still scored for tempo.
#>

[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [string]$Destination,

    [int]$PerGenre = 0,

    [switch]$Force
)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'   # Invoke-WebRequest's progress bar is very slow on big files

$AudioRevision = 'd2146561ecc7df707d9e6b8318885fe6a39668a2'
$AudioUrl      = "https://huggingface.co/datasets/marsyas/gtzan/resolve/$AudioRevision/data/genres.tar.gz"
$AudioSha256   = 'b28cc067ff6199bd826f5d1a6931458586d64acae7f44b2e882b7a97af057531'
$AudioBytes    = 1226192050

$KeyCommit = 'c6dc7fe8d6949ff29b8b9fc33cd4fdd18be5b6b7'
$KeyUrl    = "https://github.com/audiocontentanalysis/dataset-gtzan-key/archive/$KeyCommit.zip"

$TempoUrl    = 'http://anasynth.ircam.fr/home/system/files/attachment_uploads/marchand/private/GTZAN-Rhythm_v2_ismir2015_lbd_2015-10-28.tar_.gz'
$TempoSha256 = 'a5f8b910f5dd16937352d4a40e0652e4f689b3fea5ed33f845a465f719868c96'

$UserAgent = 'Mozilla/5.0 (Windows NT 10.0; Win64; x64)'

# Lerch's key enumeration (gtzan_key/KeyEnumeration.txt): 0-11 major, 12-23 minor, both starting
# at A and rising by semitones; -1 is "modulation or unknown".
$PitchNames = 'A', 'A#', 'B', 'C', 'C#', 'D', 'D#', 'E', 'F', 'F#', 'G', 'G#'

function Get-Verified {
    param([string]$Uri, [string]$OutFile, [string]$Sha256, [string]$Label)

    if ((Test-Path $OutFile) -and -not $Force) {
        Write-Host "  skip  $Label (already downloaded)"
    }
    else {
        Write-Host "  get   $Label"
        # Downloaded to a .part file and renamed when complete, so an interrupted run is never
        # mistaken for a finished one. curl.exe (bundled with Windows 10 1803+) resumes it on the
        # next run (--continue-at -), retries, and gives up on a connection that has stalled;
        # Invoke-WebRequest has no stall timeout and will hang on a big file.
        $part = "$OutFile.part"
        if ($Force -and (Test-Path $part)) { Remove-Item $part }
        & curl.exe --fail --location --silent --show-error --continue-at - `
            --retry 5 --retry-delay 5 --speed-limit 10000 --speed-time 60 `
            --user-agent $UserAgent --output $part $Uri
        if ($LASTEXITCODE -ne 0) {
            throw "Download of $Label failed (curl exit $LASTEXITCODE). Run the script again to resume."
        }
        Move-Item -Force $part $OutFile
    }

    $actual = (Get-FileHash -Path $OutFile -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($actual -ne $Sha256) {
        Remove-Item $OutFile
        throw "SHA-256 mismatch for $Label.`n  expected: $Sha256`n  actual:   $actual`nDeleted the download; refusing to use an unexpected file."
    }
    Write-Host "  ok    $Label  sha256:$actual"
}

function Expand-Tar {
    param([string]$Archive, [string]$Into)

    New-Item -ItemType Directory -Force -Path $Into | Out-Null
    & tar -xzf $Archive -C $Into
    if ($LASTEXITCODE -ne 0) { throw "tar failed extracting $Archive (exit $LASTEXITCODE)." }
}

New-Item -ItemType Directory -Force -Path $Destination | Out-Null
$Destination = (Resolve-Path $Destination).Path
$audioDir = Join-Path $Destination 'audio'
$notesDir = Join-Path $Destination 'annotations'
New-Item -ItemType Directory -Force -Path $audioDir, $notesDir | Out-Null

Write-Host "Fetching GTZAN into $Destination" -ForegroundColor Cyan

# --- audio -----------------------------------------------------------------------------------
$audioTar = Join-Path $Destination 'genres.tar.gz'
$genresDir = Join-Path $audioDir 'genres'
if ((Test-Path $genresDir) -and -not $Force) {
    Write-Host "  skip  audio (already extracted to $genresDir)"
}
else {
    Get-Verified -Uri $AudioUrl -OutFile $audioTar -Sha256 $AudioSha256 -Label 'genres.tar.gz (~1.2 GB)'
    Write-Host '  unpack genres.tar.gz'
    Expand-Tar -Archive $audioTar -Into $audioDir
    Remove-Item $audioTar
}

# --- key annotations -------------------------------------------------------------------------
$keyZip = Join-Path $notesDir 'dataset-gtzan-key.zip'
$keyRoot = Join-Path $notesDir "dataset-gtzan-key-$KeyCommit"
if (-not (Test-Path $keyRoot) -or $Force) {
    Write-Host '  get   key annotations (Lerch, MIT)'
    Invoke-WebRequest -Uri $KeyUrl -OutFile $keyZip -UserAgent $UserAgent -UseBasicParsing -TimeoutSec 120
    Expand-Archive -Path $keyZip -DestinationPath $notesDir -Force
    Remove-Item $keyZip
}
else {
    Write-Host '  skip  key annotations (already present)'
}

# --- tempo annotations -----------------------------------------------------------------------
$tempoTar = Join-Path $notesDir 'GTZAN-Rhythm_v2.tar.gz'
$tempoRoot = Join-Path $notesDir 'GTZAN-Rhythm_v2_ismir2015_lbd'
if (-not (Test-Path $tempoRoot) -or $Force) {
    Get-Verified -Uri $TempoUrl -OutFile $tempoTar -Sha256 $TempoSha256 -Label 'GTZAN-Rhythm v2 (IRCAM)'
    Expand-Tar -Archive $tempoTar -Into $notesDir
    Remove-Item $tempoTar
}
else {
    Write-Host '  skip  tempo annotations (already present)'
}

# --- manifest --------------------------------------------------------------------------------
$tempoByName = @{}
foreach ($row in Import-Csv (Join-Path $tempoRoot 'stats.csv')) {
    $bpm = 0.0
    if ([double]::TryParse($row.'tempo mean', [System.Globalization.NumberStyles]::Float,
            [System.Globalization.CultureInfo]::InvariantCulture, [ref]$bpm) -and $bpm -gt 0) {
        $tempoByName[$row.filename] = $bpm
    }
}

$lines = [System.Collections.Generic.List[string]]::new()
$genres = Get-ChildItem (Join-Path $keyRoot 'gtzan_key/genres') -Directory | Sort-Object Name
$missingAudio = 0
$keyed = 0
$tempoed = 0
foreach ($genre in $genres) {
    $taken = 0
    foreach ($note in Get-ChildItem $genre.FullName -Filter '*.lerch.txt' | Sort-Object Name) {
        if ($PerGenre -gt 0 -and $taken -ge $PerGenre) { break }

        $stem = $note.Name -replace '\.lerch\.txt$', ''      # blues.00000
        $wav = Join-Path $genresDir "$($genre.Name)/$stem.wav"
        if (-not (Test-Path $wav)) {
            Write-Warning "  no audio for $stem, skipping"
            $missingAudio++
            continue
        }

        $index = [int](Get-Content $note.FullName -Raw).Trim()
        $key = '-'
        if ($index -ge 0 -and $index -le 23) {
            $key = '{0} {1}' -f $PitchNames[$index % 12], $(if ($index -lt 12) { 'major' } else { 'minor' })
        }

        $bpm = $tempoByName["$stem.wav"]
        if ($key -eq '-' -and $null -eq $bpm) { continue }

        $path = "audio/genres/$($genre.Name)/$stem.wav"
        $line = if ($null -ne $bpm) { '{0} | {1} | {2}' -f $path, $key, $bpm.ToString('0.##', [System.Globalization.CultureInfo]::InvariantCulture) }
                else { "$path | $key" }
        $lines.Add($line)
        $taken++
        if ($key -ne '-') { $keyed++ }
        if ($null -ne $bpm) { $tempoed++ }
    }
}

$manifestPath = Join-Path $Destination 'manifest.txt'
Set-Content -Path $manifestPath -Value $lines
Write-Host ''
Write-Host "OK - $($lines.Count) tracks in the manifest: $keyed with a key, $tempoed with a tempo, $missingAudio without audio." -ForegroundColor Green
Write-Host "Manifest: $manifestPath"
Write-Host "Run: dotnet run --project src/TrayKey.Cli -- --eval `"$manifestPath`" --out docs/eval/gtzan.json"
