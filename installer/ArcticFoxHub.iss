#define Version GetVersionNumbersString("publish\app\ArcticFoxHub.exe")
#define DisplayVersion Copy(Version, 1, RPos(".", Version) - 1)
[Setup]
AppId=DeekshithMallesh.ArcticFoxHub
AppName=Arctic Fox Hub
AppVersion={#DisplayVersion}
AppPublisher=DeekshithMallesh
AppPublisherURL=https://github.com/DeekshithMallesh/ArcticFoxHub-Releases
AppUpdatesURL=https://github.com/DeekshithMallesh/ArcticFoxHub-Releases/releases/latest
AppMutex=Local\ArcticFoxHub.Running
PrivilegesRequired=lowest
ArchitecturesAllowed=x64os
ArchitecturesInstallIn64BitMode=x64os
MinVersion=10.0.19041
DefaultDirName={localappdata}\Programs\Arctic Fox Hub
DisableDirPage=no
DisableProgramGroupPage=yes
DisableWelcomePage=no
WizardStyle=modern
SetupIconFile=..\ArcticFoxHub\Assets\ArcticFoxHub.ico
UninstallDisplayIcon={app}\ArcticFoxHub.exe
OutputDir=publish
OutputBaseFilename=ArcticFoxHub-Setup-v{#DisplayVersion}
VersionInfoVersion={#Version}
Compression=none

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; Flags: unchecked
Name: "startup"; Description: "Launch Arctic Fox Hub when I sign in to Windows"; Flags: unchecked

[Files]
Source: "publish\app\ArcticFoxHub.exe"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{userprograms}\Arctic Fox Hub"; Filename: "{app}\ArcticFoxHub.exe"; HotKey: "ctrl+alt+f"
Name: "{userdesktop}\Arctic Fox Hub"; Filename: "{app}\ArcticFoxHub.exe"; Tasks: desktopicon
Name: "{userstartup}\Arctic Fox Hub"; Filename: "{app}\ArcticFoxHub.exe"; Tasks: startup

[InstallDelete]
Type: files; Name: "{userstartup}\Arctic Fox Hub.lnk"; Tasks: not startup
Type: files; Name: "{userdesktop}\Arctic Fox Hub.lnk"; Tasks: not desktopicon

[Run]
Filename: "{app}\ArcticFoxHub.exe"; Description: "Launch Arctic Fox Hub"; Flags: nowait postinstall skipifsilent
