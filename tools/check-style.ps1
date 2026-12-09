# SPDX-FileCopyrightText: 2026 TrayKey contributors
# SPDX-License-Identifier: GPL-3.0-or-later
# With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

# Fails if the text of the repository carries what it keeps out: a line of C# over 150 characters, a C# file over 800 lines, a C# file in src that
# declares more than one type (one type per file, as docs/CODE_STYLE.md says), a colour made with
# Color.FromArgb( in the tray outside Styling/, the tile's light (Animation/TileLight.cs) and the developer Tools/ (every other colour is a token of
# the palette), or a reference to the plan the code was built from, to a machine or to a person's account (the patterns below).
#
#   pwsh tools/check-style.ps1                          # every tracked file in scope; exit 1 if anything is found
#   pwsh tools/check-style.ps1 -Report                  # the same, but exit 0: for a workflow that only reports
#   pwsh tools/check-style.ps1 -Path src/TrayKey.Core,src/TrayKey.Evaluation   # only those folders
#   pwsh tools/check-style.ps1 -Stats                   # how much of src is comment, and how many lines are too long
#
# In scope: src/**, tests/**, installer/**, .github/**, tools/**/*.ps1, every *.props and *.csproj, every CLAUDE.md. This file names the
# patterns, so it is not checked.
[CmdletBinding()]
param(
    [switch]$Report,
    [switch]$Stats,
    [string[]]$Path
)

$ErrorActionPreference = 'Stop'
$root = Resolve-Path (Join-Path $PSScriptRoot '..')
Push-Location $root
try {
    $maxLine = 150
    $maxFile = 800
    $textExtensions = '.cs', '.csproj', '.props', '.targets', '.md', '.ps1', '.iss', '.yml', '.yaml', '.json', '.resx', '.txt', '.globalconfig', '.editorconfig', '.xml', '.config'

    # Case-sensitive.
    $patterns = [ordered]@{
        'PLAN-'          = 'PLAN-\d'
        'ROADMAP'        = 'ROADMAP'
        'docs/PLAN'      = 'docs/PLAN'
        'Phase <letter>' = '\bPhase [A-Z]\b'
        'Part <letter>'  = '\bPart [A-Z]\b'
        '(gate <code>'   = '\(gate [A-Z]\d'
        'PR <number>'    = '\bPR \d+\b'
        'the owner'      = '[Tt]he owner'
        'C:\Users\'      = 'C:\\Users\\'
    }
    # Words that must stay out of the code but are private themselves (a login, a machine's name): one per line in the ignored
    # local-notes folder, so this public file does not have to name them.
    $privateWords = Join-Path $root 'local-notes/private-words.txt'
    if (Test-Path -LiteralPath $privateWords) {
        foreach ($word in @(Get-Content -LiteralPath $privateWords) | Where-Object { $_.Trim() }) {
            $patterns["private word $($patterns.Count)"] = [regex]::Escape($word.Trim())
        }
    }
    # A type declared at the left margin (file-scoped namespaces put every top-level type there); a nested one is indented.
    $typeDeclaration = [regex]::new('^(?:(?:public|internal|file) )?(?:(?:sealed|static|abstract|readonly|partial|unsafe|ref) )*' +
        '(?:record struct|record class|record|class|struct|enum|interface) (\w+)')
    $names = @($patterns.Keys)
    $combined = [regex]::new(($names | ForEach-Object { "(?<g$([array]::IndexOf($names, $_))>$($patterns[$_]))" }) -join '|')

    function Test-InScope([string]$file) {
        $f = $file -replace '\\', '/'
        if ($f -eq 'tools/check-style.ps1') { return $false }
        if ($f -like '*/bin/*' -or $f -like '*/obj/*' -or $f -like '*/packages.lock.json' -or $f -like '*/TestResults/*') { return $false }
        if ($textExtensions -notcontains [System.IO.Path]::GetExtension($f).ToLowerInvariant() -and [System.IO.Path]::GetFileName($f) -ne '.editorconfig') { return $false }
        if ($f -like 'src/*' -or $f -like 'tests/*' -or $f -like 'installer/*' -or $f -like '.github/*') { return $true }
        if ($f -like 'tools/*.ps1') { return $true }
        $name = [System.IO.Path]::GetFileName($f)
        return $name -eq 'CLAUDE.md' -or $name -like '*.props' -or $name -like '*.csproj'
    }

    $folders = @($Path | ForEach-Object { $_ -split ',' } | Where-Object { $_ } | ForEach-Object { ($_ -replace '\\', '/').TrimEnd('/') + '/' })
    $files = @(git ls-files | Where-Object { Test-InScope $_ })
    if ($Path) {
        $files = @($files | Where-Object { $f = $_; $folders | Where-Object { $f.StartsWith($_, [StringComparison]::Ordinal) } })
    }

    $findings = [System.Collections.Generic.List[string]]::new()
    $commentLines = 0
    $totalLines = 0
    $longLines = 0
    $perProject = @{}

    foreach ($file in $files) {
        $lines = [System.IO.File]::ReadAllLines((Join-Path $root $file))
        $isCs = $file.EndsWith('.cs', [StringComparison]::Ordinal)
        $inSrc = $isCs -and $file.StartsWith('src/', [StringComparison]::Ordinal)
        $mustUseTokens = $isCs -and $file.StartsWith('src/TrayKey.Tray/', [StringComparison]::Ordinal) -and
            -not ($file.StartsWith('src/TrayKey.Tray/Styling/', [StringComparison]::Ordinal) -or
                $file.StartsWith('src/TrayKey.Tray/Tools/', [StringComparison]::Ordinal) -or
                $file -eq 'src/TrayKey.Tray/Animation/TileLight.cs')

        if ($isCs -and $lines.Length -gt $maxFile) {
            $findings.Add("${file}: $($lines.Length) lines (at most $maxFile)")
        }

        $comments = 0
        $declaredTypes = [System.Collections.Generic.SortedSet[string]]::new()
        for ($i = 0; $i -lt $lines.Length; $i++) {
            $line = $lines[$i]
            if ($inSrc -and $line.Length -gt 0 -and -not [char]::IsWhiteSpace($line[0])) {
                $declared = $typeDeclaration.Match($line)
                if ($declared.Success) { [void]$declaredTypes.Add($declared.Groups[1].Value) }
            }

            if ($isCs -and $line.Length -gt $maxLine) {
                $findings.Add("${file}:$($i + 1): $($line.Length) characters (at most $maxLine)")
                if ($inSrc) { $longLines++ }
            }

            if ($inSrc -and $line.TrimStart().StartsWith('//', [StringComparison]::Ordinal)) { $comments++ }

            if ($mustUseTokens -and $line.Contains('Color.FromArgb(') -and -not $line.TrimStart().StartsWith('//', [StringComparison]::Ordinal)) {
                $findings.Add("${file}:$($i + 1): a colour made here: use the palette's tokens (Styling/ThemePalette) or ColourMath, which are made in Styling/")
            }

            $match = $combined.Match($line)
            if ($match.Success) {
                for ($g = 0; $g -lt $names.Count; $g++) {
                    if ($match.Groups["g$g"].Success) {
                        $findings.Add("${file}:$($i + 1): '$($names[$g])': $($line.Trim())")
                        break
                    }
                }
            }
        }

        if ($declaredTypes.Count -gt 1) {
            $findings.Add("${file}: declares $($declaredTypes.Count) types ($($declaredTypes -join ', ')): one type per file")
        }

        if ($inSrc) {
            $totalLines += $lines.Length
            $commentLines += $comments
            $project = $file.Split('/')[1]
            if (-not $perProject.ContainsKey($project)) { $perProject[$project] = @(0, 0) }
            $perProject[$project][0] += $lines.Length
            $perProject[$project][1] += $comments
        }
    }

    # Every first-party script and workflow starts with the SPDX licence header (the C# one is enforced by the build, IDE0073).
    if (-not $Path) {
        $scripts = @(git ls-files | Where-Object { $_ -match '\.(ps1|py|iss|ya?ml)$' })
        foreach ($script in $scripts) {
            $head = @(Get-Content -LiteralPath (Join-Path $root $script) -TotalCount 5)
            if (-not ($head | Where-Object { $_ -like '*SPDX-License-Identifier:*' })) {
                $findings.Add("${script}: no SPDX-License-Identifier in its first 5 lines (the licence header, see CONTRIBUTING.md)")
            }
        }
    }

    if ($Stats) {
        "{0,-28} {1,8} {2,9} {3,7}" -f 'src project', 'lines', 'comments', 'share'
        foreach ($project in ($perProject.Keys | Sort-Object)) {
            $lineCount, $commentCount = $perProject[$project]
            "{0,-28} {1,8} {2,9} {3,6:N1}%" -f $project, $lineCount, $commentCount, (100.0 * $commentCount / [Math]::Max(1, $lineCount))
        }
        "{0,-28} {1,8} {2,9} {3,6:N1}%" -f 'src', $totalLines, $commentLines, (100.0 * $commentLines / [Math]::Max(1, $totalLines))
        "lines over $maxLine characters in src: $longLines; findings in all: $($findings.Count)"
    }

    foreach ($finding in $findings) { Write-Host $finding }
    if ($findings.Count -gt 0) {
        $where = if ($Path) { " under $($Path -join ', ')" } else { '' }
        Write-Host "$($findings.Count) finding(s)$where. The rules are in tools/check-style.ps1."
        if (-not $Report) { exit 1 }
    }
    elseif (-not $Stats) {
        "style: $($files.Count) files checked, nothing found."
    }
}
finally {
    Pop-Location
}
