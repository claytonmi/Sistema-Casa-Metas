using Financas.Domain.Entidades;

namespace Financas.Domain.Regras;

public static class GeradorOcorrencias
{
    private static int Indice(DateOnly d) => d.Year * 12 + d.Month - 1;

    private static DateOnly NoMes(int indice, int dia) => Datas.NoDia(indice / 12, indice % 12 + 1, dia);

    public static IReadOnlyList<Lancamento> GerarFixoMensal(Recorrencia r, DateOnly hoje, int mesesJanela = 12)
    {
        var primeiro = r.GeradoAte is { } ate
            ? Indice(ate) + 1
            : Math.Max(Indice(r.DataInicio), Indice(hoje));
        var ultimo = Indice(hoje) + mesesJanela - 1;

        var itens = new List<Lancamento>();
        for (var m = primeiro; m <= ultimo; m++)
        {
            var data = NoMes(m, r.DiaVencimento);
            if (r.DataFim is { } fim && data > fim) break;

            itens.Add(Nova(r, data, r.Valor, null, IdDeterministico.Ocorrencia(r.Id, data)));
        }

        if (itens.Count > 0)
            r.GeradoAte = itens[^1].DataVencimento;
        return itens;
    }

    public static IReadOnlyList<Lancamento> GerarParcelas(
        Recorrencia r, decimal valorTotal, int parcelaAtual, DateOnly vencimentoParcelaAtual)
    {
        var total = r.TotalParcelas ?? throw new InvalidOperationException("TotalParcelas é obrigatório.");
        var baseParcela = ValorBaseParcela(valorTotal, total);
        var diferenca = valorTotal - baseParcela * total;
        var dia = vencimentoParcelaAtual.Day;
        var indiceAtual = Indice(vencimentoParcelaAtual);

        var itens = new List<Lancamento>();
        for (var k = parcelaAtual; k <= total; k++)
        {
            var valor = k == 1 ? baseParcela + diferenca : baseParcela;
            itens.Add(Nova(r, NoMes(indiceAtual + (k - parcelaAtual), dia), valor, k, IdDeterministico.Parcela(r.Id, k)));
        }

        if (itens.Count > 0)
        {
            r.DataFim = itens[^1].DataVencimento;
            r.GeradoAte = r.DataFim;
        }
        return itens;
    }

    /// <summary>Valor de cada parcela, truncado em centavos; a diferença do arredondamento vai para a 1ª parcela.</summary>
    public static decimal ValorBaseParcela(decimal valorTotal, int totalParcelas)
        => Math.Floor(valorTotal / totalParcelas * 100) / 100;

    private static Lancamento Nova(Recorrencia r, DateOnly data, decimal valor, int? numeroParcela, Guid id) => new()
    {
        Id = id,
        Gerado = true,
        UsuarioId = r.UsuarioId,
        Tipo = r.TipoLancamento,
        Descricao = r.Descricao,
        Valor = valor,
        CategoriaId = r.CategoriaId,
        DataVencimento = data,
        Status = StatusLancamento.Pendente,
        RecorrenciaId = r.Id,
        NumeroParcela = numeroParcela
    };
}
