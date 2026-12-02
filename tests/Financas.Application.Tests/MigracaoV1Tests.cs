using Financas.Domain;
using Financas.Domain.Entidades;
using Financas.Application.Recorrencias;
using Financas.Domain.Regras;
using Financas.Infrastructure;
using Financas.Application.Tests.Infra;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Financas.Application.Tests;

public class MigracaoV1Tests
{
    private const string MigrationInicial = "20261201213947_Inicial";
    private static readonly DateTime Agora = new(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);

    private static FinancasDbContext Abrir(string caminho) =>
        new(new DbContextOptionsBuilder<FinancasDbContext>().UseSqlite(FinancasDbContext.StringConexao(caminho)).Options);

    private static void Sql(string caminho, string sql)
    {
        using var conn = new SqliteConnection(FinancasDbContext.StringConexao(caminho));
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }

    private static T Escalar<T>(string caminho, string sql)
    {
        using var conn = new SqliteConnection(FinancasDbContext.StringConexao(caminho));
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        return (T)Convert.ChangeType(cmd.ExecuteScalar()!, typeof(T));
    }

    /// <summary>Cria um banco apenas com a migration Inicial (esquema da v1) e insere dados via SQL.</summary>
    private static async Task CriarBancoV1Async(string caminho)
    {
        await using (var db = Abrir(caminho))
            await db.GetService<IMigrator>().MigrateAsync(MigrationInicial);

        Sql(caminho, """
            INSERT INTO Categorias (Id, Nome, Tipo, Cor, Ativa) VALUES (1, 'Mercado', 'Despesa', '#81C784', 1);
            INSERT INTO Categorias (Id, Nome, Tipo, Cor, Ativa) VALUES (2, 'Salário', 'Recebimento', '#2E7D32', 0);

            -- Fixo mensal (despesa) + a regra derivada de uma divisão (RecorrenciaOrigemId)
            INSERT INTO Recorrencias (Id, Tipo, TipoLancamento, Descricao, Valor, CategoriaId, DataInicio, DiaVencimento, DataFim, TotalParcelas, GeradoAte, RecorrenciaOrigemId)
              VALUES (1, 'FixoMensal', 'Despesa', 'Aluguel', 150050, 1, '2026-10-01', 10, '2026-11-30', NULL, '2026-11-01', NULL);
            INSERT INTO Recorrencias (Id, Tipo, TipoLancamento, Descricao, Valor, CategoriaId, DataInicio, DiaVencimento, DataFim, TotalParcelas, GeradoAte, RecorrenciaOrigemId)
              VALUES (2, 'FixoMensal', 'Despesa', 'Aluguel novo', 170000, 1, '2026-12-01', 10, NULL, NULL, NULL, 1);
            -- Parcelado 3x
            INSERT INTO Recorrencias (Id, Tipo, TipoLancamento, Descricao, Valor, CategoriaId, DataInicio, DiaVencimento, DataFim, TotalParcelas, GeradoAte, RecorrenciaOrigemId)
              VALUES (3, 'Parcelado', 'Despesa', 'Geladeira', 33333, 1, '2026-10-05', 5, NULL, 3, NULL, NULL);

            -- Fixo: out (paga), nov, dez e uma segunda de dez (ocorrência movida de mês na v1)
            INSERT INTO Lancamentos (Id, Tipo, Descricao, Valor, CategoriaId, DataVencimento, Status, DataPagamento, ValorPago, RecorrenciaId, NumeroParcela, Observacao)
              VALUES (1, 'Despesa', 'Aluguel', 150050, 1, '2026-10-10', 'Pago', '2026-10-09', 149999, 1, NULL, 'pago adiantado');
            INSERT INTO Lancamentos (Id, Tipo, Descricao, Valor, CategoriaId, DataVencimento, Status, DataPagamento, ValorPago, RecorrenciaId, NumeroParcela, Observacao)
              VALUES (2, 'Despesa', 'Aluguel', 150050, 1, '2026-11-10', 'Pendente', NULL, NULL, 1, NULL, NULL);
            INSERT INTO Lancamentos (Id, Tipo, Descricao, Valor, CategoriaId, DataVencimento, Status, DataPagamento, ValorPago, RecorrenciaId, NumeroParcela, Observacao)
              VALUES (3, 'Despesa', 'Aluguel', 150050, 1, '2026-12-10', 'Pendente', NULL, NULL, 1, NULL, NULL);
            INSERT INTO Lancamentos (Id, Tipo, Descricao, Valor, CategoriaId, DataVencimento, Status, DataPagamento, ValorPago, RecorrenciaId, NumeroParcela, Observacao)
              VALUES (4, 'Despesa', 'Aluguel (movido)', 150050, 1, '2026-12-20', 'Pendente', NULL, NULL, 1, NULL, 'só este');
            -- Parcelas
            INSERT INTO Lancamentos (Id, Tipo, Descricao, Valor, CategoriaId, DataVencimento, Status, DataPagamento, ValorPago, RecorrenciaId, NumeroParcela, Observacao)
              VALUES (5, 'Despesa', 'Geladeira 1/3', 33333, 1, '2026-10-05', 'Pago', '2026-10-05', 33333, 3, 1, NULL);
            INSERT INTO Lancamentos (Id, Tipo, Descricao, Valor, CategoriaId, DataVencimento, Status, DataPagamento, ValorPago, RecorrenciaId, NumeroParcela, Observacao)
              VALUES (6, 'Despesa', 'Geladeira 2/3', 33333, 1, '2026-11-05', 'Pendente', NULL, NULL, 3, 2, NULL);
            INSERT INTO Lancamentos (Id, Tipo, Descricao, Valor, CategoriaId, DataVencimento, Status, DataPagamento, ValorPago, RecorrenciaId, NumeroParcela, Observacao)
              VALUES (7, 'Despesa', 'Geladeira 3/3', 33334, 1, '2026-12-05', 'Pendente', NULL, NULL, 3, 3, NULL);
            -- Único
            INSERT INTO Lancamentos (Id, Tipo, Descricao, Valor, CategoriaId, DataVencimento, Status, DataPagamento, ValorPago, RecorrenciaId, NumeroParcela, Observacao)
              VALUES (8, 'Recebimento', 'Bônus', 99999, 2, '2026-12-15', 'Pendente', NULL, NULL, NULL, NULL, 'extra');

            INSERT INTO Painel (TipoGrafico, Visivel, Ordem, Tamanho) VALUES ('Pizza', 1, 0, 'Grande');
            INSERT INTO Configuracoes (Chave, Valor) VALUES ('Tema', 'escuro');
            """);
    }

    [Fact]
    public async Task BancoV1_MigraSemPerda()
    {
        var pasta = Path.Combine(Path.GetTempPath(), "financas-teste-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(pasta);
        try
        {
            var caminho = Path.Combine(pasta, "financas.db");
            await CriarBancoV1Async(caminho);
            var relogio = new RelogioFalso(new DateOnly(2026, 12, 1)) { AgoraUtcFixo = Agora };

            await new DbInicializador(caminho, PapelBanco.Pc, relogio).InicializarAsync();

            await using var db = Abrir(caminho);
            var lancs = await db.Lancamentos.IgnoreQueryFilters().OrderBy(l => l.DataVencimento).ThenBy(l => l.Descricao).ToListAsync();
            var recs = await db.Recorrencias.IgnoreQueryFilters().ToListAsync();
            var cats = await db.Categorias.ToListAsync();

            // Contagens (nenhuma categoria padrão extra, nenhum usuário extra).
            Assert.Equal(8, lancs.Count);
            Assert.Equal(3, recs.Count);
            Assert.Equal(2, cats.Count);
            var dono = Assert.Single(await db.Usuarios.ToListAsync());
            Assert.Equal("", dono.Nome);

            // Somas e status.
            Assert.Equal(150050m * 4 / 100 + 33333m / 100 * 2 + 33334m / 100 + 99999m / 100, lancs.Sum(l => l.Valor));
            Assert.Equal(1499.99m + 333.33m, lancs.Sum(l => l.ValorPago ?? 0));
            Assert.Equal(2, lancs.Count(l => l.Status == StatusLancamento.Pago));
            Assert.Equal(new DateOnly(2026, 10, 9), lancs.Single(l => l.Observacao == "pago adiantado").DataPagamento);
            Assert.Equal("extra", lancs.Single(l => l.Descricao == "Bônus").Observacao);
            Assert.Equal(1500.50m, recs.Single(r => r.Descricao == "Aluguel").Valor);

            // Recorrências e categorias.
            var aluguel = recs.Single(r => r.Descricao == "Aluguel");
            var novo = recs.Single(r => r.Descricao == "Aluguel novo");
            var geladeira = recs.Single(r => r.Descricao == "Geladeira");
            Assert.Equal(aluguel.Id, novo.RecorrenciaOrigemId);
            Assert.Equal(new DateOnly(2026, 11, 30), aluguel.DataFim);
            Assert.Equal(new DateOnly(2026, 11, 1), aluguel.GeradoAte);
            Assert.Equal(3, geladeira.TotalParcelas);
            Assert.False(cats.Single(c => c.Nome == "Salário").Ativa);
            Assert.Equal(TipoLancamento.Recebimento, cats.Single(c => c.Nome == "Salário").Tipo);

            // Ids determinísticos.
            Assert.Equal(IdDeterministico.Ocorrencia(aluguel.Id, new DateOnly(2026, 10, 10)), lancs.Single(l => l.DataVencimento == new DateOnly(2026, 10, 10)).Id);
            Assert.Equal(IdDeterministico.Ocorrencia(aluguel.Id, new DateOnly(2026, 11, 10)), lancs.Single(l => l.DataVencimento == new DateOnly(2026, 11, 10)).Id);
            foreach (var n in new[] { 1, 2, 3 })
                Assert.Equal(IdDeterministico.Parcela(geladeira.Id, n), lancs.Single(l => l.RecorrenciaId == geladeira.Id && l.NumeroParcela == n).Id);

            // As duas de dezembro (mesma regra, mesmo mês): Ids distintos; só uma usa o Id da competência.
            var dez = lancs.Where(l => l.RecorrenciaId == aluguel.Id && l.DataVencimento.Month == 12).ToList();
            Assert.Equal(2, dez.Count);
            Assert.NotEqual(dez[0].Id, dez[1].Id);
            Assert.Single(dez, l => l.Id == IdDeterministico.Ocorrencia(aluguel.Id, new DateOnly(2026, 12, 1)));
            Assert.Equal(lancs.Count, lancs.Select(l => l.Id).Distinct().Count());

            // Carimbos de sincronização.
            foreach (var x in lancs.Cast<EntidadeSincronizavel>().Concat(recs).Concat(cats))
            {
                Assert.Equal(Agora, x.AlteradoEm);
                Assert.True(x.Versao > 0);
                Assert.False(x.Gerado);
                Assert.False(x.PendenteEnvio);
                Assert.False(x.Excluido);
                Assert.Equal(IntencaoAlteracao.Normal, x.Intencao);
            }
            Assert.All(lancs, l => Assert.Equal(dono.Id, l.UsuarioId));
            Assert.All(recs, r => Assert.Equal(dono.Id, r.UsuarioId));
            Assert.All(lancs.Where(l => l.Status == StatusLancamento.Pago), l => Assert.Equal(l.Versao, l.VersaoPagamento));

            // Tabelas antigas removidas; backup existe; Painel e Configuracoes preservados.
            Assert.Equal(0, Escalar<int>(caminho, "SELECT COUNT(*) FROM sqlite_master WHERE name LIKE 'V1\\_%' ESCAPE '\\'"));
            Assert.NotEmpty(Directory.GetFiles(pasta, "financas.db.bak-*"));
            Assert.Equal("escuro", Escalar<string>(caminho, "SELECT Valor FROM Configuracoes WHERE Chave = 'Tema'"));
            Assert.Equal(1, Escalar<int>(caminho, "SELECT COUNT(*) FROM Painel"));
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            try { Directory.Delete(pasta, recursive: true); } catch (IOException) { }
        }
    }

    [Fact]
    public async Task BancoV1_SegundaInicializacaoNaoMudaNada()
    {
        var pasta = Path.Combine(Path.GetTempPath(), "financas-teste-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(pasta);
        try
        {
            var caminho = Path.Combine(pasta, "financas.db");
            await CriarBancoV1Async(caminho);
            var relogio = new RelogioFalso(new DateOnly(2026, 12, 1)) { AgoraUtcFixo = Agora };
            await new DbInicializador(caminho, PapelBanco.Pc, relogio).InicializarAsync();
            var antes = Escalar<string>(caminho, "SELECT group_concat(Id || ':' || Versao, ',') FROM (SELECT Id, Versao FROM Lancamentos ORDER BY Id)");

            await new DbInicializador(caminho, PapelBanco.Pc, relogio).InicializarAsync();

            Assert.Equal(8, Escalar<int>(caminho, "SELECT COUNT(*) FROM Lancamentos"));
            Assert.Equal(2, Escalar<int>(caminho, "SELECT COUNT(*) FROM Categorias"));
            Assert.Equal(1, Escalar<int>(caminho, "SELECT COUNT(*) FROM Usuarios"));
            Assert.Equal(antes, Escalar<string>(caminho, "SELECT group_concat(Id || ':' || Versao, ',') FROM (SELECT Id, Versao FROM Lancamentos ORDER BY Id)"));
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            try { Directory.Delete(pasta, recursive: true); } catch (IOException) { }
        }
    }

    [Fact]
    public async Task BancoV1_FalhaNaCopia_NaoDeixaNadaPelaMetadeEProximaAberturaTentaDeNovo()
    {
        var pasta = Path.Combine(Path.GetTempPath(), "financas-teste-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(pasta);
        try
        {
            var caminho = Path.Combine(pasta, "financas.db");
            await CriarBancoV1Async(caminho);
            // Dado inválido na v1 (enum desconhecido) faz a cópia falhar no meio.
            Sql(caminho, "UPDATE Lancamentos SET Status = 'Quebrado' WHERE Id = 8");
            var relogio = new RelogioFalso(new DateOnly(2026, 12, 1)) { AgoraUtcFixo = Agora };

            await Assert.ThrowsAsync<FalhaBancoException>(() => new DbInicializador(caminho, PapelBanco.Pc, relogio).InicializarAsync());

            // Nada copiado, tabelas antigas intactas.
            Assert.Equal(0, Escalar<int>(caminho, "SELECT COUNT(*) FROM Lancamentos"));
            Assert.Equal(0, Escalar<int>(caminho, "SELECT COUNT(*) FROM Categorias"));
            Assert.Equal(0, Escalar<int>(caminho, "SELECT COUNT(*) FROM Usuarios"));
            Assert.Equal(8, Escalar<int>(caminho, "SELECT COUNT(*) FROM V1_Lancamentos"));

            // Corrigido o dado, a próxima abertura copia tudo.
            Sql(caminho, "UPDATE V1_Lancamentos SET Status = 'Pendente' WHERE Id = 8");
            await new DbInicializador(caminho, PapelBanco.Pc, relogio).InicializarAsync();
            Assert.Equal(8, Escalar<int>(caminho, "SELECT COUNT(*) FROM Lancamentos"));
            Assert.Equal(2, Escalar<int>(caminho, "SELECT COUNT(*) FROM Categorias"));
            Assert.Equal(0, Escalar<int>(caminho, "SELECT COUNT(*) FROM sqlite_master WHERE name LIKE 'V1\\_%' ESCAPE '\\'"));
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            try { Directory.Delete(pasta, recursive: true); } catch (IOException) { }
        }
    }

    private static async Task<(BancoTeste Banco, Guid RecId)> BancoFixoComBuracosAsync()
    {
        var banco = await BancoTeste.CriarAsync(inicializar: false);
        await using (var db = Abrir(banco.Caminho))
            await db.GetService<IMigrator>().MigrateAsync(MigrationInicial);
        const string colunas = "(Id, Tipo, Descricao, Valor, CategoriaId, DataVencimento, Status, DataPagamento, ValorPago, RecorrenciaId, NumeroParcela, Observacao)";
        Sql(banco.Caminho, $"""
            INSERT INTO Categorias (Id, Nome, Tipo, Cor, Ativa) VALUES (1, 'Mercado', 'Despesa', '#81C784', 1);
            INSERT INTO Recorrencias (Id, Tipo, TipoLancamento, Descricao, Valor, CategoriaId, DataInicio, DiaVencimento, DataFim, TotalParcelas, GeradoAte, RecorrenciaOrigemId)
              VALUES (1, 'FixoMensal', 'Despesa', 'Internet', 10000, 1, '2026-01-01', 10, NULL, NULL, '2026-06-01', NULL);
            INSERT INTO Lancamentos {colunas} VALUES (1, 'Despesa', 'Internet', 10000, 1, '2026-01-10', 'Pendente', NULL, NULL, 1, NULL, NULL);
            INSERT INTO Lancamentos {colunas} VALUES (2, 'Despesa', 'Internet', 10000, 1, '2026-02-10', 'Pendente', NULL, NULL, 1, NULL, NULL);
            INSERT INTO Lancamentos {colunas} VALUES (3, 'Despesa', 'Internet', 10000, 1, '2026-05-10', 'Pendente', NULL, NULL, 1, NULL, NULL);
            INSERT INTO Lancamentos {colunas} VALUES (4, 'Despesa', 'Internet', 10000, 1, '2026-05-20', 'Pendente', NULL, NULL, 1, NULL, NULL);
            INSERT INTO Lancamentos {colunas} VALUES (5, 'Despesa', 'Internet', 10000, 1, '2026-06-10', 'Pendente', NULL, NULL, 1, NULL, NULL);
            """);
        banco.Relogio.AgoraUtcFixo = Agora;
        await banco.InicializarAsync();
        await using var d = Abrir(banco.Caminho);
        return (banco, (await d.Recorrencias.SingleAsync()).Id);
    }

    [Fact]
    public async Task BancoV1_MesesExcluidosOuMovidosNaoSaoRegeradosNoCelular()
    {
        var (banco, recId) = await BancoFixoComBuracosAsync();
        await using var _ = banco;
        // Mar foi excluído e abr foi movido para mai na v1.
        Sql(banco.Caminho, "UPDATE Recorrencias SET GeradoAte = NULL"); // o celular recebe a regra sem GeradoAte
        banco.Relogio.Hoje = new DateOnly(2026, 1, 15);

        await new RecorrenciaService(banco.Fabrica, banco.Relogio).CompletarJanelaAsync();

        await using var db = Abrir(banco.Caminho);
        var todos = await db.Lancamentos.IgnoreQueryFilters().Where(l => l.DataVencimento < new DateOnly(2026, 7, 1)).ToListAsync();
        foreach (var mes in new[] { 3, 4 })
        {
            var doMes = Assert.Single(todos, l => l.DataVencimento.Month == mes);
            Assert.True(doMes.Excluido);
            Assert.Equal(IntencaoAlteracao.Exclusao, doMes.Intencao);
            Assert.Equal(IdDeterministico.Ocorrencia(recId, new DateOnly(2026, mes, 1)), doMes.Id);
            Assert.Equal(new DateOnly(2026, mes, 10), doMes.DataVencimento);
            Assert.True(doMes.Versao > 0);
        }
        // Visíveis por mês inalterados.
        var visiveis = todos.Where(l => !l.Excluido).GroupBy(l => l.DataVencimento.Month).ToDictionary(g => g.Key, g => g.Count());
        Assert.Equal(new Dictionary<int, int> { [1] = 1, [2] = 1, [5] = 2, [6] = 1 }, visiveis);
        // O resto da janela (jul a dez, e jan do ano seguinte) foi gerado normalmente.
        Assert.True(await db.Lancamentos.CountAsync(l => l.DataVencimento >= new DateOnly(2026, 7, 1)) >= 6);
    }

    [Fact]
    public async Task BancoV1_OrigemOrfa_ViraNulaENaoQuebraAInicializacao()
    {
        var pasta = Path.Combine(Path.GetTempPath(), "financas-teste-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(pasta);
        try
        {
            var caminho = Path.Combine(pasta, "financas.db");
            await CriarBancoV1Async(caminho);
            Sql(caminho, "UPDATE Recorrencias SET RecorrenciaOrigemId = 999 WHERE Id = 2");

            await new DbInicializador(caminho, PapelBanco.Pc, new RelogioFalso(new DateOnly(2026, 12, 1)) { AgoraUtcFixo = Agora }).InicializarAsync();

            await using var db = Abrir(caminho);
            Assert.Null((await db.Recorrencias.SingleAsync(r => r.Descricao == "Aluguel novo")).RecorrenciaOrigemId);
            Assert.Equal(3, await db.Recorrencias.CountAsync());
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            try { Directory.Delete(pasta, recursive: true); } catch (IOException) { }
        }
    }

    [Fact]
    public async Task BancoNovo_NaoFazNada()
    {
        await using var banco = await BancoTeste.CriarAsync();

        await using var db = Abrir(banco.Caminho);
        Assert.False(await MigracaoV1.ExecutarSePendenteAsync(db, banco.Relogio));
        Assert.Empty(Directory.GetFiles(banco.Pasta, "financas.db.bak-*"));
    }
}
