; The Windows installer of Kasib (WinForms): for the user, no administrator needed, with shortcuts.
; It has the AppId of the earlier Windows app, so it replaces it in place.
#define AppVersion GetEnv("KASIB_VERSION")

[Setup]
AppId={{6B9D0C1E-7A44-4B6B-9C1E-5A51B0000001}
AppName=Kasib
AppVersion={#AppVersion}
AppPublisher=Fida Technologies
AppPublisherURL=https://kasib.af
DefaultDirName={localappdata}\Programs\Kasib
DefaultGroupName=Kasib
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
OutputDir=..\..\..\out
OutputBaseFilename=kasib-setup
SetupIconFile=..\Kasib.Desktop\kasib.ico
UninstallDisplayIcon={app}\Kasib.exe
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
CloseApplications=yes

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[InstallDelete]
; the files of the earlier Windows app
Type: filesandordirs; Name: "{app}\data"
Type: files; Name: "{app}\*.dll"

[Files]
Source: "..\..\..\out\app\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\Kasib"; Filename: "{app}\Kasib.exe"
Name: "{autodesktop}\Kasib"; Filename: "{app}\Kasib.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\Kasib.exe"; Description: "{cm:LaunchProgram,Kasib}"; Flags: nowait postinstall skipifsilent
; an update from inside the program installs silently: the program opens again by itself
Filename: "{app}\Kasib.exe"; Flags: nowait; Check: WizardSilent
