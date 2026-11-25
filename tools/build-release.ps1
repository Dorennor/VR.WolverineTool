# Builds a release zip: dist\WolverineTool-<version>.zip
#   app\            self-contained package layout (no .NET install needed)
#   Install.cmd     installer (folder picker, Developer Mode, register, launch)
#   Uninstall.cmd
# Usage: powershell -ExecutionPolicy Bypass -File tools\build-release.ps1 -Version 0.2.0 [-Publish]
#   -Publish  also creates a GitHub release with the zip (gh CLI)
param(
    [Parameter(Mandatory)] [string]$Version,
    [switch]$Publish
)
$ErrorActionPreference = 'Stop'
$root  = Split-Path -Parent $PSScriptRoot
$name  = "WolverineTool-$Version"
$stage = Join-Path $root "dist\$name"
$zip   = Join-Path $root "dist\$name.zip"

if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
New-Item -ItemType Directory -Force $stage | Out-Null

& (Join-Path $PSScriptRoot 'build-layout.ps1') -Out (Join-Path $stage 'app') -SelfContained -Version $Version
Copy-Item (Join-Path $root 'installer\*') $stage

if (Test-Path $zip) { Remove-Item $zip -Force }
Compress-Archive -Path (Join-Path $stage '*') -DestinationPath $zip
Write-Host "release: $zip ($([Math]::Round((Get-Item $zip).Length / 1MB, 1)) MB)"

if ($Publish) {
    gh release create "v$Version" $zip --title "Wolverine Tool $Version" --notes "Download $name.zip, unzip, run Install.cmd. See README.txt inside."
}
