# Dibuja el icono de Orbe y lo guarda como .ico con varios tamanos.
Add-Type -AssemblyName System.Drawing
$out = Join-Path $PSScriptRoot 'Orbe\Assets\orbe.ico'
$images = @()
foreach ($s in 16, 20, 24, 32, 48, 64, 128, 256) {
    $bmp = New-Object System.Drawing.Bitmap $s, $s
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'; $g.PixelOffsetMode = 'HighQuality'
    $u = $s / 64.0
    $orb = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(143, 184, 216))
    $dark = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(16, 38, 58))
    $g.FillEllipse($orb, [single](3 * $u), [single](3 * $u), [single](58 * $u), [single](58 * $u))
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $pts = @(23, 18), @(23, 45), @(30, 39), @(35, 49), @(40, 46.5), @(35, 37), @(44, 36) |
        ForEach-Object { New-Object System.Drawing.PointF ([single]($_[0] * $u)), ([single]($_[1] * $u)) }
    $path.AddPolygon([System.Drawing.PointF[]]$pts)
    $g.FillPath($dark, $path)
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $g.Dispose(); $bmp.Dispose()
    $images += , @{ Size = $s; Data = $ms.ToArray() }
}
$fs = [System.IO.File]::Create($out); $w = New-Object System.IO.BinaryWriter $fs
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$images.Count)
$offset = 6 + 16 * $images.Count
foreach ($i in $images) {
    $b = [byte]($i.Size % 256)
    $w.Write($b); $w.Write($b); $w.Write([byte]0); $w.Write([byte]0); $w.Write([uint16]1); $w.Write([uint16]32)
    $w.Write([uint32]$i.Data.Length); $w.Write([uint32]$offset); $offset += $i.Data.Length
}
foreach ($i in $images) { $w.Write([byte[]]$i.Data) }
$w.Dispose(); "Icono: $out"
