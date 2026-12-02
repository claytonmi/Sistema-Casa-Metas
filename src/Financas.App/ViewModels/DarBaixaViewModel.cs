using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Financas.App.Infra;
using Financas.Application;
using Financas.Application.Formatacao;
using Financas.Application.Lancamentos;
using Financas.Domain;

namespace Financas.App.ViewModels;

public partial class DarBaixaViewModel(LancamentoService servico, IRelogio relogio) : ObservableObject
{
    private static readonly CultureInfo PtBr = new("pt-BR");
    private Guid _id;

    /// <summary>true = baixa gravada; false = cancelado.</summary>
    public event EventHandler<bool>? Concluido;

    public string Titulo { get; private set; } = "";
    public string Descricao { get; private set; } = "";

    [ObservableProperty] private DateTime? _data;
    [ObservableProperty] private string _valorTexto = "";
    [ObservableProperty, NotifyPropertyChangedFor(nameof(TemMensagemErro))] private string? _mensagemErro;
    [ObservableProperty] private bool _salvando;

    public string? ErroValor =>
        ValorTexto.Length > 0 && !ValorParser.TryParse(ValorTexto, out _) ? "Valor inválido. Exemplo: 1.234,56" : null;

    public bool TemErroValor => ErroValor is not null;
    public bool TemMensagemErro => MensagemErro is not null;
    public bool PodeSalvar => !Salvando && Data is not null && ValorParser.TryParse(ValorTexto, out _);

    public void Preparar(LancamentoItem item)
    {
        _id = item.Id;
        Titulo = item.RotuloBaixa == "Receber" ? "Receber" : "Pagar";
        Descricao = item.Descricao;
        Data = relogio.Hoje.ToDateTime(TimeOnly.MinValue);
        ValorTexto = item.Entidade.Valor.ToString("N2", PtBr);
    }

    partial void OnValorTextoChanged(string value) => Revalidar();
    partial void OnDataChanged(DateTime? value) => Revalidar();
    partial void OnSalvandoChanged(bool value) => Revalidar();

    private void Revalidar()
    {
        OnPropertyChanged(nameof(ErroValor));
        OnPropertyChanged(nameof(TemErroValor));
        OnPropertyChanged(nameof(PodeSalvar));
        SalvarCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand(CanExecute = nameof(PodeSalvar))]
    private async Task SalvarAsync()
    {
        if (Data is not { } data || !ValorParser.TryParse(ValorTexto, out var valor)) return;
        Salvando = true;
        MensagemErro = null;
        try
        {
            await servico.DarBaixaAsync(_id, DateOnly.FromDateTime(data), valor);
            Concluido?.Invoke(this, true);
        }
        catch (RegraNegocioException ex)
        {
            MensagemErro = ex.Message;
        }
        catch (Exception ex)
        {
            RegistroErros.Gravar(ex);
            MensagemErro = $"Não foi possível salvar: {ex.Message}";
        }
        finally
        {
            Salvando = false;
        }
    }

    [RelayCommand]
    private void Cancelar() => Concluido?.Invoke(this, false);
}
