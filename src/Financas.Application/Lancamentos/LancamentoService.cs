using Financas.Application.Abstracoes;
using Financas.Domain;
using Financas.Domain.Entidades;
using Financas.Domain.Regras;

namespace Financas.Application.Lancamentos;

public class LancamentoService(IUnitOfWorkFactory fabrica, IRelogio relogio)
{
    public async Task<int> CriarAsync(NovoLancamento n)
    {
        var valor = Math.Round(n.Valor, 2, MidpointRounding.AwayFromZero);
        var descricao = n.Descricao?.Trim() ?? "";
        if (descricao.Length == 0) throw new RegraNegocioException("Informe a descrição.");
        if (valor <= 0) throw new RegraNegocioException("O valor deve ser maior que zero.");
        if (n.Repeticao == TipoRepeticao.FixoMensal && n.DataFim is { } fim && fim < n.DataVencimento)
            throw new RegraNegocioException("A data final deve ser igual ou posterior ao vencimento.");
        if (n.Repeticao == TipoRepeticao.Parcelado)
        {
            if (n.TotalParcelas is not (>= 2 and <= 360))
                throw new RegraNegocioException("O número de parcelas deve estar entre 2 e 360.");
            if (n.ParcelaAtual < 1 || n.ParcelaAtual > n.TotalParcelas)
                throw new RegraNegocioException("A parcela atual deve estar entre 1 e o total de parcelas.");
        }

        await using var uow = await fabrica.CriarAsync();
        var categoria = await uow.Categorias.ObterAsync(n.CategoriaId);
        if (categoria is null || !categoria.Ativa || categoria.Tipo != n.Tipo)
            throw new RegraNegocioException("Categoria inválida para este tipo de lançamento.");

        var observacao = string.IsNullOrWhiteSpace(n.Observacao) ? null : n.Observacao.Trim();
        var itens = new List<Lancamento>();

        await uow.ExecutarEmTransacaoAsync(async () =>
        {
            if (n.Repeticao == TipoRepeticao.Unico)
            {
                itens.Add(new Lancamento
                {
                    Tipo = n.Tipo,
                    Descricao = descricao,
                    Valor = valor,
                    CategoriaId = n.CategoriaId,
                    DataVencimento = n.DataVencimento,
                    Status = StatusLancamento.Pendente
                });
            }
            else
            {
                var fixo = n.Repeticao == TipoRepeticao.FixoMensal;
                var rec = new Recorrencia
                {
                    Tipo = fixo ? TipoRecorrencia.FixoMensal : TipoRecorrencia.Parcelado,
                    TipoLancamento = n.Tipo,
                    Descricao = descricao,
                    Valor = valor,
                    CategoriaId = n.CategoriaId,
                    DataInicio = n.DataVencimento,
                    DiaVencimento = n.DataVencimento.Day,
                    DataFim = fixo ? n.DataFim : null,
                    TotalParcelas = fixo ? null : n.TotalParcelas
                };
                uow.Recorrencias.Adicionar(rec);
                await uow.SalvarAsync(); // gera rec.Id para a FK dos lançamentos

                itens.AddRange(fixo
                    ? GeradorOcorrencias.GerarFixoMensal(rec, relogio.Hoje)
                    : GeradorOcorrencias.GerarParcelas(rec, valor, n.ParcelaAtual, n.DataVencimento));
            }

            if (itens.Count == 0)
                throw new RegraNegocioException("Nenhum lançamento foi gerado para o período informado.");

            foreach (var item in itens) item.Observacao = observacao;

            if (n.JaPago && itens.Count > 0)
            {
                var primeiro = itens[0];
                primeiro.Status = StatusLancamento.Pago;
                primeiro.DataPagamento = primeiro.DataVencimento;
                primeiro.ValorPago = primeiro.Valor;
            }

            uow.Lancamentos.AdicionarVarios(itens);
        });

        return itens.OrderBy(i => i.DataVencimento).First().Id;
    }

    public async Task DarBaixaAsync(int id, DateOnly data, decimal valorPago)
    {
        valorPago = Math.Round(valorPago, 2, MidpointRounding.AwayFromZero);
        if (valorPago <= 0) throw new RegraNegocioException("O valor pago deve ser maior que zero.");
        await using var uow = await fabrica.CriarAsync();
        var l = await uow.Lancamentos.ObterAsync(id) ?? throw new RegraNegocioException("Lançamento não encontrado.");
        if (l.Status == StatusLancamento.Pago) throw new RegraNegocioException("Este lançamento já está pago.");

        l.Status = StatusLancamento.Pago;
        l.DataPagamento = data;
        l.ValorPago = valorPago;
        await uow.SalvarAsync();
    }

    public async Task EstornarAsync(int id)
    {
        await using var uow = await fabrica.CriarAsync();
        var l = await uow.Lancamentos.ObterAsync(id) ?? throw new RegraNegocioException("Lançamento não encontrado.");
        if (l.Status != StatusLancamento.Pago) throw new RegraNegocioException("Este lançamento não está pago.");

        l.Status = StatusLancamento.Pendente;
        l.DataPagamento = null;
        l.ValorPago = null;
        await uow.SalvarAsync();
    }

    public async Task<Lancamento?> ObterAsync(int id)
    {
        await using var uow = await fabrica.CriarAsync();
        return await uow.Lancamentos.ObterAsync(id);
    }

    public async Task<List<Lancamento>> DoMesAsync(int ano, int mes)
    {
        var primeiro = new DateOnly(ano, mes, 1);
        await using var uow = await fabrica.CriarAsync();
        return await uow.Lancamentos.DoPeriodoAsync(Datas.PrimeiroDia(primeiro), Datas.UltimoDia(primeiro));
    }
}
