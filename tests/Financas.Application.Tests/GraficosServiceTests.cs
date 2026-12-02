using Financas.Application.Lancamentos;
using Financas.Application.Painel;
using Financas.Domain;

namespace Financas.Application.Tests;

public class GraficosServiceTests : PainelTestesBase
{
    [Fact]
    public async Task PorCategoria_Despesa_OrdenadoDesc()
    {
        var f = await Graficos.PorCategoriaAsync(2026, 12, TipoLancamento.Despesa);
        Assert.Equal([1800m, 432.90m, 300m], f.Select(x => x.Valor));
        Assert.Equal(Despesas[0].Nome, f[0].Rotulo);
        Assert.Equal(Despesas[0].Cor, f[0].Cor);
    }

    [Fact]
    public async Task RecebidoXGasto_RetornaSeisMesesTerminandoNoSelecionado()
    {
        var s = await Graficos.RecebidoXGastoAsync(2026, 12);
        Assert.Equal(6, s.Count);
        Assert.Equal(new DateOnly(2026, 7, 1), s[0].Mes);
        Assert.Equal(new DateOnly(2026, 12, 1), s[^1].Mes);
        Assert.Equal(new SerieMensal(new(2026, 12, 1), 6000m, 2232.90m), s[^1]);
        Assert.All(s.Take(5), x => Assert.Equal(new SerieMensal(x.Mes, 0m, 0m), x));
    }

    [Fact]
    public async Task EvolucaoSaldo_PagoEmOutroMes_ContaNoVencimento()
    {
        await Criar(TipoLancamento.Despesa, "Extra", 80m, Despesas[0], new(2026, 12, 12), (new(2027, 1, 2), 80m));
        var p = await Graficos.EvolucaoSaldoAsync(2026, 12);
        Assert.Equal(31, p.Count);
        Assert.Equal(11, p[10].Dia);
        Assert.Equal(6000m - 1800m - 432.90m, p[10].Realizado);
        Assert.Equal(6000m - 1800m - 432.90m - 80m, p[11].Realizado);
        Assert.Equal(3767.10m - 80m, p[30].Realizado);
        Assert.Equal(3967.10m - 80m, p[30].Previsto);
    }

    [Fact]
    public async Task PrevistoXRealizado_IgualAoResumo()
    {
        var (rec, desp) = await Graficos.PrevistoXRealizadoAsync(2026, 12);
        Assert.Equal(new Totais(6000m, 6500m), rec);
        Assert.Equal(new Totais(2232.90m, 2532.90m), desp);
    }

    [Fact]
    public async Task FixosXVariaveis_DuasFatias()
    {
        await Criar(TipoLancamento.Despesa, "Academia", 300m, Despesas[3], new(2026, 12, 22), rep: TipoRepeticao.FixoMensal);
        var f = await Graficos.FixosXVariaveisAsync(2026, 12);
        Assert.Equal(["Fixos", "Variáveis"], f.Select(x => x.Rotulo));
        Assert.Equal(300m, f[0].Valor);
        Assert.Equal(2532.90m, f[1].Valor);
    }

    [Fact]
    public async Task FixosXVariaveis_SemFixos_MantemDuasFatias()
    {
        var f = await Graficos.FixosXVariaveisAsync(2026, 12);
        Assert.Equal([0m, 2532.90m], f.Select(x => x.Valor));
    }

    [Fact]
    public async Task MaioresDespesas_Top5()
    {
        await Criar(TipoLancamento.Despesa, "Viagem", 900m, Despesas[4], new(2026, 12, 28));
        var f = await Graficos.MaioresDespesasAsync(2026, 12);
        Assert.Equal(["Aluguel", "Viagem", "Mercado", "Luz", "Internet"], f.Select(x => x.Rotulo));
        Assert.Equal(432.90m, f[2].Valor);
        Assert.Equal(Despesas[0].Cor, f[0].Cor);
    }

    [Fact]
    public async Task RecebimentosXDespesas_TotaisRealizadosDoMes_IguaisAoResumoEAoRecebidoXGasto()
    {
        var f = await Graficos.RecebimentosXDespesasAsync(2026, 12);
        Assert.Equal(["Recebimentos", "Despesas"], f.Select(x => x.Rotulo));
        // Só pagos, pelo valor pago (Mercado 400 pago por 432,90); pendentes (Freela, Luz, Internet) ficam de fora.
        Assert.Equal([6000m, 2232.90m], f.Select(x => x.Valor));
        Assert.Equal(["#2E9E5B", "#D13438"], f.Select(x => x.Cor));
        // O lado de cada fatia no saldo vem tipado (o gráfico não depende do texto do rótulo).
        Assert.Equal([TipoLancamento.Recebimento, TipoLancamento.Despesa], f.Select(x => x.Tipo));

        var resumo = await Resumo.DoMesAsync(2026, 12);
        Assert.Equal([resumo.Recebimentos.Realizado, resumo.Despesas.Realizado], f.Select(x => x.Valor));
        var ultimo = (await Graficos.RecebidoXGastoAsync(2026, 12))[^1];
        Assert.Equal([ultimo.Recebido, ultimo.Gasto], f.Select(x => x.Valor));
    }

    [Fact]
    public async Task RecebimentosXDespesas_SoPendentes_RetornaVazio()
    {
        // Novembro só tem a "Parcela" pendente: nada realizado.
        Assert.Empty(await Graficos.RecebimentosXDespesasAsync(2026, 11));
    }

    [Fact]
    public async Task MesSemDados_RetornaVazio()
    {
        Assert.Empty(await Graficos.RecebimentosXDespesasAsync(2030, 1));
        Assert.Empty(await Graficos.PorCategoriaAsync(2030, 1, TipoLancamento.Despesa));
        Assert.Empty(await Graficos.MaioresDespesasAsync(2030, 1));
        Assert.Empty(await Graficos.FixosXVariaveisAsync(2030, 1));
    }
}
