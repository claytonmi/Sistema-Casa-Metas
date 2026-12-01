using Financas.Application.Abstracoes;
using Financas.Domain;
using Financas.Domain.Regras;

namespace Financas.Application.Recorrencias;

public class RecorrenciaService(IUnitOfWorkFactory fabrica, IRelogio relogio)
{
    /// <summary>
    /// Completa a janela de 12 meses de cada fixo mensal ativo. Retorna quantas ocorrências foram criadas.
    /// Novas ocorrências e o novo GeradoAte são gravados na mesma transação.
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
                var novas = GeradorOcorrencias.GerarFixoMensal(rec, hoje);
                if (novas.Count == 0) continue;
                uow.Lancamentos.AdicionarVarios(novas);
                criadas += novas.Count;
            }
        });

        return criadas;
    }
}
