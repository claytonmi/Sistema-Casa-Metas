using Financas.Application.Abstracoes;
using Financas.Application.Usuarios;
using Financas.Domain;
using Financas.Infrastructure.Sincronizacao;
using Microsoft.EntityFrameworkCore.Infrastructure;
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

    public async Task ApagarDadosSincronizaveisAsync()
    {
        await GarantirBancoDoCelularAsync();
        // Dependentes antes das referências (chaves estrangeiras com Restrict).
        await db.Lancamentos.IgnoreQueryFilters().ExecuteDeleteAsync();
        await db.Recorrencias.IgnoreQueryFilters().ExecuteDeleteAsync();
        await db.Dispositivos.ExecuteDeleteAsync();
        await db.Categorias.IgnoreQueryFilters().ExecuteDeleteAsync();
        await db.Usuarios.IgnoreQueryFilters().ExecuteDeleteAsync();
        db.ChangeTracker.Clear();
    }

    /// <summary>Chaves que só existem no banco do PC (época, contador de versões, chave da família).</summary>
    private static readonly string[] ChavesDoPc = [EpocaBanco.Chave, CarimboSincronizacaoInterceptor.ChaveUltimaVersao, FamiliaService.ChaveChave];

    /// <summary>
    /// Duas barreiras antes de um DELETE físico: o papel do contexto de sincronização (quando o interceptor está
    /// configurado) e as marcas que só o banco do PC tem — esta segunda vale mesmo com o papel mal configurado.
    /// </summary>
    private async Task GarantirBancoDoCelularAsync()
    {
        var papel = db.GetService<IDbContextOptions>().FindExtension<CoreOptionsExtension>()?.Interceptors?
            .OfType<CarimboSincronizacaoInterceptor>().FirstOrDefault()?.Contexto.Papel;
        if (papel is PapelBanco.Pc || await db.Configuracoes.AnyAsync(c => ChavesDoPc.Contains(c.Chave)))
            throw new InvalidOperationException("Os dados só podem ser apagados no banco do celular, nunca no do computador.");
    }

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
