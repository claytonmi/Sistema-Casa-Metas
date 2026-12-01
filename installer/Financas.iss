; Instalador do Finanças (Inno Setup 6). Compile com: ISCC.exe installer\Financas.iss
; Os caminhos de Source são relativos a este arquivo (installer\).
#define AppName "Finanças"
#define AppVersion "1.0.0"
#define AppExe "Financas.App.exe"

[Setup]
AppId={{B6E1F3A2-7C54-4D9B-9A31-5F0C2E8D4A17}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher=Finanças
DefaultDirName={autopf}\{#AppName}
DefaultGroupName={#AppName}
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=..\artifacts\installer
OutputBaseFilename=FinancasSetup-{#AppVersion}
SetupIconFile=..\src\Financas.App\Assets\financas.ico
UninstallDisplayIcon={app}\{#AppExe}
Compression=lzma2
SolidCompression=yes
WizardStyle=modern

[Languages]
Name: "brazilianportuguese"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"

[Tasks]
Name: "desktopicon"; Description: "Criar um atalho na área de trabalho"; GroupDescription: "Atalhos adicionais:"; Flags: unchecked

[Files]
Source: "..\artifacts\publish\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#AppExe}"; Description: "Abrir o {#AppName}"; Flags: nowait postinstall skipifsilent

; Sem [UninstallDelete] para %LOCALAPPDATA%\Financas: os dados do usuário são preservados (spec §12).
