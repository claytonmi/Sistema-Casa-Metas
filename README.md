# Sistema Casa & Metas

Aplicativo de desktop (WPF) para controle de finanças pessoais: lançamentos de despesas e recebimentos (únicos, fixos mensais e parcelados), baixa de pagamentos, categorias e um painel inicial com gráficos personalizáveis. Os dados ficam em um banco SQLite local; não há conta nem envio de dados para a internet.

## Requisitos

- Windows 10 ou 11
- [.NET 10 SDK](https://dotnet.microsoft.com/download) (para compilar e rodar a partir do código)

## Comandos

```powershell
dotnet build Financas.sln                      # compila tudo
dotnet test Financas.sln                       # roda os testes
dotnet run --project src/Financas.App          # abre o aplicativo
```

## Onde ficam os dados

O banco é criado no primeiro uso em `%LOCALAPPDATA%\Financas\financas.db`. Os registros de erro vão para a pasta `logs`, ao lado do banco (`erro-AAAAMMDD.txt`).

**Backup:** em *Configurações > Fazer backup* escolha um arquivo `.db` de destino; o aplicativo copia o banco para lá. Para restaurar, feche o aplicativo e substitua `financas.db` pela cópia. O destino não pode ser o próprio banco em uso.

### Variável FINANCAS_DB (somente desenvolvimento e testes)

Definindo `FINANCAS_DB` com o caminho de um arquivo `.db`, o aplicativo usa esse banco (e a pasta `logs` ao lado dele) no lugar do padrão. Serve para experimentar sem tocar nos dados reais:

```powershell
$env:FINANCAS_DB = "$env:TEMP\financas-teste.db"
dotnet run --project src/Financas.App
```

## Publicação e instalador

```powershell
.\publish.ps1
```

O script limpa `artifacts/publish`, publica o aplicativo (self-contained, win-x64) e, se o [Inno Setup](https://jrsoftware.org/isinfo.php) 6.3 ou superior estiver instalado, gera o instalador em `artifacts\installer`. Sem o Inno Setup, só a publicação é feita.

## App Android

O app do celular (`src/Financas.Mobile`) é empacotado como APK pelo `publish.ps1` e vai para `artifacts/publish/app/CasaMetas.apk` (com `versao.txt`), de onde o PC o oferece ao celular. Requer o workload `maui-android` e uma keystore de assinatura.

Gere a keystore uma única vez (fora do repositório) e **guarde uma cópia segura**: sem a mesma chave, o celular não aceita atualizar o app.

```powershell
keytool -genkeypair -v -keystore C:\Chaves\casametas.keystore -alias casametas -keyalg RSA -keysize 2048 -validity 10000
```

Antes de rodar `.\publish.ps1`, defina as variáveis de ambiente (o alias é sempre `casametas`):

```powershell
$env:CASAMETAS_KEYSTORE = "C:\Chaves\casametas.keystore"
$env:CASAMETAS_KEYSTORE_SENHA = "<senha da keystore>"
```

Sem projeto, workload ou keystore, o script avisa e gera o pacote sem APK. Arquivos `*.keystore` e `*.jks` estão no `.gitignore` e nunca devem ser versionados.

A cada nova versão do app para o celular, **aumente `ApplicationVersion`** (número inteiro, o versionCode do Android) em `src/Financas.Mobile/Financas.Mobile.csproj` antes de publicar — e, se quiser, `ApplicationDisplayVersion`. É esse número que o PC compara com o do app instalado para mostrar "Nova versão disponível"; sem aumentá-lo, os celulares não são avisados (e o Android não instala um APK com versionCode igual ou menor por cima).

## Vincular celular

1. Instale o Sistema Casa & Metas v2 no PC; o instalador pede permissão de administrador uma vez para liberar o programa no firewall (rede privada, TCP 47800 e UDP 47801). Se negar, os celulares não encontram o PC até reinstalar.
2. No PC, abra o diálogo **Adicionar celular** para ver o QR code e o endereço de download do APK.
3. No celular (mesma rede Wi-Fi), instale o APK, abra o app e leia o QR code para vincular. A partir daí a sincronização ocorre ao abrir o app ou ao tocar em Sincronizar.

A liberação do firewall vale só para redes **Privadas**, e o Windows costuma marcar uma rede Wi-Fi nova como Pública. Se o celular não encontrar o computador, marque a rede Wi-Fi como Privada no Windows: **Configurações → Rede e Internet → Wi-Fi → (nome da rede) → Tipo de perfil de rede → Rede privada** (no Windows 10: Configurações → Rede e Internet → Wi-Fi → clique na rede → Perfil de rede: Privado).

## Estrutura da solução

| Projeto | Papel |
| --- | --- |
| `src/Financas.Domain` | Entidades, enums e regras puras (geração de ocorrências, datas) |
| `src/Financas.Application` | Serviços de caso de uso (lançamentos, edição com escopo, recorrências, painel) |
| `src/Financas.Infrastructure` | EF Core + SQLite, migrações, repositórios e unidade de trabalho |
| `src/Financas.App` | Interface WPF (WPF-UI, LiveCharts2, CommunityToolkit.Mvvm) |
| `tests/Financas.Domain.Tests` | Testes das regras de domínio |
| `tests/Financas.Application.Tests` | Testes dos serviços sobre SQLite real |
| `installer/` | Script do Inno Setup |
