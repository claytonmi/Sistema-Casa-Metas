using System.Globalization;
using Financas.Domain.Regras;

namespace Financas.Domain.Tests;

public class IdDeterministicoTests
{
    [Fact]
    public void Criar_EhDeterministicoEVersao5()
    {
        var ns = Guid.Parse("6ba7b810-9dad-11d1-80b4-00c04fd430c8"); // namespace DNS da RFC
        var id = IdDeterministico.Criar(ns, "www.example.com");
        Assert.Equal(Guid.Parse("2ed6657d-e927-568b-95e1-2665a8aea6a2"), id); // vetor conhecido de UUIDv5
        Assert.Equal(id, IdDeterministico.Criar(ns, "www.example.com"));
    }

    [Fact]
    public void Ocorrencia_DependeSoDoMesDeCompetencia()
    {
        var r = Guid.NewGuid();
        Assert.Equal(IdDeterministico.Ocorrencia(r, new(2026, 3, 5)), IdDeterministico.Ocorrencia(r, new(2026, 3, 28)));
        Assert.NotEqual(IdDeterministico.Ocorrencia(r, new(2026, 3, 5)), IdDeterministico.Ocorrencia(r, new(2026, 4, 5)));
    }

    [Fact]
    public void Parcela_E_Divisao_DiferemDeOcorrencia()
    {
        var r = Guid.NewGuid();
        var ocorrencia = IdDeterministico.Ocorrencia(r, new(2026, 3, 5));
        var parcela = IdDeterministico.Parcela(r, 3);
        var divisao = IdDeterministico.Divisao(r, new(2026, 3, 5));
        Assert.NotEqual(ocorrencia, parcela);
        Assert.NotEqual(ocorrencia, divisao);
        Assert.NotEqual(parcela, divisao);
    }

    [Fact]
    public void Ids_NaoDependemDaCulturaAtual()
    {
        var r = Guid.Parse("11111111-2222-3333-4444-555555555555");
        var data = new DateOnly(2026, 3, 5);
        var cultura = CultureInfo.CurrentCulture;
        var culturaUi = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;
            var esperado = (IdDeterministico.Ocorrencia(r, data), IdDeterministico.Parcela(r, 3), IdDeterministico.Divisao(r, data));

            foreach (var nome in new[] { "th-TH", "ar-SA", "fa-IR" })
            {
                CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = new CultureInfo(nome);
                Assert.Equal(esperado, (IdDeterministico.Ocorrencia(r, data), IdDeterministico.Parcela(r, 3), IdDeterministico.Divisao(r, data)));
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = cultura;
            CultureInfo.CurrentUICulture = culturaUi;
        }
    }
}
