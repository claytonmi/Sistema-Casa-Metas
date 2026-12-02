using Financas.Application.Categorias;
using Financas.Application.Configuracoes;
using Financas.Application.Lancamentos;
using Financas.Application.Painel;
using Financas.Application.Recorrencias;
using Financas.Application.Sincronizacao;
using Financas.Application.Usuarios;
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
        services.AddSingleton<FamiliaService>();
        services.AddSingleton<UsuarioService>();
        services.AddSingleton<UsuarioAtualService>();
        services.AddSingleton<IUsuarioAtual>(sp => sp.GetRequiredService<UsuarioAtualService>());
        services.AddSingleton<DispositivoService>();
        services.AddSingleton<ServicoSincronizacaoPc>();
        services.AddSingleton<VinculoService>();
        services.AddSingleton<ServicoSincronizacaoCelular>();
        return services;
    }
}
