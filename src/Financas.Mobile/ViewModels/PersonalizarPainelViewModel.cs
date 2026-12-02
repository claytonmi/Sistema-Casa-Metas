using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Financas.App.ViewModels.Graficos;
using Financas.Application.Painel;
using Financas.Application.Sincronizacao.Celular;
using Financas.Domain;
using Financas.Mobile.Infra;

namespace Financas.Mobile.ViewModels;

/// <summary>Uma linha da tela Personalizar: visível e a posição (setas). O tamanho salvo é mantido, mas não se edita aqui.</summary>
public partial class ItemPersonalizar(TipoGrafico tipo, bool visivel, TamanhoGrafico tamanho, PersonalizarPainelViewModel dono) : ObservableObject
{
    public TipoGrafico Tipo { get; } = tipo;
    public TamanhoGrafico Tamanho { get; } = tamanho;
    public string Titulo { get; } = GraficoViewModelFactory.Titulo(tipo);
    public PersonalizarPainelViewModel Dono { get; } = dono;

    [ObservableProperty] public partial bool Visivel { get; set; } = visivel;
    [ObservableProperty] public partial bool PodeSubir { get; set; }
    [ObservableProperty] public partial bool PodeDescer { get; set; }
}

/// <summary>
/// Personalizar painel no celular: quais gráficos aparecem e em que ordem. Grava na tabela local do painel, que não
/// sincroniza (cada aparelho tem o seu). Nunca lança.
/// </summary>
public partial class PersonalizarPainelViewModel(PainelService painel) : ObservableObject
{
    /// <summary>true = gravado; false = cancelado. A tela se fecha nos dois casos.</summary>
    public event EventHandler<bool>? Concluido;

    public ObservableCollection<ItemPersonalizar> Itens { get; } = [];

    [ObservableProperty] public partial string? MensagemErro { get; set; }
    [ObservableProperty] public partial bool TemMensagemErro { get; set; }
    [ObservableProperty] public partial bool Salvando { get; set; }

    partial void OnMensagemErroChanged(string? value) => TemMensagemErro = !string.IsNullOrEmpty(value);

    /// <summary>Chamado na thread da UI; a leitura do banco roda em outra thread.</summary>
    public async Task CarregarAsync()
    {
        try
        {
            var itens = await Task.Run(async () => InicioCelular.Mesclar(await painel.ObterAsync()));
            Preencher(itens);
        }
        catch (Exception ex)
        {
            Registro.Erro(ex, "Personalizar.Carregar");
            MensagemErro = SincronizadorCelular.MensagemErroInesperado;
        }
    }

    private void Preencher(IEnumerable<ItemPainelCelular> itens)
    {
        Itens.Clear();
        foreach (var i in itens) Itens.Add(new ItemPersonalizar(i.Tipo, i.Visivel, i.Tamanho, this));
        AtualizarSetas();
    }

    private void AtualizarSetas()
    {
        for (var n = 0; n < Itens.Count; n++)
        {
            Itens[n].PodeSubir = n > 0;
            Itens[n].PodeDescer = n < Itens.Count - 1;
        }
    }

    [RelayCommand]
    private void Subir(ItemPersonalizar? item) => Mover(item, -1);

    [RelayCommand]
    private void Descer(ItemPersonalizar? item) => Mover(item, 1);

    private void Mover(ItemPersonalizar? item, int passo)
    {
        try
        {
            if (item is null) return;
            var de = Itens.IndexOf(item);
            if (!InicioCelular.PodeMover(de, de + passo, Itens.Count)) return;
            Itens.Move(de, de + passo);
            AtualizarSetas();
        }
        catch (Exception ex)
        {
            Registro.Erro(ex, "Personalizar.Mover");
        }
    }

    /// <summary>Mostrado ao tentar salvar sem a lista carregada: gravar a lista vazia apagaria o painel.</summary>
    public const string MensagemNaoCarregado = "Não foi possível carregar o painel. Volte e abra Personalizar de novo.";

    [RelayCommand]
    private Task SalvarAsync()
    {
        if (Itens.Count == 0)
        {
            MensagemErro = MensagemNaoCarregado;
            return Task.CompletedTask;
        }
        var linhas = InicioCelular.ParaSalvar(Itens.Select(i => new ItemPainelCelular(i.Tipo, i.Visivel, i.Tamanho)));
        return GravarAsync(() => painel.SalvarAsync(linhas));
    }

    /// <summary>Volta ao painel padrão (o mesmo do Windows) e fecha.</summary>
    [RelayCommand]
    private Task RestaurarPadraoAsync() => GravarAsync(painel.RestaurarPadraoAsync);

    private async Task GravarAsync(Func<Task> gravar)
    {
        if (Salvando) return;
        Salvando = true;
        MensagemErro = null;
        try
        {
            await Task.Run(gravar);
            Concluir(true);
        }
        catch (Exception ex)
        {
            Registro.Erro(ex, "Personalizar.Salvar");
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
        catch (Exception ex) { Registro.Erro(ex, "Personalizar.Concluido"); }
    }
}
