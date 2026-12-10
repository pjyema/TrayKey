# SPDX-FileCopyrightText: 2026 TrayKey contributors
# SPDX-License-Identifier: GPL-3.0-or-later
# With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

<#
.SYNOPSIS
    Opens Windows Sandbox, a fresh Windows with nothing installed, with a release build's folder as C:\release, read-only.

.DESCRIPTION
    The machine that builds a release, and the runner that tests it, have the Visual C++ runtime and much else installed, so a file the app
    needs but does not carry fails only on a clean Windows (1.0.0 did not start there). In the Sandbox, run the installer and start TrayKey
    from the Start menu, then unpack the ZIP to a folder of its own and run TrayKey.exe there: the key must appear for both (play something,
    or run "TrayKey.exe --self-test" in a terminal). Closing the Sandbox throws everything in it away.

    Needs Windows Sandbox switched on once, as an administrator, then a restart:
        dism /online /enable-feature /featurename:Containers-DisposableClientVM /all

.EXAMPLE
    pwsh tools/release/test-in-sandbox.ps1
    pwsh tools/release/test-in-sandbox.ps1 -Folder artifacts/release
#>
[CmdletBinding()]
param(
    [string]$Folder
)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
if (-not $Folder) { $Folder = Join-Path $root 'artifacts\release' }
$Folder = (Resolve-Path $Folder).Path
if (-not (Get-ChildItem $Folder -Filter 'TrayKey-*' -File)) { throw "No TrayKey release files in ${Folder}: run tools/release/build-release.ps1 first." }

$sandbox = Join-Path $env:SystemRoot 'System32\WindowsSandbox.exe'
if (-not (Test-Path $sandbox)) { throw 'Windows Sandbox is not switched on (see this script''s help).' }

# The Sandbox reads only an absolute host path, so the configuration is written for this checkout each time. No network: the app needs none.
$config = @"
<Configuration>
  <Networking>Disable</Networking>
  <MappedFolders>
    <MappedFolder>
      <HostFolder>$([Security.SecurityElement]::Escape($Folder))</HostFolder>
      <SandboxFolder>C:\release</SandboxFolder>
      <ReadOnly>true</ReadOnly>
    </MappedFolder>
  </MappedFolders>
</Configuration>
"@
$wsb = Join-Path ([IO.Path]::GetTempPath()) 'traykey-clean-windows.wsb'
[IO.File]::WriteAllText($wsb, $config)
Write-Host "Opening Windows Sandbox with $Folder as C:\release"
Start-Process $wsb
