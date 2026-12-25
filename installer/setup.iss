[Setup]
AppId={{7C1E4B2A-9D53-4F6E-A8B1-2E5D9C3F6A47}
AppName=DesktopIsland
AppVersion=0.1.0
AppPublisher=Derspex_Gor
DefaultDirName={localappdata}\Programs\DesktopIsland
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
MinVersion=10.0.17763
DisableProgramGroupPage=yes
OutputDir=..\artifacts
OutputBaseFilename=DesktopIsland-Setup-0.1.0
AppMutex=DesktopIsland.SingleInstance

[Files]
Source: "..\publish\*"; DestDir: "{app}"; Flags: recursesubdirs ignoreversion

[Icons]
Name: "{autoprograms}\DesktopIsland"; Filename: "{app}\DesktopIsland.exe"

[Run]
Filename: "{app}\DesktopIsland.exe"; Description: "Launch DesktopIsland"; Flags: nowait postinstall skipifsilent

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: none; ValueName: "DesktopIsland"; Flags: dontcreatekey uninsdeletevalue
