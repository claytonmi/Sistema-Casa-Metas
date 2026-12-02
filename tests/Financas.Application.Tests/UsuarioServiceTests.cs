using Financas.Application.Lancamentos;
using Financas.Application.Tests.Infra;
using Financas.Application.Usuarios;
using Financas.Domain;

namespace Financas.Application.Tests;

public class UsuarioServiceTests : IAsyncLifetime
{
    private BancoTeste _banco = null!;
    private UsuarioService _svc = null!;

    public async Task InitializeAsync()
    {
        _banco = await BancoTeste.CriarAsync();
        await new FamiliaService(_banco.Fabrica).ConfigurarAsync("Silva", "Clayton");
        _svc = new UsuarioService(_banco.Fabrica);
    }

    public async Task DisposeAsync() => await _banco.DisposeAsync();

    [Fact]
    public async Task Adicionar_RejeitaNomeVazioOuDuplicado()
    {
        await Assert.ThrowsAsync<RegraNegocioException>(() => _svc.AdicionarAsync("   "));
        await Assert.ThrowsAsync<RegraNegocioException>(() => _svc.AdicionarAsync("clayton"));
        var id = await _svc.AdicionarAsync(" Maria ");
        Assert.Contains(await _svc.TodosAsync(false), u => u.Id == id && u.Nome == "Maria");
    }

    [Fact]
    public async Task Desativar_UltimoAtivo_Rejeita()
    {
        var unico = (await _svc.TodosAsync(false)).Single();
        await Assert.ThrowsAsync<RegraNegocioException>(() => _svc.DefinirAtivoAsync(unico.Id, false));

        var maria = await _svc.AdicionarAsync("Maria");
        await _svc.DefinirAtivoAsync(maria, false);
        Assert.Single(await _svc.TodosAsync(false));
        Assert.Equal(2, (await _svc.TodosAsync(true)).Count);
    }

    [Fact]
    public async Task Lancamento_FicaNoNomeDoUsuarioAtual()
    {
        var esposa = await _svc.AdicionarAsync("Maria");
        var atual = new UsuarioAtualService(_banco.Fabrica);
        await atual.CarregarAsync();
        await atual.DefinirAsync(esposa);

        var lanc = new LancamentoService(_banco.Fabrica, new RelogioFalso(new(2026, 12, 1)), atual);
        await using var uow = await _banco.Fabrica.CriarAsync();
        var cat = (await uow.Categorias.TodasAsync()).First(c => c.Tipo == TipoLancamento.Despesa);
        var id = await lanc.CriarAsync(new NovoLancamento(TipoLancamento.Despesa, "Luz", 10m, cat.Id, new(2026, 12, 10), TipoRepeticao.Unico));

        Assert.Equal(esposa, (await lanc.ObterAsync(id))!.UsuarioId);

        var outro = new UsuarioAtualService(_banco.Fabrica);
        await outro.CarregarAsync(); // persiste a escolha
        Assert.Equal(esposa, outro.UsuarioId);
    }

    [Fact]
    public async Task UsuarioAtual_InativoCaiNoPrimeiroAtivo()
    {
        var maria = await _svc.AdicionarAsync("Maria");
        var atual = new UsuarioAtualService(_banco.Fabrica);
        await atual.DefinirAsync(maria);
        await _svc.DefinirAtivoAsync(maria, false);
        await atual.CarregarAsync();
        Assert.NotEqual(maria, atual.UsuarioId);
    }
}
