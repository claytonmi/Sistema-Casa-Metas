using Financas.Application.Painel;
using Financas.Application.Sincronizacao.Celular;
using Financas.Domain;
using Financas.Domain.Entidades;

namespace Financas.Application.Tests;

/// <summary>Regras da tela Início do celular: cards, alertas, estado vazio e painel personalizado no aparelho.</summary>
public class InicioCelularTests
{
    private static ResumoMes Resumo(decimal recReal, decimal recPrev, decimal despReal, decimal despPrev) =>
        new(new Totais(recReal, recPrev), new Totais(despReal, despPrev),
            new Totais(recReal - despReal, recPrev - despPrev), []);

    [Fact]
    public void Cards_trazem_recebido_gasto_e_saldo_realizado_e_previsto()
    {
        var cards = InicioCelular.Cards(Resumo(5200m, 6000m, 3110m, 4000.5m));

        Assert.Equal(["Recebido", "Gasto", "Saldo"], cards.Select(c => c.Titulo));
        Assert.Equal("R$ 5.200,00", cards[0].RealizadoTexto);
        Assert.Equal("Previsto R$ 6.000,00", cards[0].PrevistoTexto);
        Assert.Equal("R$ 3.110,00", cards[1].RealizadoTexto);
        Assert.Equal("Previsto R$ 4.000,50", cards[1].PrevistoTexto);
        Assert.Equal("R$ 2.090,00", cards[2].RealizadoTexto);
        Assert.Equal("Previsto R$ 1.999,50", cards[2].PrevistoTexto);
        Assert.False(cards[2].Negativo);
    }

    [Fact]
    public void Saldo_negativo_tem_sinal_de_menos()
    {
        var saldo = InicioCelular.Cards(Resumo(100m, 100m, 250m, 300m))[2];

        Assert.True(saldo.Negativo);
        Assert.Equal("− R$ 150,00", saldo.RealizadoTexto);
        Assert.Equal("Previsto − R$ 200,00", saldo.PrevistoTexto);
    }

    [Theory]
    [InlineData(0, 0, null)]
    [InlineData(1, 0, "1 vencida")]
    [InlineData(2, 0, "2 vencidas")]
    [InlineData(0, 1, "1 a vencer")]
    [InlineData(0, 3, "3 a vencer")]
    [InlineData(2, 3, "2 vencidas · 3 a vencer")]
    [InlineData(1, 1, "1 vencida · 1 a vencer")]
    public void Texto_dos_alertas_no_singular_e_plural(int vencidas, int aVencer, string? esperado) =>
        Assert.Equal(esperado, InicioCelular.TextoAlertas(new Alertas(vencidas, 10m * vencidas, aVencer, 5m * aVencer)));

    [Fact]
    public void Partes_dos_alertas_somem_quando_zero()
    {
        Assert.Null(InicioCelular.TextoVencidas(0));
        Assert.Null(InicioCelular.TextoAVencer(0));
        Assert.Equal("12 vencidas", InicioCelular.TextoVencidas(12));
    }

    [Fact]
    public void Estado_vazio_quando_o_mes_nao_tem_valores()
    {
        Assert.True(InicioCelular.SemValores(Resumo(0, 0, 0, 0)));
        Assert.False(InicioCelular.SemValores(Resumo(0, 0, 0, 10m)));   // só pendente já conta
        Assert.False(InicioCelular.SemValores(Resumo(10m, 10m, 0, 0)));

        Assert.Equal(EstadoGraficos.SemValores, InicioCelular.Estado(Resumo(0, 0, 0, 0), 2));
        Assert.Equal(EstadoGraficos.Graficos, InicioCelular.Estado(Resumo(0, 0, 5m, 5m), 2));
        Assert.Equal(EstadoGraficos.NenhumVisivel, InicioCelular.Estado(Resumo(0, 0, 5m, 5m), 0));
        Assert.Null(InicioCelular.TextoEstado(EstadoGraficos.Graficos));
        Assert.Equal(InicioCelular.TextoSemValores, InicioCelular.TextoEstado(EstadoGraficos.SemValores));
    }

    [Fact]
    public void Mesclar_segue_a_ordem_salva_e_mantem_visibilidade()
    {
        var salvos = PainelPadrao.Criar().Select(p => new PainelGrafico
        {
            TipoGrafico = p.TipoGrafico, Visivel = p.Visivel, Tamanho = p.Tamanho, Ordem = 100 - p.Ordem, // ordem invertida
        }).ToList();

        var itens = InicioCelular.Mesclar(salvos);

        Assert.Equal(PainelPadrao.Criar().Select(p => p.TipoGrafico).Reverse(), itens.Select(i => i.Tipo));
        Assert.Equal(PainelPadrao.Criar().Select(p => p.Visivel).Reverse(), itens.Select(i => i.Visivel));
    }

    [Fact]
    public void Mesclar_poe_graficos_que_faltam_no_fim_visiveis_e_ignora_desconhecidos_e_repetidos()
    {
        var salvos = new List<PainelGrafico>
        {
            new() { TipoGrafico = TipoGrafico.RecebidoXGasto, Visivel = false, Ordem = 1 },
            new() { TipoGrafico = (TipoGrafico)99, Visivel = true, Ordem = 2 },          // de uma versão que este app não conhece
            new() { TipoGrafico = TipoGrafico.DespesasPorCategoria, Visivel = true, Tamanho = TamanhoGrafico.Inteiro, Ordem = 3 },
            new() { TipoGrafico = TipoGrafico.RecebidoXGasto, Visivel = true, Ordem = 4 }, // repetido
        };

        var itens = InicioCelular.Mesclar(salvos);

        Assert.Equal(Enum.GetValues<TipoGrafico>().Length, itens.Count);
        Assert.Equal(new ItemPainelCelular(TipoGrafico.RecebidoXGasto, false, TamanhoGrafico.Metade), itens[0]);
        Assert.Equal(new ItemPainelCelular(TipoGrafico.DespesasPorCategoria, true, TamanhoGrafico.Inteiro), itens[1]);
        Assert.All(itens.Skip(2), i => Assert.True(i.Visivel));
        Assert.DoesNotContain(itens, i => i.Tipo == (TipoGrafico)99);
        Assert.Equal(itens.Count, itens.Select(i => i.Tipo).Distinct().Count());
    }

    [Fact]
    public void Mesclar_sem_nada_salvo_mostra_o_catalogo_todo()
    {
        var itens = InicioCelular.Mesclar([]);

        Assert.Equal(Enum.GetValues<TipoGrafico>(), itens.Select(i => i.Tipo));
        Assert.All(itens, i => Assert.True(i.Visivel));
    }

    [Fact]
    public void ParaSalvar_numera_pela_posicao_e_mantem_o_tamanho()
    {
        var linhas = InicioCelular.ParaSalvar(
        [
            new(TipoGrafico.MaioresDespesas, true, TamanhoGrafico.Inteiro),
            new(TipoGrafico.DespesasPorCategoria, false, TamanhoGrafico.Metade),
        ]);

        Assert.Equal([1, 2], linhas.Select(l => l.Ordem));
        Assert.Equal(TipoGrafico.MaioresDespesas, linhas[0].TipoGrafico);
        Assert.Equal(TamanhoGrafico.Inteiro, linhas[0].Tamanho);
        Assert.False(linhas[1].Visivel);
    }

    [Theory]
    [InlineData(0, 1, 3, true)]
    [InlineData(2, 1, 3, true)]
    [InlineData(0, -1, 3, false)]
    [InlineData(2, 3, 3, false)]
    [InlineData(1, 1, 3, false)]
    public void PodeMover_respeita_os_limites(int de, int para, int total, bool esperado) =>
        Assert.Equal(esperado, InicioCelular.PodeMover(de, para, total));
}
