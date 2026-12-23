; Inno Setup script for NetGate Limiter
; Produces NetGateLimiter-Setup.exe which installs the app + WinDivert driver.

#define AppName "NetGate Limiter"
#define AppVersion "1.0.0"
#define AppPublisher "Ali"
#define AppExe "NetGateLimiter.exe"

[Setup]
AppId={{B7E4F0A2-9C3D-4A51-9E2B-2F1A6C8D4E55}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher={#AppPublisher}
DefaultDirName={autopf}\NetGateLimiter
DefaultGroupName={#AppName}
OutputDir=Output
OutputBaseFilename=NetGateLimiter-Setup
Compression=lzma2
SolidCompression=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=admin
WizardStyle=modern
UninstallDisplayName={#AppName}

[Files]
; Everything produced by "dotnet publish" (app + .NET runtime + WinDivert).
Source: "..\publish\*"; DestDir: "{app}"; Flags: recursesubdirs createallsubdirs ignoreversion

[Icons]
Name: "{group}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; GroupDescription: "Additional icons:"

[Run]
Filename: "{app}\{#AppExe}"; Description: "Launch {#AppName}"; Flags: nowait postinstall skipifsilent runascurrentuser

[UninstallRun]
; Stop the WinDivert service if it is loaded so the driver file can be removed.
Filename: "{sys}\sc.exe"; Parameters: "stop WinDivert"; Flags: runhidden; RunOnceId: "StopWinDivert"
