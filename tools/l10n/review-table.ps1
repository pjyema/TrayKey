# SPDX-FileCopyrightText: 2026 TrayKey contributors
# SPDX-License-Identifier: GPL-3.0-or-later
# With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

<#
.SYNOPSIS
    Prints a language's strings beside the English as a Markdown table, for the person who reads them to check.

.DESCRIPTION
    One row per entry of src/TrayKey.Tray/Resources/Strings.resx: its name, the English, the other language, and (with -WithComments) the
    first sentence of the comment that says where it shows. Run it for the language's file (Strings.<tag>.resx beside the English) and put
    the output in the pull request that adds or changes it. The key names are not here: they are Core's table (KeyNames.Name), pinned by
    KeyNameLanguageTests, and are read there.

.EXAMPLE
    pwsh tools/l10n/review-table.ps1 -Language es -WithComments > review-es.md
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Language,
    [switch]$WithComments
)

$ErrorActionPreference = 'Stop'
[Console]::OutputEncoding = [System.Text.UTF8Encoding]::new($false)      # the text has accents, the ellipsis and the middle dot: redirected, it must stay UTF-8
$resources = Join-Path $PSScriptRoot '..\..\src\TrayKey.Tray\Resources'
[xml]$english = Get-Content -LiteralPath (Join-Path $resources 'Strings.resx') -Raw -Encoding utf8
[xml]$other = Get-Content -LiteralPath (Join-Path $resources "Strings.$Language.resx") -Raw -Encoding utf8

$translated = @{}
foreach ($entry in $other.root.data) { $translated[$entry.name] = $entry.value }

function Format-Cell([string]$text) { ($text -replace '\|', '\|' -replace "`r?`n", '<br>').Trim() }

if ($WithComments) {
    '| Entry | English | ' + $Language + ' | Where it shows |'
    '|---|---|---|---|'
} else {
    '| Entry | English | ' + $Language + ' |'
    '|---|---|---|'
}

foreach ($entry in $english.root.data) {
    $name = $entry.name
    $value = if ($translated.ContainsKey($name)) { $translated[$name] } else { '**MISSING**' }
    $row = '| `' + $name + '` | ' + (Format-Cell $entry.value) + ' | ' + (Format-Cell $value) + ' |'
    if ($WithComments) {
        $where = ([string]$entry.comment -split '(?<=\.)\s', 2)[0]
        $row += ' ' + (Format-Cell $where) + ' |'
    }
    $row
}
