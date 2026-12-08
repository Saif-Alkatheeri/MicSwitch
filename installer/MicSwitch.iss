; MicSwitch installer (Inno Setup 6) - builds MicSwitch-Setup-<version>.exe
; Installs for the current user only, so NO admin rights are needed.
; Build:  ISCC.exe /DMyAppVersion=1.0.0 installer\MicSwitch.iss
; It expects the published exe in dist\MicSwitch.exe

#ifndef MyAppVersion
  #define MyAppVersion "1.0.0"
#endif

#define MyAppName "MicSwitch"
#define MyAppExe "MicSwitch.exe"
#define MyAppUrl "https://github.com/Saif-Alkatheeri/MicSwitch"

[Setup]
AppId={{B6E5C0A2-4F1D-4C8E-9A57-3D2F6E8B1C40}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}
AppPublisher=MicSwitch
AppPublisherURL={#MyAppUrl}
AppSupportURL={#MyAppUrl}/issues
AppUpdatesURL={#MyAppUrl}/releases
DefaultDirName={localappdata}\Programs\{#MyAppName}
DisableProgramGroupPage=yes
DisableDirPage=auto
PrivilegesRequired=lowest
OutputDir=..\dist
OutputBaseFilename=MicSwitch-Setup-{#MyAppVersion}
SetupIconFile=..\src\MicSwitch\Assets\MicSwitch.ico
UninstallDisplayIcon={app}\{#MyAppExe}
UninstallDisplayName={#MyAppName}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
LicenseFile=..\LICENSE
CloseApplications=yes
RestartApplications=no
VersionInfoVersion={#MyAppVersion}

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; GroupDescription: "Shortcuts:"; Flags: unchecked
Name: "startup"; Description: "Start MicSwitch with Windows"; GroupDescription: "Startup:"

[Files]
Source: "..\dist\MicSwitch.exe"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{userprograms}\{#MyAppName}"; Filename: "{app}\{#MyAppExe}"
Name: "{userdesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExe}"; Tasks: desktopicon

[Registry]
; Same entry the app itself uses for "Start with Windows" (per user, no admin).
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "MicSwitch"; \
    ValueData: """{app}\{#MyAppExe}"" --tray"; Tasks: startup; Flags: uninsdeletevalue

[Run]
Filename: "{app}\{#MyAppExe}"; Parameters: "--show"; Description: "Open MicSwitch now"; Flags: nowait postinstall skipifsilent

[UninstallRun]
Filename: "{cmd}"; Parameters: "/C taskkill /IM {#MyAppExe} /F"; Flags: runhidden; RunOnceId: "StopMicSwitch"

[Code]
// Remove the startup entry even if it was turned on from inside the app.
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usPostUninstall then
  begin
    RegDeleteValue(HKEY_CURRENT_USER, 'Software\Microsoft\Windows\CurrentVersion\Run', 'MicSwitch');
    // Only ask when uninstalling normally (a silent uninstall keeps your settings).
    if (not UninstallSilent) and (MsgBox('Also delete your MicSwitch settings and log?', mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES) then
      DelTree(ExpandConstant('{userappdata}\MicSwitch'), True, True, True);
  end;
end;
