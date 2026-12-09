# SPDX-FileCopyrightText: 2026 TrayKey contributors
# SPDX-License-Identifier: GPL-3.0-or-later
# With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

# Packs the logo's PNGs (tools/icon/png/logo-<size>.png) into the multi-size .ico the exe, the installer and the windows use.
#
#   pwsh tools/icon/make-icon.ps1
#
# It packs and does not draw: GDI+ cannot read SVG, and redrawing the logo here would leave two drawings to keep equal. The SVGs are the
# source, node tools/icon/render-pngs.mjs turns them into the PNGs, and the output of both is committed, so a build needs neither Node nor
# this script. Each PNG is checked before it goes in (a 32-bit image of the size its name says) so a wrong file fails here, not on a user's
# screen. check-icon.ps1 then proves the .ico and the PNGs agree.
param(
    [string]$Icon = (Join-Path $PSScriptRoot '..\..\src\TrayKey.Tray\TrayKey.ico')
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

# Microsoft's Windows 11 table: title bars, menus and the tray at 16, 20, 24, 32, 40, 48 and 64 px for 100 to 400 %, and 256 for large views.
$sizes = 16, 20, 24, 32, 40, 48, 64, 256
$pngDir = Join-Path $PSScriptRoot 'png'

$images = foreach ($size in $sizes) {
    $path = Join-Path $pngDir "logo-$size.png"
    if (-not (Test-Path -LiteralPath $path)) { throw "$path is missing: run node tools/icon/render-pngs.mjs first" }
    $bytes = [System.IO.File]::ReadAllBytes((Resolve-Path -LiteralPath $path).Path)
    $stream = [System.IO.MemoryStream]::new($bytes)
    try {
        $bitmap = [System.Drawing.Bitmap]::new($stream)
        try {
            if ($bitmap.Width -ne $size -or $bitmap.Height -ne $size) {
                throw "$path is $($bitmap.Width) by $($bitmap.Height) px, not $size by $size"
            }
            if ($bitmap.PixelFormat -ne [System.Drawing.Imaging.PixelFormat]::Format32bppArgb) {
                throw "$path is $($bitmap.PixelFormat), not 32-bit with transparency (Format32bppArgb)"
            }
        }
        finally { $bitmap.Dispose() }
    }
    finally { $stream.Dispose() }
    , $bytes
}

# An .ico of PNG images (Windows Vista and later read them at every size); a size of 256 is stored as 0 in the one-byte fields.
$out = [System.IO.MemoryStream]::new()
$w = [System.IO.BinaryWriter]::new($out)
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $dim = if ($sizes[$i] -ge 256) { 0 } else { $sizes[$i] }
    $w.Write([byte]$dim); $w.Write([byte]$dim); $w.Write([byte]0); $w.Write([byte]0)
    $w.Write([uint16]1); $w.Write([uint16]32); $w.Write([uint32]$images[$i].Length); $w.Write([uint32]$offset)
    $offset += $images[$i].Length
}
foreach ($image in $images) { $w.Write([byte[]]$image) }
$w.Flush()

New-Item -ItemType Directory -Force (Split-Path $Icon) | Out-Null
[System.IO.File]::WriteAllBytes((Resolve-Path -LiteralPath (Split-Path $Icon)).Path + '\' + (Split-Path $Icon -Leaf), $out.ToArray())
"wrote $Icon ($($out.Length) bytes)"
