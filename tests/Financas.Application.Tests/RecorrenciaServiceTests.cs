using Financas.Application.Lancamentos;
using Financas.Application.Recorrencias;
using Financas.Application.Tests.Infra;
using Financas.Domain;

namespace Financas.Application.Tests;

public class RecorrenciaServiceTests : IAsyncLifetime
{
    private BancoTeste _banco = null!;
    private RelogioFalso _relogio = null!;
    private LancamentoService _lancamentos = null!;
    private RecorrenciaService _svc = null!;
    private int _cat;

    public async Task InitializeAsync()
    {
        _banco = await BancoTeste.CriarAsync();
        _relogio = new RelogioFalso(new DateOnly(2026, 12, 1));
        _lancamentos = new LancamentoService(_banco.Fabrica, _relogio);
        _svc = new RecorrenciaService(_banco.Fabrica, _relogio);
        await using var uow = await _banco.Fabrica.CriarAsync();
        _cat = (await uow.Categorias.TodasAsync()).First(c => c.Tipo == TipoLancamento.Despesa).Id;
    }

    public async Task DisposeAsync() => await _banco.DisposeAsync();

    private async Task<int> CriarFixoAsync(DateOnly? fim = null)
    {
        var id = await _lancamentos.CriarAsync(new NovoLancamento(
            TipoLancamento.Despesa, "Aluguel", 1000m, _cat, new DateOnly(2026, 12, 10),
            TipoRepeticao.FixoMensal, fim));
        return (await _lancamentos.ObterAsync(id))!.RecorrenciaId!.Value;
    }

    private async Task<List<DateOnly>> DatasAsync(int recId)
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
}
