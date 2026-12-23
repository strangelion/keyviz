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
CloseApplications=yes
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

[CustomMessages]
english.KeyvizExitRequired=Keyviz could not close automatically. Exit it from the notification area, then try the installation again.
chinesesimplified.KeyvizExitRequired=无法自动关闭 Keyviz。请从系统托盘退出 Keyviz，然后重试安装。

[Code]
const
  KeyvizMutex = 'Keyviz_Native_SingleInstance_Mutex';
  KeyvizPipe = '\\.\pipe\Keyviz_Native_IPC_Pipe';
  GenericWrite = $40000000;
  OpenExisting = 3;
  SecurityIdentification = $00110000;
  SynchronizeAccess = $00100000;
  WaitObjectSignaled = 0;

function OpenPipe(FileName: String; Access, ShareMode: Cardinal;
  SecurityAttributes: DWORD_PTR; Creation, Flags: Cardinal; Template: THandle): THandle;
  external 'CreateFileW@kernel32.dll stdcall';
function PipeServerProcess(Pipe: THandle; var ProcessId: Cardinal): BOOL;
  external 'GetNamedPipeServerProcessId@kernel32.dll stdcall';
function CurrentProcessId(): Cardinal;
  external 'GetCurrentProcessId@kernel32.dll stdcall';
function SessionOfProcess(ProcessId: Cardinal; var SessionId: Cardinal): BOOL;
  external 'ProcessIdToSessionId@kernel32.dll stdcall';
function OpenRunningProcess(Access: Cardinal; InheritHandle: BOOL; ProcessId: Cardinal): THandle;
  external 'OpenProcess@kernel32.dll stdcall';
function SendPipeBytes(Pipe: THandle; Buffer: AnsiString; Count: Cardinal;
  var Written: Cardinal; Overlapped: DWORD_PTR): BOOL;
  external 'WriteFile@kernel32.dll stdcall';
function CloseNativeHandle(Handle: THandle): BOOL;
  external 'CloseHandle@kernel32.dll stdcall';
function WaitForExit(Handle: THandle; Milliseconds: Cardinal): Cardinal;
  external 'WaitForSingleObject@kernel32.dll stdcall';

function RequestKeyvizExit(Pipe: THandle; var ProcessHandle: THandle): Boolean;
var
  ProcessId, AppSession, SetupSession, Written: Cardinal;
  Command: AnsiString;
begin
  Result := False;
  if not PipeServerProcess(Pipe, ProcessId) then
    Exit;
  if not SessionOfProcess(ProcessId, AppSession) then
    Exit;
  if not SessionOfProcess(CurrentProcessId(), SetupSession) then
    Exit;
  if AppSession <> SetupSession then
    Exit;

  ProcessHandle := OpenRunningProcess(SynchronizeAccess, False, ProcessId);
  if ProcessHandle = 0 then
    Exit;

  Command := '--quit';
  if SendPipeBytes(Pipe, Command, Length(Command), Written, 0) then
    Result := Written = Cardinal(Length(Command));
end;

function StopRunningKeyviz(): Boolean;
var
  Attempt: Integer;
  Pipe, ProcessHandle: THandle;
  CommandSent: Boolean;
begin
  for Attempt := 1 to 30 do
  begin
    if not CheckForMutexes(KeyvizMutex) then
    begin
      Result := True;
      Exit;
    end;

    // Allow a starting instance to finish opening the IPC endpoint.
    Pipe := OpenPipe(KeyvizPipe, GenericWrite, 0, 0, OpenExisting, SecurityIdentification, 0);
    if Pipe <> THandle(-1) then
    begin
      ProcessHandle := 0;
      try
        try
          CommandSent := RequestKeyvizExit(Pipe, ProcessHandle);
        finally
          // EOF tells the app to dispatch the command.
          CloseNativeHandle(Pipe);
        end;
        if CommandSent then
        begin
          Log('Requested a graceful Keyviz shutdown before upgrading.');
          Result := (WaitForExit(ProcessHandle, 10000) = WaitObjectSignaled) and
            (not CheckForMutexes(KeyvizMutex));
          if Result then
            Log('Keyviz exited before the installer replaced files.');
          Exit;
        end;
      finally
        if ProcessHandle <> 0 then
          CloseNativeHandle(ProcessHandle);
      end;
    end;
    Sleep(100);
  end;
  Result := not CheckForMutexes(KeyvizMutex);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := '';
  if not StopRunningKeyviz() then
    Result := CustomMessage('KeyvizExitRequired');
end;
