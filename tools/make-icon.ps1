# Vygeneruje src\Makra.ico (vice velikosti, PNG uvnitr ICO)
param([string]$Out = (Join-Path $PSScriptRoot "..\src\Makra.ico"))

Add-Type -AssemblyName System.Drawing

function New-IconBitmap([int]$size) {
    $bmp = New-Object System.Drawing.Bitmap $size, $size, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.Clear([System.Drawing.Color]::Transparent)
    $s = $size / 256.0
    $g.ScaleTransform($s, $s)

    # zaobleny ctverec s prechodem
    $r = 60; $x = 8; $y = 8; $w = 240; $h = 240
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $path.AddArc($x, $y, $r, $r, 180, 90)
    $path.AddArc($x + $w - $r, $y, $r, $r, 270, 90)
    $path.AddArc($x + $w - $r, $y + $h - $r, $r, $r, 0, 90)
    $path.AddArc($x, $y + $h - $r, $r, $r, 90, 90)
    $path.CloseFigure()
    $c1 = [System.Drawing.Color]::FromArgb(255, 37, 99, 235)
    $c2 = [System.Drawing.Color]::FromArgb(255, 124, 58, 237)
    $grad = New-Object System.Drawing.Drawing2D.LinearGradientBrush (New-Object System.Drawing.PointF 0, 0), (New-Object System.Drawing.PointF 256, 256), $c1, $c2
    $g.FillPath($grad, $path)

    # bily kurzor mysi
    $pts = @(
        (New-Object System.Drawing.PointF 70, 50),
        (New-Object System.Drawing.PointF 70, 200),
        (New-Object System.Drawing.PointF 108, 164),
        (New-Object System.Drawing.PointF 134, 218),
        (New-Object System.Drawing.PointF 162, 205),
        (New-Object System.Drawing.PointF 136, 152),
        (New-Object System.Drawing.PointF 188, 152)
    )
    $cursor = New-Object System.Drawing.Drawing2D.GraphicsPath
    $cursor.AddPolygon([System.Drawing.PointF[]]$pts)
    $white = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::White)
    $g.FillPath($white, $cursor)

    # cervena "nahravaci" tecka
    $red = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 239, 68, 68))
    $g.FillEllipse($white, 150, 34, 76, 76)
    $g.FillEllipse($red, 160, 44, 56, 56)

    $g.Dispose()
    return $bmp
}

$logo = New-IconBitmap 256
$logo.Save((Join-Path (Split-Path $Out) "Logo.png"), [System.Drawing.Imaging.ImageFormat]::Png)
$logo.Dispose()

$sizes = 16, 20, 24, 32, 40, 48, 64, 128, 256
$images = @()
foreach ($sz in $sizes) {
    $bmp = New-IconBitmap $sz
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $images += , @($sz, $ms.ToArray())
    $bmp.Dispose()
}

$fs = [System.IO.File]::Create($Out)
$bw = New-Object System.IO.BinaryWriter $fs
$bw.Write([UInt16]0); $bw.Write([UInt16]1); $bw.Write([UInt16]$images.Count)
$offset = 6 + 16 * $images.Count
foreach ($img in $images) {
    $sz = $img[0]; $data = $img[1]
    $dim = if ($sz -ge 256) { 0 } else { $sz }
    $bw.Write([byte]$dim); $bw.Write([byte]$dim); $bw.Write([byte]0); $bw.Write([byte]0)
    $bw.Write([UInt16]1); $bw.Write([UInt16]32)
    $bw.Write([UInt32]$data.Length); $bw.Write([UInt32]$offset)
    $offset += $data.Length
}
foreach ($img in $images) { $bw.Write([byte[]]$img[1]) }
$bw.Close()
Write-Host "Ikona ulozena: $Out"
