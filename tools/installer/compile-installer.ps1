# SPDX-FileCopyrightText: 2026 TrayKey contributors
# SPDX-License-Identifier: GPL-3.0-or-later
# With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

<#
.SYNOPSIS
    Compiles installer/TrayKey.iss on its own, fast, from the staged release folder.

.DESCRIPTION
    A typo in the script's [Code] section otherwise shows only at the end of a release build. This compiles the installer
    against the folder tools/release/build-release.ps1 -SkipInstaller leaves in artifacts/release/staging, without
    compression unless -Compress is given, into TestResults/installer/build (never the release folder), so it takes seconds.

    The staged folder is named for the version in Directory.Build.props. -Version only labels the installer (the
    /DAppVersion the script receives), so a prerelease label can be tried without rebuilding the app.

.EXAMPLE
    pwsh tools/release/build-release.ps1 -SkipInstaller
    pwsh tools/installer/compile-installer.ps1
    pwsh tools/installer/compile-installer.ps1 -Define WizardMode=dark -Version 1.0.0-beta.13
#>
[CmdletBinding()]
param(
    # name or name=value, passed to the compiler as /Dname=value; repeatable
    [string[]]$Define = @(),
    [string]$Version,
    [switch]$Compress,
    # Another script to compile (it must sit in installer/ so that its relative paths resolve), for example an older release's.
    [string]$Script,
    [string]$Iscc
)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path

$built = ([xml](Get-Content -Raw (Join-Path $root 'Directory.Build.props'))).Project.PropertyGroup.Version |
    Where-Object { $_ } | Select-Object -First 1
if (-not $built) { throw 'No <Version> in Directory.Build.props.' }
if (-not $Version) { $Version = $built }

$app = Join-Path $root "artifacts\release\staging\TrayKey-$built"
if (-not (Test-Path (Join-Path $app 'TrayKey.exe'))) {
    throw "The staged app is missing ($app): run 'pwsh tools/release/build-release.ps1 -SkipInstaller' first."
}

# The optional update checker, staged by build-release.ps1 beside (not inside) the app folder.
$updatesDll = Join-Path $root 'artifacts\release\staging\optional\TrayKey.Updates.dll'
if (-not (Test-Path $updatesDll)) {
    throw "The update checker is missing ($updatesDll): run 'pwsh tools/release/build-release.ps1 -SkipInstaller' first."
}

if (-not $Iscc) {
    $Iscc = @(
        (Join-Path $env:LOCALAPPDATA 'Programs\Inno Setup 7\ISCC.exe'),
        (Join-Path ${env:ProgramFiles} 'Inno Setup 7\ISCC.exe'),
        (Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 7\ISCC.exe')
    ) | Where-Object { $_ -and (Test-Path $_) } | Select-Object -First 1
}
if (-not $Iscc) { throw 'Inno Setup 7 (ISCC.exe) not found. Install it or pass -Iscc.' }

$out = Join-Path $root 'TestResults\installer\build'
New-Item -ItemType Directory -Force $out | Out-Null

# The same list build-release.ps1 writes (one path below the folder a line, ASCII), kept beside the output so the staged folder stays as the
# release build left it.
$manifest = Join-Path $out 'TrayKey.files'
$listed = @(Get-ChildItem $app -Recurse -File | ForEach-Object { $_.FullName.Substring($app.Length).TrimStart('\') }) + 'TrayKey.files', 'TrayKey.Updates.dll'
if ($listed | Where-Object { $_ -match '[^\x20-\x7E]' }) {
    throw 'A file name in the app folder is not ASCII; the installer reads its file list as ASCII.'
}
$listed | Sort-Object | Set-Content -Encoding ascii $manifest

$arguments = @('/Q', "/DAppVersion=$Version", "/DSourceDir=$app", "/DOutputDir=$out", "/DManifest=$manifest", "/DUpdatesDll=$updatesDll")
foreach ($d in $Define) { $arguments += "/D$d" }
if (-not $Compress) { $arguments += '-nc' }
$arguments += if ($Script) { (Resolve-Path -LiteralPath $Script).Path } else { Join-Path $root 'installer\TrayKey.iss' }

& $Iscc @arguments
if ($LASTEXITCODE -ne 0) { throw "Inno Setup failed (exit $LASTEXITCODE)." }

$setup = Join-Path $out "TrayKey-$Version-setup.exe"
if (-not (Test-Path $setup)) { throw "The compiler reported success but $setup is not there." }
Write-Host ('{0}  {1:N1} MB' -f $setup, ((Get-Item $setup).Length / 1MB)) -ForegroundColor Green
