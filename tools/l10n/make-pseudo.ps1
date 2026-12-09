# SPDX-FileCopyrightText: 2026 TrayKey contributors
# SPDX-License-Identifier: GPL-3.0-or-later
# With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

<#
.SYNOPSIS
    Makes the pseudo-locale (qps-ploc) from the English strings, so a word that was never moved to the resources, and a label that
    cannot grow, show at a glance.

.DESCRIPTION
    Reads src/TrayKey.Tray/Resources/Strings.resx and writes Strings.qps-ploc.resx beside it: every letter accented, the text
    padded by about a third with dots (German and Spanish run 30 % or more longer than English) and bracketed, so a cut-off end shows
    as a missing bracket. A placeholder such as {0} or {1:F1} is kept whole, so the string still formats. The output is a pure function
    of the English file: never edit it by hand, rerun this after any change to Strings.resx.

    -Check writes nothing and fails (exit 1) when the committed file is not what would be written; the tests run it.
#>
[CmdletBinding()]
param([switch]$Check)

$ErrorActionPreference = 'Stop'
$resources = Join-Path $PSScriptRoot '..\..\src\TrayKey.Tray\Resources'
$source = Join-Path $resources 'Strings.resx'
$target = Join-Path $resources 'Strings.qps-ploc.resx'

# Code points rather than characters, so this file stays ASCII whatever encoding a shell reads it in.
$lower = 'E5 0180 E7 F0 E9 0192 011D 0125 EE 0135 0137 013C 1E41 F1 F6 FE 01EB 0155 0161 0163 FB 1E7D 0175 1E8B FD 017E'.Split(' ')
$upper = 'C5 0181 C7 D0 C9 0191 011C 0124 CE 0134 0136 013B 1E40 D1 D6 DE 01EA 0154 0160 0162 DB 1E7C 0174 1E8A DD 017D'.Split(' ')
$map = @{}
for ($i = 0; $i -lt 26; $i++) {
    $map[[char](97 + $i)] = [char][Convert]::ToInt32($lower[$i], 16)
    $map[[char](65 + $i)] = [char][Convert]::ToInt32($upper[$i], 16)
}
$padding = [char]0x00B7

function ConvertTo-Pseudo([string]$text) {
    $accented = foreach ($piece in [regex]::Split($text, '(\{[^}]*\})')) {
        if ($piece -match '^\{[^}]*\}$') { $piece }
        else { -join ($piece.ToCharArray() | ForEach-Object { if ($map.ContainsKey($_)) { $map[$_] } else { $_ } }) }
    }
    $pad = [string]$padding * [math]::Ceiling($text.Length * 0.35)
    '[' + (-join $accented) + ' ' + $pad + ']'
}

[xml]$english = Get-Content -LiteralPath $source -Raw -Encoding utf8
$lines = [System.Collections.Generic.List[string]]::new()
$lines.Add('<?xml version="1.0" encoding="utf-8"?>')
$lines.Add('<!-- Made by tools/l10n/make-pseudo.ps1 from Strings.resx. Never edit it by hand: rerun the script. -->')
$lines.Add('<root>')
$lines.Add('  <resheader name="resmimetype"><value>text/microsoft-resx</value></resheader>')
$lines.Add('  <resheader name="version"><value>2.0</value></resheader>')
$lines.Add('  <resheader name="reader"><value>System.Resources.ResXResourceReader, System.Windows.Forms, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089</value></resheader>')
$lines.Add('  <resheader name="writer"><value>System.Resources.ResXResourceWriter, System.Windows.Forms, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089</value></resheader>')
foreach ($entry in $english.root.data) {
    $value = [System.Security.SecurityElement]::Escape((ConvertTo-Pseudo $entry.value))
    $lines.Add("  <data name=""$($entry.name)"" xml:space=""preserve""><value>$value</value></data>")
}
$lines.Add('</root>')
$text = ($lines -join "`n") + "`n"

if ($Check) {
    $current = if (Test-Path -LiteralPath $target) { [System.IO.File]::ReadAllText($target) } else { '' }
    if ($current -ne $text) {
        Write-Error 'Strings.qps-ploc.resx is not what Strings.resx makes. Run tools/l10n/make-pseudo.ps1 and commit the result.'
        exit 1
    }
    Write-Host 'Strings.qps-ploc.resx is current.'
    exit 0
}

[System.IO.File]::WriteAllText($target, $text, [System.Text.UTF8Encoding]::new($false))
Write-Host "Wrote $target ($($english.root.data.Count) strings)."
