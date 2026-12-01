using Microsoft.EntityFrameworkCore;

namespace Financas.Infrastructure;

public class DbInicializador(string caminhoBanco)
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
                var backup = $"{caminhoBanco}.bak-{DateTime.Now:yyyyMMdd-HHmmss}";
                File.Copy(caminhoBanco, backup, overwrite: false);
            }

            await db.Database.MigrateAsync();

            if (!await db.Categorias.AnyAsync())
                await SeedDados.AplicarAsync(db);
        }
        catch (Exception ex)
        {
            throw new FalhaBancoException(caminhoBanco, ex);
        }
    }
}
