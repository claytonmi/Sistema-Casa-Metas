using Financas.App.ViewModels.Graficos;
using SkiaSharp;

namespace Financas.Mobile.ViewModels.Graficos;

/// <summary>
/// Cores dos gráficos no celular: segue o tema claro/escuro do sistema, com o fundo dos cartões do Início (branco no
/// claro, azul-escuro no escuro). Sem Application (sincronização em segundo plano) fica no claro.
/// </summary>
public sealed class TemaGraficoCelular : IFonteTemaGrafico
{
    private static readonly SKColor CartaoClaro = SKColors.White;
    private static readonly SKColor CartaoEscuro = new(0x1B, 0x24, 0x30); // FolhaSuperficieEscuro (Colors.xaml)

    private volatile bool _escuro;

    public TemaGraficoCelular()
    {
        if (Microsoft.Maui.Controls.Application.Current is not { } app) return;
        _escuro = app.RequestedTheme == AppTheme.Dark;
        app.RequestedThemeChanged += (_, e) =>
        {
            _escuro = e.RequestedTheme == AppTheme.Dark;
            Mudou?.Invoke(this, EventArgs.Empty);
        };
    }

    /// <summary>Pode ser lido fora da thread da UI (a montagem dos gráficos roda em segundo plano).</summary>
    public TemaGrafico Atual => Para(_escuro);

    public event EventHandler? Mudou;

    public static TemaGrafico Para(bool escuro) => TemaGrafico.Padrao(escuro, escuro ? CartaoEscuro : CartaoClaro);
}
