using System.Data.Common;
using System.Globalization;
using Financas.Application.Abstracoes;
using Financas.Application.Sincronizacao;
using Financas.Domain;
using Financas.Domain.Entidades;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Storage;

namespace Financas.Infrastructure.Sincronizacao;

/// <summary>
/// Carimba AlteradoEm, dispositivo, Versao e PendenteEnvio nas entidades sincronizáveis a cada gravação.
/// No PC, as versões são alocadas dentro de uma transação que já tem o bloqueio de escrita do SQLite
/// (um único UPDATE ... RETURNING no contador), de modo que contextos concorrentes nunca repetem números.
/// </summary>
public class CarimboSincronizacaoInterceptor(IRelogio relogio, IContextoSincronizacao contexto) : SaveChangesInterceptor
{
    public const string ChaveUltimaVersao = ServicoSincronizacaoPc.ChaveUltimaVersao;

    /// <summary>Papel e dispositivo deste banco.</summary>
    public IContextoSincronizacao Contexto => contexto;

    private const string SqlGarantir = "INSERT OR IGNORE INTO Configuracoes (Chave, Valor) VALUES ($chave, '0')";
    private const string SqlAlocar =
        "UPDATE Configuracoes SET Valor = CAST(CAST(Valor AS INTEGER) + $n AS TEXT) WHERE Chave = $chave RETURNING Valor";

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        if (eventData.Context is FinancasDbContext db)
        {
            var entradas = Alteradas(db);
            if (entradas.Count > 0)
            {
                var ultima = 0L;
                if (contexto.Papel == PapelBanco.Pc)
                {
                    if (db.Database.CurrentTransaction is null) db.TransacaoDoCarimbo = db.IniciarTransacaoImediata();
                    ultima = Alocar(db, entradas.Count);
                }
                Carimbar(db, entradas, ultima);
            }
        }
        return result;
    }

    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        if (eventData.Context is FinancasDbContext db)
        {
            var entradas = Alteradas(db);
            if (entradas.Count > 0)
            {
                var ultima = 0L;
                if (contexto.Papel == PapelBanco.Pc)
                {
                    if (db.Database.CurrentTransaction is null)
                        db.TransacaoDoCarimbo = await db.IniciarTransacaoImediataAsync(cancellationToken);
                    ultima = await AlocarAsync(db, entradas.Count, cancellationToken);
                }
                Carimbar(db, entradas, ultima);
            }
        }
        return result;
    }

    public override int SavedChanges(SaveChangesCompletedEventData eventData, int result)
    {
        if (eventData.Context is FinancasDbContext { TransacaoDoCarimbo: { } tx } db)
        {
            db.TransacaoDoCarimbo = null;
            tx.Commit();
            tx.Dispose();
            db.Database.CloseConnection();
        }
        return result;
    }

    public override async ValueTask<int> SavedChangesAsync(
        SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
    {
        if (eventData.Context is FinancasDbContext { TransacaoDoCarimbo: { } tx } db)
        {
            db.TransacaoDoCarimbo = null;
            await tx.CommitAsync(cancellationToken);
            await tx.DisposeAsync();
            await db.Database.CloseConnectionAsync();
        }
        return result;
    }

    public override void SaveChangesFailed(DbContextErrorEventData eventData) => Desfazer(eventData.Context);

    public override Task SaveChangesFailedAsync(DbContextErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        Desfazer(eventData.Context);
        return Task.CompletedTask;
    }

    public override void SaveChangesCanceled(DbContextEventData eventData) => Desfazer(eventData.Context);

    public override Task SaveChangesCanceledAsync(DbContextEventData eventData, CancellationToken cancellationToken = default)
    {
        Desfazer(eventData.Context);
        return Task.CompletedTask;
    }

    /// <summary>Desfaz a transação aberta pelo interceptor (a exceção original é a que importa).</summary>
    private static void Desfazer(DbContext? contextoEf)
    {
        if (contextoEf is not FinancasDbContext { TransacaoDoCarimbo: { } tx } db) return;
        db.TransacaoDoCarimbo = null;
        try { tx.Rollback(); } catch { /* ignorado */ }
        tx.Dispose();
        db.Database.CloseConnection();
    }

    private static DbCommand Comando(FinancasDbContext db, string sql, int n)
    {
        var cmd = db.Database.GetDbConnection().CreateCommand();
        cmd.Transaction = db.Database.CurrentTransaction!.GetDbTransaction();
        cmd.CommandText = sql;
        var chave = cmd.CreateParameter();
        chave.ParameterName = "$chave";
        chave.Value = ChaveUltimaVersao;
        cmd.Parameters.Add(chave);
        if (sql == SqlAlocar)
        {
            var p = cmd.CreateParameter();
            p.ParameterName = "$n";
            p.Value = n;
            cmd.Parameters.Add(p);
        }
        return cmd;
    }

    /// <summary>Reserva <paramref name="n"/> versões e devolve a última delas.</summary>
    private static long Alocar(FinancasDbContext db, int n)
    {
        using (var garantir = Comando(db, SqlGarantir, n)) garantir.ExecuteNonQuery();
        using var cmd = Comando(db, SqlAlocar, n);
        return Convert.ToInt64(cmd.ExecuteScalar(), CultureInfo.InvariantCulture);
    }

    private static async Task<long> AlocarAsync(FinancasDbContext db, int n, CancellationToken ct)
    {
        await using (var garantir = Comando(db, SqlGarantir, n)) await garantir.ExecuteNonQueryAsync(ct);
        await using var cmd = Comando(db, SqlAlocar, n);
        return Convert.ToInt64(await cmd.ExecuteScalarAsync(ct), CultureInfo.InvariantCulture);
    }

    private static List<EntityEntry<EntidadeSincronizavel>> Alteradas(DbContext db)
    {
        db.ChangeTracker.DetectChanges();
        return db.ChangeTracker.Entries<EntidadeSincronizavel>()
            .Where(e => e.State is EntityState.Added or EntityState.Modified && !SoControleLocal(e))
            .ToList();
    }

    /// <summary>GeradoAte é controle local: mudar só ele não conta como alteração da regra.</summary>
    private static bool SoControleLocal(EntityEntry<EntidadeSincronizavel> e) =>
        e.State == EntityState.Modified && e.Entity is Recorrencia
        && e.Properties.Where(p => p.IsModified).All(p => p.Metadata.Name == nameof(Recorrencia.GeradoAte));

    /// <param name="ultimaVersao">Última versão reservada para este lote (só no PC).</param>
    private void Carimbar(FinancasDbContext db, List<EntityEntry<EntidadeSincronizavel>> entradas, long ultimaVersao)
    {
        var pc = contexto.Papel == PapelBanco.Pc;
        var agora = relogio.AgoraUtc;
        var versao = ultimaVersao - entradas.Count;

        foreach (var e in entradas)
        {
            var x = e.Entity;
            // O status original precisa ser lido antes de qualquer alteração.
            var passouAPago = pc && x is Lancamento { Status: StatusLancamento.Pago }
                && (e.State == EntityState.Added
                    || (StatusLancamento)e.Property(nameof(Lancamento.Status)).OriginalValue! != StatusLancamento.Pago);

            if (!db.AplicandoRemoto)
            {
                x.AlteradoEm = agora;
                x.AlteradoPorDispositivo = contexto.DispositivoId;
                if (e.State == EntityState.Modified) x.Gerado = false;
                if (!pc) x.PendenteEnvio = true;
            }

            if (pc)
            {
                x.Versao = ++versao;
                if (passouAPago) ((Lancamento)x).VersaoPagamento = x.Versao;
            }
        }
        db.ChangeTracker.DetectChanges();
    }
}
