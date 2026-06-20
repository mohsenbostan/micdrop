; Inno Setup wizard for MicDrop. Build: iscc installer.iss  (needs Inno Setup 6)
; Produces dist\MicDrop-Setup.exe — a click-through installer with optional
; auto-start at login.

[Setup]
AppName=MicDrop
AppVersion=1.0.0
AppPublisher=mohsenbostan
AppPublisherURL=https://github.com/mohsenbostan/micdrop
DefaultDirName={autopf}\MicDrop
DefaultGroupName=MicDrop
DisableProgramGroupPage=yes
OutputDir=dist
OutputBaseFilename=MicDrop-Setup
SetupIconFile=assets\micdrop.ico
Compression=lzma2
SolidCompression=yes
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=lowest

[Files]
Source: "dist\MicDrop.exe"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\MicDrop"; Filename: "{app}\MicDrop.exe"
Name: "{userdesktop}\MicDrop"; Filename: "{app}\MicDrop.exe"; Tasks: desktopicon

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; Flags: unchecked
Name: "startup"; Description: "Start MicDrop automatically at login"; Flags: unchecked

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; \
  ValueType: string; ValueName: "MicDrop"; ValueData: """{app}\MicDrop.exe"""; \
  Flags: uninsdeletevalue; Tasks: startup

[Run]
Filename: "{app}\MicDrop.exe"; Description: "Launch MicDrop"; Flags: nowait postinstall skipifsilent
