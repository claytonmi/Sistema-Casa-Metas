using Financas.Application.Lancamentos;
using Financas.Application.Tests.Infra;
using Financas.Domain;

namespace Financas.Application.Tests;

public class LancamentoServiceTests : IAsyncLifetime
{
    private BancoTeste _banco = null!;
    private LancamentoService _svc = null!;
    private Guid _catDespesa, _catRecebimento;
    private static readonly DateOnly Hoje = new(2026, 12, 1);

    public async Task InitializeAsync()
    {
        _banco = await BancoTeste.CriarAsync();
        _svc = new LancamentoService(_banco.Fabrica, new RelogioFalso(Hoje), UsuarioAtualTeste.Criar(_banco.Fabrica));
        await using var uow = await _banco.Fabrica.CriarAsync();
        var cats = await uow.Categorias.TodasAsync();
        _catDespesa = cats.First(c => c.Tipo == TipoLancamento.Despesa).Id;
        _catRecebimento = cats.First(c => c.Tipo == TipoLancamento.Recebimento).Id;
    }

    public async Task DisposeAsync() => await _banco.DisposeAsync();

    private NovoLancamento Despesa(TipoRepeticao rep, bool jaPago = false, int? total = null, int atual = 1)
        => new(TipoLancamento.Despesa, "Aluguel", 100m, _catDespesa, new DateOnly(2026, 12, 5), rep,
            TotalParcelas: total, ParcelaAtual: atual, JaPago: jaPago);

    [Fact]
    public async Task CriarUnico_JaPago_GravaPago()
    {
        var id = await _svc.CriarAsync(Despesa(TipoRepeticao.Unico, jaPago: true));
        var l = (await _svc.ObterAsync(id))!;
        Assert.Equal(StatusLancamento.Pago, l.Status);
        Assert.Equal(l.DataVencimento, l.DataPagamento);
        Assert.Equal(l.Valor, l.ValorPago);
    }

    [Fact]
    public async Task CriarFixoMensal_Gera12PendentesComRecorrencia()
    {
        var id = await _svc.CriarAsync(Despesa(TipoRepeticao.FixoMensal));
        await using var uow = await _banco.Fabrica.CriarAsync();
        var primeiro = (await uow.Lancamentos.ObterAsync(id))!;
        var itens = await uow.Lancamentos.DaRecorrenciaAsync(primeiro.RecorrenciaId!.Value);
        Assert.Equal(12, itens.Count);
        Assert.All(itens, i => Assert.Equal(StatusLancamento.Pendente, i.Status));
        var rec = (await uow.Recorrencias.ObterAsync(primeiro.RecorrenciaId!.Value))!;
        Assert.Equal(2027, rec.GeradoAte!.Value.Year);
        Assert.Equal(11, rec.GeradoAte!.Value.Month);
        Assert.Equal(itens.Min(i => i.DataVencimento), primeiro.DataVencimento);
    }

    [Fact]
    public async Task CriarFixoMensal_JaPago_SoPrimeiraPaga()
    {
        var id = await _svc.CriarAsync(Despesa(TipoRepeticao.FixoMensal, jaPago: true));
        await using var uow = await _banco.Fabrica.CriarAsync();
        var primeiro = (await uow.Lancamentos.ObterAsync(id))!;
        var itens = await uow.Lancamentos.DaRecorrenciaAsync(primeiro.RecorrenciaId!.Value);
        Assert.Equal(1, itens.Count(i => i.Status == StatusLancamento.Pago));
        Assert.Equal(11, itens.Count(i => i.Status == StatusLancamento.Pendente));
        Assert.Equal(StatusLancamento.Pago, primeiro.Status);
    }

    [Fact]
    public async Task CriarFixoMensal_JaPago_VencimentoPassado_NaoMarcaOcorrenciaFutura()
    {
        var id = await _svc.CriarAsync(new NovoLancamento(
            TipoLancamento.Despesa, "Internet", 100m, _catDespesa, new DateOnly(2026, 11, 25),
            TipoRepeticao.FixoMensal, JaPago: true));
        await using var uow = await _banco.Fabrica.CriarAsync();
        var primeiro = (await uow.Lancamentos.ObterAsync(id))!;
        var itens = await uow.Lancamentos.DaRecorrenciaAsync(primeiro.RecorrenciaId!.Value);
        Assert.Equal(new DateOnly(2026, 12, 25), primeiro.DataVencimento);
        Assert.Equal(StatusLancamento.Pendente, primeiro.Status);
        Assert.All(itens, i => Assert.Equal(StatusLancamento.Pendente, i.Status));
    }

    [Fact]
    public async Task CriarParcelado_ValorDaParcelaMenorQueUmCentavo_Falha()
    {
        var ex = await Assert.ThrowsAsync<RegraNegocioException>(
            () => _svc.CriarAsync(Despesa(TipoRepeticao.Parcelado, total: 10) with { Valor = 0.05m }));
        Assert.Equal("O valor de cada parcela deve ser de pelo menos R$ 0,01.", ex.Message);
    }

    [Fact]
    public async Task CriarParcelado_ParcelaAtualMaiorQueTotal_Falha()
        => await Assert.ThrowsAsync<RegraNegocioException>(
            () => _svc.CriarAsync(Despesa(TipoRepeticao.Parcelado, total: 10, atual: 11)));

    [Theory]
    [InlineData(1)]
    [InlineData(361)]
    public async Task CriarParcelado_TotalForaDoLimite_Falha(int total)
        => await Assert.ThrowsAsync<RegraNegocioException>(
            () => _svc.CriarAsync(Despesa(TipoRepeticao.Parcelado, total: total)));

    [Fact]
    public async Task CriarParcelado_GeraParcelasRestantes()
    {
        var id = await _svc.CriarAsync(Despesa(TipoRepeticao.Parcelado, total: 10, atual: 8));
        await using var uow = await _banco.Fabrica.CriarAsync();
        var primeiro = (await uow.Lancamentos.ObterAsync(id))!;
        Assert.Equal(8, primeiro.NumeroParcela);
        Assert.Equal(3, (await uow.Lancamentos.DaRecorrenciaAsync(primeiro.RecorrenciaId!.Value)).Count);
    }

    [Fact]
    public async Task CriarParcelado_RecorrenciaValorEhValorDaParcela()
    {
        var id = await _svc.CriarAsync(Despesa(TipoRepeticao.Parcelado, total: 3) with { Valor = 100m });
        await using var uow = await _banco.Fabrica.CriarAsync();
        var recId = (await uow.Lancamentos.ObterAsync(id))!.RecorrenciaId!.Value;
        Assert.Equal(33.33m, (await uow.Recorrencias.ObterAsync(recId))!.Valor);
        Assert.Equal(new[] { 33.34m, 33.33m, 33.33m },
            (await uow.Lancamentos.DaRecorrenciaAsync(recId)).Select(l => l.Valor));
    }

    [Fact]
    public async Task Criar_CategoriaDeOutroTipo_Falha()
        => await Assert.ThrowsAsync<RegraNegocioException>(() => _svc.CriarAsync(
            new NovoLancamento(TipoLancamento.Despesa, "X", 10m, _catRecebimento, Hoje, TipoRepeticao.Unico)));

    [Fact]
    public async Task DarBaixa_GravaDataEValor_ComValorDiferente()
    {
        var id = await _svc.CriarAsync(Despesa(TipoRepeticao.Unico));
        await _svc.DarBaixaAsync(id, new DateOnly(2026, 12, 6), 105.30m);
        var l = (await _svc.ObterAsync(id))!;
        Assert.Equal(StatusLancamento.Pago, l.Status);
        Assert.Equal(new DateOnly(2026, 12, 6), l.DataPagamento);
        Assert.Equal(105.30m, l.ValorPago);
        Assert.Equal(100m, l.Valor);
    }

    [Fact]
    public async Task DarBaixa_JaPago_Falha()
    {
        var id = await _svc.CriarAsync(Despesa(TipoRepeticao.Unico, jaPago: true));
        await Assert.ThrowsAsync<RegraNegocioException>(() => _svc.DarBaixaAsync(id, Hoje, 100m));
    }

    [Fact]
    public async Task Estornar_VoltaParaPendente()
    {
        var id = await _svc.CriarAsync(Despesa(TipoRepeticao.Unico, jaPago: true));
        await _svc.EstornarAsync(id);
        var l = (await _svc.ObterAsync(id))!;
        Assert.Equal(StatusLancamento.Pendente, l.Status);
        Assert.Null(l.DataPagamento);
        Assert.Null(l.ValorPago);
        await Assert.ThrowsAsync<RegraNegocioException>(() => _svc.EstornarAsync(id));
    }

    [Fact]
    public async Task CriarFixoMensal_DataFimAnteriorAoVencimento_FalhaSemGravarNada()
    {
        var n = Despesa(TipoRepeticao.FixoMensal) with { DataFim = new DateOnly(2026, 12, 1) };
        var ex = await Assert.ThrowsAsync<RegraNegocioException>(() => _svc.CriarAsync(n));
        Assert.Equal("A data final deve ser igual ou posterior ao vencimento.", ex.Message);
        await using var uow = await _banco.Fabrica.CriarAsync();
        Assert.Empty(await uow.Lancamentos.DoPeriodoAsync(new DateOnly(2000, 1, 1), new DateOnly(2100, 1, 1)));
        Assert.Empty(await uow.Recorrencias.AtivasEmAsync(new DateOnly(2000, 1, 1)));
    }

    [Fact]
    public async Task CriarFixoMensal_SemOcorrencias_DesfazRecorrencia()
    {
        // vencimento no passado e DataFim antes da janela gerada: a geração começa em "hoje" e fica vazia
        var n = Despesa(TipoRepeticao.FixoMensal) with
        {
            DataVencimento = new DateOnly(2026, 10, 5),
            DataFim = new DateOnly(2026, 10, 20)
        };
        await Assert.ThrowsAsync<RegraNegocioException>(() => _svc.CriarAsync(n));
        await using var uow = await _banco.Fabrica.CriarAsync();
        Assert.Empty(await uow.Lancamentos.DoPeriodoAsync(new DateOnly(2000, 1, 1), new DateOnly(2100, 1, 1)));
        Assert.Empty(await uow.Recorrencias.AtivasEmAsync(new DateOnly(2000, 1, 1)));
    }

    [Fact]
    public async Task Criar_ValorQueArredondaParaZero_Falha()
        => await Assert.ThrowsAsync<RegraNegocioException>(
            () => _svc.CriarAsync(Despesa(TipoRepeticao.Unico) with { Valor = 0.004m }));

    [Fact]
    public async Task DoMes_RetornaSoDoMes()
    {
        await _svc.CriarAsync(Despesa(TipoRepeticao.Unico));
        Assert.Single(await _svc.DoMesAsync(2026, 12));
        Assert.Empty(await _svc.DoMesAsync(2027, 1));
    }

    [Fact]
    public async Task Vencidos_RetornaPendentesDeMesesAnterioresSemPagosNemFuturos()
    {
        NovoLancamento Em(DateOnly d, string desc, bool pago = false)
            => Despesa(TipoRepeticao.Unico, jaPago: pago) with { DataVencimento = d, Descricao = desc };

        await _svc.CriarAsync(Em(new DateOnly(2026, 9, 10), "setembro"));
        await _svc.CriarAsync(Em(new DateOnly(2026, 11, 30), "ontem"));
        await _svc.CriarAsync(Em(new DateOnly(2026, 10, 5), "pago", pago: true));
        await _svc.CriarAsync(Em(new DateOnly(2026, 12, 1), "hoje"));
        await _svc.CriarAsync(Em(new DateOnly(2026, 12, 20), "futuro"));

        var vencidos = await _svc.VencidosAsync();

        Assert.Equal(["setembro", "ontem"], vencidos.Select(l => l.Descricao).ToArray());
        Assert.All(vencidos, l => Assert.NotNull(l.Categoria));
    }

    [Fact]
    public async Task AVencer_IncluiHojeEHojeMais7_ExcluiVencidosPagosEDepois()
    {
        NovoLancamento Em(DateOnly d, string desc, bool pago = false)
            => Despesa(TipoRepeticao.Unico, jaPago: pago) with { DataVencimento = d, Descricao = desc };

        await _svc.CriarAsync(Em(new DateOnly(2026, 11, 30), "ontem"));
        await _svc.CriarAsync(Em(new DateOnly(2026, 12, 1), "hoje"));
        await _svc.CriarAsync(Em(new DateOnly(2026, 12, 8), "hoje+7"));
        await _svc.CriarAsync(Em(new DateOnly(2026, 12, 9), "hoje+8"));
        await _svc.CriarAsync(Em(new DateOnly(2026, 12, 3), "pago", pago: true));
        await _svc.CriarAsync(Em(new DateOnly(2027, 1, 3), "outro mes"));

        var aVencer = await _svc.AVencerAsync();

        Assert.Equal(["hoje", "hoje+7"], aVencer.Select(l => l.Descricao).ToArray());
        Assert.All(aVencer, l => Assert.NotNull(l.Categoria));
    }
}
