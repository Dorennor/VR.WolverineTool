# Developer deploy: build, assemble <project>\layout and register it (requires Developer Mode).
# For installing on a clean machine use the release zip (tools\build-release.ps1 -> Install.cmd).
$ErrorActionPreference = 'Stop'
$root   = $PSScriptRoot
$layout = Join-Path $root 'layout'

Get-Process WolverineTool -ErrorAction SilentlyContinue | Stop-Process -Force
# Unregister the old version first so files are not locked
Get-AppxPackage LocalDev.WolverineTool | Remove-AppxPackage -ErrorAction SilentlyContinue

& (Join-Path $root 'tools\build-layout.ps1') -Out $layout

Write-Host '== register'
Add-AppxPackage -Register (Join-Path $layout 'AppxManifest.xml') -ForceApplicationShutdown
Get-AppxPackage LocalDev.WolverineTool | Select-Object Name, Version, PackageFamilyName, InstallLocation | Format-List
