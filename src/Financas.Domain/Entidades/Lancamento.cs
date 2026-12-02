namespace Financas.Domain.Entidades;

public class Lancamento : EntidadeSincronizavel
{
    public TipoLancamento Tipo { get; set; }
    public string Descricao { get; set; } = "";
    public decimal Valor { get; set; }
    public Guid CategoriaId { get; set; }
    public Categoria? Categoria { get; set; }
    public DateOnly DataVencimento { get; set; }
    public StatusLancamento Status { get; set; }
    public DateOnly? DataPagamento { get; set; }
    public decimal? ValorPago { get; set; }
    public Guid? RecorrenciaId { get; set; }
    public Recorrencia? Recorrencia { get; set; }
    public int? NumeroParcela { get; set; }
    public string? Observacao { get; set; }
    public Guid UsuarioId { get; set; }
    public long VersaoPagamento { get; set; }
}
