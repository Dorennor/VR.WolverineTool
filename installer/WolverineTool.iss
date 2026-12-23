; Wolverine Tool - Inno Setup script.
; Built by installer\Build-Installer.ps1:  ISCC /DAppVersion=X.Y.Z /DSourceDir=<publish folder> /DOutputDir=<folder> WolverineTool.iss
;
; .NET is inside the program folder, nothing else has to be installed. Profiles, settings and logs live in Documents\Wolverine Tool
; and are never touched, neither on install nor on uninstall.

#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif
#ifndef SourceDir
  #define SourceDir "..\dist\publish"
#endif
#ifndef OutputDir
  #define OutputDir "..\dist"
#endif
#define AppName "Wolverine Tool"
#define AppExe "WolverineTool.exe"
#define AppUserModel "Dorennor.WolverineTool"

; Versions up to 0.9.1 were an app package registered from the program folder.
#define OldPackage "LocalDev.WolverineTool"

[Setup]
AppId={{9C5F4C1E-6B7A-4E2B-9A31-3D2F6E8B7A10}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher=Dorennor
AppPublisherURL=https://github.com/Dorennor/VR.WolverineTool
VersionInfoVersion={#AppVersion}.0
DefaultDirName={code:GetDefaultDir}
DisableDirPage=no
DisableProgramGroupPage=yes
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19041
OutputDir={#OutputDir}
OutputBaseFilename=WolverineToolSetup-{#AppVersion}
SetupIconFile=..\src\Assets\app.ico
UninstallDisplayIcon={app}\{#AppExe}
UninstallDisplayName={#AppName}
LicenseFile=..\LICENSE
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
ShowLanguageDialog=auto
SetupLogging=no
CloseApplications=yes

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "uk"; MessagesFile: "compiler:Languages\Ukrainian.isl"

[CustomMessages]
en.DataNote=Your profiles and settings are kept separately in Documents\Wolverine Tool (you can change this in the app's settings).
uk.DataNote=Ваші профілі та налаштування зберігаються окремо, у Документи\Wolverine Tool (це можна змінити в налаштуваннях застосунку).

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

; Left over from versions up to 0.9.1.
[InstallDelete]
Type: files; Name: "{app}\ControllerAPIs.dll"
Type: files; Name: "{app}\ControllerAPIs.winmd"
Type: files; Name: "{app}\CustomGameController.winmd"
Type: files; Name: "{app}\HaileyGameController.dll"
Type: files; Name: "{app}\Microsoft.Windows.SDK.NET.dll"
Type: files; Name: "{app}\WinRT.Runtime.dll"
Type: files; Name: "{app}\AppxManifest.xml"
Type: files; Name: "{app}\microsoft.system.package.metadata\*"
Type: dirifempty; Name: "{app}\microsoft.system.package.metadata"
Type: files; Name: "{app}\app.ico"
Type: files; Name: "{app}\setup\register.ps1"
Type: dirifempty; Name: "{app}\setup"
Type: files; Name: "{app}\Assets\Square150x150Logo.png"
Type: files; Name: "{app}\Assets\Square44x44Logo.png"
Type: files; Name: "{app}\Assets\StoreLogo.png"
Type: dirifempty; Name: "{app}\Assets"

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"; WorkingDir: "{app}"; AppUserModelID: "{#AppUserModel}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; WorkingDir: "{app}"; AppUserModelID: "{#AppUserModel}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#AppExe}"; WorkingDir: "{app}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: postinstall nowait skipifsilent runasoriginaluser

; The app updates itself with /SILENT /UPDATE=1 and comes back afterwards.
Filename: "{app}\{#AppExe}"; WorkingDir: "{app}"; Flags: nowait runasoriginaluser; Check: IsUpdate

[Code]
function IsUpdate: Boolean;
begin
  Result := ExpandConstant('{param:UPDATE|0}') = '1';
end;

function GetDefaultDir(Param: String): String;
begin
  if DirExists('D:\Programs') then
    Result := 'D:\Programs\{#AppName}'
  else
    Result := ExpandConstant('{autopf}\{#AppName}');
end;

{ Take the old app package out of Windows before its files go; only when the program folder still holds one. }
function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Code: Integer;
begin
  Result := '';

  if FileExists(ExpandConstant('{app}\AppxManifest.xml')) then
    ExecAsOriginalUser('powershell.exe', '-NoProfile -ExecutionPolicy Bypass -Command "Get-AppxPackage {#OldPackage} | Remove-AppxPackage"', '', SW_HIDE, ewWaitUntilTerminated, Code);
end;

procedure CurPageChanged(CurPageID: Integer);
begin
  if CurPageID = wpFinished then
    WizardForm.FinishedLabel.Caption := WizardForm.FinishedLabel.Caption + #13#10#13#10 + CustomMessage('DataNote');
end;
