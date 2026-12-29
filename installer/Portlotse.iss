; Inno Setup script. Built by .github/scripts/package.ps1, which passes AppVersion, NumericVersion, SourceFolder,
; OutputFolder and OutputName.

#define AppName "Portlotse"
#define AppExe "Portlotse.exe"
#define RepositoryUrl "https://github.com/maxt1907/Portlotse"
; Identifies the app for upgrades and in winget. Never change it.
#define Id "{8D1F6C52-3B7E-4E0B-9C55-6A2B8F4D7E13}"

[Setup]
AppId={{#Id}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher=Portlotse contributors
AppPublisherURL={#RepositoryUrl}
AppSupportURL={#RepositoryUrl}/issues
AppUpdatesURL={#RepositoryUrl}/releases
VersionInfoVersion={#NumericVersion}

; Per user, never asks for administrator rights.
PrivilegesRequired=lowest
DefaultDirName={localappdata}\Programs\{#AppName}
DisableDirPage=yes
DisableProgramGroupPage=yes

ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763

; Fallback for whatever still uses the files after "--exit" (see PrepareToInstall).
CloseApplications=force
RestartApplications=no

LicenseFile=..\LICENSE
SetupIconFile=..\assets\app-icon.ico
UninstallDisplayIcon={app}\{#AppExe}
UninstallDisplayName={#AppName}
WizardStyle=modern dynamic
ShowLanguageDialog=auto
Compression=lzma2/max
SolidCompression=yes
OutputDir={#OutputFolder}
OutputBaseFilename={#OutputName}

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "de"; MessagesFile: "compiler:Languages\German.isl"

[CustomMessages]
en.StartWithWindows=Start Portlotse with Windows (in the tray)
de.StartWithWindows=Portlotse mit Windows starten (im Infobereich)

en.NoticeTitle=Please note
en.NoticeDescription=Read this before you install Portlotse.
en.NoticeAi=Portlotse is 100 % AI-generated. It is provided as is, without warranty of any kind. Use it at your own risk.
en.NoticeIndependent=Portlotse is an independent project. It is not affiliated with Microsoft or usbipd-win.
en.NoticeUsbipd=Portlotse requires usbipd-win 5.0 or later. If it is missing, Portlotse offers to install it when it starts.
de.NoticeTitle=Bitte beachten
de.NoticeDescription=Lies das, bevor du Portlotse installierst.
de.NoticeAi=Portlotse ist zu 100 % KI-generiert. Es wird so bereitgestellt, wie es ist, ohne jede Gewährleistung. Die Nutzung erfolgt auf eigene Gefahr.
de.NoticeIndependent=Portlotse ist ein unabhängiges Projekt. Es steht in keiner Verbindung zu Microsoft oder usbipd-win.
de.NoticeUsbipd=Portlotse benötigt usbipd-win 5.0 oder neuer. Fehlt es, bietet Portlotse beim Start an, es zu installieren.

[Tasks]
; Only for a new installation: afterwards, the setting in the app decides.
Name: "autostart"; Description: "{cm:StartWithWindows}"; Flags: unchecked; Check: IsNewInstallation

[Files]
Source: "{#SourceFolder}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{userprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"

[Registry]
; The same entry as the setting in the app (RegistryAutostartService). Removed in CurUninstallStepChanged.
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "{#AppName}"; ValueData: """{app}\{#AppExe}"" --minimized"; Tasks: autostart

[Run]
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent
; The update in the app (UpdateInstaller) passes /RELAUNCH=1. Other silent installations do not start the app.
Filename: "{app}\{#AppExe}"; Flags: nowait skipifnotsilent; Check: IsRelaunchRequested

[Code]
const
  RunKey = 'Software\Microsoft\Windows\CurrentVersion\Run';
  UninstallKey = 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{#Id}_is1';

function IsNewInstallation: Boolean;
begin
  Result := not RegKeyExists(HKEY_CURRENT_USER, UninstallKey);
end;

function IsRelaunchRequested: Boolean;
begin
  Result := ExpandConstant('{param:RELAUNCH|0}') = '1';
end;

{ After the license. Silent installations (winget, the update in the app) show neither. }
procedure InitializeWizard;
var
  Gap: String;
begin
  Gap := #13#10#13#10;
  CreateOutputMsgPage(wpLicense, CustomMessage('NoticeTitle'), CustomMessage('NoticeDescription'),
    CustomMessage('NoticeAi') + Gap + CustomMessage('NoticeIndependent') + Gap + CustomMessage('NoticeUsbipd'));
end;

{ Ends Portlotse like "Exit" in its tray menu, so it saves its settings. }
procedure ExitRunningApp;
var
  ResultCode: Integer;
begin
  if FileExists(ExpandConstant('{app}\{#AppExe}')) then
    if not Exec(ExpandConstant('{app}\{#AppExe}'), '--exit', '', SW_HIDE, ewWaitUntilTerminated, ResultCode) then
      Log('Could not run {#AppExe} --exit: ' + SysErrorMessage(ResultCode))
    else
      Log(Format('{#AppExe} --exit returned %d', [ResultCode]));
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  ExitRunningApp;
  Result := '';
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Command: String;
begin
  if CurUninstallStep = usUninstall then
  begin
    ExitRunningApp;

    { Also if it was turned on in the app, but not if it belongs to a portable copy. }
    if RegQueryStringValue(HKEY_CURRENT_USER, RunKey, '{#AppName}', Command)
      and (Pos(Lowercase(ExpandConstant('{app}\{#AppExe}')), Lowercase(Command)) > 0) then
      RegDeleteValue(HKEY_CURRENT_USER, RunKey, '{#AppName}');
  end;
end;
