using Financas.Domain;
using LiveChartsCore;
using LiveChartsCore.Measure;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Painting;

namespace Financas.App.ViewModels.Graficos;

/// <summary>Um cartão do painel: título, estado vazio e as séries/eixos do LiveCharts.</summary>
public sealed class GraficoCardViewModel
{
    public required TipoGrafico Tipo { get; init; }
    public required string Titulo { get; init; }
    public required TamanhoGrafico Tamanho { get; init; }
    public bool Vazio { get; init; }
    public string MensagemVazia { get; init; } = "Nenhum lançamento neste mês";
    public bool TemDados => !Vazio;
    /// <summary>true = PieChart (rosca); false = CartesianChart.</summary>
    public bool EhRosca { get; init; }
    public bool EhCartesiano => !EhRosca;
    public bool MostrarRosca => TemDados && EhRosca;
    public bool MostrarCartesiano => TemDados && EhCartesiano;

    public ISeries[] Series { get; init; } = [];
    public Axis[] XAxes { get; init; } = [];
    public Axis[] YAxes { get; init; } = [];
    public LegendPosition PosicaoLegenda { get; init; } = LegendPosition.Hidden;
    public SolidColorPaint? PincelTexto { get; init; }
}
