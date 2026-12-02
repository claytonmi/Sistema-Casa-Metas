namespace Financas.Domain.Entidades;

/// <summary>Celular vinculado ao PC. Existe só no PC e não sincroniza.</summary>
public class Dispositivo
{
    public Guid Id { get; set; }
    public Guid UsuarioId { get; set; }
    public string Nome { get; set; } = "";
    public DateTime VinculadoEm { get; set; }
    public DateTime? UltimaSincronizacao { get; set; }
    public bool Revogado { get; set; }
}
