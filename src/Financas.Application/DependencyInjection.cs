using Financas.Application.Categorias;
using Financas.Application.Configuracoes;
using Financas.Application.Lancamentos;
using Financas.Application.Painel;
using Financas.Application.Recorrencias;
using Microsoft.Extensions.DependencyInjection;

namespace Financas.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddAplicacao(this IServiceCollection services)
    {
        services.AddSingleton<LancamentoService>();
        services.AddSingleton<EdicaoService>();
        services.AddSingleton<RecorrenciaService>();
        services.AddSingleton<ResumoService>();
        services.AddSingleton<GraficosService>();
        services.AddSingleton<CategoriaService>();
        services.AddSingleton<PainelService>();
        services.AddSingleton<ConfiguracaoService>();
        return services;
    }
}
