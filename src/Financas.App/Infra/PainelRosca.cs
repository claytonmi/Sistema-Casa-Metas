using System.Windows;
using System.Windows.Controls;

namespace Financas.App.Infra;

/// <summary>
/// Layout da rosca do Início: o 1º filho é a rosca (com o total no centro) e o 2º a legenda. A legenda fica ao lado
/// quando cabe inteira junto com uma rosca de pelo menos <see cref="LarguraMinimaRosca"/>; senão (cartão "Metade" em
/// janela estreita, nomes ou valores longos) desce para baixo da rosca e ocupa a largura do cartão. Assim valor e
/// percentual nunca são cortados; o nome é o único que encolhe (com reticências) se nem embaixo couber.
/// </summary>
public sealed class PainelRosca : Panel
{
    public const double LarguraMinimaRosca = 200;
    /// <summary>Altura do cartão com a legenda ao lado (a mesma dos cartesianos).</summary>
    public const double AlturaLado = 280;
    /// <summary>Altura da rosca com a legenda embaixo.</summary>
    public const double AlturaRoscaEmPilha = 220;
    private const double EspacoLado = 16;
    private const double EspacoPilha = 12;

    /// <summary>Verdadeiro quando o último layout pôs a legenda embaixo da rosca (para testes e diagnóstico).</summary>
    public bool LegendaEmbaixo { get; private set; }

    private UIElement? Rosca => InternalChildren.Count > 0 ? InternalChildren[0] : null;
    private UIElement? Legenda => InternalChildren.Count > 1 ? InternalChildren[1] : null;

    protected override Size MeasureOverride(Size disponivel)
    {
        var largura = double.IsInfinity(disponivel.Width) ? 0 : disponivel.Width;
        var legenda = Legenda;
        legenda?.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var natural = legenda?.DesiredSize ?? default;

        LegendaEmbaixo = legenda is not null && natural.Width > 0
            && largura < LarguraMinimaRosca + EspacoLado + natural.Width;

        if (!LegendaEmbaixo)
        {
            // Mede de novo com a largura final: sem isso o nome mais longo que o limite da coluna era cortado seco, sem
            // reticências (com largura infinita o texto é formatado sem limite).
            legenda?.Measure(new Size(natural.Width, double.PositiveInfinity));
            var altura = double.IsInfinity(disponivel.Height) ? AlturaLado : disponivel.Height;
            Rosca?.Measure(new Size(Math.Max(0, largura - LarguraLegendaLado(natural)), altura));
            return new Size(largura, Math.Max(altura, natural.Height));
        }

        Rosca?.Measure(new Size(largura, AlturaRoscaEmPilha));
        legenda!.Measure(new Size(largura, double.PositiveInfinity));
        return new Size(largura, AlturaRoscaEmPilha + EspacoPilha + legenda.DesiredSize.Height);
    }

    protected override Size ArrangeOverride(Size final)
    {
        var legenda = Legenda;
        var natural = legenda?.DesiredSize ?? default;
        if (!LegendaEmbaixo)
        {
            var lado = LarguraLegendaLado(natural);
            Rosca?.Arrange(new Rect(0, 0, Math.Max(0, final.Width - lado), final.Height));
            legenda?.Arrange(new Rect(Math.Max(0, final.Width - natural.Width), Math.Max(0, (final.Height - natural.Height) / 2),
                Math.Min(natural.Width, final.Width), natural.Height));
            return final;
        }

        Rosca?.Arrange(new Rect(0, 0, final.Width, AlturaRoscaEmPilha));
        // Embaixo: centralizada se for mais estreita que o cartão; senão ocupa a largura toda (o nome encolhe).
        var w = Math.Min(natural.Width, final.Width);
        legenda!.Arrange(new Rect((final.Width - w) / 2, AlturaRoscaEmPilha + EspacoPilha, w, legenda.DesiredSize.Height));
        return final;
    }

    private static double LarguraLegendaLado(Size natural) => natural.Width > 0 ? natural.Width + EspacoLado : 0;
}
