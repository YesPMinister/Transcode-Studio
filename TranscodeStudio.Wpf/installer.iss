; Transcode Studio 兼容版（WPF / .NET Framework 4.8）安装包脚本
; 编译：ISCC.exe installer.iss

#define MyAppName "Transcode Studio Classic"
#define MyAppVersion "1.0.0"
#define MyAppPublisher "Kaveri"
#define MyAppExeName "TranscodeStudio.exe"
#define StageDir "dist\TranscodeStudio-Classic-1.0.0-win64"

[Setup]
; 与 WinUI 版不同的 AppId，两版可以并排装在一台机器上
AppId={{6CC9A5EA-0506-47AA-A2A8-1542C6411996}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={autopf}\Transcode Studio Classic
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=6.1sp1
Compression=lzma2/ultra64
SolidCompression=yes
LZMAUseSeparateProcess=yes
WizardStyle=modern
OutputDir=dist
OutputBaseFilename=TranscodeStudio-Classic-{#MyAppVersion}-setup-win64
UninstallDisplayIcon={app}\{#MyAppExeName}
SetupIconFile=Assets\TranscodeStudio.ico
LicenseFile=LICENSE
InfoBeforeFile=THIRD-PARTY-NOTICES.md
ShowLanguageDialog=auto

[Languages]
Name: "chinesesimplified"; MessagesFile: "dist\languages\ChineseSimplified.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[Files]
Source: "{#StageDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#MyAppName}}"; Flags: nowait postinstall skipifsilent
