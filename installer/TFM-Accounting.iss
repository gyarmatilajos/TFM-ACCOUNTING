[Setup]
AppId=TFMAccounting
AppName=TFM Accounting
AppVersion={#AppVersion}
DefaultDirName={localappdata}\Programs\TFM Accounting
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir={#SetupOutput}
OutputBaseFilename=TFM-Accounting-{#AppVersion}-Setup
UninstallDisplayIcon={app}\TFM-ACCOUNTING.Desktop.exe
SetupIconFile=..\TFM-ACCOUNTING.Desktop\Assets\TfmAccounting.ico
WizardStyle=modern
CloseApplications=yes

[Languages]
Name: "hungarian"; MessagesFile: "compiler:Languages\Hungarian.isl"

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; Flags: unchecked

[Icons]
Name: "{autoprograms}\TFM Accounting"; Filename: "{app}\TFM-ACCOUNTING.Desktop.exe"; WorkingDir: "{app}"
Name: "{autodesktop}\TFM Accounting"; Filename: "{app}\TFM-ACCOUNTING.Desktop.exe"; WorkingDir: "{app}"; Tasks: desktopicon
