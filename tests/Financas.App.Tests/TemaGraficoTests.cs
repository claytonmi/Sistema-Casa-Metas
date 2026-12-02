using Financas.App.ViewModels.Graficos;
using Financas.Application.Painel;
using Financas.Domain;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Painting;
using SkiaSharp;

namespace Financas.App.Tests;

/// <summary>Cores dos gráficos por tema (claro/escuro) e a troca de tema com o cartão já montado.</summary>
// Na coleção WPF (em série): os inicializadores estáticos do LiveCharts não são seguros entre threads e
// corrompiam um dicionário interno quando estes testes montavam séries junto com os gráficos dos testes de tela.
[Collection(ColecaoWpf.Nome)]
public class TemaGraficoTests
{
    private static double Luminancia(SKColor c)
    {
        static double Lin(byte v)
        {
            var s = v / 255.0;
            return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Lin(c.Red) + 0.7152 * Lin(c.Green) + 0.0722 * Lin(c.Blue);
    }

    private static double Contraste(SKColor a, SKColor b)
    {
        var (la, lb) = (Luminancia(a), Luminancia(b));
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    private static SKColor Opaco(SKColor cor, SKColor fundo)
    {
        var a = cor.Alpha / 255.0;
        byte C(byte c, byte b) => (byte)Math.Round(c * a + b * (1 - a));
        return new SKColor(C(cor.Red, fundo.Red), C(cor.Green, fundo.Green), C(cor.Blue, fundo.Blue));
    }

    public static TheoryData<string, TemaGrafico> Temas => new()
    {
        { "claro (PC)", TemaGrafico.Claro },
        { "escuro (PC)", TemaGrafico.Escuro },
        { "claro (cartão branco)", TemaGrafico.Padrao(false, SKColors.White) },
        { "escuro (cartão Gray900 do celular)", TemaGrafico.Padrao(true, new SKColor(0x21, 0x21, 0x21)) },
    };

    [Theory]
    [MemberData(nameof(Temas))]
    public void Textos_legiveis_sobre_o_cartao_e_grade_discreta(string nome, TemaGrafico tema)
    {
        var fundo = tema.FundoCartao;
        Assert.True(Contraste(tema.Texto, fundo) >= 7, $"{nome}: texto");
        Assert.True(Contraste(tema.TextoSuave, fundo) >= 4.5, $"{nome}: texto suave");
        Assert.True(Contraste(tema.TextoDica, Opaco(tema.FundoDica, fundo)) >= 7, $"{nome}: dica");
        // Grade presente, mas bem mais fraca que o texto.
        var grade = Contraste(Opaco(tema.Grade, fundo), fundo);
        Assert.InRange(grade, 1.05, 1.6);
    }

    [Fact]
    public void Padrao_escolhe_texto_claro_no_escuro_e_escuro_no_claro()
    {
        Assert.False(TemaGrafico.Claro.EhEscuro);
        Assert.True(TemaGrafico.Escuro.EhEscuro);
        Assert.True(Luminancia(TemaGrafico.Escuro.Texto) > 0.6);
        Assert.True(Luminancia(TemaGrafico.Claro.Texto) < 0.1);
        Assert.Equal(new SKColor(0x21, 0x21, 0x21), TemaGrafico.Padrao(true, new SKColor(0x21, 0x21, 0x21)).FundoCartao);
    }

    [Fact]
    public void Trocar_o_tema_refaz_eixos_grade_legenda_e_dica_do_cartao_montado()
    {
        var card = GraficoViewModelFactory.RecebidoXGasto(TamanhoGrafico.Metade,
            [new SerieMensal(new DateOnly(2026, 11, 1), 100m, 50m), new SerieMensal(new DateOnly(2026, 12, 1), 80m, 90m)],
            TemaGrafico.Claro);
        var avisos = new List<string?>();
        card.PropertyChanged += (_, e) => avisos.Add(e.PropertyName);

        void Conferir(TemaGrafico t)
        {
            Assert.Same(t, card.Tema);
            Assert.Equal(t.Texto, card.PincelTexto!.Color);
            Assert.Equal(t.FundoDica, card.PincelDicaFundo!.Color);
            Assert.Equal(t.TextoDica, card.PincelDicaTexto!.Color);
            Assert.All(card.XAxes.Concat(card.YAxes), e => Assert.Equal(t.TextoSuave, ((SolidColorPaint)e.LabelsPaint!).Color));
            Assert.Null(card.XAxes.Single().SeparatorsPaint); // só linhas horizontais
            Assert.Equal(t.Grade, ((SolidColorPaint)card.YAxes.Single().SeparatorsPaint!).Color);
        }

        Conferir(TemaGrafico.Claro);
        card.AplicarTema(TemaGrafico.Escuro);
        Conferir(TemaGrafico.Escuro);
        Assert.Contains(nameof(GraficoCardViewModel.PincelTexto), avisos);
        Assert.Contains(nameof(GraficoCardViewModel.PincelDicaFundo), avisos);
        card.AplicarTema(TemaGrafico.Claro);
        Conferir(TemaGrafico.Claro);
    }

    [Fact]
    public void Colunas_arredondadas_em_degrade_e_valores_do_eixo_abreviados()
    {
        var card = GraficoViewModelFactory.PrevistoXRealizado(TamanhoGrafico.Metade, new Totais(10m, 20m), new Totais(5m, 8m));
        Assert.All(card.Series.Cast<ColumnSeries<double>>(), s =>
        {
            Assert.IsType<LinearGradientPaint>(s.Fill);
            Assert.True(s.Rx > 0 && s.Ry > 0);
        });
        var labeler = card.YAxes.Single().Labeler!;
        Assert.Equal("R$ 0", labeler(0));
        Assert.Equal("R$ 850", labeler(850));
        Assert.Equal("R$ 2 mil", labeler(2000));
        Assert.Equal("R$ 1,5 mil", labeler(1500));
        Assert.Equal("R$ 1,2 mi", labeler(1_200_000));
        Assert.Equal("-R$ 2 mil", labeler(-2000));
    }

    [Fact]
    public void Linha_do_saldo_suave_com_area_em_degrade_e_previsto_tracejado_sem_area()
    {
        var card = GraficoViewModelFactory.Evolucao(TamanhoGrafico.Inteiro,
            [new PontoSaldo(1, 10m, 20m), new PontoSaldo(2, 30m, 25m)], TemaGrafico.Escuro);
        var linhas = card.Series.Cast<LineSeries<double>>().ToList();
        var realizado = linhas.Single(l => l.Name == "Realizado");
        var previsto = linhas.Single(l => l.Name == "Previsto");
        Assert.True(realizado.LineSmoothness > 0);
        Assert.IsType<LinearGradientPaint>(realizado.Fill);
        Assert.True(realizado.GeometrySize > 0);
        // A borda dos pontos é a cor do cartão: refeita ao trocar o tema.
        Assert.Equal(TemaGrafico.Escuro.FundoCartao, ((SolidColorPaint)realizado.GeometryStroke!).Color);
        card.AplicarTema(TemaGrafico.Claro);
        Assert.Equal(TemaGrafico.Claro.FundoCartao, ((SolidColorPaint)realizado.GeometryStroke!).Color);
        Assert.Null(previsto.Fill);
        Assert.NotNull(((SolidColorPaint)previsto.Stroke!).PathEffect);
    }

    [Fact]
    public void Rosca_separa_as_fatias_com_a_cor_do_cartao_do_tema_e_fatia_unica_fica_inteira()
    {
        var card = GraficoViewModelFactory.Rosca(TipoGrafico.FixosXVariaveis, TamanhoGrafico.Metade,
            [new Fatia("Fixos", 30m, "#3B82F6"), new Fatia("Variáveis", 70m, "#F59E0B")], TemaGrafico.Escuro);
        var fatias = card.Series.Cast<PieSeries<double>>().ToList();
        Assert.All(fatias, f => Assert.Equal(TemaGrafico.Escuro.FundoCartao, ((SolidColorPaint)f.Stroke!).Color));
        card.AplicarTema(TemaGrafico.Claro);
        Assert.All(fatias, f => Assert.Equal(TemaGrafico.Claro.FundoCartao, ((SolidColorPaint)f.Stroke!).Color));
        Assert.Equal("Total", card.RotuloCentro);
        Assert.Equal("R$ 100,00", card.ValorCentro);
        Assert.Equal(["30%", "70%"], card.Legenda.Select(l => l.Percentual));

        var unica = GraficoViewModelFactory.Rosca(TipoGrafico.FixosXVariaveis, TamanhoGrafico.Metade,
            [new Fatia("Fixos", 0m, "#3B82F6"), new Fatia("Variáveis", 70m, "#F59E0B")], TemaGrafico.Escuro);
        var so = Assert.IsType<PieSeries<double>>(Assert.Single(unica.Series));
        Assert.Null(so.Stroke);
        Assert.Equal(0, so.CornerRadius);
    }

    [Fact]
    public void Rosca_com_muitas_fatias_junta_as_menores_em_Demais()
    {
        var fatias = Enumerable.Range(1, 11).Select(i => new Fatia($"C{i}", i * 10m, "#123456")).ToList();
        var card = GraficoViewModelFactory.Rosca(TipoGrafico.DespesasPorCategoria, TamanhoGrafico.Metade, fatias);

        Assert.Equal(GraficoViewModelFactory.MaximoFatias, card.Series.Length);
        Assert.Equal(["C11", "C10", "C9", "C8", "C7", "C6", "C5", "Demais (4)"], card.Legenda.Select(l => l.Nome));
        Assert.Equal("R$ 100,00", card.Legenda[^1].Valor); // 10 + 20 + 30 + 40
        Assert.Equal("R$ 660,00", card.ValorCentro);        // o total não muda

        // Até o limite, a ordem original fica.
        var poucas = GraficoViewModelFactory.Rosca(TipoGrafico.DespesasPorCategoria, TamanhoGrafico.Metade, fatias.Take(3).ToList());
        Assert.Equal(["C1", "C2", "C3"], poucas.Legenda.Select(l => l.Nome));
    }

    [Fact]
    public void Percentuais_da_legenda_somam_100_e_fatia_minuscula_aparece_como_menor_que_1()
    {
        // Três partes iguais: 33,33...% cada; arredondar cada uma daria 99%. Maiores restos: um ponto a mais para a primeira.
        var iguais = GraficoViewModelFactory.Rosca(TipoGrafico.DespesasPorCategoria, TamanhoGrafico.Metade,
            [new Fatia("A", 1m, "#111111"), new Fatia("B", 1m, "#222222"), new Fatia("C", 1m, "#333333")]);
        Assert.Equal(["34%", "33%", "33%"], iguais.Legenda.Select(l => l.Percentual));

        // 0,2% não vira "0%" (a fatia existe); o restante fecha 100.
        var pequena = GraficoViewModelFactory.Rosca(TipoGrafico.DespesasPorCategoria, TamanhoGrafico.Metade,
            [new Fatia("Aluguel", 998m, "#111111"), new Fatia("Café", 2m, "#222222")]);
        Assert.Equal(["100%", "<1%"], pequena.Legenda.Select(l => l.Percentual));

        // Arredondamentos que somariam 101 (16,6 + 16,6 + 66,8 → 17 + 17 + 67) também fecham 100.
        Assert.Equal(["17%", "16%", "67%"], GraficoViewModelFactory.Percentuais([166m, 166m, 668m]));
        Assert.All(new[] { new[] { 1m, 1m, 1m, 1m, 1m, 1m, 1m }, [5m, 7m, 13m, 29m, 46m], [1m, 333m, 333m, 333m] }, valores =>
            Assert.Equal(100, GraficoViewModelFactory.Percentuais(valores).Sum(p => p == "<1%" ? 0 : int.Parse(p.TrimEnd('%')))));
    }
}
