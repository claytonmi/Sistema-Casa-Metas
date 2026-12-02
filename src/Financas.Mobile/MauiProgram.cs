using System.Globalization;
using Financas.Application;
using Financas.Application.Painel;
using Financas.Application.Sincronizacao.Celular;
using Financas.Application.Usuarios;
using Financas.Domain;
using Financas.Infrastructure;
using Financas.Infrastructure.Sincronizacao;
using Financas.Mobile.Infra;
using Financas.Mobile.ViewModels;
using Financas.Mobile.Views;
using Financas.App.ViewModels.Graficos;
using Financas.Mobile.ViewModels.Graficos;
using LiveChartsCore.SkiaSharpView.Maui;
using SkiaSharp.Views.Maui.Controls.Hosting;
using ZXing.Net.Maui.Controls;

namespace Financas.Mobile;

public static class MauiProgram
{
    public const string ArquivoBanco = "financas.db";

    public static MauiApp CreateMauiApp()
    {
        var cultura = new CultureInfo("pt-BR");
        CultureInfo.DefaultThreadCurrentCulture = cultura;
        CultureInfo.DefaultThreadCurrentUICulture = cultura;
        CultureInfo.CurrentCulture = cultura;
        CultureInfo.CurrentUICulture = cultura;

        var builder = MauiApp.CreateBuilder();
        builder
            .UseMauiApp<App>()
            .UseBarcodeReader()
            .UseSkiaSharp()
            .UseLiveCharts()
            .ConfigureFonts(fonts =>
            {
                fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
                fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");
                fonts.AddFont("MaterialIcons-Regular.otf", IconesCelular.Fonte); // Apache 2.0: Resources/Licencas
            });

        ControlesFolha.Registrar();

        var caminho = Path.Combine(FileSystem.AppDataDirectory, ArquivoBanco);
        var s = builder.Services;

        s.AddSingleton<IRelogio, RelogioCelular>();
        s.AddInfraestrutura(caminho, PapelBanco.Celular);
        s.AddAplicacao();
        s.AddSingleton(sp => new DbInicializador(caminho, PapelBanco.Celular, sp.GetRequiredService<IRelogio>()));
        s.AddSingleton<InicializacaoCelular>(); // banco + estado do vínculo, uma vez por processo (app ou WorkManager)

        // No celular quem lança é sempre o usuário vinculado (substitui o seletor do Windows).
        s.AddSingleton<UsuarioVinculado>();
        s.AddSingleton<IUsuarioAtual>(sp => sp.GetRequiredService<UsuarioVinculado>());

        s.AddSingleton<ICofreChaves, CofreChaves>();
        s.AddSingleton<IRedeCelular, RedeCelular>();
        s.AddSingleton<IConectividade, ConectividadeCelular>();
        s.AddSingleton<IDispositivoLocal>(sp => new ContextoSincronizacaoCelular(sp.GetRequiredService<ContextoSincronizacao>()));
        s.AddSingleton(sp =>
        {
            var sincronizador = ActivatorUtilities.CreateInstance<SincronizadorCelular>(sp);
            sincronizador.AoErro = ex => Registro.Erro(ex, "SincronizadorCelular");
            return sincronizador;
        });

        s.AddSingleton<Navegacao>();
        s.AddSingleton<INavegacao>(sp => sp.GetRequiredService<Navegacao>());
        s.AddSingleton<IDialogos, Dialogos>();
        s.AddSingleton(new VersaoApp(int.TryParse(AppInfo.Current.BuildString, out var codigo) ? codigo : 0));
        s.AddSingleton<Func<string>>(() => NomeAparelho());

        s.AddSingleton<SincronizacaoViewModel>();
        s.AddSingleton<ConsultaLancamentosCelular>();
        s.AddSingleton<LancamentosViewModel>();
        s.AddSingleton<IFonteTemaGrafico, TemaGraficoCelular>();
        // Dinheiro nos gráficos no mesmo formato do resto do app ("R$ 1.234,56" / "− R$ 10,00").
        s.AddSingleton(sp => new GraficoViewModelFactory(
            sp.GetRequiredService<GraficosService>(), sp.GetRequiredService<IFonteTemaGrafico>(), EstiloMoeda.Celular));
        s.AddSingleton<InicioViewModel>();
        s.AddTransient<PersonalizarPainelViewModel>();
        s.AddSingleton<Func<PersonalizarPainelViewModel>>(sp => sp.GetRequiredService<PersonalizarPainelViewModel>);
        s.AddTransient<LancamentoFormularioViewModel>();
        s.AddTransient<DarBaixaViewModel>();
        s.AddSingleton<Func<LancamentoFormularioViewModel>>(sp => sp.GetRequiredService<LancamentoFormularioViewModel>);
        s.AddSingleton<Func<DarBaixaViewModel>>(sp => sp.GetRequiredService<DarBaixaViewModel>);
        s.AddTransient<VincularViewModel>();
        s.AddTransient<VincularPage>();
        s.AddTransient<AppShell>();

        return builder.Build();
    }

    /// <summary>Nome mostrado no computador, em "Celulares vinculados".</summary>
    private static string NomeAparelho()
    {
        var nome = $"{DeviceInfo.Current.Manufacturer} {DeviceInfo.Current.Model}".Trim();
        return string.IsNullOrWhiteSpace(nome) ? "Celular" : nome;
    }
}
