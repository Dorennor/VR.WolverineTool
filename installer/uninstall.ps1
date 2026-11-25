# Removes Wolverine Tool (the app only). Your data in Documents\Wolverine Tool is kept.
$ErrorActionPreference = 'Stop'
$pkg = Get-AppxPackage LocalDev.WolverineTool
if (-not $pkg) { Write-Host 'Wolverine Tool is not installed.'; return }
$dir = $pkg.InstallLocation
Get-Process WolverineTool -ErrorAction SilentlyContinue | Stop-Process -Force
$pkg | Remove-AppxPackage
Write-Host "Unregistered. App files are still in: $dir (delete the folder if you want)." -ForegroundColor Green
Write-Host 'Your profiles and settings in Documents\Wolverine Tool were NOT touched.'
