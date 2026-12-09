# SPDX-FileCopyrightText: 2026 TrayKey contributors
# SPDX-License-Identifier: GPL-3.0-or-later
# With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

# Fails if a relative link or image in a tracked Markdown file points at nothing: a file that is not there, or a heading that is not in the file it names.
#
#   pwsh tools/check-links.ps1            # every tracked *.md; exit 1 if anything is broken
#   pwsh tools/check-links.ps1 -Path README.md,docs   # only those files or folders
#
# What it reads: inline links and images, `[text](target)` and `![alt](target)`, and the `src` and `href` of an HTML `<img>` or `<a>` (the README
# uses them to size its pictures). It skips what is not in the repository: addresses with a scheme (https:, mailto:), a target that leaves the
# repository's root (GitHub-relative links such as `../../security/advisories/new`), and anything inside a code fence or between backticks.
# An anchor (`file.md#heading`, or `#heading` in the same file) is checked against the headings of a Markdown file, spelled the way GitHub makes them.
[CmdletBinding()]
param(
    [string[]]$Path
)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
Push-Location $root
try {
    $files = @(git ls-files '*.md')
    if ($Path) {
        $wanted = @($Path | ForEach-Object { ($_ -replace '\\', '/').TrimEnd('/') })
        $files = @($files | Where-Object { $f = $_; $wanted | Where-Object { $f -eq $_ -or $f.StartsWith("$_/") } })
    }

    # GitHub's heading anchors: lower case, anything but letters, digits, spaces and hyphens removed, spaces to hyphens, repeats numbered.
    function Get-Anchors([string]$file) {
        $anchors = [System.Collections.Generic.HashSet[string]]::new()
        $seen = @{}
        $inFence = $false
        foreach ($line in [IO.File]::ReadAllLines((Join-Path $root $file))) {
            if ($line -match '^\s*(```|~~~)') { $inFence = -not $inFence; continue }
            if ($inFence) { continue }
            if ($line -match '^\s{0,3}#{1,6}\s+(.*?)\s*#*\s*$') {
                $text = $Matches[1] -replace '`', '' -replace '\[([^\]]*)\]\([^)]*\)', '$1' -replace '<[^>]+>', ''
                $slug = ($text.ToLowerInvariant() -replace '[^\p{L}\p{N}\s_-]', '') -replace '\s', '-'
                $n = if ($seen.ContainsKey($slug)) { $seen[$slug] + 1 } else { 0 }
                $seen[$slug] = $n
                [void]$anchors.Add($(if ($n -eq 0) { $slug } else { "$slug-$n" }))
            }
        }

        , $anchors
    }

    $anchorCache = @{}
    $problems = [System.Collections.Generic.List[string]]::new()
    $checked = 0

    foreach ($file in $files) {
        $folder = Split-Path $file -Parent
        $inFence = $false
        $lineNumber = 0
        foreach ($line in [IO.File]::ReadAllLines((Join-Path $root $file))) {
            $lineNumber++
            if ($line -match '^\s*(```|~~~)') { $inFence = -not $inFence; continue }
            if ($inFence) { continue }
            $text = $line -replace '`[^`]*`', ''
            $targets = @()
            $targets += [regex]::Matches($text, '!?\[[^\]]*\]\(\s*<?([^)\s>]+)>?(?:\s+"[^"]*")?\s*\)') | ForEach-Object { $_.Groups[1].Value }
            $targets += [regex]::Matches($text, '<(?:img|a)\b[^>]*?\b(?:src|href)\s*=\s*"([^"]+)"') | ForEach-Object { $_.Groups[1].Value }
            foreach ($target in $targets) {
                if ($target -match '^[A-Za-z][A-Za-z0-9+.-]*:') { continue }       # https:, mailto:
                $checked++
                $fragment = $null
                $pathPart = $target
                if ($target.Contains('#')) { $pathPart, $fragment = $target.Split('#', 2) }
                $pathPart = ($pathPart -split '\?')[0]
                if ($pathPart -eq '') {
                    $resolved = $file
                }
                else {
                    $combined = if ($pathPart.StartsWith('/')) { $pathPart.TrimStart('/') } elseif ($folder) { "$folder/$pathPart" } else { $pathPart }
                    $parts = [System.Collections.Generic.List[string]]::new()
                    $leaves = $false
                    foreach ($part in ($combined -replace '\\', '/').Split('/')) {
                        if ($part -eq '' -or $part -eq '.') { continue }
                        if ($part -eq '..') {
                            if ($parts.Count -eq 0) { $leaves = $true; break }
                            $parts.RemoveAt($parts.Count - 1)
                        }
                        else { $parts.Add([Uri]::UnescapeDataString($part)) }
                    }

                    if ($leaves) { continue }          # outside the repository: GitHub's own addresses
                    $resolved = $parts -join '/'
                    if (-not (Test-Path -LiteralPath (Join-Path $root $resolved))) {
                        $problems.Add("${file}:${lineNumber}: $target -> $resolved does not exist")
                        continue
                    }
                }

                if ($fragment -and $resolved -like '*.md' -and (Test-Path -LiteralPath (Join-Path $root $resolved) -PathType Leaf)) {
                    if (-not $anchorCache.ContainsKey($resolved)) { $anchorCache[$resolved] = Get-Anchors $resolved }
                    $wantedAnchor = [Uri]::UnescapeDataString($fragment).ToLowerInvariant()
                    if (-not $anchorCache[$resolved].Contains($wantedAnchor)) {
                        $problems.Add("${file}:${lineNumber}: $target -> no heading '#$fragment' in $resolved")
                    }
                }
            }
        }
    }

    if ($problems.Count -gt 0) {
        $problems | ForEach-Object { Write-Host $_ }
        Write-Host "$($problems.Count) broken link(s) in $($files.Count) Markdown file(s)."
        exit 1
    }

    Write-Host "links: $checked relative link(s) in $($files.Count) Markdown file(s) resolve."
}
finally {
    Pop-Location
}
