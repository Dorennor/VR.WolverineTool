# Builds the app and assembles a registrable package layout (exe + Razer DLLs + manifest + logos).
#   -Out            target folder (recreated)
#   -SelfContained  bundle the .NET runtime (for release: no .NET install needed)
#   -Version        package version X.Y.Z (default: keep manifest version)
param(
    [Parameter(Mandatory)] [string]$Out,
    [switch]$SelfContained,
    [string]$Version
)
$ErrorActionPreference = 'Stop'
$root  = Split-Path -Parent $PSScriptRoot
$build = Join-Path ([IO.Path]::GetTempPath()) ("wt-build-" + [Guid]::NewGuid().ToString('N'))

Write-Host "== build ($(if ($SelfContained) { 'self-contained' } else { 'framework-dependent' }))"
$sc = if ($SelfContained) { 'true' } else { 'false' }
dotnet publish (Join-Path $root 'src\WolverineTool.csproj') -c Release -o $build --self-contained $sc --nologo -v q
if ($LASTEXITCODE -ne 0) { throw 'build failed' }

Write-Host "== layout -> $Out"
if (Test-Path $Out) { Remove-Item $Out -Recurse -Force }
New-Item -ItemType Directory -Force $Out | Out-Null
Copy-Item (Join-Path $build '*') $Out -Recurse
Copy-Item (Join-Path $root 'native\*') $Out
Copy-Item (Join-Path $root 'package\Assets') (Join-Path $Out 'Assets') -Recurse -Force

$manifest = [IO.File]::ReadAllText((Join-Path $root 'package\AppxManifest.xml'))
if ($Version) {
    $manifest = [regex]::Replace($manifest, '(<Identity [^>]*Version=")[^"]+(")', "`${1}$Version.0`${2}")
}
[IO.File]::WriteAllText((Join-Path $Out 'AppxManifest.xml'), $manifest, [Text.UTF8Encoding]::new($false))
Remove-Item $build -Recurse -Force
