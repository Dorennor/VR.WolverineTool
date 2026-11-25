# Builds the installer: dist\WolverineToolSetup-<version>.exe (Inno Setup, self-contained app inside).
# Usage: powershell -ExecutionPolicy Bypass -File tools\build-release.ps1 -Version 0.2.0 [-Publish]
#   -Publish  also creates a GitHub release with the setup exe (gh CLI)
# Needs the Inno Setup compiler (ISCC.exe). If it is missing:  winget install JRSoftware.InnoSetup --scope user
param(
    [Parameter(Mandatory)] [string]$Version,
    [switch]$Publish
)
$ErrorActionPreference = 'Stop'
$root  = Split-Path -Parent $PSScriptRoot
$dist  = Join-Path $root 'dist'
$stage = Join-Path $dist 'stage\app'

$iscc = @(
    "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe",
    "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
    "$env:ProgramFiles\Inno Setup 6\ISCC.exe"
) | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) { throw 'Inno Setup compiler not found. Install it: winget install JRSoftware.InnoSetup --scope user' }

& (Join-Path $PSScriptRoot 'build-layout.ps1') -Out $stage -SelfContained -Version $Version
Copy-Item (Join-Path $root 'src\Assets\app.ico') (Join-Path $stage 'app.ico')

Write-Host '== installer'
& $iscc /Q "/DAppVersion=$Version" "/DSourceDir=$stage" "/DOutputDir=$dist" (Join-Path $root 'installer\WolverineTool.iss')
if ($LASTEXITCODE -ne 0) { throw "ISCC failed ($LASTEXITCODE)" }
Remove-Item (Join-Path $dist 'stage') -Recurse -Force

$exe = Join-Path $dist "WolverineToolSetup-$Version.exe"
Write-Host "installer: $exe ($([Math]::Round((Get-Item $exe).Length / 1MB, 1)) MB)"

if ($Publish) {
    gh release create "v$Version" $exe --title "Wolverine Tool $Version" --notes "Download WolverineToolSetup-$Version.exe and run it."
}
