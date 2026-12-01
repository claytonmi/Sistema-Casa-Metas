namespace Financas.Domain.Entidades;

public class Recorrencia
{
    public int Id { get; set; }
    public TipoRecorrencia Tipo { get; set; }
    public TipoLancamento TipoLancamento { get; set; }
    public string Descricao { get; set; } = "";
    public decimal Valor { get; set; }
    public int CategoriaId { get; set; }
    public DateOnly DataInicio { get; set; }
    public int DiaVencimento { get; set; }
    public DateOnly? DataFim { get; set; }
    public int? TotalParcelas { get; set; }
    public DateOnly? GeradoAte { get; set; }
    public int? RecorrenciaOrigemId { get; set; }
}
