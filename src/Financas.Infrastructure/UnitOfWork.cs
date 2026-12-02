using Financas.Application.Abstracoes;
using Financas.Infrastructure.Repositorios;
using Microsoft.EntityFrameworkCore;

namespace Financas.Infrastructure;

internal class UnitOfWork(FinancasDbContext db) : IUnitOfWork
{
    public ILancamentoRepository Lancamentos { get; } = new LancamentoRepository(db);
    public IRecorrenciaRepository Recorrencias { get; } = new RecorrenciaRepository(db);
    public ICategoriaRepository Categorias { get; } = new CategoriaRepository(db);
    public IPainelRepository Painel { get; } = new PainelRepository(db);
    public IConfiguracaoRepository Configuracoes { get; } = new ConfiguracaoRepository(db);
    public IUsuarioRepository Usuarios { get; } = new UsuarioRepository(db);
    public IDispositivoRepository Dispositivos { get; } = new DispositivoRepository(db);

    public bool AplicandoRemoto
    {
        get => db.AplicandoRemoto;
        set => db.AplicandoRemoto = value;
    }

    public Task SalvarAsync() => db.SaveChangesAsync();

    public async Task ExecutarEmTransacaoAsync(Func<Task> acao)
    {
        await using var transacao = await db.IniciarTransacaoImediataAsync();
        try
        {
            await acao();
            await db.SaveChangesAsync();
            await transacao.CommitAsync();
        }
        catch
        {
            try { await transacao.RollbackAsync(); }
            catch { /* a exceção original é a que importa */ }
            throw;
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
    }

    public ValueTask DisposeAsync() => db.DisposeAsync();
}

public class UnitOfWorkFactory(IDbContextFactory<FinancasDbContext> fabrica) : IUnitOfWorkFactory
{
    public async Task<IUnitOfWork> CriarAsync() => new UnitOfWork(await fabrica.CreateDbContextAsync());
}
