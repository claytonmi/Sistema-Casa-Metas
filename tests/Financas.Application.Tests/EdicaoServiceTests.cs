using Financas.Application.Lancamentos;
using Financas.Application.Recorrencias;
using Financas.Application.Tests.Infra;
using Financas.Domain;
using Financas.Domain.Entidades;
using Financas.Domain.Regras;

namespace Financas.Application.Tests;

/// <summary>
/// Cenário base: fixo mensal de R$ 1.000 no dia 10, hoje = 2026-12-01, ocorrências de dez/2026 a nov/2027;
/// dezembro e janeiro pagos.
/// </summary>
public class EdicaoServiceTests : IAsyncLifetime
{
    private static readonly DateOnly Hoje = new(2026, 12, 1);
    private BancoTeste _banco = null!;
    private LancamentoService _lancamentos = null!;
    private EdicaoService _svc = null!;
    private Guid _catDespesa, _catDespesa2, _catRecebimento;

    public async Task InitializeAsync()
    {
        _banco = await BancoTeste.CriarAsync();
        _lancamentos = new LancamentoService(_banco.Fabrica, new RelogioFalso(Hoje), UsuarioAtualTeste.Criar(_banco.Fabrica));
        _svc = new EdicaoService(_banco.Fabrica);
        await using var uow = await _banco.Fabrica.CriarAsync();
        var cats = await uow.Categorias.TodasAsync();
        var despesas = cats.Where(c => c.Tipo == TipoLancamento.Despesa).ToList();
        _catDespesa = despesas[0].Id;
        _catDespesa2 = despesas[1].Id;
        _catRecebimento = cats.First(c => c.Tipo == TipoLancamento.Recebimento).Id;
    }

    public async Task DisposeAsync() => await _banco.DisposeAsync();

    private static DateOnly D(int ano, int mes, int dia) => new(ano, mes, dia);

    /// <summary>Cria o fixo mensal base, paga dez e jan e devolve o id da recorrência.</summary>
    private async Task<Guid> CenarioBaseAsync()
    {
        var id = await _lancamentos.CriarAsync(new NovoLancamento(
            TipoLancamento.Despesa, "Aluguel", 1000m, _catDespesa, D(2026, 12, 10), TipoRepeticao.FixoMensal));
        var recId = (await _lancamentos.ObterAsync(id))!.RecorrenciaId!.Value;
        var itens = await ItensAsync(recId);
        await _lancamentos.DarBaixaAsync(itens[0].Id, D(2026, 12, 10), 1000m);
        await _lancamentos.DarBaixaAsync(itens[1].Id, D(2027, 1, 10), 1000m);
        return recId;
    }

    private async Task<List<Lancamento>> ItensAsync(Guid recId)
    {
        await using var uow = await _banco.Fabrica.CriarAsync();
        return await uow.Lancamentos.DaRecorrenciaAsync(recId);
    }

    private async Task<Recorrencia> RecAsync(Guid recId)
    {
        await using var uow = await _banco.Fabrica.CriarAsync();
        return (await uow.Recorrencias.ObterAsync(recId))!;
    }

    private async Task<Lancamento?> LancAsync(Guid id)
    {
        await using var uow = await _banco.Fabrica.CriarAsync();
        return await uow.Lancamentos.ObterAsync(id);
    }

    private async Task<Lancamento> DoMesAsync(Guid recId, int ano, int mes)
        => (await ItensAsync(recId)).Single(i => i.DataVencimento.Year == ano && i.DataVencimento.Month == mes);

    private static void AssertPagoOriginal(Lancamento l)
    {
        Assert.Equal(StatusLancamento.Pago, l.Status);
        Assert.Equal(1000m, l.Valor);
        Assert.Equal("Aluguel", l.Descricao);
        Assert.Equal(10, l.DataVencimento.Day);
    }

    [Fact]
    public async Task EditarSoEste_NaoAlteraRegraNemOutros()
    {
        var recId = await CenarioBaseAsync();
        var fev = await DoMesAsync(recId, 2027, 2);

        await _svc.EditarAsync(fev.Id,
            new AlteracaoLancamento("Aluguel fev", 1500m, _catDespesa2, D(2027, 2, 15), "obs"), EscopoAlteracao.SoEste);

        var editado = (await LancAsync(fev.Id))!;
        Assert.Equal("Aluguel fev", editado.Descricao);
        Assert.Equal(1500m, editado.Valor);
        Assert.Equal(_catDespesa2, editado.CategoriaId);
        Assert.Equal(D(2027, 2, 15), editado.DataVencimento);
        Assert.Equal("obs", editado.Observacao);
        Assert.Equal(recId, editado.RecorrenciaId);

        var rec = await RecAsync(recId);
        Assert.Equal("Aluguel", rec.Descricao);
        Assert.Equal(1000m, rec.Valor);
        Assert.Equal(_catDespesa, rec.CategoriaId);
        Assert.Equal(10, rec.DiaVencimento);
        Assert.Null(rec.DataFim);

        var outros = (await ItensAsync(recId)).Where(i => i.Id != fev.Id).ToList();
        Assert.Equal(11, outros.Count);
        Assert.All(outros, i => { Assert.Equal(1000m, i.Valor); Assert.Equal(10, i.DataVencimento.Day); });
    }

    [Fact]
    public async Task EditarTodos_AlteraPendentesERegra_NaoTocaPagas()
    {
        var recId = await CenarioBaseAsync();
        var mar = await DoMesAsync(recId, 2027, 3);

        await _svc.EditarAsync(mar.Id,
            new AlteracaoLancamento("Aluguel novo", 1200m, _catDespesa2, D(2027, 3, 15), null), EscopoAlteracao.Todos);

        var itens = await ItensAsync(recId);
        Assert.Equal(12, itens.Count);
        AssertPagoOriginal(itens[0]);
        AssertPagoOriginal(itens[1]);
        var pendentes = itens.Skip(2).ToList();
        Assert.Equal(10, pendentes.Count);
        Assert.All(pendentes, i =>
        {
            Assert.Equal(StatusLancamento.Pendente, i.Status);
            Assert.Equal(1200m, i.Valor);
            Assert.Equal("Aluguel novo", i.Descricao);
            Assert.Equal(_catDespesa2, i.CategoriaId);
            Assert.Equal(15, i.DataVencimento.Day);
        });
        Assert.Equal(Enumerable.Range(2, 10), pendentes.Select(i => i.DataVencimento.Month)); // fev..nov, no mês original

        var rec = await RecAsync(recId);
        Assert.Equal(1200m, rec.Valor);
        Assert.Equal("Aluguel novo", rec.Descricao);
        Assert.Equal(_catDespesa2, rec.CategoriaId);
        Assert.Equal(15, rec.DiaVencimento);
        Assert.Null(rec.DataFim);
    }

    [Fact]
    public async Task EditarEsteEProximos_DivideRegra()
    {
        var recId = await CenarioBaseAsync();
        var antigaAntes = await RecAsync(recId);
        var mar = await DoMesAsync(recId, 2027, 3);

        await _svc.EditarAsync(mar.Id,
            new AlteracaoLancamento("Aluguel reajustado", 1300m, _catDespesa, D(2027, 3, 10), null),
            EscopoAlteracao.EsteEProximos);

        var antiga = await RecAsync(recId);
        Assert.Equal(D(2027, 3, 9), antiga.DataFim);
        Assert.Equal(1000m, antiga.Valor);

        var daAntiga = await ItensAsync(recId);
        Assert.Equal(3, daAntiga.Count); // dez, jan (pagos) e fev
        AssertPagoOriginal(daAntiga[0]);
        AssertPagoOriginal(daAntiga[1]);
        Assert.Equal(1000m, daAntiga[2].Valor);
        Assert.Equal(StatusLancamento.Pendente, daAntiga[2].Status);

        var novoRecId = IdDeterministico.Divisao(recId, mar.DataVencimento);
        Assert.NotEqual(recId, novoRecId);
        var nova = await RecAsync(novoRecId);
        Assert.Equal(recId, nova.RecorrenciaOrigemId);
        Assert.Equal(TipoRecorrencia.FixoMensal, nova.Tipo);
        Assert.Equal(TipoLancamento.Despesa, nova.TipoLancamento);
        Assert.Equal(1300m, nova.Valor);
        Assert.Equal("Aluguel reajustado", nova.Descricao);
        Assert.Equal(D(2027, 3, 10), nova.DataInicio);
        Assert.Equal(10, nova.DiaVencimento);
        Assert.Equal(antigaAntes.GeradoAte, nova.GeradoAte);
        Assert.Null(nova.DataFim);

        var daNova = await ItensAsync(novoRecId);
        Assert.Equal(9, daNova.Count); // mar..nov
        Assert.Equal(D(2027, 3, 10), daNova[0].DataVencimento);
        Assert.Equal(D(2027, 11, 10), daNova[^1].DataVencimento);
        Assert.All(daNova, i => { Assert.Equal(1300m, i.Valor); Assert.Equal("Aluguel reajustado", i.Descricao); });
    }

    [Fact]
    public async Task EditarEsteEProximos_Parcelado_MantemNumeracao()
    {
        var id = await _lancamentos.CriarAsync(new NovoLancamento(
            TipoLancamento.Despesa, "TV", 1000m, _catDespesa, D(2026, 12, 10), TipoRepeticao.Parcelado, TotalParcelas: 10));
        var recId = (await LancAsync(id))!.RecorrenciaId!.Value;
        var quarta = (await ItensAsync(recId)).Single(i => i.NumeroParcela == 4);

        await _svc.EditarAsync(quarta.Id,
            new AlteracaoLancamento("TV", 150m, _catDespesa, quarta.DataVencimento, null), EscopoAlteracao.EsteEProximos);

        var antigas = await ItensAsync(recId);
        Assert.Equal(new int?[] { 1, 2, 3 }, antigas.Select(i => i.NumeroParcela));
        Assert.All(antigas, i => Assert.Equal(100m, i.Valor));
        Assert.Equal(D(2027, 3, 9), (await RecAsync(recId)).DataFim);

        var novoRecId = IdDeterministico.Divisao(recId, quarta.DataVencimento);
        Assert.NotEqual(recId, novoRecId);
        var nova = await RecAsync(novoRecId);
        Assert.Equal(TipoRecorrencia.Parcelado, nova.Tipo);
        Assert.Equal(10, nova.TotalParcelas);
        Assert.Equal(150m, nova.Valor);

        var novas = await ItensAsync(novoRecId);
        Assert.Equal(Enumerable.Range(4, 7).Select(n => (int?)n), novas.Select(i => i.NumeroParcela));
        Assert.All(novas, i => Assert.Equal(150m, i.Valor));
        Assert.Equal(novas[^1].DataVencimento, nova.DataFim);
    }

    [Fact]
    public async Task ExcluirSoEste_NaoVoltaAoCompletarJanela()
    {
        var recId = await CenarioBaseAsync();
        var abr = await DoMesAsync(recId, 2027, 4);
        var nov = await DoMesAsync(recId, 2027, 11);

        await _svc.ExcluirAsync(abr.Id, EscopoAlteracao.SoEste);
        await _svc.ExcluirAsync(nov.Id, EscopoAlteracao.SoEste);
        var relogio = new RelogioFalso(D(2027, 1, 15)); // janela passa a ir até dez/2027
        var criadas = await new RecorrenciaService(_banco.Fabrica, relogio).CompletarJanelaAsync();

        Assert.Equal(1, criadas);
        Assert.Null(await LancAsync(abr.Id));
        Assert.Null(await LancAsync(nov.Id));
        var itens = await ItensAsync(recId);
        Assert.DoesNotContain(itens, i => i.DataVencimento == D(2027, 4, 10));
        Assert.DoesNotContain(itens, i => i.DataVencimento == D(2027, 11, 10));
        Assert.Contains(itens, i => i.DataVencimento == D(2027, 12, 10));
        Assert.Null((await RecAsync(recId)).DataFim);
    }

    [Fact]
    public async Task ExcluirSoEste_RemoveMesmoPago()
    {
        var recId = await CenarioBaseAsync();
        var dez = await DoMesAsync(recId, 2026, 12);

        await _svc.ExcluirAsync(dez.Id, EscopoAlteracao.SoEste);

        Assert.Null(await LancAsync(dez.Id));
        Assert.Equal(11, (await ItensAsync(recId)).Count);
        Assert.Null((await RecAsync(recId)).DataFim);
    }

    [Fact]
    public async Task ExcluirEsteEProximos_RemovePendentesEEncerra()
    {
        var recId = await CenarioBaseAsync();
        var mar = await DoMesAsync(recId, 2027, 3);

        await _svc.ExcluirAsync(mar.Id, EscopoAlteracao.EsteEProximos);

        var itens = await ItensAsync(recId);
        Assert.Equal(new[] { D(2026, 12, 10), D(2027, 1, 10), D(2027, 2, 10) }, itens.Select(i => i.DataVencimento));
        AssertPagoOriginal(itens[0]);
        AssertPagoOriginal(itens[1]);
        Assert.Equal(D(2027, 3, 9), (await RecAsync(recId)).DataFim);
    }

    [Fact]
    public async Task ExcluirEsteEProximos_ItemPago_PreservaPagos()
    {
        var recId = await CenarioBaseAsync();
        var jan = await DoMesAsync(recId, 2027, 1);

        await _svc.ExcluirAsync(jan.Id, EscopoAlteracao.EsteEProximos);

        var itens = await ItensAsync(recId);
        Assert.Equal(2, itens.Count);
        Assert.All(itens, AssertPagoOriginal);
        Assert.Equal(D(2027, 1, 9), (await RecAsync(recId)).DataFim);
    }

    [Fact]
    public async Task ExcluirTodos_PreservaPagas()
    {
        var recId = await CenarioBaseAsync();
        var fev = await DoMesAsync(recId, 2027, 2);

        await _svc.ExcluirAsync(fev.Id, EscopoAlteracao.Todos);

        var itens = await ItensAsync(recId);
        Assert.Equal(2, itens.Count);
        Assert.All(itens, AssertPagoOriginal);
        Assert.Equal(D(2027, 1, 10), (await RecAsync(recId)).DataFim);
    }

    [Fact]
    public async Task ExcluirTodos_NenhumPago_EncerraNaVesperaDoInicio()
    {
        var id = await _lancamentos.CriarAsync(new NovoLancamento(
            TipoLancamento.Despesa, "Academia", 90m, _catDespesa, D(2026, 12, 10), TipoRepeticao.FixoMensal));
        var recId = (await LancAsync(id))!.RecorrenciaId!.Value;

        await _svc.ExcluirAsync(id, EscopoAlteracao.Todos);

        Assert.Empty(await ItensAsync(recId));
        Assert.Equal(D(2026, 12, 9), (await RecAsync(recId)).DataFim);
    }

    [Fact]
    public async Task EditarTodos_ItemPago_SoAfetaPendentes()
    {
        var recId = await CenarioBaseAsync();
        var dez = await DoMesAsync(recId, 2026, 12);

        await _svc.EditarAsync(dez.Id,
            new AlteracaoLancamento("Aluguel", 1200m, _catDespesa, D(2026, 12, 10), null), EscopoAlteracao.Todos);

        var itens = await ItensAsync(recId);
        AssertPagoOriginal(itens[0]);
        Assert.Equal(1000m, itens[0].ValorPago);
        AssertPagoOriginal(itens[1]);
        Assert.All(itens.Skip(2), i => Assert.Equal(1200m, i.Valor));
        Assert.Equal(1200m, (await RecAsync(recId)).Valor);
    }

    [Fact]
    public async Task EditarEsteEProximos_ItemPago_DivideNoVencimentoOriginalSemAlterarItem()
    {
        var recId = await CenarioBaseAsync();
        var jan = await DoMesAsync(recId, 2027, 1);

        await _svc.EditarAsync(jan.Id,
            new AlteracaoLancamento("Aluguel", 1100m, _catDespesa, D(2027, 1, 20), null), EscopoAlteracao.EsteEProximos);

        var janDepois = (await LancAsync(jan.Id))!;
        AssertPagoOriginal(janDepois);
        Assert.Equal(recId, janDepois.RecorrenciaId);
        Assert.Equal(D(2027, 1, 9), (await RecAsync(recId)).DataFim);

        Assert.Equal(2, (await ItensAsync(recId)).Count); // só dez e jan (pagos) ficam na regra antiga
        var novoRecId = (await LancDoMesAsync(2027, 2)).RecorrenciaId!.Value;
        Assert.NotEqual(recId, novoRecId);
        var novas = await ItensAsync(novoRecId);
        Assert.Equal(10, novas.Count); // fev..nov
        Assert.All(novas, i => { Assert.Equal(1100m, i.Valor); Assert.Equal(20, i.DataVencimento.Day); });
        Assert.Equal(20, (await RecAsync(novoRecId)).DiaVencimento);
    }

    private async Task<Lancamento> LancDoMesAsync(int ano, int mes)
    {
        await using var uow = await _banco.Fabrica.CriarAsync();
        var d = new DateOnly(ano, mes, 1);
        return (await uow.Lancamentos.DoPeriodoAsync(d, d.AddMonths(1).AddDays(-1))).Single();
    }

    [Fact]
    public async Task EditarUnico_EscopoTodos_TratadoComoSoEste()
    {
        var id = await _lancamentos.CriarAsync(new NovoLancamento(
            TipoLancamento.Despesa, "Farmácia", 50m, _catDespesa, D(2026, 12, 5), TipoRepeticao.Unico));

        await _svc.EditarAsync(id, new AlteracaoLancamento("Farmácia", 60.456m, _catDespesa, D(2026, 12, 6), null),
            EscopoAlteracao.Todos);

        var l = (await LancAsync(id))!;
        Assert.Equal(60.46m, l.Valor);
        Assert.Equal(D(2026, 12, 6), l.DataVencimento);
        Assert.Null(l.RecorrenciaId);
    }

    [Fact]
    public async Task Editar_CategoriaDeOutroTipo_Falha()
    {
        var recId = await CenarioBaseAsync();
        var fev = await DoMesAsync(recId, 2027, 2);

        await Assert.ThrowsAsync<RegraNegocioException>(() => _svc.EditarAsync(fev.Id,
            new AlteracaoLancamento("Aluguel", 1000m, _catRecebimento, fev.DataVencimento, null), EscopoAlteracao.Todos));
        Assert.Equal(1000m, (await RecAsync(recId)).Valor);
    }

    [Fact]
    public async Task Editar_ValorZeroOuDescricaoVazia_Falha()
    {
        var recId = await CenarioBaseAsync();
        var fev = await DoMesAsync(recId, 2027, 2);

        await Assert.ThrowsAsync<RegraNegocioException>(() => _svc.EditarAsync(fev.Id,
            new AlteracaoLancamento("Aluguel", 0.004m, _catDespesa, fev.DataVencimento, null), EscopoAlteracao.SoEste));
        await Assert.ThrowsAsync<RegraNegocioException>(() => _svc.EditarAsync(fev.Id,
            new AlteracaoLancamento("  ", 10m, _catDespesa, fev.DataVencimento, null), EscopoAlteracao.SoEste));
    }

    [Fact]
    public async Task Editar_MantemCategoriaAtualInativa()
    {
        var recId = await CenarioBaseAsync();
        var fev = await DoMesAsync(recId, 2027, 2);
        await using (var uow = await _banco.Fabrica.CriarAsync())
        {
            (await uow.Categorias.ObterAsync(_catDespesa))!.Ativa = false;
            await uow.SalvarAsync();
        }

        await _svc.EditarAsync(fev.Id,
            new AlteracaoLancamento("Aluguel", 1100m, _catDespesa, fev.DataVencimento, null), EscopoAlteracao.SoEste);
        Assert.Equal(1100m, (await LancAsync(fev.Id))!.Valor);

        await using (var uow = await _banco.Fabrica.CriarAsync())
        {
            (await uow.Categorias.ObterAsync(_catDespesa2))!.Ativa = false;
            await uow.SalvarAsync();
        }
        await Assert.ThrowsAsync<RegraNegocioException>(() => _svc.EditarAsync(fev.Id,
            new AlteracaoLancamento("Aluguel", 1100m, _catDespesa2, fev.DataVencimento, null), EscopoAlteracao.SoEste));
    }

    [Fact]
    public async Task EncerrarRepeticao_DefineDataFimERemovePendentesPosteriores()
    {
        var recId = await CenarioBaseAsync();

        await _svc.EncerrarRepeticaoAsync(recId, D(2027, 6, 1));

        var itens = await ItensAsync(recId);
        Assert.Equal(new[] { 12, 1, 2, 3, 4, 5 }, itens.Select(i => i.DataVencimento.Month));
        Assert.Equal(D(2027, 5, 31), (await RecAsync(recId)).DataFim);
    }

    [Theory]
    [InlineData(EscopoAlteracao.Todos)]
    [InlineData(EscopoAlteracao.EsteEProximos)]
    public async Task EditarEmLote_MudandoMes_Falha(EscopoAlteracao escopo)
    {
        var recId = await CenarioBaseAsync();
        var mar = await DoMesAsync(recId, 2027, 3);

        var ex = await Assert.ThrowsAsync<RegraNegocioException>(() => _svc.EditarAsync(mar.Id,
            new AlteracaoLancamento("Aluguel", 1200m, _catDespesa, D(2027, 4, 10), null), escopo));
        Assert.Equal("Em alterações em lote só é possível mudar o dia do vencimento, não o mês.", ex.Message);

        var itens = await ItensAsync(recId);
        Assert.Equal(12, itens.Count);
        Assert.All(itens, i => Assert.Equal(1000m, i.Valor));
        Assert.Equal(D(2027, 3, 10), (await LancAsync(mar.Id))!.DataVencimento);
        Assert.Null((await RecAsync(recId)).DataFim);
    }

    [Fact]
    public async Task EditarSoEste_MudandoMes_Permitido()
    {
        var recId = await CenarioBaseAsync();
        var mar = await DoMesAsync(recId, 2027, 3);

        await _svc.EditarAsync(mar.Id,
            new AlteracaoLancamento("Aluguel", 1000m, _catDespesa, D(2027, 4, 2), null), EscopoAlteracao.SoEste);

        Assert.Equal(D(2027, 4, 2), (await LancAsync(mar.Id))!.DataVencimento);
    }

    [Fact]
    public async Task EditarTodos_Parcelado_RecalculaDataFimEGeradoAte()
    {
        var id = await _lancamentos.CriarAsync(new NovoLancamento(
            TipoLancamento.Despesa, "TV", 1000m, _catDespesa, D(2026, 12, 10), TipoRepeticao.Parcelado, TotalParcelas: 10));
        var recId = (await LancAsync(id))!.RecorrenciaId!.Value;
        var quarta = (await ItensAsync(recId)).Single(i => i.NumeroParcela == 4);

        await _svc.EditarAsync(quarta.Id,
            new AlteracaoLancamento("TV", 150m, _catDespesa, D(2027, 3, 31), null), EscopoAlteracao.Todos);

        var itens = await ItensAsync(recId);
        Assert.All(itens, i => Assert.Equal(150m, i.Valor));
        Assert.Equal(Enumerable.Range(1, 10).Select(n => (int?)n), itens.Select(i => i.NumeroParcela));
        Assert.Equal(D(2027, 2, 28), itens.Single(i => i.NumeroParcela == 3).DataVencimento);
        var ultima = itens[^1].DataVencimento;
        Assert.Equal(D(2027, 9, 30), ultima);
        var rec = await RecAsync(recId);
        Assert.Equal(ultima, rec.DataFim);
        Assert.Equal(ultima, rec.GeradoAte);
        Assert.Equal(150m, rec.Valor);
    }

    [Fact]
    public async Task EditarEsteEProximos_Pendente_MudaDiaDeTodosOsProximos()
    {
        var recId = await CenarioBaseAsync();
        var mar = await DoMesAsync(recId, 2027, 3);

        await _svc.EditarAsync(mar.Id,
            new AlteracaoLancamento("Aluguel", 1000m, _catDespesa, D(2027, 3, 20), null), EscopoAlteracao.EsteEProximos);

        var novoRecId = IdDeterministico.Divisao(recId, mar.DataVencimento);
        Assert.Equal(D(2027, 3, 20), (await LancAsync(IdDeterministico.Ocorrencia(novoRecId, D(2027, 3, 20))))!.DataVencimento);
        Assert.Equal(20, (await RecAsync(novoRecId)).DiaVencimento);
        var novas = await ItensAsync(novoRecId);
        Assert.Equal(Enumerable.Range(3, 9).Select(m => D(2027, m, 20)), novas.Select(i => i.DataVencimento));
        Assert.Equal(new[] { 10, 10, 10 }, (await ItensAsync(recId)).Select(i => i.DataVencimento.Day));
    }

    [Theory]
    [InlineData(EscopoAlteracao.Todos)]
    [InlineData(EscopoAlteracao.EsteEProximos)]
    public async Task EditarEmLote_Observacao_SoNoItemEditadoPendente(EscopoAlteracao escopo)
    {
        var recId = await CenarioBaseAsync();
        var mar = await DoMesAsync(recId, 2027, 3);
        var dez = await DoMesAsync(recId, 2026, 12);

        await _svc.EditarAsync(mar.Id,
            new AlteracaoLancamento("Aluguel", 1000m, _catDespesa, mar.DataVencimento, " reajuste "), escopo);
        await _svc.EditarAsync(dez.Id,
            new AlteracaoLancamento("Aluguel", 1000m, _catDespesa, dez.DataVencimento, "pago"), escopo);

        var marFinal = escopo == EscopoAlteracao.Todos
            ? mar.Id
            : IdDeterministico.Ocorrencia(IdDeterministico.Divisao(recId, mar.DataVencimento), mar.DataVencimento);
        Assert.Equal("reajuste", (await LancAsync(marFinal))!.Observacao);
        Assert.Null((await LancAsync(dez.Id))!.Observacao); // pago: lote não altera
        var demais = (await ItensAsync(recId)).Concat(await ItensDasNovasAsync(recId)).Where(i => i.Id != marFinal);
        Assert.All(demais, i => Assert.Null(i.Observacao));
    }

    /// <summary>Lançamentos de regras criadas a partir de <paramref name="recId"/> (divisões em cadeia).</summary>
    private async Task<List<Lancamento>> ItensDasNovasAsync(Guid recId)
    {
        await using var uow = await _banco.Fabrica.CriarAsync();
        var d = D(2026, 12, 1);
        var todos = await uow.Lancamentos.DoPeriodoAsync(d, D(2027, 12, 31));
        return todos.Where(l => l.RecorrenciaId != recId).ToList();
    }

    [Fact]
    public async Task EncerrarRepeticao_DepoisDoFimAtual_NaoEstendeRegra()
    {
        var id = await _lancamentos.CriarAsync(new NovoLancamento(
            TipoLancamento.Despesa, "Curso", 200m, _catDespesa, D(2026, 12, 10), TipoRepeticao.FixoMensal,
            DataFim: D(2027, 3, 31)));
        var recId = (await LancAsync(id))!.RecorrenciaId!.Value;

        await _svc.EncerrarRepeticaoAsync(recId, D(2027, 6, 1));

        Assert.Equal(D(2027, 3, 31), (await RecAsync(recId)).DataFim);
        Assert.Equal(4, (await ItensAsync(recId)).Count);
    }

    private async Task<List<Lancamento>> ExcluidosAsync(Guid recId)
    {
        await using var uow = await _banco.Fabrica.CriarAsync();
        return (await uow.Lancamentos.AlteradosDesdeAsync(0)).Where(l => l.RecorrenciaId == recId && l.Excluido).ToList();
    }

    [Fact]
    public async Task Estornar_GravaIntencaoEstorno()
    {
        var recId = await CenarioBaseAsync();
        var dez = await DoMesAsync(recId, 2026, 12);
        Assert.Equal(IntencaoAlteracao.Normal, (await LancAsync(dez.Id))!.Intencao); // baixa

        await _lancamentos.EstornarAsync(dez.Id);

        Assert.Equal(IntencaoAlteracao.Estorno, (await LancAsync(dez.Id))!.Intencao);
    }

    [Fact]
    public async Task ExcluirSoEste_GravaIntencaoExclusao()
    {
        var recId = await CenarioBaseAsync();
        var fev = await DoMesAsync(recId, 2027, 2);

        await _svc.ExcluirAsync(fev.Id, EscopoAlteracao.SoEste);

        await using var uow = await _banco.Fabrica.CriarAsync();
        var excluido = (await uow.Lancamentos.ObterIncluindoExcluidosAsync(fev.Id))!;
        Assert.True(excluido.Excluido);
        Assert.Equal(IntencaoAlteracao.Exclusao, excluido.Intencao);
    }

    [Fact]
    public async Task EditarEmLote_GravaIntencaoEdicaoEmLoteNosAfetados()
    {
        var recId = await CenarioBaseAsync();
        var mar = await DoMesAsync(recId, 2027, 3);

        await _svc.EditarAsync(mar.Id,
            new AlteracaoLancamento("Aluguel", 1200m, _catDespesa, D(2027, 3, 15), null), EscopoAlteracao.Todos);

        var itens = await ItensAsync(recId);
        Assert.All(itens.Take(2), i => Assert.Equal(IntencaoAlteracao.Normal, i.Intencao)); // pagos: intocados
        Assert.All(itens.Skip(2), i => Assert.Equal(IntencaoAlteracao.EdicaoEmLote, i.Intencao));
    }

    [Fact]
    public async Task ExcluirEmLote_GravaIntencaoExclusaoEmLote()
    {
        var recId = await CenarioBaseAsync();
        var mar = await DoMesAsync(recId, 2027, 3);

        await _svc.ExcluirAsync(mar.Id, EscopoAlteracao.Todos);

        var excluidos = await ExcluidosAsync(recId);
        Assert.Equal(10, excluidos.Count);
        Assert.All(excluidos, l => Assert.Equal(IntencaoAlteracao.ExclusaoEmLote, l.Intencao));
        Assert.Equal(2, (await ItensAsync(recId)).Count); // os pagos continuam
    }

    [Fact]
    public async Task EsteEProximos_NovaRegraTemIdDeDivisaoEOcorrenciasMovidasTemIdsDaNovaRegra()
    {
        var recId = await CenarioBaseAsync();
        var mar = await DoMesAsync(recId, 2027, 3);

        await _svc.EditarAsync(mar.Id,
            new AlteracaoLancamento("Aluguel", 1300m, _catDespesa, D(2027, 3, 20), "obs"), EscopoAlteracao.EsteEProximos);

        var novaId = IdDeterministico.Divisao(recId, mar.DataVencimento);
        var nova = await RecAsync(novaId);
        Assert.Equal(recId, nova.RecorrenciaOrigemId);

        var excluidos = await ExcluidosAsync(recId);
        Assert.Equal(9, excluidos.Count); // mar..nov
        Assert.All(excluidos, l => Assert.Equal(IntencaoAlteracao.ExclusaoEmLote, l.Intencao));

        var novos = await ItensAsync(novaId);
        Assert.Equal(9, novos.Count);
        foreach (var l in novos)
        {
            Assert.Equal(IdDeterministico.Ocorrencia(novaId, l.DataVencimento), l.Id);
            Assert.False(l.Gerado);
            Assert.Equal(StatusLancamento.Pendente, l.Status);
            Assert.Equal(20, l.DataVencimento.Day);
            Assert.Equal(1300m, l.Valor);
            Assert.Equal(IntencaoAlteracao.EdicaoEmLote, l.Intencao);
            Assert.Equal(mar.UsuarioId, l.UsuarioId);
        }
        Assert.Equal("obs", novos[0].Observacao);
        Assert.Null(novos[1].Observacao);
        Assert.Equal(3, (await ItensAsync(recId)).Count); // dez, jan, fev
    }

    [Fact]
    public async Task EsteEProximos_Parcelado_CopiasUsamIdDeParcelaDaNovaRegra()
    {
        var id = await _lancamentos.CriarAsync(new NovoLancamento(
            TipoLancamento.Despesa, "TV", 1000m, _catDespesa, D(2026, 12, 10), TipoRepeticao.Parcelado, TotalParcelas: 10));
        var recId = (await LancAsync(id))!.RecorrenciaId!.Value;
        var quarta = (await ItensAsync(recId)).Single(i => i.NumeroParcela == 4);

        await _svc.EditarAsync(quarta.Id,
            new AlteracaoLancamento("TV", 150m, _catDespesa, quarta.DataVencimento, null), EscopoAlteracao.EsteEProximos);

        var novaId = IdDeterministico.Divisao(recId, quarta.DataVencimento);
        var novos = await ItensAsync(novaId);
        Assert.Equal(7, novos.Count);
        Assert.All(novos, l => Assert.Equal(IdDeterministico.Parcela(novaId, l.NumeroParcela!.Value), l.Id));
    }

    [Fact]
    public async Task EsteEProximos_DoisItensNoMesmoMes_NaoColidemNoId()
    {
        var recId = await CenarioBaseAsync();
        var mar = await DoMesAsync(recId, 2027, 3);
        await _svc.EditarAsync(mar.Id,
            new AlteracaoLancamento("Aluguel", 1000m, _catDespesa, D(2027, 4, 10), null), EscopoAlteracao.SoEste);
        var fev = await DoMesAsync(recId, 2027, 2);

        await _svc.EditarAsync(fev.Id,
            new AlteracaoLancamento("Aluguel", 1300m, _catDespesa, D(2027, 2, 10), null), EscopoAlteracao.EsteEProximos);

        var novaId = IdDeterministico.Divisao(recId, fev.DataVencimento);
        var novos = await ItensAsync(novaId);
        Assert.Equal(10, novos.Count); // fev..nov mais o item movido para abril
        Assert.Equal(novos.Count, novos.Select(i => i.Id).Distinct().Count());
        var abril = novos.Where(i => i.DataVencimento.Month == 4).ToList();
        Assert.Equal(2, abril.Count);
        Assert.All(abril, i => Assert.Equal(StatusLancamento.Pendente, i.Status));
        Assert.Contains(abril, i => i.Id == IdDeterministico.Ocorrencia(novaId, D(2027, 4, 10)));
    }

    [Fact]
    public async Task EdicaoEExclusaoEmLote_GravamIntencaoNaRecorrencia()
    {
        var recId = await CenarioBaseAsync();
        var mar = await DoMesAsync(recId, 2027, 3);
        Assert.Equal(IntencaoAlteracao.Normal, (await RecAsync(recId)).Intencao);

        await _svc.EditarAsync(mar.Id,
            new AlteracaoLancamento("Aluguel", 1200m, _catDespesa, D(2027, 3, 15), null), EscopoAlteracao.Todos);
        Assert.Equal(IntencaoAlteracao.EdicaoEmLote, (await RecAsync(recId)).Intencao);

        await _svc.ExcluirAsync(mar.Id, EscopoAlteracao.Todos);
        Assert.Equal(IntencaoAlteracao.ExclusaoEmLote, (await RecAsync(recId)).Intencao);
    }
}
