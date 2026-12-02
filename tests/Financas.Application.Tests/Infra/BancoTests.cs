using Financas.Application.Tests.Infra;
using Financas.Domain;
using Financas.Domain.Entidades;
using Financas.Infrastructure;
using Microsoft.Data.Sqlite;

namespace Financas.Application.Tests.Infra;

public class BancoTests
{
    [Fact]
    public async Task Inicializar_BancoNovo_CriaArquivoESeed()
    {
        await using var banco = await BancoTeste.CriarAsync();
        Assert.True(File.Exists(banco.Caminho));

        await using var uow = await banco.Fabrica.CriarAsync();
        var categorias = await uow.Categorias.TodasAsync();
        Assert.Equal(13, categorias.Count);
        Assert.Equal(9, categorias.Count(c => c.Tipo == TipoLancamento.Despesa));
        Assert.Equal(4, categorias.Count(c => c.Tipo == TipoLancamento.Recebimento));

        var painel = await uow.Painel.TodosAsync();
        Assert.Equal(8, painel.Count);
        Assert.Equal(
            new[] { TipoGrafico.DespesasPorCategoria, TipoGrafico.RecebidoXGasto, TipoGrafico.RecebimentosXDespesas },
            painel.Where(p => p.Visivel).Select(p => p.TipoGrafico).OrderBy(t => t).ToArray());
    }

    [Fact]
    public async Task Inicializar_DuasVezes_NaoDuplicaSeed()
    {
        await using var banco = await BancoTeste.CriarAsync();
        await new DbInicializador(banco.Caminho, PapelBanco.Pc).InicializarAsync();

        await using var uow = await banco.Fabrica.CriarAsync();
        Assert.Equal(13, (await uow.Categorias.TodasAsync()).Count);
        Assert.Equal(8, (await uow.Painel.TodosAsync()).Count);
    }

    /// <summary>
    /// No celular a sincronização (inclusive a do WorkManager) não bloqueia mais a tela: um lançamento gravado enquanto
    /// ela segura a transação espera o banco liberar (repetição do Microsoft.Data.Sqlite até o tempo do comando, 30 s
    /// por padrão) em vez de falhar com "database is locked".
    /// </summary>
    [Fact]
    public async Task Gravar_DuranteTransacaoDeOutraConexao_EsperaEmVezDeFalhar()
    {
        await using var banco = await BancoTeste.CriarAsync(papel: PapelBanco.Celular);
        var dentro = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task sincronizacao;
        await using (var uowSync = await banco.Fabrica.CriarAsync())
        {
            sincronizacao = uowSync.ExecutarEmTransacaoAsync(async () =>
            {
                await uowSync.Configuracoes.DefinirAsync("Teste.Sync", "1");
                dentro.SetResult();
                await Task.Delay(700);
            });
            await dentro.Task;

            await using (var uowTela = await banco.Fabrica.CriarAsync())
            {
                await uowTela.Configuracoes.DefinirAsync("Teste.Tela", "1");
                await uowTela.SalvarAsync(); // espera o commit da outra conexão
            }
            await sincronizacao;
        }

        await using var uow = await banco.Fabrica.CriarAsync();
        Assert.Equal("1", await uow.Configuracoes.ObterAsync("Teste.Sync"));
        Assert.Equal("1", await uow.Configuracoes.ObterAsync("Teste.Tela"));
    }

    [Fact]
    public async Task Valor_IdaEVolta_PreservaCentavos()
    {
        await using var banco = await BancoTeste.CriarAsync();
        Guid id1, id2;
        await using (var uow = await banco.Fabrica.CriarAsync())
        {
            var cat = (await uow.Categorias.TodasAsync()).First();
            var usuario = (await uow.Usuarios.TodosAsync()).First();
            var a = Novo(cat.Id, usuario.Id, 1234.56m);
            var b = Novo(cat.Id, usuario.Id, 0.01m);
            uow.Lancamentos.AdicionarVarios([a, b]);
            await uow.SalvarAsync();
            id1 = a.Id; id2 = b.Id;
        }

        await using var uow2 = await banco.Fabrica.CriarAsync();
        Assert.Equal(1234.56m, (await uow2.Lancamentos.ObterAsync(id1))!.Valor);
        Assert.Equal(0.01m, (await uow2.Lancamentos.ObterAsync(id2))!.Valor);
    }

    [Fact]
    public async Task Inicializar_ComMigrationPendente_CriaBackupAntes()
    {
        await using var banco = await BancoTeste.CriarAsync(inicializar: false);
        using (var conn = new SqliteConnection($"Data Source={banco.Caminho};Pooling=False"))
        {
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "CREATE TABLE x (id INTEGER)";
            cmd.ExecuteNonQuery();
        }

        await new DbInicializador(banco.Caminho, PapelBanco.Pc).InicializarAsync();

        var backup = Assert.Single(Directory.GetFiles(banco.Pasta, "financas.db.bak-*"));
        Assert.True(TabelaExiste(backup, "x"));
        Assert.False(TabelaExiste(backup, "Categorias"));
        Assert.True(TabelaExiste(banco.Caminho, "Categorias"));

        // Segunda inicialização: sem migrations pendentes, não cria novo backup.
        await new DbInicializador(banco.Caminho, PapelBanco.Pc).InicializarAsync();
        Assert.Single(Directory.GetFiles(banco.Pasta, "financas.db.bak-*"));

        await banco.InicializarAsync();
        await using var uow = await banco.Fabrica.CriarAsync();
        Assert.Equal(13, (await uow.Categorias.TodasAsync()).Count);
    }

    [Fact]
    public async Task Inicializar_ArquivoInvalido_LancaFalhaBancoComCaminho()
    {
        await using var banco = await BancoTeste.CriarAsync(inicializar: false);
        await File.WriteAllTextAsync(banco.Caminho, "lixo");

        var ex = await Assert.ThrowsAsync<FalhaBancoException>(() => new DbInicializador(banco.Caminho, PapelBanco.Pc).InicializarAsync());

        Assert.Equal(banco.Caminho, ex.Caminho);
        Assert.Equal("lixo", await File.ReadAllTextAsync(banco.Caminho));
    }

    [Fact]
    public async Task Inicializar_SemPainelComCategorias_RecriaSoPainel()
    {
        await using var banco = await BancoTeste.CriarAsync();
        await using (var uow = await banco.Fabrica.CriarAsync())
        {
            uow.Painel.SubstituirTodos([]);
            await uow.SalvarAsync();
        }

        await new DbInicializador(banco.Caminho, PapelBanco.Pc).InicializarAsync();

        await using var uow2 = await banco.Fabrica.CriarAsync();
        Assert.Equal(8, (await uow2.Painel.TodosAsync()).Count);
        Assert.Equal(13, (await uow2.Categorias.TodasAsync()).Count);
    }

    private static bool TabelaExiste(string arquivo, string tabela)
    {
        using var conn = new SqliteConnection($"Data Source={arquivo};Pooling=False;Mode=ReadOnly");
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name=$n";
        cmd.Parameters.AddWithValue("$n", tabela);
        return (long)cmd.ExecuteScalar()! > 0;
    }

    private static Lancamento Novo(Guid categoriaId, Guid usuarioId, decimal valor) => new()
    {
        Id = Guid.NewGuid(),
        UsuarioId = usuarioId,
        Tipo = TipoLancamento.Despesa,
        Descricao = "teste",
        Valor = valor,
        CategoriaId = categoriaId,
        DataVencimento = new DateOnly(2026, 12, 10),
        Status = StatusLancamento.Pendente,
    };
}
