using Financas.App.ViewModels.Graficos;
using Financas.Application.Painel;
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
            [new Fatia("Recebimentos", 6000m, "#2E9E5B"), new Fatia("Despesas", 2000m, "#D13438")]);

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
    }

    [Fact]
    public void Saldo_negativo_no_centro_quando_gastou_mais()
    {
        var card = GraficoViewModelFactory.Rosca(TipoGrafico.RecebimentosXDespesas, TamanhoGrafico.Metade,
            [new Fatia("Recebimentos", 1500m, "#2E9E5B"), new Fatia("Despesas", 3849m, "#D13438")]);
        Assert.Equal("-R$ 2.349,00", card.ValorCentro);
    }

    [Fact]
    public void Sem_valores_mostra_o_estado_vazio()
    {
        var card = GraficoViewModelFactory.Rosca(TipoGrafico.RecebimentosXDespesas, TamanhoGrafico.Metade, []);
        Assert.True(card.Vazio);
        Assert.False(card.MostrarRosca);
        Assert.Equal("Nenhum lançamento neste mês", card.MensagemVazia);
    }
}
