using Financas.Application.Lancamentos;
using Microsoft.Extensions.DependencyInjection;

namespace Financas.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddAplicacao(this IServiceCollection services)
    {
        services.AddSingleton<LancamentoService>();
        services.AddSingleton<EdicaoService>();
        return services;
    }
}
