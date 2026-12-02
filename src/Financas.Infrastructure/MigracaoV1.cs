using System.Data.Common;
using System.Globalization;
using Financas.Domain;
using Financas.Domain.Entidades;
using Financas.Domain.Regras;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Financas.Infrastructure;

/// <summary>
/// Copia os dados do esquema da v1 (tabelas V1_*, Ids inteiros) para o esquema Guid, tudo em uma única
/// transação: se algo falhar, nada fica pela metade e as tabelas V1_* continuam lá para a próxima tentativa.
/// As linhas passam pelo interceptor de sincronização (no PC recebem Versao &gt; 0 e AlteradoEm = AgoraUtc).
/// </summary>
internal static class MigracaoV1
{
    /// <returns><c>true</c> se havia dados da v1 e eles foram copiados.</returns>
    public static async Task<bool> ExecutarSePendenteAsync(FinancasDbContext db, IRelogio relogio)
    {
        var tx = await db.IniciarTransacaoImediataAsync();
        var confirmada = false;
        try
        {
            if (!await TabelaExisteAsync(db, "V1_Lancamentos")) return false;

            var linhasCat = await LerAsync(db, "SELECT Id, Nome, Tipo, Cor, Ativa FROM V1_Categorias ORDER BY Id");
            var linhasRec = await LerAsync(db,
                "SELECT Id, Tipo, TipoLancamento, Descricao, Valor, CategoriaId, DataInicio, DiaVencimento, DataFim, " +
                "TotalParcelas, GeradoAte, RecorrenciaOrigemId FROM V1_Recorrencias ORDER BY Id");
            var linhasLanc = await LerAsync(db,
                "SELECT Tipo, Descricao, Valor, CategoriaId, DataVencimento, Status, DataPagamento, ValorPago, " +
                "RecorrenciaId, NumeroParcela, Observacao FROM V1_Lancamentos ORDER BY Id");

            // Banco criado do zero: as tabelas V1_* nascem vazias da migration; só é preciso removê-las.
            var haDados = linhasCat.Count + linhasRec.Count + linhasLanc.Count > 0;
            if (haDados) await CopiarAsync(db, relogio.AgoraUtc, linhasCat, linhasRec, linhasLanc);

            await db.Database.ExecuteSqlRawAsync("DROP TABLE V1_Lancamentos");
            await db.Database.ExecuteSqlRawAsync("DROP TABLE V1_Recorrencias");
            await db.Database.ExecuteSqlRawAsync("DROP TABLE V1_Categorias");

            await tx.CommitAsync();
            confirmada = true;
            return haDados;
        }
        finally
        {
            if (!confirmada)
            {
                try { await tx.RollbackAsync(); } catch { /* a exceção original é a que importa */ }
            }
            await tx.DisposeAsync();
            await db.Database.CloseConnectionAsync();
            db.ChangeTracker.Clear();
        }
    }

    private static async Task CopiarAsync(FinancasDbContext db, DateTime agora,
        List<object[]> linhasCat, List<object[]> linhasRec, List<object[]> linhasLanc)
    {
        var dono = await db.Usuarios.IgnoreQueryFilters().Where(u => !u.Excluido).OrderBy(u => u.Versao).FirstOrDefaultAsync();
        if (dono is null)
        {
            dono = new Usuario { Id = Guid.NewGuid(), Nome = "", AlteradoEm = agora };
            db.Usuarios.Add(dono);
        }

        var categorias = new Dictionary<int, Guid>();
        foreach (var l in linhasCat)
        {
            var id = Guid.NewGuid();
            categorias[Int(l[0])] = id;
            db.Categorias.Add(new Categoria
            {
                Id = id, Nome = (string)l[1], Tipo = Enum.Parse<TipoLancamento>((string)l[2]),
                Cor = (string)l[3], Ativa = Convert.ToInt64(l[4], CultureInfo.InvariantCulture) != 0, AlteradoEm = agora,
            });
        }

        // O RecorrenciaOrigemId só é remapeado depois que todos os Ids novos existem.
        var recorrencias = new Dictionary<int, Guid>();
        var tiposRec = new Dictionary<Guid, TipoRecorrencia>();
        var regras = new List<Recorrencia>();
        foreach (var l in linhasRec) recorrencias[Int(l[0])] = Guid.NewGuid();
        foreach (var l in linhasRec)
        {
            var id = recorrencias[Int(l[0])];
            var tipo = Enum.Parse<TipoRecorrencia>((string)l[1]);
            tiposRec[id] = tipo;
            var regra = new Recorrencia
            {
                Id = id, Tipo = tipo, TipoLancamento = Enum.Parse<TipoLancamento>((string)l[2]),
                Descricao = (string)l[3], Valor = Centavos(l[4]), CategoriaId = categorias[Int(l[5])],
                DataInicio = Data(l[6]), DiaVencimento = Int(l[7]), DataFim = DataOuNulo(l[8]),
                TotalParcelas = IntOuNulo(l[9]), GeradoAte = DataOuNulo(l[10]),
                RecorrenciaOrigemId = l[11] is not DBNull && recorrencias.TryGetValue(Int(l[11]), out var origem) ? origem : null, // v1 não tinha FK: órfã vira null
                UsuarioId = dono.Id, AlteradoEm = agora,
            };
            db.Recorrencias.Add(regra);
            regras.Add(regra);
        }

        var usados = new HashSet<Guid>();
        foreach (var l in linhasLanc)
        {
            var vencimento = Data(l[4]);
            var numeroParcela = IntOuNulo(l[9]);
            Guid? recId = l[8] is DBNull ? null : recorrencias[Int(l[8])];

            var id = Guid.Empty;
            if (recId is { } r)
            {
                id = tiposRec[r] == TipoRecorrencia.Parcelado && numeroParcela is { } n
                    ? IdDeterministico.Parcela(r, n)
                    : IdDeterministico.Ocorrencia(r, vencimento);
            }
            // Sem recorrência, ou Id já usado (ocorrência movida de mês na v1): Id aleatório.
            if (id == Guid.Empty || !usados.Add(id))
            {
                id = Guid.NewGuid();
                usados.Add(id);
            }

            db.Lancamentos.Add(new Lancamento
            {
                Id = id, Tipo = Enum.Parse<TipoLancamento>((string)l[0]), Descricao = (string)l[1],
                Valor = Centavos(l[2]), CategoriaId = categorias[Int(l[3])], DataVencimento = vencimento,
                Status = Enum.Parse<StatusLancamento>((string)l[5]), DataPagamento = DataOuNulo(l[6]),
                ValorPago = l[7] is DBNull ? null : Centavos(l[7]), RecorrenciaId = recId,
                NumeroParcela = numeroParcela, Observacao = l[10] is DBNull ? null : (string)l[10],
                UsuarioId = dono.Id, AlteradoEm = agora, Gerado = false,
            });
        }

        // Na v1, "excluir só este" apagava a linha e mover de mês não guardava a origem: o espaço da competência
        // ficaria vazio e o gerador recriaria o mês. Uma lápide (excluída) no Id da competência impede isso.
        foreach (var r in regras.Where(r => r.Tipo == TipoRecorrencia.FixoMensal && r.GeradoAte is not null))
        {
            var fim = r.DataFim is { } f && f < r.GeradoAte ? f : r.GeradoAte!.Value;
            var mes = new DateOnly(r.DataInicio.Year, r.DataInicio.Month, 1);
            for (; mes <= fim; mes = mes.AddMonths(1))
            {
                var id = IdDeterministico.Ocorrencia(r.Id, mes);
                if (!usados.Add(id)) continue;
                db.Lancamentos.Add(new Lancamento
                {
                    Id = id, Tipo = r.TipoLancamento, Descricao = r.Descricao, Valor = r.Valor, CategoriaId = r.CategoriaId,
                    DataVencimento = Datas.NoDia(mes.Year, mes.Month, r.DiaVencimento), Status = StatusLancamento.Pendente,
                    RecorrenciaId = r.Id, UsuarioId = dono.Id, AlteradoEm = agora, Gerado = false,
                    Excluido = true, Intencao = IntencaoAlteracao.Exclusao,
                });
            }
        }

        await db.SaveChangesAsync(); // o interceptor reaproveita a transação aberta por quem chamou
    }
    private static async Task<bool> TabelaExisteAsync(FinancasDbContext db, string nome)
    {
        await using var cmd = Comando(db, "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = $nome");
        var p = cmd.CreateParameter();
        p.ParameterName = "$nome";
        p.Value = nome;
        cmd.Parameters.Add(p);
        return Convert.ToInt64(await cmd.ExecuteScalarAsync(), CultureInfo.InvariantCulture) > 0;
    }

    private static async Task<List<object[]>> LerAsync(FinancasDbContext db, string sql)
    {
        var linhas = new List<object[]>();
        await using var cmd = Comando(db, sql);
        await using var leitor = await cmd.ExecuteReaderAsync();
        while (await leitor.ReadAsync())
        {
            var valores = new object[leitor.FieldCount];
            leitor.GetValues(valores);
            linhas.Add(valores);
        }
        return linhas;
    }

    private static DbCommand Comando(FinancasDbContext db, string sql)
    {
        var cmd = db.Database.GetDbConnection().CreateCommand();
        cmd.Transaction = db.Database.CurrentTransaction!.GetDbTransaction();
        cmd.CommandText = sql;
        return cmd;
    }

    private static int Int(object v) => Convert.ToInt32(v, CultureInfo.InvariantCulture);
    private static int? IntOuNulo(object v) => v is DBNull ? null : Int(v);
    private static decimal Centavos(object v) => Convert.ToInt64(v, CultureInfo.InvariantCulture) / 100m;
    private static DateOnly Data(object v) => DateOnly.ParseExact((string)v, "yyyy-MM-dd", CultureInfo.InvariantCulture);
    private static DateOnly? DataOuNulo(object v) => v is DBNull ? null : Data(v);
}
