using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Financas.Application;
using Financas.Application.Formatacao;
using Financas.Application.Lancamentos;
using Financas.Application.Sincronizacao.Celular;
using Financas.Domain;
using Financas.Mobile.Infra;

namespace Financas.Mobile.ViewModels;

/// <summary>Dar baixa: data e valor pago (mesmo serviço e mesmas mensagens do Windows).</summary>
public partial class DarBaixaViewModel(LancamentoService servico, SincronizacaoViewModel status, IRelogio relogio) : ObservableObject
{
    private Guid _id;

    /// <summary>true = baixa gravada; false = cancelado. A tela se fecha nos dois casos.</summary>
    public event EventHandler<bool>? Concluido;

    public string Titulo { get; private set; } = "Dar baixa";
    public string Descricao { get; private set; } = "";
    public string RotuloData { get; private set; } = "";
    public string RotuloValor { get; private set; } = "";

    [ObservableProperty] public partial DateTime? Data { get; set; }
    [ObservableProperty] public partial string ValorTexto { get; set; } = "";
    [ObservableProperty] public partial string? ErroValor { get; set; }
    [ObservableProperty] public partial bool TemErroValor { get; set; }
    [ObservableProperty] public partial string? MensagemErro { get; set; }
    [ObservableProperty] public partial bool TemMensagemErro { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SalvarCommand))]
    public partial bool PodeSalvar { get; set; }

    [ObservableProperty] public partial bool Salvando { get; set; }

    public void Preparar(ItemLancamento item)
    {
        _id = item.Id;
        Titulo = item.Tipo == TipoLancamento.Recebimento ? "Dar baixa — receber" : "Dar baixa — pagar";
        Descricao = item.Descricao;
        RotuloData = FormularioLancamentoCelular.RotuloDataBaixa(item.Tipo);
        RotuloValor = FormularioLancamentoCelular.RotuloValorBaixa(item.Tipo);
        Data = relogio.Hoje.ToDateTime(TimeOnly.MinValue);
        ValorTexto = FormularioLancamentoCelular.ValorParaEdicao(item.Entidade.Valor);
        Revalidar();
    }

    partial void OnValorTextoChanged(string value) => Revalidar();
    partial void OnDataChanged(DateTime? value) => Revalidar();
    partial void OnSalvandoChanged(bool value) => Revalidar();
    partial void OnMensagemErroChanged(string? value) => TemMensagemErro = !string.IsNullOrEmpty(value);

    private void Revalidar()
    {
        ErroValor = FormularioLancamentoCelular.ErroValor(ValorTexto);
        TemErroValor = ErroValor is not null;
        PodeSalvar = !Salvando && Data is not null && ValorParser.TryParse(ValorTexto, out _);
    }

    /// <summary>Nunca lança: regra de negócio mostra a mensagem do serviço; o resto vai ao log.</summary>
    [RelayCommand(CanExecute = nameof(PodeSalvar))]
    private async Task SalvarAsync()
    {
        if (Data is not { } data || !ValorParser.TryParse(ValorTexto, out var valor)) return;
        Salvando = true;
        MensagemErro = null;
        try
        {
            if (status.SomenteLeitura)
            {
                MensagemErro = PermissoesLancamentos.DicaSomenteLeitura;
                return;
            }
            var dia = DateOnly.FromDateTime(data);
            await Task.Run(() => servico.DarBaixaAsync(_id, dia, valor));
            Concluir(true);
        }
        catch (RegraNegocioException ex)
        {
            MensagemErro = ex.Message;
        }
        catch (Exception ex)
        {
            Registro.Erro(ex, "DarBaixa.Salvar");
            MensagemErro = SincronizadorCelular.MensagemErroInesperado;
        }
        finally
        {
            Salvando = false;
        }
    }

    [RelayCommand]
    private void Cancelar() => Concluir(false);

    private void Concluir(bool salvo)
    {
        try { Concluido?.Invoke(this, salvo); }
        catch (Exception ex) { Registro.Erro(ex, "DarBaixa.Concluido"); }
    }
}
