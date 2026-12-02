using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Financas.App.Tests;

/// <summary>Cor efetivamente vista atrás de um elemento e contraste do texto sobre ela (WCAG).</summary>
public static class CoresTela
{
    /// <summary>
    /// Sobe a árvore visual a partir do elemento juntando os fundos sólidos (Border/Panel/Control) até chegar a um
    /// opaco, e os compõe de baixo para cima: é a cor que aparece atrás do elemento na tela.
    /// </summary>
    public static Color FundoEfetivo(DependencyObject elemento)
    {
        var camadas = new List<Color>();
        for (DependencyObject? atual = elemento; atual is not null; atual = Pai(atual))
        {
            var pincel = atual switch
            {
                Border b => b.Background,
                Panel p => p.Background,
                Window w => w.Background,
                _ => null,
            };
            if (pincel is not SolidColorBrush solido) continue;
            var cor = solido.Color;
            cor.A = (byte)Math.Round(cor.A * solido.Opacity);
            if (cor.A == 0) continue;
            camadas.Add(cor);
            if (cor.A == 255) break;
        }
        var resultado = Colors.White; // nada opaco: o que estiver por trás (não acontece com a janela pintada)
        for (var i = camadas.Count - 1; i >= 0; i--) resultado = Compor(camadas[i], resultado);
        return resultado;
    }

    private static DependencyObject? Pai(DependencyObject d) =>
        d is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) ?? LogicalTreeHelper.GetParent(d)
        : LogicalTreeHelper.GetParent(d);

    private static Color Compor(Color cima, Color baixo)
    {
        var a = cima.A / 255.0;
        byte Canal(byte c, byte b) => (byte)Math.Round(c * a + b * (1 - a));
        return Color.FromRgb(Canal(cima.R, baixo.R), Canal(cima.G, baixo.G), Canal(cima.B, baixo.B));
    }

    public static double Luminancia(Color c)
    {
        static double Lin(byte v)
        {
            var s = v / 255.0;
            return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Lin(c.R) + 0.7152 * Lin(c.G) + 0.0722 * Lin(c.B);
    }

    /// <summary>Razão de contraste WCAG (1 a 21). Texto normal legível: 4,5 ou mais.</summary>
    public static double Contraste(Color a, Color b)
    {
        var (la, lb) = (Luminancia(a), Luminancia(b));
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    /// <summary>Cor do texto (a cor sólida do Foreground, composta sobre o fundo se for translúcida).</summary>
    public static Color CorTexto(DependencyObject texto, Color fundo)
    {
        var pincel = texto switch
        {
            TextBlock t => t.Foreground,
            Control c => c.Foreground,
            _ => texto.GetType().GetProperty("Foreground")?.GetValue(texto) as Brush, // ícones do WPF-UI
        };
        var solido = Assert.IsType<SolidColorBrush>(pincel);
        var cor = solido.Color;
        cor.A = (byte)Math.Round(cor.A * solido.Opacity);
        return Compor(cor, fundo);
    }

    /// <summary>Texto (já levando em conta a Opacity do próprio elemento) legível sobre o fundo efetivo.</summary>
    public static void AssertLegivel(FrameworkElement texto, string onde, double minimo = 4.5)
    {
        var fundo = FundoEfetivo(texto);
        var cor = CorTexto(texto, fundo);
        if (texto.Opacity < 1) cor = Compor(Color.FromArgb((byte)Math.Round(255 * texto.Opacity), cor.R, cor.G, cor.B), fundo);
        var contraste = Contraste(cor, fundo);
        Assert.True(contraste >= minimo, $"{onde}: texto {cor} sobre fundo {fundo} tem contraste {contraste:0.00} (mínimo {minimo})");
    }
}
