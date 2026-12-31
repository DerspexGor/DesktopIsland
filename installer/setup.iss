[Setup]
AppId={{7C1E4B2A-9D53-4F6E-A8B1-2E5D9C3F6A47}
AppName=DesktopIsland
AppVersion=0.2.0
AppPublisher=Derspex_Gor
DefaultDirName={localappdata}\Programs\DesktopIsland
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64
MinVersion=10.0.17763
DisableProgramGroupPage=yes
OutputDir=..\artifacts
OutputBaseFilename=DesktopIsland-Setup-0.2.0
AppMutex=DesktopIsland.SingleInstance
UninstallDisplayIcon={app}\DesktopIsland.exe

[Types]
Name: "full"; Description: "Full installation"
Name: "custom"; Description: "Choose extensions"; Flags: iscustom

[Components]
Name: "app"; Description: "DesktopIsland"; Types: full custom; Flags: fixed
Name: "music"; Description: "Music extension"; Types: full
Name: "docker"; Description: "Docker extension (requires Docker CLI)"; Types: full

[InstallDelete]
Type: filesandordirs; Name: "{app}\Extensions\Music"
Type: filesandordirs; Name: "{app}\Extensions\Docker"

[Files]
Source: "..\publish\*"; DestDir: "{app}"; Components: app; Flags: recursesubdirs ignoreversion
Source: "..\artifacts\official\Extensions\Music\*"; DestDir: "{app}\Extensions\Music"; Components: music; Flags: recursesubdirs ignoreversion
Source: "..\artifacts\official\Extensions\Docker\*"; DestDir: "{app}\Extensions\Docker"; Components: docker; Flags: recursesubdirs ignoreversion

[Icons]
Name: "{autoprograms}\DesktopIsland"; Filename: "{app}\DesktopIsland.exe"

[Run]
Filename: "{app}\DesktopIsland.exe"; Description: "Launch DesktopIsland"; Flags: nowait postinstall skipifsilent

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: none; ValueName: "DesktopIsland"; Flags: dontcreatekey uninsdeletevalue
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run"; ValueType: none; ValueName: "DesktopIsland"; Flags: dontcreatekey uninsdeletevalue

[Code]
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep <> usPostUninstall then
    Exit;

  if SuppressibleMsgBox('Also delete your settings, logs and installed extensions?',
    mbConfirmation, MB_YESNO or MB_DEFBUTTON2, IDNO) <> IDYES then
    Exit;

  DelTree(ExpandConstant('{localappdata}\DesktopIsland'), True, True, True);
  DelTree(ExpandConstant('{%USERPROFILE}\DesktopIsland\Extensions'), True, True, True);
  RemoveDir(ExpandConstant('{%USERPROFILE}\DesktopIsland'));  // только если пуста
end;
