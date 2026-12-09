# SPDX-FileCopyrightText: 2026 TrayKey contributors
# SPDX-License-Identifier: GPL-3.0-or-later
# With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

# Proves TrayKey.ico holds the sizes Windows asks for, each a 32-bit PNG equal to its committed file in tools/icon/png.
#
#   pwsh tools/icon/check-icon.ps1 [-Icon <path>]
#
# Exits 1 with a line per fault, 0 with one summary line. It reads the bytes itself and loads no image library, so it also checks a file
# built elsewhere (the website serves the same .ico as its favicon: pass the website repository's dist/favicon.ico).
param(
    [string]$Icon = (Join-Path $PSScriptRoot '..\..\src\TrayKey.Tray\TrayKey.ico')
)
$ErrorActionPreference = 'Stop'

$expected = 16, 20, 24, 32, 40, 48, 64, 256
$faults = [System.Collections.Generic.List[string]]::new()
$pngSignature = [byte[]](0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A)

if (-not (Test-Path -LiteralPath $Icon)) {
    Write-Host "$Icon does not exist"
    exit 1
}
$bytes = [System.IO.File]::ReadAllBytes((Resolve-Path -LiteralPath $Icon).Path)
$name = Split-Path $Icon -Leaf

function BigEndian([byte[]]$data, [int]$at) {
    ([uint32]$data[$at] -shl 24) -bor ([uint32]$data[$at + 1] -shl 16) -bor ([uint32]$data[$at + 2] -shl 8) -bor [uint32]$data[$at + 3]
}

if ($bytes.Length -lt 6) {
    Write-Host "$name is too short to be an icon"
    exit 1
}
$reserved = [BitConverter]::ToUInt16($bytes, 0)
$type = [BitConverter]::ToUInt16($bytes, 2)
$count = [BitConverter]::ToUInt16($bytes, 4)
if ($reserved -ne 0) { $faults.Add("reserved field is $reserved, not 0") }
if ($type -ne 1) { $faults.Add("type is $type, not 1 (icon)") }
if ($count -ne $expected.Count) { $faults.Add("$count entries, not $($expected.Count)") }

$seen = [System.Collections.Generic.List[int]]::new()
for ($i = 0; $i -lt [Math]::Min($count, [int](($bytes.Length - 6) / 16)); $i++) {
    $at = 6 + 16 * $i
    $size = if ($bytes[$at] -eq 0) { 256 } else { [int]$bytes[$at] }
    $height = if ($bytes[$at + 1] -eq 0) { 256 } else { [int]$bytes[$at + 1] }
    $planes = [BitConverter]::ToUInt16($bytes, $at + 4)
    $bits = [BitConverter]::ToUInt16($bytes, $at + 6)
    $length = [BitConverter]::ToUInt32($bytes, $at + 8)
    $offset = [BitConverter]::ToUInt32($bytes, $at + 12)
    $label = "entry $i ($size px)"

    if ($seen.Contains($size)) { $faults.Add("${label}: the size appears twice") }
    $seen.Add($size)
    if ($size -notin $expected) { $faults.Add("${label}: not one of $($expected -join ', ')") }
    if ($height -ne $size) { $faults.Add("${label}: height is $height") }
    if ($planes -ne 1) { $faults.Add("${label}: planes is $planes, not 1") }
    if ($bits -ne 32) { $faults.Add("${label}: $bits bits per pixel, not 32") }

    if ($offset + $length -gt $bytes.Length -or $length -lt 26) {
        $faults.Add("${label}: its image lies outside the file")
        continue
    }
    $image = [byte[]]::new($length)
    [Array]::Copy($bytes, $offset, $image, 0, $length)

    $isPng = $true
    for ($b = 0; $b -lt 8; $b++) { if ($image[$b] -ne $pngSignature[$b]) { $isPng = $false } }
    if (-not $isPng) {
        $faults.Add("${label}: the image is not a PNG")
        continue
    }
    $pngWidth = BigEndian $image 16
    $pngHeight = BigEndian $image 20
    if ($pngWidth -ne $size -or $pngHeight -ne $size) { $faults.Add("${label}: the PNG is $pngWidth by $pngHeight px") }
    if ($image[25] -ne 6) { $faults.Add("${label}: PNG colour type is $($image[25]), not 6 (RGBA)") }

    $file = Join-Path $PSScriptRoot "png\logo-$size.png"
    if (-not (Test-Path -LiteralPath $file)) {
        $faults.Add("${label}: tools/icon/png/logo-$size.png is missing")
    }
    else {
        $committed = [System.IO.File]::ReadAllBytes((Resolve-Path -LiteralPath $file).Path)
        if ($committed.Length -ne $image.Length -or [Convert]::ToBase64String($committed) -ne [Convert]::ToBase64String($image)) {
            $faults.Add("${label}: not equal to tools/icon/png/logo-$size.png")
        }
    }
}
foreach ($size in $expected) { if ($size -notin $seen) { $faults.Add("no $size px image") } }

if ($faults.Count -gt 0) {
    foreach ($fault in $faults) { Write-Host "${name}: $fault" }
    exit 1
}
Write-Host "${name}: $($expected.Count) images ($($expected -join ', ')), 32-bit PNG, equal to tools/icon/png"
exit 0
