using Financas.Application.Abstracoes;
using Financas.Domain;
using Financas.Domain.Entidades;
using Financas.Domain.Regras;

namespace Financas.Application.Lancamentos;

/// <summary>
/// Novos dados de um lançamento. Num item com recorrência, o dia de <see cref="DataVencimento"/>
/// vira o novo DiaVencimento da regra nos escopos em lote. No Parcelado, <see cref="Valor"/> é o valor da parcela.
/// </summary>
public record AlteracaoLancamento(string Descricao, decimal Valor, Guid CategoriaId, DateOnly DataVencimento, string? Observacao);

/// <summary>
/// Edição e exclusão com escopo (spec §10.3). Regra de proteção: os escopos em lote nunca alteram
/// nem removem lançamentos pagos — nem o próprio item, quando ele está pago.
/// </summary>
public class EdicaoService(IUnitOfWorkFactory fabrica)
{
    public async Task EditarAsync(Guid id, AlteracaoLancamento a, EscopoAlteracao escopo)
    {
        var descricao = LancamentoService.ValidarDescricao(a.Descricao);
        var valor = LancamentoService.ValidarValor(a.Valor);
        var observacao = LancamentoService.NormalizarObservacao(a.Observacao);

        await using var uow = await fabrica.CriarAsync();
        var item = await ObterItemAsync(uow, id);
        await LancamentoService.ValidarCategoriaAsync(uow, a.CategoriaId, item.Tipo, item.CategoriaId);

        if (item.RecorrenciaId is null) escopo = EscopoAlteracao.SoEste;
        if (escopo != EscopoAlteracao.SoEste &&
            (a.DataVencimento.Year != item.DataVencimento.Year || a.DataVencimento.Month != item.DataVencimento.Month))
            throw new RegraNegocioException("Em alterações em lote só é possível mudar o dia do vencimento, não o mês.");

        await uow.ExecutarEmTransacaoAsync(async () =>
        {
            switch (escopo)
            {
                case EscopoAlteracao.SoEste:
                    Aplicar(item, descricao, valor, a.CategoriaId, a.DataVencimento);
                    item.Observacao = observacao;
                    break;

                case EscopoAlteracao.Todos:
                {
                    var rec = await ObterRecorrenciaAsync(uow, item.RecorrenciaId!.Value);
                    AtualizarRegra(rec, descricao, valor, a.CategoriaId, a.DataVencimento.Day);
                    foreach (var l in Pendentes(await uow.Lancamentos.DaRecorrenciaAsync(rec.Id)))
                        Aplicar(l, descricao, valor, a.CategoriaId, NoMesmoMes(l.DataVencimento, rec.DiaVencimento));
                    if (rec.Tipo == TipoRecorrencia.Parcelado && rec.DataFim is { } fimParcelas)
                    {
                        // O fim do parcelado é a última parcela, agora no novo dia.
                        rec.DataFim = NoMesmoMes(fimParcelas, rec.DiaVencimento);
                        rec.GeradoAte = rec.DataFim;
                    }
                    if (item.Status == StatusLancamento.Pendente) item.Observacao = observacao;
                    break;
                }

                case EscopoAlteracao.EsteEProximos:
                {
                    var antiga = await ObterRecorrenciaAsync(uow, item.RecorrenciaId!.Value);
                    var corte = item.DataVencimento;
                    var afetados = Pendentes(await uow.Lancamentos.DaRecorrenciaAsync(antiga.Id))
                        .Where(l => l.DataVencimento >= corte).ToList();

                    var dia = a.DataVencimento.Day;
                    var nova = new Recorrencia
                    {
                        Id = Guid.NewGuid(),
                        UsuarioId = antiga.UsuarioId,
                        Tipo = antiga.Tipo,
                        TipoLancamento = antiga.TipoLancamento,
                        DataInicio = a.DataVencimento,
                        TotalParcelas = antiga.TotalParcelas,
                        GeradoAte = antiga.GeradoAte,
                        RecorrenciaOrigemId = antiga.Id,
                        // Fixo: o fim escolhido pelo usuário continua valendo. Parcelado: o fim é a última parcela.
                        DataFim = antiga.Tipo == TipoRecorrencia.Parcelado && antiga.DataFim is { } fimParcelas
                            ? NoMesmoMes(fimParcelas, dia)
                            : antiga.DataFim
                    };
                    AtualizarRegra(nova, descricao, valor, a.CategoriaId, dia);
                    antiga.DataFim = corte.AddDays(-1);

                    uow.Recorrencias.Adicionar(nova);

                    foreach (var l in afetados)
                    {
                        // Mesmo mês garantido acima: para o próprio item isto resulta em a.DataVencimento.
                        Aplicar(l, descricao, valor, a.CategoriaId, NoMesmoMes(l.DataVencimento, dia));
                        l.RecorrenciaId = nova.Id;
                    }
                    if (item.Status == StatusLancamento.Pendente) item.Observacao = observacao;
                    break;
                }

                default:
                    throw new ArgumentOutOfRangeException(nameof(escopo), escopo, null);
            }
        });
    }

    public async Task ExcluirAsync(Guid id, EscopoAlteracao escopo)
    {
        await using var uow = await fabrica.CriarAsync();
        var item = await ObterItemAsync(uow, id);
        if (item.RecorrenciaId is null) escopo = EscopoAlteracao.SoEste;

        await uow.ExecutarEmTransacaoAsync(async () =>
        {
            switch (escopo)
            {
                case EscopoAlteracao.SoEste:
                    uow.Lancamentos.Remover(item);
                    break;

                case EscopoAlteracao.EsteEProximos:
                    await EncerrarAsync(uow, item.RecorrenciaId!.Value, item.DataVencimento);
                    break;

                case EscopoAlteracao.Todos:
                {
                    var rec = await ObterRecorrenciaAsync(uow, item.RecorrenciaId!.Value);
                    var itens = await uow.Lancamentos.DaRecorrenciaAsync(rec.Id);
                    foreach (var l in Pendentes(itens).ToList()) uow.Lancamentos.Remover(l);

                    var ultimaPaga = itens.Where(l => l.Status == StatusLancamento.Pago)
                        .Select(l => (DateOnly?)l.DataVencimento).Max();
                    rec.DataFim = ultimaPaga ?? rec.DataInicio.AddDays(-1);
                    break;
                }

                default:
                    throw new ArgumentOutOfRangeException(nameof(escopo), escopo, null);
            }
        });
    }

    /// <summary>Encerra a regra na véspera de <paramref name="aPartirDe"/> e remove as pendentes desta data em diante.</summary>
    public async Task EncerrarRepeticaoAsync(Guid recorrenciaId, DateOnly aPartirDe)
    {
        await using var uow = await fabrica.CriarAsync();
        await uow.ExecutarEmTransacaoAsync(() => EncerrarAsync(uow, recorrenciaId, aPartirDe));
    }

    private static async Task EncerrarAsync(IUnitOfWork uow, Guid recorrenciaId, DateOnly aPartirDe)
    {
        var rec = await ObterRecorrenciaAsync(uow, recorrenciaId);
        var vespera = aPartirDe.AddDays(-1);
        // Nunca estende uma regra que já terminava antes.
        rec.DataFim = rec.DataFim is { } fim && fim < vespera ? fim : vespera;
        foreach (var l in Pendentes(await uow.Lancamentos.DaRecorrenciaAsync(rec.Id)).Where(l => l.DataVencimento >= aPartirDe).ToList())
            uow.Lancamentos.Remover(l);
    }

    private static async Task<Lancamento> ObterItemAsync(IUnitOfWork uow, Guid id)
        => await uow.Lancamentos.ObterAsync(id) ?? throw new RegraNegocioException("Lançamento não encontrado.");

    private static async Task<Recorrencia> ObterRecorrenciaAsync(IUnitOfWork uow, Guid id)
        => await uow.Recorrencias.ObterAsync(id) ?? throw new RegraNegocioException("Repetição não encontrada.");

    /// <summary>Filtro da regra de proteção: só pendentes participam de operações em lote.</summary>
    private static IEnumerable<Lancamento> Pendentes(IEnumerable<Lancamento> itens)
        => itens.Where(l => l.Status == StatusLancamento.Pendente);

    private static DateOnly NoMesmoMes(DateOnly data, int dia) => Datas.NoDia(data.Year, data.Month, dia);

    private static void AtualizarRegra(Recorrencia r, string descricao, decimal valor, Guid categoriaId, int dia)
    {
        r.Descricao = descricao;
        r.Valor = valor;
        r.CategoriaId = categoriaId;
        r.DiaVencimento = dia;
    }

    private static void Aplicar(Lancamento l, string descricao, decimal valor, Guid categoriaId, DateOnly vencimento)
    {
        l.Descricao = descricao;
        l.Valor = valor;
        l.CategoriaId = categoriaId;
        l.DataVencimento = vencimento;
    }
}
