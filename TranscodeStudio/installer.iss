; Transcode Studio 安装包脚本（Inno Setup 6）
; 编译：ISCC.exe installer.iss

#define MyAppName "Transcode Studio"
#define MyAppVersion "1.0.0"
#define MyAppPublisher "Kaveri"
#define MyAppExeName "TranscodeStudio.exe"
#define StageDir "dist\TranscodeStudio-1.0.0-win-x64"

[Setup]
AppId={{8C1F0B42-3B7E-4E2C-9A6F-2B5D7E4C1A93}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={autopf}\Transcode Studio
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
Compression=lzma2/ultra64
SolidCompression=yes
LZMAUseSeparateProcess=yes
WizardStyle=modern
OutputDir=dist
OutputBaseFilename=TranscodeStudio-{#MyAppVersion}-setup-x64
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
