; Party Elephant (派對大象): installer, repair and uninstaller (Inno Setup 6.7+).
;
; Build it with tools\build.ps1 (publishes the server, exports the Godot game, assembles build\app and compiles this
; script into dist\). Compiling by hand:
;   ISCC.exe /DAppVer=0.1.0 /DAppSrc=..\build\app /DIconFile=..\game\assets\branding\app.ico /DOutDir=..\dist installer\PartyElephant.iss
;
; Behaviour, switches and exit codes are documented in docs\INSTALL.md. Summary:
;  - per-machine install (admin) to %ProgramFiles%\PartyElephant; Start-menu shortcut, optional desktop shortcut;
;  - after copying the files, runs the one-time elevated network setup:
;      server\PartyElephant.Server.exe --pe-net-setup install --max-clients 36
;    (hosts.ics probe entries, firewall rules, Mobile Hotspot peer limit; see docs\NETWORK.md §5). A failure is
;    shown on its own page; the install still completes (exit code 21 when silent);
;  - running setup on an installed copy (or "Modify" in Installed apps) shows a maintenance page: Repair / Uninstall;
;  - uninstall refuses while the game runs (offers to close it gracefully), restores the user's own Mobile Hotspot
;    settings if the game left a backup, removes exactly the network changes, removes the program, then asks
;    whether to keep (default) or delete %LOCALAPPDATA%\PartyElephant.

#ifndef AppVer
  #define AppVer "0.0.0"
#endif
#ifndef AppSrc
  #define AppSrc "..\build\app"
#endif
#ifndef IconFile
  #define IconFile "..\game\assets\branding\app.ico"
#endif
#ifndef OutDir
  #define OutDir "..\dist"
#endif
#ifndef OutBase
  #define OutBase "PartyElephant-" + AppVer + "-Setup"
#endif
#ifndef StubGame
  #define StubGame "0"
#endif

; Never change the AppId: Windows and the setup use it to find an existing installation.
#define AppIdGuid "CB83B92F-AC00-4F82-AF93-DA79CD2A5041"
; Player-visible names come from the language files (custom message AppTitle): zh-TW 派對大象, en Party Elephant.
; Older builds used this two-language name for the shortcuts; they are removed on update ([InstallDelete]).
#define LegacyShortcut "派對大象 Party Elephant"
#define ShortcutKey "Software\PartyElephant\Setup"
#define GameExe "PartyElephant.exe"
#define ServerExe "PartyElephant.Server.exe"
#define CachedSetup "PartyElephant-Setup.exe"
#define MaxClients "36"
#define Repo "https://github.com/blhsing/PartyElephant"

[Setup]
AppId={{{#AppIdGuid}}
AppName={cm:AppTitle}
AppVersion={#AppVer}
AppVerName={cm:AppTitle} {#AppVer}
AppPublisher=Ben Hsing
AppPublisherURL={#Repo}
AppSupportURL={#Repo}/issues
AppUpdatesURL={#Repo}/releases
AppCopyright=Copyright (C) 2026 Ben Hsing
AppModifyPath="{app}\setup\{#CachedSetup}" /MAINTENANCE
VersionInfoVersion={#AppVer}
VersionInfoProductName=Party Elephant
VersionInfoProductVersion={#AppVer}
VersionInfoCompany=Ben Hsing
VersionInfoDescription=Party Elephant Setup
DefaultDirName={autopf}\PartyElephant
DisableProgramGroupPage=yes
DisableWelcomePage=no
DirExistsWarning=no
UsePreviousAppDir=yes
UsePreviousTasks=yes
UsePreviousLanguage=yes
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
OutputDir={#OutDir}
OutputBaseFilename={#OutBase}
SetupIconFile={#IconFile}
UninstallDisplayIcon={app}\PartyElephant.ico
; the name the shortcuts got at the first install (kept on repair/update in any language, see ShortcutName)
UninstallDisplayName={code:ShortcutName}
WizardStyle=modern dynamic
WizardImageFile=wizard-large.bmp
WizardSmallImageFile=wizard-small.bmp
WizardImageBackColor=$48161A
Compression=lzma2/max
SolidCompression=yes
SetupLogging=yes
UninstallLogging=yes
SetupMutex=PartyElephantSetupMutex,Global\PartyElephantSetupMutex
CloseApplications=no
RestartApplications=no
ShowLanguageDialog=no
LanguageDetectionMethod=uilanguage
TimeStampsInUTC=yes

[Languages]
; English first = the default when the Windows display language is not Chinese. Every Chinese display language gets
; zh-TW: zh-TW/zh-HK/zh-MO match "zhtw"; zh-CN/zh-SG match "zhtwhans" (same zh-TW text, LanguageID $0804, because
; Inno Setup never matches a Traditional language to a Simplified UI). /LANG=en or /LANG=zhtw forces one.
Name: "en"; MessagesFile: "compiler:Default.isl,lang\PartyElephant.en.isl"
Name: "zhtw"; MessagesFile: "lang\ChineseTraditional.isl,lang\PartyElephant.zh-TW.isl"
Name: "zhtwhans"; MessagesFile: "lang\ChineseTraditional.isl,lang\PartyElephant.zh-TW.isl,lang\PartyElephant.zh-TW-for-Hans-UI.isl"

[Messages]
en.BeveledLabel=Party Elephant {#AppVer}
zhtw.BeveledLabel=派對大象 {#AppVer}
zhtwhans.BeveledLabel=派對大象 {#AppVer}

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[InstallDelete]
; Repair / update: remove every previous program item first so the new copy is exact (user data lives elsewhere).
Type: filesandordirs; Name: "{app}\server"
Type: filesandordirs; Name: "{app}\data_PartyElephant*"
Type: files; Name: "{app}\PartyElephant.exe"
Type: files; Name: "{app}\PartyElephant.console.exe"
Type: files; Name: "{app}\PartyElephant.pck"
Type: files; Name: "{app}\PartyElephant.ico"
; shortcuts of builds before the one-language rule (their name showed both languages)
Type: files; Name: "{autoprograms}\{#LegacyShortcut}.lnk"
Type: files; Name: "{autodesktop}\{#LegacyShortcut}.lnk"

[Files]
Source: "{#AppSrc}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
; One language only: the setup language of the first install (recorded below, so a repair or update in another
; language keeps the same shortcut and the uninstaller, which logs the exact path, removes it).
Name: "{autoprograms}\{code:ShortcutName}"; Filename: "{app}\{#GameExe}"; WorkingDir: "{app}"; IconFilename: "{app}\PartyElephant.ico"; Comment: "{cm:AppShortcutComment}"
Name: "{autodesktop}\{code:ShortcutName}"; Filename: "{app}\{#GameExe}"; WorkingDir: "{app}"; IconFilename: "{app}\PartyElephant.ico"; Comment: "{cm:AppShortcutComment}"; Tasks: desktopicon

[Registry]
Root: HKLM; Subkey: "{#ShortcutKey}"; ValueType: string; ValueName: "ShortcutName"; ValueData: "{code:ShortcutName}"; Flags: uninsdeletekey
Root: HKLM; Subkey: "Software\PartyElephant"; Flags: uninsdeletekeyifempty

[Run]
Filename: "{app}\{#GameExe}"; WorkingDir: "{app}"; Description: "{cm:LaunchProgram,{cm:AppTitle}}"; Flags: nowait postinstall skipifsilent runasoriginaluser

[UninstallDelete]
Type: filesandordirs; Name: "{app}\setup"
Type: filesandordirs; Name: "{app}\server"
Type: filesandordirs; Name: "{app}\data_PartyElephant*"
Type: dirifempty; Name: "{app}"

[Code]
const
  UNINST_KEY = 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{' + '{#AppIdGuid}' + '}_is1';
  GAME_EXE = '{#GameExe}';
  GAME_CONSOLE_EXE = 'PartyElephant.console.exe';
  SERVER_EXE = '{#ServerExe}';
  CACHED_SETUP = '{#CachedSetup}';
  MAX_CLIENTS = '{#MaxClients}';
  STUB_GAME = '{#StubGame}';
  EXIT_NETWORK_FAILED = 21;
  WM_CLOSE = $0010;
  CTRL_C_EVENT = 0;
  GAME_CLOSE_WAIT_MS = 20000;
  SERVER_CLOSE_WAIT_MS = 15000;
  KILL_WAIT_MS = 5000;

type
  TPidArray = array of DWORD;

var
  IsMaint: Boolean;            { an installed copy was found (maintenance page) }
  InstalledVer, InstalledDir, UninstallerPath: String;
  MaintPage: TInputOptionWizardPage;
  NetFailPage: TOutputMsgMemoWizardPage;
  ChoseUninstall: Boolean;
  NetRan, NetOk: Boolean;
  NetExit: Integer;
  CloseTargets: TPidArray;     { used by the EnumWindows callback }
  ClosePosted: Integer;
  ShortcutNameCache: String;   { see ShortcutName }

{ ---------------------------------------------------------------- Win32 }
function EnumWindows(lpEnumFunc: Longword; lParam: Longint): BOOL;
  external 'EnumWindows@user32.dll stdcall';
function GetWindowThreadProcessId(hWnd: HWND; var lpdwProcessId: DWORD): DWORD;
  external 'GetWindowThreadProcessId@user32.dll stdcall';
function IsWindowVisible(hWnd: HWND): BOOL;
  external 'IsWindowVisible@user32.dll stdcall';
function AttachConsole(dwProcessId: DWORD): BOOL;
  external 'AttachConsole@kernel32.dll stdcall';
function FreeConsole: BOOL;
  external 'FreeConsole@kernel32.dll stdcall';
function SetConsoleCtrlHandler(HandlerRoutine: Longword; Add: BOOL): BOOL;
  external 'SetConsoleCtrlHandler@kernel32.dll stdcall';
function GenerateConsoleCtrlEvent(dwCtrlEvent, dwProcessGroupId: DWORD): BOOL;
  external 'GenerateConsoleCtrlEvent@kernel32.dll stdcall';
function GetConsoleProcessList(lpdwProcessList: AnsiString; dwProcessCount: DWORD): DWORD;
  external 'GetConsoleProcessList@kernel32.dll stdcall';
function GetCurrentProcessId: DWORD;
  external 'GetCurrentProcessId@kernel32.dll stdcall';

{ ---------------------------------------------------------------- helpers }
function HasSwitch(const Name: String): Boolean;
var i: Integer;
begin
  Result := False;
  for i := 1 to ParamCount do
    if CompareText(ParamStr(i), '/' + Name) = 0 then Result := True;
end;

function AppDirNow: String;
begin
  if IsUninstaller then Result := ExpandConstant('{app}')
  else Result := RemoveBackslashUnlessRoot(WizardDirValue);
end;

function ServerPath(const Dir: String): String;
begin
  Result := AddBackslash(Dir) + 'server\' + SERVER_EXE;
end;

function NetworkLogPath: String;
begin
  Result := ExpandConstant('{localappdata}\PartyElephant\logs\network-setup.log');
end;

function FileLocked(const FileName: String): Boolean;
var F: TFileStream;
begin
  Result := False;
  if not FileExists(FileName) then Exit;
  try
    F := TFileStream.Create(FileName, fmOpenReadWrite or fmShareExclusive);
    F.Free;
  except
    Result := True;
  end;
end;

procedure AddPid(var A: TPidArray; Pid: DWORD);
var n: Integer;
begin
  n := GetArrayLength(A);
  SetArrayLength(A, n + 1);
  A[n] := Pid;
end;

function PidIn(const A: TPidArray; Pid: DWORD): Boolean;
var i: Integer;
begin
  Result := False;
  for i := 0 to GetArrayLength(A) - 1 do
    if A[i] = Pid then Result := True;
end;

function ExecCapture(const FileName, Params, WorkDir: String; var Code: Integer; var Text: String): Boolean;
var Output: TExecOutput; i: Integer;
begin
  Text := '';
  try
    Result := ExecAndCaptureOutput(FileName, Params, WorkDir, SW_SHOWNORMAL, ewWaitUntilTerminated, Code, Output);
  except
    { output redirection failed (very rare): run it plainly, the program still writes its own log }
    Log('Output capture failed: ' + GetExceptionMessage);
    Result := Exec(FileName, Params, WorkDir, SW_HIDE, ewWaitUntilTerminated, Code);
    if not Result then Text := SysErrorMessage(Code);
    Log(Format('"%s" %s -> exit %d', [FileName, Params, Code]));
    Exit;
  end;
  if not Result then begin
    Text := SysErrorMessage(Code);
    Exit;
  end;
  for i := 0 to GetArrayLength(Output.StdOut) - 1 do Text := Text + Output.StdOut[i] + #13#10;
  for i := 0 to GetArrayLength(Output.StdErr) - 1 do Text := Text + Output.StdErr[i] + #13#10;
  Log(Format('"%s" %s -> exit %d', [FileName, Params, Code]));
  Log(Text);
end;

{ ---------------------------------------------------------------- our own running processes }
{ Finds the game (PartyElephant.exe / .console.exe in Dir) and server (Dir\server\PartyElephant.Server.exe) processes.
  Only processes whose full executable path is inside this installation count; nothing else is ever touched.
  Returns False when WMI could not be queried (then only the file-lock test below is available). }
function FindOurProcesses(const Dir: String; var Game, Server: TPidArray): Boolean;
var Locator, Svc, Items, Item, V: Variant; i, n: Integer; Pid: DWORD; P, GameP, ConsoleP, ServerP: String;
begin
  SetArrayLength(Game, 0);
  SetArrayLength(Server, 0);
  GameP := Lowercase(AddBackslash(Dir) + GAME_EXE);
  ConsoleP := Lowercase(AddBackslash(Dir) + GAME_CONSOLE_EXE);
  ServerP := Lowercase(ServerPath(Dir));
  try
    Locator := CreateOleObject('WbemScripting.SWbemLocator');
    Svc := Locator.ConnectServer('.', 'root\CIMV2');
    Items := Svc.ExecQuery('SELECT ProcessId, ExecutablePath FROM Win32_Process WHERE Name = ''' + GAME_EXE +
      ''' OR Name = ''' + GAME_CONSOLE_EXE + ''' OR Name = ''' + SERVER_EXE + '''');
    n := Items.Count;
    for i := 0 to n - 1 do begin
      Item := Items.ItemIndex(i);
      V := Item.ExecutablePath;
      if VarIsNull(V) or VarIsEmpty(V) then P := '' else P := V;
      P := Lowercase(P);
      Pid := Item.ProcessId;
      if (P = GameP) or (P = ConsoleP) then AddPid(Game, Pid)
      else if P = ServerP then AddPid(Server, Pid);
    end;
    Result := True;
  except
    Log('Process query failed: ' + GetExceptionMessage);
    Result := False;
  end;
end;

function AnyLocked(const Dir: String): Boolean;
begin
  Result := FileLocked(AddBackslash(Dir) + GAME_EXE) or FileLocked(AddBackslash(Dir) + GAME_CONSOLE_EXE) or
            FileLocked(ServerPath(Dir));
end;

function EnumCloseProc(Wnd: HWND; Param: Longint): Longint;
var Pid: DWORD;
begin
  Result := 1;
  Pid := 0;
  GetWindowThreadProcessId(Wnd, Pid);
  if PidIn(CloseTargets, Pid) then
    if IsWindowVisible(Wnd) then begin
      PostMessage(Wnd, WM_CLOSE, 0, 0);
      ClosePosted := ClosePosted + 1;
    end;
end;

{ Asks the game nicely: WM_CLOSE to its visible top-level windows (the game then stops its server, which puts the
  user's hotspot settings back). }
procedure CloseGameWindows(const Game: TPidArray);
begin
  CloseTargets := Game;
  ClosePosted := 0;
  EnumWindows(CreateCallback(@EnumCloseProc), 0);
  Log(Format('Posted WM_CLOSE to %d game window(s)', [ClosePosted]));
end;

function DwordAt(const Buf: AnsiString; Index: Integer): DWORD;
var o: Integer;
begin
  o := Index * 4 + 1;
  Result := Ord(Buf[o]) or (Ord(Buf[o + 1]) shl 8) or (Ord(Buf[o + 2]) shl 16) or (Ord(Buf[o + 3]) shl 24);
end;

{ Ctrl+C to a server left running without the game (ASP.NET Core then shuts down cleanly and restores the hotspot).
  Only sent when every process on that console is ours (the server, our game, this setup), so nothing else that
  happens to share the console (a terminal, another program) can receive it. }
procedure SendCtrlC(Pid: DWORD; const Game, Server: TPidArray);
var Buf: AnsiString; n, i: Integer; Other: DWORD; Ok: Boolean; Me: DWORD;
begin
  Me := GetCurrentProcessId;
  if not AttachConsole(Pid) then begin
    Log(Format('AttachConsole(%d) failed; not sending Ctrl+C', [Pid]));
    Exit;
  end;
  try
    Buf := StringOfChar(#0, 4 * 64);
    n := GetConsoleProcessList(Buf, 64);
    Ok := (n > 0) and (n <= 64);
    for i := 0 to n - 1 do begin
      if not Ok then Break;
      Other := DwordAt(Buf, i);
      if (Other <> Me) and not PidIn(Server, Other) and not PidIn(Game, Other) then begin
        Log(Format('Console of server %d is shared with process %d; not sending Ctrl+C', [Pid, Other]));
        Ok := False;
      end;
    end;
    if Ok then begin
      SetConsoleCtrlHandler(0, True);
      GenerateConsoleCtrlEvent(CTRL_C_EVENT, 0);
      Sleep(300);
      Log(Format('Sent Ctrl+C to server %d', [Pid]));
    end;
  finally
    FreeConsole;
    SetConsoleCtrlHandler(0, False);
  end;
end;

function WaitUntilGone(const Dir: String; ServerToo: Boolean; TimeoutMs: Integer): Boolean;
var Game, Server: TPidArray; Waited: Integer;
begin
  Waited := 0;
  repeat
    FindOurProcesses(Dir, Game, Server);
    Result := (GetArrayLength(Game) = 0) and (not ServerToo or (GetArrayLength(Server) = 0));
    if Result or (Waited >= TimeoutMs) then Exit;
    Sleep(500);
    Waited := Waited + 500;
  until False;
end;

{ True when nothing of this installation is running (any more). Offers a graceful close; force-closing (our own
  processes only, by verified path and PID) needs a second confirmation, or /FORCECLOSEAPPLICATIONS when silent. }
function EnsureAppClosed(const Dir: String): Boolean;
var Game, Server: TPidArray; i, rc, ForceDefault: Integer; QueryOk: Boolean; Secs: String;
begin
  QueryOk := FindOurProcesses(Dir, Game, Server);
  if (GetArrayLength(Game) = 0) and (GetArrayLength(Server) = 0) then begin
    { the file-lock test is only a fallback: Explorer or a virus scanner can hold the exe open for a moment }
    Result := QueryOk or not AnyLocked(Dir);
    if not Result then begin
      Log('Program files are in use but no process could be identified');
      SuppressibleMsgBox(FmtMessage(CustomMessage('AppRunningUnknown'), [Dir]), mbError, MB_OK, IDOK);
    end;
    Exit;
  end;
  Log(Format('Running: %d game process(es), %d server process(es)', [GetArrayLength(Game), GetArrayLength(Server)]));
  if SuppressibleMsgBox(CustomMessage('AppRunning'), mbConfirmation, MB_YESNO, IDYES) <> IDYES then begin
    Result := False;
    Exit;
  end;

  if GetArrayLength(Game) > 0 then begin
    CloseGameWindows(Game);
    WaitUntilGone(Dir, False, GAME_CLOSE_WAIT_MS);
  end;
  { the game normally stops its server on exit; give it time, then ask the server itself }
  if not WaitUntilGone(Dir, True, SERVER_CLOSE_WAIT_MS div 3) then begin
    FindOurProcesses(Dir, Game, Server);
    if GetArrayLength(Game) = 0 then begin
      for i := 0 to GetArrayLength(Server) - 1 do SendCtrlC(Server[i], Game, Server);
      WaitUntilGone(Dir, True, SERVER_CLOSE_WAIT_MS);
    end;
  end;

  FindOurProcesses(Dir, Game, Server);
  if (GetArrayLength(Game) > 0) or (GetArrayLength(Server) > 0) then begin
    if HasSwitch('FORCECLOSEAPPLICATIONS') then ForceDefault := IDYES else ForceDefault := IDNO;
    Secs := IntToStr((GAME_CLOSE_WAIT_MS + SERVER_CLOSE_WAIT_MS) div 1000);
    if SuppressibleMsgBox(FmtMessage(CustomMessage('AppNotClosed'), [Secs]), mbError, MB_YESNO or MB_DEFBUTTON2,
         ForceDefault) = IDYES then begin
      for i := 0 to GetArrayLength(Game) - 1 do
        Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /PID ' + IntToStr(Game[i]), '', SW_HIDE, ewWaitUntilTerminated, rc);
      for i := 0 to GetArrayLength(Server) - 1 do
        Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /PID ' + IntToStr(Server[i]), '', SW_HIDE, ewWaitUntilTerminated, rc);
      Log('Force-closed our own game/server processes');
      WaitUntilGone(Dir, True, KILL_WAIT_MS);
    end;
  end;

  FindOurProcesses(Dir, Game, Server);
  Result := (GetArrayLength(Game) = 0) and (GetArrayLength(Server) = 0) and (QueryOk or not AnyLocked(Dir));
  if not Result then
    SuppressibleMsgBox(CustomMessage('AppStillRunning'), mbError, MB_OK, IDOK);
  if not QueryOk then Log('Note: process query was unavailable');
end;

{ ---------------------------------------------------------------- installed copy }
function ReadUninstallValue(const Name: String; var Value: String): Boolean;
begin
  Result := RegQueryStringValue(HKLM64, UNINST_KEY, Name, Value);
  if not Result then Result := RegQueryStringValue(HKLM32, UNINST_KEY, Name, Value);
end;

procedure DetectInstalled;
begin
  IsMaint := False;
  InstalledVer := '';
  InstalledDir := '';
  UninstallerPath := '';
  if ReadUninstallValue('InstallLocation', InstalledDir) then begin
    InstalledDir := RemoveBackslashUnlessRoot(InstalledDir);
    ReadUninstallValue('DisplayVersion', InstalledVer);
    if ReadUninstallValue('UninstallString', UninstallerPath) then UninstallerPath := RemoveQuotes(UninstallerPath);
    IsMaint := DirExists(InstalledDir);
  end;
  Log(Format('Installed copy: maint=%d dir="%s" version="%s"', [Ord(IsMaint), InstalledDir, InstalledVer]));
end;

{ The shortcut / Installed-apps name, in one language: the one recorded by an earlier install of this build line
  (so repair, update and uninstall always deal with the same shortcut), else this setup's language. }
function ShortcutName(Param: String): String;
begin
  if ShortcutNameCache = '' then begin
    if not RegQueryStringValue(HKLM, '{#ShortcutKey}', 'ShortcutName', ShortcutNameCache) then ShortcutNameCache := '';
    ShortcutNameCache := Trim(ShortcutNameCache);
    if ShortcutNameCache = '' then ShortcutNameCache := CustomMessage('AppTitle');
    Log('Shortcut name: ' + ShortcutNameCache);
  end;
  Result := ShortcutNameCache;
end;

function IsSameVersion: Boolean;
begin
  Result := InstalledVer = '{#AppVer}';
end;

{ ---------------------------------------------------------------- network setup }
function NetExitText(Code: Integer): String;
begin
  case Code of
    1: Result := CustomMessage('NetExit1');
    2: Result := CustomMessage('NetExit2');
    3: Result := CustomMessage('NetExit3');
  else Result := '';
  end;
  if Result <> '' then Result := IntToStr(Code) + ': ' + Result else Result := IntToStr(Code);
end;

procedure RunNetworkSetup;
var Srv, Text: String; Started: Boolean;
begin
  NetRan := True;
  NetOk := False;
  NetExit := -1;
  Srv := ServerPath(ExpandConstant('{app}'));
  WizardForm.StatusLabel.Caption := CustomMessage('NetSetupStatus');
  WizardForm.FilenameLabel.Caption := '';
  if not FileExists(Srv) then begin
    Text := FmtMessage(CustomMessage('NetFailMissingServer'), [Srv]);
    Log(Text);
  end else begin
    Started := ExecCapture(Srv, '--pe-net-setup install --max-clients ' + MAX_CLIENTS, ExtractFileDir(Srv), NetExit, Text);
    if not Started then Text := FmtMessage(CustomMessage('NetFailExec'), [Text])
    else NetOk := NetExit = 0;
  end;
  if NetOk then Log('Network setup OK')
  else begin
    Log('Network setup FAILED, exit ' + IntToStr(NetExit));
    NetFailPage.RichEditViewer.Lines.Text :=
      FmtMessage(CustomMessage('NetFailMessage'), [NetExitText(NetExit), NetworkLogPath]) + #13#10#13#10 + Text;
  end;
end;

procedure CacheSetup;
var Dest: String;
begin
  // "Modify" in Installed apps runs this copy; the uninstaller removes it ([UninstallDelete] app\setup).
  Dest := ExpandConstant('{app}\setup\') + CACHED_SETUP;
  if CompareText(ExpandConstant('{srcexe}'), Dest) = 0 then Exit;
  ForceDirectories(ExtractFileDir(Dest));
  if FileCopy(ExpandConstant('{srcexe}'), Dest, False) then Log('Cached setup at ' + Dest)
  else Log('Could not cache setup at ' + Dest);
end;

{ ---------------------------------------------------------------- setup events }
function InitializeSetup: Boolean;
begin
  Result := True;
  Log('Command line: ' + GetCmdTail);
  DetectInstalled;
end;

procedure InitializeWizard;
var Prompt: String;
begin
  if STUB_GAME = '1' then
    WizardForm.WelcomeLabel2.Caption := WizardForm.WelcomeLabel2.Caption + CustomMessage('StubBuildNotice');

  if IsMaint then begin
    if IsSameVersion then
      Prompt := FmtMessage(CustomMessage('MaintPromptSame'), [InstalledVer, InstalledDir])
    else
      Prompt := FmtMessage(CustomMessage('MaintPromptOther'), [InstalledVer, InstalledDir, '{#AppVer}']);
    MaintPage := CreateInputOptionPage(wpWelcome, CustomMessage('MaintTitle'), CustomMessage('MaintSubtitle'),
      Prompt, True, False);
    if IsSameVersion then MaintPage.Add(CustomMessage('MaintRepair'))
    else MaintPage.Add(FmtMessage(CustomMessage('MaintUpdate'), ['{#AppVer}']));
    MaintPage.Add(CustomMessage('MaintUninstall'));
    MaintPage.Values[0] := True;
  end;

  NetFailPage := CreateOutputMsgMemoPage(wpInstalling, CustomMessage('NetFailTitle'),
    CustomMessage('NetFailSubtitle'), '', '');
end;

function ShouldSkipPage(PageID: Integer): Boolean;
begin
  Result := False;
  if IsMaint and ((PageID = wpSelectDir) or (PageID = wpSelectTasks)) then Result := True;
  if IsMaint and (PageID = wpWelcome) and HasSwitch('MAINTENANCE') then Result := True;
  if (NetFailPage <> nil) and (PageID = NetFailPage.ID) then Result := not NetRan or NetOk;
end;

procedure CurPageChanged(CurPageID: Integer);
begin
  if IsMaint and (CurPageID = wpReady) and IsSameVersion then
    WizardForm.NextButton.Caption := CustomMessage('ButtonRepair');
end;

function NextButtonClick(CurPageID: Integer): Boolean;
var rc: Integer;
begin
  Result := True;
  if IsMaint and (MaintPage <> nil) and (CurPageID = MaintPage.ID) and MaintPage.Values[1] then begin
    Result := False;
    if (UninstallerPath = '') or not FileExists(UninstallerPath) then begin
      MsgBox(FmtMessage(CustomMessage('MaintUninstallerMissing'), [UninstallerPath]), mbError, MB_OK);
      Exit;
    end;
    Log('Maintenance: starting the uninstaller ' + UninstallerPath);
    if Exec(UninstallerPath, '', ExtractFileDir(UninstallerPath), SW_SHOWNORMAL, ewNoWait, rc) then begin
      ChoseUninstall := True;
      WizardForm.Close;
    end else
      MsgBox(SysErrorMessage(rc), mbError, MB_OK);
  end;
end;

procedure CancelButtonClick(CurPageID: Integer; var Cancel, Confirm: Boolean);
begin
  if ChoseUninstall then begin
    Cancel := True;
    Confirm := False;
  end;
end;

function UpdateReadyMemo(Space, NewLine, MemoUserInfoInfo, MemoDirInfo, MemoTypeInfo, MemoComponentsInfo,
  MemoGroupInfo, MemoTasksInfo: String): String;
begin
  Result := '';
  if IsMaint then begin
    if IsSameVersion then Result := CustomMessage('ReadyModeRepair')
    else Result := FmtMessage(CustomMessage('ReadyModeUpdate'), [InstalledVer]);
    Result := Result + NewLine + NewLine;
  end;
  Result := Result + MemoDirInfo;
  if MemoTasksInfo <> '' then Result := Result + NewLine + NewLine + MemoTasksInfo;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := '';
  if DirExists(AppDirNow) and not EnsureAppClosed(AppDirNow) then
    Result := CustomMessage('AppStillRunning');
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssPostInstall then begin
    CacheSetup;
    if HasSwitch('NONETSETUP') then Log('/NONETSETUP: network setup skipped')
    else RunNetworkSetup;
  end;
end;

function GetCustomSetupExitCode: Integer;
begin
  if NetRan and not NetOk then Result := EXIT_NETWORK_FAILED else Result := 0;
end;

{ ---------------------------------------------------------------- uninstall events }
function InitializeUninstall: Boolean;
begin
  Log('Command line: ' + GetCmdTail);
  Result := EnsureAppClosed(ExpandConstant('{app}'));
  if not Result then Log('Uninstall refused: the game is still running');
end;

procedure UninstallNetwork;
var Srv, Text: String; rc: Integer;
begin
  Srv := ServerPath(ExpandConstant('{app}'));
  if not FileExists(Srv) then begin
    Log('Server missing, network uninstall skipped: ' + Srv);
    SuppressibleMsgBox(FmtMessage(CustomMessage('NetUninstNoServer'), [Srv]), mbError, MB_OK, IDOK);
    Exit;
  end;
  UninstallProgressForm.StatusLabel.Caption := CustomMessage('NetUninstStatus');
  { 1. the user's own Mobile Hotspot settings, if a killed game run left its backup (nothing to do otherwise) }
  ExecCapture(Srv, '--pe-net-setup restore-hotspot', ExtractFileDir(Srv), rc, Text);
  { 2. exactly what the setup added (hosts.ics block, firewall rules, WifiMaxPeers, state record) }
  if not ExecCapture(Srv, '--pe-net-setup uninstall', ExtractFileDir(Srv), rc, Text) or (rc <> 0) then
    SuppressibleMsgBox(FmtMessage(CustomMessage('NetUninstFailed'), [NetExitText(rc), NetworkLogPath]) +
      Chr(13) + Chr(10) + Chr(13) + Chr(10) + Text, mbError, MB_OK, IDOK);
end;

procedure AskDeleteUserData;
var Dir: String; Default: Integer;
begin
  Dir := ExpandConstant('{localappdata}\PartyElephant');
  if not DirExists(Dir) then Exit;
  if HasSwitch('KEEPUSERDATA') then begin
    Log('/KEEPUSERDATA: kept ' + Dir);
    Exit;
  end;
  if HasSwitch('DELETEUSERDATA') then Default := IDYES else Default := IDNO;
  if SuppressibleMsgBox(FmtMessage(CustomMessage('DeleteDataPrompt'), [Dir]), mbConfirmation,
       MB_YESNO or MB_DEFBUTTON2, Default) = IDYES then begin
    DelTree(Dir, True, True, True);
    if DirExists(Dir) then
      SuppressibleMsgBox(FmtMessage(CustomMessage('DeleteDataFailed'), [Dir]), mbError, MB_OK, IDOK)
    else
      Log('Deleted user data ' + Dir);
  end else
    Log('Kept user data ' + Dir);
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usUninstall then UninstallNetwork
  else if CurUninstallStep = usPostUninstall then AskDeleteUserData;
end;
