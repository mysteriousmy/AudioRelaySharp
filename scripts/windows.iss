[Setup]
AppId=org.audiorelaysharp.app
AppName=AudioRelaySharp
AppVersion={#AppVersion}
AppVerName=AudioRelaySharp {#AppVersion} ({#AppEdition})
AppPublisher=AudioRelaySharp contributors
AppPublisherURL=https://github.com/mysteriousmy/AudioRelaySharp
AppSupportURL=https://github.com/mysteriousmy/AudioRelaySharp/issues
AppUpdatesURL=https://github.com/mysteriousmy/AudioRelaySharp/releases
DefaultDirName={localappdata}\Programs\AudioRelaySharp
DefaultGroupName=AudioRelaySharp
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
#if AppArch == "arm64"
ArchitecturesAllowed=arm64
ArchitecturesInstallIn64BitMode=arm64
MinVersion=10.0
#else
ArchitecturesAllowed=x64os
ArchitecturesInstallIn64BitMode=x64os
MinVersion=6.1sp1
#endif
WizardStyle=modern
Compression=lzma2
SolidCompression=yes
SetupIconFile=..\assets\relay.ico
UninstallDisplayIcon={app}\AudioRelaySharp.exe
VersionInfoVersion={#AppVersion}.0
VersionInfoDescription=AudioRelaySharp {#AppArch} {#AppEdition} Setup
CloseApplications=yes
RestartApplications=no

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
#if FileExists(CompilerPath + "Languages\ChineseSimplified.isl")
Name: "chinesesimplified"; MessagesFile: "compiler:Languages\ChineseSimplified.isl"
#endif

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "{#AppSource}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\AudioRelaySharp"; Filename: "{app}\AudioRelaySharp.exe"; WorkingDir: "{app}"
Name: "{autodesktop}\AudioRelaySharp"; Filename: "{app}\AudioRelaySharp.exe"; WorkingDir: "{app}"; Tasks: desktopicon

[Run]
Filename: "{app}\AudioRelaySharp.exe"; Description: "{cm:LaunchProgram,AudioRelaySharp}"; Flags: nowait postinstall skipifsilent
