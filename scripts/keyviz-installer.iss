#ifndef PublishDir
  #error PublishDir must point to the self-contained Windows build.
#endif

#define AppVersion GetFileVersionString(PublishDir + "\Keyviz.exe")

[Setup]
AppId={{97A69C71-1A2C-4D14-8A83-B2AE69DA491B}
AppName=Keyviz Native
AppVersion={#AppVersion}
DefaultDirName={localappdata}\Programs\Keyviz Native
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
UninstallDisplayIcon={app}\Keyviz.exe
SetupIconFile=..\src\Keyviz\Assets\icon.ico
OutputBaseFilename=Keyviz-Native-Setup-x64
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
RestartApplications=no

[Languages]
Name: "chinesesimplified"; MessagesFile: "compiler:Languages\ChineseSimplified.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs
Source: "..\LICENSE"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\Keyviz Native"; Filename: "{app}\Keyviz.exe"; WorkingDir: "{app}"

[Run]
Filename: "{app}\Keyviz.exe"; Description: "{cm:LaunchProgram,Keyviz Native}"; Flags: nowait postinstall skipifsilent
