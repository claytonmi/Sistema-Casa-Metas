using System.Globalization;
using System.Windows;
using System.Windows.Threading;
using Financas.App.Infra;
using Financas.App.ViewModels;
using Financas.App.ViewModels.Graficos;
using Financas.App.Views;
using Financas.Application;
using Financas.Application.Configuracoes;
using Financas.Application.Recorrencias;
using Financas.Application.Usuarios;
using Financas.Domain;
using Financas.Infrastructure;
using Financas.Sync.Servidor;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Wpf.Ui;
using Wpf.Ui.Abstractions;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;
using MessageBox = System.Windows.MessageBox;
using MessageBoxButton = System.Windows.MessageBoxButton;

namespace Financas.App;

public partial class App : System.Windows.Application
{
    private IHost? _host;
    private InstanciaUnica? _instancia;
    private Bandeja? _bandeja;
    private MainWindow? _janela;
    /// <summary>true depois de Sair (ou do fim da sessão do Windows): fechar a janela passa a encerrar de vez.</summary>
    private bool _encerrando;

    /// <summary>Caminho do banco; FINANCAS_DB (se definida) sobrepõe o padrão em LocalAppData.</summary>
    public static string CaminhoPadraoBanco() =>
        Environment.GetEnvironmentVariable("FINANCAS_DB") is { Length: > 0 } env
            ? env
            : System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Financas", "financas.db");

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        // Tratadores globais primeiro: valem também para falhas durante a inicialização.
        DispatcherUnhandledException += AoFalharSemTratamento;
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
            RegistroErros.Gravar(args.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            RegistroErros.Gravar(args.Exception);
            args.SetObserved();
        };
        // A janela fechada (X) vai para a bandeja: só Sair, uma falha ou o fim da sessão encerram o app.
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        SessionEnding += (_, _) => _encerrando = true;

        // 0. Instância única: uma segunda execução só pede à primeira que mostre a janela e sai,
        //    antes de abrir o banco, rodar migrações ou ligar portas.
        try
        {
            _instancia = InstanciaUnica.Obter(CaminhoPadraoBanco());
            if (_instancia is null)
            {
                Shutdown(0);
                return;
            }
        }
        catch (Exception ex)
        {
            RegistroErros.Gravar(ex); // sem a trava, o app segue como antes (melhor do que não abrir)
        }
        var naBandeja = InicioAutomaticoRegra.IniciarNaBandeja(e.Args);

        try
        {
            // 1. Cultura pt-BR
            var cultura = new CultureInfo("pt-BR");
            CultureInfo.DefaultThreadCurrentCulture = cultura;
            CultureInfo.DefaultThreadCurrentUICulture = cultura;
            Thread.CurrentThread.CurrentCulture = cultura;
            Thread.CurrentThread.CurrentUICulture = cultura;
            FrameworkElement.LanguageProperty.OverrideMetadata(typeof(FrameworkElement),
                new FrameworkPropertyMetadata(System.Windows.Markup.XmlLanguage.GetLanguage(cultura.IetfLanguageTag)));

            // 2. Host com DI
            var caminho = CaminhoPadraoBanco();
            _host = Host.CreateDefaultBuilder()
                .ConfigureServices(s => ConfigurarServicos(s, caminho))
                .Build();
            await _host.StartAsync();

            // 3. Banco (em falha, avisa e encerra sem tocar no arquivo)
            try
            {
                await _host.Services.GetRequiredService<DbInicializador>().InicializarAsync();
            }
            catch (FalhaBancoException ex)
            {
                RegistroErros.Gravar(ex);
                MessageBox.Show(
                    $"{ex.Message}\n\nCaminho: {ex.Caminho}\n\nDetalhe: {ex.InnerException?.Message}",
                    "Sistema Casa & Metas - falha no banco de dados", MessageBoxButton.OK, MessageBoxImage.Error);
                Encerrar(1);
                return;
            }

            // 4. Janela de recorrências
            await _host.Services.GetRequiredService<RecorrenciaService>().CompletarJanelaAsync();

            // 4b. Usuário atual (precisa existir antes de qualquer lançamento)
            await _host.Services.GetRequiredService<UsuarioSeletorViewModel>().CarregarAsync();

            // 5. Tema
            var tema = await _host.Services.GetRequiredService<ConfiguracaoService>().ObterTemaAsync();
            _host.Services.GetRequiredService<ITemaAplicador>().Aplicar(tema);

            // Cria já a tela Lançamentos para que ela receba FiltrarLancamentosMensagem antes da primeira navegação.
            _host.Services.GetRequiredService<LancamentosViewModel>();

            // 6. Janela principal (com --bandeja fica escondida; sem família configurada aparece mesmo assim,
            //    porque a configuração inicial não pode ser feita pela bandeja) e ícone da bandeja.
            var familiaConfigurada = await _host.Services.GetRequiredService<FamiliaService>().EstaConfiguradaAsync();
            var janela = _host.Services.GetRequiredService<MainWindow>();
            _janela = janela;
            MainWindow = janela;
            janela.Closing += AoFecharJanela;
            try
            {
                _bandeja = new Bandeja(_host.Services.GetRequiredService<CaminhoBanco>(), MostrarJanela, Encerrar);
            }
            catch (Exception ex)
            {
                RegistroErros.Gravar(ex); // sem ícone, a janela aparece e fechar encerra (ver AoFecharJanela)
            }
            if (!naBandeja || !familiaConfigurada || _bandeja is null)
                janela.Show();
            _host.Services.GetRequiredService<ITemaAplicador>().Definir(janela);
            // Outra execução do programa (atalho, menu Iniciar) mostra esta janela.
            _instancia?.OuvirPedidos(() => Dispatcher.BeginInvoke(new Action(MostrarJanela)));

            // 7. Primeira execução: o diálogo cobre a janela; sem preenchê-lo o app não segue (Sair/Esc encerra o app).
            if (!familiaConfigurada)
            {
                var configurada = await _host.Services.GetRequiredService<IDialogos>()
                    .MostrarConfigurarFamiliaAsync(_host.Services.GetRequiredService<ConfigurarFamiliaViewModel>());
                if (!configurada)
                {
                    Encerrar();
                    return;
                }
                await _host.Services.GetRequiredService<UsuarioSeletorViewModel>().CarregarAsync();
            }

            // 8. Servidor de sincronização + descoberta: só com a família configurada (precisa do Id e da chave).
            //    Não lança: porta ocupada vira aviso em Configurações → Família.
            await _host.Services.GetRequiredService<ServidorLocal>().IniciarAsync();
        }
        catch (Exception ex)
        {
            RegistroErros.Gravar(ex);
            MessageBox.Show(
                $"{ex.Message}\n\nBanco de dados: {CaminhoPadraoBanco()}\nDetalhes gravados na pasta \"logs\", ao lado do banco.",
                "Sistema Casa & Metas - erro ao iniciar", MessageBoxButton.OK, MessageBoxImage.Error);
            Encerrar(1);
        }
    }

    /// <summary>Abrir (menu ou duplo clique na bandeja, ou outra execução do programa): mostra e traz para a frente.</summary>
    private void MostrarJanela()
    {
        if (_janela is null || _encerrando) return;
        if (!_janela.IsVisible) _janela.Show();
        if (_janela.WindowState == WindowState.Minimized) _janela.WindowState = WindowState.Normal;
        _janela.Activate();
    }

    /// <summary>X esconde na bandeja (servidor segue ativo); o aviso aparece só na primeira vez.</summary>
    private void AoFecharJanela(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (_encerrando) return;
        if (_bandeja is null)
        {
            Encerrar(); // sem ícone não haveria como voltar à janela
            return;
        }
        e.Cancel = true;
        _janela?.Hide();
        _bandeja.AvisarPrimeiraVez();
    }

    /// <summary>Sair: encerra de vez; o OnExit para o servidor e o host.</summary>
    private void Encerrar() => Encerrar(0);

    private void Encerrar(int codigo)
    {
        _encerrando = true;
        Shutdown(codigo);
    }

    private static void ConfigurarServicos(IServiceCollection s, string caminho)
    {
        s.AddSingleton(new CaminhoBanco(caminho));
        s.AddSingleton(sp => new DbInicializador(caminho, PapelBanco.Pc, sp.GetRequiredService<IRelogio>()));
        s.AddInfraestrutura(caminho, PapelBanco.Pc);
        s.AddAplicacao();
        s.AddSingleton<IRelogio, RelogioSistema>();
        // O próprio servidor preenche VersaoAppDisponivel/TokenDownloadApp a partir de IFonteApk:
        // não se registra IAppCelularDisponivel.
        s.AddSingleton<IFonteApk, FonteApkLocal>();
        s.AddSingleton<ServidorLocal>();
        s.AddSingleton<IInicioAutomatico, InicioAutomatico>();
        s.AddSingleton<MesNavegavel>();

        s.AddSingleton<IContentDialogService, ContentDialogService>();
        s.AddSingleton<IDialogos, Dialogos>();
        s.AddSingleton<ITemaAplicador, TemaAplicador>();
        s.AddSingleton<INavigationViewPageProvider, PageProviderDI>();

        s.AddSingleton<MainWindow>();
        s.AddSingleton<InicioPage>();
        s.AddSingleton<InicioViewModel>();
        s.AddSingleton<IFonteTemaGrafico, TemaGraficoWpf>();
        s.AddSingleton<GraficoViewModelFactory>();
        s.AddTransient<PersonalizarPainelViewModel>();
        s.AddSingleton<Func<PersonalizarPainelViewModel>>(sp => () => sp.GetRequiredService<PersonalizarPainelViewModel>());
        s.AddSingleton<NavegacaoShell>();
        s.AddSingleton<INavegacao>(sp => sp.GetRequiredService<NavegacaoShell>());
        s.AddSingleton<LancamentosPage>();
        s.AddSingleton<LancamentosViewModel>();
        s.AddTransient<LancamentoFormularioViewModel>();
        s.AddTransient<DarBaixaViewModel>();
        s.AddSingleton<Func<LancamentoFormularioViewModel>>(sp => () => sp.GetRequiredService<LancamentoFormularioViewModel>());
        s.AddSingleton<Func<DarBaixaViewModel>>(sp => () => sp.GetRequiredService<DarBaixaViewModel>());
        s.AddSingleton<CategoriasPage>();
        s.AddSingleton<CategoriasViewModel>();
        s.AddTransient<CategoriaFormularioViewModel>();
        s.AddSingleton<Func<CategoriaFormularioViewModel>>(sp => () => sp.GetRequiredService<CategoriaFormularioViewModel>());
        s.AddSingleton<ConfiguracoesPage>();
        s.AddSingleton<ConfiguracoesViewModel>();
        s.AddSingleton<FamiliaViewModel>();
        s.AddSingleton<UsuarioSeletorViewModel>();
        s.AddTransient<ConfigurarFamiliaViewModel>();
        s.AddTransient<UsuarioFormularioViewModel>();
        s.AddSingleton<Func<UsuarioFormularioViewModel>>(sp => () => sp.GetRequiredService<UsuarioFormularioViewModel>());
        s.AddTransient<AdicionarCelularViewModel>();
        s.AddSingleton<Func<AdicionarCelularViewModel>>(sp => () => sp.GetRequiredService<AdicionarCelularViewModel>());
    }

    private async void AoFalharSemTratamento(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        e.Handled = true;
        if (e.Exception is not RegraNegocioException) RegistroErros.Gravar(e.Exception);
        // Escondido na bandeja não há onde mostrar o diálogo (ele ficaria pendente na janela invisível): só o log.
        if (_janela is { IsVisible: false }) return;
        var msg = e.Exception is RegraNegocioException
            ? e.Exception.Message
            : $"Ocorreu um erro inesperado: {e.Exception.Message}";
        try
        {
            await _host!.Services.GetRequiredService<IDialogos>().MostrarErroAsync(msg);
        }
        catch
        {
            MessageBox.Show(msg, "Sistema Casa & Metas", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _encerrando = true;
        try { _bandeja?.Dispose(); }
        catch (Exception ex) { RegistroErros.Gravar(ex); }
        if (_host is not null)
        {
            // Fora da thread da interface (sem SynchronizationContext), para não travar esperando continuações nela.
            try { Task.Run(() => _host.Services.GetRequiredService<ServidorLocal>().PararAsync()).Wait(TimeSpan.FromSeconds(3)); }
            catch (Exception ex) { RegistroErros.Gravar(ex); }
            try { _host.StopAsync(TimeSpan.FromSeconds(2)).GetAwaiter().GetResult(); }
            catch (Exception ex) { RegistroErros.Gravar(ex); }
            _host.Dispose();
        }
        try { _instancia?.Dispose(); }
        catch (Exception ex) { RegistroErros.Gravar(ex); }
        base.OnExit(e);
    }
}
