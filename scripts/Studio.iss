[Setup]
AppId=AgentHarness.Studio
AppName=AgentHarness Studio
AppVersion={#StudioVersion}
AppPublisher=dashwort
DefaultDirName={localappdata}\Programs\AgentHarness Studio
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19041
DisableProgramGroupPage=yes
DisableWelcomePage=no
WizardStyle=modern
SetupIconFile=..\src\AgentHarness.Desktop\Studio.ico
UninstallDisplayIcon={app}\AgentHarness.Desktop.exe
OutputBaseFilename=AgentHarness-Setup
Compression=lzma2/fast
SolidCompression=yes
CloseApplications=no
RestartApplications=no

[Files]
Source: "{#Payload}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{userprograms}\AgentHarness Studio"; Filename: "{app}\AgentHarness.Desktop.exe"

[Run]
Filename: "{app}\AgentHarness.Desktop.exe"; Description: "Launch AgentHarness Studio"; Flags: nowait postinstall skipifsilent
Filename: "{app}\AgentHarness.Desktop.exe"; Parameters: "--updated"; Flags: nowait; Check: IsUpdate

[Code]
function IsUpdate: Boolean;
begin
  Result := ExpandConstant('{param:UPDATEPID|}') <> '';
end;

function OpenProcess(Access: LongWord; Inherit: Boolean; ProcessID: LongWord): THandle;
  external 'OpenProcess@kernel32.dll stdcall';
function WaitForSingleObject(Handle: THandle; Milliseconds: LongWord): LongWord;
  external 'WaitForSingleObject@kernel32.dll stdcall';
function CloseHandle(Handle: THandle): Boolean;
  external 'CloseHandle@kernel32.dll stdcall';

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Handle: THandle;
begin
  Result := '';
  if IsUpdate then begin
    Handle := OpenProcess($00100000, False, StrToIntDef(ExpandConstant('{param:UPDATEPID|0}'), 0));
    if Handle <> 0 then begin
      if WaitForSingleObject(Handle, 30000) <> 0 then
        Result := 'Close AgentHarness Studio and retry the update.';
      CloseHandle(Handle);
    end;
  end;
end;
