# SPDX-FileCopyrightText: 2026 TrayKey contributors
# SPDX-License-Identifier: GPL-3.0-or-later
# With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

<#
.SYNOPSIS
    Builds TrayKey's release: a portable ZIP, a per-user installer, and their SHA-256 sums.

.DESCRIPTION
    One script for a local build and for the release workflow, so the two cannot drift:

      1. checks the version (and, given -Tag, that the tag is "v<version>");
      2. makes sure the key model is present and matches its pinned hashes (models/fetch-models.ps1);
      3. publishes the tray app self-contained for win-x64: no .NET needed on the target machine, and adds the Visual C++ runtime's
         four DLLs that ONNX Runtime needs, from the building machine's Visual Studio (no Visual C++ install needed either);
      4. stages it with the model and its licences, the notices (ours, plus ONNX Runtime's and the .NET runtime's
         own, verbatim from the restored packages), LICENSE.txt and README.txt;
      5. runs the staged copy's --self-test, which must pass;
      6. zips it, builds the installer with Inno Setup 7 (unless -SkipInstaller), and writes SHA256SUMS.txt.

    Nothing here signs anything: the release is unsigned.

.EXAMPLE
    pwsh tools/release/build-release.ps1
    pwsh tools/release/build-release.ps1 -Tag v1.0.0 -OutDir artifacts/release
#>
[CmdletBinding()]
param(
    [string]$Tag,
    [string]$OutDir,
    [switch]$SkipInstaller,
    [string]$Iscc,
    # The folder that holds the Visual C++ runtime's DLLs (Microsoft.VC14*.CRT); found through vswhere when not given.
    [string]$VcRedistDir
)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
if (-not $OutDir) { $OutDir = Join-Path $root 'artifacts\release' }
New-Item -ItemType Directory -Force $OutDir | Out-Null
$OutDir = (Resolve-Path $OutDir).Path

# 1. The version is set once, in Directory.Build.props.
$version = ([xml](Get-Content -Raw (Join-Path $root 'Directory.Build.props'))).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
if (-not $version) { throw 'No <Version> in Directory.Build.props.' }
if ($Tag -and $Tag -ne "v$version") { throw "The tag is $Tag but Directory.Build.props says $version. Bump the version, or tag v$version." }
$name = "TrayKey-$version"
Write-Host "Building $name" -ForegroundColor Cyan

# 2. The model, checked against its pins (downloads only what is missing or wrong).
& pwsh -NoProfile -File (Join-Path $root 'models\fetch-models.ps1')
if ($LASTEXITCODE -ne 0) { throw 'The key model could not be fetched or verified.' }

# 3. Publish. Self-contained and for one runtime, so one native ONNX Runtime ships; the framework's own translations dropped
#    (SatelliteResourceLanguages=en: Windows draws its own buttons in its own language, and ours are the app's, which stay), and
#    no pseudo-locale (IncludePseudoLocale=false: it is for tests and the snapshot tool); not single
#    file (it would unpack native DLLs to a temp folder at every start); not trimmed (WinForms cannot be); not
#    ReadyToRun (measured 2026-09-25: 0.1-0.2 s off a 1.8-2.1 s self-test, for 32 MB more).
$staging = Join-Path $OutDir 'staging'
$app = Join-Path $staging $name
Remove-Item -Recurse -Force $staging -ErrorAction SilentlyContinue
& dotnet publish (Join-Path $root 'src\TrayKey.Tray\TrayKey.Tray.csproj') -c Release -r win-x64 --self-contained `
    -p:SatelliteResourceLanguages=en -p:IncludePseudoLocale=false -o $app --nologo
if ($LASTEXITCODE -ne 0) { throw 'dotnet publish failed.' }

# Import libraries are for linking against ONNX Runtime, not for running it.
Get-ChildItem $app -Filter *.lib | Remove-Item

# ONNX Runtime's native library is built against the Visual C++ runtime, which a clean Windows does not have (Windows Sandbox has none):
# without it the library does not load and the app has no key model. Its four files ship beside the app, taken from the Visual C++
# redistributable folder of the Visual Studio on the building machine, which Microsoft allows to be copied with an app. The self-test
# looks for them (it cannot tell otherwise: the building machine has the runtime installed).
$vcFiles = 'vcruntime140.dll', 'vcruntime140_1.dll', 'msvcp140.dll', 'msvcp140_1.dll'
if (-not $VcRedistDir) {
    $vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
    if (-not (Test-Path $vswhere)) { throw 'No vswhere.exe: install Visual Studio (or its Build Tools) with C++, or pass -VcRedistDir.' }
    $redistRoots = & $vswhere -products * -property installationPath |
        ForEach-Object { Join-Path $_ 'VC\Redist\MSVC' } | Where-Object { Test-Path $_ }
    $VcRedistDir = $redistRoots |
        ForEach-Object { Get-ChildItem $_ -Directory | Where-Object Name -Match '^\d+(\.\d+)+$' } |
        Sort-Object { [version]$_.Name } -Descending |
        ForEach-Object { Get-ChildItem (Join-Path $_.FullName 'x64') -Directory -Filter 'Microsoft.VC14*.CRT' -ErrorAction SilentlyContinue } |
        Select-Object -First 1 -ExpandProperty FullName
    if (-not $VcRedistDir) { throw 'No Visual C++ redistributable folder (VC\Redist\MSVC\<version>\x64\Microsoft.VC14*.CRT) was found.' }
}
foreach ($file in $vcFiles) {
    $source = Join-Path $VcRedistDir $file
    if (-not (Test-Path $source)) { throw "The Visual C++ runtime file $file is not in $VcRedistDir." }
    Copy-Item $source $app
}
$vcVersion = (Get-Item (Join-Path $app 'vcruntime140.dll')).VersionInfo.ProductVersion
Write-Host "  Visual C++ runtime $vcVersion from $VcRedistDir"

# The optional update checker: the one assembly that can reach the network. The tray does not reference it, so the publish above has not copied it;
# it is built apart and staged outside the app folder, so the portable ZIP can never hold it. Only the installer offers it (a tick box, unticked).
$optional = Join-Path $staging 'optional'
& dotnet publish (Join-Path $root 'src\TrayKey.Updates\TrayKey.Updates.csproj') -c Release -o $optional --nologo
if ($LASTEXITCODE -ne 0) { throw 'dotnet publish of the update checker failed.' }
$updatesDll = Join-Path $optional 'TrayKey.Updates.dll'
if (-not (Test-Path $updatesDll)) { throw 'TrayKey.Updates.dll was not built.' }
if (Test-Path (Join-Path $app 'TrayKey.Updates.dll')) { throw 'TrayKey.Updates.dll is in the app folder: the tray must not reference it.' }

# 4. The model, with its licences and where it comes from.
$models = Join-Path $app 'models'
New-Item -ItemType Directory -Force $models | Out-Null
foreach ($file in 'skey.onnx', 'skey-keys.json', 'manifest.json', 'LICENSE', 'ConvNeXt-LICENSE', 'nnAudio-LICENSE') {
    Copy-Item (Join-Path $root "models\$file") $models
}
$modelHash = (Get-FileHash (Join-Path $models 'skey.onnx') -Algorithm SHA256).Hash.ToLowerInvariant()
$provenance = @"
The fallback key model: S-KEY, by Deezer Research
=================================================

skey.onnx        SHA-256 $modelHash

Paper      Kong, Meseguer-Brocal, Lostanlen, Lagrange, Peeters. "S-KEY: Self-supervised Learning of Major and
           Minor Keys from Audio." ICASSP 2025. arXiv:2501.12907
Upstream   https://github.com/deezer/skey, commit 918b83d273568d5041569bb8068843d19a335726,
           skey/models/skey.pt (SHA-256 78dfd0ad4fa9434bf7cec70a25934b7c575bda9c80e994700140770ad3a5ead4)
Export     https://huggingface.co/aaatmy/skey-onnx, commit c04b6a2bc1d82e50b46d8669560d056f3a2344ab
           (manifest.json here records the upstream commit and hash it was built from)
Licence    MIT, Copyright (c) 2019-present, Deezer SA (LICENSE). The architecture derives from ConvNeXt
           (ConvNeXt-LICENSE, MIT) and the front end in the graph from nnAudio (nnAudio-LICENSE, MIT).

Every file here was checked against a pinned SHA-256 (models/fetch-models.ps1 in the source) before it was
packaged. TrayKey still runs without this folder, with a simpler, less accurate key detector marked "basic".
A copy made by the installer with the song analyser left out has no madmom-chords* files, though they are described here.
"@

# TrayKey's own key networks, what the app listens with, when fetch-models.ps1 got them (docs/LICENSES.md section 3b).
$missingModels = @()
$ownFiles = 'traykey-key.onnx', 'traykey-key-LICENSE'
if (-not ($ownFiles | Where-Object { -not (Test-Path (Join-Path $root "models\$_")) })) {
    foreach ($file in $ownFiles) { Copy-Item (Join-Path $root "models\$file") $models }
    $ownHash = (Get-FileHash (Join-Path $models 'traykey-key.onnx') -Algorithm SHA256).Hash.ToLowerInvariant()
    $provenance += @"


TrayKey's own key networks: what the app listens with
=====================================================

traykey-key.onnx  SHA-256 $ownHash

What       A small network trained for live windows, and S-KEY's network (above) trained further, fused in one graph.
Trained    By tools/models/train-key in TrayKey's source, on the key labels of FMAKv2 (Kong; Zenodo 12759100) and FMAK
           (Wong, Hernandez; Zenodo 10719860), both CC BY 4.0, and Beatport EDM Key (Faraldo; Zenodo 1101082),
           CC BY-SA 4.0, and on clips of the Free Music Archive (FMA large) that the networks labelled themselves.
           No audio and no other model's answers are in it.
Licence    GPL-3.0-or-later, with S-KEY's, ConvNeXt's and nnAudio's MIT notices (traykey-key-LICENSE).
"@
}
else {
    Write-Warning "TrayKey's own key networks are not in models/: this build listens with S-KEY and madmom's key network."
    $missingModels += "TrayKey's own key networks (release models-traykey-key-1)"
}

# madmom's key network, S-KEY's second opinion when the app's own networks are missing: with its licence, which is non-commercial
# (docs/LICENSES.md section 3).
$madmomFiles = 'madmom-key.onnx', 'madmom-key-keys.json', 'madmom-LICENSE', 'madmom-key-export-manifest.json'
if (-not ($madmomFiles | Where-Object { -not (Test-Path (Join-Path $root "models\$_")) })) {
    foreach ($file in $madmomFiles) { Copy-Item (Join-Path $root "models\$file") $models }
    $madmomHash = (Get-FileHash (Join-Path $models 'madmom-key.onnx') -Algorithm SHA256).Hash.ToLowerInvariant()
    $provenance += @"


The fallback's second key model: madmom's key network, by CP JKU
================================================================

madmom-key.onnx  SHA-256 $madmomHash

Paper      Korzeniowski, Widmer. "Genre-Agnostic Key Classification with Convolutional Neural Networks."
           ISMIR 2018.
Upstream   https://github.com/CPJKU/madmom_models, commit 7e3dc1b0cad499792767074d03c38b194b9b0a79,
           key/2018/key_cnn.pkl (SHA-256 c58ba553be1048877662a663a2670c0051b3c2c66d109b6042ba722ed0bfc7a6)
Changed    Converted to one ONNX graph with madmom's front end inside it, at 22,050 Hz, by
           tools/models/export-madmom-key.py in TrayKey's source (madmom-key-export-manifest.json here
           records the checks). It gives madmom's own key on every track checked.
Licence    Creative Commons Attribution-NonCommercial-ShareAlike 4.0 (madmom-LICENSE): not for commercial use.
"@
}
else {
    Write-Warning "madmom's key network is not in models/: this build has S-KEY alone."
    $missingModels += "madmom's key network (release models-madmom-key-2018)"
}

# madmom's chord network, for the song analysis window's chords, when fetch-models.ps1 got it: the same licence.
$chordFiles = 'madmom-chords-frontend.onnx', 'madmom-chords.onnx', 'madmom-chords-crf.json', 'madmom-LICENSE', 'madmom-chords-export-manifest.json'
if (-not ($chordFiles | Where-Object { -not (Test-Path (Join-Path $root "models\$_")) })) {
    foreach ($file in $chordFiles) { Copy-Item (Join-Path $root "models\$file") $models }
    $chordHash = (Get-FileHash (Join-Path $models 'madmom-chords.onnx') -Algorithm SHA256).Hash.ToLowerInvariant()
    $frontEndHash = (Get-FileHash (Join-Path $models 'madmom-chords-frontend.onnx') -Algorithm SHA256).Hash.ToLowerInvariant()
    $provenance += @"


The chord model: madmom's chord network, by CP JKU
==================================================

madmom-chords.onnx           SHA-256 $chordHash
madmom-chords-frontend.onnx  SHA-256 $frontEndHash

Paper      Korzeniowski, Widmer. "A Fully Convolutional Deep Auditory Model for Musical Chord Recognition."
           MLSP 2016.
Upstream   https://github.com/CPJKU/madmom_models, commit 7e3dc1b0cad499792767074d03c38b194b9b0a79,
           chords/2016/chords_cnnfeat.pkl (SHA-256 59ac731a514880d7ec22ed9ee33935fc1683d2a03d8a7b4b81d26a3da944ce7d) and
           chords_cnncrf.pkl (SHA-256 4b8a63b4bb5bea076cf1babc76d5cb0a3618e6125d9a3a998f441d61308676af)
Changed    Converted to two ONNX graphs (madmom's front end at 22,050 Hz, and the network with the CRF's observation
           weights folded in) and a JSON file of the CRF's transitions, by tools/models/export-madmom-chords.py in
           TrayKey's source (madmom-chords-export-manifest.json here records the checks). It gives madmom's own
           chord on every track checked.
Licence    Creative Commons Attribution-NonCommercial-ShareAlike 4.0 (madmom-LICENSE): not for commercial use.
"@
}
else {
    Write-Warning "madmom's chord network is not in models/: this build shows no chords for a song."
    $missingModels += "madmom's chord network (release models-madmom-chords-2016)"
}

# madmom's online beat networks, for the tile's beat light, when fetch-models.ps1 got them: the same licence.
$beatFiles = 'madmom-beats.json', 'madmom-LICENSE', 'madmom-beats-export-manifest.json'
if (-not ($beatFiles | Where-Object { -not (Test-Path (Join-Path $root "models\$_")) })) {
    foreach ($file in $beatFiles) { Copy-Item (Join-Path $root "models\$file") $models }
    $beatHash = (Get-FileHash (Join-Path $models 'madmom-beats.json') -Algorithm SHA256).Hash.ToLowerInvariant()
    $provenance += @"


The beat model: madmom's online beat networks, by CP JKU
========================================================

madmom-beats.json  SHA-256 $beatHash

Paper      Böck, Krebs, Widmer. "Joint Beat and Downbeat Tracking with Recurrent Neural Networks." ISMIR 2016.
Upstream   https://github.com/CPJKU/madmom_models, commit 7e3dc1b0cad499792767074d03c38b194b9b0a79,
           beats/2016/beats_lstm_1.pkl to beats_lstm_8.pkl (SHA-256 sums in madmom-beats-export-manifest.json)
Changed    The eight LSTM networks' weights laid out in one JSON file, with the filterbank of madmom's front end
           cut at 22,050 Hz, by tools/models/export-madmom-beats.py in TrayKey's source
           (madmom-beats-export-manifest.json here records the checks). The networks give madmom's own
           activations on the same audio to 1e-6.
Licence    Creative Commons Attribution-NonCommercial-ShareAlike 4.0 (madmom-LICENSE): not for commercial use.
"@
}
else {
    Write-Warning "madmom's beat networks are not in models/: this build's light has no beat."
    $missingModels += "madmom's beat networks (release models-madmom-beats-2016)"
}
# A tagged build is a release, and its notes promise all four: a local build or a pull request's may go without them.
if ($Tag -and $missingModels) {
    throw "$Tag cannot be built without $($missingModels -join ', and '): publish the models' release assets first (tools/models/README.md), then tag again."
}
[IO.File]::WriteAllText((Join-Path $models 'PROVENANCE.txt'), $provenance)

# The notices: ours, then ONNX Runtime's and the .NET runtime's own, verbatim from the packages restored for this build.
$packages = (& dotnet nuget locals global-packages --list) -replace '^global-packages:\s*', ''
$lock = Get-Content -Raw (Join-Path $root 'src\TrayKey.Tray\packages.lock.json') | ConvertFrom-Json
$ortVersion = $lock.dependencies.'net10.0-windows10.0.19041'.'Microsoft.ML.OnnxRuntime'.resolved
$runtimeVersion = (Get-Content -Raw (Join-Path $app 'TrayKey.runtimeconfig.json') | ConvertFrom-Json).runtimeOptions.includedFrameworks |
    Where-Object name -EQ 'Microsoft.NETCore.App' | Select-Object -ExpandProperty version
$ortNotices = Join-Path $packages "microsoft.ml.onnxruntime\$ortVersion\ThirdPartyNotices.txt"
$runtimeNotices = Join-Path $packages "microsoft.netcore.app.runtime.win-x64\$runtimeVersion\THIRD-PARTY-NOTICES.TXT"
foreach ($file in $ortNotices, $runtimeNotices) { if (-not (Test-Path $file)) { throw "Missing $file" } }
$rule = '=' * 79
$notices = (Get-Content -Raw (Join-Path $root 'THIRD-PARTY-NOTICES.txt')) +
    "`n$rule`nONNX Runtime $ortVersion - its own third-party notices, verbatim`n$rule`n`n" + (Get-Content -Raw $ortNotices) +
    "`n$rule`n.NET runtime $runtimeVersion - its own third-party notices, verbatim`n$rule`n`n" + (Get-Content -Raw $runtimeNotices)
[IO.File]::WriteAllText((Join-Path $app 'THIRD-PARTY-NOTICES.txt'), $notices)
Copy-Item (Join-Path $root 'LICENSE') (Join-Path $app 'LICENSE.txt')
Copy-Item (Join-Path $root 'LICENSE-EXCEPTION.txt') (Join-Path $app 'LICENSE-EXCEPTION.txt')
[IO.File]::WriteAllText((Join-Path $app 'README.txt'), (Get-Content -Raw (Join-Path $PSScriptRoot 'README.txt')).Replace('{VERSION}', $version))

# 5. The staged copy must work as it will be unpacked.
$log = Join-Path $staging 'self-test.txt'
$test = Start-Process (Join-Path $app 'TrayKey.exe') -ArgumentList '--self-test' -Wait -PassThru -NoNewWindow -RedirectStandardOutput $log
Get-Content $log | ForEach-Object { Write-Host "  $_" }
if ($test.ExitCode -ne 0) { throw "The staged app's self-test failed (exit $($test.ExitCode))." }

# The same test with the optional DLL beside the exe, as an install that ticked the box has it: it must load and still hold no socket. It is
# taken away again before the ZIP is made.
$withUpdates = Join-Path $app 'TrayKey.Updates.dll'
Copy-Item $updatesDll $withUpdates
try {
    $logUpdates = Join-Path $staging 'self-test-updates.txt'
    $test = Start-Process (Join-Path $app 'TrayKey.exe') -ArgumentList '--self-test' -Wait -PassThru -NoNewWindow -RedirectStandardOutput $logUpdates
    Get-Content $logUpdates | ForEach-Object { Write-Host "  $_" }
    if ($test.ExitCode -ne 0) { throw "The staged app's self-test failed with the update component beside it (exit $($test.ExitCode))." }
    if (-not (Select-String -Path $logUpdates -Pattern 'pass  update component: loaded' -Quiet)) { throw 'The self-test did not load the update component.' }
}
finally {
    Remove-Item $withUpdates -ErrorAction SilentlyContinue
}

# 6. The ZIP (one top folder, so any unzip tool keeps the app together), the installer, and the sums.
$zip = Join-Path $OutDir "$name-win-x64.zip"
Remove-Item $zip -ErrorAction SilentlyContinue
Compress-Archive -Path $app -DestinationPath $zip -CompressionLevel Optimal
$artefacts = @($zip)

# The source beside every download (GPLv3 section 6(d)): the tracked files of this commit, build scripts and installer script included.
# `git archive` takes the committed state, so a tracked change that is not committed would be in the build but not here.
if (git -C $root status --porcelain --untracked-files=no) {
    Write-Warning 'There are uncommitted changes to tracked files: the source ZIP is made from HEAD and will not match this build.'
}
$sourceZip = Join-Path $OutDir "$name-source.zip"
Remove-Item $sourceZip -ErrorAction SilentlyContinue
git -C $root archive --format=zip "--prefix=$name-source/" -o $sourceZip HEAD
if ($LASTEXITCODE -ne 0) { throw 'git archive failed.' }
$artefacts += $sourceZip

if (-not $SkipInstaller) {
    if (-not $Iscc) {
        $Iscc = @(
            (Join-Path $env:LOCALAPPDATA 'Programs\Inno Setup 7\ISCC.exe'),
            (Join-Path ${env:ProgramFiles} 'Inno Setup 7\ISCC.exe'),
            (Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 7\ISCC.exe')
        ) | Where-Object { Test-Path $_ } | Select-Object -First 1
    }
    if (-not $Iscc) { throw 'Inno Setup 7 (ISCC.exe) not found. Install it, pass -Iscc, or use -SkipInstaller.' }

    # What the installer puts in the folder, one path below it a line, so that the next install can delete exactly these files on an upgrade and
    # nothing else (installer/TrayKey.iss). It lists the optional component's files (the chord model) too, whether or not a given install
    # takes them, so an upgrade that leaves the component out removes the old copy; deleting a file that is not there does nothing.
    # The update checker's DLL is listed too, though it is not in the staged folder, so that an upgrade removes an earlier install's copy before the
    # ticked boxes put it back (an install without the box leaves none).
    # Kept out of the staged folder so the ZIP does not carry it; the installer adds it as TrayKey.files.
    $manifest = Join-Path $staging 'TrayKey.files'
    $listed = @(Get-ChildItem $app -Recurse -File | ForEach-Object { $_.FullName.Substring($app.Length).TrimStart('\') }) + 'TrayKey.files', 'TrayKey.Updates.dll'
    if ($listed | Where-Object { $_ -match '[^\x20-\x7E]' }) { throw 'A file name in the app folder is not ASCII; the installer reads its file list as ASCII.' }
    $listed | Sort-Object | Set-Content -Encoding ascii $manifest

    & $Iscc /Q "/DAppVersion=$version" "/DSourceDir=$app" "/DOutputDir=$OutDir" "/DManifest=$manifest" "/DUpdatesDll=$updatesDll" (Join-Path $root 'installer\TrayKey.iss')
    if ($LASTEXITCODE -ne 0) { throw 'Inno Setup failed.' }
    $artefacts += Join-Path $OutDir "$name-setup.exe"
}

$sums = $artefacts | ForEach-Object { '{0}  {1}' -f (Get-FileHash $_ -Algorithm SHA256).Hash.ToLowerInvariant(), (Split-Path $_ -Leaf) }
# LF, not the CRLF Set-Content writes: `sha256sum -c` reads a carriage return as part of the file name and fails on a correct download.
[IO.File]::WriteAllText((Join-Path $OutDir 'SHA256SUMS.txt'), ($sums -join "`n") + "`n")

$unpacked = (Get-ChildItem $app -Recurse -File | Measure-Object Length -Sum).Sum
Write-Host ''
Write-Host ('Unpacked: {0:N1} MB in {1} files' -f ($unpacked / 1MB), (Get-ChildItem $app -Recurse -File).Count)
foreach ($file in $artefacts) { Write-Host ('{0}  {1:N1} MB' -f (Split-Path $file -Leaf), ((Get-Item $file).Length / 1MB)) }
Write-Host "SHA256SUMS.txt written. Output: $OutDir" -ForegroundColor Green
