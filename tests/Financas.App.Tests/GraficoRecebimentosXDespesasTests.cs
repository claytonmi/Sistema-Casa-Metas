using Financas.App.ViewModels.Graficos;
using Financas.Application.Painel;
using Financas.Application.Sincronizacao.Celular;
using Financas.Domain;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Painting;

namespace Financas.App.Tests;

/// <summary>Cartão "Recebimentos x Despesas" (rosca de duas fatias), montado pelo mesmo código do PC e do celular.</summary>
// Na coleção WPF (em série): os inicializadores estáticos do LiveCharts não são seguros entre threads e
// corrompiam um dicionário interno quando estes testes montavam séries junto com os gráficos dos testes de tela.
[Collection(ColecaoWpf.Nome)]
public class GraficoRecebimentosXDespesasTests
{
    [Fact]
    public void Titulo_segue_o_estilo_dos_demais()
    {
        Assert.Equal("Recebimentos x Despesas", GraficoViewModelFactory.Titulo(TipoGrafico.RecebimentosXDespesas));
        // Todo tipo do catálogo tem título próprio (não cai no nome do enum).
        Assert.All(Enum.GetValues<TipoGrafico>(), t => Assert.NotEqual(t.ToString(), GraficoViewModelFactory.Titulo(t)));
    }

    [Fact]
    public void Duas_fatias_verde_e_vermelha_com_percentual_e_total_de_cada_na_legenda_e_saldo_no_centro()
    {
        var card = GraficoViewModelFactory.Rosca(TipoGrafico.RecebimentosXDespesas, TamanhoGrafico.Metade,
            [Rec("Recebimentos", 6000m), Desp("Despesas", 2000m)]);

        Assert.True(card.MostrarRosca);
        Assert.False(card.Vazio);
        var series = card.Series.Cast<PieSeries<double>>().ToList();
        Assert.Equal(["Recebimentos", "Despesas"], series.Select(s => s.Name));
        Assert.Equal([6000d, 2000d], series.Select(s => s.Values!.Single()));
        // Fatias em degradê a partir da cor de cada uma (verde e vermelho), que é a mesma da legenda.
        Assert.All(series, s => Assert.IsType<LinearGradientPaint>(s.Fill));
        Assert.Equal(
            [
                new ItemLegenda("Recebimentos", "#2E9E5B", "R$ 6.000,00", "75%"),
                new ItemLegenda("Despesas", "#D13438", "R$ 2.000,00", "25%"),
            ],
            card.Legenda);
        Assert.Equal("Saldo", card.RotuloCentro);
        Assert.Equal("R$ 4.000,00", card.ValorCentro);
        // Saldo positivo em verde, como no cartão "Saldo do mês".
        Assert.Equal(1, card.SinalCentro);
        Assert.True(card.CentroPositivo);
        Assert.False(card.CentroNegativo);
    }

    [Fact]
    public void Saldo_negativo_no_centro_quando_gastou_mais()
    {
        var card = GraficoViewModelFactory.Rosca(TipoGrafico.RecebimentosXDespesas, TamanhoGrafico.Metade,
            [Rec("Recebimentos", 1500m), Desp("Despesas", 3849m)]);
        Assert.Equal("-R$ 2.349,00", card.ValorCentro);
        Assert.True(card.CentroNegativo); // vermelho
        Assert.False(card.CentroPositivo);
    }

    [Fact]
    public void Sem_valores_mostra_o_estado_vazio()
    {
        var card = GraficoViewModelFactory.Rosca(TipoGrafico.RecebimentosXDespesas, TamanhoGrafico.Metade, []);
        Assert.True(card.Vazio);
        Assert.False(card.MostrarRosca);
        Assert.Equal("Nenhum lançamento neste mês", card.MensagemVazia);
    }

    [Fact]
    public void Saldo_vem_do_tipo_da_fatia_e_nao_do_texto_do_rotulo()
    {
        // Rótulos trocados de propósito: quem diz o lado do saldo é o Tipo.
        var card = GraficoViewModelFactory.Rosca(TipoGrafico.RecebimentosXDespesas, TamanhoGrafico.Metade,
            [Rec("Entradas", 1000m), Desp("Gastos", 1500m)]);
        Assert.Equal("-R$ 500,00", card.ValorCentro);
        Assert.Equal(-1, card.SinalCentro);
    }

    [Fact]
    public void Total_das_outras_roscas_fica_na_cor_normal()
    {
        var card = GraficoViewModelFactory.Rosca(TipoGrafico.DespesasPorCategoria, TamanhoGrafico.Metade,
            [new Fatia("Mercado", 100m, "#123456")]);
        Assert.Equal(0, card.SinalCentro);
        Assert.False(card.CentroPositivo);
        Assert.False(card.CentroNegativo);
    }

    [Fact]
    public void No_celular_o_dinheiro_segue_o_formato_do_resto_do_app()
    {
        var card = GraficoViewModelFactory.Rosca(TipoGrafico.RecebimentosXDespesas, TamanhoGrafico.Metade,
            [Rec("Recebimentos", 1500m), Desp("Despesas", 3849m)], moeda: EstiloMoeda.Celular);
        Assert.Equal(InicioCelular.Moeda(-2349m), card.ValorCentro);
        Assert.Equal("− R$ 2.349,00", card.ValorCentro);
        Assert.Equal(["R$ 1.500,00", "R$ 3.849,00"], card.Legenda.Select(l => l.Valor));
        Assert.DoesNotContain(card.Legenda, l => l.Valor.Contains(' '));
        Assert.Equal("− R$ 1,5 mil", GraficoViewModelFactory.MoedaCurta(-1500, EstiloMoeda.Celular));
        Assert.Equal("-R$ 1,5 mil", GraficoViewModelFactory.MoedaCurta(-1500));

        // O eixo de valores dos cartesianos também usa o formato do celular.
        var barras = GraficoViewModelFactory.RecebidoXGasto(TamanhoGrafico.Metade,
            [new SerieMensal(new DateOnly(2026, 12, 1), 10m, 20m)], moeda: EstiloMoeda.Celular);
        Assert.Equal("− R$ 1,5 mil", barras.YAxes[0].Labeler(-1500));
    }

    private static Fatia Rec(string rotulo, decimal valor) => new(rotulo, valor, "#2E9E5B", TipoLancamento.Recebimento);
    private static Fatia Desp(string rotulo, decimal valor) => new(rotulo, valor, "#D13438", TipoLancamento.Despesa);
}
