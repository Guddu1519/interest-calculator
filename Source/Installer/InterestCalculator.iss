#define MyAppName "Interest Calculator"
#ifndef MyAppVersion
  #define MyAppVersion "2.0.22"
#endif
#define MyAppExeName "InterestCalculator.exe"
#ifndef PublishDir
  #define PublishDir "..\bin\Release\net10.0-windows10.0.26100.0\win-x64\publish"
#endif
#ifndef OutputDir
  #define OutputDir "..\..\release\InterestCalculator-v" + MyAppVersion
#endif

[Setup]
AppId={{8D6E4A2F-5C91-4B83-A1E2-9F4C7D2B1A08}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}
AppPublisher=Garvit Jain
AppPublisherURL=https://links.garvitjain.in
AppSupportURL=https://links.garvitjain.in
AppUpdatesURL=https://links.garvitjain.in
DefaultDirName={localappdata}\Programs\Interest Calculator
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
OutputDir={#OutputDir}
OutputBaseFilename=InterestCalculator-v{#MyAppVersion}-Setup
SetupIconFile=..\Assets\SetupIcon.ico
WizardSmallImageFile=..\Assets\Square44x44Logo.scale-200.png
UninstallDisplayIcon={app}\{#MyAppExeName}
Compression=lzma2/normal
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Excludes: "*.pdb,interest-calculator-data.json,app-config.json"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{group}\{cm:UninstallProgram,{#MyAppName}}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#StringChange(MyAppName, '&', '&&')}}"; Flags: nowait postinstall skipifsilent
