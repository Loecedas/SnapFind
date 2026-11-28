; SnapFind single-edition Inno Setup script.
; Usage (called by scripts/build.ps1, publish dir is a temp staging folder):
;   ISCC.exe /DAppVersion=<version> /DPublishDir="<publish dir>" /O"releases\installers" src\setup.iss

#ifndef AppVersion
; 默认占位；实际版本由 scripts/build.ps1 通过 /DAppVersion 注入，避免与 csproj 版本漂移。
#define AppVersion "0.0.0"
#endif

#ifndef PublishDir
#define PublishDir "bin\Release\net8.0-windows10.0.19041.0\win-x64\publish"
#endif

; 语系模型打包开关（对应 csproj 的 IncludeScriptModels）：
;   "false"（默认，在线精简包）：7 个 PP-OCRv5 语系 onnx 与词典不打入安装包，首次用到对应语系时由设置页按需下载；
;   "true"（离线完整包）：随包带上全部语系模型，断网可用。由 scripts\build.ps1 -Full 经 /DIncludeScriptModels=true 注入。
#ifndef IncludeScriptModels
#define IncludeScriptModels "false"
#endif

[Setup]
AppId=SnapFind
AppName=SnapFind
AppVersion={#AppVersion}
AppPublisher=SnapFind Developer
DefaultDirName={localappdata}\SnapFind
DefaultGroupName=SnapFind
DisableProgramGroupPage=yes
DisableDirPage=no
UsePreviousAppDir=yes
UsePreviousTasks=yes
CloseApplications=yes
RestartApplications=yes
PrivilegesRequired=lowest
; 注意：这里故意不使用 AppMutex。
; 自动更新的时序是「旧进程启动安装包 → 旧进程退出」，安装包启动瞬间单实例互斥体往往还没释放；
; 而 AppMutex 在 /SILENT + /SUPPRESSMSGBOXES 下会把「程序正在运行」对话框默认当成“取消”，
; 导致更新静默失败（用户看到：点更新 → 程序关了 → 什么都没发生）。
; 改为在 [Code] 的 InitializeSetup 里主动等待互斥体释放，见下方 WaitForRunningApp。
#ifndef OutputSuffix
#define OutputSuffix ""
#endif
OutputBaseFilename=SnapFindSetup_v{#AppVersion}{#OutputSuffix}
Compression=lzma2/ultra
SolidCompression=yes
WizardStyle=modern
UninstallDisplayIcon={app}\SnapFind.exe

[Languages]
Name: "chinesesimplified"; MessagesFile: "compiler:Languages\ChineseSimplified.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[CustomMessages]
chinesesimplified.StartupProgram=开机自启动 SnapFind
chinesesimplified.OtherTasks=其他任务
chinesesimplified.AppStillRunning=SnapFind 仍在运行，安装程序将先关闭它再继续。是否继续安装？
english.StartupProgram=Start SnapFind on Windows startup
english.OtherTasks=Other tasks
english.AppStillRunning=SnapFind is still running. Setup will close it before continuing. Continue?

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"
Name: "startup"; Description: "{cm:StartupProgram}"; GroupDescription: "{cm:OtherTasks}"

[InstallDelete]
; ── 升级清理：旧「Paddle 版」把运行库平铺在 {app}\libs 根目录（约 250–300MB），
;    新版固定在 {app}\libs\paddle，旧文件既不会被识别也不会被加载，留着只是白占空间。
;    新布局下 libs 根目录只会存在 rapid / paddle 两个子目录，因此这里删除是安全的。
Type: files; Name: "{app}\libs\*.dll"
Type: filesandordirs; Name: "{app}\libs\inference"
; lite 包已不再投放、代码也不再引用的旧模型与词典（旧版会残留约 10MB）
Type: files; Name: "{app}\libs\rapid\rapid_models\ch_PP-OCRv4_rec_mobile.onnx"
Type: files; Name: "{app}\libs\rapid\rapid_models\ppocr_keys.txt"
; 旧版卸载器：AppId 从 SnapFind-Paddle / SnapFind-Rapid 变更后旧卸载器会变成孤儿文件，
; 且会让新安装的卸载器被迫改名 unins001.exe。先删掉，新卸载器即可沿用 unins000.exe。
Type: files; Name: "{app}\unins000.exe"
Type: files; Name: "{app}\unins000.dat"
Type: files; Name: "{app}\unins000.msg"
; 旧版快捷方式名称带版本后缀（SnapFind Paddle / SnapFind Rapid），升级后由新的 SnapFind 快捷方式接替
Type: files; Name: "{group}\SnapFind Paddle.lnk"
Type: files; Name: "{group}\SnapFind Rapid.lnk"
Type: files; Name: "{userdesktop}\SnapFind Paddle.lnk"
Type: files; Name: "{userdesktop}\SnapFind Rapid.lnk"

[Files]
Source: "{#PublishDir}\SnapFind.exe"; DestDir: "{app}"; Flags: ignoreversion
#if IncludeScriptModels == "true"
; 离线完整包：保留 staging 目录中的全部 rapid 运行库与模型（含 7 个语系模型）。
Source: "{#PublishDir}\libs\rapid\*"; DestDir: "{app}\libs\rapid"; Flags: recursesubdirs createallsubdirs ignoreversion
#else
; 在线精简包：再排除一层语系模型（与发布暂存目录的 IncludeScriptModels=false 双保险），主链路 det/cls/rec/v6 字典仍内置。
Source: "{#PublishDir}\libs\rapid\*"; DestDir: "{app}\libs\rapid"; Excludes: "rapid_models\*_PP-OCRv5_rec_mobile.onnx;rapid_models\ppocrv5_*_dict.txt;rapid_models\ch_PP-OCRv4_rec_mobile.onnx;rapid_models\ppocr_keys.txt"; Flags: recursesubdirs createallsubdirs ignoreversion
#endif

[Icons]
Name: "{group}\SnapFind"; Filename: "{app}\SnapFind.exe"; WorkingDir: "{app}"
; 桌面快捷方式：勾选了任务，或用户旧版就有桌面图标（升级时不能悄悄弄丢）时创建
Name: "{autodesktop}\SnapFind"; Filename: "{app}\SnapFind.exe"; WorkingDir: "{app}"; Check: ShouldCreateDesktopIcon

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "SnapFind"; ValueData: """{app}\SnapFind.exe"""; Tasks: startup; Flags: uninsdeletevalue

[Run]
Filename: "{app}\SnapFind.exe"; Description: "{cm:LaunchProgram,SnapFind}"; Flags: nowait postinstall skipifsilent

[UninstallDelete]
Type: filesandordirs; Name: "{app}\cache"
Type: filesandordirs; Name: "{app}\libs\paddle"

[Code]
const
  SnapFindMutexName = 'SnapFind-SingleInstance-Mutex-Key';

var
  LegacyDesktopIcon: Boolean;

{ ── 旧双版本（SnapFind Paddle / SnapFind Rapid）迁移 ───────────────────────── }

{ 旧版 AppId 变更前的安装目录：优先取 InstallLocation，缺失时退回解析 UninstallString。 }
function ReadLegacyInstallDir(const SubKey: string): string;
var
  Value: string;
begin
  Result := '';
  Value := '';
  if RegQueryStringValue(HKCU, SubKey, 'InstallLocation', Value) and (Value <> '') then
  begin
    Value := RemoveBackslashUnlessRoot(Value);
    if DirExists(Value) then
    begin
      Result := Value;
      Exit;
    end;
  end;

  Value := '';
  if RegQueryStringValue(HKCU, SubKey, 'UninstallString', Value) and (Value <> '') then
  begin
    Value := RemoveQuotes(Value);
    Value := ExtractFileDir(Value);
    if DirExists(Value) then
      Result := Value;
  end;
end;

function GetLegacyInstallDir(): string;
begin
  Result := ReadLegacyInstallDir('Software\Microsoft\Windows\CurrentVersion\Uninstall\SnapFind-Paddle_is1');
  if Result = '' then
    Result := ReadLegacyInstallDir('Software\Microsoft\Windows\CurrentVersion\Uninstall\SnapFind-Rapid_is1');
end;

function HasLegacyDesktopIcon(): Boolean;
begin
  Result := FileExists(ExpandConstant('{userdesktop}\SnapFind Paddle.lnk')) or
            FileExists(ExpandConstant('{userdesktop}\SnapFind Rapid.lnk'));
end;

{ 桌面图标任务 + 旧版已有桌面图标（升级时保留用户的桌面习惯） }
function ShouldCreateDesktopIcon(): Boolean;
begin
  Result := WizardIsTaskSelected('desktopicon') or LegacyDesktopIcon;
end;

{ ── 等待单实例互斥体释放 ──────────────────────────────────────────────── }

{ 自动更新时旧进程先启动安装包再退出，静默模式必须等它真正退出，否则文件被占用 / 提示框被当成取消。 }
function WaitForRunningApp(): Boolean;
var
  Attempts: Integer;
begin
  Result := True;
  { 静默（自动更新）：最多等约 12 秒；交互（用户手动双击）：最多等约 2 秒后询问 }
  if WizardSilent then
    Attempts := 60
  else
    Attempts := 10;

  while Attempts > 0 do
  begin
    if not CheckForMutexes(SnapFindMutexName) then
      Exit;
    Sleep(200);
    Attempts := Attempts - 1;
  end;

  if WizardSilent then
    Exit; { 仍占用：交给 CloseApplications / Restart Manager 处理，不要静默取消 }

  Result := MsgBox(ExpandConstant('{cm:AppStillRunning}'), mbError, MB_OKCANCEL) = IDOK;
end;

function InitializeSetup(): Boolean;
begin
  Result := WaitForRunningApp();
end;

{ 旧版安装目录继承：只有“本 AppId 尚未安装过”时才接管旧版目录，
  这样自定义安装目录的用户能原地升级，不会多出一份程序、也不会更新不到。 }
procedure InitializeWizard();
var
  Dir: string;
begin
  LegacyDesktopIcon := HasLegacyDesktopIcon();

  if Pos('/DIR', Uppercase(GetCmdTail)) > 0 then Exit;
  if RegKeyExists(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Uninstall\SnapFind_is1') then Exit;

  Dir := GetLegacyInstallDir();
  if Dir <> '' then
    WizardForm.DirEdit.Text := Dir;
end;

{ ── 旧版卸载项清理 ────────────────────────────────────────────────────── }

{ 旧 Paddle 用户识别：卸载项删掉之前先落一个标记，新程序启动时据此提示重新下载运行库。 }
procedure MarkLegacyPaddleUser();
var
  MarkerPath: string;
begin
  if not RegKeyExists(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Uninstall\SnapFind-Paddle_is1') then Exit;
  MarkerPath := ExpandConstant('{app}\cache\legacy-paddle.migration');
  ForceDirectories(ExtractFileDir(MarkerPath));
  SaveStringToFile(MarkerPath, 'paddle', False);
end;

procedure DeleteLegacyUninstallEntry(const SubKey: string);
begin
  if RegKeyExists(HKCU, SubKey) then
    RegDeleteKeyIncludingSubkeys(HKCU, SubKey);
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssInstall then
  begin
    MarkLegacyPaddleUser();
    DeleteLegacyUninstallEntry('Software\Microsoft\Windows\CurrentVersion\Uninstall\SnapFind-Rapid_is1');
    DeleteLegacyUninstallEntry('Software\Microsoft\Windows\CurrentVersion\Uninstall\SnapFind-Paddle_is1');
  end;
end;
