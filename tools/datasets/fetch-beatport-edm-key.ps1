#!/usr/bin/env pwsh
# SPDX-FileCopyrightText: 2026 TrayKey contributors
# SPDX-License-Identifier: GPL-3.0-or-later
# With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

<#
.SYNOPSIS
    Downloads the Beatport EDM Key dataset (GiantSteps-MTG) and writes --eval manifests: the EDM training corpus.

.DESCRIPTION
    1,486 two-minute Beatport previews across EDM subgenres, each annotated by an expert (Angel Faraldo) with a main
    key, a confidence of 0, 1 or 2, and the times of any key change (Zenodo 1101082, 2017). It shares no track with
    GiantSteps Key or GiantSteps+, which is why a fusion can be fitted on it and tested on those.

    Three files, each pinned by SHA-256 (Zenodo publishes MD5s; both were checked at the first run):

      audio.zip                          2,127,891,180 bytes, the MP3 previews
      keys.zip                           380,107 bytes, one text file of the main key per track
      Beatport-EDM-Key-Dataset.xlsx      148,165 bytes, the key, confidence and key changes per track

    Manifests, in the "<path> | <key>" format --eval reads, beside the audio:

      manifest.txt        every track whose main key is major or minor and never changes: 1,360
      manifest-train.txt  the same, confidence 1 and 2, what a fusion is fitted on: 1,344
      manifest-sure.txt   confidence 2 only: 1,151

    The key rule is GiantSteps+'s (fetch-giantsteps-plus.ps1): the tonic and major-or-minor, so "F minor phrygian" is
    F minor; the first of written alternatives ("F major | D minor"); "X" (no key) and "other" are left out.

    The annotations are CC BY-SA 4.0; the audio is Beatport's previews, distributed for research. Everything stays
    outside this repository (docs/LICENSES.md section 6).

.PARAMETER Destination
    Folder to download into (created if missing). Must be outside this repository.

.PARAMETER Force
    Download and extract again even if the files are already present.
#>

[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [string]$Destination,

    [switch]$Force
)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

$Record = 'https://zenodo.org/records/1101082/files'
$Files = @(
    @{ Name = 'audio.zip'; Sha256 = '1d3269e6c8720c682c13fd18eaf7cebca0177ae7c70eace6201bcdb96f31ab5b' },
    @{ Name = 'keys.zip'; Sha256 = '8163204c685eb63b877e07375aae4a6798dd3a14fa6cb8dcfece9f3f1e8f43a4' },
    @{ Name = 'Beatport-EDM-Key-Dataset.xlsx'; Sha256 = '756ec8c9709a50c03c1c741cf051e2b0bb984df3dc914ec733933cd92cd584dc' }
)
$UserAgent = 'Mozilla/5.0 (Windows NT 10.0; Win64; x64)'

function Get-Verified {
    param([string]$Uri, [string]$OutFile, [string]$Sha256)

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

    $actual = (Get-FileHash -Path $OutFile -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($actual -ne $Sha256) {
        Remove-Item $OutFile
        throw "SHA-256 mismatch for $label (expected $Sha256, got $actual). Deleted it; refusing an unexpected file."
    }
    Write-Host "  ok    $label"
}

# The first worksheet of an .xlsx as rows of cell text: an .xlsx is a zip of XML, so no Excel and no module is needed.
function Read-XlsxRows {
    param([string]$Path)

    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $zip = [System.IO.Compression.ZipFile]::OpenRead($Path)
    try {
        function Read-Entry([string]$name) {
            $entry = $zip.GetEntry($name)
            if ($null -eq $entry) { return $null }
            $reader = [System.IO.StreamReader]::new($entry.Open())
            try { [xml]$reader.ReadToEnd() } finally { $reader.Dispose() }
        }

        $shared = @()
        $sharedXml = Read-Entry 'xl/sharedStrings.xml'
        if ($null -ne $sharedXml) {
            # A shared string is one <t>, or several runs (<r><t>) to be joined.
            $shared = @($sharedXml.sst.si | ForEach-Object { ($_.SelectNodes('.//*[local-name()="t"]') | ForEach-Object { $_.InnerText }) -join '' })
        }

        $sheet = Read-Entry 'xl/worksheets/sheet1.xml'
        foreach ($row in $sheet.worksheet.sheetData.row) {
            $cells = @{}
            foreach ($cell in $row.c) {
                # "C12" -> column 2 (A is 0); cells that are empty are simply absent.
                $letters = ($cell.r -replace '\d', '')
                $column = 0
                foreach ($ch in $letters.ToCharArray()) { $column = ($column * 26) + ([int][char]$ch - 64) }
                $column--
                $text = switch ($cell.t) {
                    's' { $shared[[int]$cell.v] }
                    'inlineStr' { $cell.is.InnerText }
                    default { $cell.v }
                }
                $cells[$column] = "$text"
            }

            $width = if ($cells.Count -gt 0) { ($cells.Keys | Measure-Object -Maximum).Maximum + 1 } else { 0 }
            , @(0..([Math]::Max($width - 1, 0)) | ForEach-Object { if ($cells.ContainsKey($_)) { $cells[$_] } else { '' } })
        }
    }
    finally {
        $zip.Dispose()
    }
}

New-Item -ItemType Directory -Force -Path $Destination | Out-Null
$Destination = (Resolve-Path $Destination).Path
Write-Host "Fetching Beatport EDM Key into $Destination" -ForegroundColor Cyan

foreach ($file in $Files) {
    Get-Verified -Uri "$Record/$($file.Name)?download=1" -OutFile (Join-Path $Destination $file.Name) -Sha256 $file.Sha256
}

$audioDir = Join-Path $Destination 'audio'
if ((Test-Path $audioDir) -and -not $Force) {
    Write-Host '  skip  unpacking audio.zip (audio\ exists)'
}
else {
    Write-Host '  unpack audio.zip'
    # Not Expand-Archive: its -Force trips over these file names ("Cannot find path" on the first one).
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [System.IO.Compression.ZipFile]::ExtractToDirectory((Join-Path $Destination 'audio.zip'), $Destination, $true)
}

# The audio's names start with the Beatport id: "<id> <artists> - <title> (<mix>).mp3".
$audioById = @{}
foreach ($mp3 in Get-ChildItem $audioDir -Filter '*.mp3') {
    if ($mp3.Name -match '^(\d+) ') { $audioById[$Matches[1]] = $mp3.Name }
}

$rows = @(Read-XlsxRows (Join-Path $Destination 'Beatport-EDM-Key-Dataset.xlsx'))
$header = $rows[0]
$idColumn = [Array]::IndexOf($header, 'id')
$keyColumn = [Array]::IndexOf($header, 'main_key')
$confidenceColumn = [Array]::IndexOf($header, 'confidence')
$changeColumn = [Array]::IndexOf($header, 'change1')
if ($idColumn -lt 0 -or $keyColumn -lt 0 -or $confidenceColumn -lt 0 -or $changeColumn -lt 0) {
    throw "The spreadsheet's header is not the one this script knows: $($header -join ', ')"
}

$pitchClasses = @('C', 'C#', 'Db', 'D', 'D#', 'Eb', 'E', 'F', 'F#', 'Gb', 'G', 'G#', 'Ab', 'A', 'A#', 'Bb', 'B', 'Cb')
$all = [System.Collections.Generic.List[string]]::new()
$train = [System.Collections.Generic.List[string]]::new()
$sure = [System.Collections.Generic.List[string]]::new()
$changes = 0
$noKey = 0
$noAudio = 0

# A row ends at its last non-empty cell, so a column past its end is simply empty.
function Get-Cell($row, [int]$column) { if ($column -lt $row.Count) { "$($row[$column])".Trim() } else { '' } }

foreach ($row in $rows | Select-Object -Skip 1) {
    $id = Get-Cell $row $idColumn
    if ($id -eq '') { continue }

    if ((Get-Cell $row $changeColumn) -ne '') {
        $changes++
        continue
    }

    $words = (Get-Cell $row $keyColumn) -split '\s+'
    $mode = if ($words.Count -ge 2) { $words[1].ToLowerInvariant() } else { '' }
    if ($words.Count -lt 2 -or $pitchClasses -cnotcontains $words[0] -or $mode -notin @('major', 'minor')) {
        $noKey++
        continue
    }

    if (-not $audioById.ContainsKey($id)) {
        $noAudio++
        continue
    }

    $line = "audio/$($audioById[$id]) | $($words[0]) $mode"
    $confidence = [int](Get-Cell $row $confidenceColumn)
    $all.Add($line)
    if ($confidence -ge 1) { $train.Add($line) }
    if ($confidence -ge 2) { $sure.Add($line) }
}

Set-Content -Path (Join-Path $Destination 'manifest.txt') -Value $all
Set-Content -Path (Join-Path $Destination 'manifest-train.txt') -Value $train
Set-Content -Path (Join-Path $Destination 'manifest-sure.txt') -Value $sure

Write-Host ""
Write-Host "OK - $($all.Count) tracks with one major or minor key: $($train.Count) at confidence 1 or 2, $($sure.Count) at 2." -ForegroundColor Green
Write-Host "Left out: $changes with a key change, $noKey with no major or minor key, $noAudio without audio."
Write-Host "Manifests: manifest.txt, manifest-train.txt, manifest-sure.txt in $Destination"
