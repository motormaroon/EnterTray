; Mouse Return installer: per-user, no administrator prompt. Build it with release.ps1.
; The version comes from the built MouseReturn.exe, which takes it from MouseReturn.cs.
#define AppVersion GetStringFileInfo(AddBackslash(SourcePath) + "..\MouseReturn.exe", "ProductVersion")
#if AppVersion == ""
  #error Build MouseReturn.exe first (build.ps1).
#endif

; /DInstallerTest builds a copy with its own name and id, so installer tests never touch a real install.
#ifdef InstallerTest
  #define ProductId "MouseReturn-Installer-Test"
  #define ProductName "Mouse Return Installer Test"
  #define OutputName "MouseReturn-Setup-Test"
  #define InstallFolder "MouseReturn-Installer-Test"
#else
  #define ProductId "MouseReturn-3FF15649-53D3-4B67-97D6-1DA565E3F405"
  #define ProductName "Mouse Return"
  #define OutputName "MouseReturn-Setup-" + AppVersion
  #define InstallFolder "MouseReturn"
#endif

[Setup]
AppId={#ProductId}
AppName={#ProductName}
AppVersion={#AppVersion}
AppVerName={#ProductName} {#AppVersion}
VersionInfoVersion={#AppVersion}
DefaultDirName={localappdata}\Programs\{#InstallFolder}
DefaultGroupName={#ProductName}
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
; SetProcessDpiAwarenessContext, which Mouse Return calls at start, arrived in Windows 10 1703.
MinVersion=10.0.15063
WizardStyle=modern
SetupIconFile=..\MouseReturn.ico
UninstallDisplayIcon={app}\MouseReturn.exe
UninstallDisplayName={#ProductName}
OutputDir=..\dist
OutputBaseFilename={#OutputName}
Compression=lzma2
SolidCompression=yes
; The installer closes Mouse Return itself with "MouseReturn.exe --exit" (see [Code]).
CloseApplications=no
RestartApplications=no
SetupLogging=yes

[Tasks]
Name: "autostart"; Description: "Start Mouse Return when I sign in to Windows"; Flags: unchecked
Name: "desktopicon"; Description: "Create a desktop shortcut"; Flags: unchecked

[Files]
Source: "..\MouseReturn.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\README.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\LICENSE"; DestDir: "{app}"; DestName: "LICENSE.txt"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#ProductName}"; Filename: "{app}\MouseReturn.exe"; WorkingDir: "{app}"
Name: "{autodesktop}\{#ProductName}"; Filename: "{app}\MouseReturn.exe"; WorkingDir: "{app}"; Tasks: desktopicon

[Run]
Filename: "{app}\MouseReturn.exe"; Description: "Start Mouse Return now"; Flags: nowait postinstall skipifsilent

[Code]
const
  RunKey = 'Software\Microsoft\Windows\CurrentVersion\Run';
  // Shared with the app (see MouseReturn.cs).
  RunName = 'MouseReturn';
  InstanceMutex = 'Local\MouseReturn.Instance';
  StartHidden = '--startup';
  StartVisible = '--startup-visible';
  StartMinimized = '--startup-minimized';
  // The bar's window title (ButtonWindow in MouseReturn.cs).
  BarTitle = 'Mouse Return';

type
  TWindowRect = record
    Left, Top, Right, Bottom: Integer;
  end;

var
  WasRunning: Boolean;
  RestartArguments: String;
  StartupTaskInitialized: Boolean;

function IsWindowVisible(Wnd: HWND): Boolean;
  external 'IsWindowVisible@user32.dll stdcall';
function GetWindowRect(Wnd: HWND; var Rect: TWindowRect): Boolean;
  external 'GetWindowRect@user32.dll stdcall';

// How the running bar looks now, as the argument that starts it that way: hidden in the tray,
// the full bar, or the small square icon the bar collapses to.
function CurrentBarArguments: String;
var
  Bar: HWND;
  Rect: TWindowRect;
begin
  Result := StartHidden;
  Bar := FindWindowByWindowName(BarTitle);
  if (Bar <> 0) and IsWindowVisible(Bar) then begin
    Result := StartVisible;
    if GetWindowRect(Bar, Rect) and (Rect.Right - Rect.Left < 2 * (Rect.Bottom - Rect.Top)) then
      Result := StartMinimized;
  end;
end;

function StartupCommand(const Arguments: String): String;
begin
  Result := '"' + ExpandConstant('{app}\MouseReturn.exe') + '" ' + Arguments;
end;

function ExistingStartupArguments: String;
var
  Command, Arguments: String;
  ClosingQuote: Integer;
begin
  Result := StartHidden;
  if RegQueryStringValue(HKCU, RunKey, RunName, Command) then begin
    Command := Trim(Command);
    if Copy(Command, 1, 1) = '"' then begin
      ClosingQuote := Pos('"', Copy(Command, 2, Length(Command)));
      if ClosingQuote > 0 then begin
        Arguments := Trim(Copy(Command, ClosingQuote + 2, Length(Command)));
        if (Arguments = StartVisible) or (Arguments = StartMinimized) then
          Result := Arguments;
      end;
    end;
  end;
end;

// Ask the running copy, wherever it was started from, to close, and wait for it.
// The new exe is used, so this works even when the running copy is not in {app}.
function CloseRunningCopy(const Exe: String): Boolean;
var
  Code: Integer;
begin
  if CheckForMutexes(InstanceMutex) and FileExists(Exe) then
    Exec(Exe, '--exit', '', SW_HIDE, ewWaitUntilTerminated, Code);
  Result := not CheckForMutexes(InstanceMutex);
end;

function TasksGiven: Boolean;
var
  I: Integer;
  Argument: String;
begin
  Result := False;
  for I := 1 to ParamCount do begin
    Argument := Uppercase(ParamStr(I));
    if (Pos('/TASKS=', Argument) = 1) or (Pos('/MERGETASKS=', Argument) = 1) then
      Result := True;
  end;
end;

procedure SyncStartupTask;
var
  Command: String;
begin
  // The tray menu can change startup independently of Setup's saved task list.
  if not TasksGiven then
    if RegQueryStringValue(HKCU, RunKey, RunName, Command) and (Trim(Command) <> '') then
      WizardSelectTasks('autostart')
    else
      WizardSelectTasks('!autostart');
end;

procedure CurPageChanged(CurPageID: Integer);
begin
  if (CurPageID = wpSelectTasks) and not StartupTaskInitialized then begin
    SyncStartupTask;
    StartupTaskInitialized := True;
  end;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := '';
  // With no wizard interaction, use the current choice after Setup has loaded its task history.
  if WizardSilent then
    SyncStartupTask;
  WasRunning := CheckForMutexes(InstanceMutex);
  if WasRunning then begin
    RestartArguments := CurrentBarArguments;
    ExtractTemporaryFile('MouseReturn.exe');
    if not CloseRunningCopy(ExpandConstant('{tmp}\MouseReturn.exe')) then
      Result := 'Mouse Return is still running. Exit it from its tray menu, then try again.';
  end;
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  Code: Integer;
begin
  if CurStep = ssPostInstall then begin
    if WizardIsTaskSelected('autostart') then begin
      if not RegWriteStringValue(HKCU, RunKey, RunName, StartupCommand(ExistingStartupArguments)) then
        RaiseException('Could not save the Start with Windows setting.');
    end else
      RegDeleteValue(HKCU, RunKey, RunName);
    // A silent update puts back the copy it closed, showing as it was; otherwise the last page
    // offers to start it.
    if WasRunning and WizardSilent then
      Exec(ExpandConstant('{app}\MouseReturn.exe'), RestartArguments, '', SW_SHOWNORMAL, ewNoWait, Code);
  end;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Command: String;
begin
  if CurUninstallStep = usUninstall then begin
    if not CloseRunningCopy(ExpandConstant('{app}\MouseReturn.exe')) then
      MsgBox('Mouse Return is still running, so its file may stay behind. Exit it from its tray menu.', mbInformation, MB_OK);
    // Remove the startup entry only if it is this install's; a copy elsewhere keeps its own.
    if RegQueryStringValue(HKCU, RunKey, RunName, Command) then begin
      Command := Trim(Command);
      if (CompareText(Command, StartupCommand(StartHidden)) = 0)
        or (CompareText(Command, StartupCommand(StartVisible)) = 0)
        or (CompareText(Command, StartupCommand(StartMinimized)) = 0) then
        RegDeleteValue(HKCU, RunKey, RunName);
    end;
  end;
end;
