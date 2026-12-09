# SPDX-FileCopyrightText: 2026 TrayKey contributors
# SPDX-License-Identifier: GPL-3.0-or-later
# With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

# Fails if a package the app ships, or a model file the fetch script pins, is not named in THIRD-PARTY-NOTICES.txt.
#
#   pwsh tools/check-notices.ps1
#
# The shipped projects are the tray app and everything it references; their packages.lock.json files list every
# package that ends up beside TrayKey.exe, transitive ones included. A dependency that arrives through a version
# bump or a new reference, with no notice written for it, fails CI (guards.yml) until THIRD-PARTY-NOTICES.txt names it.
# The .NET runtime packs and the Windows SDK projection come from the SDK, not from a lock file; they are named in the
# notices by hand. A model file (models/fetch-models.ps1 pins each by SHA-256; a licence, a label list and a manifest are not models) is shipped in
# a release with its licence, so the notices need a section that names it as models\<file>.
$ErrorActionPreference = 'Stop'
$root = Resolve-Path (Join-Path $PSScriptRoot '..')
$notices = Get-Content -Raw (Join-Path $root 'THIRD-PARTY-NOTICES.txt')
$shipped = 'TrayKey.Tray', 'TrayKey.Core', 'TrayKey.Audio', 'TrayKey.KeyDetection', 'TrayKey.TempoDetection', 'TrayKey.ChordDetection', 'TrayKey.Updates'

$missing = [System.Collections.Generic.SortedSet[string]]::new()
$seen = [System.Collections.Generic.SortedSet[string]]::new()
foreach ($project in $shipped) {
    $lock = Join-Path $root "src/$project/packages.lock.json"
    $json = Get-Content -Raw $lock | ConvertFrom-Json
    foreach ($framework in $json.dependencies.PSObject.Properties) {
        foreach ($package in $framework.Value.PSObject.Properties) {
            if ($package.Value.type -eq 'Project') { continue }
            [void]$seen.Add($package.Name)
            if ($notices.IndexOf($package.Name, [StringComparison]::OrdinalIgnoreCase) -lt 0) {
                [void]$missing.Add("$($package.Name) $($package.Value.resolved) (in $project)")
            }
        }
    }
}

$fetchScript = Get-Content -Raw (Join-Path $root 'models/fetch-models.ps1')
$models = [regex]::Matches($fetchScript, "'(?<name>[^']+)'\s*=\s*'[0-9a-f]{64}'") |
    ForEach-Object { $_.Groups['name'].Value } |
    Where-Object { $_ -notmatch 'LICENSE|manifest|-keys\.json$' } |
    Sort-Object -Unique
$missingModels = @($models | Where-Object { $notices.IndexOf("models\$_", [StringComparison]::OrdinalIgnoreCase) -lt 0 })

if ($missing.Count -gt 0 -or $missingModels.Count -gt 0) {
    if ($missing.Count -gt 0) {
        Write-Host 'THIRD-PARTY-NOTICES.txt does not name these shipped packages:'
        $missing | ForEach-Object { Write-Host "  $_" }
    }
    if ($missingModels.Count -gt 0) {
        Write-Host 'THIRD-PARTY-NOTICES.txt has no section for these model files (models/fetch-models.ps1 pins them):'
        $missingModels | ForEach-Object { Write-Host "  models\$_" }
    }
    Write-Host 'Add each with its licence text, and update docs/LICENSES.md.'
    exit 1
}

"THIRD-PARTY-NOTICES.txt names all $($seen.Count) shipped packages ($($seen -join ', ')) and all $($models.Count) model files ($($models -join ', '))"
