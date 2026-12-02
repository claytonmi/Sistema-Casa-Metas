using Financas.Application.Abstracoes;
using Financas.Domain;
using Financas.Infrastructure;
using Financas.Infrastructure.Sincronizacao;
using Microsoft.EntityFrameworkCore;

namespace Financas.Application.Tests.Infra;

/// <summary>Banco SQLite em arquivo temporário (exercita migrations e backup).</summary>
public sealed class BancoTeste : IAsyncDisposable
{
    public string Pasta { get; }
    public string Caminho { get; }
    public PapelBanco Papel { get; }
    public IUnitOfWorkFactory Fabrica { get; private set; } = null!;

    /// <summary>Relógio usado pelo interceptor de sincronização (AlteradoEm).</summary>
    public RelogioFalso Relogio { get; } = new(new DateOnly(2026, 12, 1));

    /// <summary>Contexto usado pelo interceptor; <see cref="ContextoSincronizacao.DispositivoId"/> pode ser alterado.</summary>
    public ContextoSincronizacao Contexto { get; }

    private BancoTeste(PapelBanco papel)
    {
        Papel = papel;
        Contexto = new ContextoSincronizacao(papel);
        Pasta = Path.Combine(Path.GetTempPath(), "financas-teste-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Pasta);
        Caminho = Path.Combine(Pasta, "financas.db");
    }

    /// <summary>Cria a pasta temporária; inicializa o banco só se <paramref name="inicializar"/>.</summary>
    public static async Task<BancoTeste> CriarAsync(bool inicializar = true, PapelBanco papel = PapelBanco.Pc)
    {
        var banco = new BancoTeste(papel);
        if (inicializar) await banco.InicializarAsync();
        return banco;
    }

    public async Task InicializarAsync()
    {
        await new DbInicializador(Caminho, Papel, Relogio).InicializarAsync();
        var interceptor = new CarimboSincronizacaoInterceptor(Relogio, Contexto);
        var opcoes = new DbContextOptionsBuilder<FinancasDbContext>()
            .UseSqlite(FinancasDbContext.StringConexao(Caminho))
            .AddInterceptors(interceptor).Options;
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
