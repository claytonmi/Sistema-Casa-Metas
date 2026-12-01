namespace Financas.Domain.Entidades;

public class Lancamento
{
    public int Id { get; set; }
    public TipoLancamento Tipo { get; set; }
    public string Descricao { get; set; } = "";
    public decimal Valor { get; set; }
    public int CategoriaId { get; set; }
    public Categoria? Categoria { get; set; }
    public DateOnly DataVencimento { get; set; }
    public StatusLancamento Status { get; set; }
    public DateOnly? DataPagamento { get; set; }
    public decimal? ValorPago { get; set; }
    public int? RecorrenciaId { get; set; }
    public Recorrencia? Recorrencia { get; set; }
    public int? NumeroParcela { get; set; }
    public string? Observacao { get; set; }
}
