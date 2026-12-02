using Financas.Application.Abstracoes;
using Financas.Domain;
using Financas.Domain.Entidades;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Financas.Infrastructure.Sincronizacao;

/// <summary>Carimba AlteradoEm, dispositivo, Versao e PendenteEnvio nas entidades sincronizáveis a cada gravação.</summary>
public class CarimboSincronizacaoInterceptor(IRelogio relogio, IContextoSincronizacao contexto) : SaveChangesInterceptor
{
    public const string ChaveUltimaVersao = "Sync.UltimaVersao";

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        if (eventData.Context is { } db)
        {
            var entradas = Alteradas(db);
            if (entradas.Count > 0)
            {
                var config = contexto.Papel == PapelBanco.Pc ? db.Set<Configuracao>().Find(ChaveUltimaVersao) : null;
                Carimbar(db, entradas, config);
            }
        }
        return result;
    }

    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        if (eventData.Context is { } db)
        {
            var entradas = Alteradas(db);
            if (entradas.Count > 0)
            {
                var config = contexto.Papel == PapelBanco.Pc
                    ? await db.Set<Configuracao>().FindAsync([ChaveUltimaVersao], cancellationToken)
                    : null;
                Carimbar(db, entradas, config);
            }
        }
        return result;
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

    private void Carimbar(DbContext db, List<EntityEntry<EntidadeSincronizavel>> entradas, Configuracao? config)
    {
        var aplicandoRemoto = db is FinancasDbContext { AplicandoRemoto: true };
        var pc = contexto.Papel == PapelBanco.Pc;
        var agora = relogio.AgoraUtc;
        var versao = pc && config is not null ? long.Parse(config.Valor, System.Globalization.CultureInfo.InvariantCulture) : 0L;

        foreach (var e in entradas)
        {
            var x = e.Entity;
            // O status original precisa ser lido antes de qualquer alteração.
            var passouAPago = pc && x is Lancamento { Status: StatusLancamento.Pago }
                && (e.State == EntityState.Added
                    || (StatusLancamento)e.Property(nameof(Lancamento.Status)).OriginalValue! != StatusLancamento.Pago);

            if (!aplicandoRemoto)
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

        if (pc)
        {
            var texto = versao.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (config is null) db.Set<Configuracao>().Add(new Configuracao { Chave = ChaveUltimaVersao, Valor = texto });
            else config.Valor = texto;
        }
        db.ChangeTracker.DetectChanges();
    }
}
