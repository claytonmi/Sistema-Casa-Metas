using Financas.Application.Abstracoes;
using Financas.Domain;
using Financas.Domain.Entidades;
using Financas.Domain.Regras;

namespace Financas.Application.Painel;

public class ResumoService(IUnitOfWorkFactory fabrica, IRelogio relogio)
{
    public async Task<ResumoMes> DoMesAsync(int ano, int mes)
    {
        var inicio = new DateOnly(ano, mes, 1);
        List<Lancamento> itens;
        await using (var uow = await fabrica.CriarAsync())
            itens = await uow.Lancamentos.DoPeriodoAsync(inicio, Datas.UltimoDia(inicio));

        var rec = Totalizar(itens, TipoLancamento.Recebimento);
        var desp = Totalizar(itens, TipoLancamento.Despesa);
        var saldo = new Totais(rec.Realizado - desp.Realizado, rec.Previsto - desp.Previsto);
        var ultimos = itens.OrderByDescending(l => l.Id).Take(5).ToList();
        return new ResumoMes(rec, desp, saldo, ultimos);
    }

    public async Task<Alertas> AlertasAsync()
    {
        var hoje = relogio.Hoje;
        List<Lancamento> pendentes;
        await using (var uow = await fabrica.CriarAsync())
            pendentes = await uow.Lancamentos.PendentesAteAsync(hoje.AddDays(7));

        var vencidas = pendentes.Where(l => l.Status == StatusLancamento.Pendente && l.DataVencimento < hoje).ToList();
        var aVencer = pendentes.Where(l => l.Status == StatusLancamento.Pendente && l.DataVencimento >= hoje).ToList();
        return new Alertas(vencidas.Count, vencidas.Sum(l => l.Valor), aVencer.Count, aVencer.Sum(l => l.Valor));
    }

    /// <summary>Realizado = soma do pago; previsto = realizado + pendentes (spec 10.5).</summary>
    internal static Totais Totalizar(IEnumerable<Lancamento> itens, TipoLancamento tipo)
    {
        var doTipo = itens.Where(l => l.Tipo == tipo).ToList();
        var realizado = doTipo.Where(l => l.Status == StatusLancamento.Pago).Sum(l => l.ValorPago ?? l.Valor);
        var pendente = doTipo.Where(l => l.Status == StatusLancamento.Pendente).Sum(l => l.Valor);
        return new Totais(realizado, realizado + pendente);
    }
}
