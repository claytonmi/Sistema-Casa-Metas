; Instalador do Sistema Casa & Metas (Inno Setup 6). Compile com: ISCC.exe installer\Financas.iss
; Os caminhos de Source são relativos a este arquivo (installer\).
#define AppName "Sistema Casa & Metas"
; A versão vem do publish.ps1 (/DAppVersion=...), lida do Financas.App.csproj; este é só o valor padrão.
#ifndef AppVersion
  #define AppVersion "2.0.0"
#endif
#define AppExe "Financas.App.exe"

[Setup]
AppId={{B6E1F3A2-7C54-4D9B-9A31-5F0C2E8D4A17}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher=Sistema Casa & Metas
DefaultDirName={autopf}\{#AppName}
DefaultGroupName={#AppName}
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=..\artifacts\installer
OutputBaseFilename=SistemaCasaMetasSetup-{#AppVersion}
SetupIconFile=..\src\Financas.App\Assets\financas.ico
UninstallDisplayIcon={app}\{#AppExe}
Compression=lzma2
SolidCompression=yes
WizardStyle=modern

[Languages]
Name: "brazilianportuguese"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"

[Tasks]
Name: "desktopicon"; Description: "Criar um atalho na área de trabalho"; GroupDescription: "Atalhos adicionais:"; Flags: unchecked

[InstallDelete]
; Remove o APK de uma instalação anterior: se este pacote vier sem APK, o celular não baixa uma versão velha sem ninguém perceber.
Type: filesandordirs; Name: "{app}\app"

[Files]
; Inclui a subpasta app\ (CasaMetas.apk e versao.txt) quando o publish.ps1 a gerou; sem APK ela simplesmente não existe.
Source: "..\artifacts\publish\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Registry]
; "Iniciar com o Windows (na bandeja)" vem ligado só na primeira instalação (Check: InstalacaoNova); em atualização o valor não
; é recriado, para respeitar quem desligou a opção. O app liga/desliga este mesmo valor em Configurações.
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "{#AppName}"; ValueData: """{app}\{#AppExe}"" --bandeja"; Flags: uninsdeletevalue; Check: InstalacaoNova

[Run]
Filename: "{app}\{#AppExe}"; Description: "Abrir o Sistema Casa && Metas"; Flags: nowait postinstall skipifsilent

; Sem [UninstallDelete] para %LOCALAPPDATA%\Financas: os dados do usuário são preservados (spec §12).

[Code]
var
  JaInstalado: Boolean;

// Capturado antes de qualquer arquivo ser copiado: no [Registry] a chave de desinstalação desta versão já existe,
// mesmo numa instalação nova. A chave usa uma única { (no AppId do [Setup] ela vem dobrada, {{, só para escapar).
function InitializeSetup: Boolean;
var
  Chave: String;
begin
  Chave := 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{B6E1F3A2-7C54-4D9B-9A31-5F0C2E8D4A17}_is1';
  JaInstalado := RegKeyExists(HKCU, Chave) or RegKeyExists(HKLM, Chave);
  Result := True;
end;

function InstalacaoNova: Boolean;
begin
  Result := not JaInstalado;
end;

const
  NomeRegra = 'Sistema Casa & Metas - Sincronização';

// Executa comandos do cmd.exe elevados (uma única confirmação do UAC). Retorna True se rodou e terminou com código 0.
function ExecutarElevado(const Comandos: String): Boolean;
var
  Codigo: Integer;
begin
  Result := ShellExec('runas', ExpandConstant('{sys}\cmd.exe'), '/S /C "' + Comandos + '"', '',
    SW_HIDE, ewWaitUntilTerminated, Codigo) and (Codigo = 0);
end;

// Confere (sem elevar: consultar não precisa de administrador) se a regra existe. O netsh devolve 0 quando acha.
function RegraExiste: Boolean;
var
  Codigo: Integer;
begin
  Result := Exec(ExpandConstant('{sys}\netsh.exe'), 'advfirewall firewall show rule name="' + NomeRegra + '"', '',
    SW_HIDE, ewWaitUntilTerminated, Codigo) and (Codigo = 0);
end;

function ComandoRemoverRegra: String;
begin
  Result := 'netsh advfirewall firewall delete rule name="' + NomeRegra + '"';
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  Programa, Base, Comandos: String;
begin
  if CurStep <> ssPostInstall then Exit;
  Programa := ExpandConstant('{app}\{#AppExe}');
  Base := 'netsh advfirewall firewall add rule name="' + NomeRegra + '" dir=in action=allow profile=private program="' + Programa + '" enable=yes';
  // Remove a regra anterior (o erro dessa etapa é ignorado: &) e cria TCP 47800 e UDP 47801 de entrada; && entre as
  // duas criações faz uma falha na primeira terminar com código diferente de zero (o cmd devolve o do último comando).
  Comandos := ComandoRemoverRegra + ' & ' + Base + ' protocol=TCP localport=47800 && ' + Base + ' protocol=UDP localport=47801';
  // O código de saída do cmd elevado nem sempre reflete o resultado (o aviso aparecia com as regras criadas):
  // o aviso só aparece se, depois da tentativa, a regra realmente não existir.
  ExecutarElevado(Comandos);
  if not RegraExiste then
    SuppressibleMsgBox('Não foi possível liberar o Sistema Casa & Metas no firewall do Windows (a permissão de administrador foi negada ou falhou). ' +
      'Sem isso, os celulares não vão encontrar o PC na rede. Para corrigir, instale novamente e aceite o pedido de permissão.',
      mbError, MB_OK, IDOK);
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usPostUninstall then
    ExecutarElevado(ComandoRemoverRegra);  // melhor esforço: se o UAC for negado, a regra órfã é inofensiva
end;
