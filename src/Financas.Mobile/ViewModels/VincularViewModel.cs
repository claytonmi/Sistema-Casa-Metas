using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Financas.Application;
using Financas.Application.Sincronizacao;
using Financas.Application.Sincronizacao.Celular;
using Financas.Mobile.Infra;
using Financas.Sync.Contratos;

namespace Financas.Mobile.ViewModels;

/// <summary>
/// Tela Vincular: lê o QR do computador, confirma antes de apagar dados de outra família, vincula e faz a primeira
/// sincronização. As decisões ficam em <see cref="SincronizadorCelular"/> (testadas em Financas.Sync.Tests).
/// </summary>
public partial class VincularViewModel(
    SincronizadorCelular sincronizador, ServicoSincronizacaoCelular servico, SincronizacaoViewModel status,
    INavegacao navegacao, IDialogos dialogos, Func<string> nomeAparelho) : ObservableObject
{
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LerQrCommand))]
    public partial bool Ocupado { get; set; }

    [ObservableProperty] public partial string? Mensagem { get; set; }
    [ObservableProperty] public partial bool TemMensagem { get; set; }

    /// <summary>Já vinculado antes (ex.: "Vincular de novo"): pode voltar às abas sem vincular.</summary>
    [ObservableProperty] public partial bool PodeVoltar { get; set; }

    partial void OnMensagemChanged(string? value) => TemMensagem = !string.IsNullOrEmpty(value);

    public async Task CarregarAsync() => PodeVoltar = (await servico.ObterEstadoAsync()).Vinculado;

    private bool PodeLer() => !Ocupado;

    [RelayCommand(CanExecute = nameof(PodeLer))]
    private async Task LerQrAsync()
    {
        Mensagem = null;
        if (!await dialogos.GarantirCameraAsync())
        {
            Mensagem = Dialogos.ExplicacaoCamera + " Permita o acesso à câmera para vincular.";
            return;
        }

        var texto = await navegacao.LerQrAsync();
        if (texto is null) return;

        var analise = await sincronizador.AnalisarAsync(texto);
        if (analise.Situacao == SituacaoConvite.Invalido)
        {
            Mensagem = SincronizadorCelular.MensagemQrInvalido;
            return;
        }
        var descartar = analise.Situacao == SituacaoConvite.OutraFamilia;
        if (descartar && !await dialogos.ConfirmarAsync("Vincular a outra família?", analise.TextoConfirmacao, "Apagar e vincular", "Cancelar"))
            return;

        Ocupado = true;
        Mensagem = "Vinculando…";
        try
        {
            var r = await sincronizador.VincularAsync(analise.Convite!, nomeAparelho(), descartar, CancellationToken.None);
            await status.RegistrarAsync(r);
            Mensagem = null;
            await navegacao.MostrarPrincipalAsync();
        }
        catch (PcNaoEncontradoException)
        {
            Mensagem = ServicoSincronizacaoCelular.MensagemPcNaoEncontrado;
        }
        catch (ErroSyncException ex)
        {
            Mensagem = ex.Erro.Mensagem;
        }
        catch (RegraNegocioException ex)
        {
            Mensagem = ex.Message;
        }
        finally
        {
            Ocupado = false;
        }
    }

    [RelayCommand]
    private Task VoltarAsync() => navegacao.MostrarPrincipalAsync();
}
