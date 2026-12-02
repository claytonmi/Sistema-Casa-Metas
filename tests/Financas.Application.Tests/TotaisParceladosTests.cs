using Financas.Application.Lancamentos;
using Financas.Application.Tests.Infra;
using Financas.Domain;
using Financas.Domain.Entidades;

namespace Financas.Application.Tests;

/// <summary>Coluna "Valor total" da tela Lançamentos: soma das parcelas da compra parcelada.</summary>
public class TotaisParceladosTests : IAsyncLifetime
{
    private static readonly DateOnly Hoje = new(2026, 12, 1);
    private BancoTeste _banco = null!;
    private LancamentoService _svc = null!;
    private EdicaoService _edicao = null!;
    private Guid _cat;

    public async Task InitializeAsync()
    {
        _banco = await BancoTeste.CriarAsync();
        _svc = new LancamentoService(_banco.Fabrica, new RelogioFalso(Hoje), UsuarioAtualTeste.Criar(_banco.Fabrica));
        _edicao = new EdicaoService(_banco.Fabrica);
        await using var uow = await _banco.Fabrica.CriarAsync();
        _cat = (await uow.Categorias.TodasAsync()).First(c => c.Tipo == TipoLancamento.Despesa).Id;
    }

    public async Task DisposeAsync() => await _banco.DisposeAsync();

    private async Task<List<Lancamento>> ParceladoAsync(decimal total, int parcelas, int atual = 1)
    {
        var id = await _svc.CriarAsync(new NovoLancamento(TipoLancamento.Despesa, "Geladeira", total, _cat,
            new DateOnly(2026, 12, 5), TipoRepeticao.Parcelado, TotalParcelas: parcelas, ParcelaAtual: atual));
        return await DaCompraAsync((await _svc.ObterAsync(id))!.RecorrenciaId!.Value);
    }

    private async Task<List<Lancamento>> DaCompraAsync(Guid recId)
    {
        await using var uow = await _banco.Fabrica.CriarAsync();
        return await uow.Lancamentos.DaRecorrenciaAsync(recId);
    }

    [Fact]
    public async Task Parcelado_TotalEhASomaDasParcelas_ComODiferencaDeArredondamento()
    {
        var parcelas = await ParceladoAsync(100m, 3);
        var totais = await _svc.TotaisParceladosAsync(parcelas);
        Assert.Equal(100m, Assert.Single(totais).Value);
    }

    [Fact]
    public async Task ParcelaPagaComOutroValor_EntraComOValorPago()
    {
        var parcelas = await ParceladoAsync(100m, 3);
        await _svc.DarBaixaAsync(parcelas[0].Id, Hoje, 40m);
        var totais = await _svc.TotaisParceladosAsync(await DaCompraAsync(parcelas[0].RecorrenciaId!.Value));
        Assert.Equal(40m + 33.33m + 33.33m, totais[parcelas[0].RecorrenciaId!.Value]);
    }

    [Fact]
    public async Task CompraLancadaAPartirDaParcela8_ParcelasNaoGeradasValemOValorBase()
    {
        var parcelas = await ParceladoAsync(1000m, 10, atual: 8);
        Assert.Equal(3, parcelas.Count);
        var totais = await _svc.TotaisParceladosAsync(parcelas);
        Assert.Equal(1000m, totais[parcelas[0].RecorrenciaId!.Value]);
    }

    /// <summary>Limitação aceita (ver TotalDaCompra): a sobra do arredondamento era da 1ª parcela, que não existe.</summary>
    [Fact]
    public async Task CompraLancadaAPartirDaParcela2_DivisaoQuebrada_PerdeASobraDoArredondamento()
    {
        var parcelas = await ParceladoAsync(100m, 3, atual: 2);
        Assert.Equal(new[] { 33.33m, 33.33m }, parcelas.Select(p => p.Valor));
        var totais = await _svc.TotaisParceladosAsync(parcelas);
        Assert.Equal(99.99m, totais[parcelas[0].RecorrenciaId!.Value]);
    }

    [Fact]
    public async Task ParcelaExcluidaPeloUsuario_NaoEntra()
    {
        var parcelas = await ParceladoAsync(300m, 3);
        await _edicao.ExcluirAsync(parcelas[2].Id, EscopoAlteracao.SoEste);
        var totais = await _svc.TotaisParceladosAsync(parcelas.Take(2));
        Assert.Equal(200m, totais[parcelas[0].RecorrenciaId!.Value]);
    }

    [Fact]
    public async Task EditarEsteEProximos_DivideARegra_TotalEhODaCompraInteiraNasDuasRegras()
    {
        var parcelas = await ParceladoAsync(300m, 3);
        var antiga = parcelas[0].RecorrenciaId!.Value;
        await _edicao.EditarAsync(parcelas[1].Id,
            new AlteracaoLancamento("Geladeira", 150m, _cat, parcelas[1].DataVencimento, null), EscopoAlteracao.EsteEProximos);

        await using var uow = await _banco.Fabrica.CriarAsync();
        var doMes = await uow.Lancamentos.DoPeriodoAsync(new DateOnly(2026, 12, 1), new DateOnly(2027, 2, 28));
        var nova = doMes.Select(l => l.RecorrenciaId!.Value).Distinct().Single(r => r != antiga);

        var totais = await _svc.TotaisParceladosAsync(doMes);
        Assert.Equal(100m + 150m + 150m, totais[antiga]);
        Assert.Equal(100m + 150m + 150m, totais[nova]);
    }

    [Fact]
    public async Task UnicoEFixoMensal_NaoTemTotal()
    {
        await _svc.CriarAsync(new NovoLancamento(TipoLancamento.Despesa, "Mercado", 50m, _cat, Hoje, TipoRepeticao.Unico));
        await _svc.CriarAsync(new NovoLancamento(TipoLancamento.Despesa, "Aluguel", 900m, _cat, Hoje, TipoRepeticao.FixoMensal));
        var doMes = await _svc.DoMesAsync(2026, 12);
        Assert.Equal(2, doMes.Count);
        Assert.Empty(await _svc.TotaisParceladosAsync(doMes));
    }

    [Fact]
    public async Task VariasCompras_CadaUmaComOSeuTotal()
    {
        var a = await ParceladoAsync(100m, 2);
        var b = await ParceladoAsync(90m, 3);
        var totais = await _svc.TotaisParceladosAsync(a.Concat(b));
        Assert.Equal(2, totais.Count);
        Assert.Equal(100m, totais[a[0].RecorrenciaId!.Value]);
        Assert.Equal(90m, totais[b[0].RecorrenciaId!.Value]);
    }
}
