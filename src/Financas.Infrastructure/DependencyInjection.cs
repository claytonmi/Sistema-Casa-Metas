using Financas.Application.Abstracoes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Financas.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfraestrutura(this IServiceCollection services, string caminhoBanco)
    {
        services.AddDbContextFactory<FinancasDbContext>(o => o.UseSqlite(FinancasDbContext.StringConexao(caminhoBanco)));
        services.AddSingleton<IUnitOfWorkFactory, UnitOfWorkFactory>();
        return services;
    }
}
