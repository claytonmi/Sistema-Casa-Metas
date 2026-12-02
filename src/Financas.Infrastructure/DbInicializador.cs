using Financas.Domain;
using Microsoft.EntityFrameworkCore;

namespace Financas.Infrastructure;

public class DbInicializador(string caminhoBanco, PapelBanco papel)
{
    public async Task InicializarAsync()
    {
        try
        {
            var pasta = Path.GetDirectoryName(Path.GetFullPath(caminhoBanco));
            if (!string.IsNullOrEmpty(pasta)) Directory.CreateDirectory(pasta);

            var opcoes = new DbContextOptionsBuilder<FinancasDbContext>()
                .UseSqlite(FinancasDbContext.StringConexao(caminhoBanco)).Options;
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

            await SeedDados.AplicarAsync(db, papel);
        }
        catch (Exception ex)
        {
            throw new FalhaBancoException(caminhoBanco, ex);
        }
    }
}
