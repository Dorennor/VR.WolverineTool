# Build Wolverine Tool, assemble the package layout and register it (Developer Mode).
$ErrorActionPreference = 'Stop'
$root   = $PSScriptRoot
$layout = Join-Path $root 'layout'

Write-Host '== build'
dotnet publish (Join-Path $root 'src\WolverineTool.csproj') -c Release -o (Join-Path $root 'build') --nologo -v q
if ($LASTEXITCODE -ne 0) { throw 'build failed' }

# Unregister the old version first so files are not locked
Get-AppxPackage LocalDev.WolverineTool | Remove-AppxPackage -ErrorAction SilentlyContinue

Write-Host '== layout'
if (Test-Path $layout) { Remove-Item $layout -Recurse -Force }
New-Item -ItemType Directory -Force $layout, (Join-Path $layout 'Assets') | Out-Null
Copy-Item (Join-Path $root 'build\*') $layout -Recurse
Copy-Item (Join-Path $root 'native\*') $layout
Copy-Item (Join-Path $root 'package\AppxManifest.xml') $layout

# Simple generated logos
Add-Type -AssemblyName System.Drawing
foreach ($a in @(@{n='StoreLogo';s=50}, @{n='Square44x44Logo';s=44}, @{n='Square150x150Logo';s=150})) {
    $bmp = New-Object System.Drawing.Bitmap $a.s, $a.s
    $g = [System.Drawing.Graphics]::FromImage($bmp)
    $g.SmoothingMode = 'AntiAlias'
    $g.Clear([System.Drawing.Color]::FromArgb(255, 24, 24, 24))
    $brush = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 68, 214, 44))
    $font = New-Object System.Drawing.Font 'Segoe UI', ([float]($a.s * 0.42)), ([System.Drawing.FontStyle]::Bold), ([System.Drawing.GraphicsUnit]::Pixel)
    $sf = New-Object System.Drawing.StringFormat; $sf.Alignment = 'Center'; $sf.LineAlignment = 'Center'
    $g.DrawString('W', $font, $brush, (New-Object System.Drawing.RectangleF 0, 0, $a.s, $a.s), $sf)
    $bmp.Save((Join-Path $layout "Assets\$($a.n).png"), [System.Drawing.Imaging.ImageFormat]::Png)
    $g.Dispose(); $bmp.Dispose()
}

Write-Host '== register'
Add-AppxPackage -Register (Join-Path $layout 'AppxManifest.xml') -ForceApplicationShutdown
Get-AppxPackage LocalDev.WolverineTool | Select-Object Name, Version, PackageFamilyName, InstallLocation | Format-List
