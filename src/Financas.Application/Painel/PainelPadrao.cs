using Financas.Domain;
using Financas.Domain.Entidades;

namespace Financas.Application.Painel;

public static class PainelPadrao
{
    /// <summary>Preferências padrão do painel (spec 11.2), Ordem 1..7.</summary>
    public static IReadOnlyList<PainelGrafico> Criar() =>
    [
        Item(TipoGrafico.DespesasPorCategoria, 1, true, TamanhoGrafico.Metade),
        Item(TipoGrafico.RecebimentosPorCategoria, 2, false, TamanhoGrafico.Metade),
        Item(TipoGrafico.RecebidoXGasto, 3, true, TamanhoGrafico.Metade),
        Item(TipoGrafico.EvolucaoSaldo, 4, false, TamanhoGrafico.Inteiro),
        Item(TipoGrafico.PrevistoXRealizado, 5, false, TamanhoGrafico.Metade),
        Item(TipoGrafico.FixosXVariaveis, 6, false, TamanhoGrafico.Metade),
        Item(TipoGrafico.MaioresDespesas, 7, false, TamanhoGrafico.Metade),
    ];

    private static PainelGrafico Item(TipoGrafico tipo, int ordem, bool visivel, TamanhoGrafico tamanho) =>
        new() { TipoGrafico = tipo, Ordem = ordem, Visivel = visivel, Tamanho = tamanho };
}
