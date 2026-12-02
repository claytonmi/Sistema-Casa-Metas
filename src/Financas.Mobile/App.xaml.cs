using Financas.Application.Sincronizacao;
using Financas.Application.Sincronizacao.Celular;
using Financas.Mobile.Infra;
using Financas.Mobile.ViewModels;
using Financas.Mobile.Views;
using Microsoft.Maui.Controls.PlatformConfiguration.AndroidSpecific;

namespace Financas.Mobile;

/// <summary>
/// Abre o banco, decide a primeira tela (Vincular sem vínculo; abas nos demais casos, inclusive desvinculado, que fica
/// só leitura), agenda a sincronização em segundo plano (WorkManager) e sincroniza ao abrir e ao voltar para o app,
/// sem bloquear a tela (só a barra mostra "Sincronizando…").
/// </summary>
public partial class App : Microsoft.Maui.Controls.Application
{
    private readonly InicializacaoCelular _inicializacao;
    private readonly ServicoSincronizacaoCelular _servico;
    private readonly SincronizacaoViewModel _status;
    private readonly Navegacao _navegacao;
    private bool _iniciado;

    public App(InicializacaoCelular inicializacao, ServicoSincronizacaoCelular servico, SincronizacaoViewModel status, Navegacao navegacao)
    {
        InitializeComponent();
        // Teclado aberto encolhe a tela (em vez de cobri-la): o "Salvar" do formulário continua alcançável.
        On<Microsoft.Maui.Controls.PlatformConfiguration.Android>().UseWindowSoftInputModeAdjust(WindowSoftInputModeAdjust.Resize);
        (_inicializacao, _servico, _status, _navegacao) = (inicializacao, servico, status, navegacao);
    }

    protected override Window CreateWindow(IActivationState? activationState)
    {
        var janela = new Window(new CarregandoPage());
        _navegacao.Janela = janela;
        _ = IniciarAsync(janela);
        return janela;
    }

    private async Task IniciarAsync(Window janela)
    {
        try
        {
            // A mesma preparação do WorkManager: se ele iniciou o processo antes, já está feita (ou em andamento).
            await _inicializacao.GarantirAsync();
            var estado = await Task.Run(_servico.ObterEstadoAsync);
            await _status.AtualizarAsync();
            if (!estado.Vinculado)
            {
                await _navegacao.MostrarVincularAsync();
            }
            else
            {
                await _navegacao.MostrarPrincipalAsync();
                if (PoliticaSincronizacao.DeveAgendar(estado)) SegundoPlano.Agendar();
                _ = _status.SincronizarAsync(OrigemSincronizacao.Automatica);
            }
            _iniciado = true;
        }
        catch (Exception ex)
        {
            Registro.Erro(ex, "Iniciar");
            try
            {
                await MainThread.InvokeOnMainThreadAsync(() =>
                    janela.Page = new FalhaPage("Não foi possível abrir os dados do app. Feche e abra de novo; se continuar, reinstale o app."));
            }
            catch (Exception ex2)
            {
                Registro.Erro(ex2, "Iniciar.Falha");
            }
        }
    }

    protected override void OnResume()
    {
        base.OnResume();
        // Voltar ao app sincroniza de novo; chamadas sobrepostas (abrir + voltar + ⟳ + WorkManager) viram uma só.
        if (_iniciado && _navegacao.NaPrincipal) _ = _status.SincronizarAsync(OrigemSincronizacao.Automatica);
    }
}
