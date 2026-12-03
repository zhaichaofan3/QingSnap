#ifndef AppVersion
  #define AppVersion "1.0.2"
#endif
#ifndef SourceDirectory
  #define SourceDirectory "..\dist\轻截-Windows-x64"
#endif

[Setup]
AppId={{D7495C01-738C-4EBD-B91E-234A6AB7E963}
AppName=轻截 QingSnap
AppVersion={#AppVersion}
AppVerName=轻截 QingSnap {#AppVersion}
AppPublisher=QingSnap
AppCopyright=Copyright (c) 2026 QingSnap
VersionInfoVersion={#AppVersion}.0
VersionInfoDescription=轻截 Windows 安装程序
DefaultDirName={localappdata}\Programs\QingSnap
DefaultGroupName=轻截
DisableProgramGroupPage=yes
DisableWelcomePage=no
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
OutputDir=..\dist
OutputBaseFilename=轻截-安装包-{#AppVersion}-x64
SetupIconFile=..\Assets\QingSnap.ico
UninstallDisplayIcon={app}\QingSnap.exe
UninstallDisplayName=轻截 QingSnap
WizardStyle=modern
WizardImageFile=wizard-large.bmp
WizardSmallImageFile=wizard-small.bmp
WizardImageStretch=yes
Compression=lzma2/ultra64
SolidCompression=yes
LZMANumBlockThreads=2
SetupLogging=yes
CloseApplications=no
RestartApplications=no
AppMutex=Local\QingSnap.Editor.v1,Local\QingSnap.Desktop.v1
SetupMutex=Local\QingSnap.Installer.v1
LicenseFile=..\LICENSE
Uninstallable=yes
UsePreviousAppDir=yes
UsePreviousTasks=yes

[Languages]
Name: "chinesesimp"; MessagesFile: "ChineseSimplified.isl"

[Messages]
WelcomeLabel2=轻一点，截好每一刻。%n%n本向导会安装轻截，提供快捷截图、像素放大、标注、保存和自动复制功能。%n%n收起后仅保留小型托盘程序。已有偏好设置和截图文件会保留。
FinishedLabel=轻截已安装完成。%n%n默认使用 Ctrl + 空格截图；若快捷键被占用，可在偏好设置中更改。%n%n关闭或最小化工作台后，轻截继续在系统托盘待命。

[Tasks]
Name: "desktopicon"; Description: "创建桌面快捷方式"; GroupDescription: "快捷方式："; Flags: checkedonce
Name: "autostart"; Description: "登录 Windows 后自动启动（静默进入托盘）"; GroupDescription: "启动选项："; Flags: unchecked

[Files]
Source: "{#SourceDirectory}\QingSnap.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourceDirectory}\QingSnap.Editor.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourceDirectory}\使用说明.txt"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourceDirectory}\性能优化报告.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourceDirectory}\LICENSE"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourceDirectory}\DOTNET-LICENSE.txt"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourceDirectory}\DOTNET-THIRD-PARTY-NOTICES.txt"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\轻截"; Filename: "{app}\QingSnap.exe"; WorkingDir: "{app}"
Name: "{group}\使用说明"; Filename: "{app}\使用说明.txt"
Name: "{group}\卸载轻截"; Filename: "{uninstallexe}"
Name: "{autodesktop}\轻截"; Filename: "{app}\QingSnap.exe"; WorkingDir: "{app}"; Tasks: desktopicon

[Run]
Filename: "{app}\QingSnap.exe"; Description: "运行轻截"; Flags: nowait postinstall skipifsilent

[Code]
const
  RunKey = 'Software\Microsoft\Windows\CurrentVersion\Run';
  BusyMessage = '请先完成或取消当前截图，并从系统托盘退出轻截，再重试。已有设置和截图会保留。';

function EditorIsRunning: Boolean;
begin
  Result := CheckForMutexes('Local\QingSnap.Editor.v1,Local\QingSnap.Desktop.v1');
end;

function StopTrayHost: Boolean;
var
  HostWindow: HWND;
  Attempt: Integer;
begin
  HostWindow := FindWindowByClassName('QingSnap.NativeHost.v1');
  if HostWindow <> 0 then
    PostMessage(HostWindow, $0010, 0, 0);
  for Attempt := 1 to 100 do
  begin
    if not CheckForMutexes('Local\QingSnap.NativeHost.v1') then
    begin
      Result := True;
      exit;
    end;
    Sleep(50);
  end;
  Result := False;
end;

function StartupCommand: String;
begin
  Result := '"' + ExpandConstant('{app}\QingSnap.exe') + '" --startup';
end;

procedure InitializeWizard;
var
  Value, Parameter: String;
  Index: Integer;
begin
  // Explicit silent-install task choices take precedence over the existing setting.
  for Index := 1 to ParamCount do
  begin
    Parameter := Uppercase(ParamStr(Index));
    if (Pos('/TASKS=', Parameter) = 1) or (Pos('/MERGETASKS=', Parameter) = 1) then
      exit;
  end;
  if RegQueryStringValue(HKCU, RunKey, 'QingSnap', Value) and
     (Pos('qingsnap.exe', Lowercase(Value)) > 0) then
    WizardSelectTasks('autostart')
  else
    WizardSelectTasks('!autostart');
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := '';
  // Never discard an open editor or an unfinished screenshot during an upgrade.
  if EditorIsRunning then
    Result := BusyMessage
  else if not StopTrayHost then
    Result := '轻截仍在运行，请从系统托盘退出后重试安装。';
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  Value: String;
begin
  if CurStep = ssPostInstall then
  begin
    if WizardIsTaskSelected('autostart') then
    begin
      if not RegWriteStringValue(HKCU, RunKey, 'QingSnap', StartupCommand) then
        RaiseException('开机启动设置未能保存。请在轻截的偏好设置中重新开启。');
    end
    else if RegQueryStringValue(HKCU, RunKey, 'QingSnap', Value) and
            (Pos('qingsnap.exe', Lowercase(Value)) > 0) then
      RegDeleteValue(HKCU, RunKey, 'QingSnap');
  end;
end;

function InitializeUninstall: Boolean;
begin
  Result := not EditorIsRunning;
  if not Result then
    SuppressibleMsgBox(BusyMessage, mbInformation, MB_OK, IDOK);
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Value: String;
begin
  if CurUninstallStep = usAppMutexCheck then
  begin
    if not StopTrayHost then
      RaiseException('轻截仍在运行，请从系统托盘退出后重试卸载。');
  end;
  if CurUninstallStep = usUninstall then
  begin
    // A portable copy may own this setting now. Only remove our installed path.
    if RegQueryStringValue(HKCU, RunKey, 'QingSnap', Value) and
       (CompareText(Value, StartupCommand) = 0) then
      RegDeleteValue(HKCU, RunKey, 'QingSnap');
  end;
  // User settings and saved screenshots are deliberately not uninstall targets.
end;
