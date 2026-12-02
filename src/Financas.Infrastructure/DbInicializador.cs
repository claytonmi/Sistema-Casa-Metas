using Financas.Domain;
using Financas.Domain.Entidades;
using Financas.Infrastructure.Repositorios;
using Financas.Infrastructure.Sincronizacao;
using Microsoft.EntityFrameworkCore;

namespace Financas.Infrastructure;

/// <summary>
/// Aplica as migrations e o seed. O seed passa pelo interceptor de sincronização, de modo que no PC os
/// registros semeados já nascem com Versao. Sem <paramref name="relogio"/>, AlteradoEm do seed é 1970-01-01.
/// </summary>
public class DbInicializador(string caminhoBanco, PapelBanco papel, IRelogio? relogio = null)
{
    public async Task InicializarAsync()
    {
        try
        {
            var pasta = Path.GetDirectoryName(Path.GetFullPath(caminhoBanco));
            if (!string.IsNullOrEmpty(pasta)) Directory.CreateDirectory(pasta);

            var opcoes = new DbContextOptionsBuilder<FinancasDbContext>()
                .UseSqlite(FinancasDbContext.StringConexao(caminhoBanco))
                .AddInterceptors(new CarimboSincronizacaoInterceptor(relogio ?? new RelogioEpoca(), new ContextoSincronizacao(papel)))
                .Options;
            await using var db = new FinancasDbContext(opcoes);

            if (File.Exists(caminhoBanco) && (await db.Database.GetPendingMigrationsAsync()).Any())
            {
                // Libera o arquivo antes de copiar.
                await db.Database.CloseConnectionAsync();
                var baseNome = $"{caminhoBanco}.bak-{DateTime.Now:yyyyMMdd-HHmmss-fff}";
                var backup = baseNome;
                for (var i = 2; File.Exists(backup); i++) backup = $"{baseNome}-{i}";
                File.Copy(caminhoBanco, backup, overwrite: false);
            }

            await db.Database.MigrateAsync();

            // Depois do MigrateAsync e antes do seed: as categorias e o usuário migrados evitam duplicar os padrões.
            // Se a cópia falhar, as tabelas V1_* continuam e a próxima abertura tenta de novo.
            await MigracaoV1.ExecutarSePendenteAsync(db, relogio ?? new RelogioEpoca());

            await SeedDados.AplicarAsync(db, papel);
            if (papel == PapelBanco.Pc)
            {
                await VersionarLegadoAsync(db);
                await EpocaBanco.GarantirAsync(caminhoBanco, new ConfiguracaoRepository(db));
                await db.SaveChangesAsync();
            }
        }
        catch (Exception ex)
        {
            throw new FalhaBancoException(caminhoBanco, ex);
        }
    }

    /// <summary>No PC nenhum registro sincronizável pode ficar com Versao 0 (bancos anteriores ao carimbo).</summary>
    private static async Task VersionarLegadoAsync(FinancasDbContext db)
    {
        var legado = new List<EntidadeSincronizavel>();
        legado.AddRange(await db.Categorias.Where(x => x.Versao == 0).ToListAsync());
        legado.AddRange(await db.Usuarios.Where(x => x.Versao == 0).ToListAsync());
        legado.AddRange(await db.Recorrencias.IgnoreQueryFilters().Where(x => x.Versao == 0).ToListAsync());
        legado.AddRange(await db.Lancamentos.IgnoreQueryFilters().Where(x => x.Versao == 0).ToListAsync());
        if (legado.Count == 0) return;

        db.AplicandoRemoto = true; // só a versão muda; AlteradoEm e demais carimbos ficam como estão
        foreach (var x in legado) db.Entry(x).Property(nameof(EntidadeSincronizavel.Versao)).IsModified = true;
        await db.SaveChangesAsync();
    }

    private sealed class RelogioEpoca : IRelogio
    {
        public DateOnly Hoje => DateOnly.FromDateTime(DateTime.UnixEpoch);
        public DateTime AgoraUtc => DateTime.UnixEpoch;
    }
}
