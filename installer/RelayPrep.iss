#define AppVersion "0.7.0"

[Setup]
AppId={{43BBD82B-46A5-44FB-BBBC-86F728056711}
AppName=Relay Prep
AppVersion={#AppVersion}
AppPublisher=Relay Prep
AppPublisherURL=https://github.com/swathikiranneduri/relay-prep
DefaultDirName={localappdata}\Programs\Relay Prep
DefaultGroupName=Relay Prep
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
MinVersion=10.0.19041
OutputDir=..\dist
OutputBaseFilename=RelayPrep-Setup-win-x64
SetupLogging=no
WizardStyle=modern
Compression=lzma2
SolidCompression=yes
UninstallDisplayIcon={app}\RelayPrep.exe
SetupIconFile=..\RelayPrep\Assets\RelayPrep.ico

[Files]
Source: "..\dist\publish\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\Relay Prep"; Filename: "{app}\RelayPrep.exe"

[Run]
Filename: "{app}\RelayPrep.exe"; Description: "Launch Relay Prep"; Flags: nowait postinstall skipifsilent
