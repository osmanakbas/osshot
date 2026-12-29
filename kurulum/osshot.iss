; paketle.ps1 tarafindan derlenir. Kullanici basina kurar, yonetici izni istemez.
[Setup]
AppId={{47656A20-8CC5-4BA3-9016-9981222A57BE}
AppName=osshot
AppVersion={#Surum}
AppPublisher=Osman Akbaş
AppPublisherURL=https://github.com/osmanakbas/osshot
DefaultDirName={localappdata}\Programs\osshot
DisableDirPage=yes
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
OutputBaseFilename=osshot-setup
SetupIconFile=..\src\osshot.ico
UninstallDisplayIcon={app}\osshot.exe
LicenseFile=..\LICENSE
WizardStyle=modern
Compression=lzma2/max
SolidCompression=yes
CloseApplications=no

[Languages]
Name: "tr"; MessagesFile: "compiler:Languages\Turkish.isl"
Name: "en"; MessagesFile: "compiler:Default.isl"

[Files]
Source: "{#Kaynak}\*"; DestDir: "{app}"; Flags: recursesubdirs ignoreversion

[Icons]
Name: "{autoprograms}\osshot"; Filename: "{app}\osshot.exe"

[Run]
Filename: "{app}\osshot.UI.exe"; Parameters: "--setup"
Filename: "{app}\osshot.exe"; Description: "{cm:LaunchProgram,osshot}"; Flags: postinstall nowait skipifsilent
Filename: "{app}\osshot.exe"; Parameters: "--background"; Flags: nowait skipifnotsilent

; Bu kayitlari uygulama yazar (src/Integration.cs, agent.cpp); kaldirirken temizlenir.
[Registry]
Root: HKCU; Subkey: "Software\osshot"; Flags: dontcreatekey uninsdeletekey
Root: HKCU; Subkey: "Software\Classes\Directory\Background\shell\osshot"; Flags: dontcreatekey uninsdeletekey
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: none; ValueName: "osshot"; Flags: dontcreatekey uninsdeletevalue

; Ayarlar ve son 10 gecmisi. Resimler\osshot klasorune dokunulmaz.
[UninstallDelete]
Type: filesandordirs; Name: "{localappdata}\osshot"

[Code]
procedure StopApp;
var
  W: HWND;
  I, Code: Integer;
begin
  W := FindWindowByClassName('osshot.Agent');
  if W <> 0 then
  begin
    PostMessage(W, $8003, 5, 0); { WM_CMD, CMD_EXIT in agent.cpp: also removes the tray icon }
    for I := 1 to 20 do
      if FindWindowByClassName('osshot.Agent') <> 0 then Sleep(100);
  end;
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /IM osshot.exe /IM osshot.UI.exe', '', SW_HIDE, ewWaitUntilTerminated, Code);
  Sleep(300);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  StopApp;
  Result := '';
end;

procedure CurUninstallStepChanged(Step: TUninstallStep);
begin
  if Step = usUninstall then StopApp;
end;
