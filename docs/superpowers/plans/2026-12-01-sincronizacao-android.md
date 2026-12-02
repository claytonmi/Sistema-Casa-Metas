# App Android e Sincronização — Plano de Implementação

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Família e usuários no Windows, app Android (.NET MAUI) com lançamentos completos e gráficos, e sincronização bidirecional pela rede local, sem servidor.

**Architecture:** As camadas Domain/Application/Infrastructure existentes passam a ter Ids `Guid`, exclusão marcada e carimbos de sincronização, e rodam nos dois apps. Um projeto `Financas.Sync` (contratos, criptografia, cliente de rede) e um `Financas.Sync.Servidor` (Kestrel + UDP, dentro do processo WPF) implementam o protocolo; a mesclagem fica em `Financas.Application/Sincronizacao`. O celular sempre inicia; o PC é a autoridade.

**Tech Stack:** .NET 10, WPF + WPF-UI 4.3.0, EF Core 10.0.15 + SQLite, ASP.NET Core (Kestrel, minimal API), .NET MAUI (net10.0-android), CommunityToolkit.Mvvm 8.4.2, LiveChartsCore 2.2.0 (WPF e Maui), QRCoder (WPF), ZXing.Net.Maui.Controls (leitura de QR), xUnit.

**Spec:** `docs/superpowers/specs/2026-12-01-sincronizacao-android-design.md` (e o design v1 `docs/superpowers/specs/2026-12-01-financas-design.md`). Ler os dois antes de qualquer tarefa.

## Global Constraints

- Target `net10.0` para Domain, Application, Infrastructure, Sync, Sync.Servidor; `net10.0-windows` para o App; `net10.0-android` para o Mobile, `SupportedOSPlatformVersion` 26 (Android 8.0).
- EF Core e Microsoft.Extensions.* fixados em **10.0.x** (10.0.15), como na v1.
- Textos de interface em **português do Brasil**; R$ e `dd/MM/yyyy` (cultura `pt-BR`) nos dois apps.
- "Hoje" e "agora" vêm **só** de `IRelogio` (`Hoje`, `AgoraUtc`); nunca `DateTime.Now` fora de `RelogioSistema`.
- Porta TCP de sincronização **47800**; porta UDP de descoberta **47801**. Versão do protocolo **1**.
- Chave da família: 32 bytes aleatórios (`RandomNumberGenerator`), guardada em `Configuracao` (`Familia.Chave`, base64), **sem DPAPI**.
- Toda mensagem de sincronização e de vínculo vai cifrada com **AES-GCM** (chave de 32 bytes, nonce de 12 bytes aleatório, tag de 16 bytes).
- Regra da v1 mantida: edição/exclusão em lote nunca altera item **Pago**; edição em lote só muda o dia, nunca o mês.
- Excluir lançamento, recorrência, categoria ou usuário = **marcar `Excluido = true`** (nunca `DELETE`), exceto `PainelGrafico` e `Configuracao` (locais).
- `PainelGrafico` e `Configuracao` **não sincronizam**.
- Categorias e usuários **só são criados/alterados no PC**; o celular os recebe.
- Sincronização só quando o app é aberto ou o usuário toca em Sincronizar; **nada em segundo plano**.
- Commits **só com o nome do usuário**: nenhuma linha `Co-Authored-By` nem menção a IA em commits ou PRs.
- Agentes não tiram screenshots da tela do usuário.

## Review Focus

1. **Resposta perdida**: o PC processou o pedido, mas o celular não recebeu a resposta (Wi-Fi caiu). Na próxima sincronização tudo converge, sem duplicar e sem perder. → teste `RespostaPerdida_ReenvioConvergeSemDuplicar` (Tarefa 7).
2. **Dois PCs de famílias diferentes na mesma rede**: o celular só fala com o da sua família. → teste `Descoberta_IgnoraOutraFamilia` (Tarefa 8).
3. **Relógio do celular atrasado horas**: a sincronização funciona e o app recebe o aviso de relógio. → teste `RelogioAtrasado_SincronizaEAvisa` (Tarefa 7).
4. **Ocorrência movida de mês com "só este" num lado enquanto o outro completa a janela**: não duplica. → teste `OcorrenciaMovidaDeMes_NaoReapareceNaGeracao` (Tarefa 2).
5. **Lançamento do celular com categoria que o PC desativou** antes de sincronizar: o lançamento é aceito, não se perde. → teste `CategoriaDesativada_LancamentoDoCelularEAceito` (Tarefa 6).

---

## Mapa de arquivos

```
src/Financas.Domain/
  Entidades/EntidadeSincronizavel.cs   (novo) base com campos de sync
  Entidades/Usuario.cs, Dispositivo.cs (novos)
  Entidades/Lancamento.cs, Recorrencia.cs, Categoria.cs (Guid + base)
  Enums.cs                              (+ IntencaoAlteracao, PapelBanco)
  Regras/IdDeterministico.cs            (novo) UUID v5
  Regras/GeradorOcorrencias.cs          (Ids determinísticos)
  IRelogio.cs                           (+ AgoraUtc)
src/Financas.Application/
  Abstracoes/IUnitOfWork.cs             (Guid, novos repositórios, AplicandoRemoto)
  Abstracoes/IContextoSincronizacao.cs  (novo) papel e dispositivo atual
  Usuarios/ (UsuarioService, UsuarioAtualService, FamiliaService, DispositivoService)
  Sincronizacao/ (DecisaoMesclagem, ServicoSincronizacaoPc, VinculoService, ServicoSincronizacaoCelular, EstadoSincronizacao)
src/Financas.Infrastructure/
  Sincronizacao/CarimboSincronizacaoInterceptor.cs (novo)
  Sincronizacao/EpocaBanco.cs           (novo) arquivo lateral .epoca
  MigracaoV1.cs                         (novo) cópia de dados v1 → v2
  Migrations/<ts>_Sincronizacao.cs      (nova migration)
src/Financas.Sync/                      (novo, net10.0) Contratos/, Cripto/, Rede/ (cliente)
src/Financas.Sync.Servidor/             (novo, net10.0 + Microsoft.AspNetCore.App)
src/Financas.App/                       (WPF) Família, Adicionar celular, seletor de usuário, host do servidor
src/Financas.Mobile/                    (novo, MAUI Android)
tests/Financas.Sync.Tests/              (novo)
```

---

### Task 1: Ids `Guid` e campos de sincronização em todas as camadas

Mudança transversal e mecânica: tudo precisa compilar e os 109 testes atuais passarem (ajustados para `Guid`) ao fim da tarefa.

**Files:**
- Create: `src/Financas.Domain/Entidades/EntidadeSincronizavel.cs`, `Entidades/Usuario.cs`, `Entidades/Dispositivo.cs`, `Regras/IdDeterministico.cs`
- Modify: `src/Financas.Domain/Entidades/{Lancamento,Recorrencia,Categoria}.cs`, `Enums.cs`, `IRelogio.cs`, `Regras/GeradorOcorrencias.cs`
- Modify: `src/Financas.Application/**` (todas as assinaturas `int id` → `Guid id`), `src/Financas.Infrastructure/{FinancasDbContext,SeedDados}.cs`, `Configuracoes/Mapeamentos.cs`, `Repositorios/Repositorios.cs`
- Modify: `src/Financas.App/**` (ViewModels/Views que guardam Ids), `src/Financas.App/Infra/RelogioSistema.cs`
- Create: `src/Financas.Infrastructure/Migrations/<ts>_Sincronizacao.cs` (via `dotnet ef migrations add Sincronizacao`, editada à mão — ver Step 6)
- Test: `tests/Financas.Domain.Tests/IdDeterministicoTests.cs`, `GeradorOcorrenciasTests.cs`; ajustar `tests/Financas.Application.Tests/**`, `Infra/RelogioFalso.cs`

**Interfaces:**
- Produces:
  - `public abstract class EntidadeSincronizavel { Guid Id; DateTime AlteradoEm /*UTC*/; Guid? AlteradoPorDispositivo; bool Excluido; long Versao; bool Gerado; bool PendenteEnvio; IntencaoAlteracao Intencao; }` (propriedades `{ get; set; }`)
  - `Lancamento : EntidadeSincronizavel` + `Guid CategoriaId`, `Guid? RecorrenciaId`, `Guid UsuarioId`, `long VersaoPagamento`
  - `Recorrencia : EntidadeSincronizavel` + `Guid CategoriaId`, `Guid UsuarioId`, `Guid? RecorrenciaOrigemId` (`GeradoAte` continua, mas é **local**)
  - `Categoria : EntidadeSincronizavel`; `Usuario : EntidadeSincronizavel { string Nome; bool Ativo = true; }`
  - `Dispositivo { Guid Id; Guid UsuarioId; string Nome; DateTime VinculadoEm; DateTime? UltimaSincronizacao; bool Revogado; }` (só PC, não sincroniza)
  - `enum IntencaoAlteracao { Normal, EdicaoEmLote, ExclusaoEmLote, Estorno, Exclusao }`; `enum PapelBanco { Pc, Celular }`
  - `IRelogio { DateOnly Hoje { get; } DateTime AgoraUtc { get; } }`
  - `static class IdDeterministico { Guid Criar(Guid espaco, string nome); Guid Ocorrencia(Guid recorrenciaId, DateOnly competencia); Guid Parcela(Guid recorrenciaId, int numero); Guid Divisao(Guid recorrenciaAntigaId, DateOnly corte); }` — UUID versão 5 (RFC 9562, SHA-1); nomes `"m:yyyy-MM"`, `"p:{numero}"`, `"d:yyyy-MM"`
  - `ILancamentoRepository`, `IRecorrenciaRepository`, `ICategoriaRepository`: todos os `int` de Id viram `Guid`
  - `IUnitOfWork` ganha `IUsuarioRepository Usuarios` (`TodosAsync()`, `ObterAsync(Guid)`, `Adicionar(Usuario)`) e `IDispositivoRepository Dispositivos` (`TodosAsync()`, `ObterAsync(Guid)`, `Adicionar(Dispositivo)`)

- [ ] **Step 1: Testes de `IdDeterministico`**

```csharp
[Fact] public void Criar_EhDeterministicoEVersao5()
{
    var ns = Guid.Parse("6ba7b810-9dad-11d1-80b4-00c04fd430c8"); // namespace DNS da RFC
    var id = IdDeterministico.Criar(ns, "www.example.com");
    Assert.Equal(Guid.Parse("2ed6657d-e927-568b-95e1-2665a8aea6a2"), id); // vetor conhecido de UUIDv5
    Assert.Equal(id, IdDeterministico.Criar(ns, "www.example.com"));
}
[Fact] public void Ocorrencia_DependeSoDoMesDeCompetencia()
{
    var r = Guid.NewGuid();
    Assert.Equal(IdDeterministico.Ocorrencia(r, new(2026, 3, 5)), IdDeterministico.Ocorrencia(r, new(2026, 3, 28)));
    Assert.NotEqual(IdDeterministico.Ocorrencia(r, new(2026, 3, 5)), IdDeterministico.Ocorrencia(r, new(2026, 4, 5)));
}
[Fact] public void Parcela_E_Divisao_DiferemDeOcorrencia() { /* mesmos argumentos → Ids diferentes entre os três */ }
```

- [ ] **Step 2: Testes do gerador com Ids determinísticos**

```csharp
[Fact] public void GerarFixoMensal_UsaIdDeOcorrenciaEMarcaGerado()
{
    var r = new Recorrencia { Id = Guid.NewGuid(), Tipo = TipoRecorrencia.FixoMensal, DataInicio = new(2026,1,10), DiaVencimento = 10, Valor = 50 };
    var itens = GeradorOcorrencias.GerarFixoMensal(r, new(2026,1,10));
    Assert.All(itens, l => Assert.Equal(IdDeterministico.Ocorrencia(r.Id, l.DataVencimento), l.Id));
    Assert.All(itens, l => Assert.True(l.Gerado));
}
[Fact] public void GerarParcelas_UsaIdDeParcela() { /* l.Id == IdDeterministico.Parcela(r.Id, l.NumeroParcela!.Value) */ }
```

- [ ] **Step 3: Rodar e ver falhar**

Run: `dotnet test tests/Financas.Domain.Tests`
Expected: FAIL de compilação (`IdDeterministico` inexistente).

- [ ] **Step 4: Implementar o Domain** (entidades, enums, `IRelogio.AgoraUtc`, `IdDeterministico`, gerador definindo `Id` e `Gerado = true`)

- [ ] **Step 5: Propagar `Guid` por Application, Infrastructure e App**

Repositórios, serviços, ViewModels e testes trocam `int` por `Guid`. Mapeamentos: chaves `Guid` com `ValueGeneratedNever()` (o código atribui `Guid.NewGuid()` ao criar; remover o `SalvarAsync` intermediário que existia só para gerar o Id da recorrência). Índices novos: `Versao` em Lancamentos, Recorrencias, Categorias, Usuarios. `UsuarioId` com FK `Restrict`. `RelogioSistema.AgoraUtc => DateTime.UtcNow`; `RelogioFalso` ganha `AgoraUtc` configurável (padrão `Hoje` ao meio-dia UTC). `SeedDados`: categorias com `Guid.NewGuid()`; cria um `Usuario { Nome = "" }` se não houver nenhum (o nome é preenchido na Tarefa 4). `LancamentoService`/`EdicaoService` recebem o `UsuarioId` do primeiro usuário ativo por enquanto (a Tarefa 4 troca por `IUsuarioAtual`).

- [ ] **Step 6: Migration `Sincronizacao`**

Gerar com `dotnet tool run dotnet-ef migrations add Sincronizacao -p src/Financas.Infrastructure -s src/Financas.Infrastructure` e **reescrever o `Up`** para não converter dados: (1) remover os índices das tabelas antigas; (2) `RenameTable` de `Lancamentos`, `Recorrencias`, `Categorias` para `V1_Lancamentos`, `V1_Recorrencias`, `V1_Categorias`; (3) criar as tabelas novas (`Lancamentos`, `Recorrencias`, `Categorias`, `Usuarios`, `Dispositivos`) com o esquema `Guid`. As tabelas `V1_*` ficam até a Tarefa 3. `Down` lança `NotSupportedException`.

- [ ] **Step 7: Rodar tudo**

Run: `dotnet build Financas.sln` e `dotnet test Financas.sln`
Expected: build sem erros; todos os testes passam (os 109 antigos + os novos).

- [ ] **Step 8: Commit**

```bash
git add -A src tests
git commit -m "refactor: Ids Guid e campos de sincronização em todas as camadas"
```

---

### Task 2: Comportamento de sincronização no banco e nas regras

**Files:**
- Create: `src/Financas.Application/Abstracoes/IContextoSincronizacao.cs`, `src/Financas.Infrastructure/Sincronizacao/CarimboSincronizacaoInterceptor.cs`
- Modify: `src/Financas.Infrastructure/{DependencyInjection,FinancasDbContext,UnitOfWork}.cs`, `Configuracoes/Mapeamentos.cs`, `Repositorios/Repositorios.cs`
- Modify: `src/Financas.Application/Lancamentos/{LancamentoService,EdicaoService}.cs`, `Recorrencias/RecorrenciaService.cs`, `Categorias/CategoriaService.cs`
- Test: `tests/Financas.Application.Tests/SincronizacaoBancoTests.cs`, ampliar `EdicaoServiceTests.cs`, `RecorrenciaServiceTests.cs`; `Infra/BancoTeste.cs` aceita `PapelBanco`

**Interfaces:**
- Consumes: Tarefa 1.
- Produces:
  - `interface IContextoSincronizacao { PapelBanco Papel { get; } Guid? DispositivoId { get; } }`
  - `IUnitOfWork.AplicandoRemoto { get; set; }` — quando `true`, o interceptor **não** sobrescreve `AlteradoEm`, `AlteradoPorDispositivo`, `Gerado`, `PendenteEnvio`, `Intencao`
  - `ILancamentoRepository.IdsExistentesAsync(IEnumerable<Guid> ids) : Task<HashSet<Guid>>` (ignora o filtro de excluídos)
  - Cada repositório sincronizável ganha `ObterIncluindoExcluidosAsync(Guid id)` e `AlteradosDesdeAsync(long versao)` (ignora o filtro; usado nas Tarefas 6 e 7)
  - `AddInfraestrutura(this IServiceCollection, string caminhoBanco, PapelBanco papel)`; `DbInicializador(string caminhoBanco, PapelBanco papel)` — no `Celular` o seed **não** cria categorias nem usuários
  - Chaves de `Configuracao` reservadas: `Sync.UltimaVersao` (PC)

Comportamento do interceptor (`SavingChangesAsync`), para entidades `EntidadeSincronizavel` em `Added`/`Modified`:
- Se `!AplicandoRemoto`: `AlteradoEm = relogio.AgoraUtc`; `AlteradoPorDispositivo = contexto.DispositivoId`; se `Modified`, `Gerado = false`; no `Celular`, `PendenteEnvio = true`.
- No `Pc` (sempre, inclusive aplicando remoto): `Versao = ++Sync.UltimaVersao` (mesmo `SaveChanges`); se um `Lancamento` passou a `Pago`, `VersaoPagamento = Versao`.
- No `Celular`, `Versao` nunca é alterado pelo interceptor (guarda a última versão recebida do PC).

- [ ] **Step 1: Testes do banco**

```csharp
[Fact] public async Task Remover_MarcaExcluidoESomeDasConsultas()  // DoPeriodoAsync não traz; IdsExistentesAsync traz
[Fact] public async Task Pc_CadaGravacaoRecebeVersaoCrescente()     // dois saves → Versao 1 e 2; Sync.UltimaVersao == 2
[Fact] public async Task Pc_DarBaixa_GravaVersaoPagamento()         // VersaoPagamento == Versao do save da baixa
[Fact] public async Task Celular_AlteracaoLocal_FicaPendenteEnvio() // PendenteEnvio == true; Versao inalterada
[Fact] public async Task EditarGerada_DesmarcaGerado()               // após EditarAsync(SoEste), Gerado == false
[Fact] public async Task AplicandoRemoto_PreservaCarimbosRecebidos() // AlteradoEm/AlteradoPorDispositivo/Gerado do objeto ficam
```

- [ ] **Step 2: Testes das regras com intenção e geração**

```csharp
[Fact] public async Task Estornar_GravaIntencaoEstorno()
[Fact] public async Task ExcluirSoEste_GravaIntencaoExclusao()
[Fact] public async Task EditarEmLote_GravaIntencaoEdicaoEmLoteNosAfetados()
[Fact] public async Task ExcluirEmLote_GravaIntencaoExclusaoEmLote()
[Fact] public async Task CompletarJanela_NaoRecriaOcorrenciaExcluida()
{   // GeradoAte = null (como num celular que recebeu a regra), ocorrência de março excluída
    // → CompletarJanelaAsync não cria nada com o Id de março
}
[Fact] public async Task OcorrenciaMovidaDeMes_NaoReapareceNaGeracao()
{   // ocorrência de março movida para abril com SoEste; zera GeradoAte; CompletarJanela
    // → existe 1 item com Id de março (em abril) e 1 com Id de abril; nenhum outro em abril
}
[Fact] public async Task EsteEProximos_NovaRegraTemIdDeDivisaoEOcorrenciasMovidasTemIdsDaNovaRegra()
{   // nova.Id == IdDeterministico.Divisao(antiga.Id, corte)
    // itens afetados antigos: Excluido == true; novos: Id == Ocorrencia(nova.Id, mês) (ou Parcela), Gerado == false
}
```

- [ ] **Step 3: Rodar e ver falhar** — `dotnet test tests/Financas.Application.Tests` → FAIL.

- [ ] **Step 4: Implementar**
  - `HasQueryFilter(x => !x.Excluido)` nas 4 entidades sincronizáveis; repositórios `Remover` marcam `Excluido = true` e `Intencao` vem do serviço.
  - Serviços definem `Intencao` em tudo que alteram (padrão `Normal`; lote → `EdicaoEmLote`/`ExclusaoEmLote`; `EstornarAsync` → `Estorno`; excluir "só este" → `Exclusao`).
  - `RecorrenciaService.CompletarJanelaAsync` e a criação filtram o resultado do gerador com `IdsExistentesAsync` antes de adicionar (`GeradoAte` continua sendo atualizado).
  - "Este e próximos": nova regra com `Id = IdDeterministico.Divisao(antiga.Id, corte)` (se já existir, reutiliza e atualiza); afetados pendentes são **copiados** com Id determinístico da nova regra (competência = mês do vencimento; parcelado: mesmo `NumeroParcela`) e os originais marcados `Excluido`.

- [ ] **Step 5: Rodar** — `dotnet test Financas.sln` → PASS.

- [ ] **Step 6: Commit** — `git commit -m "feat: exclusão marcada, carimbos de versão e geração idempotente"`

---

### Task 3: Migração dos dados da v1

**Files:**
- Create: `src/Financas.Infrastructure/MigracaoV1.cs`
- Modify: `src/Financas.Infrastructure/DbInicializador.cs`
- Test: `tests/Financas.Application.Tests/MigracaoV1Tests.cs`

**Interfaces:**
- Consumes: migration `Sincronizacao` (Tarefa 1), `IdDeterministico`.
- Produces: `internal static class MigracaoV1 { static Task<bool> ExecutarSePendenteAsync(FinancasDbContext db, IRelogio relogio) }` — chamada pelo `DbInicializador` logo após `MigrateAsync` e antes do seed; retorna `true` se copiou dados.

Algoritmo (uma transação; só roda se a tabela `V1_Lancamentos` existir):
1. Cria o `Usuario` dono (`Nome = ""`) se não existir.
2. Mapeia cada `V1_Categorias.Id` e `V1_Recorrencias.Id` para `Guid.NewGuid()`; copia com `AlteradoEm = AgoraUtc`, `UsuarioId` do dono.
3. Copia `V1_Lancamentos`: com `RecorrenciaId` → Id = `Parcela(recGuid, NumeroParcela)` se parcelado, senão `Ocorrencia(recGuid, DataVencimento)`; se esse Id já foi usado (ocorrência movida de mês na v1), usa `Guid.NewGuid()`. Sem recorrência → `Guid.NewGuid()`. `Gerado = false`. Preserva valores (centavos), status, pagamento, observação.
4. `RecorrenciaOrigemId` remapeado. `DROP TABLE` das três `V1_*`.

- [ ] **Step 1: Teste com banco v1 real**

```csharp
[Fact] public async Task BancoV1_MigraSemPerda()
{
    // cria banco aplicando só a migration "Inicial" (IMigrator.MigrateAsync("…_Inicial"))
    // insere via SQL: 2 categorias, 1 fixo mensal com 3 ocorrências (1 paga), 1 parcelado 3x, 1 único,
    //   e uma ocorrência movida de mês (duas com mesmo mês de vencimento na mesma regra)
    // roda DbInicializador
    // Assert: contagens iguais; somas de Valor e ValorPago iguais; status iguais;
    //   ocorrência de fixo tem Id == Ocorrencia(rec.Id, venc); parcela tem Id == Parcela(rec.Id, n);
    //   as duas do mesmo mês têm Ids distintos; tabelas V1_* não existem; existe backup .bak-*
}
[Fact] public async Task BancoNovo_NaoFazNada() // banco criado do zero: ExecutarSePendenteAsync retorna false
```

- [ ] **Step 2: Rodar e ver falhar**; **Step 3: Implementar**; **Step 4: Rodar** `dotnet test Financas.sln` → PASS.

- [ ] **Step 5: Commit** — `git commit -m "feat: migração dos dados da v1 para Ids Guid"`

---

### Task 4: Família, usuários e celulares no Windows

**Files:**
- Create: `src/Financas.Application/Usuarios/{FamiliaService,UsuarioService,UsuarioAtualService,DispositivoService}.cs`, `IUsuarioAtual.cs`
- Modify: `src/Financas.Application/DependencyInjection.cs`, `Lancamentos/{LancamentoService,EdicaoService}.cs` (usam `IUsuarioAtual`)
- Create (App): `Views/ConfigurarFamiliaDialogo.xaml(.cs)`, `ViewModels/ConfigurarFamiliaViewModel.cs`, `Views/UsuarioFormulario.xaml(.cs)`, seção "Família" em `Views/ConfiguracoesPage.xaml` + `ViewModels/FamiliaViewModel.cs`
- Modify (App): `MainWindow.xaml` (seletor "Lançando como" no `TitleBar`), `App.xaml.cs` (diálogo de família na abertura), `ViewModels/LancamentoItem.cs` + `Views/LancamentosPage.xaml` (coluna "Por")
- Test: `tests/Financas.Application.Tests/{FamiliaServiceTests,UsuarioServiceTests}.cs`

**Interfaces:**
- Produces:
  - `FamiliaService { Task<bool> EstaConfiguradaAsync(); Task ConfigurarAsync(string nomeFamilia, string nomePrimeiroUsuario); Task<(Guid Id, string Nome)> ObterAsync(); Task<byte[]> ObterChaveAsync(); Task RenomearAsync(string nome); }` — chaves `Familia.Id`, `Familia.Nome`, `Familia.Chave`; `ConfigurarAsync` gera Id e chave uma única vez e dá nome ao usuário dono (o de `Nome == ""`)
  - `UsuarioService { Task<List<Usuario>> TodosAsync(bool incluirInativos); Task<Guid> AdicionarAsync(string nome); Task RenomearAsync(Guid id, string nome); Task DefinirAtivoAsync(Guid id, bool ativo); }` — nome obrigatório (trim), único entre ativos (sem diferenciar maiúsculas); não permite desativar o último ativo
  - `interface IUsuarioAtual { Guid UsuarioId { get; } }`; `UsuarioAtualService : IUsuarioAtual { Task CarregarAsync(); Task DefinirAsync(Guid id); }` — chave `Usuario.Atual`; se inválido/inativo, cai no primeiro ativo
  - `DispositivoService { Task<List<Dispositivo>> TodosAsync(); Task RevogarAsync(Guid id); }`

- [ ] **Step 1: Testes**

```csharp
[Fact] public async Task Configurar_GeraChaveDe32BytesUmaVezSo()   // 2ª chamada mantém Id e chave; renomeia
[Fact] public async Task Configurar_DaNomeAoUsuarioDono()
[Fact] public async Task Adicionar_RejeitaNomeVazioOuDuplicado()   // RegraNegocioException
[Fact] public async Task Desativar_UltimoAtivo_Rejeita()
[Fact] public async Task Lancamento_FicaNoNomeDoUsuarioAtual()     // DefinirAsync(esposa) → CriarAsync → UsuarioId == esposa
```

- [ ] **Step 2: Rodar e ver falhar**; **Step 3: Implementar serviços**; **Step 4: Rodar** → PASS.

- [ ] **Step 5: Telas WPF**
  - Abertura: se `!EstaConfiguradaAsync()`, diálogo modal "Configurar família" (campos "Nome da família" e "Seu nome", ambos obrigatórios) antes da `MainWindow` ficar utilizável.
  - `TitleBar`: "Lançando como: [ComboBox de usuários ativos]".
  - Configurações → seção **Família**: nome (editável); lista de usuários (Adicionar, Renomear, Ativar/Desativar); lista de **celulares** (usuário, aparelho, "Última sincronização: dd/MM/yyyy HH:mm" ou "Nunca", botão Desvincular com confirmação); botões **Adicionar celular** e **Salvar APK** ficam visíveis mas desabilitados até a Tarefa 9.
  - Lançamentos: coluna "Por" com o nome do usuário.

- [ ] **Step 6: Verificar** — `dotnet build Financas.sln` sem erros; `dotnet test Financas.sln` PASS. (Checagem visual fica para o usuário.)

- [ ] **Step 7: Commit** — `git commit -m "feat: família, usuários e seletor de usuário no Windows"`

---

### Task 5: Projeto `Financas.Sync` — contratos e criptografia

**Files:**
- Create: `src/Financas.Sync/Financas.Sync.csproj` (net10.0), `Contratos/*.cs`, `Cripto/Envelope.cs`, `Cripto/Chaves.cs`, `Contratos/ConviteQr.cs`, `Contratos/Descoberta.cs`
- Create: `tests/Financas.Sync.Tests/Financas.Sync.Tests.csproj`, `CriptoTests.cs`, `ConviteQrTests.cs`
- Modify: `Financas.sln`; `src/Financas.Application/Financas.Application.csproj` (referência a `Financas.Sync`). `Financas.Sync` referencia só `Financas.Domain` (por `IntencaoAlteracao`) — nunca Application, para não criar ciclo.

**Interfaces:**
- Produces (namespace `Financas.Sync.Contratos`):
  - `interface ITransporteSincronizacao { Task<RespostaSync> SincronizarAsync(PedidoSync p, CancellationToken ct); }`
  - `class ErroSyncException(ErroSync erro) : Exception` e `class PcNaoEncontradoException : Exception`
  - `public static class Protocolo { public const int Versao = 1; public const int PortaTcp = 47800; public const int PortaUdp = 47801; }`
  - `record RegistroDto(string Tipo /*"Lancamento"|"Recorrencia"|"Categoria"|"Usuario"*/, Guid Id, long Versao, DateTime AlteradoEm, Guid? AlteradoPorDispositivo, bool Excluido, bool Gerado, IntencaoAlteracao Intencao, JsonElement Dados)` — `Dados` contém os campos próprios da entidade (sem `GeradoAte`, sem `PendenteEnvio`)
  - `record PedidoSync(int VersaoProtocolo, Guid DispositivoId, Guid Epoca, long Cursor, DateTime AgoraCelularUtc, IReadOnlyList<RegistroDto> Alteracoes)`
  - `record RespostaSync(Guid Epoca, long NovoCursor, DateTime AgoraPcUtc, IReadOnlyList<RegistroDto> Registros, int? VersaoAppDisponivel, string? TokenDownloadApp)`
  - `record PedidoVinculo(Guid FamiliaId, Guid UsuarioId, string NomeAparelho)`; `record RespostaVinculo(Guid DispositivoId, byte[] ChaveDispositivo, string NomeFamilia, string NomeUsuario)`
  - `record ErroSync(string Codigo /*"protocolo"|"revogado"|"familia"|"invalido"*/, string Mensagem)`
  - `static class Chaves { byte[] DerivarDispositivo(byte[] chaveFamilia, Guid dispositivoId); byte[] DerivarVinculo(string codigo); string NovoCodigoVinculo(); }` — HKDF-SHA256, 32 bytes; info `"casa-metas/dispositivo/v1"` e `"casa-metas/vinculo/v1"`; salt = bytes do Guid / vazio; código = 16 bytes aleatórios em base64url
  - `static class Envelope { byte[] Cifrar(byte[] chave, ReadOnlySpan<byte> aad, byte[] texto); byte[] Decifrar(byte[] chave, ReadOnlySpan<byte> aad, byte[] cifrado); }` — formato `nonce(12) | tag(16) | cifrado`; falha → `CryptographicException`
  - `static class ConviteQr { string Montar(string host, int porta, Guid familiaId, string nomeFamilia, Guid usuarioId, string codigo); bool TentarLer(string url, out Convite c); }`, `record Convite(Uri BaseUrl, Guid FamiliaId, string NomeFamilia, Guid UsuarioId, string Codigo)` — formato `http://{host}:{porta}/app#v=1&f={familiaId}&n={nome urlencoded}&u={usuarioId}&c={codigo}`
  - `static class Descoberta { byte[] Pergunta(); bool EhPergunta(ReadOnlySpan<byte> b); byte[] Resposta(Guid familiaId, int porta); bool TentarLerResposta(ReadOnlySpan<byte> b, out Guid familiaId, out int porta); }` — pergunta = ASCII `"CASAMETAS?1"`, resposta = JSON `{"f":"…","p":47800}`

- [ ] **Step 1: Testes**

```csharp
[Fact] public void Envelope_IdaEVolta()
[Fact] public void Envelope_ChaveErrada_Falha()       // Assert.ThrowsAny<CryptographicException>
[Fact] public void Envelope_AadDiferente_Falha()
[Fact] public void DerivarDispositivo_EhDeterministicoEDifereEntreDispositivos()
[Fact] public void ConviteQr_IdaEVolta_ComNomeAcentuado()  // "Família Ilíbio"
[Fact] public void ConviteQr_CodigoFicaNoFragmento()       // new Uri(url).PathAndQuery == "/app"
[Fact] public void ConviteQr_UrlDeOutroSite_Rejeita()      // TentarLer("https://exemplo.com") == false
[Fact] public void Descoberta_IdaEVolta()
```

- [ ] **Step 2: Rodar e ver falhar**; **Step 3: Implementar**; **Step 4: Rodar** `dotnet test tests/Financas.Sync.Tests` → PASS.

- [ ] **Step 5: Commit** — `git commit -m "feat: contratos e criptografia do protocolo de sincronização"`

---

### Task 6: Mesclagem e vínculo no PC

**Files:**
- Create: `src/Financas.Application/Sincronizacao/{DecisaoMesclagem,ServicoSincronizacaoPc,VinculoService,ConversorRegistros}.cs`, `src/Financas.Infrastructure/Sincronizacao/EpocaBanco.cs`
- Modify: `src/Financas.Application/DependencyInjection.cs`, `src/Financas.Infrastructure/DbInicializador.cs` (chama `EpocaBanco` no papel `Pc`)
- Test: `tests/Financas.Sync.Tests/{DecisaoMesclagemTests,ServicoSincronizacaoPcTests,VinculoServiceTests}.cs` (com `BancoTeste` copiado/compartilhado da Application.Tests)

**Interfaces:**
- Consumes: Tarefas 2, 4, 5.
- Produces:
  - `static class ConversorRegistros { RegistroDto ParaDto(EntidadeSincronizavel e); void AplicarEm(RegistroDto d, EntidadeSincronizavel destino); EntidadeSincronizavel Novo(RegistroDto d); }`
  - `static class DecisaoMesclagem { bool Aplicar(RegistroDto recebido, EntidadeSincronizavel? local); }` (regra abaixo)
  - `ServicoSincronizacaoPc { Task<RespostaSync> ProcessarAsync(PedidoSync p); }` — lança `ErroSyncException(ErroSync)` para protocolo diferente ou dispositivo revogado/inexistente
  - `VinculoService { string AbrirJanela(Guid usuarioId); void FecharJanela(); bool JanelaAberta { get; } Task<RespostaVinculo> ConcluirAsync(string codigo, PedidoVinculo p); event Action<Dispositivo>? Vinculado; }` — código de uso único; `ConcluirAsync` exige janela aberta, código igual, `FamiliaId` e `UsuarioId` válidos; cria `Dispositivo` e devolve `Chaves.DerivarDispositivo(chaveFamilia, dispositivo.Id)`
  - `EpocaBanco.Garantir(string caminhoBanco, IConfiguracaoRepository)` — `Banco.Epoca` (Guid) no banco **e** no arquivo `{caminhoBanco}.epoca`; se diferentes ou arquivo ausente, gera nova época e grava nos dois

Regra `DecisaoMesclagem.Aplicar` (Lancamento; para os demais tipos, só "local nulo" e "mais recente"):

```
se local == null → true
se recebido.Gerado → false
recPago = recebido.Status == Pago && !recebido.Excluido;  locPago = local.Status == Pago && !local.Excluido
maisRecente = (recebido.AlteradoEm, recebido.AlteradoPorDispositivo) > (local.AlteradoEm, local.AlteradoPorDispositivo)
se locPago && !recPago → recebido.Intencao ∈ {Estorno, Exclusao} && recebido.Versao >= local.VersaoPagamento && maisRecente
se recPago && !locPago → (local.Intencao ∈ {Estorno, Exclusao} && local.Versao > recebido.Versao) ? maisRecente : true
senão → maisRecente
```

`ProcessarAsync`: numa transação, com `AplicandoRemoto = true`: aplica cada alteração (`Categoria` e `Usuario` vindos do celular são **ignorados**); depois **limpeza**: marca `Excluido` todo lançamento `Gerado && Pendente && !Excluido` cuja regra esteja excluída ou cujo mês esteja fora de `[DataInicio, DataFim]` da regra; grava `Dispositivo.UltimaSincronizacao`. Resposta: se `p.Epoca != época atual`, `Registros` = **tudo** (inclusive excluídos); senão, tudo com `Versao > p.Cursor` **mais** o estado atual de cada Id recebido. `NovoCursor = Sync.UltimaVersao`.

- [ ] **Step 1: Testes da decisão (tabela)**

```csharp
[Theory] /* casos */ public void Decidir(...)
// local nulo → aplica
// recebido gerado, local existe → não aplica
// ambos pendentes, recebido mais novo → aplica; mais velho → não
// local pago, recebido pendente com EdicaoEmLote mais novo → NÃO aplica (baixa sobrevive)
// local pago, recebido Estorno com Versao >= VersaoPagamento e mais novo → aplica
// local pago, recebido Estorno com Versao < VersaoPagamento → não aplica
// recebido pago, local pendente por EdicaoEmLote mais novo → aplica (baixa sobrevive)
// recebido pago, local excluído por ExclusaoEmLote → aplica
// recebido pago, local Estorno com Versao > recebido.Versao e local mais novo → não aplica
```

- [ ] **Step 2: Testes do serviço**

```csharp
[Fact] public async Task Processar_InsereNovoEDevolveCursor()
[Fact] public async Task Processar_IgnoraCategoriaVindaDoCelular()
[Fact] public async Task CategoriaDesativada_LancamentoDoCelularEAceito()
[Fact] public async Task Processar_RegraEncerrada_LimpaOcorrenciasGeradasExcedentes() // pagas e editadas ficam
[Fact] public async Task Processar_DispositivoRevogado_Recusa()      // ErroSync.Codigo == "revogado"
[Fact] public async Task Processar_ProtocoloDiferente_Recusa()       // "protocolo"
[Fact] public async Task Processar_EpocaDiferente_DevolveTudo()
[Fact] public async Task Processar_AlteracaoRecusada_DevolveEstadoAtualDoPc()
[Fact] public async Task EpocaBanco_BancoRestauradoDeBackup_GeraNovaEpoca()
[Fact] public async Task Vinculo_JanelaFechada_Recusa(); Vinculo_CodigoUsadoDuasVezes_Recusa(); Vinculo_CriaDispositivoEChaveDerivada()
```

- [ ] **Step 3: Rodar e ver falhar**; **Step 4: Implementar**; **Step 5: Rodar** `dotnet test Financas.sln` → PASS.

- [ ] **Step 6: Commit** — `git commit -m "feat: mesclagem e vínculo de celulares no PC"`

---

### Task 7: Sincronização no celular e cenários ponta a ponta

**Files:**
- Create: `src/Financas.Application/Sincronizacao/{ServicoSincronizacaoCelular,EstadoSincronizacao}.cs`
- Test: `tests/Financas.Sync.Tests/CenariosTests.cs` (PC + 2 celulares, cada um com seu `BancoTeste`, `RelogioFalso` e um transporte em memória que chama `ServicoSincronizacaoPc` direto)

**Interfaces:**
- Consumes: Tarefas 2, 5, 6.
- Produces:
  - Usa `ITransporteSincronizacao` da Tarefa 5 (erros do PC chegam como `ErroSyncException`; PC inalcançável como `PcNaoEncontradoException`)
  - `EstadoSincronizacao` (chaves em `Configuracao` do celular): `Sync.Cursor`, `Sync.Epoca`, `Sync.Ultima` (UTC), `Sync.Endereco`, `Dispositivo.Id`, `Familia.Id`, `Familia.Nome`, `Usuario.Id`, `Sync.Revogado`
  - `ServicoSincronizacaoCelular { Task<ResultadoSync> SincronizarAsync(ITransporteSincronizacao t, CancellationToken ct); Task<int> PendentesAsync(); }`
  - `record ResultadoSync(bool Sucesso, DateTime? UltimaSincronizacao, bool AvisoRelogio, int? VersaoAppDisponivel, string? TokenDownloadApp, string? Erro)`

`SincronizarAsync`: monta `PedidoSync` com todos os `PendenteEnvio` (e, se `Sync.Epoca` vazio ou o PC responder época diferente, reenvia **tudo** com cursor 0 numa segunda rodada); aplica a resposta com `AplicandoRemoto = true` (insere/sobrescreve, `Versao` = recebida, `PendenteEnvio = false`); grava cursor, época e `Sync.Ultima`; roda `RecorrenciaService.CompletarJanelaAsync`. `AvisoRelogio = |AgoraPcUtc − AgoraCelularUtc| > 5 min`. Erro `"revogado"` grava `Sync.Revogado = true` e não apaga nada. A UI bloqueia edições durante a chamada (Tarefa 11), então não há alterações locais concorrentes.

- [ ] **Step 1: Cenários (todos devem passar)**

```csharp
[Fact] public async Task LancamentoNoCelular_ChegaAoPcEAoOutroCelular()   // inclusive UsuarioId e "Por"
[Fact] public async Task FixoCriadoNoCelular_JanelaNosDoisLados_ZeroDuplicatas() // contagem por mês == 1
[Fact] public async Task EdicaoConcorrente_UltimaVence()
[Fact] public async Task BaixaNoCelular_EdicaoEmLoteNoPc_BaixaSobrevive()
[Fact] public async Task ExclusaoPropaga_ENaoRessuscitaNaGeracao()
[Fact] public async Task DivisaoNosDoisLadosMesmoMes_Converge()
[Fact] public async Task RegraEncerradaNumLado_JanelaCompletadaNoOutro_ExcedentesSomem()
[Fact] public async Task BancoDoPcRestaurado_CelularReenviaTudo_NadaSePerde()
[Fact] public async Task Desvinculado_DadosFicam_RevinculadoMesmaFamilia_EnviaPendentes()
[Fact] public async Task RespostaPerdida_ReenvioConvergeSemDuplicar()   // transporte processa no PC e lança antes de devolver
[Fact] public async Task RelogioAtrasado_SincronizaEAvisa()             // relógio do celular 2h atrás → Sucesso && AvisoRelogio
[Fact] public async Task CategoriasEUsuarios_SoDescemDoPc()
```

- [ ] **Step 2: Rodar e ver falhar**; **Step 3: Implementar**; **Step 4: Rodar** `dotnet test Financas.sln` → PASS.

- [ ] **Step 5: Commit** — `git commit -m "feat: sincronização do lado do celular com cenários ponta a ponta"`

---

### Task 8: Rede — servidor no PC e cliente

**Files:**
- Create: `src/Financas.Sync.Servidor/Financas.Sync.Servidor.csproj` (net10.0, `<FrameworkReference Include="Microsoft.AspNetCore.App" />`), `ServidorSincronizacao.cs`, `RespondedorDescoberta.cs`
- Create: `src/Financas.Sync/Rede/{TransporteHttp,ClienteDescoberta,ClienteVinculo}.cs`
- Test: `tests/Financas.Sync.Tests/RedeTests.cs`

**Interfaces:**
- Consumes: Tarefas 5, 6.
- Produces:
  - `ServidorSincronizacao(ServicoSincronizacaoPc sync, VinculoService vinculo, FamiliaService familia, IFonteApk apk) { Task IniciarAsync(int porta, CancellationToken ct); Task PararAsync(); }`
    - `POST /sync` — cabeçalho `X-Dispositivo: {guid}`; corpo = `Envelope` com chave `DerivarDispositivo(chaveFamilia, id)`, AAD = `"{id}|{Protocolo.Versao}"`; resposta cifrada igual. Falha de decifragem → 401 sem corpo. `ErroSyncException` → 409 com `ErroSync` cifrado.
    - `POST /vincular` — corpo cifrado com `DerivarVinculo(codigo)`, AAD `"vinculo|1"`; cabeçalho `X-Familia`; resposta cifrada com a mesma chave. Janela fechada → 404.
    - `GET /app` — devolve o APK (`application/vnd.android.package-archive`, `Content-Disposition: attachment; filename=CasaMetas.apk`) **só** com a janela de vínculo aberta ou com `?t={token}` válido (emitido em `RespostaSync.TokenDownloadApp`, validade 10 min); senão 404.
  - `interface IFonteApk { string? Caminho { get; } int? VersionCode { get; } }`
  - `RespondedorDescoberta(Guid familiaId, int portaTcp) { Task ExecutarAsync(int portaUdp, CancellationToken ct); }` — responde a `Descoberta.Pergunta()` com `Descoberta.Resposta`
  - `TransporteHttp(Uri baseUrl, Guid dispositivoId, byte[] chave) : ITransporteSincronizacao` (timeout 15 s; falha de conexão → `PcNaoEncontradoException`)
  - `ClienteDescoberta { Task<Uri?> ProcurarAsync(Guid familiaId, TimeSpan espera, CancellationToken ct); }` — broadcast em `255.255.255.255:47801`, aceita só respostas da `familiaId`
  - `ClienteVinculo { Task<RespostaVinculo> VincularAsync(Convite c, string nomeAparelho, CancellationToken ct); }`

- [ ] **Step 1: Testes em loopback** (porta 0/livre em `127.0.0.1`)

```csharp
[Fact] public async Task Sync_PorHttp_IdaEVolta()
[Fact] public async Task Sync_ChaveErrada_401()
[Fact] public async Task Vincular_PorHttp_DepoisSincroniza()
[Fact] public async Task App_SemJanelaNemToken_404(); App_ComJanelaAberta_DevolveApk(); App_TokenExpirado_404()
[Fact] public async Task Descoberta_EncontraPc()        // responder em 127.0.0.1; cliente aceita endereço de loopback no teste
[Fact] public async Task Descoberta_IgnoraOutraFamilia() // dois respondedores, famílias diferentes → só a certa
```

- [ ] **Step 2: Rodar e ver falhar**; **Step 3: Implementar** (o endereço de broadcast e a porta UDP são parâmetros com padrão, para o teste usar loopback); **Step 4: Rodar** → PASS.

- [ ] **Step 5: Commit** — `git commit -m "feat: servidor de sincronização no PC, descoberta e cliente de rede"`

---

### Task 9: Windows — servidor ligado, Adicionar celular e última sincronização

**Files:**
- Modify: `src/Financas.App/Financas.App.csproj` (refs `Financas.Sync.Servidor`; pacote `QRCoder`), `App.xaml.cs` (inicia servidor e respondedor UDP após o banco; para no `OnExit`)
- Create: `src/Financas.App/Infra/FonteApkLocal.cs` (`{pasta do exe}\app\CasaMetas.apk` + `versao.txt`), `Views/AdicionarCelularDialogo.xaml(.cs)`, `ViewModels/AdicionarCelularViewModel.cs`
- Modify: `ViewModels/FamiliaViewModel.cs` (habilita "Adicionar celular" e "Salvar APK"), `Views/InicioPage.xaml` + `InicioViewModel.cs` (linha "Celulares: Clayton — hoje 19:42 · Esposa — nunca")

**Interfaces:**
- Consumes: Tarefas 4, 6, 8.
- Adicionar celular: escolhe usuário → `VinculoService.AbrirJanela` → QR (`ConviteQr.Montar` com o IPv4 da interface de rede ativa, não loopback) + 3 passos: "1. Aponte a câmera do celular para o QR e baixe o app. 2. Instale (o Android vai pedir para permitir esta fonte uma vez). 3. Abra o app, toque em **Vincular** e leia este QR de novo." Fecha sozinho no evento `Vinculado`; `FecharJanela` ao fechar. Sem APK disponível: mostra o QR mesmo assim com aviso "APK não incluído nesta instalação".
- Salvar APK: `SaveFileDialog` copiando o APK; desabilitado sem APK.
- Porta 47800 ocupada: o sistema abre normalmente e mostra aviso em Configurações → Família ("Sincronização indisponível: porta 47800 em uso").

- [ ] **Step 1: Teste do IP** — `tests/Financas.Sync.Tests/EnderecoLocalTests.cs`: `EnderecoLocal.Escolher(interfaces)` prefere IPv4 privado de interface `Up` não loopback/virtual. Rodar → FAIL; implementar em `Financas.Sync.Servidor/EnderecoLocal.cs`; rodar → PASS.
- [ ] **Step 2: Implementar a integração WPF**
- [ ] **Step 3: Verificar** — `dotnet build Financas.sln`; `dotnet test Financas.sln` PASS; rodar o app com `FINANCAS_DB` apontando para um banco temporário e confirmar com `Test-NetConnection 127.0.0.1 -Port 47800` que a porta escuta. (Checagem visual do diálogo fica para o usuário.)
- [ ] **Step 4: Commit** — `git commit -m "feat: servidor de sincronização no Windows e diálogo Adicionar celular"`

---

### Task 10: Empacotamento — firewall, APK e versão 2.0.0

**Files:**
- Modify: `installer/Financas.iss`, `publish.ps1`, `src/Financas.App/Financas.App.csproj` (`<Version>2.0.0</Version>`), `README.md`

Requisitos:
- Instalador continua `PrivilegesRequired=lowest`, mesmo `AppId`, mesma pasta (atualiza a v1 por cima). No fim da instalação executa **elevado** (`ShellExec` com verbo `runas`) `netsh advfirewall firewall add rule` para o executável: entrada TCP 47800 e UDP 47801, `profile=private`, nome "Sistema Casa & Metas - Sincronização" (removendo antes regra com o mesmo nome). Se o usuário negar o UAC, mostra mensagem explicando que os celulares não vão encontrar o PC até reinstalar. A desinstalação remove a regra (também elevada).
- `publish.ps1`: se `src/Financas.Mobile` existir e o workload `maui-android` estiver instalado, publica o APK (`dotnet publish src/Financas.Mobile -f net10.0-android -c Release -p:AndroidPackageFormat=apk`) assinado com a keystore indicada por `$env:CASAMETAS_KEYSTORE` (+ `CASAMETAS_KEYSTORE_SENHA`, alias `casametas`); copia para `artifacts/publish/app/CasaMetas.apk` e grava `app/versao.txt` com o `ApplicationVersion`. Sem keystore ou workload: avisa e segue sem APK. A keystore **nunca** fica no repositório (`.gitignore`: `*.keystore`, `*.jks`).
- README: seção "App Android" (gerar keystore com `keytool`, guardar cópia, variáveis de ambiente) e "Vincular celular".

- [ ] **Step 1: Implementar**; **Step 2: Verificar** — `.\publish.ps1` roda sem erro (sem Inno/keystore, cai nos avisos); `artifacts/publish` contém o exe. **Step 3: Commit** — `git commit -m "build: firewall no instalador, APK no pacote e versão 2.0.0"`

---

### Task 11: App Android — base, vínculo e sincronização

**Files:**
- Create: `src/Financas.Mobile/` (MAUI, `net10.0-android`, `ApplicationId` `br.casametas.app`, `ApplicationDisplayVersion` 2.0.0, `ApplicationVersion` 1), `MauiProgram.cs`, `App.xaml`, `AppShell.xaml`, `Infra/{RelogioCelular,ContextoSincronizacaoCelular,CofreChaves}.cs`, `Views/VincularPage.xaml`, `ViewModels/{VincularViewModel,SincronizacaoViewModel}.cs`
- Modify: `Financas.sln`

**Interfaces:**
- Consumes: Tarefas 2, 5, 7, 8.
- `CofreChaves` usa `SecureStorage` (`casametas.chave_dispositivo`); banco em `FileSystem.AppDataDirectory/financas.db`, `PapelBanco.Celular`.
- Vincular (primeira abertura, ou celular revogado/sem vínculo): botão "Ler QR do computador" (ZXing.Net.Maui, permissão de câmera com explicação se negada) → `ConviteQr.TentarLer` → `ClienteVinculo` → grava estado e chave → primeira sincronização.
- Ao abrir (`OnStart`/`OnResume`) e no botão ⟳: `ClienteDescoberta` (2 s) → fallback `Sync.Endereco` → `TransporteHttp` → `ServicoSincronizacaoCelular`. Enquanto sincroniza, overlay "Sincronizando…" bloqueia a navegação.
- Barra de status no topo: "Última sinc.: hoje 19:42" / "Computador não encontrado — confira se está no Wi-Fi de casa e o sistema aberto" / "Celular desvinculado — somente leitura · N alterações não enviadas [Vincular de novo]" / "Relógio do celular diferente do computador" / "Nova versão disponível [Baixar]" (abre `{baseUrl}/app?t={token}` no navegador). Revogado deixa as telas de lançamento em somente leitura. Vincular de novo a **outra** família pede confirmação e apaga o banco local.

- [ ] **Step 0: Ambiente** — verificar `dotnet workload list` (precisa `maui-android`), Android SDK e JDK. **Se faltar algo, parar e pedir confirmação ao usuário** listando o que será instalado (`dotnet workload install maui-android`, JDK 17, Android SDK via `-t:InstallAndroidDependencies`).
- [ ] **Step 1: Criar o projeto e o DI**; **Step 2: Vincular e sincronizar**
- [ ] **Step 3: Verificar** — `dotnet build src/Financas.Mobile -f net10.0-android` sem erros; `dotnet test Financas.sln` PASS. (Teste em aparelho fica para o usuário.)
- [ ] **Step 4: Commit** — `git commit -m "feat: app Android com vínculo por QR e sincronização"`

---

### Task 12: App Android — Lançamentos

**Files:**
- Create: `src/Financas.Mobile/Views/{LancamentosPage,LancamentoFormularioPage,DarBaixaPage}.xaml(.cs)`, `ViewModels/{LancamentosViewModel,LancamentoFormularioViewModel,DarBaixaViewModel,LancamentoItem}.cs`

Requisitos (mesmos serviços da Application; mesmas mensagens de erro de `RegraNegocioException`; valores com `ValorParser`):
- Lista do mês com ‹ mês ›, filtros Todos/Vencidos/A vencer/Despesas/Recebimentos (Vencidos e A vencer de qualquer mês, como no Windows), cada item com descrição, categoria (cor), valor, vencimento, status e **"por {usuário}"**.
- Botão (+): formulário completo — tipo, descrição, valor, categoria (só ativas do tipo), vencimento, repetição (Único / Fixo mensal com data final opcional / Parcelado com total e parcela atual), "Já pago", observação.
- Tocar no item: Dar baixa (data e valor pago), Estornar, Editar, Excluir; itens com repetição perguntam o escopo (Só este / Este e próximos / Todos) e avisam que pagos não são alterados.
- Em modo somente leitura (revogado), ações ficam desabilitadas.

- [ ] **Step 1: Implementar**; **Step 2: Verificar** — build Android sem erros; `dotnet test Financas.sln` PASS. **Step 3: Commit** — `git commit -m "feat: lançamentos no app Android"`

---

### Task 13: App Android — Início e gráficos

**Files:**
- Create: `src/Financas.Mobile/Views/{InicioPage,PersonalizarPainelPage}.xaml(.cs)`, `ViewModels/{InicioViewModel,PersonalizarPainelViewModel}.cs`, `ViewModels/Graficos/*` (pacote `LiveChartsCore.SkiaSharpView.Maui` 2.2.0)

Requisitos: cards Recebido / Gasto / Saldo (realizado e previsto, como §10.5 da v1), alertas "N vencidas · N a vencer" que levam ao filtro correspondente, gráficos do `PainelService` local (todos com largura total no celular; `Tamanho` ignorado), estado vazio quando não há valores, tela Personalizar (visível e ordem) salva só no aparelho. Tema claro/escuro segue o sistema.

- [ ] **Step 1: Implementar**; **Step 2: Verificar** — build Android sem erros; `dotnet test Financas.sln` PASS. **Step 3: Commit** — `git commit -m "feat: início e gráficos no app Android"`
