using Financas.Application.Painel;

namespace Financas.Application.Tests;

public class ResumoServiceTests : PainelTestesBase
{
    [Fact]
    public async Task DoMes_CalculaRealizadoEPrevisto()
    {
        var r = await Resumo.DoMesAsync(2026, 12);
        Assert.Equal(new Totais(6000m, 6500m), r.Recebimentos);
        Assert.Equal(new Totais(2232.90m, 2532.90m), r.Despesas);
        Assert.Equal(new Totais(3767.10m, 3967.10m), r.Saldo);
        Assert.Equal(5, r.Ultimos.Count);
        Assert.True(r.Ultimos.Zip(r.Ultimos.Skip(1)).All(p => p.First.Id > p.Second.Id));
    }

    [Fact]
    public async Task Alertas_ContaVencidasDeQualquerMesEAVencerEm7Dias()
    {
        var a = await Resumo.AlertasAsync();
        Assert.Equal(new Alertas(2, 250m, 1, 100m), a);
    }
}
