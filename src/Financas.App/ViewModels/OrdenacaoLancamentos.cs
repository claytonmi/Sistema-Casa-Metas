using System.Globalization;

namespace Financas.App.ViewModels;

/// <summary>Colunas ordenáveis da grade de Lançamentos (o nome é o SortMemberPath da coluna no XAML).</summary>
public enum ColunaLancamento { Vencimento, Descricao, Categoria, Por, Valor, ValorTotal, Situacao }

/// <summary>
/// Ordenação da grade feita no view model, para sobreviver às recargas da lista. A ordenação é estável: empates
/// mantêm a ordem padrão (vencimento, descrição).
/// </summary>
public static class OrdenacaoLancamentos
{
    private static readonly StringComparer Texto = StringComparer.Create(new CultureInfo("pt-BR"), CompareOptions.IgnoreCase);

    public static List<LancamentoItem> Ordenar(IEnumerable<LancamentoItem> itens, ColunaLancamento? coluna, bool decrescente)
    {
        var lista = itens.ToList();
        if (coluna is not { } c) return lista;

        return c switch
        {
            ColunaLancamento.Vencimento => Por(lista, i => i.Vencimento, decrescente),
            ColunaLancamento.Descricao => Por(lista, i => i.Descricao, decrescente, Texto),
            ColunaLancamento.Categoria => Por(lista, i => i.CategoriaNome, decrescente, Texto),
            ColunaLancamento.Por => Por(lista, i => i.UsuarioNome, decrescente, Texto),
            ColunaLancamento.Valor => Por(lista, i => i.Valor, decrescente),
            // Sem total (não parcelado) fica sempre no fim, nos dois sentidos.
            ColunaLancamento.ValorTotal => Ordem(lista.OrderBy(i => i.ValorTotal is null), i => i.ValorTotal ?? 0, decrescente).ToList(),
            // Vencido, pendente, pago; dentro da situação, pelo vencimento.
            ColunaLancamento.Situacao => Ordem(Ordem(lista.OrderBy(_ => 0), i => i.OrdemSituacao, decrescente), i => i.Vencimento, decrescente).ToList(),
            _ => lista,
        };
    }

    private static List<LancamentoItem> Por<T>(List<LancamentoItem> lista, Func<LancamentoItem, T> chave, bool decrescente,
        IComparer<T>? comparador = null) =>
        (decrescente ? lista.OrderByDescending(chave, comparador) : lista.OrderBy(chave, comparador)).ToList();

    private static IOrderedEnumerable<LancamentoItem> Ordem<T>(IOrderedEnumerable<LancamentoItem> ordenado,
        Func<LancamentoItem, T> chave, bool decrescente) =>
        decrescente ? ordenado.ThenByDescending(chave) : ordenado.ThenBy(chave);
}
