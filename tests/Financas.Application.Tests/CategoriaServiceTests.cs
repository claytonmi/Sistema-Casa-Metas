using Financas.Application.Categorias;
using Financas.Application.Lancamentos;
using Financas.Application.Tests.Infra;
using Financas.Domain;

namespace Financas.Application.Tests;

public class CategoriaServiceTests : IAsyncLifetime
{
    private BancoTeste _banco = null!;
    private CategoriaService _svc = null!;
    private LancamentoService _lanc = null!;

    public async Task InitializeAsync()
    {
        _banco = await BancoTeste.CriarAsync();
        _svc = new CategoriaService(_banco.Fabrica);
        _lanc = new LancamentoService(_banco.Fabrica, new RelogioFalso(new(2026, 12, 10)), UsuarioAtualTeste.Criar(_banco.Fabrica));
    }

    public async Task DisposeAsync() => await _banco.DisposeAsync();

    [Fact]
    public async Task Excluir_CategoriaEmUso_Falha()
    {
        var cat = (await _svc.TodasAsync()).First(c => c.Tipo == TipoLancamento.Despesa);
        await _lanc.CriarAsync(new NovoLancamento(TipoLancamento.Despesa, "Luz", 10m, cat.Id, new(2026, 12, 15), TipoRepeticao.Unico));
        var ex = await Assert.ThrowsAsync<RegraNegocioException>(() => _svc.ExcluirAsync(cat.Id));
        Assert.Equal("Categoria em uso. Desative-a em vez de excluir.", ex.Message);
    }

    [Fact]
    public async Task Excluir_CategoriaUsadaSoPorRecorrencia_Falha()
    {
        var cat = (await _svc.TodasAsync()).First(c => c.Tipo == TipoLancamento.Despesa);
        await _lanc.CriarAsync(new NovoLancamento(TipoLancamento.Despesa, "Aluguel", 10m, cat.Id, new(2026, 12, 15), TipoRepeticao.FixoMensal));
        Guid lancId;
        await using (var uow = await _banco.Fabrica.CriarAsync())
            lancId = (await uow.Lancamentos.DoPeriodoAsync(new(2026, 12, 1), new(2026, 12, 31))).First().Id;
        await new EdicaoService(_banco.Fabrica).ExcluirAsync(lancId, EscopoAlteracao.Todos);
        await using (var uow = await _banco.Fabrica.CriarAsync())
            Assert.False(await uow.Lancamentos.ExisteComCategoriaAsync(cat.Id));

        var ex = await Assert.ThrowsAsync<RegraNegocioException>(() => _svc.ExcluirAsync(cat.Id));
        Assert.Equal("Categoria em uso. Desative-a em vez de excluir.", ex.Message);
    }

    [Fact]
    public async Task Excluir_CategoriaSemUso_Remove()
    {
        var id = await _svc.CriarAsync("Pets", TipoLancamento.Despesa, "#112233");
        await _svc.ExcluirAsync(id);
        Assert.DoesNotContain(await _svc.TodasAsync(), c => c.Id == id);
    }

    [Fact]
    public async Task Criar_NomeDuplicadoMesmoTipo_Falha()
    {
        await _svc.CriarAsync("Mercado Extra", TipoLancamento.Despesa, "#112233");
        var ex = await Assert.ThrowsAsync<RegraNegocioException>(
            () => _svc.CriarAsync("  mercado extra ", TipoLancamento.Despesa, "#112233"));
        Assert.Equal("Já existe uma categoria com este nome.", ex.Message);
        await _svc.CriarAsync("Mercado Extra", TipoLancamento.Recebimento, "#112233"); // outro tipo: ok
    }

    [Fact]
    public async Task Criar_NomeVazioOuCorInvalida_Falha()
    {
        Assert.Equal("Informe o nome.", (await Assert.ThrowsAsync<RegraNegocioException>(
            () => _svc.CriarAsync(" ", TipoLancamento.Despesa, "#112233"))).Message);
        Assert.Equal("Cor inválida.", (await Assert.ThrowsAsync<RegraNegocioException>(
            () => _svc.CriarAsync("X", TipoLancamento.Despesa, "vermelho"))).Message);
    }

    [Fact]
    public async Task Atualizar_PodeManterOProprioNome_MasNaoTomarOutro()
    {
        var a = await _svc.CriarAsync("Aaa", TipoLancamento.Despesa, "#112233");
        await _svc.CriarAsync("Bbb", TipoLancamento.Despesa, "#112233");
        await _svc.AtualizarAsync(a, "AAA", "#445566");
        Assert.Equal("AAA", (await _svc.TodasAsync()).Single(c => c.Id == a).Nome);
        await Assert.ThrowsAsync<RegraNegocioException>(() => _svc.AtualizarAsync(a, "bbb", "#445566"));
    }

    [Fact]
    public async Task ListarParaSelecao_IncluiCategoriaInativaDoLancamento()
    {
        var id = await _svc.CriarAsync("Antiga", TipoLancamento.Despesa, "#112233");
        await _svc.DefinirAtivaAsync(id, false);
        Assert.DoesNotContain(await _svc.ListarParaSelecaoAsync(TipoLancamento.Despesa), c => c.Id == id);
        var lista = await _svc.ListarParaSelecaoAsync(TipoLancamento.Despesa, id);
        Assert.Contains(lista, c => c.Id == id);
        Assert.Equal(lista.OrderBy(c => c.Nome, StringComparer.CurrentCultureIgnoreCase).Select(c => c.Id), lista.Select(c => c.Id));
    }

    [Fact]
    public async Task ListarParaSelecao_SemIncluir_SoAtivasDoTipo()
    {
        var lista = await _svc.ListarParaSelecaoAsync(TipoLancamento.Recebimento);
        Assert.NotEmpty(lista);
        Assert.All(lista, c => { Assert.Equal(TipoLancamento.Recebimento, c.Tipo); Assert.True(c.Ativa); });
    }
}
