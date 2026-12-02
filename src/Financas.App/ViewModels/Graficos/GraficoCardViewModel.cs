using System.ComponentModel;
using System.Runtime.CompilerServices;
using Financas.Domain;
using LiveChartsCore;
using LiveChartsCore.Measure;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Painting;

namespace Financas.App.ViewModels.Graficos;

/// <summary>Uma linha da legenda da rosca: cor, nome, valor e percentual do total.</summary>
public sealed record ItemLegenda(string Nome, string Cor, string Valor, string Percentual);

/// <summary>
/// Um cartão do painel: título, estado vazio e as séries/eixos do LiveCharts. As cores que dependem do tema (textos,
/// grade, dica, contorno das fatias) são refeitas por <see cref="AplicarTema"/>, inclusive com o gráfico na tela.
/// </summary>
public sealed class GraficoCardViewModel : INotifyPropertyChanged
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
    /// <summary>Legenda do próprio LiveCharts (gráficos cartesianos); a rosca usa <see cref="Legenda"/>.</summary>
    public LegendPosition PosicaoLegenda { get; init; } = LegendPosition.Hidden;

    /// <summary>Rosca: legenda desenhada pela tela, com valor e percentual de cada fatia.</summary>
    public IReadOnlyList<ItemLegenda> Legenda { get; init; } = [];
    /// <summary>Rosca: texto no centro ("Total", "Saldo") e o valor.</summary>
    public string? RotuloCentro { get; init; }
    public string? ValorCentro { get; init; }
    /// <summary>Sinal do saldo no centro: 1 verde, -1 vermelho (como nos cartões do resumo); 0 = total, cor normal.</summary>
    public int SinalCentro { get; init; }
    public bool CentroPositivo => SinalCentro > 0;
    public bool CentroNegativo => SinalCentro < 0;

    /// <summary>Partes que dependem do tema, montadas pela fábrica (eixos, contornos, pontos).</summary>
    internal Action<TemaGrafico>? AoAplicarTema { get; set; }

    public TemaGrafico Tema { get; private set; } = TemaGrafico.Claro;
    public SolidColorPaint? PincelTexto { get; private set; }
    public SolidColorPaint? PincelDicaFundo { get; private set; }
    public SolidColorPaint? PincelDicaTexto { get; private set; }

    /// <summary>Chamado na thread da interface: ao montar o cartão e quando o tema muda.</summary>
    public void AplicarTema(TemaGrafico tema)
    {
        Tema = tema;
        AoAplicarTema?.Invoke(tema);
        PincelTexto = new SolidColorPaint(tema.Texto);
        PincelDicaFundo = new SolidColorPaint(tema.FundoDica);
        PincelDicaTexto = new SolidColorPaint(tema.TextoDica);
        Avisar(nameof(Tema));
        Avisar(nameof(PincelTexto));
        Avisar(nameof(PincelDicaFundo));
        Avisar(nameof(PincelDicaTexto));
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void Avisar([CallerMemberName] string? nome = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nome));
}
