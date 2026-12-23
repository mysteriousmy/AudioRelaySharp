#if FileExists(AppSource + "\VBCABLE_Driver_Pack46.zip")
#define WithCable
#endif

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
#define Chinese "compiler:Languages\ChineseSimplified.isl"
#elif VER >= 0x06050000
#define Chinese "inno\ChineseSimplified.isl"
#endif
#ifdef Chinese
Name: "chinesesimplified"; MessagesFile: "{#Chinese}"
#endif

#ifdef WithCable
[CustomMessages]
english.CableGroup=VB-Audio donationware · Donations welcome at www.vb-cable.com
english.CableTask=Install VB-CABLE for incoming audio (administrator approval)
english.CableRunning=Installing VB-CABLE and checking audio devices…
english.CableReady=Incoming audio will use CABLE In 16 Ch. Select CABLE Output as the microphone in your voice app.
english.CableWait=Restart Windows, then open AudioRelaySharp to finish selecting CABLE In 16 Ch.
english.CableMissing=VB-CABLE detected without CABLE In 16 Ch. Your route is unchanged. Older drivers only provide CABLE Input.
english.CableCancelled=VB-CABLE setup was cancelled. You can try again under Routing.
english.CableFailed=VB-CABLE could not be configured. Open Routing to retry.
english.CableBusy=AudioRelaySharp is already running. Open Routing in the app to set up VB-CABLE.
english.CableInvalid=The VB-CABLE package is missing or invalid. Download a fresh Windows build to try again.
#ifdef Chinese
chinesesimplified.CableGroup=VB-Audio 捐赠软件 · 欢迎通过 www.vb-cable.com 支持作者
chinesesimplified.CableTask=安装 VB-CABLE 虚拟音频线，用于接收音频（需要管理员授权）
chinesesimplified.CableRunning=正在安装 VB-CABLE 并检查音频设备…
chinesesimplified.CableReady=接收设备已设为 CABLE In 16 Ch。请在语音应用中选择 CABLE Output 作为麦克风。
chinesesimplified.CableWait=请重启 Windows，再打开 AudioRelaySharp 自动切换至 CABLE In 16 Ch。
chinesesimplified.CableMissing=已检测到 VB-CABLE，未找到 CABLE In 16 Ch。旧版驱动仅提供普通输入，已保留原路由。
chinesesimplified.CableCancelled=已取消安装 VB-CABLE。稍后可在「音频路由」中重试。
chinesesimplified.CableFailed=未能配置 VB-CABLE。请在「音频路由」中重试。
chinesesimplified.CableBusy=AudioRelaySharp 正在运行。请在应用的「音频路由」中配置 VB-CABLE。
chinesesimplified.CableInvalid=驱动包缺失或校验失败，请重新下载完整的 Windows 版。
#endif
#endif

[Tasks]
#ifdef WithCable
Name: "vbcable"; Description: "{cm:CableTask}"; GroupDescription: "{cm:CableGroup}"; Flags: checkedonce
#endif
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "{#AppSource}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\AudioRelaySharp"; Filename: "{app}\AudioRelaySharp.exe"; WorkingDir: "{app}"
Name: "{autodesktop}\AudioRelaySharp"; Filename: "{app}\AudioRelaySharp.exe"; WorkingDir: "{app}"; Tasks: desktopicon

[Run]
Filename: "{app}\AudioRelaySharp.exe"; Description: "{cm:LaunchProgram,AudioRelaySharp}"; Flags: nowait postinstall skipifsilent

#ifdef WithCable
[Code]
var
  CableMessage: String;

procedure CurStepChanged(CurStep: TSetupStep);
var
  ResultCode: Integer;
begin
  if (CurStep <> ssPostInstall) or WizardSilent or not WizardIsTaskSelected('vbcable') then Exit;

  { Keep per-user settings in the installing user's profile. Only the vendor
    executable requests elevation, just as it does from the Audio routing page. }
  WizardForm.StatusLabel.Caption := CustomMessage('CableRunning');
  WizardForm.FilenameLabel.Caption := '';
  CableMessage := CustomMessage('CableFailed');
  if Exec(ExpandConstant('{app}\AudioRelaySharp.exe'), '--install-vb-cable',
          ExpandConstant('{app}'), SW_HIDE, ewWaitUntilTerminated, ResultCode) then
  begin
    case ResultCode of
      0: CableMessage := CustomMessage('CableReady');
      2: CableMessage := CustomMessage('CableCancelled');
      3: CableMessage := CustomMessage('CableWait');
      4: CableMessage := CustomMessage('CableMissing');
      5: CableMessage := CustomMessage('CableInvalid');
      6: CableMessage := CustomMessage('CableBusy');
    end;
  end;
  Log(Format('VB-CABLE setup result %d', [ResultCode]));
end;

procedure CurPageChanged(CurPageID: Integer);
begin
  if (CurPageID = wpFinished) and (CableMessage <> '') then
    WizardForm.FinishedLabel.Caption := CableMessage;
end;
#endif
