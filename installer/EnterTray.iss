; Enter Tray installer: per-user, no administrator prompt. Build it with release.ps1.
; The version comes from the built EnterTray.exe, which takes it from EnterTray.cs.
#define AppVersion GetStringFileInfo(AddBackslash(SourcePath) + "..\EnterTray.exe", "ProductVersion")
#if AppVersion == ""
  #error Build EnterTray.exe first (build.ps1).
#endif

; /DInstallerTest builds a copy with its own name and id, so installer tests never touch a real install.
#ifdef InstallerTest
  #define ProductId "EnterTray-Installer-Test"
  #define ProductName "Enter Tray Installer Test"
  #define OutputName "EnterTray-Setup-Test"
  #define InstallFolder "EnterTray-Installer-Test"
#else
  #define ProductId "EnterTray-3F6C2B1E-8A4D-4E57-9C0B-6D2E1A7F5B93"
  #define ProductName "Enter Tray"
  #define OutputName "EnterTray-Setup-" + AppVersion
  #define InstallFolder "EnterTray"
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
; SetProcessDpiAwarenessContext, which Enter Tray calls at start, arrived in Windows 10 1703.
MinVersion=10.0.15063
WizardStyle=modern
SetupIconFile=..\EnterTray.ico
UninstallDisplayIcon={app}\EnterTray.exe
UninstallDisplayName={#ProductName}
OutputDir=..\dist
OutputBaseFilename={#OutputName}
Compression=lzma2
SolidCompression=yes
; The installer closes Enter Tray itself with "EnterTray.exe --exit" (see [Code]).
CloseApplications=no
RestartApplications=no
SetupLogging=yes

[Tasks]
Name: "autostart"; Description: "Start Enter Tray when I sign in to Windows"; Flags: unchecked
Name: "desktopicon"; Description: "Create a desktop shortcut"; Flags: unchecked

[Files]
Source: "..\EnterTray.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\README.md"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\LICENSE"; DestDir: "{app}"; DestName: "LICENSE.txt"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#ProductName}"; Filename: "{app}\EnterTray.exe"; WorkingDir: "{app}"
Name: "{autodesktop}\{#ProductName}"; Filename: "{app}\EnterTray.exe"; WorkingDir: "{app}"; Tasks: desktopicon

[Run]
Filename: "{app}\EnterTray.exe"; Description: "Start Enter Tray now"; Flags: nowait postinstall skipifsilent

[Code]
const
  RunKey = 'Software\Microsoft\Windows\CurrentVersion\Run';
  RunName = 'EnterTray';
  InstanceMutex = 'Local\EnterTray.Instance';
  StartHidden = '--startup';
  StartVisible = '--startup-visible';
  StartMinimized = '--startup-minimized';

var
  WasRunning: Boolean;
  StartupTaskInitialized: Boolean;

function StartupCommand(const Arguments: String): String;
begin
  Result := '"' + ExpandConstant('{app}\EnterTray.exe') + '" ' + Arguments;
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
    ExtractTemporaryFile('EnterTray.exe');
    if not CloseRunningCopy(ExpandConstant('{tmp}\EnterTray.exe')) then
      Result := 'Enter Tray is still running. Exit it from its tray menu, then try again.';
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
    // A silent update puts back the copy it closed; otherwise the last page offers to start it.
    if WasRunning and WizardSilent then
      Exec(ExpandConstant('{app}\EnterTray.exe'), StartHidden, '', SW_SHOWNORMAL, ewNoWait, Code);
  end;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Command: String;
begin
  if CurUninstallStep = usUninstall then begin
    if not CloseRunningCopy(ExpandConstant('{app}\EnterTray.exe')) then
      MsgBox('Enter Tray is still running, so its file may stay behind. Exit it from its tray menu.', mbInformation, MB_OK);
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
