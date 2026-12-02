using Financas.Application.Lancamentos;
using Financas.Application.Painel;
using Financas.Application.Tests.Infra;
using Financas.Domain;
using Financas.Domain.Entidades;

namespace Financas.Application.Tests;

/// <summary>Dados de dezembro/2026 compartilhados pelos testes do painel (hoje = 2026-12-10).</summary>
public abstract class PainelTestesBase : IAsyncLifetime
{
    protected static readonly DateOnly Hoje = new(2026, 12, 10);
    protected BancoTeste Banco = null!;
    protected LancamentoService Lancamentos = null!;
    protected ResumoService Resumo = null!;
    protected GraficosService Graficos = null!;
    protected List<Categoria> Despesas = null!, Recebimentos = null!;

    public async Task InitializeAsync()
    {
        Banco = await BancoTeste.CriarAsync();
        var relogio = new RelogioFalso(Hoje);
        Lancamentos = new LancamentoService(Banco.Fabrica, relogio, UsuarioAtualTeste.Criar(Banco.Fabrica));
        Resumo = new ResumoService(Banco.Fabrica, relogio);
        Graficos = new GraficosService(Banco.Fabrica);
        await using (var uow = await Banco.Fabrica.CriarAsync())
        {
            var cats = await uow.Categorias.TodasAsync();
            Despesas = cats.Where(c => c.Tipo == TipoLancamento.Despesa).ToList();
            Recebimentos = cats.Where(c => c.Tipo == TipoLancamento.Recebimento).ToList();
        }

        await Criar(TipoLancamento.Recebimento, "Salário", 6000m, Recebimentos[0], new(2026, 12, 1), (new(2026, 12, 1), 6000m));
        await Criar(TipoLancamento.Recebimento, "Freela", 500m, Recebimentos[1], new(2026, 12, 20));
        await Criar(TipoLancamento.Despesa, "Aluguel", 1800m, Despesas[0], new(2026, 12, 5), (new(2026, 12, 5), 1800m));
        await Criar(TipoLancamento.Despesa, "Mercado", 400m, Despesas[1], new(2026, 12, 8), (new(2026, 12, 8), 432.90m));
        await Criar(TipoLancamento.Despesa, "Luz", 200m, Despesas[2], new(2026, 12, 3));
        await Criar(TipoLancamento.Despesa, "Internet", 100m, Despesas[2], new(2026, 12, 15));
        await Criar(TipoLancamento.Despesa, "Parcela", 50m, Despesas[2], new(2026, 11, 20));
    }

    public async Task DisposeAsync() => await Banco.DisposeAsync();

    protected async Task<Guid> Criar(TipoLancamento tipo, string desc, decimal valor, Categoria cat, DateOnly venc,
        (DateOnly Data, decimal Valor)? pago = null, TipoRepeticao rep = TipoRepeticao.Unico)
    {
        var id = await Lancamentos.CriarAsync(new NovoLancamento(tipo, desc, valor, cat.Id, venc, rep));
        if (pago is { } p) await Lancamentos.DarBaixaAsync(id, p.Data, p.Valor);
        return id;
    }
}
