; 容量見える化工房 (無料版) Inno Setup スクリプト
; 先に build.ps1 で publish\ を作ってから、このファイルをコンパイルする。
; 動作には .NET 10 Desktop Runtime (x64) が必要。

#define MyAppName "容量見える化工房 (無料版)"
#define MyAppVersion "1.0.0"
#define MyAppExeName "PcDiskVisualizer.exe"
#define MyAppPublisher "oogamiyuta"

[Setup]
AppId={{6B4A3A9D-4CF1-4535-A5E5-1B656279A532}}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={autopf}\PcDiskVisualizer
DefaultGroupName={#MyAppName}
OutputBaseFilename=PcDiskVisualizer-Setup
Compression=lzma
SolidCompression=yes
WizardStyle=modern
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible

[Languages]
Name: "japanese"; MessagesFile: "compiler:Languages\Japanese.isl"

[Tasks]
Name: "desktopicon"; Description: "デスクトップにアイコンを作成する"; GroupDescription: "追加タスク:"

[Files]
Source: "..\publish\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{#MyAppName} を起動する"; Flags: nowait postinstall skipifsilent
