#define Version GetVersionNumbersString("publish\app\ArcticFoxHub.exe")
#define DisplayVersion Copy(Version, 1, RPos(".", Version) - 1)
[Setup]
AppId=DeekshithMallesh.ArcticFoxHub
AppName=Arctic Fox
AppVersion={#DisplayVersion}
AppPublisher=DeekshithMallesh
AppPublisherURL=https://github.com/DeekshithMallesh/Arctic_Fox
AppUpdatesURL=https://github.com/DeekshithMallesh/Arctic_Fox/releases/latest
AppMutex=Local\ArcticFoxHub.Running
PrivilegesRequired=lowest
ArchitecturesAllowed=x64os
ArchitecturesInstallIn64BitMode=x64os
MinVersion=10.0.19041
DefaultDirName={localappdata}\Programs\Arctic Fox
DisableDirPage=no
DisableProgramGroupPage=yes
DisableWelcomePage=no
WizardStyle=modern
SetupIconFile=..\ArcticFoxHub\Assets\ArcticFoxHub.ico
UninstallDisplayIcon={app}\ArcticFoxHub.exe
OutputDir=publish
OutputBaseFilename=ArcticFox-Setup-v{#DisplayVersion}
VersionInfoVersion={#Version}
Compression=none

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; Flags: unchecked
Name: "startup"; Description: "Launch Arctic Fox when I sign in to Windows"; Flags: unchecked

[Files]
Source: "publish\app\ArcticFoxHub.exe"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{userprograms}\Arctic Fox"; Filename: "{app}\ArcticFoxHub.exe"; HotKey: "ctrl+alt+f"
Name: "{userdesktop}\Arctic Fox"; Filename: "{app}\ArcticFoxHub.exe"; Tasks: desktopicon
Name: "{userstartup}\Arctic Fox"; Filename: "{app}\ArcticFoxHub.exe"; Tasks: startup

[InstallDelete]
; Remove the previous display name during upgrades.
Type: files; Name: "{userprograms}\Arctic Fox Hub.lnk"
Type: files; Name: "{userdesktop}\Arctic Fox Hub.lnk"
Type: files; Name: "{userstartup}\Arctic Fox Hub.lnk"
Type: files; Name: "{userstartup}\Arctic Fox.lnk"; Tasks: not startup
Type: files; Name: "{userdesktop}\Arctic Fox.lnk"; Tasks: not desktopicon

[Run]
Filename: "{app}\ArcticFoxHub.exe"; Description: "Launch Arctic Fox"; Flags: nowait postinstall skipifsilent
