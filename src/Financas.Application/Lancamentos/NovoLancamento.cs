using Financas.Domain;

namespace Financas.Application.Lancamentos;

public enum TipoRepeticao { Unico, FixoMensal, Parcelado }

/// <summary>Dados para criar um lançamento. No Parcelado, <see cref="Valor"/> é o valor total.</summary>
public record NovoLancamento(
    TipoLancamento Tipo,
    string Descricao,
    decimal Valor,
    Guid CategoriaId,
    DateOnly DataVencimento,
    TipoRepeticao Repeticao,
    DateOnly? DataFim = null,
    int? TotalParcelas = null,
    int ParcelaAtual = 1,
    bool JaPago = false,
    string? Observacao = null);
