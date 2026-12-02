using Financas.Domain;
using Financas.Domain.Entidades;

namespace Financas.Application.Painel;

public static class PainelPadrao
{
    /// <summary>Preferências padrão do painel (spec 11.2), Ordem 1..8.</summary>
    public static IReadOnlyList<PainelGrafico> Criar() =>
    [
        Item(TipoGrafico.DespesasPorCategoria, 1, true, TamanhoGrafico.Metade),
        Item(TipoGrafico.RecebimentosPorCategoria, 2, false, TamanhoGrafico.Metade),
        Item(TipoGrafico.RecebidoXGasto, 3, true, TamanhoGrafico.Metade),
        Item(TipoGrafico.EvolucaoSaldo, 4, false, TamanhoGrafico.Inteiro),
        Item(TipoGrafico.PrevistoXRealizado, 5, false, TamanhoGrafico.Metade),
        Item(TipoGrafico.FixosXVariaveis, 6, false, TamanhoGrafico.Metade),
        Item(TipoGrafico.MaioresDespesas, 7, false, TamanhoGrafico.Metade),
        Item(TipoGrafico.RecebimentosXDespesas, 8, true, TamanhoGrafico.Metade),
    ];

    /// <summary>
    /// Painel salvo mesclado com o catálogo desta versão: segue a ordem salva; tipos desconhecidos e repetidos são
    /// ignorados; tipos do catálogo que faltam (gráficos novos de uma versão mais nova) entram no fim, visíveis, em
    /// tamanho Metade. Ordem renumerada 1..n.
    /// </summary>
    public static List<PainelGrafico> Mesclar(IEnumerable<PainelGrafico> salvos)
    {
        var lista = new List<PainelGrafico>();
        foreach (var p in salvos.OrderBy(p => p.Ordem))
        {
            if (!Enum.IsDefined(p.TipoGrafico) || lista.Any(i => i.TipoGrafico == p.TipoGrafico)) continue;
            lista.Add(new PainelGrafico { TipoGrafico = p.TipoGrafico, Visivel = p.Visivel, Tamanho = p.Tamanho });
        }
        foreach (var t in Enum.GetValues<TipoGrafico>().Where(t => lista.All(i => i.TipoGrafico != t)))
            lista.Add(new PainelGrafico { TipoGrafico = t, Visivel = true, Tamanho = TamanhoGrafico.Metade });
        for (var i = 0; i < lista.Count; i++) lista[i].Ordem = i + 1;
        return lista;
    }

    private static PainelGrafico Item(TipoGrafico tipo, int ordem, bool visivel, TamanhoGrafico tamanho) =>
        new() { TipoGrafico = tipo, Ordem = ordem, Visivel = visivel, Tamanho = tamanho };
}
