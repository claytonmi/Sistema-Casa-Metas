using Financas.Application.Abstracoes;
using Financas.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Financas.Application.Tests.Infra;

/// <summary>Banco SQLite em arquivo temporário (exercita migrations e backup).</summary>
public sealed class BancoTeste : IAsyncDisposable
{
    public string Pasta { get; }
    public string Caminho { get; }
    public IUnitOfWorkFactory Fabrica { get; private set; } = null!;

    private BancoTeste()
    {
        Pasta = Path.Combine(Path.GetTempPath(), "financas-teste-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Pasta);
        Caminho = Path.Combine(Pasta, "financas.db");
    }

    /// <summary>Cria a pasta temporária; inicializa o banco só se <paramref name="inicializar"/>.</summary>
    public static async Task<BancoTeste> CriarAsync(bool inicializar = true)
    {
        var banco = new BancoTeste();
        if (inicializar) await banco.InicializarAsync();
        return banco;
    }

    public async Task InicializarAsync()
    {
        await new DbInicializador(Caminho).InicializarAsync();
        var opcoes = new DbContextOptionsBuilder<FinancasDbContext>()
            .UseSqlite(FinancasDbContext.StringConexao(Caminho)).Options;
        Fabrica = new UnitOfWorkFactory(new FabricaContexto(opcoes));
    }

    private sealed class FabricaContexto(DbContextOptions<FinancasDbContext> opcoes) : IDbContextFactory<FinancasDbContext>
    {
        public FinancasDbContext CreateDbContext() => new(opcoes);
    }

    public ValueTask DisposeAsync()
    {
        try { Directory.Delete(Pasta, recursive: true); } catch (IOException) { }
        return ValueTask.CompletedTask;
    }
}
