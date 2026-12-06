; Hopdrop for Windows installer (Inno Setup 6).
;
; Built by .github/workflows/release-windows.yml, or by hand:
;   iscc /DAppVersion=0.1.0 /DAppVersionNumeric=0.1.0 /DArch=x64 ^
;        /DSourceDir=<dotnet publish output> /DOutputDir=dist windows\installer\Hopdrop.iss
;
; Installs for everyone under Program Files, because the firewall rules that let
; LocalSend apps and other Hopdrop devices on the network reach this PC need an
; administrator. Uninstalling takes the rules away again.

#ifndef AppVersion
  #define AppVersion "0.0.0-dev"
#endif
#ifndef AppVersionNumeric
  #define AppVersionNumeric "0.0.0"
#endif
#ifndef Arch
  #define Arch "x64"
#endif
#ifndef SourceDir
  #error Pass /DSourceDir=<the dotnet publish output>
#endif
#ifndef OutputDir
  #define OutputDir "dist"
#endif

#define AppName "Hopdrop"
#define AppExe "Hopdrop.exe"
#define FirewallRule "Hopdrop"

[Setup]
; Never change: Windows knows the installed app by this id.
AppId={{40A5603C-036D-49E7-94B6-6630636E379B}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher=Hopdrop
AppPublisherURL=https://hopdropapp.github.io
AppSupportURL=https://github.com/hopdropapp/hopdrop/issues
AppUpdatesURL=https://github.com/hopdropapp/hopdrop/releases
VersionInfoVersion={#AppVersionNumeric}
VersionInfoProductVersion={#AppVersionNumeric}
VersionInfoProductTextVersion={#AppVersion}
DefaultDirName={autopf}\{#AppName}
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
PrivilegesRequired=admin
#if Arch == "arm64"
ArchitecturesAllowed=arm64
ArchitecturesInstallIn64BitMode=arm64
#else
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
#endif
MinVersion=10.0.19041
OutputDir={#OutputDir}
OutputBaseFilename=Hopdrop-Windows-{#AppVersion}-{#Arch}-setup
SetupIconFile={#SourceDir}\Assets\AppIcon.ico
UninstallDisplayIcon={app}\{#AppExe}
UninstallDisplayName={#AppName}
WizardStyle=modern
Compression=lzma2/ultra64
SolidCompression=yes
; Hopdrop keeps running in the tray; PrepareToInstall stops it so its files can be replaced.
CloseApplications=no
RestartApplications=no

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "de"; MessagesFile: "compiler:Languages\German.isl"
Name: "es"; MessagesFile: "compiler:Languages\Spanish.isl"
Name: "fr"; MessagesFile: "compiler:Languages\French.isl"
Name: "ja"; MessagesFile: "compiler:Languages\Japanese.isl"
Name: "ptbr"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"
; Not shipped with Inno Setup; the release workflow fetches them next to this file.
#ifexist "ChineseSimplified.isl"
Name: "zhhans"; MessagesFile: "ChineseSimplified.isl"
#endif
#ifexist "ChineseTraditional.isl"
Name: "zhhant"; MessagesFile: "ChineseTraditional.isl"
#endif

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: recursesubdirs createallsubdirs ignoreversion

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Run]
; Let Hopdrop be reached on any network, Public ones included: LocalSend on
; TCP/UDP 53317, mDNS for nearby Hopdrop devices, and QUIC on whatever port
; it binds. Delete first so reinstalling never stacks duplicates.
Filename: "{sys}\netsh.exe"; Parameters: "advfirewall firewall delete rule name=""{#FirewallRule}"""; Flags: runhidden waituntilterminated
Filename: "{sys}\netsh.exe"; Parameters: "advfirewall firewall add rule name=""{#FirewallRule}"" dir=in action=allow program=""{app}\{#AppExe}"" enable=yes profile=any protocol=TCP"; Flags: runhidden waituntilterminated
Filename: "{sys}\netsh.exe"; Parameters: "advfirewall firewall add rule name=""{#FirewallRule}"" dir=in action=allow program=""{app}\{#AppExe}"" enable=yes profile=any protocol=UDP"; Flags: runhidden waituntilterminated
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent runasoriginaluser
; An update from inside Hopdrop runs this silently, having quit Hopdrop: open it again.
Filename: "{app}\{#AppExe}"; Flags: nowait runasoriginaluser; Check: WizardSilent

[UninstallRun]
Filename: "{sys}\taskkill.exe"; Parameters: "/f /im {#AppExe}"; Flags: runhidden; RunOnceId: "StopHopdrop"
Filename: "{sys}\netsh.exe"; Parameters: "advfirewall firewall delete rule name=""{#FirewallRule}"""; Flags: runhidden; RunOnceId: "DeleteFirewallRule"

[Code]
procedure StopHopdrop();
var
  Code: Integer;
begin
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/f /im {#AppExe}', '', SW_HIDE, ewWaitUntilTerminated, Code);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  StopHopdrop();
  Result := '';
end;

{ What Hopdrop registers for the user on its own: the hopdrop:// links, the
  Explorer "Send with Hopdrop" verb and Start with Windows. }
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usPostUninstall then
  begin
    RegDeleteKeyIncludingSubkeys(HKCU, 'Software\Classes\hopdrop');
    RegDeleteKeyIncludingSubkeys(HKCU, 'Software\Classes\*\shell\Hopdrop');
    RegDeleteKeyIncludingSubkeys(HKCU, 'Software\Classes\Directory\shell\Hopdrop');
    RegDeleteValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Run', 'Hopdrop');
  end;
end;
