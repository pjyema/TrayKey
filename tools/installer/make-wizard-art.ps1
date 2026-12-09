# SPDX-FileCopyrightText: 2026 TrayKey contributors
# SPDX-License-Identifier: GPL-3.0-or-later
# With the additional permissions in LICENSE-EXCEPTION.txt (GPL 3, section 7).

# Draws the installer's pictures: the large one on the welcome and finished pages (the logo, an A minor key tile and
# twelve note bars, on the app's own ground) in a light and a dark set, and the small one at the top right of the inner pages
# (the logo alone). Each size is made at its own size, never scaled from another, so the edges stay crisp at every display scale.
#
#   pwsh tools/installer/make-wizard-art.ps1
#
# The output is committed in installer/art; run this again only to change the design. The logo is an SVG that GDI+ cannot read, so
# tools/icon/render-pngs.mjs renders it at each size needed (it needs Node and the installed packages of the website's repository, the checkout beside this one, as that script says);
# the rest is drawn by Windows' own renderer (GDI+). Either way the files are the same on any machine and a second run writes the
# same bytes. There are no words in the pictures: they must not need translating.
param(
    [string]$Out = (Join-Path $PSScriptRoot '..\..\installer\art')
)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

# Display scale (percent) and the size Inno Setup draws each picture at: the large image's area is 164x314 dialog units, the small
# image's 55x55.
$large = [ordered]@{ '100' = @(202, 386); '150' = @(336, 643); '200' = @(430, 824); '250' = @(534, 1022) }
$small = [ordered]@{ '100' = 58; '150' = 97; '200' = 124; '250' = 159 }

# The ground, top to bottom: the dark theme's Base to Surface and the light theme's Card to Base (WindowsTheme.cs).
$grounds = @{
    dark  = @{ Top = [System.Drawing.Color]::FromArgb(32, 32, 32); Bottom = [System.Drawing.Color]::FromArgb(44, 44, 44) }
    light = @{ Top = [System.Drawing.Color]::FromArgb(251, 251, 251); Bottom = [System.Drawing.Color]::FromArgb(243, 243, 243) }
}
# The bars' empty track, and the stub of a note that is not there, as the app's note bars draw them.
$tracks = @{ dark = [System.Drawing.Color]::FromArgb(60, 60, 60); light = [System.Drawing.Color]::FromArgb(229, 229, 229) }
$stubs = @{ dark = [System.Drawing.Color]::FromArgb(200, 200, 200); light = [System.Drawing.Color]::FromArgb(96, 96, 96) }
$tileText = [System.Drawing.Color]::FromArgb(26, 26, 26)

# C to B, as the welcome window shows an A minor song.
$notes = 0.45, 0, 0.45, 0, 1, 0.35, 0, 0.45, 0.2, 1, 0, 0.4
$aIndex = 9

function ColourOf([int]$number, [bool]$minor) {
    # The same formula as CamelotBadge.ColourOf: it must match it, for the tile's colour.
    $hue = ((($number - 1) * 30) + 165) % 360
    $s = 0.62
    $l = if ($minor) { 0.60 } else { 0.42 }
    $c = (1 - [Math]::Abs(2 * $l - 1)) * $s
    $segment = $hue / 60.0
    $x = $c * (1 - [Math]::Abs(($segment % 2) - 1))
    $rgb = switch ([Math]::Floor($segment)) {
        0 { $c, $x, 0 } 1 { $x, $c, 0 } 2 { 0, $c, $x } 3 { 0, $x, $c } 4 { $x, 0, $c } default { $c, 0, $x }
    }
    $m = $l - $c / 2
    [System.Drawing.Color]::FromArgb([int][Math]::Round(($rgb[0] + $m) * 255), [int][Math]::Round(($rgb[1] + $m) * 255), [int][Math]::Round(($rgb[2] + $m) * 255))
}

function New-Canvas([int]$width, [int]$height) {
    $bitmap = [System.Drawing.Bitmap]::new($width, $height, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bitmap)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.TextRenderingHint = [System.Drawing.Text.TextRenderingHint]::AntiAlias
    [pscustomobject]@{ Bitmap = $bitmap; G = $g }
}

# The logo at the sizes this picture set needs, rendered into a folder of its own by the icon pipeline's renderer. A size of 16 or less
# comes from its hand-drawn small drawing, which the installer never asks for: these are all large.
function New-LogoFolder([int[]]$sizes) {
    $folder = Join-Path ([System.IO.Path]::GetTempPath()) ('traykey-wizard-logo-' + [guid]::NewGuid().ToString('N'))
    $renderer = Join-Path $PSScriptRoot '..\icon\render-pngs.mjs'
    & node $renderer --out $folder --sizes (($sizes | Sort-Object -Unique) -join ',') --prefix logo- | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "render-pngs.mjs failed (exit $LASTEXITCODE): run npm ci in the website repository (beside this one) first if it says so" }
    $folder
}

# The logo's PNG as a bitmap, held with its own copy of the bytes so the file can be deleted while it is used.
function Read-Logo([string]$folder, [int]$size) {
    $stream = [System.IO.MemoryStream]::new([System.IO.File]::ReadAllBytes((Join-Path $folder "logo-$size.png")))
    [System.Drawing.Bitmap]::new($stream)
}

# The logo drawn 1:1 into a size-square box at (x, y): nearest neighbour with the edge pixels held, so nothing is resampled or faded.
function Draw-Logo($g, $logo, [int]$x, [int]$y, [int]$size) {
    $attributes = [System.Drawing.Imaging.ImageAttributes]::new()
    $attributes.SetWrapMode([System.Drawing.Drawing2D.WrapMode]::TileFlipXY)
    $mode = $g.InterpolationMode
    $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::NearestNeighbor
    $g.DrawImage($logo, [System.Drawing.Rectangle]::new($x, $y, $size, $size), 0, 0, $size, $size,
        [System.Drawing.GraphicsUnit]::Pixel, $attributes)
    $g.InterpolationMode = $mode
    $attributes.Dispose()
}

function New-RoundedRect([double]$x, [double]$y, [double]$w, [double]$h, [double]$radius) {
    $d = [Math]::Min(2 * $radius, [Math]::Min($w, $h))
    $path = [System.Drawing.Drawing2D.GraphicsPath]::new()
    $path.AddArc([single]$x, [single]$y, [single]$d, [single]$d, 180, 90)
    $path.AddArc([single]($x + $w - $d), [single]$y, [single]$d, [single]$d, 270, 90)
    $path.AddArc([single]($x + $w - $d), [single]($y + $h - $d), [single]$d, [single]$d, 0, 90)
    $path.AddArc([single]$x, [single]($y + $h - $d), [single]$d, [single]$d, 90, 90)
    $path.CloseFigure()
    $path
}

# "Am" as the app's key tile draws it: a big A and a smaller m on one baseline, the pair centred in the tile.
function Draw-TileText($g, [double]$x, [double]$y, [double]$side) {
    $family = [System.Drawing.FontFamily]::new('Segoe UI')
    $bold = [System.Drawing.FontStyle]::Bold
    $px = [System.Drawing.GraphicsUnit]::Pixel
    $big = [System.Drawing.Font]::new($family, [single]($side * 0.56), $bold, $px)
    $little = [System.Drawing.Font]::new($family, [single]($side * 0.30), $bold, $px)
    $format = [System.Drawing.StringFormat]::new([System.Drawing.StringFormat]::GenericTypographic)
    $format.FormatFlags = $format.FormatFlags -bor [System.Drawing.StringFormatFlags]::NoWrap -bor [System.Drawing.StringFormatFlags]::MeasureTrailingSpaces
    $wideA = $g.MeasureString('A', $big, [System.Drawing.PointF]::new(0, 0), $format).Width
    $wideM = $g.MeasureString('m', $little, [System.Drawing.PointF]::new(0, 0), $format).Width
    $left = $x + ($side - ($wideA + $wideM)) / 2
    $ascent = $family.GetCellAscent($bold) / $family.GetEmHeight($bold)
    $baseline = $y + $side * 0.70
    $brush = [System.Drawing.SolidBrush]::new($tileText)
    $g.DrawString('A', $big, $brush, [single]$left, [single]($baseline - $big.Size * $ascent), $format)
    $g.DrawString('m', $little, $brush, [single]($left + $wideA), [single]($baseline - $little.Size * $ascent), $format)
    $brush.Dispose(); $big.Dispose(); $little.Dispose(); $format.Dispose(); $family.Dispose()
}

function Draw-Large([int]$width, [int]$height, [string]$theme) {
    $canvas = New-Canvas $width $height
    $g = $canvas.G
    $ground = $grounds[$theme]
    $rect = [System.Drawing.Rectangle]::new(0, 0, $width, $height)
    $wash = [System.Drawing.Drawing2D.LinearGradientBrush]::new($rect, $ground.Top, $ground.Bottom, [single]90)
    $g.FillRectangle($wash, $rect)
    $wash.Dispose()

    # The logo: in a square 78 % of the width, its top 14 % of the height down, drawn 1:1 so nothing is resampled.
    $diameter = [int][Math]::Round($width * 0.78)
    $logoLeft = [int][Math]::Round(($width - $diameter) / 2)
    $logoTop = [int][Math]::Round($height * 0.14)
    $logo = Read-Logo $logoFolder $diameter
    Draw-Logo $g $logo $logoLeft $logoTop $diameter
    $logo.Dispose()

    # The key tile: 42 % of the width, 6 % of the height below the logo's square, in the Camelot colour for 8A.
    $side = [Math]::Round($width * 0.42)
    $tileLeft = [Math]::Round(($width - $side) / 2)
    $tileTop = $logoTop + $diameter + [Math]::Round($height * 0.06)
    $colour = ColourOf 8 $true
    $light = [System.Drawing.Color]::FromArgb(255, [int][Math]::Min(255, $colour.R * 1.06 + 8), [int][Math]::Min(255, $colour.G * 1.06 + 8), [int][Math]::Min(255, $colour.B * 1.06 + 8))
    $deep = [System.Drawing.Color]::FromArgb(255, [int]($colour.R * 0.94), [int]($colour.G * 0.94), [int]($colour.B * 0.94))
    $tilePath = New-RoundedRect $tileLeft $tileTop $side $side ($side * 0.22)
    $tileRect = [System.Drawing.RectangleF]::new([single]$tileLeft, [single]$tileTop, [single]$side, [single]$side)
    $tileBrush = [System.Drawing.Drawing2D.LinearGradientBrush]::new($tileRect, $light, $deep, [single]45)
    $g.FillPath($tileBrush, $tilePath)
    $tileBrush.Dispose(); $tilePath.Dispose()
    Draw-TileText $g $tileLeft $tileTop $side

    # Twelve note bars, C to B, under the tile: the same width as the logo's square, an empty track behind each, the A's underlined.
    $barsTop = $tileTop + $side + [Math]::Round($height * 0.03)
    $barsHeight = [Math]::Round($height * 0.07)
    $slot = $diameter / 12.0
    $barWidth = $slot * 0.62
    $radius = $barWidth * 0.28
    for ($i = 0; $i -lt 12; $i++) {
        $x = $logoLeft + $i * $slot + ($slot - $barWidth) / 2
        $trackBrush = [System.Drawing.SolidBrush]::new($tracks[$theme])
        $path = New-RoundedRect $x $barsTop $barWidth $barsHeight $radius
        $g.FillPath($trackBrush, $path)
        $path.Dispose(); $trackBrush.Dispose()
        if ($notes[$i] -gt 0) {
            $h = [Math]::Max($barWidth * 0.6, $barsHeight * $notes[$i])
            $fill = [System.Drawing.SolidBrush]::new($colour)
        } else {
            $h = [Math]::Max(1.0, $barsHeight * 0.07)
            $fill = [System.Drawing.SolidBrush]::new($stubs[$theme])
        }
        $path = New-RoundedRect $x ($barsTop + $barsHeight - $h) $barWidth $h $radius
        $g.FillPath($fill, $path)
        $path.Dispose(); $fill.Dispose()
        if ($i -eq $aIndex) {
            $thick = [Math]::Max(2.0, $height * 0.006)
            $mark = [System.Drawing.SolidBrush]::new($colour)
            $path = New-RoundedRect ($x + $barWidth * 0.1) ($barsTop + $barsHeight + $height * 0.01) ($barWidth * 0.8) $thick ($thick / 2)
            $g.FillPath($mark, $path)
            $path.Dispose(); $mark.Dispose()
        }
    }

    $g.Dispose()
    $canvas.Bitmap
}

New-Item -ItemType Directory -Force $Out | Out-Null
$target = (Resolve-Path -LiteralPath $Out).Path
$boxes = $large.Values | ForEach-Object { [int][Math]::Round($_[0] * 0.78) }
$logoFolder = New-LogoFolder (@($small.Values) + @($boxes))
try {
    foreach ($scale in $large.Keys) {
        foreach ($theme in 'light', 'dark') {
            $bitmap = Draw-Large $large[$scale][0] $large[$scale][1] $theme
            $bitmap.Save((Join-Path $target "large-$scale-$theme.png"), [System.Drawing.Imaging.ImageFormat]::Png)
            $bitmap.Dispose()
        }
        # The small picture is the logo alone on a transparent ground, as the renderer wrote it.
        Copy-Item -LiteralPath (Join-Path $logoFolder "logo-$($small[$scale]).png") -Destination (Join-Path $target "small-$scale.png") -Force
    }
}
finally {
    Remove-Item -LiteralPath $logoFolder -Recurse -Force
}
$files = Get-ChildItem $target -Filter *.png
"wrote $($files.Count) pictures, $([Math]::Round(($files | Measure-Object Length -Sum).Sum / 1KB)) KB, to $target"
