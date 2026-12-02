using System.Globalization;
using Financas.Application.Painel;
using Financas.Domain;
using LiveChartsCore;
using LiveChartsCore.Measure;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Painting;
using LiveChartsCore.SkiaSharpView.Painting.Effects;
using SkiaSharp;
// No celular o MAUI também tem um LinearGradientPaint (Microsoft.Maui.Graphics, using global): aqui é sempre o do LiveCharts.
using LinearGradientPaint = LiveChartsCore.SkiaSharpView.Painting.LinearGradientPaint;

namespace Financas.App.ViewModels.Graficos;

/// <summary>
/// Monta o <see cref="GraficoCardViewModel"/> de cada tipo do catálogo (spec 11.2). Código compartilhado entre Windows e
/// celular: só usa o LiveChartsCore/SkiaSharp; as cores do tema vêm de <see cref="IFonteTemaGrafico"/>.
/// </summary>
/// <remarks>
/// Visual: colunas e barras arredondadas com leve degradê vertical/horizontal, rosca fina com fatias separadas pelo
/// contorno na cor do cartão, total no centro e legenda com valor e percentual, linha suavizada com área em degradê até
/// transparente, grade horizontal clara e valores do eixo abreviados ("R$ 2 mil").
/// </remarks>
public sealed class GraficoViewModelFactory(GraficosService servico, IFonteTemaGrafico tema)
{
    private static readonly CultureInfo PtBr = new("pt-BR");

    // Mesmos tons de CorValorConverter (recebido verde, gasto vermelho).
    private static readonly SKColor Verde = new(0x2E, 0x9E, 0x5B);
    private static readonly SKColor Vermelho = new(0xD1, 0x34, 0x38);
    private static readonly SKColor Azul = new(0x3B, 0x82, 0xF6);
    private static readonly SKColor Cinza = new(0x9C, 0xA3, 0xAF);

    private const double LarguraAnel = 34;
    private const float ContornoFatia = 2f;

    public static string Titulo(TipoGrafico tipo) => tipo switch
    {
        TipoGrafico.DespesasPorCategoria => "Despesas por categoria",
        TipoGrafico.RecebimentosPorCategoria => "Recebimentos por categoria",
        TipoGrafico.RecebidoXGasto => "Recebido x Gasto",
        TipoGrafico.EvolucaoSaldo => "Evolução do saldo",
        TipoGrafico.PrevistoXRealizado => "Previsto x Realizado",
        TipoGrafico.FixosXVariaveis => "Fixos x Variáveis",
        TipoGrafico.MaioresDespesas => "Maiores despesas do mês",
        TipoGrafico.RecebimentosXDespesas => "Recebimentos x Despesas",
        _ => tipo.ToString(),
    };

    public async Task<GraficoCardViewModel> CriarAsync(TipoGrafico tipo, int ano, int mes, TamanhoGrafico tamanho = TamanhoGrafico.Metade)
    {
        var atual = tema.Atual;
        switch (tipo)
        {
            case TipoGrafico.DespesasPorCategoria:
                return Rosca(tipo, tamanho, await servico.PorCategoriaAsync(ano, mes, TipoLancamento.Despesa), atual);
            case TipoGrafico.RecebimentosPorCategoria:
                return Rosca(tipo, tamanho, await servico.PorCategoriaAsync(ano, mes, TipoLancamento.Recebimento), atual);
            case TipoGrafico.FixosXVariaveis:
                return Rosca(tipo, tamanho, await servico.FixosXVariaveisAsync(ano, mes), atual);
            case TipoGrafico.RecebimentosXDespesas:
                return Rosca(tipo, tamanho, await servico.RecebimentosXDespesasAsync(ano, mes), atual);
            case TipoGrafico.RecebidoXGasto:
                return RecebidoXGasto(tamanho, await servico.RecebidoXGastoAsync(ano, mes), atual);
            case TipoGrafico.EvolucaoSaldo:
                return Evolucao(tamanho, await servico.EvolucaoSaldoAsync(ano, mes), atual);
            case TipoGrafico.PrevistoXRealizado:
                var (rec, desp) = await servico.PrevistoXRealizadoAsync(ano, mes);
                return PrevistoXRealizado(tamanho, rec, desp, atual);
            case TipoGrafico.MaioresDespesas:
                return Maiores(tamanho, await servico.MaioresDespesasAsync(ano, mes), atual);
            default:
                throw new ArgumentOutOfRangeException(nameof(tipo), tipo, null);
        }
    }

    /// <summary>Cartão vazio exibido quando um gráfico falha ao carregar (os demais seguem normais).</summary>
    public static GraficoCardViewModel Falha(TipoGrafico tipo, TamanhoGrafico tamanho) => new()
    {
        Tipo = tipo, Titulo = Titulo(tipo), Tamanho = tamanho, Vazio = true,
        MensagemVazia = "Não foi possível carregar este gráfico.",
    };

    // ---- Rosca ----

    internal static GraficoCardViewModel Rosca(TipoGrafico tipo, TamanhoGrafico tamanho, IReadOnlyList<Fatia> fatias,
        TemaGrafico? tema = null)
    {
        var positivas = Agrupar(fatias.Where(f => f.Valor > 0).ToList());
        var total = positivas.Sum(f => f.Valor);
        double Parte(Fatia f) => total == 0 ? 0 : (double)(f.Valor / total);

        var series = positivas.Select(f =>
        {
            var parte = Parte(f);
            var cor = Cor(f.Cor);
            return new PieSeries<double>
            {
                Name = f.Rotulo,
                Values = [(double)f.Valor],
                // Anel de largura fixa: a rosca fica fina e elegante em qualquer tamanho de cartão.
                MaxRadialColumnWidth = LarguraAnel,
                CornerRadius = positivas.Count > 1 ? 3 : 0, // fatia única: anel inteiro, sem emenda
                HoverPushout = 6,
                Fill = DegradeFatia(cor),
                ToolTipLabelFormatter = p => $"{f.Rotulo}: {Moeda(p.Coordinate.PrimaryValue)} ({Percentual(parte)})",
            };
        }).ToArray();

        // Recebimentos x Despesas: o centro mostra o saldo (recebido menos gasto); nas demais, o total.
        var ehSaldo = tipo == TipoGrafico.RecebimentosXDespesas;
        var centro = ehSaldo
            ? positivas.Sum(f => f.Rotulo == "Despesas" ? -f.Valor : f.Valor)
            : total;

        var card = new GraficoCardViewModel
        {
            Tipo = tipo, Titulo = Titulo(tipo), Tamanho = tamanho, EhRosca = true,
            Vazio = positivas.Count == 0,
            Series = series,
            Legenda = positivas.Select(f => new ItemLegenda(f.Rotulo, CorHex(Cor(f.Cor)), Moeda((double)f.Valor), Percentual(Parte(f))))
                .ToList(),
            RotuloCentro = ehSaldo ? "Saldo" : "Total",
            ValorCentro = Moeda((double)centro),
            // O contorno na cor do cartão abre um pequeno vão entre as fatias.
            AoAplicarTema = t =>
            {
                // Fatia única: sem contorno (senão aparece um risco onde o anel começa).
                foreach (var s in series) s.Stroke = series.Length > 1 ? new SolidColorPaint(t.FundoCartao, ContornoFatia) : null;
            },
        };
        card.AplicarTema(tema ?? TemaGrafico.Claro);
        return card;
    }

    /// <summary>
    /// Com mais de <see cref="MaximoFatias"/> fatias, as menores viram uma só ("Demais"): fatias finíssimas não se
    /// leem e a legenda precisa caber no cartão. Até esse limite a ordem original é mantida.
    /// </summary>
    internal static List<Fatia> Agrupar(List<Fatia> fatias)
    {
        if (fatias.Count <= MaximoFatias) return fatias;
        var ordem = fatias.OrderByDescending(f => f.Valor).ToList();
        var resto = ordem.Skip(MaximoFatias - 1).ToList();
        return [.. ordem.Take(MaximoFatias - 1), new Fatia($"Demais ({resto.Count})", resto.Sum(f => f.Valor), CorHex(Cinza))];
    }

    internal const int MaximoFatias = 8;

    // ---- Cartesianos ----

    internal static GraficoCardViewModel RecebidoXGasto(TamanhoGrafico tamanho, IReadOnlyList<SerieMensal> serie, TemaGrafico? tema = null) =>
        Cartesiano(new GraficoCardViewModel
        {
            Tipo = TipoGrafico.RecebidoXGasto, Titulo = Titulo(TipoGrafico.RecebidoXGasto), Tamanho = tamanho,
            Vazio = serie.All(s => s.Recebido == 0 && s.Gasto == 0),
            PosicaoLegenda = LegendPosition.Bottom,
            Series =
            [
                Coluna("Recebido", Verde, serie.Select(s => (double)s.Recebido)),
                Coluna("Gasto", Vermelho, serie.Select(s => (double)s.Gasto)),
            ],
            XAxes = [EixoRotulos(serie.Select(s => s.Mes.ToString("MMM/yy", PtBr)).ToArray())],
            YAxes = [EixoValores()],
        }, tema);

    internal static GraficoCardViewModel Evolucao(TamanhoGrafico tamanho, IReadOnlyList<PontoSaldo> pontos, TemaGrafico? tema = null) =>
        Cartesiano(new GraficoCardViewModel
        {
            Tipo = TipoGrafico.EvolucaoSaldo, Titulo = Titulo(TipoGrafico.EvolucaoSaldo), Tamanho = tamanho,
            Vazio = pontos.All(p => p.Realizado == 0 && p.Previsto == 0),
            PosicaoLegenda = LegendPosition.Bottom,
            Series =
            [
                Linha("Realizado", Verde, pontos.Select(p => (double)p.Realizado), false),
                Linha("Previsto", Azul, pontos.Select(p => (double)p.Previsto), true),
            ],
            XAxes = [EixoRotulos(pontos.Select(p => p.Dia.ToString(PtBr)).ToArray())],
            YAxes = [EixoValores(zero: false)],
        }, tema);

    internal static GraficoCardViewModel PrevistoXRealizado(TamanhoGrafico tamanho, Totais rec, Totais desp, TemaGrafico? tema = null) =>
        Cartesiano(new GraficoCardViewModel
        {
            Tipo = TipoGrafico.PrevistoXRealizado, Titulo = Titulo(TipoGrafico.PrevistoXRealizado), Tamanho = tamanho,
            Vazio = rec.Previsto == 0 && rec.Realizado == 0 && desp.Previsto == 0 && desp.Realizado == 0,
            PosicaoLegenda = LegendPosition.Bottom,
            Series =
            [
                Coluna("Previsto", Azul, [(double)rec.Previsto, (double)desp.Previsto]),
                Coluna("Realizado", Verde, [(double)rec.Realizado, (double)desp.Realizado]),
            ],
            XAxes = [EixoRotulos(["Recebimentos", "Despesas"])],
            YAxes = [EixoValores()],
        }, tema);

    internal static GraficoCardViewModel Maiores(TamanhoGrafico tamanho, IReadOnlyList<Fatia> fatias, TemaGrafico? tema = null)
    {
        // RowSeries desenha de baixo para cima: inverte para o maior ficar no topo.
        var ordem = fatias.Reverse().ToList();
        var pinceis = ordem.Select(f => DegradeHorizontal(Cor(f.Cor))).ToList();
        var serie = new RowSeries<double>
        {
            Name = "Despesa",
            Values = ordem.Select(f => (double)f.Valor).ToArray(),
            Rx = 6, Ry = 6,
            MaxBarWidth = 22,
            Padding = 6,
            YToolTipLabelFormatter = p => Moeda(p.Coordinate.PrimaryValue),
        };
        serie.PointMeasured += p =>
        {
            if (p.Visual is not null && p.Index >= 0 && p.Index < pinceis.Count)
                p.Visual.Fill = pinceis[p.Index];
        };
        return Cartesiano(new GraficoCardViewModel
        {
            Tipo = TipoGrafico.MaioresDespesas, Titulo = Titulo(TipoGrafico.MaioresDespesas), Tamanho = tamanho,
            Vazio = fatias.Count == 0,
            Series = [serie],
            XAxes = [EixoValores()],
            YAxes = [EixoRotulos(ordem.Select(f => f.Rotulo).ToArray())],
        }, tema);
    }

    /// <summary>Liga as cores dos eixos ao tema: rótulos em tom suave, grade só no eixo de valores.</summary>
    private static GraficoCardViewModel Cartesiano(GraficoCardViewModel card, TemaGrafico? tema)
    {
        var eixos = card.XAxes.Concat(card.YAxes).ToArray();
        var linhas = card.Series.OfType<LineSeries<double>>().Where(l => l.GeometrySize > 0).ToArray();
        card.AoAplicarTema = t =>
        {
            foreach (var eixo in eixos)
            {
                eixo.LabelsPaint = new SolidColorPaint(t.TextoSuave);
                if (eixo.SeparatorsPaint is not null) eixo.SeparatorsPaint = new SolidColorPaint(t.Grade, 1);
            }
            // Pontos da linha com borda na cor do cartão: ficam "soltos" da área em degradê.
            foreach (var l in linhas) l.GeometryStroke = new SolidColorPaint(t.FundoCartao, 2);
        };
        card.AplicarTema(tema ?? TemaGrafico.Claro);
        return card;
    }

    // ---- Auxiliares ----

    private static ColumnSeries<double> Coluna(string nome, SKColor cor, IEnumerable<double> valores) => new()
    {
        Name = nome,
        Values = valores.ToArray(),
        Fill = DegradeVertical(cor),
        Stroke = null,
        Rx = 6, Ry = 6,
        MaxBarWidth = 30,
        Padding = 6,
        YToolTipLabelFormatter = p => $"{nome}: {Moeda(p.Coordinate.PrimaryValue)}",
    };

    private static LineSeries<double> Linha(string nome, SKColor cor, IEnumerable<double> valores, bool tracejada) => new()
    {
        Name = nome,
        Values = valores.ToArray(),
        // Área sob a linha em degradê até sumir; a prevista fica só tracejada.
        Fill = tracejada ? null : new LinearGradientPaint(cor.WithAlpha(0x55), cor.WithAlpha(0x00), new SKPoint(0.5f, 0), new SKPoint(0.5f, 1)),
        GeometrySize = tracejada ? 0 : 5,
        GeometryFill = tracejada ? null : new SolidColorPaint(cor),
        LineSmoothness = 0.6,
        Stroke = new SolidColorPaint(cor, tracejada ? 2f : 3f)
        {
            StrokeCap = SKStrokeCap.Round,
            PathEffect = tracejada ? new DashEffect([6f, 5f]) : null,
        },
        YToolTipLabelFormatter = p => $"{nome}: {Moeda(p.Coordinate.PrimaryValue)}",
    };

    private static Axis EixoRotulos(string[] rotulos) => new()
    {
        Labels = rotulos,
        TextSize = 12,
        SeparatorsPaint = null,
        TicksPaint = null,
    };

    private static Axis EixoValores(bool zero = true) => new()
    {
        Labeler = MoedaCurta,
        TextSize = 12,
        MinLimit = zero ? 0 : null,
        SeparatorsPaint = new SolidColorPaint(TemaGrafico.Claro.Grade, 1),
        TicksPaint = null,
    };

    // Degradês discretos (do tom um pouco mais claro para o original): dão volume sem brilho "futurista".
    private static LinearGradientPaint DegradeVertical(SKColor cor) =>
        new(Clarear(cor, 0.22f), cor, new SKPoint(0.5f, 0), new SKPoint(0.5f, 1));

    private static LinearGradientPaint DegradeHorizontal(SKColor cor) =>
        new(cor, Clarear(cor, 0.22f), new SKPoint(0, 0.5f), new SKPoint(1, 0.5f));

    private static LinearGradientPaint DegradeFatia(SKColor cor) =>
        new(Clarear(cor, 0.18f), Escurecer(cor, 0.08f), new SKPoint(0, 0), new SKPoint(1, 1));

    internal static SKColor Clarear(SKColor c, float t) => new(
        (byte)(c.Red + (255 - c.Red) * t), (byte)(c.Green + (255 - c.Green) * t), (byte)(c.Blue + (255 - c.Blue) * t), c.Alpha);

    internal static SKColor Escurecer(SKColor c, float t) => new(
        (byte)(c.Red * (1 - t)), (byte)(c.Green * (1 - t)), (byte)(c.Blue * (1 - t)), c.Alpha);

    private static SKColor Cor(string hex) => SKColor.TryParse(hex, out var c) ? c : Cinza;

    private static string CorHex(SKColor c) => $"#{c.Red:X2}{c.Green:X2}{c.Blue:X2}";

    private static string Moeda(double v) => v.ToString("C2", PtBr);

    private static string Percentual(double parte) => parte.ToString("P0", PtBr);

    /// <summary>Valor do eixo abreviado: "R$ 850", "R$ 1,5 mil", "R$ 2 mi" (negativos com "-").</summary>
    internal static string MoedaCurta(double v)
    {
        var sinal = v < 0 ? "-" : "";
        var a = Math.Abs(v);
        var texto = a >= 1_000_000 ? $"{(a / 1_000_000).ToString("0.#", PtBr)} mi"
            : a >= 1_000 ? $"{(a / 1_000).ToString("0.#", PtBr)} mil"
            : a.ToString("0", PtBr);
        return $"{sinal}R$ {texto}";
    }
}
