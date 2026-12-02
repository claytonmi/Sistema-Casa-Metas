namespace Financas.Domain.Entidades;

public class Usuario : EntidadeSincronizavel
{
    public string Nome { get; set; } = "";
    public bool Ativo { get; set; } = true;
}
