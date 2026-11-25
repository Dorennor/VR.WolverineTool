# Wolverine Tool installer.
# Run via Install.cmd (double-click). Lets you pick the install folder,
# enables Windows Developer Mode if needed (one UAC prompt), registers the app
# and starts it. Your data (profiles, settings) is NOT stored here — by default
# it lives in Documents\Wolverine Tool and survives reinstalls.
param(
    [string]$InstallDir,   # skip the folder dialog
    [switch]$NoLaunch
)
$ErrorActionPreference = 'Stop'
$PackageName = 'LocalDev.WolverineTool'
$src = Join-Path $PSScriptRoot 'app'

function Say($msg, $color = 'Gray') { Write-Host $msg -ForegroundColor $color }

Say "`n=== Wolverine Tool installer ===`n" Cyan
if (-not (Test-Path (Join-Path $src 'AppxManifest.xml'))) { throw "Folder 'app' with AppxManifest.xml not found next to install.ps1" }

# ------------------------------------------------------------------ install folder
$existing = Get-AppxPackage $PackageName -ErrorAction SilentlyContinue
if (-not $InstallDir) {
    $defaultParent =
        if ($existing) { Split-Path $existing.InstallLocation -Parent }
        elseif (Test-Path 'D:\Programs') { 'D:\Programs' }
        else { Join-Path $env:LOCALAPPDATA 'Programs' }
    New-Item -ItemType Directory -Force $defaultParent | Out-Null

    Add-Type -AssemblyName System.Windows.Forms
    $dlg = New-Object System.Windows.Forms.FolderBrowserDialog
    $dlg.Description = "Pick where to install Wolverine Tool (e.g. D:\Programs).`nA 'Wolverine Tool' folder will be created inside."
    $dlg.ShowNewFolderButton = $true
    $dlg.SelectedPath = $defaultParent
    Say "Pick the install location in the dialog (suggested: $defaultParent)..."
    $owner = New-Object System.Windows.Forms.Form -Property @{ TopMost = $true }
    if ($dlg.ShowDialog($owner) -ne [System.Windows.Forms.DialogResult]::OK) { Say 'Cancelled.' Yellow; return }
    $InstallDir = $dlg.SelectedPath
}
# always keep the app in its own "Wolverine Tool" folder
if ((Split-Path $InstallDir -Leaf) -ne 'Wolverine Tool') { $InstallDir = Join-Path $InstallDir 'Wolverine Tool' }
Say "Install folder: $InstallDir" White

# ------------------------------------------------------------------ developer mode
$key = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\AppModelUnlock'
$devMode = (Get-ItemProperty $key -ErrorAction SilentlyContinue).AllowDevelopmentWithoutDevLicense
if ($devMode -ne 1) {
    Say 'Enabling Windows Developer Mode (needed to install apps from a folder) - confirm the UAC prompt...' Yellow
    $cmd = "New-Item -Path '$key' -Force | Out-Null; Set-ItemProperty -Path '$key' -Name AllowDevelopmentWithoutDevLicense -Value 1 -Type DWord"
    Start-Process powershell -Verb RunAs -Wait -WindowStyle Hidden -ArgumentList '-NoProfile', '-Command', $cmd
    $devMode = (Get-ItemProperty $key -ErrorAction SilentlyContinue).AllowDevelopmentWithoutDevLicense
    if ($devMode -ne 1) { throw 'Developer Mode was not enabled. Enable it in Settings > System > For developers and run the installer again.' }
    Say 'Developer Mode enabled.' Green
}

# ------------------------------------------------------------------ VC++ runtime (UWP flavour)
if (-not (Get-AppxPackage Microsoft.VCLibs.140.00 | Where-Object { $_.Architecture -eq 'X64' -and $_.Name -eq 'Microsoft.VCLibs.140.00' })) {
    Say 'Installing Microsoft.VCLibs.140.00 (C++ runtime used by Razer''s DLLs)...' Yellow
    $tmp = Join-Path $env:TEMP 'Microsoft.VCLibs.x64.14.00.appx'
    try {
        Invoke-WebRequest 'https://aka.ms/Microsoft.VCLibs.x64.14.00.appx' -OutFile $tmp -UseBasicParsing
        Add-AppxPackage $tmp
    } catch {
        throw "Could not install Microsoft.VCLibs.140.00 automatically: $($_.Exception.Message)`nInstall any app from Microsoft Store (e.g. Razer Controller Setup for Xbox) once and run the installer again."
    }
}

# ------------------------------------------------------------------ copy + register
Get-Process WolverineTool -ErrorAction SilentlyContinue | Stop-Process -Force
if ($existing) {
    Say "Removing previous registration ($($existing.Version))..."
    $existing | Remove-AppxPackage
}
Say 'Copying files...'
New-Item -ItemType Directory -Force $InstallDir | Out-Null
robocopy $src $InstallDir /MIR /NFL /NDL /NJH /NJS /NP | Out-Null
if ($LASTEXITCODE -ge 8) { throw "Copy failed (robocopy code $LASTEXITCODE)" }

Say 'Registering the app...'
Add-AppxPackage -Register (Join-Path $InstallDir 'AppxManifest.xml') -ForceApplicationShutdown
$pkg = Get-AppxPackage $PackageName
Say "`nInstalled Wolverine Tool $($pkg.Version) to $InstallDir" Green
Say 'Find it in the Start menu as "Wolverine Tool".'
Say 'Your data folder: Documents\Wolverine Tool (change it in the app: gear icon > Data folder).'
Say 'To restore a backup: gear icon > Backup > Restore from backup.'

if (-not $NoLaunch) { Start-Process "shell:AppsFolder\$($pkg.PackageFamilyName)!App" }
