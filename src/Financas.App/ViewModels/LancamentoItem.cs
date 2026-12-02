using System.Globalization;
using Financas.Domain;
using Financas.Domain.Entidades;

namespace Financas.App.ViewModels;

/// <summary>Linha da lista de lançamentos (somente leitura).</summary>
public sealed class LancamentoItem
{
    private static readonly CultureInfo PtBr = new("pt-BR");

    /// <param name="valorTotalCompra">Total da compra parcelada (ver LancamentoService.TotaisParceladosAsync); ignorado fora do parcelado.</param>
    public LancamentoItem(Lancamento l, DateOnly hoje, string? usuarioNome = null, decimal? valorTotalCompra = null)
    {
        EhParcelado = l.RecorrenciaId is not null && l.NumeroParcela is not null;
        ValorTotal = EhParcelado ? valorTotalCompra : null;
        UsuarioNome = usuarioNome ?? "";
        Entidade = l;
        Id = l.Id;
        Tipo = l.Tipo;
        Vencimento = l.DataVencimento;
        Pago = l.Status == StatusLancamento.Pago;
        Vencido = !Pago && l.DataVencimento < hoje;
        Descricao = l.Descricao;
        RecorrenciaId = l.RecorrenciaId;
        TemRecorrencia = l.RecorrenciaId is not null;
        EhFixoMensal = TemRecorrencia && l.NumeroParcela is null;
        Parcela = l.NumeroParcela is { } n && l.Recorrencia?.TotalParcelas is { } total ? $"{n}/{total}" : null;
        CategoriaNome = l.Categoria?.Nome ?? "";
        CategoriaCor = l.Categoria?.Cor ?? "#808080";
        Valor = Pago ? l.ValorPago ?? l.Valor : l.Valor;
        ValorAssinado = l.Tipo == TipoLancamento.Recebimento ? Valor : -Valor;
        Situacao = Pago
            ? $"{(l.Tipo == TipoLancamento.Recebimento ? "Recebido" : "Pago")}{(l.DataPagamento is { } d ? $" em {d:dd/MM}" : "")}"
            : Vencido ? "Vencido" : "Pendente";
    }

    public Lancamento Entidade { get; }
    public Guid Id { get; }
    public TipoLancamento Tipo { get; }
    public DateOnly Vencimento { get; }
    public string VencimentoTexto => Vencimento.ToString("dd/MM/yyyy", PtBr);
    public string Descricao { get; }
    /// <summary>"n/N" no parcelado; nulo nos demais.</summary>
    public string? Parcela { get; }
    public bool TemRecorrencia { get; }
    public bool EhFixoMensal { get; }
    public Guid? RecorrenciaId { get; }
    /// <summary>Nome do usuário que lançou (coluna "Por").</summary>
    public string UsuarioNome { get; }
    public string CategoriaNome { get; }
    public string CategoriaCor { get; }
    public bool Pago { get; }
    public bool Vencido { get; }
    public string Situacao { get; }
    /// <summary>Valor efetivo (ValorPago nos pagos, Valor nos pendentes), sempre positivo.</summary>
    public decimal Valor { get; }
    /// <summary>Positivo para recebimento, negativo para despesa (cor verde/vermelho).</summary>
    public decimal ValorAssinado { get; }
    /// <summary>Parcela de compra parcelada ("n/N"); o fixo mensal (só ⟳) não é parcelado.</summary>
    public bool EhParcelado { get; }
    /// <summary>Total da compra parcelada (coluna "Valor total"); nulo fora do parcelado.</summary>
    public decimal? ValorTotal { get; }
    /// <summary>Ordem da coluna Situação: vencido, pendente, pago.</summary>
    public int OrdemSituacao => Vencido ? 0 : Pago ? 2 : 1;
    public bool PodeDarBaixa => !Pago;
    public bool PodeEstornar => Pago;
    public string RotuloBaixa => Tipo == TipoLancamento.Recebimento ? "Receber" : "Pagar";
    public string RotuloMarcarPago => Tipo == TipoLancamento.Recebimento ? "Marcar como recebido" : "Marcar como pago";
    public string RotuloDesfazer => Tipo == TipoLancamento.Recebimento ? "Desfazer recebimento" : "Desfazer pagamento";
}
