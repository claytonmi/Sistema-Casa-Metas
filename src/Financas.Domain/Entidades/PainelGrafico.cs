namespace Financas.Domain.Entidades;

public class PainelGrafico
{
    public int Id { get; set; }
    public TipoGrafico TipoGrafico { get; set; }
    public bool Visivel { get; set; } = true;
    public int Ordem { get; set; }
    public TamanhoGrafico Tamanho { get; set; }
}
