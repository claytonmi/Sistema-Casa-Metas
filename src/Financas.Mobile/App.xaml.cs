using Financas.Application.Sincronizacao.Celular;
using Financas.Infrastructure;
using Financas.Mobile.Infra;
using Financas.Mobile.ViewModels;
using Financas.Mobile.Views;

namespace Financas.Mobile;

/// <summary>
/// Abre o banco, decide a primeira tela (Vincular sem vínculo; abas nos demais casos, inclusive desvinculado, que fica
/// só leitura) e sincroniza ao abrir e ao voltar para o app. Nada roda em segundo plano.
/// </summary>
public partial class App : Microsoft.Maui.Controls.Application
{
    private readonly DbInicializador _banco;
    private readonly SincronizadorCelular _sincronizador;
    private readonly SincronizacaoViewModel _status;
    private readonly Navegacao _navegacao;
    private bool _iniciado;

    public App(DbInicializador banco, SincronizadorCelular sincronizador, SincronizacaoViewModel status, Navegacao navegacao)
    {
        InitializeComponent();
        (_banco, _sincronizador, _status, _navegacao) = (banco, sincronizador, status, navegacao);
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
            await Task.Run(_banco.InicializarAsync);
            var estado = await Task.Run(_sincronizador.CarregarAsync);
            await _status.AtualizarAsync();
            if (!estado.Vinculado)
            {
                await _navegacao.MostrarVincularAsync();
            }
            else
            {
                await _navegacao.MostrarPrincipalAsync();
                _ = _status.SincronizarAsync();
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
        // Voltar ao app sincroniza de novo; chamadas sobrepostas (abrir + voltar + ⟳) viram uma só.
        if (_iniciado && _navegacao.NaPrincipal) _ = _status.SincronizarAsync();
    }
}
