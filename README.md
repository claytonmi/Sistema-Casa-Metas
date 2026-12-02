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
