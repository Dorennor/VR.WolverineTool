# Builds the installer: <OutputDir>\WolverineToolSetup-<version>.exe (Inno Setup, the self-contained program folder inside).
# The version comes from <Version> in Directory.Build.props.
#
# Usage: powershell -ExecutionPolicy Bypass -File installer\Build-Installer.ps1 [-OutputDir <folder>] [-SkipPublish]
#   -OutputDir    default: dist\ in the repo
#   -SkipPublish  use dist\publish as it is
# Needs the Inno Setup compiler (ISCC.exe). If it is missing:  winget install JRSoftware.InnoSetup --scope user
param(
    [string]$OutputDir,
    [switch]$SkipPublish
)

$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $PSScriptRoot
$publish = Join-Path $root 'dist\publish'

if (-not $OutputDir) {
    $OutputDir = Join-Path $root 'dist'
}

$iscc = @(
    "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe",
    "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
    "$env:ProgramFiles\Inno Setup 6\ISCC.exe"
) | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1

if (-not $iscc) {
    throw 'Inno Setup compiler not found. Install it: winget install JRSoftware.InnoSetup --scope user'
}

$version = ([xml](Get-Content -LiteralPath (Join-Path $root 'Directory.Build.props') -Raw)).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1

if (-not $version) {
    throw 'No <Version> found in Directory.Build.props.'
}

if (-not $SkipPublish) {
    if (Test-Path -LiteralPath $publish) {
        Remove-Item -LiteralPath $publish -Recurse -Force
    }

    Write-Host "== publish $version"
    & dotnet publish (Join-Path $root 'src\VR.WolverineTool.csproj') -c Release -p:Platform=x64 --self-contained true -o $publish -v q -nologo

    if ($LASTEXITCODE -ne 0) {
        throw "dotnet publish failed ($LASTEXITCODE)"
    }
}

Write-Host '== installer'
New-Item -ItemType Directory -Force -Path $OutputDir | Out-Null
& $iscc /Q "/DAppVersion=$version" "/DSourceDir=$publish" "/DOutputDir=$OutputDir" (Join-Path $PSScriptRoot 'WolverineTool.iss')

if ($LASTEXITCODE -ne 0) {
    throw "ISCC failed ($LASTEXITCODE)"
}

$setup = Join-Path $OutputDir "WolverineToolSetup-$version.exe"
Write-Host "installer: $setup ($([Math]::Round((Get-Item -LiteralPath $setup).Length / 1MB, 1)) MB)"
