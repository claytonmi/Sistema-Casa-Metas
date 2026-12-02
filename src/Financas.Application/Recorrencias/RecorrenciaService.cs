using Financas.Application.Abstracoes;
using Financas.Domain;
using Financas.Domain.Regras;

namespace Financas.Application.Recorrencias;

public class RecorrenciaService(IUnitOfWorkFactory fabrica, IRelogio relogio)
{
    /// <summary>
    /// Completa a janela de 12 meses de cada fixo mensal ativo. Retorna quantas ocorrências foram criadas.
    /// Novas ocorrências e o novo GeradoAte são gravados na mesma transação. Ocorrências cujo Id já existe
    /// (inclusive excluídas ou movidas de mês) não são recriadas.
    /// </summary>
    public async Task<int> CompletarJanelaAsync()
    {
        var hoje = relogio.Hoje;
        await using var uow = await fabrica.CriarAsync();
        var criadas = 0;

        await uow.ExecutarEmTransacaoAsync(async () =>
        {
            criadas = 0;
            foreach (var rec in await uow.Recorrencias.AtivasEmAsync(hoje))
            {
                var geradas = GeradorOcorrencias.GerarFixoMensal(rec, hoje);
                if (geradas.Count == 0) continue;
                var existentes = await uow.Lancamentos.IdsExistentesAsync(geradas.Select(l => l.Id));
                var novas = geradas.Where(l => !existentes.Contains(l.Id)).ToList();
                uow.Lancamentos.AdicionarVarios(novas);
                criadas += novas.Count;
            }
        });

        return criadas;
    }
}
