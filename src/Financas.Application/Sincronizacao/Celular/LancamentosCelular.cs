using System.Globalization;
using Financas.Application.Formatacao;
using Financas.Application.Lancamentos;
using Financas.Application.Usuarios;
using Financas.Domain;
using Financas.Domain.Entidades;

namespace Financas.Application.Sincronizacao.Celular;

/// <summary>Filtros da tela Lançamentos do celular (um por vez).</summary>
public enum FiltroLancamentos { Todos, Vencidos, AVencer, Despesas, Recebimentos }

/// <summary>Ações ao tocar num lançamento.</summary>
public enum AcaoLancamento { DarBaixa, Estornar, Editar, Excluir }

/// <summary>Linha da lista do celular, já formatada (pt-BR). Mesmo texto de situação do Windows.</summary>
public sealed class ItemLancamento
{
    private static readonly CultureInfo PtBr = new("pt-BR");

    public ItemLancamento(Lancamento l, DateOnly hoje, string? usuarioNome)
    {
        Entidade = l;
        Id = l.Id;
        Tipo = l.Tipo;
        Descricao = l.Descricao;
        Vencimento = l.DataVencimento;
        Pago = l.Status == StatusLancamento.Pago;
        Vencido = !Pago && l.DataVencimento < hoje;
        TemRecorrencia = l.RecorrenciaId is not null;
        Parcela = l.NumeroParcela is { } n && l.Recorrencia?.TotalParcelas is { } total ? $"{n}/{total}" : null;
        CategoriaNome = l.Categoria?.Nome ?? "";
        CategoriaCor = string.IsNullOrWhiteSpace(l.Categoria?.Cor) ? "#808080" : l.Categoria!.Cor;
        Valor = Pago ? l.ValorPago ?? l.Valor : l.Valor;
        // Formato próprio (não "C2"): o espaço do R$ muda entre Windows e Android.
        ValorTexto = (Tipo == TipoLancamento.Recebimento ? "+ " : "− ") + "R$ " + Valor.ToString("N2", PtBr);
        VencimentoTexto = l.DataVencimento.ToString("dd/MM/yyyy", PtBr);
        Situacao = Pago
            ? $"{(Tipo == TipoLancamento.Recebimento ? "Recebido" : "Pago")}{(l.DataPagamento is { } d ? $" em {d.ToString("dd/MM", PtBr)}" : "")}"
            : Vencido ? "Vencido" : "Pendente";
        Por = string.IsNullOrWhiteSpace(usuarioNome) ? null : $"por {usuarioNome}";
    }

    public Lancamento Entidade { get; }
    public Guid Id { get; }
    public TipoLancamento Tipo { get; }
    public string Descricao { get; }
    /// <summary>"n/N" no parcelado; nulo nos demais.</summary>
    public string? Parcela { get; }
    public bool TemRecorrencia { get; }
    public DateOnly Vencimento { get; }
    public string VencimentoTexto { get; }
    public bool Pago { get; }
    public bool Vencido { get; }
    public string Situacao { get; }
    public string CategoriaNome { get; }
    /// <summary>Cor da categoria (#RRGGBB).</summary>
    public string CategoriaCor { get; }
    /// <summary>Valor efetivo (ValorPago nos pagos), sempre positivo.</summary>
    public decimal Valor { get; }
    /// <summary>"+ R$ 10,00" no recebimento, "− R$ 10,00" na despesa.</summary>
    public string ValorTexto { get; }
    /// <summary>"por {usuário}" de quem lançou; nulo se o usuário não é conhecido neste aparelho.</summary>
    public string? Por { get; }
    /// <summary>Linha de detalhe: "Vence 05/12/2026 · Pendente".</summary>
    public string Detalhe => $"Vence {VencimentoTexto} · {Situacao}";
}

/// <summary>O que o usuário pode fazer agora na tela Lançamentos.</summary>
public sealed record PermissoesLancamentos(bool PodeLancar, bool PodeEditar, bool PodeAlterar, string? Dica)
{
    public const string DicaSomenteLeitura = "Celular desvinculado: os lançamentos ficam só para consulta.";
    public const string DicaSemUsuario = "Sincronize com o computador para começar a lançar.";

    /// <summary>
    /// Desvinculado (somente leitura): nada pode ser alterado. Sem o usuário vinculado no banco local (a primeira
    /// sincronização ainda não trouxe os dados): não dá para lançar nem editar.
    /// </summary>
    public static PermissoesLancamentos Calcular(bool somenteLeitura, bool usuarioPresente) =>
        somenteLeitura ? new(false, false, false, DicaSomenteLeitura)
        : !usuarioPresente ? new(false, false, true, DicaSemUsuario)
        : new(true, true, true, null);
}

/// <summary>Resultado de uma carga da lista.</summary>
public sealed record ListaLancamentosCelular(IReadOnlyList<ItemLancamento> Itens, bool UsuarioPresente);

/// <summary>Regras de apresentação da tela Lançamentos do celular (sem MAUI, testáveis).</summary>
public static class LancamentosCelular
{
    public const string TituloEscopo = "Aplicar a quais lançamentos?";
    public const string SoEste = "Só este";
    public const string EsteEProximos = "Este e próximos";
    public const string Todos = "Todos";
    public const string AvisoPagosMantidos = "Lançamentos já pagos foram mantidos.";

    public static IReadOnlyList<(FiltroLancamentos Filtro, string Texto)> Filtros { get; } =
    [
        (FiltroLancamentos.Todos, "Todos"),
        (FiltroLancamentos.Vencidos, "Vencidos"),
        (FiltroLancamentos.AVencer, "A vencer"),
        (FiltroLancamentos.Despesas, "Despesas"),
        (FiltroLancamentos.Recebimentos, "Recebimentos"),
    ];

    /// <summary>Vencidos e A vencer valem para qualquer mês (como no Windows): a navegação de mês não se aplica.</summary>
    public static bool IgnoraMes(FiltroLancamentos filtro) => filtro is FiltroLancamentos.Vencidos or FiltroLancamentos.AVencer;

    /// <summary>Faixa acima da lista explicando o filtro de qualquer mês.</summary>
    public static string? AvisoFiltro(FiltroLancamentos filtro) => filtro switch
    {
        FiltroLancamentos.Vencidos => "Todas as contas vencidas (de qualquer mês)",
        FiltroLancamentos.AVencer => "Contas que vencem nos próximos 7 dias",
        _ => null,
    };

    public static string TextoVazio(FiltroLancamentos filtro) => filtro switch
    {
        FiltroLancamentos.Vencidos => "Nenhuma conta vencida.",
        FiltroLancamentos.AVencer => "Nenhuma conta vence nos próximos 7 dias.",
        FiltroLancamentos.Despesas => "Nenhuma despesa neste mês.",
        FiltroLancamentos.Recebimentos => "Nenhum recebimento neste mês.",
        _ => "Nenhum lançamento neste mês.",
    };

    /// <summary>"Dezembro 2026" (mesmo título do Windows).</summary>
    public static string TituloMes(int ano, int mes)
    {
        var ptBr = new CultureInfo("pt-BR");
        var nome = ptBr.DateTimeFormat.GetMonthName(mes);
        return $"{char.ToUpper(nome[0], ptBr)}{nome[1..]} {ano}";
    }

    /// <summary>Aplica o filtro sobre a lista carregada (do mês, ou de qualquer mês em Vencidos/A vencer).</summary>
    public static IReadOnlyList<ItemLancamento> Filtrar(IEnumerable<ItemLancamento> itens, FiltroLancamentos filtro) =>
        itens.Where(i => filtro switch
        {
            FiltroLancamentos.Despesas => i.Tipo == TipoLancamento.Despesa,
            FiltroLancamentos.Recebimentos => i.Tipo == TipoLancamento.Recebimento,
            FiltroLancamentos.Vencidos => i.Vencido,
            FiltroLancamentos.AVencer => !i.Pago,
            _ => true,
        }).ToList();

    /// <summary>Ações oferecidas ao tocar no item, na ordem do menu. Vazia em somente leitura.</summary>
    public static IReadOnlyList<(AcaoLancamento Acao, string Texto)> Acoes(ItemLancamento item, PermissoesLancamentos p)
    {
        var acoes = new List<(AcaoLancamento, string)>();
        if (p.PodeAlterar && !item.Pago) acoes.Add((AcaoLancamento.DarBaixa, "Dar baixa"));
        if (p.PodeAlterar && item.Pago) acoes.Add((AcaoLancamento.Estornar, "Estornar"));
        if (p.PodeEditar) acoes.Add((AcaoLancamento.Editar, "Editar"));
        if (p.PodeAlterar) acoes.Add((AcaoLancamento.Excluir, "Excluir"));
        return acoes;
    }

    public static AcaoLancamento? LerAcao(IReadOnlyList<(AcaoLancamento Acao, string Texto)> acoes, string? escolha) =>
        acoes.Where(a => a.Texto == escolha).Select(a => (AcaoLancamento?)a.Acao).FirstOrDefault();

    /// <summary>Editar e excluir perguntam o escopo só quando o item se repete (fixo mensal ou parcelado).</summary>
    public static bool PerguntaEscopo(ItemLancamento item, AcaoLancamento acao) =>
        item.TemRecorrencia && acao is AcaoLancamento.Editar or AcaoLancamento.Excluir;

    /// <summary>Texto da pergunta de escopo: lembra que os já pagos não mudam nos escopos em lote.</summary>
    public static string MensagemEscopo(AcaoLancamento acao) => acao == AcaoLancamento.Excluir
        ? "Este lançamento se repete. Em \"Este e próximos\" e \"Todos\", os já pagos não são excluídos."
        : "Este lançamento se repete. Em \"Este e próximos\" e \"Todos\", os já pagos não são alterados.";

    public static IReadOnlyList<string> OpcoesEscopo { get; } = [SoEste, EsteEProximos, Todos];

    public static EscopoAlteracao? LerEscopo(string? escolha) => escolha switch
    {
        SoEste => EscopoAlteracao.SoEste,
        EsteEProximos => EscopoAlteracao.EsteEProximos,
        Todos => EscopoAlteracao.Todos,
        _ => null,
    };

    /// <summary>Exclusão em lote nunca remove pagos: avisa quando o item tocado era um deles.</summary>
    public static string? AvisoAposExcluir(ItemLancamento item, EscopoAlteracao escopo) =>
        item.Pago && escopo != EscopoAlteracao.SoEste ? AvisoPagosMantidos : null;
}

/// <summary>Validações e textos do formulário de lançamento e da baixa (mesmas mensagens do Windows).</summary>
public static class FormularioLancamentoCelular
{
    private static readonly CultureInfo PtBr = new("pt-BR");

    public const string MensagemValorInvalido = "Valor inválido. Exemplo: 1.234,56";

    public static string? ErroValor(string? texto) =>
        (texto ?? "").Trim().Length > 0 && !ValorParser.TryParse(texto, out _) ? MensagemValorInvalido : null;

    public static string? ErroParcelas(string? totalTexto, string? atualTexto)
    {
        if (!int.TryParse(totalTexto?.Trim(), NumberStyles.None, PtBr, out var total) || total is < 2 or > 360)
            return "O total de parcelas deve estar entre 2 e 360.";
        if (!int.TryParse(atualTexto?.Trim(), NumberStyles.None, PtBr, out var atual) || atual < 1 || atual > total)
            return "A parcela atual deve estar entre 1 e o total.";
        return null;
    }

    /// <summary>"Já pago" acompanha a data ao cadastrar: hoje ou passado marca, futuro desmarca.</summary>
    public static bool JaPagoSugerido(DateOnly vencimento, DateOnly hoje) => vencimento <= hoje;

    public static TipoRepeticao RepeticaoDe(Lancamento l) =>
        l.RecorrenciaId is null ? TipoRepeticao.Unico
        : l.NumeroParcela is null ? TipoRepeticao.FixoMensal : TipoRepeticao.Parcelado;

    public static string RotuloValor(TipoRepeticao repeticao, bool novo) =>
        repeticao == TipoRepeticao.Parcelado ? (novo ? "Valor total (R$)" : "Valor da parcela (R$)") : "Valor (R$)";

    public static string RotuloJaPago(TipoLancamento tipo) => tipo == TipoLancamento.Recebimento ? "Já recebido" : "Já pago";

    public static string? AvisoEscopo(EscopoAlteracao escopo) => escopo == EscopoAlteracao.SoEste ? null
        : "Em alterações em lote só o dia do vencimento pode mudar (o mês é mantido). Lançamentos já pagos não são alterados.";

    public static string ValorParaEdicao(decimal valor) => valor.ToString("N2", PtBr);

    public static string RotuloDataBaixa(TipoLancamento tipo) =>
        tipo == TipoLancamento.Recebimento ? "Data do recebimento" : "Data do pagamento";

    public static string RotuloValorBaixa(TipoLancamento tipo) =>
        tipo == TipoLancamento.Recebimento ? "Valor recebido (R$)" : "Valor pago (R$)";
}

/// <summary>
/// Carrega a lista do celular: o mês exibido, ou os vencidos / a vencer de qualquer mês, com o nome de quem lançou.
/// Também informa se o usuário vinculado já está no banco local (sem ele não dá para lançar).
/// </summary>
public sealed class ConsultaLancamentosCelular(
    LancamentoService lancamentos, UsuarioService usuarios, IRelogio relogio, UsuarioVinculado vinculado)
{
    public async Task<ListaLancamentosCelular> CarregarAsync(int ano, int mes, FiltroLancamentos filtro)
    {
        var lista = filtro switch
        {
            FiltroLancamentos.Vencidos => await lancamentos.VencidosAsync(),
            FiltroLancamentos.AVencer => await lancamentos.AVencerAsync(),
            _ => await lancamentos.DoMesAsync(ano, mes),
        };
        var todos = await usuarios.TodosAsync(true);
        var nomes = todos.ToDictionary(u => u.Id, u => u.Nome);
        var hoje = relogio.Hoje;
        var itens = lista.Select(l => new ItemLancamento(l, hoje, nomes.GetValueOrDefault(l.UsuarioId)));
        var presente = vinculado.Definido && nomes.ContainsKey(vinculado.UsuarioId);
        return new ListaLancamentosCelular(LancamentosCelular.Filtrar(itens, filtro), presente);
    }
}
