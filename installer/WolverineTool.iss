; Wolverine Tool — Inno Setup script.
; Built by tools\build-release.ps1:  ISCC /DAppVersion=X.Y.Z /DSourceDir=<layout> /DOutputDir=<dist> WolverineTool.iss
;
; The app is a loose-file registered package (Razer's WinRT DLLs need package identity),
; so setup: copies the files, enables Windows Developer Mode (HKLM, needs admin) and
; registers the package for the ORIGINAL (non-elevated) user. Data in Documents\Wolverine Tool
; is never touched, neither on install nor on uninstall.

#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif
#ifndef SourceDir
  #define SourceDir "..\dist\stage\app"
#endif
#ifndef OutputDir
  #define OutputDir "..\dist"
#endif
#define PackageName "LocalDev.WolverineTool"
#define PackageFamily "LocalDev.WolverineTool_d8ha3mrf4bp1p"

[Setup]
AppId={{9C5F4C1E-6B7A-4E2B-9A31-3D2F6E8B7A10}
AppName=Wolverine Tool
AppVersion={#AppVersion}
AppVerName=Wolverine Tool {#AppVersion}
AppPublisher=LocalDev
VersionInfoVersion={#AppVersion}.0
DefaultDirName={code:GetDefaultDir}
DisableProgramGroupPage=yes
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir={#OutputDir}
OutputBaseFilename=WolverineToolSetup-{#AppVersion}
SetupIconFile=..\src\Assets\app.ico
UninstallDisplayIcon={app}\app.ico
UninstallDisplayName=Wolverine Tool
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
ShowLanguageDialog=auto
CloseApplications=no
SetupLogging=no

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "ukrainian"; MessagesFile: "compiler:Languages\Ukrainian.isl"

[CustomMessages]
english.LaunchApp=Launch Wolverine Tool
ukrainian.LaunchApp=Запустити Wolverine Tool
english.RegisterFailed=Wolverine Tool files were installed, but registering the app with Windows failed:
ukrainian.RegisterFailed=Файли Wolverine Tool встановлено, але зареєструвати застосунок у Windows не вдалося:
english.DataNote=Your profiles and settings are kept separately in Documents\Wolverine Tool (you can change this in the app's settings).
ukrainian.DataNote=Ваші профілі та налаштування зберігаються окремо — у Документи\Wolverine Tool (це можна змінити в налаштуваннях застосунку).

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: recursesubdirs createallsubdirs ignoreversion
Source: "register.ps1"; DestDir: "{app}\setup"; Flags: ignoreversion

[Registry]
; Developer Mode: lets Windows register an app package from a folder.
Root: HKLM; Subkey: "SOFTWARE\Microsoft\Windows\CurrentVersion\AppModelUnlock"; ValueType: dword; ValueName: "AllowDevelopmentWithoutDevLicense"; ValueData: 1

[Icons]
Name: "{autodesktop}\Wolverine Tool"; Filename: "{win}\explorer.exe"; Parameters: "shell:AppsFolder\{#PackageFamily}!App"; IconFilename: "{app}\app.ico"; Tasks: desktopicon

[Run]
Filename: "{win}\explorer.exe"; Parameters: "shell:AppsFolder\{#PackageFamily}!App"; Description: "{cm:LaunchApp}"; Flags: postinstall nowait skipifsilent runasoriginaluser

[Code]
function GetDefaultDir(Param: String): String;
begin
  if DirExists('D:\Programs') then
    Result := 'D:\Programs\Wolverine Tool'
  else
    Result := ExpandConstant('{autopf}\Wolverine Tool');
end;

function PsCommand(const Cmd: String): String;
begin
  Result := '-NoProfile -ExecutionPolicy Bypass -Command "' + Cmd + '"';
end;

{ Close the app and drop any previous registration (dev layout or older version) }
function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  rc: Integer;
begin
  Exec('taskkill.exe', '/F /IM WolverineTool.exe', '', SW_HIDE, ewWaitUntilTerminated, rc);
  ExecAsOriginalUser('powershell.exe', PsCommand('Get-AppxPackage {#PackageName} | Remove-AppxPackage'),
    '', SW_HIDE, ewWaitUntilTerminated, rc);
  Result := '';
end;

{ Register the package for the original user after files + Developer Mode are in place }
procedure CurStepChanged(CurStep: TSetupStep);
var
  rc: Integer;
  errFile: String;
  err: AnsiString;
  ok: Boolean;
begin
  if CurStep = ssPostInstall then
  begin
    errFile := ExpandConstant('{tmp}\register-error.txt');
    ok := ExecAsOriginalUser('powershell.exe',
      '-NoProfile -ExecutionPolicy Bypass -File "' + ExpandConstant('{app}\setup\register.ps1') +
      '" -AppDir "' + ExpandConstant('{app}') + '" -ErrorFile "' + errFile + '"',
      '', SW_HIDE, ewWaitUntilTerminated, rc);
    if (not ok) or (rc <> 0) then
    begin
      if LoadStringFromFile(errFile, err) then
        MsgBox(CustomMessage('RegisterFailed') + #13#10#13#10 + String(err), mbError, MB_OK)
      else
        MsgBox(CustomMessage('RegisterFailed') + ' (exit code ' + IntToStr(rc) + ')', mbError, MB_OK);
    end;
  end;
end;

procedure CurPageChanged(CurPageID: Integer);
begin
  if CurPageID = wpFinished then
    WizardForm.FinishedLabel.Caption := WizardForm.FinishedLabel.Caption + #13#10#13#10 + CustomMessage('DataNote');
end;

{ Uninstall: close the app and unregister the package; data folder stays }
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  rc: Integer;
begin
  if CurUninstallStep = usUninstall then
  begin
    Exec('taskkill.exe', '/F /IM WolverineTool.exe', '', SW_HIDE, ewWaitUntilTerminated, rc);
    Exec('powershell.exe', PsCommand('Get-AppxPackage {#PackageName} | Remove-AppxPackage; ' +
      'Get-AppxPackage -AllUsers {#PackageName} | Remove-AppxPackage -AllUsers'),
      '', SW_HIDE, ewWaitUntilTerminated, rc);
  end;
end;
