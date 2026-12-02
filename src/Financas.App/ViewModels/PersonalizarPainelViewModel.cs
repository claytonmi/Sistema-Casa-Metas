using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Financas.App.Infra;
using Financas.App.ViewModels.Graficos;
using Financas.Application.Painel;
using Financas.Domain;
using Financas.Domain.Entidades;

namespace Financas.App.ViewModels;

/// <summary>Uma linha do diálogo: visível e tamanho (a ordem é a posição na lista).</summary>
public partial class PainelItemViewModel(TipoGrafico tipo, bool visivel, TamanhoGrafico tamanho) : ObservableObject
{
    public TipoGrafico Tipo { get; } = tipo;
    public string Titulo { get; } = GraficoViewModelFactory.Titulo(tipo);
    [ObservableProperty] private bool _visivel = visivel;
    [ObservableProperty] private TamanhoGrafico _tamanho = tamanho;
}

public partial class PersonalizarPainelViewModel(PainelService painel) : ObservableObject
{
    /// <summary>true = alterações gravadas; false = cancelado.</summary>
    public event EventHandler<bool>? Concluido;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(TemMensagemErro))] private string? _mensagemErro;
    public bool TemMensagemErro => MensagemErro is not null;

    public string Titulo => "Personalizar painel";
    public ObservableCollection<PainelItemViewModel> Itens { get; } = [];

    public IReadOnlyList<Opcao<TamanhoGrafico>> Tamanhos { get; } =
    [
        new(TamanhoGrafico.Metade, "Metade"),
        new(TamanhoGrafico.Inteiro, "Inteiro"),
    ];

    public async Task CarregarAsync()
    {
        var atuais = await painel.ObterAsync();
        Itens.Clear();
        foreach (var p in atuais) Itens.Add(new PainelItemViewModel(p.TipoGrafico, p.Visivel, p.Tamanho));
        // Catálogo sempre completo, mesmo que falte algo no banco.
        foreach (var t in Enum.GetValues<TipoGrafico>().Where(t => Itens.All(i => i.Tipo != t)))
            Itens.Add(new PainelItemViewModel(t, false, TamanhoGrafico.Metade));
    }

    [RelayCommand]
    private void Subir(PainelItemViewModel item)
    {
        var i = Itens.IndexOf(item);
        if (i > 0) Itens.Move(i, i - 1);
    }

    [RelayCommand]
    private void Descer(PainelItemViewModel item)
    {
        var i = Itens.IndexOf(item);
        if (i >= 0 && i < Itens.Count - 1) Itens.Move(i, i + 1);
    }

    [RelayCommand]
    private Task SalvarAsync() => ExecutarAsync(() => painel.SalvarAsync(Itens.Select(i => new PainelGrafico
    {
        TipoGrafico = i.Tipo, Visivel = i.Visivel, Tamanho = i.Tamanho,
    })));

    [RelayCommand]
    private Task RestaurarPadraoAsync() => ExecutarAsync(painel.RestaurarPadraoAsync);

    /// <summary>Grava e fecha; qualquer falha vira mensagem no próprio diálogo (nunca um segundo diálogo por cima).</summary>
    private async Task ExecutarAsync(Func<Task> gravar)
    {
        MensagemErro = null;
        try
        {
            await gravar();
            Concluido?.Invoke(this, true);
        }
        catch (Exception ex)
        {
            RegistroErros.Gravar(ex);
            MensagemErro = $"Não foi possível salvar: {ex.Message}";
        }
    }

    [RelayCommand]
    private void Cancelar() => Concluido?.Invoke(this, false);
}
