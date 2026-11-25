# Called by the setup (as the original, non-elevated user) after files are copied.
# Ensures the UWP C++ runtime is present and registers the app package from $AppDir.
param(
    [Parameter(Mandatory)] [string]$AppDir,
    [string]$ErrorFile
)
$ErrorActionPreference = 'Stop'
try {
    # Razer's native DLLs link against the UWP C++ runtime (*_APP.dll)
    $vclibs = Get-AppxPackage Microsoft.VCLibs.140.00 | Where-Object { $_.Name -eq 'Microsoft.VCLibs.140.00' -and $_.Architecture -eq 'X64' }
    if (-not $vclibs) {
        $tmp = Join-Path $env:TEMP 'Microsoft.VCLibs.x64.14.00.appx'
        Invoke-WebRequest 'https://aka.ms/Microsoft.VCLibs.x64.14.00.appx' -OutFile $tmp -UseBasicParsing
        try { Add-AppxPackage $tmp } finally { Remove-Item $tmp -Force -ErrorAction SilentlyContinue }
    }

    Get-AppxPackage LocalDev.WolverineTool | Remove-AppxPackage
    Add-AppxPackage -Register (Join-Path $AppDir 'AppxManifest.xml') -ForceApplicationShutdown
    exit 0
}
catch {
    if ($ErrorFile) { $_.Exception.Message | Set-Content -Path $ErrorFile -Encoding UTF8 }
    exit 1
}
