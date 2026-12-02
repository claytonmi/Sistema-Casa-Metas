using System.Globalization;
using Financas.Application.Painel;
using Financas.Domain;
using LiveChartsCore;
using LiveChartsCore.Measure;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Painting;
using LiveChartsCore.SkiaSharpView.Painting.Effects;
using SkiaSharp;

namespace Financas.App.ViewModels.Graficos;

/// <summary>Monta o <see cref="GraficoCardViewModel"/> de cada tipo do catálogo (spec 11.2).</summary>
public sealed class GraficoViewModelFactory(GraficosService servico)
{
    private static readonly CultureInfo PtBr = new("pt-BR");

    // Mesmos tons de CorValorConverter (recebido verde, gasto vermelho).
    private static readonly SKColor Verde = new(0x2E, 0x9E, 0x5B);
    private static readonly SKColor Vermelho = new(0xD1, 0x34, 0x38);
    private static readonly SKColor Azul = new(0x3B, 0x82, 0xF6);
    private static readonly SKColor Cinza = new(0x9C, 0xA3, 0xAF); // legível em tema claro e escuro
    private static readonly SKColor CinzaGrade = new(0x9C, 0xA3, 0xAF, 0x40);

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
        switch (tipo)
        {
            case TipoGrafico.DespesasPorCategoria:
                return Rosca(tipo, tamanho, await servico.PorCategoriaAsync(ano, mes, TipoLancamento.Despesa));
            case TipoGrafico.RecebimentosPorCategoria:
                return Rosca(tipo, tamanho, await servico.PorCategoriaAsync(ano, mes, TipoLancamento.Recebimento));
            case TipoGrafico.FixosXVariaveis:
                return Rosca(tipo, tamanho, await servico.FixosXVariaveisAsync(ano, mes));
            case TipoGrafico.RecebimentosXDespesas:
                return Rosca(tipo, tamanho, await servico.RecebimentosXDespesasAsync(ano, mes));
            case TipoGrafico.RecebidoXGasto:
                return RecebidoXGasto(tamanho, await servico.RecebidoXGastoAsync(ano, mes));
            case TipoGrafico.EvolucaoSaldo:
                return Evolucao(tamanho, await servico.EvolucaoSaldoAsync(ano, mes));
            case TipoGrafico.PrevistoXRealizado:
                var (rec, desp) = await servico.PrevistoXRealizadoAsync(ano, mes);
                return PrevistoXRealizado(tamanho, rec, desp);
            case TipoGrafico.MaioresDespesas:
                return Maiores(tamanho, await servico.MaioresDespesasAsync(ano, mes));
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

    internal static GraficoCardViewModel Rosca(TipoGrafico tipo, TamanhoGrafico tamanho, IReadOnlyList<Fatia> fatias)
    {
        var positivas = fatias.Where(f => f.Valor > 0).ToList();
        return new GraficoCardViewModel
        {
            Tipo = tipo, Titulo = Titulo(tipo), Tamanho = tamanho, EhRosca = true,
            Vazio = positivas.Count == 0,
            PosicaoLegenda = LegendPosition.Right,
            PincelTexto = Texto(),
            Series = positivas.Select(f => (ISeries)new PieSeries<double>
            {
                Name = f.Rotulo,
                Values = [(double)f.Valor],
                InnerRadius = 60,
                Fill = new SolidColorPaint(Cor(f.Cor)),
                ToolTipLabelFormatter = p => $"{f.Rotulo}: {Moeda(p.Coordinate.PrimaryValue)}",
            }).ToArray(),
        };
    }

    // ---- Cartesianos ----

    internal static GraficoCardViewModel RecebidoXGasto(TamanhoGrafico tamanho, IReadOnlyList<SerieMensal> serie) => new()
    {
        Tipo = TipoGrafico.RecebidoXGasto, Titulo = Titulo(TipoGrafico.RecebidoXGasto), Tamanho = tamanho,
        Vazio = serie.All(s => s.Recebido == 0 && s.Gasto == 0),
        PosicaoLegenda = LegendPosition.Bottom,
        PincelTexto = Texto(),
        Series =
        [
            Coluna("Recebido", Verde, serie.Select(s => (double)s.Recebido)),
            Coluna("Gasto", Vermelho, serie.Select(s => (double)s.Gasto)),
        ],
        XAxes = [EixoRotulos(serie.Select(s => s.Mes.ToString("MMM/yy", PtBr)).ToArray())],
        YAxes = [EixoValores()],
    };

    internal static GraficoCardViewModel Evolucao(TamanhoGrafico tamanho, IReadOnlyList<PontoSaldo> pontos) => new()
    {
        Tipo = TipoGrafico.EvolucaoSaldo, Titulo = Titulo(TipoGrafico.EvolucaoSaldo), Tamanho = tamanho,
        Vazio = pontos.All(p => p.Realizado == 0 && p.Previsto == 0),
        PosicaoLegenda = LegendPosition.Bottom,
        PincelTexto = Texto(),
        Series =
        [
            Linha("Realizado", Verde, pontos.Select(p => (double)p.Realizado), false),
            Linha("Previsto", Azul, pontos.Select(p => (double)p.Previsto), true),
        ],
        XAxes = [EixoRotulos(pontos.Select(p => p.Dia.ToString(PtBr)).ToArray())],
        YAxes = [EixoValores(zero: false)],
    };

    internal static GraficoCardViewModel PrevistoXRealizado(TamanhoGrafico tamanho, Totais rec, Totais desp) => new()
    {
        Tipo = TipoGrafico.PrevistoXRealizado, Titulo = Titulo(TipoGrafico.PrevistoXRealizado), Tamanho = tamanho,
        Vazio = rec.Previsto == 0 && rec.Realizado == 0 && desp.Previsto == 0 && desp.Realizado == 0,
        PosicaoLegenda = LegendPosition.Bottom,
        PincelTexto = Texto(),
        Series =
        [
            Coluna("Previsto", Azul, [(double)rec.Previsto, (double)desp.Previsto]),
            Coluna("Realizado", Verde, [(double)rec.Realizado, (double)desp.Realizado]),
        ],
        XAxes = [EixoRotulos(["Recebimentos", "Despesas"])],
        YAxes = [EixoValores()],
    };

    internal static GraficoCardViewModel Maiores(TamanhoGrafico tamanho, IReadOnlyList<Fatia> fatias)
    {
        // RowSeries desenha de baixo para cima: inverte para o maior ficar no topo.
        var ordem = fatias.Reverse().ToList();
        var pinceis = ordem.Select(f => new SolidColorPaint(Cor(f.Cor))).ToList();
        var serie = new RowSeries<double>
        {
            Name = "Despesa",
            Values = ordem.Select(f => (double)f.Valor).ToArray(),
            YToolTipLabelFormatter = p => Moeda(p.Coordinate.PrimaryValue),
        };
        serie.PointMeasured += p =>
        {
            if (p.Visual is not null && p.Index >= 0 && p.Index < pinceis.Count)
                p.Visual.Fill = pinceis[p.Index];
        };
        return new GraficoCardViewModel
        {
            Tipo = TipoGrafico.MaioresDespesas, Titulo = Titulo(TipoGrafico.MaioresDespesas), Tamanho = tamanho,
            Vazio = fatias.Count == 0,
            PincelTexto = Texto(),
            Series = [serie],
            XAxes = [EixoValores()],
            YAxes = [EixoRotulos(ordem.Select(f => f.Rotulo).ToArray())],
        };
    }

    // ---- Auxiliares ----

    private static ColumnSeries<double> Coluna(string nome, SKColor cor, IEnumerable<double> valores) => new()
    {
        Name = nome,
        Values = valores.ToArray(),
        Fill = new SolidColorPaint(cor),
        YToolTipLabelFormatter = p => $"{nome}: {Moeda(p.Coordinate.PrimaryValue)}",
    };

    private static LineSeries<double> Linha(string nome, SKColor cor, IEnumerable<double> valores, bool tracejada) => new()
    {
        Name = nome,
        Values = valores.ToArray(),
        Fill = null,
        GeometrySize = 0,
        LineSmoothness = 0,
        Stroke = new SolidColorPaint(cor, 2.5f) { PathEffect = tracejada ? new DashEffect([6f, 4f]) : null },
        YToolTipLabelFormatter = p => $"{nome}: {Moeda(p.Coordinate.PrimaryValue)}",
    };

    private static Axis EixoRotulos(string[] rotulos) => new()
    {
        Labels = rotulos,
        LabelsPaint = new SolidColorPaint(Cinza),
        TextSize = 12,
        SeparatorsPaint = null,
    };

    private static Axis EixoValores(bool zero = true) => new()
    {
        Labeler = v => v.ToString("C0", PtBr),
        LabelsPaint = new SolidColorPaint(Cinza),
        TextSize = 12,
        MinLimit = zero ? 0 : null,
        SeparatorsPaint = new SolidColorPaint(CinzaGrade, 1),
    };

    private static SolidColorPaint Texto() => new(Cinza);

    private static SKColor Cor(string hex) => SKColor.TryParse(hex, out var c) ? c : Cinza;

    private static string Moeda(double v) => v.ToString("C2", PtBr);
}
