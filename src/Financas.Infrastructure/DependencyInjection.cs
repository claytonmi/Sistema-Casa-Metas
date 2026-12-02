using Financas.Application.Abstracoes;
using Financas.Application.Sincronizacao;
using Financas.Domain;
using Financas.Infrastructure.Sincronizacao;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Financas.Infrastructure;

public static class DependencyInjection
{
    /// <summary>Requer um <see cref="IRelogio"/> registrado.</summary>
    public static IServiceCollection AddInfraestrutura(this IServiceCollection services, string caminhoBanco, PapelBanco papel)
    {
        services.AddSingleton(new ContextoSincronizacao(papel));
        services.AddSingleton<IContextoSincronizacao>(sp => sp.GetRequiredService<ContextoSincronizacao>());
        services.AddSingleton<CarimboSincronizacaoInterceptor>();
        services.AddDbContextFactory<FinancasDbContext>((sp, o) => o
            .UseSqlite(FinancasDbContext.StringConexao(caminhoBanco))
            .AddInterceptors(sp.GetRequiredService<CarimboSincronizacaoInterceptor>()));
        services.AddSingleton<IUnitOfWorkFactory, UnitOfWorkFactory>();
        services.AddSingleton<IArquivoEpoca>(new ArquivoEpoca(caminhoBanco));
        return services;
    }
}
