<#
.SYNOPSIS
  Draws the AppLauncher icon (two switches on a pastel tile) and writes Assets\app-icon.png and a
  multi-size app-icon.ico. Run it only when the design changes; the results are committed.
#>
[CmdletBinding()]
param([string]$Output)

Add-Type -AssemblyName System.Drawing
$ErrorActionPreference = 'Stop'
if (-not $Output) { $Output = Join-Path $PSScriptRoot '..\src\AppLauncher.App\Assets' }

function New-RoundedRect([single]$x, [single]$y, [single]$w, [single]$h, [single]$r) {
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = $r * 2
    $path.AddArc($x, $y, $d, $d, 180, 90)
    $path.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
    $path.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90)
    $path.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
    $path.CloseFigure()
    return $path
}

function Color([string]$hex, [int]$alpha = 255) {
    $c = [System.Drawing.ColorTranslator]::FromHtml($hex)
    return [System.Drawing.Color]::FromArgb($alpha, $c.R, $c.G, $c.B)
}

function Draw-Icon([int]$size) {
    $bmp = New-Object System.Drawing.Bitmap $size, $size, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    $g.PixelOffsetMode = 'HighQuality'
    $g.Clear([System.Drawing.Color]::Transparent)
    $s = $size / 1024.0

    # tile: lavender to sky
    $tile = New-RoundedRect (40 * $s) (40 * $s) (944 * $s) (944 * $s) (220 * $s)
    $rect = New-Object System.Drawing.RectangleF 0, 0, $size, $size
    $fill = New-Object System.Drawing.Drawing2D.LinearGradientBrush $rect, (Color '#C4B5FF'), (Color '#8CC8FF'), 45
    $g.FillPath($fill, $tile)

    # soft light from the top-left corner
    $g.SetClip($tile)
    $glow = New-Object System.Drawing.Drawing2D.GraphicsPath
    $glow.AddEllipse(-300 * $s, -420 * $s, 1100 * $s, 900 * $s)
    $pgb = New-Object System.Drawing.Drawing2D.PathGradientBrush $glow
    $pgb.CenterColor = Color '#FFFFFF' 90
    $pgb.SurroundColors = @((Color '#FFFFFF' 0))
    $g.FillPath($pgb, $glow)
    $g.ResetClip()

    # two switches: white track, coloured knob on the right (both on)
    $trackW = 600 * $s; $trackH = 236 * $s; $x = (1024 * $s - $trackW) / 2
    $rows = @(@{ Y = 262 * $s; Knob = '#8E78FF' }, @{ Y = 526 * $s; Knob = '#3FC79A' })
    foreach ($row in $rows) {
        for ($i = 4; $i -ge 1; $i--) { # tinted soft shadow
            $shadow = New-RoundedRect ($x - $i * 3 * $s) ($row.Y + (14 + $i * 4) * $s) ($trackW + $i * 6 * $s) $trackH ($trackH / 2)
            $g.FillPath((New-Object System.Drawing.SolidBrush (Color '#5B45C8' 14)), $shadow)
        }
        $track = New-RoundedRect $x $row.Y $trackW $trackH ($trackH / 2)
        $g.FillPath((New-Object System.Drawing.SolidBrush (Color '#FFFFFF' 245)), $track)

        $pad = 28 * $s; $knob = $trackH - 2 * $pad
        $kx = $x + $trackW - $pad - $knob; $ky = $row.Y + $pad
        $g.FillEllipse((New-Object System.Drawing.SolidBrush (Color '#2A1F6B' 30)), $kx, $ky + 8 * $s, $knob, $knob)
        $g.FillEllipse((New-Object System.Drawing.SolidBrush (Color $row.Knob)), $kx, $ky, $knob, $knob)
    }

    $g.Dispose()
    return $bmp
}

function Get-PngBytes($bitmap) {
    $ms = New-Object System.IO.MemoryStream
    $bitmap.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    return , $ms.ToArray()
}

$master = Draw-Icon 1024
function Resize($src, [int]$size) {
    $bmp = New-Object System.Drawing.Bitmap $size, $size, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.InterpolationMode = 'HighQualityBicubic'
    $g.PixelOffsetMode = 'HighQuality'
    $g.SmoothingMode = 'AntiAlias'
    $g.DrawImage($src, 0, 0, $size, $size)
    $g.Dispose()
    return $bmp
}

$sizes = 16, 20, 24, 32, 40, 48, 64, 96, 128, 256
$images = foreach ($size in $sizes) { $b = Resize $master $size; [pscustomobject]@{ Size = $size; Png = (Get-PngBytes $b) } }

New-Item -ItemType Directory -Force $Output | Out-Null
$png256 = ($images | Where-Object Size -eq 256).Png
[IO.File]::WriteAllBytes((Join-Path (Resolve-Path $Output) 'app-icon.png'), $png256)

# ICO container with PNG-compressed images
$ico = New-Object System.IO.MemoryStream
$w = New-Object System.IO.BinaryWriter $ico
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$images.Count)
$offset = 6 + 16 * $images.Count
foreach ($image in $images) {
    $dim = if ($image.Size -ge 256) { 0 } else { $image.Size }
    $w.Write([byte]$dim); $w.Write([byte]$dim); $w.Write([byte]0); $w.Write([byte]0)
    $w.Write([uint16]1); $w.Write([uint16]32)
    $w.Write([uint32]$image.Png.Length); $w.Write([uint32]$offset)
    $offset += $image.Png.Length
}
foreach ($image in $images) { $w.Write($image.Png) }
$w.Flush()
[IO.File]::WriteAllBytes((Join-Path (Resolve-Path $Output) 'app-icon.ico'), $ico.ToArray())

if ($env:ICON_PREVIEW) { $master.Save($env:ICON_PREVIEW, [System.Drawing.Imaging.ImageFormat]::Png) }
Write-Host "icon written to $(Resolve-Path $Output)"
