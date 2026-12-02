using Financas.Application.Lancamentos;
using Financas.Application.Recorrencias;
using Financas.Application.Tests.Infra;
using Financas.Domain;
using Financas.Domain.Entidades;
using Financas.Domain.Regras;

namespace Financas.Application.Tests;

public class RecorrenciaServiceTests : IAsyncLifetime
{
    private BancoTeste _banco = null!;
    private RelogioFalso _relogio = null!;
    private LancamentoService _lancamentos = null!;
    private RecorrenciaService _svc = null!;
    private Guid _cat;

    public async Task InitializeAsync()
    {
        _banco = await BancoTeste.CriarAsync();
        _relogio = new RelogioFalso(new DateOnly(2026, 12, 1));
        _lancamentos = new LancamentoService(_banco.Fabrica, _relogio, UsuarioAtualTeste.Criar(_banco.Fabrica));
        _svc = new RecorrenciaService(_banco.Fabrica, _relogio);
        await using var uow = await _banco.Fabrica.CriarAsync();
        _cat = (await uow.Categorias.TodasAsync()).First(c => c.Tipo == TipoLancamento.Despesa).Id;
    }

    public async Task DisposeAsync() => await _banco.DisposeAsync();

    private async Task<Guid> CriarFixoAsync(DateOnly? fim = null)
    {
        var id = await _lancamentos.CriarAsync(new NovoLancamento(
            TipoLancamento.Despesa, "Aluguel", 1000m, _cat, new DateOnly(2026, 12, 10),
            TipoRepeticao.FixoMensal, fim));
        return (await _lancamentos.ObterAsync(id))!.RecorrenciaId!.Value;
    }

    private async Task<List<DateOnly>> DatasAsync(Guid recId)
    {
        await using var uow = await _banco.Fabrica.CriarAsync();
        return (await uow.Lancamentos.DaRecorrenciaAsync(recId)).Select(l => l.DataVencimento).OrderBy(d => d).ToList();
    }

    [Fact]
    public async Task CompletarJanela_UmMesDepois_GeraSoOMesNovo()
    {
        var recId = await CriarFixoAsync();
        _relogio.Hoje = new DateOnly(2027, 1, 15);

        var criadas = await _svc.CompletarJanelaAsync();

        Assert.Equal(1, criadas);
        var datas = await DatasAsync(recId);
        Assert.Equal(13, datas.Count);
        Assert.Equal(new DateOnly(2027, 12, 10), datas[^1]);
        Assert.Equal(0, await _svc.CompletarJanelaAsync()); // idempotente
    }

    [Fact]
    public async Task CompletarJanela_AposTresMesesFechado_PreencheLacunaSemDuplicar()
    {
        var recId = await CriarFixoAsync();
        _relogio.Hoje = new DateOnly(2027, 3, 1);

        var criadas = await _svc.CompletarJanelaAsync();

        Assert.Equal(3, criadas);
        var datas = await DatasAsync(recId);
        Assert.Equal(15, datas.Count);
        Assert.Equal(datas.Count, datas.Distinct().Count());
        Assert.Equal(new[] { new DateOnly(2027, 12, 10), new DateOnly(2028, 1, 10), new DateOnly(2028, 2, 10) }, datas.TakeLast(3));
    }

    [Fact]
    public async Task CompletarJanela_RecorrenciaEncerrada_NaoGera()
    {
        var recId = await CriarFixoAsync(fim: new DateOnly(2027, 2, 10));
        _relogio.Hoje = new DateOnly(2027, 6, 1);

        var criadas = await _svc.CompletarJanelaAsync();

        Assert.Equal(0, criadas);
        Assert.Equal(3, (await DatasAsync(recId)).Count);
    }

    [Fact]
    public async Task CriarFixoMensal_AlemDaJanela_CriaSoARegra_ECompletarJanelaGeraDepois()
    {
        var id = await _lancamentos.CriarAsync(new NovoLancamento(
            TipoLancamento.Despesa, "Futuro", 100m, _cat, new DateOnly(2028, 6, 10), TipoRepeticao.FixoMensal));
        Assert.Equal(Guid.Empty, id);

        await using (var uow = await _banco.Fabrica.CriarAsync())
        {
            var recs = await uow.Recorrencias.AtivasEmAsync(_relogio.Hoje);
            var rec = Assert.Single(recs);
            Assert.Null(rec.GeradoAte);
            Assert.Empty(await uow.Lancamentos.DaRecorrenciaAsync(rec.Id));
        }

        _relogio.Hoje = new DateOnly(2027, 7, 1);
        Assert.Equal(1, await _svc.CompletarJanelaAsync());
        await using var uow2 = await _banco.Fabrica.CriarAsync();
        var r = Assert.Single(await uow2.Recorrencias.AtivasEmAsync(_relogio.Hoje));
        Assert.Equal(new[] { new DateOnly(2028, 6, 10) }, await DatasAsync(r.Id));
    }

    // ---- Edição "este e os próximos" seguida de CompletarJanela (caminho principal de dados) ----

    private async Task<(Guid rec, List<Financas.Domain.Entidades.Lancamento> itens)> BaseAsync()
    {
        var recId = await CriarFixoAsync();
        await using var uow = await _banco.Fabrica.CriarAsync();
        var itens = await uow.Lancamentos.DaRecorrenciaAsync(recId);
        await _lancamentos.DarBaixaAsync(itens[0].Id, new DateOnly(2026, 12, 10), 1000m);
        await _lancamentos.DarBaixaAsync(itens[1].Id, new DateOnly(2027, 1, 10), 1000m);
        return (recId, itens);
    }

    private async Task<List<Financas.Domain.Entidades.Lancamento>> TodosAsync()
    {
        await using var uow = await _banco.Fabrica.CriarAsync();
        return (await uow.Lancamentos.DoPeriodoAsync(new DateOnly(2026, 1, 1), new DateOnly(2030, 1, 1)))
            .OrderBy(l => l.DataVencimento).ToList();
    }

    private async Task<(Guid antigaId, Guid novaId)> EditarMarcoAsync(List<Financas.Domain.Entidades.Lancamento> itens, Guid antigaId)
    {
        var marco = itens.Single(i => i.DataVencimento == new DateOnly(2027, 3, 10));
        await new EdicaoService(_banco.Fabrica).EditarAsync(marco.Id,
            new AlteracaoLancamento("Aluguel", 1300m, _cat, new DateOnly(2027, 3, 20), null), EscopoAlteracao.EsteEProximos);
        var novaId = IdDeterministico.Divisao(antigaId, marco.DataVencimento);
        return (antigaId, novaId);
    }

    [Fact]
    public async Task EditarEsteEProximos_DepoisCompletarJanela_UmaOcorrenciaPorMes_ComRegraCerta()
    {
        var (antiga, itens) = await BaseAsync();
        var (_, nova) = await EditarMarcoAsync(itens, antiga);
        Assert.NotEqual(antiga, nova);

        _relogio.Hoje = new DateOnly(2027, 3, 15);
        await _svc.CompletarJanelaAsync();

        var todos = await TodosAsync();
        var meses = todos.Select(l => (l.DataVencimento.Year, l.DataVencimento.Month)).ToList();
        var esperados = Enumerable.Range(0, 15).Select(k => new DateOnly(2026, 12, 1).AddMonths(k))
            .Select(d => (d.Year, d.Month)).ToList(); // dez/2026 .. fev/2028
        Assert.Equal(esperados, meses);

        foreach (var l in todos)
        {
            var d = l.DataVencimento;
            if (d < new DateOnly(2027, 3, 1))
            {
                Assert.Equal(antiga, l.RecorrenciaId);
                Assert.Equal(1000m, l.Valor);
                Assert.Equal(10, d.Day);
                Assert.Equal(d <= new DateOnly(2027, 1, 31) ? StatusLancamento.Pago : StatusLancamento.Pendente, l.Status);
            }
            else
            {
                Assert.Equal(nova, l.RecorrenciaId);
                Assert.Equal(1300m, l.Valor);
                Assert.Equal(20, d.Day);
                Assert.Equal(StatusLancamento.Pendente, l.Status);
            }
        }
        Assert.Contains(todos, l => l.DataVencimento == new DateOnly(2028, 2, 20) && l.RecorrenciaId == nova);
        Assert.Contains(todos, l => l.DataVencimento == new DateOnly(2027, 12, 20) && l.RecorrenciaId == nova);
    }

    [Fact]
    public async Task EditarEsteEProximos_ItemPagoDepoisDoCorte_FicaIntacto()
    {
        var (antiga, itens) = await BaseAsync();
        var maio = itens.Single(i => i.DataVencimento == new DateOnly(2027, 5, 10));
        await _lancamentos.DarBaixaAsync(maio.Id, new DateOnly(2027, 5, 10), 1000m);
        var (_, nova) = await EditarMarcoAsync(itens, antiga);

        _relogio.Hoje = new DateOnly(2027, 3, 15);
        await _svc.CompletarJanelaAsync();

        var todos = await TodosAsync();
        Assert.Equal(15, todos.Count);
        Assert.Equal(todos.Count, todos.Select(l => (l.DataVencimento.Year, l.DataVencimento.Month)).Distinct().Count());
        var m = todos.Single(l => l.Id == maio.Id);
        Assert.Equal(antiga, m.RecorrenciaId);
        Assert.Equal(1000m, m.Valor);
        Assert.Equal(new DateOnly(2027, 5, 10), m.DataVencimento);
        Assert.Equal(StatusLancamento.Pago, m.Status);
        var junho = todos.Single(l => l.DataVencimento.Month == 6 && l.DataVencimento.Year == 2027);
        Assert.Equal(nova, junho.RecorrenciaId);
        Assert.Equal(1300m, junho.Valor);
    }

    private async Task ZerarGeradoAteAsync(Guid recId)
    {
        await using var uow = await _banco.Fabrica.CriarAsync();
        (await uow.Recorrencias.ObterAsync(recId))!.GeradoAte = null;
        await uow.SalvarAsync();
    }

    [Fact]
    public async Task CompletarJanela_NaoRecriaOcorrenciaExcluida()
    {
        var recId = await CriarFixoAsync();
        var marco = (await TodosAsync()).Single(l => l.DataVencimento == new DateOnly(2027, 3, 10));
        await new EdicaoService(_banco.Fabrica).ExcluirAsync(marco.Id, EscopoAlteracao.SoEste);
        await ZerarGeradoAteAsync(recId); // como num celular que recebeu a regra

        await _svc.CompletarJanelaAsync();

        Assert.DoesNotContain(await DatasAsync(recId), d => d == new DateOnly(2027, 3, 10));
        await using var uow = await _banco.Fabrica.CriarAsync();
        var comIdDeMarco = (await uow.Lancamentos.AlteradosDesdeAsync(0)).Where(l => l.Id == marco.Id).ToList();
        Assert.Single(comIdDeMarco);
        Assert.True(comIdDeMarco[0].Excluido);
    }

    [Fact]
    public async Task OcorrenciaMovidaDeMes_NaoReapareceNaGeracao()
    {
        var recId = await CriarFixoAsync();
        var marco = (await TodosAsync()).Single(l => l.DataVencimento == new DateOnly(2027, 3, 10));
        await new EdicaoService(_banco.Fabrica).EditarAsync(marco.Id,
            new AlteracaoLancamento("Aluguel", 1000m, _cat, new DateOnly(2027, 4, 10), null), EscopoAlteracao.SoEste);
        await ZerarGeradoAteAsync(recId);

        await _svc.CompletarJanelaAsync();

        var abril = (await TodosAsync()).Where(l => l.DataVencimento.Year == 2027 && l.DataVencimento.Month == 4).ToList();
        Assert.Equal(2, abril.Count);
        Assert.Contains(abril, l => l.Id == marco.Id); // o de março, agora em abril
        Assert.Contains(abril, l => l.Id == IdDeterministico.Ocorrencia(recId, new DateOnly(2027, 4, 10)));
        Assert.DoesNotContain(await TodosAsync(), l => l.DataVencimento.Month == 3 && l.DataVencimento.Year == 2027);
    }
}
