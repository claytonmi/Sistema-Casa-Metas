using Financas.Domain;
using Financas.Domain.Entidades;
using Financas.Domain.Regras;

namespace Financas.Domain.Tests;

public class GeradorOcorrenciasTests
{
    private static readonly DateOnly Hoje = new(2026, 12, 1);

    private static Guid G(int n) => new(n, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);

    private static Recorrencia Fixo(DateOnly inicio, int dia, DateOnly? fim = null, DateOnly? geradoAte = null) => new()
    {
        Id = G(7),
        Tipo = TipoRecorrencia.FixoMensal,
        TipoLancamento = TipoLancamento.Despesa,
        Descricao = "Aluguel",
        Valor = 1500m,
        CategoriaId = G(3),
        DataInicio = inicio,
        DiaVencimento = dia,
        DataFim = fim,
        GeradoAte = geradoAte
    };

    [Fact]
    public void GerarFixoMensal_SemDataFim_Gera12Meses()
    {
        var r = Fixo(new(2026, 12, 5), 5);
        var itens = GeradorOcorrencias.GerarFixoMensal(r, Hoje);

        Assert.Equal(12, itens.Count);
        Assert.Equal(new DateOnly(2026, 12, 5), itens[0].DataVencimento);
        Assert.Equal(new DateOnly(2027, 11, 5), itens[^1].DataVencimento);
        Assert.Equal(new DateOnly(2027, 11, 5), r.GeradoAte);
        Assert.All(itens, i =>
        {
            Assert.Equal(StatusLancamento.Pendente, i.Status);
            Assert.Equal(TipoLancamento.Despesa, i.Tipo);
            Assert.Equal("Aluguel", i.Descricao);
            Assert.Equal(1500m, i.Valor);
            Assert.Equal(G(3), i.CategoriaId);
            Assert.Equal(G(7), i.RecorrenciaId);
        });
    }

    [Fact]
    public void GerarFixoMensal_InicioNoPassado_ComecaNoMesAtual()
    {
        var r = Fixo(new(2024, 3, 10), 10);
        var itens = GeradorOcorrencias.GerarFixoMensal(r, Hoje);
        Assert.Equal(new DateOnly(2026, 12, 10), itens[0].DataVencimento);
    }

    [Fact]
    public void GerarFixoMensal_RespeitaDataFim()
    {
        var r = Fixo(new(2026, 12, 5), 5, fim: new(2027, 2, 28));
        var itens = GeradorOcorrencias.GerarFixoMensal(r, Hoje);
        Assert.Equal(3, itens.Count);
        Assert.Equal(new DateOnly(2027, 2, 5), itens[^1].DataVencimento);
    }

    [Fact]
    public void GerarFixoMensal_Dia31_Fevereiro_Bissexto()
    {
        var r = Fixo(new(2028, 1, 31), 31);
        var itens = GeradorOcorrencias.GerarFixoMensal(r, new DateOnly(2028, 1, 1));
        Assert.Equal(new DateOnly(2028, 2, 29), itens[1].DataVencimento);
    }

    [Fact]
    public void GerarFixoMensal_ComGeradoAte_ContinuaDoMesSeguinte()
    {
        var r = Fixo(new(2026, 12, 5), 5, geradoAte: new(2027, 5, 5));
        var itens = GeradorOcorrencias.GerarFixoMensal(r, Hoje);
        Assert.Equal(new DateOnly(2027, 6, 5), itens[0].DataVencimento);
        Assert.Equal(new DateOnly(2027, 11, 5), itens[^1].DataVencimento);
    }

    [Fact]
    public void GerarFixoMensal_JanelaCompleta_NaoGeraNada()
    {
        var r = Fixo(new(2026, 12, 5), 5, geradoAte: new(2027, 11, 5));
        var itens = GeradorOcorrencias.GerarFixoMensal(r, Hoje);
        Assert.Empty(itens);
        Assert.Equal(new DateOnly(2027, 11, 5), r.GeradoAte);
    }

    private static Recorrencia Parcelado(int total) => new()
    {
        Id = G(9),
        Tipo = TipoRecorrencia.Parcelado,
        TipoLancamento = TipoLancamento.Despesa,
        Descricao = "TV",
        CategoriaId = G(2),
        TotalParcelas = total
    };

    [Fact]
    public void GerarParcelas_DivideCentavosNaPrimeira()
    {
        var r = Parcelado(3);
        var itens = GeradorOcorrencias.GerarParcelas(r, 100m, 1, new DateOnly(2026, 12, 10));

        Assert.Equal(new[] { 33.34m, 33.33m, 33.33m }, itens.Select(i => i.Valor));
        Assert.Equal(100m, itens.Sum(i => i.Valor));
        Assert.Equal(new int?[] { 1, 2, 3 }, itens.Select(i => i.NumeroParcela));
        Assert.All(itens, i => Assert.Equal(G(9), i.RecorrenciaId));
    }

    [Fact]
    public void GerarParcelas_ParcelaAtual4de10()
    {
        var r = Parcelado(10);
        var itens = GeradorOcorrencias.GerarParcelas(r, 1000m, 4, new DateOnly(2026, 12, 10));

        Assert.Equal(7, itens.Count);
        Assert.Equal(Enumerable.Range(4, 7).Select(n => (int?)n), itens.Select(i => i.NumeroParcela));
        Assert.All(itens, i => Assert.Equal(100m, i.Valor));
        Assert.Equal(new DateOnly(2027, 6, 10), itens[^1].DataVencimento);
        Assert.Equal(new DateOnly(2027, 6, 10), r.DataFim);
        Assert.Equal(r.DataFim, r.GeradoAte);
    }

    [Fact]
    public void GerarFixoMensal_UsaIdDeOcorrenciaEMarcaGerado()
    {
        var r = new Recorrencia { Id = Guid.NewGuid(), Tipo = TipoRecorrencia.FixoMensal, DataInicio = new(2026, 1, 10), DiaVencimento = 10, Valor = 50 };
        var itens = GeradorOcorrencias.GerarFixoMensal(r, new(2026, 1, 10));
        Assert.All(itens, l => Assert.Equal(IdDeterministico.Ocorrencia(r.Id, l.DataVencimento), l.Id));
        Assert.All(itens, l => Assert.True(l.Gerado));
    }

    [Fact]
    public void GerarParcelas_UsaIdDeParcela()
    {
        var r = Parcelado(3);
        var itens = GeradorOcorrencias.GerarParcelas(r, 300m, 1, new DateOnly(2026, 12, 10));
        Assert.All(itens, l => Assert.Equal(IdDeterministico.Parcela(r.Id, l.NumeroParcela!.Value), l.Id));
        Assert.All(itens, l => Assert.True(l.Gerado));
    }
}
