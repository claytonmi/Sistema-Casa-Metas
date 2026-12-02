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
    public async Task RestaurarPadrao_VoltaAosItensPadrao()
    {
        await _svc.SalvarAsync([new PainelGrafico { TipoGrafico = TipoGrafico.FixosXVariaveis }]);
        await _svc.RestaurarPadraoAsync();
        var itens = await _svc.ObterAsync();
        var padrao = PainelPadrao.Criar();
        Assert.Equal(8, itens.Count);
        Assert.Equal(padrao.Select(p => (p.TipoGrafico, p.Ordem, p.Visivel, p.Tamanho)),
                     itens.Select(p => (p.TipoGrafico, p.Ordem, p.Visivel, p.Tamanho)));
    }

    [Fact]
    public void Padrao_cobre_o_catalogo_e_mostra_Recebimentos_x_Despesas_no_fim()
    {
        var padrao = PainelPadrao.Criar();
        Assert.Equal(Enum.GetValues<TipoGrafico>().OrderBy(t => t), padrao.Select(p => p.TipoGrafico).OrderBy(t => t));
        Assert.Equal(Enumerable.Range(1, padrao.Count), padrao.Select(p => p.Ordem));
        var novo = padrao[^1];
        Assert.Equal((TipoGrafico.RecebimentosXDespesas, true, TamanhoGrafico.Metade), (novo.TipoGrafico, novo.Visivel, novo.Tamanho));
    }

    [Fact]
    public void Enum_mantem_os_valores_antigos_e_o_novo_tipo_vem_no_fim()
    {
        Assert.Equal(7, (int)TipoGrafico.MaioresDespesas);
        Assert.Equal(8, (int)TipoGrafico.RecebimentosXDespesas);
        Assert.Equal(TipoGrafico.RecebimentosXDespesas, Enum.GetValues<TipoGrafico>().Max());
    }

    [Fact]
    public async Task Painel_salvo_por_versao_antiga_ganha_o_grafico_novo_no_fim_visivel()
    {
        // Painel gravado antes do gráfico novo existir: os 7 tipos antigos, com escolhas do usuário.
        var antigos = PainelPadrao.Criar().Where(p => p.TipoGrafico != TipoGrafico.RecebimentosXDespesas)
            .Select(p => new PainelGrafico { TipoGrafico = p.TipoGrafico, Visivel = !p.Visivel, Tamanho = TamanhoGrafico.Inteiro })
            .ToList();
        await _svc.SalvarAsync(antigos);

        var mesclado = PainelPadrao.Mesclar(await _svc.ObterAsync());

        Assert.Equal(8, mesclado.Count);
        Assert.Equal(antigos.Select(p => (p.TipoGrafico, p.Visivel, p.Tamanho)),
                     mesclado.Take(7).Select(p => (p.TipoGrafico, p.Visivel, p.Tamanho)));
        Assert.Equal((TipoGrafico.RecebimentosXDespesas, true, TamanhoGrafico.Metade),
                     (mesclado[7].TipoGrafico, mesclado[7].Visivel, mesclado[7].Tamanho));
        Assert.Equal(Enumerable.Range(1, 8), mesclado.Select(p => p.Ordem));
    }

    [Fact]
    public void Mesclar_ignora_desconhecidos_e_repetidos()
    {
        var mesclado = PainelPadrao.Mesclar(
        [
            new PainelGrafico { TipoGrafico = TipoGrafico.RecebimentosXDespesas, Visivel = false, Ordem = 1 },
            new PainelGrafico { TipoGrafico = (TipoGrafico)99, Visivel = true, Ordem = 2 },
            new PainelGrafico { TipoGrafico = TipoGrafico.RecebimentosXDespesas, Visivel = true, Ordem = 3 },
        ]);
        Assert.Equal(TipoGrafico.RecebimentosXDespesas, mesclado[0].TipoGrafico);
        Assert.False(mesclado[0].Visivel); // a escolha salva vale; o repetido é ignorado
        Assert.DoesNotContain(mesclado, p => p.TipoGrafico == (TipoGrafico)99);
        Assert.Equal(Enum.GetValues<TipoGrafico>().Length, mesclado.Count);
    }
}
