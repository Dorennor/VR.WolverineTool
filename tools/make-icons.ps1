# Generates the app icon set: package logos (PNG) and the window/exe icon (multi-size ICO).
# Usage: powershell -ExecutionPolicy Bypass -File tools\make-icons.ps1
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$root = Split-Path -Parent $PSScriptRoot
$pkgAssets = Join-Path $root 'package\Assets'
$srcAssets = Join-Path $root 'src\Assets'
New-Item -ItemType Directory -Force $pkgAssets, $srcAssets | Out-Null

function New-IconBitmap([int]$size) {
    # Solid full-bleed dark square (no transparency: Windows fills transparent areas of
    # package logos with the system accent color) + green bold "W".
    $bmp = New-Object System.Drawing.Bitmap $size, $size, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    $g.TextRenderingHint = 'AntiAliasGridFit'
    $g.Clear([System.Drawing.Color]::FromArgb(255, 24, 24, 24))

    $green = [System.Drawing.Color]::FromArgb(255, 68, 214, 44)
    $font = New-Object System.Drawing.Font 'Segoe UI', ([float]($size * 0.42)), ([System.Drawing.FontStyle]::Bold), ([System.Drawing.GraphicsUnit]::Pixel)
    $sf = New-Object System.Drawing.StringFormat
    $sf.Alignment = 'Center'; $sf.LineAlignment = 'Center'
    $g.DrawString('W', $font, (New-Object System.Drawing.SolidBrush $green), (New-Object System.Drawing.RectangleF 0, 0, $size, $size), $sf)
    $g.Dispose()
    return $bmp
}

function Save-Png($bmp, $file) { $bmp.Save($file, [System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose() }

# package logos (Start menu / taskbar)
Save-Png (New-IconBitmap 50)  (Join-Path $pkgAssets 'StoreLogo.png')
Save-Png (New-IconBitmap 44)  (Join-Path $pkgAssets 'Square44x44Logo.png')
Save-Png (New-IconBitmap 150) (Join-Path $pkgAssets 'Square150x150Logo.png')

# multi-size ICO (PNG-compressed entries)
$sizes = 16, 20, 24, 32, 40, 48, 64, 128, 256
$pngs = foreach ($s in $sizes) {
    $ms = New-Object System.IO.MemoryStream
    $b = New-IconBitmap $s; $b.Save($ms, [System.Drawing.Imaging.ImageFormat]::Png); $b.Dispose()
    , $ms.ToArray()
}
$ico = Join-Path $srcAssets 'app.ico'
$fs = [System.IO.File]::Create($ico)
$w = New-Object System.IO.BinaryWriter $fs
$w.Write([UInt16]0); $w.Write([UInt16]1); $w.Write([UInt16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $s = $sizes[$i]; $len = $pngs[$i].Length
    $w.Write([byte]($(if ($s -ge 256) { 0 } else { $s })))
    $w.Write([byte]($(if ($s -ge 256) { 0 } else { $s })))
    $w.Write([byte]0); $w.Write([byte]0)
    $w.Write([UInt16]1); $w.Write([UInt16]32)
    $w.Write([UInt32]$len); $w.Write([UInt32]$offset)
    $offset += $len
}
foreach ($p in $pngs) { $w.Write($p) }
$w.Close()
Write-Host "icons written: $pkgAssets, $ico"
