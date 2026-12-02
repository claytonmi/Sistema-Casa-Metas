using Financas.Application.Abstracoes;
using Financas.Application.Usuarios;
using Financas.Domain;
using Financas.Domain.Entidades;
using Financas.Domain.Regras;

namespace Financas.Application.Lancamentos;

public class LancamentoService(IUnitOfWorkFactory fabrica, IRelogio relogio, IUsuarioAtual usuarioAtual)
{
    /// <summary>
    /// Cria o lançamento (e, se houver repetição, a regra e as ocorrências). Retorna o Id do primeiro lançamento
    /// gerado, ou <see cref="Guid.Empty"/> quando nada foi gerado agora: um fixo mensal que começa a mais de 12 meses da data atual
    /// cria só a regra, e <c>RecorrenciaService.CompletarJanelaAsync</c> gera as ocorrências quando entrarem na janela.
    /// </summary>
    public async Task<Guid> CriarAsync(NovoLancamento n)
    {
        var descricao = ValidarDescricao(n.Descricao);
        var valor = ValidarValor(n.Valor);
        if (n.Repeticao == TipoRepeticao.FixoMensal && n.DataFim is { } fim && fim < n.DataVencimento)
            throw new RegraNegocioException("A data final deve ser igual ou posterior ao vencimento.");
        if (n.Repeticao == TipoRepeticao.Parcelado)
        {
            if (n.TotalParcelas is not (>= 2 and <= 360))
                throw new RegraNegocioException("O número de parcelas deve estar entre 2 e 360.");
            if (GeradorOcorrencias.ValorBaseParcela(valor, n.TotalParcelas.Value) < 0.01m)
                throw new RegraNegocioException("O valor de cada parcela deve ser de pelo menos R$ 0,01.");
            if (n.ParcelaAtual < 1 || n.ParcelaAtual > n.TotalParcelas)
                throw new RegraNegocioException("A parcela atual deve estar entre 1 e o total de parcelas.");
        }

        await using var uow = await fabrica.CriarAsync();
        await ValidarCategoriaAsync(uow, n.CategoriaId, n.Tipo);
        var usuarioId = usuarioAtual.UsuarioId;

        var observacao = NormalizarObservacao(n.Observacao);
        var itens = new List<Lancamento>();

        await uow.ExecutarEmTransacaoAsync(async () =>
        {
            if (n.Repeticao == TipoRepeticao.Unico)
            {
                itens.Add(new Lancamento
                {
                    Id = Guid.NewGuid(),
                    UsuarioId = usuarioId,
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
                    Id = Guid.NewGuid(),
                    UsuarioId = usuarioId,
                    Tipo = fixo ? TipoRecorrencia.FixoMensal : TipoRecorrencia.Parcelado,
                    TipoLancamento = n.Tipo,
                    Descricao = descricao,
                    // Recorrencia.Valor é sempre o valor por ocorrência; no Parcelado, o da parcela base.
                    Valor = fixo ? valor : GeradorOcorrencias.ValorBaseParcela(valor, n.TotalParcelas!.Value),
                    CategoriaId = n.CategoriaId,
                    DataInicio = n.DataVencimento,
                    DiaVencimento = n.DataVencimento.Day,
                    DataFim = fixo ? n.DataFim : null,
                    TotalParcelas = fixo ? null : n.TotalParcelas
                };
                uow.Recorrencias.Adicionar(rec);

                itens.AddRange(fixo
                    ? GeradorOcorrencias.GerarFixoMensal(rec, relogio.Hoje)
                    : GeradorOcorrencias.GerarParcelas(rec, valor, n.ParcelaAtual, n.DataVencimento));
            }

            // Fixo mensal que começa depois da janela de 12 meses: só a regra é criada (zero ocorrências).
            var alemDaJanela = n.Repeticao == TipoRepeticao.FixoMensal
                && n.DataVencimento.Year * 12 + n.DataVencimento.Month > relogio.Hoje.Year * 12 + relogio.Hoje.Month + 11;
            if (itens.Count == 0 && !alemDaJanela)
                throw new RegraNegocioException("Nenhum lançamento foi gerado para o período informado.");

            foreach (var item in itens) item.Observacao = observacao;

            // Só a ocorrência que o usuário informou pode nascer paga; num fixo vencido a geração começa no mês
            // atual, e itens[0] seria uma ocorrência futura.
            if (n.JaPago && itens.Count > 0 && itens[0].DataVencimento == n.DataVencimento)
            {
                var primeiro = itens[0];
                primeiro.Status = StatusLancamento.Pago;
                primeiro.DataPagamento = primeiro.DataVencimento;
                primeiro.ValorPago = primeiro.Valor;
            }

            // Ids determinísticos: o que já existe (inclusive excluído) não é recriado.
            var existentes = await uow.Lancamentos.IdsExistentesAsync(itens.Select(i => i.Id));
            itens.RemoveAll(i => existentes.Contains(i.Id));
            uow.Lancamentos.AdicionarVarios(itens);
        });

        return itens.Count == 0 ? Guid.Empty : itens.OrderBy(i => i.DataVencimento).First().Id;
    }

    internal static string ValidarDescricao(string? descricao)
    {
        var d = descricao?.Trim() ?? "";
        if (d.Length == 0) throw new RegraNegocioException("Informe a descrição.");
        return d;
    }

    /// <summary>Arredonda para 2 casas e exige valor maior que zero.</summary>
    internal static decimal ValidarValor(decimal valor)
    {
        var v = Math.Round(valor, 2, MidpointRounding.AwayFromZero);
        if (v <= 0) throw new RegraNegocioException("O valor deve ser maior que zero.");
        return v;
    }

    internal static string? NormalizarObservacao(string? observacao)
        => string.IsNullOrWhiteSpace(observacao) ? null : observacao.Trim();

    /// <summary>
    /// A categoria deve existir, ser do mesmo tipo e estar ativa. Uma categoria inativa só é aceita
    /// quando é a <paramref name="categoriaAtualId"/> (o item já a usava antes da edição).
    /// </summary>
    internal static async Task ValidarCategoriaAsync(
        IUnitOfWork uow, Guid categoriaId, TipoLancamento tipo, Guid? categoriaAtualId = null)
    {
        var categoria = await uow.Categorias.ObterAsync(categoriaId);
        if (categoria is null || categoria.Tipo != tipo || (!categoria.Ativa && categoriaId != categoriaAtualId))
            throw new RegraNegocioException("Categoria inválida para este tipo de lançamento.");
    }

    public async Task DarBaixaAsync(Guid id, DateOnly data, decimal valorPago)
    {
        valorPago = Math.Round(valorPago, 2, MidpointRounding.AwayFromZero);
        if (valorPago <= 0) throw new RegraNegocioException("O valor pago deve ser maior que zero.");
        await using var uow = await fabrica.CriarAsync();
        var l = await uow.Lancamentos.ObterAsync(id) ?? throw new RegraNegocioException("Lançamento não encontrado.");
        if (l.Status == StatusLancamento.Pago) throw new RegraNegocioException("Este lançamento já está pago.");

        l.Intencao = IntencaoAlteracao.Normal;
        l.Status = StatusLancamento.Pago;
        l.DataPagamento = data;
        l.ValorPago = valorPago;
        await uow.SalvarAsync();
    }

    public async Task EstornarAsync(Guid id)
    {
        await using var uow = await fabrica.CriarAsync();
        var l = await uow.Lancamentos.ObterAsync(id) ?? throw new RegraNegocioException("Lançamento não encontrado.");
        if (l.Status != StatusLancamento.Pago) throw new RegraNegocioException("Este lançamento não está pago.");

        l.Intencao = IntencaoAlteracao.Estorno;
        l.Status = StatusLancamento.Pendente;
        l.DataPagamento = null;
        l.ValorPago = null;
        await uow.SalvarAsync();
    }

    public async Task<Lancamento?> ObterAsync(Guid id)
    {
        await using var uow = await fabrica.CriarAsync();
        return await uow.Lancamentos.ObterAsync(id);
    }

    /// <summary>
    /// Valor total da compra parcelada de cada parcela informada, por RecorrenciaId (lançamentos sem NumeroParcela são
    /// ignorados). Uma compra dividida por "este e os próximos" vira uma cadeia de regras (RecorrenciaOrigemId); o total
    /// é o da cadeia inteira. Duas consultas, qualquer que seja a quantidade de lançamentos. Ver <see cref="TotalDaCompra"/>.
    /// </summary>
    public async Task<Dictionary<Guid, decimal>> TotaisParceladosAsync(IEnumerable<Lancamento> lancamentos)
    {
        var pedidas = lancamentos
            .Where(l => l.NumeroParcela is not null && l.RecorrenciaId is not null)
            .Select(l => l.RecorrenciaId!.Value).ToHashSet();
        if (pedidas.Count == 0) return [];

        await using var uow = await fabrica.CriarAsync();
        var regras = (await uow.Recorrencias.ParceladasAsync()).ToDictionary(r => r.Id);
        var raizDe = new Dictionary<Guid, Guid>();
        Guid Raiz(Guid id)
        {
            if (raizDe.TryGetValue(id, out var conhecida)) return conhecida;
            var atual = id;
            // O limite protege de um ciclo (dados corrompidos).
            for (var passos = 0; passos < regras.Count &&
                 regras.TryGetValue(atual, out var r) && r.RecorrenciaOrigemId is { } origem && regras.ContainsKey(origem); passos++)
                atual = origem;
            return raizDe[id] = atual;
        }

        var raizes = pedidas.Where(regras.ContainsKey).Select(Raiz).ToHashSet();
        if (raizes.Count == 0) return [];
        var daCadeia = regras.Keys.Where(id => raizes.Contains(Raiz(id))).ToList();
        var parcelas = await uow.Lancamentos.ParcelasAsync(daCadeia);

        var totais = parcelas.GroupBy(l => Raiz(l.RecorrenciaId!.Value))
            .ToDictionary(g => g.Key, g => TotalDaCompra(regras[g.Key], g));
        return pedidas.Where(id => regras.ContainsKey(id) && totais.ContainsKey(Raiz(id)))
            .ToDictionary(id => id, id => totais[Raiz(id)]);
    }

    /// <summary>
    /// Soma das parcelas de uma compra: cada parcela existente vale o valor efetivo (o pago, se paga; senão o previsto);
    /// uma parcela excluída pelo usuário não entra; uma parcela que nunca foi gerada (compra lançada a partir da parcela N)
    /// vale o valor-base da regra <paramref name="raiz"/>.
    /// Limitação aceita: o valor total digitado não é gravado, e a sobra do arredondamento ia para a 1ª parcela. Numa
    /// compra lançada a partir da parcela N &gt; 1 essa sobra se perde (ex.: R$ 100,00 em 3 a partir da 2ª → 99,99).
    /// A diferença é de no máximo N−1 centavos e não justifica mudar o banco nem a sincronização.
    /// </summary>
    public static decimal TotalDaCompra(Recorrencia raiz, IEnumerable<Lancamento> parcelasDaCadeia)
    {
        var porNumero = parcelasDaCadeia.Where(l => l.NumeroParcela is not null)
            .GroupBy(l => l.NumeroParcela!.Value).ToList();
        var total = porNumero
            .Select(g => g.Where(l => !l.Excluido).OrderBy(l => l.Id).FirstOrDefault())
            .Sum(l => l is null ? 0m : ValorEfetivo(l));
        var quantidade = raiz.TotalParcelas ?? 0;
        var existentes = porNumero.Select(g => g.Key).ToHashSet();
        var nuncaGeradas = Enumerable.Range(1, Math.Max(quantidade, 0)).Count(n => !existentes.Contains(n));
        return total + nuncaGeradas * raiz.Valor;
    }

    private static decimal ValorEfetivo(Lancamento l) =>
        l.Status == StatusLancamento.Pago ? l.ValorPago ?? l.Valor : l.Valor;

    public async Task<List<Lancamento>> DoMesAsync(int ano, int mes)
    {
        var primeiro = new DateOnly(ano, mes, 1);
        await using var uow = await fabrica.CriarAsync();
        return await uow.Lancamentos.DoPeriodoAsync(Datas.PrimeiroDia(primeiro), Datas.UltimoDia(primeiro));
    }

    /// <summary>Pendentes com vencimento anterior a hoje, de qualquer mês (spec §10.6).</summary>
    public async Task<List<Lancamento>> VencidosAsync()
    {
        await using var uow = await fabrica.CriarAsync();
        return await uow.Lancamentos.PendentesAteAsync(relogio.Hoje.AddDays(-1));
    }

    /// <summary>Pendentes com vencimento entre hoje e hoje + 7 dias, de qualquer mês (spec §10.6).</summary>
    public async Task<List<Lancamento>> AVencerAsync()
    {
        var hoje = relogio.Hoje;
        await using var uow = await fabrica.CriarAsync();
        var ate = await uow.Lancamentos.PendentesAteAsync(hoje.AddDays(7));
        return ate.Where(l => l.Status == StatusLancamento.Pendente && l.DataVencimento >= hoje).ToList();
    }
}
