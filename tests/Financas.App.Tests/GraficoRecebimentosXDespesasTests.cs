using Financas.App.ViewModels.Graficos;
using Financas.Application.Painel;
using Financas.Domain;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Painting;
using SkiaSharp;

namespace Financas.App.Tests;

/// <summary>Cartão "Recebimentos x Despesas" (rosca de duas fatias), montado pelo mesmo código do PC e do celular.</summary>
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
    public void Duas_fatias_verde_e_vermelha_em_rosca()
    {
        var card = GraficoViewModelFactory.Rosca(TipoGrafico.RecebimentosXDespesas, TamanhoGrafico.Metade,
            [new Fatia("Recebimentos", 6000m, "#2E9E5B"), new Fatia("Despesas", 2232.90m, "#D13438")]);

        Assert.True(card.MostrarRosca);
        Assert.False(card.Vazio);
        var series = card.Series.Cast<PieSeries<double>>().ToList();
        Assert.Equal(["Recebimentos", "Despesas"], series.Select(s => s.Name));
        Assert.Equal([6000d, 2232.90d], series.Select(s => s.Values!.Single()));
        Assert.Equal([new SKColor(0x2E, 0x9E, 0x5B), new SKColor(0xD1, 0x34, 0x38)],
                     series.Select(s => ((SolidColorPaint)s.Fill!).Color));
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
