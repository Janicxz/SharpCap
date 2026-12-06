; Compile with Build-Installer.ps1 using the verified win-x64 publish directory.
#ifndef PublishDir
  #error "PublishDir must be set by Build-Installer.ps1"
#endif
#ifndef OutputDir
  #error "OutputDir must be set by Build-Installer.ps1"
#endif
#ifndef BuildNumber
  #error "BuildNumber must be set by Build-Installer.ps1"
#endif
#ifndef ProductIdentity
  #define ProductIdentity "Janicxz.SharpCap"
#endif
#ifndef ProductName
  #define ProductName "SharpCap"
#endif

[Setup]
AppId={#ProductIdentity}
AppName={#ProductName}
AppVersion=build-{#BuildNumber}
AppPublisher=Janicxz
AppPublisherURL=https://github.com/Janicxz/SharpCap
AppSupportURL=https://github.com/Janicxz/SharpCap/issues
AppUpdatesURL=https://github.com/Janicxz/SharpCap/releases
DefaultDirName={localappdata}\Programs\Janicxz\{#ProductName}
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
DisableProgramGroupPage=yes
AllowNoIcons=no
DirExistsWarning=auto
UsePreviousAppDir=yes
UninstallDisplayIcon={app}\SharpCap.exe
CloseApplications=yes
RestartApplications=no
OutputDir={#OutputDir}
OutputBaseFilename=SharpCap-Windows-x64-Setup
Compression=lzma2/fast
SolidCompression=yes
WizardStyle=modern

[Files]
; Private self-contained app files. The stable executable path preserves existing links
; across upgrades. Do not glob-delete an installation directory on upgrade or uninstall.
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{userprograms}\Janicxz\{#ProductName}"; Filename: "{app}\SharpCap.exe"; WorkingDir: "{app}"

[Code]
const
  RunKey = 'Software\Microsoft\Windows\CurrentVersion\Run';
  ExplorerBase = 'Software\Classes\SystemFileAssociations\';
  ExplorerVerb = '{#ProductIdentity}.OpenImage';
  OwnerValue = 'SharpCapOwner';
  OwnerMarker = '{#ProductIdentity}.OpenImage.v1';

function RegGetValueW(RootKey: Cardinal; SubKey, ValueName: String; Flags: Cardinal;
  DataType, Data: Cardinal; var Size: Cardinal): Longint;
  external 'RegGetValueW@advapi32.dll stdcall uninstallonly';

function ExactStringValue(const Key, Name, Expected: String): Boolean;
var
  Value: String;
  Size: Cardinal;
begin
  { RegQueryStringValue accepts REG_EXPAND_SZ. Require REG_SZ as written by SharpCap.
    RRF_NOEXPAND | RRF_RT_REG_SZ | RRF_SUBKEY_WOW6464KEY, matching the x64 application view. }
  Size := 0;
  Result := False;
  if RegGetValueW($80000001, Key, Name, $10010002, 0, 0, Size) <> 0 then
    Exit;
  if Size <> (Length(Expected) + 1) * 2 then Exit;
  if not RegQueryStringValue(HKCU64, Key, Name, Value) then
    Exit;
  Result := Value = Expected;
end;

procedure RemoveOwnedExplorerVerb(const Extension, Exe: String);
var
  Key, CommandKey: String;
  Names: TArrayOfString;
  I: Integer;
begin
  Key := ExplorerBase + Extension + '\shell\' + ExplorerVerb;
  CommandKey := Key + '\command';
  if not ExactStringValue(Key, OwnerValue, OwnerMarker) then Exit;
  if not ExactStringValue(Key, '', 'Open in SharpCap') then Exit;
  if not ExactStringValue(CommandKey, '', '"' + Exe + '" --open "%1"') then Exit;

  { Preserve entries with any unfamiliar values/subkeys. Never recursively delete. }
  if not RegGetValueNames(HKCU64, Key, Names) then Exit;
  if GetArrayLength(Names) <> 2 then Exit;
  for I := 0 to GetArrayLength(Names) - 1 do
    if (Names[I] <> '') and (Names[I] <> OwnerValue) then Exit;
  if not RegGetSubkeyNames(HKCU64, Key, Names) then Exit;
  if GetArrayLength(Names) <> 1 then Exit;
  if CompareText(Names[0], 'command') <> 0 then Exit;
  if not RegGetValueNames(HKCU64, CommandKey, Names) then Exit;
  if GetArrayLength(Names) <> 1 then Exit;
  if Names[0] <> '' then Exit;
  if not RegGetSubkeyNames(HKCU64, CommandKey, Names) then Exit;
  if GetArrayLength(Names) <> 0 then Exit;

  if not RegDeleteValue(HKCU64, CommandKey, '') then Exit;
  if not RegDeleteKeyIfEmpty(HKCU64, CommandKey) then Exit;
  if not RegDeleteValue(HKCU64, Key, '') then Exit;
  if not RegDeleteValue(HKCU64, Key, OwnerValue) then Exit;
  if RegDeleteKeyIfEmpty(HKCU64, Key) then Log('Removed owned SharpCap Explorer verb for ' + Extension);
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Exe: String;
begin
  if CurUninstallStep <> usPostUninstall then Exit;
  Exe := ExpandConstant('{app}\SharpCap.exe');
  if ExactStringValue(RunKey, '{#ProductIdentity}', '"' + Exe + '" --startup') then
    if RegDeleteValue(HKCU64, RunKey, '{#ProductIdentity}') then Log('Removed owned SharpCap startup entry');
  RemoveOwnedExplorerVerb('.png', Exe);
  RemoveOwnedExplorerVerb('.jpg', Exe);
  RemoveOwnedExplorerVerb('.jpeg', Exe);
end;
