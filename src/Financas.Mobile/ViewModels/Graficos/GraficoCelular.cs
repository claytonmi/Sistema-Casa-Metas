using CommunityToolkit.Mvvm.ComponentModel;
using Financas.App.ViewModels.Graficos;
using LiveChartsCore;
using LiveChartsCore.Measure;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Painting;
using SkiaSharp;

namespace Financas.Mobile.ViewModels.Graficos;

/// <summary>
/// Um gráfico do Início no celular: o cartão montado pelo mesmo <see cref="GraficoViewModelFactory"/> do Windows, sempre
/// com largura total (o Tamanho Metade/Inteiro é ignorado) e com textos na cor do tema claro/escuro do sistema.
/// </summary>
public partial class GraficoCelular : ObservableObject
{
    private static readonly SKColor TextoClaro = new(0x4B, 0x55, 0x63);  // tema claro: cinza escuro
    private static readonly SKColor TextoEscuro = new(0xD1, 0xD5, 0xDB); // tema escuro: cinza claro

    public GraficoCelular(GraficoCardViewModel card, bool escuro)
    {
        Card = card;
        AplicarTema(escuro);
    }

    public GraficoCardViewModel Card { get; }

    public string Titulo => Card.Titulo;
    public bool Vazio => Card.Vazio;
    public string MensagemVazia => Card.MensagemVazia;
    public bool MostrarRosca => Card.MostrarRosca;
    public bool MostrarCartesiano => Card.MostrarCartesiano;
    public ISeries[] Series => Card.Series;
    public Axis[] XAxes => Card.XAxes;
    public Axis[] YAxes => Card.YAxes;

    /// <summary>No celular a legenda da rosca vai embaixo: à direita ela espreme o gráfico na tela estreita.</summary>
    public LegendPosition PosicaoLegenda => Card.EhRosca ? LegendPosition.Bottom : Card.PosicaoLegenda;

    /// <summary>Altura do gráfico; a rosca leva a legenda embaixo e precisa de mais espaço.</summary>
    public double Altura => Card.EhRosca ? 320 : 260;

    [ObservableProperty] public partial SolidColorPaint PincelTexto { get; set; } = new(TextoClaro);

    /// <summary>Chamado na thread da UI (ao montar e quando o tema do sistema muda).</summary>
    public void AplicarTema(bool escuro)
    {
        var cor = escuro ? TextoEscuro : TextoClaro;
        PincelTexto = new SolidColorPaint(cor);
        foreach (var eixo in Card.XAxes.Concat(Card.YAxes)) eixo.LabelsPaint = new SolidColorPaint(cor);
    }
}
