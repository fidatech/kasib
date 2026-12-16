; The Windows installer of Kasib: installs for the user (no administrator needed), with shortcuts.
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
OutputDir=..\out
OutputBaseFilename=kasib-setup
SetupIconFile=..\windows\runner\resources\app_icon.ico
UninstallDisplayIcon={app}\kasib.exe
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[Files]
Source: "..\build\windows\x64\runner\Release\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\Kasib"; Filename: "{app}\kasib.exe"
Name: "{autodesktop}\Kasib"; Filename: "{app}\kasib.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\kasib.exe"; Description: "{cm:LaunchProgram,Kasib}"; Flags: nowait postinstall skipifsilent
