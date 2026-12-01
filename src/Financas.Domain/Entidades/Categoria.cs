namespace Financas.Domain.Entidades;

public class Categoria
{
    public int Id { get; set; }
    public string Nome { get; set; } = "";
    public TipoLancamento Tipo { get; set; }
    /// <summary>Cor no formato #RRGGBB.</summary>
    public string Cor { get; set; } = "";
    public bool Ativa { get; set; } = true;
}
