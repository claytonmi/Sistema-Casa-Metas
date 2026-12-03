# Casa & Metas

Controle as contas da casa no **Windows** e lance despesas e recebimentos pelo **Android**. Os dispositivos sincronizam pela rede local.

**[Baixar para Windows](https://github.com/claytonmi/Sistema-Casa-Metas/releases)** · [Começar a usar](#começar-a-usar) · [Desenvolvimento](#desenvolvimento)

## Telas do sistema

<p align="center">
  <img src="docs/imagens/painel-windows.jpg" width="640" alt="Painel do Casa &amp; Metas em modo escuro, com saldo do mês e gráficos de despesas por categoria e recebido versus gasto">
  <br>
  <sub>Painel do mês no Windows, em modo escuro. Dados fictícios.</sub>
</p>

<p align="center">
  <img src="docs/imagens/inicio-android.jpg" width="210" alt="Tela inicial no Android com atalho para novo lançamento, resumo mensal e gráfico de despesas">
  &nbsp;
  <img src="docs/imagens/lancamento-android.jpg" width="210" alt="Formulário de lançamento rápido no Android com valor, categoria e botão de salvar">
  <br>
  <sub>Android · Início e lançamento rápido. Valores do resumo ocultos.</sub>
</p>

<details>
<summary>Ver a lista de lançamentos e o formulário de edição no Windows</summary>

<p align="center">
  <img src="docs/imagens/lancamentos-windows.jpg" width="620" alt="Lista de despesas e recebimentos com filtros e situação de pagamento">
</p>
<p align="center">
  <img src="docs/imagens/editar-lancamento-windows.jpg" width="400" alt="Edição de uma conta de energia com descrição, valor, vencimento e categoria">
</p>

</details>

## O que você pode fazer

- **Acompanhar o mês.** Veja o saldo realizado e previsto, os gastos por categoria e as contas a vencer. Escolha quais gráficos aparecem no painel.
- **Organizar as contas.** Filtre por categoria e situação, registre pagamentos e cadastre despesas únicas, fixas ou parceladas.
- **Lançar pelo celular.** Abra **Novo lançamento** direto do Início, digite o valor e confira a categoria. Em **Mais opções**, ajuste vencimento, pagamento e repetição.
- **Usar em família.** Vincule os celulares por QR Code para reunir no computador os lançamentos de cada pessoa.

Os dados ficam no computador e nos celulares vinculados, com uso offline e sem conta na nuvem.

## Começar a usar

1. Em **[Releases](https://github.com/claytonmi/Sistema-Casa-Metas/releases)**, baixe o arquivo `SistemaCasaMetasSetup-<versão>.exe` da versão desejada.
2. Execute o instalador e abra o **Casa & Metas** pelo menu Iniciar. No primeiro uso, informe o nome da família e o seu nome.
3. Se o instalador inclui o Android, conecte o celular e o computador à mesma rede Wi-Fi. No Windows, abra **Configurações → Família → Adicionar celular**, escolha a pessoa e siga as instruções do QR Code para instalar e vincular o app.
4. No Android, toque em **Novo lançamento** na aba **Início** ou em **Lançamentos**. Para uma despesa já paga hoje, digite o valor e confira a categoria antes de salvar.

Se estiver instalando uma atualização do Windows, execute o novo instalador sobre a versão atual. O banco fica em uma pasta separada.

<details>
<summary>O celular não encontra o computador</summary>

Confira se os dois dispositivos estão na mesma rede. No Windows, o perfil da rede precisa ser **Privado** para que as regras do instalador se apliquem. Abra **Configurações → Rede e Internet → Wi-Fi**, selecione a rede da casa e confira o tipo de perfil.

O instalador libera o acesso ao computador em redes privadas nas portas TCP 47800 e UDP 47801. Por padrão, o programa inicia na bandeja do Windows para receber sincronizações. Essa preferência fica em **Configurações** no Casa & Metas.

</details>

### Dados e backup

| Local | Conteúdo |
| --- | --- |
| `%LOCALAPPDATA%\Financas\financas.db` | Banco de dados do Windows |
| `%LOCALAPPDATA%\Financas\logs` | Registros de erro |
| `%LOCALAPPDATA%\Programs\Sistema Casa & Metas` | Pasta padrão do programa. Se o instalador inclui o Android, o APK fica em `app\`. |

Para fazer uma cópia, abra **Configurações → Fazer backup** e escolha onde guardar o arquivo `.db`. Para restaurar, encerre o Casa & Metas também pela bandeja e substitua o banco pela cópia. O desinstalador preserva a pasta de dados.

---

## Desenvolvimento

### Requisitos

- **Windows** — Windows 10 ou 11 com [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).
- **Android** — workload `maui-android`, Android SDK e JDK 17. Configure `ANDROID_HOME` e `JAVA_HOME` se os SDKs estiverem em caminhos personalizados.
- **Instalador** — [Inno Setup](https://jrsoftware.org/isinfo.php) 6.3 ou superior.

### Executar e testar

No diretório do repositório, use um banco separado para desenvolvimento:

```powershell
$env:FINANCAS_DB = Join-Path $env:TEMP 'casametas-dev\financas.db'
dotnet run --project src/Financas.App
```

Para compilar o Android e rodar a suíte de testes:

```powershell
dotnet workload install maui-android
dotnet build src/Financas.Mobile -f net10.0-android
dotnet test Financas.sln
```

### Estrutura do projeto

| Projeto | Responsabilidade |
| --- | --- |
| [Domain](src/Financas.Domain) | Entidades e regras de datas, parcelas e recorrências |
| [Application](src/Financas.Application) | Casos de uso, relatórios, gráficos e lógica do celular |
| [Infrastructure](src/Financas.Infrastructure) | EF Core, SQLite, migrações e repositórios |
| [Sync](src/Financas.Sync) e [Sync.Servidor](src/Financas.Sync.Servidor) | Protocolo cifrado, mesclagem, descoberta e servidor local |
| [App](src/Financas.App) | Interface Windows com WPF, WPF-UI e LiveCharts2 |
| [Mobile](src/Financas.Mobile) | Interface Android com .NET MAUI |
| [Testes](tests) | Testes de domínio, casos de uso, sincronização e telas do Windows |
| [Instalador](installer) | Empacotamento do Windows com Inno Setup |

### Gerar uma versão

```powershell
.\publish.ps1
```

O script publica o Windows para `win-x64` e, com o Inno Setup disponível, gera `artifacts/installer/SistemaCasaMetasSetup-<versão>.exe`. O APK entra no pacote quando o ambiente Android e a chave de assinatura estão configurados. O script informa quando gera o instalador sem o Android.

<details>
<summary>Assinatura Android e publicação</summary>

Na primeira publicação, crie a chave fora do repositório:

```powershell
$chave = Join-Path $env:USERPROFILE 'Documents\casametas.keystore'
keytool -genkeypair -v -keystore $chave -alias casametas -keyalg RSA -keysize 2048 -validity 10000
$env:CASAMETAS_KEYSTORE = $chave
```

O script pede a senha quando ela não está disponível no ambiente. Guarde uma cópia segura da chave, pois as atualizações do Android precisam da mesma assinatura.

Atualize `Version` no [projeto Windows](src/Financas.App/Financas.App.csproj). Para uma atualização Android, incremente também o inteiro `ApplicationVersion` no [projeto Android](src/Financas.Mobile/Financas.Mobile.csproj). Depois de gerar o instalador, anexe-o à Release do GitHub com a tag `v<versão>`.

</details>
