# Finanças — Documento de Design

Data: 2026-12-01 · Status: rascunho para aprovação

## 1. Intenção

Um sistema desktop de finanças pessoais para Windows, usado por uma pessoa no próprio computador. Serve para controlar **despesas e recebimentos por mês**, incluindo **lançamentos futuros, contas fixas, mensalidades e parcelamentos**, e para enxergar a situação do mês num **painel inicial com gráficos que o usuário escolhe**.

A aparência é prioridade: o app deve parecer um app moderno do Windows 11, não um formulário antigo. O código deve seguir padrões de projeto reconhecíveis (camadas, MVVM, Repository/Service, injeção de dependência) para ser fácil de manter.

## 2. Objetivos

- Cadastrar, editar e excluir lançamentos de **Recebimento** e **Despesa**, com categoria, vencimento e situação (Pendente / Pago-Recebido).
- Suportar **repetição**: único, fixo mensal (com ou sem fim) e parcelado.
- **Dar baixa** em lançamentos pendentes, registrando data e valor efetivo.
- Painel **Início** com totais do mês (realizado e previsto), alerta de contas vencidas e a vencer, e **gráficos personalizáveis** (quais aparecem, ordem, tamanho).
- Navegar entre meses.
- Gerenciar categorias (já vem com categorias padrão).
- Banco **SQLite criado automaticamente** na primeira execução, sem configuração do usuário.
- Instalador para Windows.

## 3. Não-objetivos (fora desta versão)

- Vários usuários, login ou senha.
- Contas bancárias, cartões de crédito e fatura, transferências entre contas.
- Saldo acumulado entre meses, saldo inicial de conta.
- Sincronização, nuvem, versão mobile ou web.
- Importação de extrato (OFX/CSV), exportação para Excel.
- Orçamentos e metas por categoria.
- Várias moedas.

## 4. Anti-objetivos (o que faria o projeto falhar mesmo funcionando)

- **Perder ou corromper dados** do usuário (ex.: uma edição de recorrência apagar baixas já feitas).
- Visual com cara de "formulário Windows Forms".
- Exigir que o usuário configure banco, caminhos ou qualquer coisa técnica para começar a usar.

## 5. Restrições

- Somente Windows 10/11.
- .NET 10 (SDK instalado na máquina: 10.0.402).
- Interface em **português do Brasil**, valores em R$ e datas no formato dd/MM/yyyy (cultura `pt-BR`).
- Banco local SQLite, arquivo único.

## 6. Abordagens consideradas

| Abordagem | Prós | Contras |
|---|---|---|
| Java + JavaFX (+ AtlantaFX) | Multiplataforma; usuário conhece Java | Visual exige muito CSS manual para parecer moderno |
| Java + Spring Boot web local | Caminho curto para web/mobile no futuro | Pesado para app pessoal; servidor rodando; instalação menos natural |
| **C# + WPF + WPF-UI (escolhida)** | Visual Fluent do Windows 11 quase pronto; LiveCharts2 com gráficos bonitos; ótimo ferramental | Só Windows |

O usuário domina as duas linguagens e escolheu **C# com WPF** por ter a melhor aparência. A pasta do projeto é `D:\Projetos C#\Finanças`.

## 7. Decisões tomadas com o usuário

- **Plataforma:** app desktop C# WPF.
- **Layout:** menu lateral (NavigationView) com as telas **Início**, **Lançamentos**, **Categorias** e **Configurações** (rodapé do menu). Tema escuro/claro no estilo Windows 11.
- **Início é só consulta**; o cadastro fica na tela Lançamentos.
- **Lançamentos futuros, contas fixas, mensalidades e parcelados** são suportados.
- **Painel personalizável:** o usuário escolhe quais gráficos aparecem.

## 8. Arquitetura (decisões do assistente, revisáveis)

### 8.1 Pilha

- **WPF-UI** (`Wpf.Ui`) — tema Fluent, NavigationView, Mica, controles modernos.
- **LiveCharts2** (`LiveChartsCore.SkiaSharpView.WPF`) — gráficos.
- **CommunityToolkit.Mvvm** — ObservableObject, RelayCommand, mensagens.
- **Microsoft.Extensions.Hosting** — injeção de dependência e ciclo de vida.
- **Entity Framework Core + Microsoft.EntityFrameworkCore.Sqlite** — acesso a dados, migrations.
- **xUnit** — testes.

### 8.2 Solução em camadas

```
Financas.sln
├─ src/
│  ├─ Financas.Domain          entidades, enums, regras puras (sem dependências)
│  ├─ Financas.Application     serviços/casos de uso, interfaces de repositório, DTOs
│  ├─ Financas.Infrastructure  EF Core DbContext, migrations, repositórios, seed
│  └─ Financas.App             WPF: Views (XAML), ViewModels (MVVM), bootstrap/DI
└─ tests/
   ├─ Financas.Domain.Tests
   └─ Financas.Application.Tests   (com SQLite em memória)
```

Dependências apontam para dentro: App → Application → Domain; Infrastructure → Application/Domain. A App só conversa com serviços, nunca com o DbContext.

### 8.3 Banco de dados

- Arquivo em `%LOCALAPPDATA%\Financas\financas.db`.
- Na inicialização: cria a pasta, aplica `Database.Migrate()` e roda o seed (categorias padrão e configuração padrão do painel) apenas se o banco estiver vazio.
- **Valores monetários são gravados como inteiro em centavos** (`long`) via value converter, porque o SQLite não tem tipo decimal e soma/ordenação de `decimal` como texto no EF Core falha. No domínio, o tipo é `decimal`.
- Antes de aplicar uma migration num banco existente, copiar o arquivo para `financas.db.bak-<data>` (protege contra o anti-objetivo de perda de dados).

## 9. Modelo de dados

**Categoria**
- Id, Nome, Tipo (`Recebimento` | `Despesa`), Cor (hex), Ativa (bool)
- Categorias padrão — Despesa: Moradia, Mercado, Transporte, Saúde, Educação, Lazer, Contas (luz, água, internet), Assinaturas, Outros. Recebimento: Salário, Freelance, Rendimentos, Outros.
- Não pode ser excluída se tiver lançamentos; nesse caso, o app oferece **desativar** (some das listas de seleção, continua nos lançamentos antigos).

**Recorrencia** (a "regra" de algo que se repete)
- Id, Tipo (`FixoMensal` | `Parcelado`), TipoLancamento, Descricao, Valor, CategoriaId
- DataInicio, DiaVencimento, DataFim (nula = sem fim; para parcelado, calculada), TotalParcelas (só parcelado)
- **GeradoAte**: data da última ocorrência já materializada. O serviço de completar a janela só gera ocorrências **depois** dessa data, então uma ocorrência excluída com "só este" nunca volta.
- RecorrenciaOrigemId (nula): quando "este e os próximos" divide uma regra, a nova aponta para a antiga. Serve para manter a numeração de parcelas e para auditoria.

**Lancamento** (cada ocorrência concreta, inclusive as futuras)
- Id, Tipo (`Recebimento` | `Despesa`), Descricao, Valor, CategoriaId
- DataVencimento
- Status (`Pendente` | `Pago`) — "Pago" é exibido como "Recebido" quando o tipo é Recebimento
- DataPagamento (nula se pendente), ValorPago (nulo se pendente; pode diferir de Valor)
- RecorrenciaId (nula se único), NumeroParcela (só parcelado; exibido "3/10")
- Observacao (opcional)

**PainelGrafico** (preferência do painel)
- Id, TipoGrafico (enum do catálogo), Visivel, Ordem, Tamanho (`Metade` | `Inteiro`)

**Configuracao**
- Chave, Valor — ex.: `Tema` = `Sistema` | `Claro` | `Escuro`.

## 10. Regras de negócio

### 10.1 Mês de um lançamento
Um lançamento pertence ao mês da sua **DataVencimento**, esteja pago ou não. (Decisão do assistente: é o comportamento mais previsível para quem pensa em "contas do mês".)

### 10.2 Repetição
- **Único:** cria um Lancamento, sem Recorrencia.
- **Fixo mensal:** cria uma Recorrencia e **materializa as ocorrências até 12 meses à frente** a partir de hoje (ou até DataFim). A cada abertura do app, um serviço completa a janela de 12 meses para recorrências ativas. Se DiaVencimento não existe no mês (ex.: 31 em fevereiro), usa o último dia do mês.
- **Parcelado:** o usuário informa o **valor total** e o **número de parcelas**; o sistema divide e coloca a diferença de centavos na **primeira** parcela. Todas as parcelas são criadas de uma vez, descrição exibida com "n/N". (Decisão do assistente.)

### 10.2.1 Compromissos que começaram no passado (decidido pelo usuário)
- **Fixo mensal** com início no passado: a geração começa no **mês atual** (ou em DataInicio, se for futura). Nenhuma ocorrência anterior é criada — evita "vencidas" falsas.
- **Parcelado** já em andamento: o formulário tem o campo **"Parcela atual"** (padrão 1). Informando 4 de 10, são criadas só as parcelas 4 a 10, com a numeração "4/10"…"10/10"; a 4ª vence na data informada e as seguintes mês a mês. O valor total informado é o da compra inteira; cada parcela continua sendo total ÷ 10.
- O preenchimento automático de "Pago" para datas passadas (10.4) vale só para o lançamento Único ou para a primeira ocorrência gerada; as demais nascem Pendentes.

### 10.3 Editar/excluir algo que se repete
Ao editar ou excluir um lançamento com RecorrenciaId, o app pergunta o escopo:
- **Só este:** altera/remove apenas essa ocorrência.
- **Este e os próximos:** altera a Recorrencia a partir desta data (encerra a regra antiga na véspera e cria uma nova regra a partir desta ocorrência) e aplica a mudança às ocorrências **pendentes** desta em diante. Excluir: encerra a regra e remove as ocorrências **pendentes** desta em diante.
- **Todos:** aplica a todas as ocorrências **pendentes** da recorrência.

**Regra de proteção:** nenhuma operação em lote altera ou remove ocorrências já **pagas**. Elas só mudam se editadas individualmente.

Detalhes (decisões do assistente):
- **"Só este"** nunca altera a Recorrencia; **"Todos"** e **"Este e os próximos"** alteram a regra, então ocorrências geradas depois já saem com o novo valor/descrição/categoria.
- **Parcelado:** o valor editado em lote é o **valor de cada parcela** (não um novo total). A numeração é da ocorrência e não muda: a parcela 3 continua "3/10" mesmo após dividir a regra. O número de parcelas **não pode ser alterado** depois de criado (para isso, exclui-se e recria-se). Excluir uma parcela do meio com "só este" é permitido.
- **O que pode ser editado em lote:** descrição, valor, categoria e dia de vencimento. **Tipo** (Recebimento/Despesa) e **forma de repetição** só podem ser escolhidos na criação; um Único não vira Fixo mensal pela edição.
- **Encerrar repetição:** ação própria num Fixo mensal ("Encerrar a partir de…"), que define DataFim e remove as ocorrências pendentes posteriores — equivale a excluir "este e os próximos".

### 10.4 Baixa
- Ação "Dar baixa" (Pagar/Receber) num pendente: abre um diálogo com data (padrão hoje) e valor (padrão = Valor). Grava Status=Pago, DataPagamento, ValorPago.
- Ação "Estornar baixa" volta para Pendente.
- Ao cadastrar um lançamento com data igual ou anterior a hoje, o formulário já sugere "Pago" marcado; para datas futuras, "Pendente".

### 10.5 Totais do mês (cards do Início)
- **Recebimentos:** realizado = soma de ValorPago dos recebimentos pagos; previsto = realizado + soma de Valor dos recebimentos pendentes.
- **Despesas:** mesma lógica.
- **Saldo do mês:** realizado = recebido − pago; previsto = recebimentos previstos − despesas previstas.
- Não há saldo acumulado entre meses (ver não-objetivos).

### 10.6 Alertas
- **Vencidas:** pendentes com DataVencimento < hoje (de qualquer mês).
- **A vencer:** pendentes com vencimento entre hoje e hoje + 7 dias.
- Exibidos como faixa (InfoBar) no topo do Início, com contagem e total; clicar leva à tela Lançamentos já filtrada.

## 11. Telas

### 11.1 Início
- Cabeçalho com navegação de mês `‹ Dezembro 2026 ›` e botão "Personalizar painel".
- Faixa de alertas (vencidas / a vencer), se houver.
- Três cards fixos: Recebimentos, Despesas, Saldo — valor realizado em destaque e previsto abaixo.
- Grade de gráficos conforme a preferência do usuário (2 colunas; "Inteiro" ocupa as duas).
- Bloco "Últimos lançamentos" (5 mais recentes do mês).
- Referência visual: mockup "A — Painel com menu lateral" aprovado em `.superpowers/brainstorm/` do projeto Java (layout, não pixel-perfect).

### 11.2 Catálogo de gráficos
Todos respeitam o mês selecionado.

| # | Gráfico | Tipo | Padrão |
|---|---|---|---|
| 1 | Despesas por categoria | Rosca | Visível, Metade |
| 2 | Recebimentos por categoria | Rosca | Oculto, Metade |
| 3 | Recebido x Gasto (últimos 6 meses até o mês selecionado) | Barras agrupadas | Visível, Metade |
| 4 | Evolução do saldo no mês, dia a dia (realizado x previsto) | Linha | Oculto, Inteiro |
| 5 | Previsto x Realizado (recebimentos e despesas) | Barras | Oculto, Metade |
| 6 | Fixos x Variáveis (despesas com recorrência x sem) | Rosca | Oculto, Metade |
| 7 | Maiores despesas do mês (top 5) | Barras horizontais | Oculto, Metade |

No gráfico 4, a curva **realizada** acumula cada item no dia da **DataPagamento**; se o pagamento caiu fora do mês selecionado, o item entra no dia do vencimento. A curva **prevista** usa sempre o vencimento. (Decisão do assistente.)

Os gráficos de categoria usam a Cor da categoria. Mês sem dados mostra um estado vazio ("Nenhum lançamento neste mês"), não um gráfico em branco.

### 11.3 Personalizar painel
Diálogo com a lista do catálogo: caixa de marcar (visível), seletor de tamanho (Metade/Inteiro) e setas ↑ ↓ para ordem. "Salvar" grava em PainelGrafico e atualiza o Início; "Restaurar padrão" volta à tabela acima. Arrastar para reordenar é opcional (fica a critério do construtor).

### 11.4 Lançamentos
- Navegação de mês igual ao Início.
- Filtros: tipo, situação (todos/pendentes/pagos/vencidos), categoria, busca por descrição.
- Lista (DataGrid estilizado): vencimento, descrição (com "n/N" e ícone de repetição), categoria, valor (verde/vermelho), situação, ações (dar baixa, editar, excluir).
- Rodapé com totais da lista filtrada.
- Botão "Novo lançamento" abre formulário (painel lateral ou diálogo, a critério do construtor) com: tipo, descrição, valor, categoria (filtrada pelo tipo), data de vencimento, repetição (Único / Fixo mensal / Parcelado) com campos condicionais (data fim opcional; nº de parcelas), situação, observação.
- Validação: descrição obrigatória, valor > 0, categoria obrigatória, parcelas entre 2 e 360.

### 11.5 Categorias
Lista agrupada por tipo, com cor; criar, renomear, trocar cor, desativar/reativar, excluir (só sem lançamentos).

### 11.6 Configurações
- Tema: Sistema / Claro / Escuro (aplica na hora).
- Local do banco (somente leitura) com botão "Abrir pasta".
- "Fazer backup": salva uma cópia do `.db` onde o usuário escolher.
- Versão do app.

## 12. Empacotamento

- `dotnet publish` self-contained, win-x64.
- Instalador com **Inno Setup** (atalho no menu Iniciar e opcionalmente na área de trabalho; desinstalação **não** apaga `%LOCALAPPDATA%\Financas`). Decisão do assistente; Velopack/MSIX são alternativas aceitáveis.
- O banco é criado na primeira execução, não pelo instalador — assim também funciona rodando direto do build.

## 13. Testes

- Domain/Application com xUnit: geração de recorrências (fixo mensal, dia 31, janela de 12 meses, data fim), divisão de parcelas com centavos, escopos de edição/exclusão (incluindo a regra de proteção das pagas), cálculo de totais realizados/previstos, alertas.
- Repositórios e serviços contra SQLite em memória.
- Views/ViewModels: sem testes automatizados de UI nesta versão; verificação manual rodando o app.

## 14. Deixado ao construtor

- Ordem de implementação e divisão em etapas.
- Detalhes visuais finos (espaçamentos, ícones, animações) dentro do estilo Fluent/WPF-UI.
- Formulário de lançamento em painel lateral ou diálogo; arrastar-e-soltar no personalizar painel.
- Nomes internos de classes e organização de pastas dentro de cada projeto.
