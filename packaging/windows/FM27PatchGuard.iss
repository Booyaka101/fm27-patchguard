#ifndef MyAppVersion
  #define MyAppVersion "0.3.0"
#endif

[Setup]
AppId={{7E8C3B9D-4F1A-4D2E-9C8B-5A12F0E34D67}
AppName=FM27 PatchGuard
AppVersion={#MyAppVersion}
AppPublisher=Christo Bosch
AppPublisherURL=https://github.com/Booyaka101/fm27-patchguard
AppSupportURL=https://github.com/Booyaka101/fm27-patchguard/issues
DefaultDirName={autopf}\FM27 PatchGuard
DefaultGroupName=FM27 PatchGuard
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
LicenseFile=..\..\LICENSE
SetupIconFile=..\..\src\FM27PatchGuard.App\Assets\app.ico
UninstallDisplayIcon={app}\FM27PatchGuard.App.exe
OutputDir=..\..\dist
OutputBaseFilename=FM27PatchGuard-Setup-win-x64
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "..\..\publish\win-x64\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\FM27 PatchGuard"; Filename: "{app}\FM27PatchGuard.App.exe"
Name: "{autodesktop}\FM27 PatchGuard"; Filename: "{app}\FM27PatchGuard.App.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\FM27PatchGuard.App.exe"; Description: "{cm:LaunchProgram,FM27 PatchGuard}"; Flags: nowait postinstall skipifsilent
