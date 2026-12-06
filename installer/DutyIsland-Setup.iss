; DutyIsland 中文安装包脚本 (Inno Setup 7)
#define MyAppName "DutyIsland"
#define MyAppNameCN "班级值日灵动岛"
#define MyAppVersion "1.0.5"
#define MyAppPublisher "小昊Xauven"
#define MyAppURL "https://zr.xauven.top"
#define MyAppExeName "DutyIsland.exe"
#define SourceDir "D:\item\zr\DutyIsland\publish"

[Setup]
AppId={{A7E3C2D1-5F48-4B9A-8E12-DutyIsland1}}
AppName={#MyAppNameCN}
AppVersion={#MyAppVersion}
AppVerName={#MyAppNameCN} {#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppURL}
AppSupportURL={#MyAppURL}
AppUpdatesURL={#MyAppURL}/#download
DefaultDirName={localappdata}\{#MyAppName}
DefaultGroupName={#MyAppNameCN}
AllowNoIcons=yes
LicenseFile=
OutputDir=D:\item\zr\dist
OutputBaseFilename=DutyIsland-1.0.5-Setup-zh-CN
SetupIconFile=D:\item\zr\DutyIsland\AppIcon.ico
UninstallDisplayIcon={app}\{#MyAppExeName}
UninstallDisplayName={#MyAppNameCN} {#MyAppVersion}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
PrivilegesRequired=lowest
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=6.1
DisableProgramGroupPage=no
ShowLanguageDialog=no
LanguageDetectionMethod=locale

[Languages]
Name: "cn"; MessagesFile: "compiler:Languages\ChineseSimplified.isl"

[CustomMessages]
cn.AppRunning={#MyAppNameCN} 正在运行。请关闭后继续安装。
cn.NetMissing=未检测到 .NET 8 桌面运行时。#13#13本程序需要 .NET 8 桌面运行时才能运行。#13是否现在打开下载页面？#13#13（也可以稍后手动安装：dotnet.microsoft.com/download/dotnet/8.0）
cn.NetDownloadTitle=下载 .NET 8 运行时

[Tasks]
Name: "desktopicon"; Description: "创建桌面快捷方式"; GroupDescription: "快捷方式:"; Flags: unchecked
Name: "startupicon"; Description: "开机自动启动"; GroupDescription: "快捷方式:"; Flags: unchecked

[Files]
Source: "{#SourceDir}\{#MyAppExeName}"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourceDir}\DutyIsland.dll"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourceDir}\DutyIsland.deps.json"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourceDir}\DutyIsland.runtimeconfig.json"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourceDir}\AppIcon.ico"; DestDir: "{app}"; Flags: ignoreversion
; 调试符号非运行必需，不打包
; Source: "{#SourceDir}\DutyIsland.pdb"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\{#MyAppNameCN}"; Filename: "{app}\{#MyAppExeName}"; IconFilename: "{app}\AppIcon.ico"
Name: "{group}\卸载 {#MyAppNameCN}"; Filename: "{uninstallexe}"; IconFilename: "{app}\AppIcon.ico"
Name: "{autodesktop}\{#MyAppNameCN}"; Filename: "{app}\{#MyAppExeName}"; IconFilename: "{app}\AppIcon.ico"; Tasks: desktopicon

[Registry]
; 开机自启：写当前用户的 Run 键（比 userstartup 文件夹更可靠）
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "{#MyAppName}"; ValueData: """{app}\{#MyAppExeName}"""; Flags: uninsdeletevalue; Tasks: startupicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "立即运行 {#MyAppNameCN}"; Flags: nowait postinstall skipifsilent

[Code]
// 检测 .NET 8 桌面运行时是否已安装
function HasDotNet8(): Boolean;
var
  path: String;
  found: Boolean;
begin
  Result := False;
  // 用注册表检测 .NET 8 Runtime
  if RegQueryStringValue(HKLM, 'SOFTWARE\dotnet\Setup\InstalledVersions\x64\sharedhost', 'Version', path) then
  begin
    if CompareText(Copy(path, 1, 1), '8') = 0 then Result := True;
  end;
  // 备份检测路径（32位视图）
  if (not Result) and RegQueryStringValue(HKLM, 'SOFTWARE\WOW6432Node\dotnet\Setup\InstalledVersions\x64\sharedhost', 'Version', path) then
  begin
    if CompareText(Copy(path, 1, 1), '8') = 0 then Result := True;
  end;
  // 检测 dotnet 目录下的 Microsoft.NETCore.App 8.x
  if (not Result) and DirExists(ExpandConstant('{pf}\dotnet\shared\Microsoft.NETCore.App')) then
  begin
    found := FileExists(ExpandConstant('{pf}\dotnet\shared\Microsoft.NETCore.App\8.0.0\.version')) or
             DirExists(ExpandConstant('{pf}\dotnet\shared\Microsoft.NETCore.App\8.0.0'));
    Result := found;
  end;
end;

function InitializeSetup(): Boolean;
var
  ErrCode: Integer;
begin
  Result := True;
  if not HasDotNet8() then
  begin
    if MsgBox(ExpandConstant('{cm:NetMissing}'), mbConfirmation, MB_YESNO) = IDYES then
      ShellExec('open', 'https://dotnet.microsoft.com/download/dotnet/8.0', '', '', SW_SHOWNORMAL, ewNoWait, ErrCode);
  end;
end;

// 安装前检测程序是否在运行
function IsAppRunning(): Boolean;
begin
  Result := False;
end;
