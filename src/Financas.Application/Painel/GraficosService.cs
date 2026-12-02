using Financas.Application.Abstracoes;
using Financas.Domain;
using Financas.Domain.Entidades;
using Financas.Domain.Regras;

namespace Financas.Application.Painel;

public class GraficosService(IUnitOfWorkFactory fabrica)
{
    private const string CorFixos = "#3B82F6";
    private const string CorVariaveis = "#F59E0B";
    // Mesmos tons dos cartões do Início (recebido verde, gasto vermelho).
    private const string CorRecebimentos = "#2E9E5B";
    private const string CorDespesas = "#D13438";

    public async Task<List<Fatia>> PorCategoriaAsync(int ano, int mes, TipoLancamento tipo)
    {
        var itens = await CarregarMesAsync(ano, mes);
        return itens.Where(l => l.Tipo == tipo)
            .GroupBy(l => l.CategoriaId)
            .Select(g => new Fatia(g.First().Categoria!.Nome, g.Sum(Efetivo), g.First().Categoria!.Cor))
            .OrderByDescending(f => f.Valor)
            .ToList();
    }

    public async Task<List<SerieMensal>> RecebidoXGastoAsync(int ano, int mes, int meses = 6)
    {
        var ultimo = new DateOnly(ano, mes, 1);
        var primeiro = ultimo.AddMonths(-(meses - 1));
        List<Lancamento> itens;
        await using (var uow = await fabrica.CriarAsync())
            itens = await uow.Lancamentos.DoPeriodoAsync(primeiro, Datas.UltimoDia(ultimo));

        var pagos = itens.Where(l => l.Status == StatusLancamento.Pago).ToList();
        var serie = new List<SerieMensal>();
        for (var m = primeiro; m <= ultimo; m = m.AddMonths(1))
        {
            var doMes = pagos.Where(l => l.DataVencimento.Year == m.Year && l.DataVencimento.Month == m.Month).ToList();
            serie.Add(new SerieMensal(m,
                doMes.Where(l => l.Tipo == TipoLancamento.Recebimento).Sum(Efetivo),
                doMes.Where(l => l.Tipo == TipoLancamento.Despesa).Sum(Efetivo)));
        }
        return serie;
    }

    public async Task<List<PontoSaldo>> EvolucaoSaldoAsync(int ano, int mes)
    {
        var itens = await CarregarMesAsync(ano, mes);
        var dias = DateTime.DaysInMonth(ano, mes);
        var pontos = new List<PontoSaldo>(dias);
        decimal realizado = 0, previsto = 0;
        for (var d = 1; d <= dias; d++)
        {
            previsto += itens.Where(l => l.DataVencimento.Day == d).Sum(l => Sinal(l) * Efetivo(l));
            realizado += itens.Where(l => l.Status == StatusLancamento.Pago && DiaRealizado(l, ano, mes) == d)
                .Sum(l => Sinal(l) * Efetivo(l));
            pontos.Add(new PontoSaldo(d, realizado, previsto));
        }
        return pontos;
    }

    public async Task<(Totais Recebimentos, Totais Despesas)> PrevistoXRealizadoAsync(int ano, int mes)
    {
        var itens = await CarregarMesAsync(ano, mes);
        return (ResumoService.Totalizar(itens, TipoLancamento.Recebimento),
                ResumoService.Totalizar(itens, TipoLancamento.Despesa));
    }

    /// <summary>
    /// Totais REALIZADOS do mês (lançamentos pagos, pelo valor pago): os mesmos números dos cartões Recebimentos/Despesas
    /// do Início e da última coluna do "Recebido x Gasto". Ambos zero = lista vazia (estado vazio do gráfico).
    /// </summary>
    public async Task<List<Fatia>> RecebimentosXDespesasAsync(int ano, int mes)
    {
        var itens = await CarregarMesAsync(ano, mes);
        var rec = ResumoService.Totalizar(itens, TipoLancamento.Recebimento).Realizado;
        var desp = ResumoService.Totalizar(itens, TipoLancamento.Despesa).Realizado;
        if (rec == 0 && desp == 0) return [];
        return
        [
            new Fatia("Recebimentos", rec, CorRecebimentos, TipoLancamento.Recebimento),
            new Fatia("Despesas", desp, CorDespesas, TipoLancamento.Despesa),
        ];
    }

    public async Task<List<Fatia>> FixosXVariaveisAsync(int ano, int mes)
    {
        var despesas = (await CarregarMesAsync(ano, mes)).Where(l => l.Tipo == TipoLancamento.Despesa).ToList();
        if (despesas.Count == 0) return [];
        return
        [
            new Fatia("Fixos", despesas.Where(l => l.RecorrenciaId != null).Sum(Efetivo), CorFixos),
            new Fatia("Variáveis", despesas.Where(l => l.RecorrenciaId == null).Sum(Efetivo), CorVariaveis),
        ];
    }

    public async Task<List<Fatia>> MaioresDespesasAsync(int ano, int mes, int top = 5)
    {
        var itens = await CarregarMesAsync(ano, mes);
        return itens.Where(l => l.Tipo == TipoLancamento.Despesa)
            .OrderByDescending(Efetivo)
            .Take(top)
            .Select(l => new Fatia(l.Descricao, Efetivo(l), l.Categoria!.Cor))
            .ToList();
    }

    private async Task<List<Lancamento>> CarregarMesAsync(int ano, int mes)
    {
        var inicio = new DateOnly(ano, mes, 1);
        await using var uow = await fabrica.CriarAsync();
        return await uow.Lancamentos.DoPeriodoAsync(inicio, Datas.UltimoDia(inicio));
    }

    private static decimal Efetivo(Lancamento l)
        => l.Status == StatusLancamento.Pago ? l.ValorPago ?? l.Valor : l.Valor;

    private static int Sinal(Lancamento l) => l.Tipo == TipoLancamento.Recebimento ? 1 : -1;

    private static int DiaRealizado(Lancamento l, int ano, int mes)
        => l.DataPagamento is { } p && p.Year == ano && p.Month == mes ? p.Day : l.DataVencimento.Day;
}
