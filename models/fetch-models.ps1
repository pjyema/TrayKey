#!/usr/bin/env pwsh
# SPDX-FileCopyrightText: 2026 TrayKey contributors
# SPDX-License-Identifier: GPL-3.0-or-later
# With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

<#
.SYNOPSIS
    Downloads the pretrained models and their licence files: TrayKey's own key and chord networks, madmom's key and beat networks, and, to compare against, madmom's chord network and S-KEY.

.DESCRIPTION
    This is the only network access a build of this project needs, and it is invoked
    by the user, never automatically by the app. It downloads exactly the files listed
    below, S-KEY's from Hugging Face, TrayKey's own and madmom's from this repository's release assets,
    and verifies every one against a pinned SHA-256.

    Nothing downloaded here is ever committed - models/ is gitignored.

    Without these files the tray app falls back to a built-in chroma-template key detector
    (no download, less accurate, key marked basic), and the console harness shows tempo only
    unless run with --key-detector chroma.

    Model: S-KEY (Deezer Research, ICASSP 2025, arXiv:2501.12907), via the community
    ONNX export at https://huggingface.co/aaatmy/skey-onnx, built from the upstream
    checkpoint deezer/skey@918b83d273568d5041569bb8068843d19a335726 (skey/models/skey.pt).
    Upstream code licence: MIT, Copyright (c) 2019-present, Deezer SA.
    Since October 2026 Deezer allows the weights for non-commercial research only (docs/LICENSES.md section 3): they are fetched to compare
    detectors and for the tests. The app never listens with them, and neither git nor a release carries them.

.NOTES
    Pinned to HF commit c04b6a2bc1d82e50b46d8669560d056f3a2344ab (2026-09-17, the repo's
    HEAD as of this pin) rather than the moving `main` ref, so a later upstream change
    cannot silently change what gets downloaded. All six of S-KEY's SHA-256 hashes below were verified
    against that exact commit on 2026-09-22, and the app loads exactly what this downloads
    (see ModelLocator in TrayKey.KeyDetection).
#>

[CmdletBinding()]
param(
    [switch]$Force,

    # Leave TrayKey's own key networks out; the app then runs madmom's key network.
    [switch]$SkipTrayKey,

    # Leave madmom's key network out; without TrayKey's own networks too, the app then has only its basic key detector.
    [switch]$SkipMadmom,

    # Leave madmom's beat networks out; the key's light then follows the energy and the peaks, with no beat.
    [switch]$SkipBeats,

    # Leave the chord networks out, TrayKey's own and the one of madmom's it is compared with; the song analysis window then shows no chords.
    [switch]$SkipChords
)

$ErrorActionPreference = 'Stop'

$ModelDir       = $PSScriptRoot
$PinnedRevision = 'c04b6a2bc1d82e50b46d8669560d056f3a2344ab'
$BaseUrl        = "https://huggingface.co/aaatmy/skey-onnx/resolve/$PinnedRevision"

# Every file is hashed, not just the model: skey-keys.json decides the class order the
# detector reads its output through, and the licence files must match what MIT requires
# travel with the artefact. A changed or substituted upstream file fails loudly, not silently.
$Files = [ordered]@{
    'skey.onnx'         = '50bac66d5b02868afad07a0b159f08495cc3f5d8492654587e828ed4686412b1'
    'skey-keys.json'    = 'e13a27bae5731b7a5335e22b110ff75fa0dba8a04f436f16768169a212297e71'
    'manifest.json'     = 'c398820db18e60f21de1c44f1d273d62791b619cd231fcd7187210299b0a3b67'
    'LICENSE'           = '2087d50b26616ddb94416f4f18f173ea40bd6614b132316ed515dfe22a4e066d'
    'ConvNeXt-LICENSE'  = 'da6d3703ed11cbe42bd212c725957c98da23cbff1998c05fa4b3d976d1a58e93'
    'nnAudio-LICENSE'   = 'ec423cc5506eea1ffbfc9955c3ec8f86139996963d84ff306a5ee41eda8a4ff1'
}
$ExpectedBytes = 324536

Write-Host "Fetching S-KEY model (revision $PinnedRevision) into $ModelDir" -ForegroundColor Cyan

function Get-Sha256([string]$Path) {
    (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant()
}

# A file takes its final name only once its hash is checked. The app loads whatever skey.onnx it
# finds, so a download cut short, or a copy that does not match its pin, must never sit there.
foreach ($file in $Files.Keys) {
    $dest = Join-Path $ModelDir $file
    $expectedSha = $Files[$file]
    if ((Test-Path -LiteralPath $dest) -and -not $Force) {
        if ((Get-Sha256 $dest) -eq $expectedSha) {
            Write-Host "  skip  $file (already present and verified; use -Force to re-download)"
            continue
        }
        Remove-Item -LiteralPath $dest -Force
        Write-Host "  get   $file (the copy here did not match its pinned hash, so it was removed)"
    }
    else {
        Write-Host "  get   $file"
    }

    $partial = "$dest.part"
    try {
        Invoke-WebRequest -Uri "$BaseUrl/$file" -OutFile $partial -UseBasicParsing
        $actualSha = Get-Sha256 $partial
        if ($actualSha -ne $expectedSha) {
            throw "SHA-256 mismatch for $file.`n  expected: $expectedSha`n  actual:   $actualSha`nRefusing to use an unexpected file."
        }
        Move-Item -LiteralPath $partial -Destination $dest -Force
    }
    finally {
        Remove-Item -LiteralPath $partial -Force -ErrorAction SilentlyContinue
    }
}

# Every file was checked against its pin above, before it took its name or when it was found.
Write-Host ""
foreach ($file in $Files.Keys) {
    Write-Host "  ok    $file  sha256:$($Files[$file])"
}

$actualBytes = (Get-Item (Join-Path $ModelDir 'skey.onnx')).Length
if ($actualBytes -ne $ExpectedBytes) {
    throw "Size mismatch for skey.onnx: expected $ExpectedBytes bytes, got $actualBytes."
}

Write-Host ""
Write-Host "OK - all six files verified against revision $PinnedRevision" -ForegroundColor Green

# --- madmom's networks, release assets of this repository ----------------------------------------------------------
# Our own ONNX exports of madmom's networks: the 2018 key network (Korzeniowski and Widmer, ISMIR 2018;
# tools/models/export-madmom-key.py) and the 2016 chord network (Korzeniowski and Widmer, MLSP 2016; tools/models/export-madmom-chords.py),
# both from madmom_models commit 7e3dc1b0cad499792767074d03c38b194b9b0a79, and the online beat networks. Their weights are
# CC BY-NC-SA 4.0 (madmom-LICENSE, docs/LICENSES.md sections 2 and 3a). Each is optional: without the key's nothing stands in for TrayKey's own,
# without the beat's the light has no beat, so a failure here is a warning. The chord network is only for comparing: the app never reads chords with
# it, and no release carries it.
$ReleaseRepository = 'pjyema/TrayKey'
# TrayKey's own key networks: two small networks trained from nothing for live windows, one graph
# (tools/models/train-key, docs/LICENSES.md section 3b). Optional: without it the app runs madmom's, below.
$TrayKeyRelease    = 'models-traykey-key-1'
$TrayKeyFiles = [ordered]@{
    'traykey-key.onnx'    = '05af047c9a2f2304a83dc960f9812f04a84551b4cf5e483a6bbb3f992a83c510'
    'traykey-key-LICENSE' = '709d811a2761f8309b25600515df00572a6ee82f5d0794dfc75102ce415dd3c2'
}
# TrayKey's own chord network, for the song analysis window, and its CRF (tools/models/train-chords, docs/LICENSES.md section 3c). Optional:
# without it the window shows no chords.
$TrayKeyChordsRelease = 'models-traykey-chords-1'
$TrayKeyChordsFiles = [ordered]@{
    'traykey-chords.onnx'     = '9e6fae0faae14bc1cef5bd67c829f41840f41843f009844a1fd51644445d4358'
    'traykey-chords-crf.json' = 'e20ef070507f9fed88f78b62501c9d5838e71019dad8e622b9e518b4dc8fb16f'
    'traykey-chords-LICENSE'  = 'b03803d3fb86ba3f4d8e94e284e2161f029c62de60a29d3080a8c6d9069ecb40'
}
$MadmomRelease     = 'models-madmom-key-2018'
$MadmomFiles = [ordered]@{
    'madmom-key.onnx'                 = 'ec341eeaa4b87e81393f3b9522ea4ef322643c780b1937fb721b4fe81cf8face'
    'madmom-key-keys.json'            = 'd0c57e81de7b2e61563caa4fac56579a534f662d114dadf0e458e7fe1e98eafb'
    'madmom-LICENSE'                  = 'fb589212f14719cf96058cff2d8c6221fe8c4aef20f855706df19adac1e91cc8'
    'madmom-key-export-manifest.json' = '4cb7af60452cbdc9f291160cee860ec371cba5f486acbd4ddc90a0375ba68a14'
}
$ChordsRelease = 'models-madmom-chords-2016'
$ChordsFiles = [ordered]@{
    'madmom-chords-frontend.onnx'        = 'b491da4f6a9b3bc702a73a12cc9f55b5f64df0d96ddc3ba6790189119ff19948'
    'madmom-chords.onnx'                 = '4d63b8a339c7b5b23c3605b02f6cd3cd6df9caf56ed97ac0412098819918ab49'
    'madmom-chords-crf.json'             = 'd6d6364e52d260341c6e89408df5a776f11a28c27e93417c1b99926230aace37'
    'madmom-LICENSE'                     = 'fb589212f14719cf96058cff2d8c6221fe8c4aef20f855706df19adac1e91cc8'
    'madmom-chords-export-manifest.json' = 'de644dcc5fb480d9565b398f398ccac34fd6e65e6f16d4c0f6e709de6da56996'
}
$BeatsRelease = 'models-madmom-beats-2016'
$BeatsFiles = [ordered]@{
    'madmom-beats.json'                 = 'cbd0482103fd37d7cf6ec846abba71361079321d551cfefc7805816300ca1acb'
    'madmom-LICENSE'                    = 'fb589212f14719cf96058cff2d8c6221fe8c4aef20f855706df19adac1e91cc8'
    'madmom-beats-export-manifest.json' = 'bfc60deba3a8018fffb3374489307b92ea99fad3861b3daecec2669195eba1a0'
}

# Fetches a release's files, each checked against its pin before it takes its name. A partial set is removed: the app would find a model without the
# files that go with it.
function Install-ReleaseFiles([string]$Release, $Files, [string]$What, [string]$Fallback) {
    Write-Host ""
    Write-Host "Fetching $What ($Release) into $ModelDir" -ForegroundColor Cyan
    $baseUrl = "https://github.com/$ReleaseRepository/releases/download/$Release"
    $ok = $true
    foreach ($file in $Files.Keys) {
        $dest = Join-Path $ModelDir $file
        $expectedSha = $Files[$file]
        if ((Test-Path -LiteralPath $dest) -and -not $Force -and (Get-Sha256 $dest) -eq $expectedSha) {
            Write-Host "  skip  $file (already present and verified)"
            continue
        }

        Remove-Item -LiteralPath $dest -Force -ErrorAction SilentlyContinue
        Write-Host "  get   $file"
        $partial = "$dest.part"
        try {
            try {
                # A public repository serves release assets to anyone.
                Invoke-WebRequest -Uri "$baseUrl/$file" -OutFile $partial -UseBasicParsing
            }
            catch {
                # Fallback: the GitHub CLI, if it is installed (for a client the plain download cannot reach).
                if (-not (Get-Command gh -ErrorAction SilentlyContinue)) { throw }
                $staging = Join-Path ([IO.Path]::GetTempPath()) ([IO.Path]::GetRandomFileName())
                New-Item -ItemType Directory -Path $staging | Out-Null
                try {
                    & gh release download $Release --repo $ReleaseRepository --pattern $file --dir $staging
                    if ($LASTEXITCODE -ne 0) { throw "gh release download failed (exit $LASTEXITCODE)" }
                    Move-Item -LiteralPath (Join-Path $staging $file) -Destination $partial -Force
                }
                finally {
                    Remove-Item -LiteralPath $staging -Recurse -Force -ErrorAction SilentlyContinue
                }
            }

            $actualSha = Get-Sha256 $partial
            if ($actualSha -ne $expectedSha) {
                throw "SHA-256 mismatch for $file (expected $expectedSha, got $actualSha)"
            }
            Move-Item -LiteralPath $partial -Destination $dest -Force
            Write-Host "  ok    $file  sha256:$expectedSha"
        }
        catch {
            Write-Warning "  $file not fetched: $_"
            $ok = $false
        }
        finally {
            Remove-Item -LiteralPath $partial -Force -ErrorAction SilentlyContinue
        }
    }

    if ($ok) {
        Write-Host "OK - $What verified." -ForegroundColor Green
    }
    else {
        foreach ($file in $Files.Keys) {
            # madmom-LICENSE is shared by all three sets: it stays while the other set's files are there.
            if ($file -eq 'madmom-LICENSE') { continue }
            Remove-Item -LiteralPath (Join-Path $ModelDir $file) -Force -ErrorAction SilentlyContinue
        }
        Write-Warning "$What is not available; $Fallback"
    }
}

if ($SkipTrayKey) {
    Write-Host ""
    Write-Host "Skipping TrayKey's own key networks (-SkipTrayKey): the app will run madmom's key network." -ForegroundColor Yellow
}
else {
    Install-ReleaseFiles $TrayKeyRelease $TrayKeyFiles "TrayKey's own key networks" "the app will run madmom's key network. Run this script again, or pass -SkipTrayKey."
}

if ($SkipMadmom) {
    Write-Host ""
    Write-Host "Skipping madmom's key network (-SkipMadmom): without TrayKey's own networks the app will have only its basic key detector." -ForegroundColor Yellow
}
else {
    Install-ReleaseFiles $MadmomRelease $MadmomFiles "madmom's key network" "without TrayKey's own networks the app will have only its basic key detector. Run this script again, or pass -SkipMadmom."
}

if ($SkipBeats) {
    Write-Host ""
    Write-Host "Skipping madmom's beat networks (-SkipBeats): the key's light will follow the energy and the peaks, with no beat." -ForegroundColor Yellow
}
else {
    Install-ReleaseFiles $BeatsRelease $BeatsFiles "madmom's beat networks" "the key's light will follow the energy and the peaks, with no beat. Run this script again, or pass -SkipBeats."
}

if ($SkipChords) {
    Write-Host ""
    Write-Host "Skipping the chord networks (-SkipChords): the song analysis will show no chords." -ForegroundColor Yellow
}
else {
    Install-ReleaseFiles $TrayKeyChordsRelease $TrayKeyChordsFiles "TrayKey's own chord network" "the song analysis will show no chords. Run this script again, or pass -SkipChords."
    Install-ReleaseFiles $ChordsRelease $ChordsFiles "madmom's chord network" "there is nothing to compare TrayKey's own with, and the app does not need it. Run this script again, or pass -SkipChords."
}

Write-Host "See docs/LICENSES.md for attribution obligations."
