using Financas.Application.Painel;
using Financas.Application.Tests.Infra;
using Financas.Domain;
using Financas.Domain.Entidades;

namespace Financas.Application.Tests;

public class PainelServiceTests : IAsyncLifetime
{
    private BancoTeste _banco = null!;
    private PainelService _svc = null!;

    public async Task InitializeAsync()
    {
        _banco = await BancoTeste.CriarAsync();
        _svc = new PainelService(_banco.Fabrica);
    }

    public async Task DisposeAsync() => await _banco.DisposeAsync();

    [Fact]
    public async Task SalvarPainel_RenumeraOrdem()
    {
        await _svc.SalvarAsync(
        [
            new PainelGrafico { TipoGrafico = TipoGrafico.MaioresDespesas, Visivel = true, Tamanho = TamanhoGrafico.Inteiro, Ordem = 40 },
            new PainelGrafico { TipoGrafico = TipoGrafico.EvolucaoSaldo, Visivel = false, Tamanho = TamanhoGrafico.Metade, Ordem = 3 },
        ]);
        var itens = await _svc.ObterAsync();
        Assert.Equal(2, itens.Count);
        Assert.Equal([1, 2], itens.Select(i => i.Ordem));
        Assert.Equal([TipoGrafico.MaioresDespesas, TipoGrafico.EvolucaoSaldo], itens.Select(i => i.TipoGrafico));
        Assert.True(itens[0].Visivel);
        Assert.Equal(TamanhoGrafico.Inteiro, itens[0].Tamanho);
        Assert.False(itens[1].Visivel);
    }

    [Fact]
    public async Task RestaurarPadrao_VoltaAosSeteItensPadrao()
    {
        await _svc.SalvarAsync([new PainelGrafico { TipoGrafico = TipoGrafico.FixosXVariaveis }]);
        await _svc.RestaurarPadraoAsync();
        var itens = await _svc.ObterAsync();
        var padrao = PainelPadrao.Criar();
        Assert.Equal(7, itens.Count);
        Assert.Equal(padrao.Select(p => (p.TipoGrafico, p.Ordem, p.Visivel, p.Tamanho)),
                     itens.Select(p => (p.TipoGrafico, p.Ordem, p.Visivel, p.Tamanho)));
    }
}
