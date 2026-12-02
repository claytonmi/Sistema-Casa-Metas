namespace Financas.Domain.Entidades;

public class Recorrencia : EntidadeSincronizavel
{
    public TipoRecorrencia Tipo { get; set; }
    public TipoLancamento TipoLancamento { get; set; }
    public string Descricao { get; set; } = "";
    public decimal Valor { get; set; }
    public Guid CategoriaId { get; set; }
    public DateOnly DataInicio { get; set; }
    public int DiaVencimento { get; set; }
    public DateOnly? DataFim { get; set; }
    public int? TotalParcelas { get; set; }
    /// <summary>Controle local: não sincroniza.</summary>
    public DateOnly? GeradoAte { get; set; }
    public Guid? RecorrenciaOrigemId { get; set; }
    public Guid UsuarioId { get; set; }
}
