; Script de Inno Setup 6 para PostgreSQL Profiler (ProfilePostgres)

#ifndef AppVersion
  #define AppVersion "1.0.0"
#endif

#ifndef PublishDir
  #define PublishDir "..\publish\win-x64"
#endif

#ifndef OutputDirPath
  #define OutputDirPath "..\dist"
#endif

[Setup]
AppId={{8E9F4A1C-3D2B-4E7A-9B61-5C8D2E4F1A09}
AppName=PostgreSQL Profiler
AppVersion={#AppVersion}
AppVerName=PostgreSQL Profiler {#AppVersion}
AppPublisher=RubielGelis
DefaultDirName={autopf}\ProfilePostgres
DefaultGroupName=PostgreSQL Profiler
DisableProgramGroupPage=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
OutputDir={#OutputDirPath}
OutputBaseFilename=instaladorprofilepostgres
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
UninstallDisplayIcon={app}\ProfilePostgres.exe
UninstallDisplayName=PostgreSQL Profiler

[Languages]
Name: "spanish"; MessagesFile: "compiler:Languages\Spanish.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: checkedonce

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\PostgreSQL Profiler"; Filename: "{app}\ProfilePostgres.exe"
Name: "{group}\Desinstalar PostgreSQL Profiler"; Filename: "{uninstallexe}"
Name: "{autodesktop}\PostgreSQL Profiler"; Filename: "{app}\ProfilePostgres.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\ProfilePostgres.exe"; Description: "{cm:LaunchProgram,PostgreSQL Profiler}"; Flags: nowait postinstall skipifsilent
