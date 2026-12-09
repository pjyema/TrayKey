#!/usr/bin/env pwsh
# SPDX-FileCopyrightText: 2026 TrayKey contributors
# SPDX-License-Identifier: GPL-3.0-or-later
# With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

<#
.SYNOPSIS
    Fails if git tracks anything this repository must never contain: model weights or audio.

.DESCRIPTION
    .gitignore keeps these out by default, but `git add -f` gets past it, and so does a file in a folder nobody
    thought to ignore. This is the check that does not depend on anyone remembering. CI runs it on every push and
    pull request (.github/workflows/guards.yml); run it yourself before opening a PR.

    It reads the git index, so it also catches a file that is staged but not yet committed.

    Four rules, from CLAUDE.md's hard constraints:
      1. Under models/ only the allowlisted files may be tracked. Weights reach users inside release ZIPs with their
         licence files, never through git (docs/LICENSES.md).
      2. No model weights anywhere (.onnx, .pt, .pth, .ckpt, .safetensors).
      3. No audio anywhere, and nothing under "Song examples/" (a personal labelled library). Test fixtures are
         synthesised at run time, so no audio file has a reason to be here.

      4. No file at the repository root named PLAN.md, PLAN_*.md, PROMPT_*.md or CHANGELOG.md, and nothing under
         local-notes/ or docs/history/: the plan, the maintainer's changelog and the dated record are kept locally,
         ignored by .gitignore and never committed.

    Exit code 0 when clean, 1 with the offending paths when not.
#>

[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'

$AllowedInModels = @(
    'models/.gitignore'
    'models/README.md'
    'models/fetch-models.ps1'
)
$WeightExtensions = @('.onnx', '.pt', '.pth', '.ckpt', '.safetensors')
$AudioExtensions  = @('.wav', '.flac', '.mp3', '.m4a', '.ogg', '.opus', '.aac', '.wma', '.aif', '.aiff')

Push-Location $PSScriptRoot
try {
    $root = git rev-parse --show-toplevel
    if ($LASTEXITCODE -ne 0) { throw 'Not inside a git repository.' }
    Set-Location $root

    # core.quotepath=off keeps non-ASCII file names readable instead of octal-escaped.
    $tracked = @(git -c core.quotepath=off ls-files)
    if ($LASTEXITCODE -ne 0) { throw 'git ls-files failed.' }
}
finally {
    Pop-Location
}

$problems = [System.Collections.Generic.List[string]]::new()

foreach ($path in $tracked) {
    $extension = [System.IO.Path]::GetExtension($path).ToLowerInvariant()

    if ($path.StartsWith('models/', [StringComparison]::OrdinalIgnoreCase) -and
        $path -notin $AllowedInModels) {
        $problems.Add("$path  (models/ may only track: $($AllowedInModels -join ', '))")
    }
    elseif ($extension -in $WeightExtensions) {
        $problems.Add("$path  (model weights are never committed)")
    }
    elseif ($extension -in $AudioExtensions) {
        $problems.Add("$path  (audio is never committed)")
    }
    elseif ($path.StartsWith('Song examples/', [StringComparison]::OrdinalIgnoreCase)) {
        $problems.Add("$path  (the labelled library is never committed)")
    }
    elseif ($path -match '^((PLAN|PROMPT)_[^/]*|PLAN|CHANGELOG)\.md$' -or $path -match '^(local-notes|docs/history)/') {
        $problems.Add("$path  (working notes at the root are never committed)")
    }
}

if ($problems.Count -gt 0) {
    Write-Host "Tracked files that must not be in this repository:" -ForegroundColor Red
    $problems | ForEach-Object { Write-Host "  $_" }
    Write-Host ''
    Write-Host 'Untrack them with:  git rm --cached <path>' -ForegroundColor Yellow
    Write-Host 'If they are already in history, rewrite it before the repository goes public.' -ForegroundColor Yellow
    exit 1
}

Write-Host "ok  $($tracked.Count) tracked files: no model weights, no audio."
