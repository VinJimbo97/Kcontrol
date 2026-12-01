# Genera assets\KControl.ico (16, 24, 32, 48, 64, 128 y 256 px) con el mismo dibujo que el icono
# de la bandeja: cuadrado redondeado verde con una "K" blanca.
# Uso:  powershell -ExecutionPolicy Bypass -File build\make-icon.ps1
# (Script solo en ASCII: Windows PowerShell 5.1 lee los .ps1 sin BOM como ANSI.)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$root = Split-Path -Parent $PSScriptRoot
$out = Join-Path $root 'assets\KControl.ico'
New-Item -ItemType Directory -Force (Split-Path $out) | Out-Null

function New-IconBitmap([int]$size) {
    $bmp = New-Object System.Drawing.Bitmap $size, $size
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    $g.TextRenderingHint = 'AntiAliasGridFit'

    $r = [Math]::Max(2, [int]($size / 4))
    $path = New-Object System.Drawing.Drawing2D.GraphicsPath
    $path.AddArc(0, 0, $r * 2, $r * 2, 180, 90)
    $path.AddArc($size - 1 - $r * 2, 0, $r * 2, $r * 2, 270, 90)
    $path.AddArc($size - 1 - $r * 2, $size - 1 - $r * 2, $r * 2, $r * 2, 0, 90)
    $path.AddArc(0, $size - 1 - $r * 2, $r * 2, $r * 2, 90, 90)
    $path.CloseFigure()
    $brush = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(0x10, 0x9C, 0x5B))
    $g.FillPath($brush, $path)

    $font = New-Object System.Drawing.Font('Segoe UI', [single]($size * 0.58), [System.Drawing.FontStyle]::Bold, [System.Drawing.GraphicsUnit]::Pixel)
    $format = New-Object System.Drawing.StringFormat
    $format.Alignment = 'Center'
    $format.LineAlignment = 'Center'
    $rect = New-Object System.Drawing.RectangleF(0, ($size * 0.03), $size, $size)
    $g.DrawString('K', $font, [System.Drawing.Brushes]::White, $rect, $format)
    $g.Dispose()
    return $bmp
}

# 256 px: PNG dentro del ICO (lo normal desde Windows Vista).
function ConvertTo-PngBytes($bmp) {
    $ms = New-Object System.IO.MemoryStream
    $bmp.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png)
    return ,$ms.ToArray()
}

# Tamanos pequenos: DIB clasico (lo entiende todo: Explorer, rc.exe, System.Drawing, Inno Setup).
# BITMAPINFOHEADER + pixeles BGRA de abajo a arriba + mascara AND de 1 bit (a cero: manda el alfa).
function ConvertTo-DibBytes($bmp) {
    $s = $bmp.Width
    $maskRow = [int]([Math]::Ceiling($s / 32.0) * 4)
    $ms = New-Object System.IO.MemoryStream
    $w = New-Object System.IO.BinaryWriter $ms
    $w.Write([uint32]40); $w.Write([int32]$s); $w.Write([int32]($s * 2))
    $w.Write([uint16]1); $w.Write([uint16]32); $w.Write([uint32]0)
    $w.Write([uint32]($s * $s * 4 + $maskRow * $s))
    $w.Write([int32]0); $w.Write([int32]0); $w.Write([uint32]0); $w.Write([uint32]0)
    for ($y = $s - 1; $y -ge 0; $y--) {
        for ($x = 0; $x -lt $s; $x++) {
            $c = $bmp.GetPixel($x, $y)
            $w.Write([byte]$c.B); $w.Write([byte]$c.G); $w.Write([byte]$c.R); $w.Write([byte]$c.A)
        }
    }
    $w.Write((New-Object byte[] ($maskRow * $s)))
    $w.Flush()
    return ,$ms.ToArray()
}

# Formato ICO: cabecera (6 bytes) + una entrada de 16 bytes por imagen + las imagenes.
$sizes = 16, 24, 32, 48, 64, 128, 256
$images = New-Object System.Collections.Generic.List[byte[]]
foreach ($s in $sizes) {
    $bmp = New-IconBitmap $s
    if ($s -ge 256) { $images.Add((ConvertTo-PngBytes $bmp)) } else { $images.Add((ConvertTo-DibBytes $bmp)) }
    $bmp.Dispose()
}

$file = New-Object System.IO.MemoryStream
$w = New-Object System.IO.BinaryWriter $file
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $s = $sizes[$i]; $data = $images[$i]
    $dim = if ($s -ge 256) { 0 } else { $s }   # 0 significa 256
    $w.Write([byte]$dim); $w.Write([byte]$dim); $w.Write([byte]0); $w.Write([byte]0)
    $w.Write([uint16]1); $w.Write([uint16]32)
    $w.Write([uint32]$data.Length); $w.Write([uint32]$offset)
    $offset += $data.Length
}
foreach ($data in $images) { $w.Write($data) }
$w.Flush()
[IO.File]::WriteAllBytes($out, $file.ToArray())
Write-Host "Icono creado: $out ($($file.Length) bytes)"
