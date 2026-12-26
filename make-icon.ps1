#requires -Version 7.0
<#
  make-icon.ps1 — генерирует app.ico для Trickster: янтарный сквиркл-маскот с глазами и улыбкой
  (тот же, что рисует FlowView.DrawMascot) и icon-preview.png / docs\logo.png.
  Замена make-icon.py на случай, когда Python недоступен.
  Размеры: 16, 20, 24, 32, 40, 48, 64, 128, 256 (PNG внутри ICO).
#>
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$root = $PSScriptRoot
$out = Join-Path $root 'app.ico'
$preview = Join-Path $root 'icon-preview.png'
$logo = Join-Path $root 'docs\logo.png'
$eyeColor = [System.Drawing.Color]::FromArgb(255, 26, 18, 6)

function New-RoundedPath([System.Drawing.RectangleF]$r, [float]$rad) {
    $p = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = $rad * 2
    $p.AddArc($r.X, $r.Y, $d, $d, 180, 90)
    $p.AddArc($r.Right - $d, $r.Y, $d, $d, 270, 90)
    $p.AddArc($r.Right - $d, $r.Bottom - $d, $d, $d, 0, 90)
    $p.AddArc($r.X, $r.Bottom - $d, $d, $d, 90, 90)
    $p.CloseFigure()
    return $p
}

function New-MascotBitmap([int]$size) {
    $bmp = New-Object System.Drawing.Bitmap($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.Clear([System.Drawing.Color]::Transparent)

    $rect = New-Object System.Drawing.RectangleF(0, 0, $size, $size)
    $path = New-RoundedPath $rect ([float]($size * 0.30))
    $br = New-Object System.Drawing.Drawing2D.LinearGradientBrush($rect, [System.Drawing.Color]::FromArgb(255, 216, 146), [System.Drawing.Color]::FromArgb(255, 148, 40), [single]60)
    $cb = New-Object System.Drawing.Drawing2D.ColorBlend(3)
    $cb.Colors = [System.Drawing.Color[]]@([System.Drawing.Color]::FromArgb(255, 216, 146), [System.Drawing.Color]::FromArgb(255, 176, 84), [System.Drawing.Color]::FromArgb(255, 148, 40))
    $cb.Positions = [single[]]@(0.0, 0.5, 1.0)
    $br.InterpolationColors = $cb
    $g.FillPath($br, $path)

    $eye = New-Object System.Drawing.SolidBrush($eyeColor)
    $ew = [float]($size * 0.15); $eh = [float]($size * 0.24)
    foreach ($cx in @(0.28, 0.72)) {
        $g.FillEllipse($eye, [float]($size * $cx - $ew / 2), [float]($size * 0.40 - $eh / 2), $ew, $eh)
    }
    $penW = [Math]::Max(1.4, $size * 0.055)
    $pen = New-Object System.Drawing.Pen($eyeColor, [single]$penW)
    $pen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $pen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $g.DrawArc($pen, [float]($size * 0.31), [float]($size * 0.44), [float]($size * 0.38), [float]($size * 0.34), [single]25, [single]130)

    $g.Dispose()
    return $bmp
}

# PNG-байты для каждого размера
$sizes = @(16, 20, 24, 32, 40, 48, 64, 128, 256)
$frames = @()
foreach ($s in $sizes) {
    $b = New-MascotBitmap $s
    $ms = New-Object System.IO.MemoryStream
    $b.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $frames += ,@($s, $ms.ToArray())
    if ($s -eq 256) { $b.Save($preview, [System.Drawing.Imaging.ImageFormat]::Png) }
    if ($s -eq 128 -and (Test-Path (Split-Path $logo))) { $b.Save($logo, [System.Drawing.Imaging.ImageFormat]::Png) }
    $b.Dispose()
    $ms.Dispose()
}

# ICO: заголовок + записи + PNG-данные
$ms = New-Object System.IO.MemoryStream
$bw = New-Object System.IO.BinaryWriter($ms)
$bw.Write([uint16]0); $bw.Write([uint16]1); $bw.Write([uint16]$frames.Count)
$offset = 6 + 16 * $frames.Count
foreach ($f in $frames) {
    $s = $f[0]; $data = $f[1]
    $bw.Write([byte]($(if ($s -ge 256) { 0 } else { $s })))
    $bw.Write([byte]($(if ($s -ge 256) { 0 } else { $s })))
    $bw.Write([byte]0); $bw.Write([byte]0)
    $bw.Write([uint16]1); $bw.Write([uint16]32)
    $bw.Write([uint32]$data.Length); $bw.Write([uint32]$offset)
    $offset += $data.Length
}
foreach ($f in $frames) { $bw.Write($f[1]) }
$bw.Flush()
[System.IO.File]::WriteAllBytes($out, $ms.ToArray())
$bw.Dispose(); $ms.Dispose()
Write-Host ("written {0} {1} bytes" -f $out, (Get-Item $out).Length)
