using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using Financas.Application.Sincronizacao.Celular;
using Financas.Domain;

namespace Financas.Mobile.ViewModels;

/// <summary>
/// Linha da lista de lançamentos. Os textos vêm de <see cref="ItemLancamento"/> (testado); aqui só as cores e o toque.
/// </summary>
public sealed class LancamentoItem(ItemLancamento dados, ICommand abrir)
{
    private static readonly Color Verde = Color.FromArgb("#2E9E5B");
    private static readonly Color Vermelho = Color.FromArgb("#D13438");
    private static readonly Color Cinza = Color.FromArgb("#808080");

    public ItemLancamento Dados { get; } = dados;
    public ICommand Abrir { get; } = abrir;

    public string Descricao => Dados.Descricao;
    public string? Parcela => Dados.Parcela;
    public bool TemParcela => Dados.Parcela is not null;
    /// <summary>Ícone discreto para itens que se repetem (fixo mensal ou parcelado).</summary>
    public bool TemRecorrencia => Dados.TemRecorrencia;
    public string CategoriaNome => Dados.CategoriaNome;
    public Color CorCategoria { get; } = Color.TryParse(dados.CategoriaCor, out var cor) ? cor : Cinza;
    public string ValorTexto => Dados.ValorTexto;
    public Color CorValor => Dados.Tipo == TipoLancamento.Recebimento ? Verde : Vermelho;
    public string Detalhe => Dados.Detalhe;
    public bool Vencido => Dados.Vencido;
    public string? Por => Dados.Por;
    public bool TemPor => Dados.Por is not null;
}

/// <summary>Botão de filtro (Todos, Vencidos, A vencer, Despesas, Recebimentos).</summary>
public partial class OpcaoFiltro(FiltroLancamentos filtro, string texto, ICommand escolher) : ObservableObject
{
    public FiltroLancamentos Filtro { get; } = filtro;
    public string Texto { get; } = texto;
    public ICommand Escolher { get; } = escolher;

    [ObservableProperty] public partial bool Selecionado { get; set; }
}
