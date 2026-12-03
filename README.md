# Sistema Casa & Metas

Controle de finanças da casa para **Windows**, com **app Android** que sincroniza pelo Wi-Fi de casa.

- Lançamentos de despesas e recebimentos: únicos, fixos mensais e parcelados, com baixa de pagamento.
- Categorias com cores, filtros, ordenação por coluna e valor total dos parcelados.
- Painel inicial com gráficos que você escolhe (por categoria, recebido x gasto, evolução do saldo e outros), no tema claro ou escuro.
- Família: cada pessoa lança pelo próprio celular; os dados se encontram no computador quando o celular está no mesmo Wi-Fi.
- Os dados ficam só no seu computador (banco SQLite local). Não há conta, nuvem nem envio de dados para a internet.

## Baixar e instalar (para quem só quer usar)

1. Abra a página **[Releases](https://github.com/claytonmi/Sistema-Casa-Metas/releases)** do projeto e baixe o arquivo `SistemaCasaMetasSetup-<versão>.exe` da versão mais recente.
2. Execute o instalador e siga as telas. Ele pede permissão de administrador **uma vez**, para liberar o programa no firewall da rede de casa (é o que deixa o celular encontrar o computador).
3. Abra o **Sistema Casa & Metas** pelo Menu Iniciar. No primeiro uso ele pede o nome das pessoas da família.
4. **Celular (Android):** no computador, vá em *Configurações → Família → Adicionar celular*. Aparece um QR code: leia com a câmera do celular, baixe e instale o app, abra o app e leia o QR code de novo para vincular. Celular e computador precisam estar no mesmo Wi-Fi.

Para atualizar, basta instalar a versão nova por cima: os lançamentos são mantidos.

### O que o instalador cria no computador

| Onde | O quê |
| --- | --- |
| `%LOCALAPPDATA%\Programs\Sistema Casa & Metas` (ou a pasta escolhida) | O programa; na subpasta `app\` fica o app Android que o celular baixa |
| `%LOCALAPPDATA%\Financas` | Seus dados: `financas.db`, cópias de segurança e a pasta `logs` |
| Menu Iniciar | Atalho do programa |
| Início do Windows | O programa abre na bandeja (ao lado do relógio) para sincronizar com os celulares; dá para desligar em *Configurações* |
| Firewall do Windows | Liberação do programa só para redes **privadas** (TCP 47800 e UDP 47801) |

Desinstalar remove o programa, mas **não apaga** a pasta de dados.

### O celular não encontra o computador?

O Windows costuma marcar uma rede Wi-Fi nova como **Pública**, e a liberação do firewall vale só para redes **Privadas**. Marque a rede como privada: **Configurações → Rede e Internet → Wi-Fi → (nome da rede) → Tipo de perfil de rede → Rede privada** (no Windows 10: *Configurações → Rede e Internet → Wi-Fi → clique na rede → Perfil de rede: Privado*).

## Dados e backup

O banco é criado no primeiro uso em `%LOCALAPPDATA%\Financas\financas.db`. Os registros de erro vão para a pasta `logs`, ao lado do banco (`erro-AAAAMMDD.txt`).

**Backup:** em *Configurações > Fazer backup* escolha um arquivo `.db` de destino; o programa copia o banco para lá. Para restaurar, feche o programa (inclusive o ícone da bandeja) e substitua `financas.db` pela cópia.

---

## Para desenvolvedores

### Requisitos

- Windows 10 ou 11 e [.NET 10 SDK](https://dotnet.microsoft.com/download)
- App Android: workload `maui-android` (`dotnet workload install maui-android`), JDK 17 e Android SDK
- Instalador: [Inno Setup](https://jrsoftware.org/isinfo.php) 6.3 ou superior

### Comandos

```powershell
dotnet build Financas.sln                      # compila tudo
dotnet test Financas.sln                       # roda os testes
dotnet run --project src/Financas.App          # abre o programa do Windows
```

**Dados de teste:** definindo `FINANCAS_DB` com o caminho de um arquivo `.db`, o programa usa esse banco (e a pasta `logs` ao lado dele) no lugar do padrão, sem tocar nos dados reais:

```powershell
$env:FINANCAS_DB = "$env:TEMP\financas-teste.db"
dotnet run --project src/Financas.App
```

### Gerar o instalador (com o app Android dentro)

```powershell
.\publish.ps1
```

O script publica o programa (self-contained, win-x64), gera o APK assinado do app Android em `artifacts/publish/app` e monta o instalador em `artifacts\installer\SistemaCasaMetasSetup-<versão>.exe`. Ele pede a senha da keystore quando precisa (sem mostrá-la na tela) e avisa no final, em amarelo, se o pacote saiu **sem** o app Android.

**Keystore do Android:** gere uma única vez, fora do repositório, e **guarde uma cópia segura** — sem a mesma chave o celular não aceita atualizar o app:

```powershell
keytool -genkeypair -v -keystore "$env:USERPROFILE\Documents\casametas.keystore" -alias casametas -keyalg RSA -keysize 2048 -validity 10000
[Environment]::SetEnvironmentVariable('CASAMETAS_KEYSTORE', "$env:USERPROFILE\Documents\casametas.keystore", 'User')
```

Arquivos `*.keystore` e `*.jks` estão no `.gitignore` e nunca devem ser versionados.

**Versões:** a versão do programa do Windows fica em `<Version>` de `src/Financas.App/Financas.App.csproj`. A cada nova versão do app Android, **aumente `ApplicationVersion`** (número inteiro) em `src/Financas.Mobile/Financas.Mobile.csproj`: é por ele que o computador avisa "Nova versão disponível" e que o Android aceita instalar por cima.

**Publicar uma versão:** depois do `publish.ps1`, crie uma *Release* no GitHub com a tag `v<versão>` e anexe o `SistemaCasaMetasSetup-<versão>.exe`.

### Estrutura da solução

| Projeto | Papel |
| --- | --- |
| `src/Financas.Domain` | Entidades, enums e regras puras (geração de ocorrências, datas) |
| `src/Financas.Application` | Casos de uso (lançamentos, edição com escopo, recorrências, painel, gráficos, lógica do celular) |
| `src/Financas.Infrastructure` | EF Core + SQLite, migrações, repositórios e unidade de trabalho |
| `src/Financas.Sync` | Protocolo de sincronização (envelope cifrado, mesclagem) |
| `src/Financas.Sync.Servidor` | Servidor local de sincronização embutido no programa do Windows |
| `src/Financas.App` | Programa do Windows (WPF, WPF-UI, LiveCharts2), bandeja e servidor |
| `src/Financas.Mobile` | App Android (.NET MAUI) |
| `tests/*` | Testes de domínio, serviços, sincronização e telas do Windows |
| `installer/` | Script do Inno Setup |
| `publish.ps1` | Gera o pacote e o instalador |
| `docs/superpowers` | Desenhos e planos de cada etapa do projeto |
