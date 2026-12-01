using Financas.Application.Abstracoes;
using Financas.Domain.Entidades;

namespace Financas.Application.Painel;

public class PainelService(IUnitOfWorkFactory fabrica)
{
    public async Task<List<PainelGrafico>> ObterAsync()
    {
        await using var uow = await fabrica.CriarAsync();
        return (await uow.Painel.TodosAsync()).OrderBy(p => p.Ordem).ToList();
    }

    public async Task SalvarAsync(IEnumerable<PainelGrafico> itens)
    {
        var novos = itens.Select((p, i) => new PainelGrafico
        {
            TipoGrafico = p.TipoGrafico, Visivel = p.Visivel, Tamanho = p.Tamanho, Ordem = i + 1,
        }).ToList();
        await Substituir(novos);
    }

    public Task RestaurarPadraoAsync() =>
        Substituir(PainelPadrao.Criar().Select(p => new PainelGrafico
        {
            TipoGrafico = p.TipoGrafico, Visivel = p.Visivel, Tamanho = p.Tamanho, Ordem = p.Ordem,
        }).ToList());

    private async Task Substituir(List<PainelGrafico> itens)
    {
        await using var uow = await fabrica.CriarAsync();
        uow.Painel.SubstituirTodos(itens);
        await uow.SalvarAsync();
    }
}
