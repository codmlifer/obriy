; Встановлення для поточного користувача, без прав адміністратора.
#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif

[Setup]
AppId={{6F0B7C0E-5B0C-4C39-9E53-3B1C0D6A7F21}
AppName=Обрій
AppVersion={#AppVersion}
AppPublisher=codmlifer
DefaultDirName={localappdata}\Programs\Obriy
DefaultGroupName=Обрій
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=..\dist
OutputBaseFilename=Obriy-{#AppVersion}-setup
SetupIconFile=..\src\Obriy\Assets\obriy.ico
UninstallDisplayIcon={app}\Obriy.exe
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
ChangesAssociations=yes
CloseApplications=yes

[Languages]
Name: "uk"; MessagesFile: "compiler:Languages\Ukrainian.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[InstallDelete]
Type: filesandordirs; Name: "{app}\pages"

[Files]
Source: "..\dist\app\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs

[Icons]
Name: "{group}\Обрій"; Filename: "{app}\Obriy.exe"
Name: "{autodesktop}\Обрій"; Filename: "{app}\Obriy.exe"; Tasks: desktopicon

[Registry]
; Після цього «Обрій» можна вибрати в Параметрах Windows як типовий браузер.
Root: HKCU; Subkey: "Software\Classes\ObriyHTML"; ValueType: string; ValueData: "Документ Обрій"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Classes\ObriyHTML\DefaultIcon"; ValueType: string; ValueData: "{app}\Obriy.exe,0"
Root: HKCU; Subkey: "Software\Classes\ObriyHTML\shell\open\command"; ValueType: string; ValueData: """{app}\Obriy.exe"" ""%1"""
Root: HKCU; Subkey: "Software\Clients\StartMenuInternet\Obriy"; ValueType: string; ValueData: "Обрій"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Clients\StartMenuInternet\Obriy\DefaultIcon"; ValueType: string; ValueData: "{app}\Obriy.exe,0"
Root: HKCU; Subkey: "Software\Clients\StartMenuInternet\Obriy\shell\open\command"; ValueType: string; ValueData: """{app}\Obriy.exe"""
Root: HKCU; Subkey: "Software\Clients\StartMenuInternet\Obriy\Capabilities"; ValueType: string; ValueName: "ApplicationName"; ValueData: "Обрій"
Root: HKCU; Subkey: "Software\Clients\StartMenuInternet\Obriy\Capabilities"; ValueType: string; ValueName: "ApplicationDescription"; ValueData: "Браузер для Windows"
Root: HKCU; Subkey: "Software\Clients\StartMenuInternet\Obriy\Capabilities"; ValueType: string; ValueName: "ApplicationIcon"; ValueData: "{app}\Obriy.exe,0"
Root: HKCU; Subkey: "Software\Clients\StartMenuInternet\Obriy\Capabilities\URLAssociations"; ValueType: string; ValueName: "http"; ValueData: "ObriyHTML"
Root: HKCU; Subkey: "Software\Clients\StartMenuInternet\Obriy\Capabilities\URLAssociations"; ValueType: string; ValueName: "https"; ValueData: "ObriyHTML"
Root: HKCU; Subkey: "Software\Clients\StartMenuInternet\Obriy\Capabilities\FileAssociations"; ValueType: string; ValueName: ".htm"; ValueData: "ObriyHTML"
Root: HKCU; Subkey: "Software\Clients\StartMenuInternet\Obriy\Capabilities\FileAssociations"; ValueType: string; ValueName: ".html"; ValueData: "ObriyHTML"
Root: HKCU; Subkey: "Software\RegisteredApplications"; ValueType: string; ValueName: "Obriy"; ValueData: "Software\Clients\StartMenuInternet\Obriy\Capabilities"; Flags: uninsdeletevalue

[Run]
Filename: "{app}\Obriy.exe"; Description: "{cm:LaunchProgram,Обрій}"; Flags: nowait postinstall skipifsilent
; Після автооновлення: запускаємо знову, лише якщо користувач попросив перезапустити
Filename: "{app}\Obriy.exe"; Parameters: "{code:RelaunchArgs}"; Flags: nowait skipifnotsilent; Check: Relaunch

[Code]
function Relaunch: Boolean;
begin
  Result := ExpandConstant('{param:RELAUNCH|0}') = '1';
end;

function RelaunchArgs(Param: String): String;
begin
  Result := '--restore';
  if ExpandConstant('{param:PROFILE|}') <> '' then
    Result := Result + ' --data-dir "' + ExpandConstant('{param:PROFILE|}') + '"';
end;
