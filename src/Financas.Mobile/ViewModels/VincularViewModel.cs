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

    /// <summary>Nunca lança (chamado de OnAppearing).</summary>
    public async Task CarregarAsync()
    {
        try
        {
            PodeVoltar = (await Task.Run(servico.ObterEstadoAsync)).Vinculado;
        }
        catch (Exception ex)
        {
            Registro.Erro(ex, "Vincular.Carregar");
            PodeVoltar = false;
        }
    }

    private bool PodeLer() => !Ocupado;

    /// <summary>Nenhuma exceção sai do comando (sairia na thread da UI e fecharia o app).</summary>
    [RelayCommand(CanExecute = nameof(PodeLer))]
    private async Task LerQrAsync()
    {
        try
        {
            await LerEVincularAsync();
        }
        catch (Exception ex)
        {
            Registro.Erro(ex, "Vincular.LerQr");
            Mensagem = SincronizadorCelular.MensagemErroInesperado;
        }
        finally
        {
            Ocupado = false;
        }
    }

    private async Task LerEVincularAsync()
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
        // Erros de rede, do PC e inesperados já voltam como mensagem (o vínculo roda fora da thread da UI).
        var r = await sincronizador.TentarVincularAsync(analise.Convite!, nomeAparelho(), descartar);
        if (!r.Sucesso)
        {
            Mensagem = r.Erro;
            return;
        }
        SegundoPlano.Agendar(); // vinculado: passa a sincronizar a cada ~15 min no Wi-Fi, mesmo com o app fechado
        await status.RegistrarAsync(r.Resultado!);
        Mensagem = null;
        await navegacao.MostrarPrincipalAsync();
    }

    [RelayCommand]
    private async Task VoltarAsync()
    {
        try
        {
            await navegacao.MostrarPrincipalAsync();
        }
        catch (Exception ex)
        {
            Registro.Erro(ex, "Vincular.Voltar");
            Mensagem = SincronizadorCelular.MensagemErroInesperado;
        }
    }
}
