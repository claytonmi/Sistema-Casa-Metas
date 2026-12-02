using Financas.App.ViewModels.Graficos;
using LiveChartsCore;
using LiveChartsCore.Measure;
using LiveChartsCore.SkiaSharpView;

namespace Financas.Mobile.ViewModels.Graficos;

/// <summary>Uma linha da legenda da rosca no celular (a cor já convertida para o MAUI).</summary>
public sealed record LegendaCelular(string Nome, Color Cor, string Valor, string Percentual);

/// <summary>
/// Um gráfico do Início no celular: o cartão montado pelo mesmo <see cref="GraficoViewModelFactory"/> do Windows, sempre
/// com largura total (o Tamanho Metade/Inteiro é ignorado). As cores do tema (textos, grade, dica) ficam no
/// <see cref="Card"/>, refeitas por <see cref="AplicarTema"/>; a tela liga-se a elas por Card.PincelTexto etc.
/// </summary>
public sealed class GraficoCelular
{
    public GraficoCelular(GraficoCardViewModel card, TemaGrafico tema)
    {
        Card = card;
        Legenda = card.Legenda.Select(l => new LegendaCelular(l.Nome, Color.FromArgb(l.Cor), l.Valor, l.Percentual)).ToList();
        AplicarTema(tema);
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
    public LegendPosition PosicaoLegenda => Card.PosicaoLegenda;

    /// <summary>Rosca: legenda própria embaixo (valor e percentual) e o total/saldo no centro.</summary>
    public IReadOnlyList<LegendaCelular> Legenda { get; }
    public string? RotuloCentro => Card.RotuloCentro;
    public string? ValorCentro => Card.ValorCentro;
    public bool CentroPositivo => Card.CentroPositivo;
    public bool CentroNegativo => Card.CentroNegativo;

    /// <summary>Altura do gráfico em si (a legenda da rosca fica abaixo, fora dele).</summary>
    public double Altura => Card.EhRosca ? 220 : 260;

    /// <summary>Chamado na thread da UI (ao montar e quando o tema do sistema muda).</summary>
    public void AplicarTema(TemaGrafico tema) => Card.AplicarTema(tema);
}
