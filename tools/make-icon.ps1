# Genera app.ico (varias resoluciones, entradas PNG) para Centro de Ventanas.
param(
    [string]$OutFile = (Join-Path $PSScriptRoot "..\app.ico"),
    [string]$PreviewFile = ""
)

Add-Type -AssemblyName System.Drawing

function New-RoundedPath([float]$x, [float]$y, [float]$w, [float]$h, [float]$r) {
    $p = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = $r * 2
    $p.AddArc($x, $y, $d, $d, 180, 90)
    $p.AddArc($x + $w - $d, $y, $d, $d, 270, 90)
    $p.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90)
    $p.AddArc($x, $y + $h - $d, $d, $d, 90, 90)
    $p.CloseFigure()
    return $p
}

function New-IconBitmap([int]$size) {
    $bmp = New-Object System.Drawing.Bitmap($size, $size, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $g.Clear([System.Drawing.Color]::Transparent)
    $g.ScaleTransform(($size / 256.0), ($size / 256.0))

    # Fondo azul con degradado
    $bg = New-RoundedPath 8 8 240 240 56
    $rect = New-Object System.Drawing.RectangleF(8, 8, 240, 240)
    $brush = New-Object System.Drawing.Drawing2D.LinearGradientBrush($rect, [System.Drawing.Color]::FromArgb(255, 66, 133, 244), [System.Drawing.Color]::FromArgb(255, 29, 78, 216), 55.0)
    $g.FillPath($brush, $bg)
    $brush.Dispose()
    $bg.Dispose()

    # Marco de alineación (4 esquinas)
    $white = [System.Drawing.Color]::FromArgb(245, 255, 255, 255)
    $pen = New-Object System.Drawing.Pen($white, 19)
    $pen.StartCap = [System.Drawing.Drawing2D.LineCap]::Round
    $pen.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $pen.LineJoin = [System.Drawing.Drawing2D.LineJoin]::Round
    $c = 50.0; $e = 106.0
    $c2 = 206.0; $e2 = 150.0   # 256 - c, 256 - e
    function P([float]$px, [float]$py) { return New-Object System.Drawing.PointF($px, $py) }
    $g.DrawLines($pen, [System.Drawing.PointF[]]@((P $c $e), (P $c $c), (P $e $c)))
    $g.DrawLines($pen, [System.Drawing.PointF[]]@((P $e2 $c), (P $c2 $c), (P $c2 $e)))
    $g.DrawLines($pen, [System.Drawing.PointF[]]@((P $c $e2), (P $c $c2), (P $e $c2)))
    $g.DrawLines($pen, [System.Drawing.PointF[]]@((P $e2 $c2), (P $c2 $c2), (P $c2 $e2)))
    $pen.Dispose()

    # Ventana pequeña centrada
    $win = New-RoundedPath 86 98 84 74 14
    $g.FillPath([System.Drawing.Brushes]::White, $win)
    $win.Dispose()

    # Punto de centro
    $dotBrush = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::FromArgb(255, 29, 78, 216))
    $g.FillEllipse($dotBrush, 117, 124, 22, 22)
    $dotBrush.Dispose()

    $g.Dispose()
    return $bmp
}

$sizes = @(16, 20, 24, 32, 40, 48, 64, 128, 256)
$images = New-Object System.Collections.Generic.List[byte[]]

foreach ($s in $sizes) {
    $bmp = New-IconBitmap $s
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    $images.Add($ms.ToArray())
    if ($PreviewFile -and $s -eq 256) {
        $bmp.Save($PreviewFile, [System.Drawing.Imaging.ImageFormat]::Png)
    }
    $ms.Dispose()
    $bmp.Dispose()
}

$outPath = [System.IO.Path]::GetFullPath($OutFile)
$fs = [System.IO.File]::Create($outPath)
$bw = New-Object System.IO.BinaryWriter($fs)

# ICONDIR
$bw.Write([UInt16]0)
$bw.Write([UInt16]1)
$bw.Write([UInt16]$sizes.Count)

$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $s = $sizes[$i]
    $data = $images[$i]
    $bw.Write([byte]($(if ($s -ge 256) { 0 } else { $s })))
    $bw.Write([byte]($(if ($s -ge 256) { 0 } else { $s })))
    $bw.Write([byte]0)      # colores de paleta
    $bw.Write([byte]0)      # reservado
    $bw.Write([UInt16]1)    # planos
    $bw.Write([UInt16]32)   # bits por píxel
    $bw.Write([UInt32]$data.Length)
    $bw.Write([UInt32]$offset)
    $offset += $data.Length
}
for ($i = 0; $i -lt $images.Count; $i++) {
    $bw.Write($images[$i])
}
$bw.Flush()
$bw.Dispose()
$fs.Dispose()
Write-Output ("Icono generado: " + $outPath + " (" + (Get-Item $outPath).Length + " bytes)")
