using System.Windows;
using System.Windows.Media;
using Financas.App.ViewModels.Graficos;
using SkiaSharp;
using Wpf.Ui.Appearance;

namespace Financas.App.Infra;

/// <summary>
/// Cores dos gráficos a partir dos recursos do tema do WPF-UI em uso (claro ou escuro): o fundo do cartão do Início
/// (ControlFillColorDefault sobre o fundo da janela) e os textos primário/secundário. Avisa quando o tema é trocado
/// nas Configurações ou pelo sistema (ApplicationThemeManager.Changed, estático: Dispose desfaz a inscrição).
/// </summary>
public sealed class TemaGraficoWpf : IFonteTemaGrafico, IDisposable
{
    private readonly ThemeChangedEvent _aoMudarTema;

    public TemaGraficoWpf()
    {
        _aoMudarTema = (_, _) => Mudou?.Invoke(this, EventArgs.Empty);
        ApplicationThemeManager.Changed += _aoMudarTema;
    }

    public void Dispose() => ApplicationThemeManager.Changed -= _aoMudarTema;

    public event EventHandler? Mudou;

    public TemaGrafico Atual => Ler(System.Windows.Application.Current);

    internal static TemaGrafico Ler(System.Windows.Application? app)
    {
        Color? Cor(string chave) => (app?.TryFindResource(chave) as SolidColorBrush)?.Color;

        var janela = Cor("ApplicationBackgroundBrush") ?? Colors.White;
        var cartao = Compor(Cor("ControlFillColorDefaultBrush") ?? Colors.Transparent, janela);
        var escuro = Luminancia(cartao) < 0.4;
        var tema = TemaGrafico.Padrao(escuro, Sk(cartao));
        return tema with
        {
            Texto = Cor("TextFillColorPrimaryBrush") is { } t ? Sk(Compor(t, cartao)) : tema.Texto,
            TextoSuave = Cor("TextFillColorSecondaryBrush") is { } s ? Sk(Compor(s, cartao)) : tema.TextoSuave,
        };
    }

    private static Color Compor(Color cima, Color baixo)
    {
        var a = cima.A / 255.0;
        byte Canal(byte c, byte b) => (byte)Math.Round(c * a + b * (1 - a));
        return Color.FromRgb(Canal(cima.R, baixo.R), Canal(cima.G, baixo.G), Canal(cima.B, baixo.B));
    }

    private static double Luminancia(Color c) => (0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B) / 255.0;

    private static SKColor Sk(Color c) => new(c.R, c.G, c.B, c.A);
}
