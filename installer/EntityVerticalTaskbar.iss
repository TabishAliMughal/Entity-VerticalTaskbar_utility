; Build: ISCC /DArch=x64 /DAppVersion=26.12.24 /DSourceDir=<publish dir> /DOutDir=<out> EntityVerticalTaskbar.iss
#ifndef Arch
  #define Arch "x64"
#endif
#ifndef AppVersion
  #define AppVersion "26.12.24"
#endif
#ifndef SourceDir
  #define SourceDir "..\artifacts\publish-" + Arch
#endif
#ifndef OutDir
  #define OutDir "..\artifacts\installer"
#endif

[Setup]
AppId={{B7C3E7A2-4D0E-4F57-9E41-6C0E9A7D1F31}
AppName=Entity Vertical Taskbar
AppVersion={#AppVersion}
AppPublisher=Entity Corporation
AppPublisherURL=https://github.com/TabishAliMughal/Entity-VerticalTaskbar_utility
DefaultDirName={autopf}\Entity Vertical Taskbar
DefaultGroupName=Entity Vertical Taskbar
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
OutputDir={#OutDir}
OutputBaseFilename=EntityVerticalTaskbar-{#AppVersion}-{#Arch}-setup
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
UninstallDisplayIcon={app}\EntityVerticalTaskbar.exe
LicenseFile=..\LICENSE
#if Arch == "arm64"
ArchitecturesAllowed=arm64
ArchitecturesInstallIn64BitMode=arm64
#else
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
#endif
CloseApplications=force

[Tasks]
Name: "autostart"; Description: "Start Entity Vertical Taskbar when I sign in"; Flags: unchecked

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\Entity Vertical Taskbar"; Filename: "{app}\EntityVerticalTaskbar.exe"
Name: "{group}\Uninstall"; Filename: "{uninstallexe}"

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "EntityVerticalTaskbar"; ValueData: """{app}\EntityVerticalTaskbar.exe"" --tray"; Flags: uninsdeletevalue; Tasks: autostart

[Run]
Filename: "{app}\EntityVerticalTaskbar.exe"; Description: "Start Entity Vertical Taskbar"; Flags: nowait postinstall skipifsilent

[UninstallRun]
Filename: "{app}\EntityVerticalTaskbar.exe"; Parameters: "--restore"; Flags: runhidden waituntilterminated; RunOnceId: "RestoreTaskbar"

[Code]
// UninstallSilent only exists while uninstalling; an [UninstallDelete] Check runs during Setup and raised an error there.
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if (CurUninstallStep = usPostUninstall) and not UninstallSilent then
    if MsgBox('Keep your Entity Vertical Taskbar settings?', mbConfirmation, MB_YESNO) = IDNO then
      DelTree(ExpandConstant('{localappdata}\EntityVerticalTaskbar'), True, True, True);
end;
