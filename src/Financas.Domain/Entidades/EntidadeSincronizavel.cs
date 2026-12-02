namespace Financas.Domain.Entidades;

public abstract class EntidadeSincronizavel
{
    public Guid Id { get; set; }
    /// <summary>Momento da última alteração, em UTC.</summary>
    public DateTime AlteradoEm { get; set; }
    public Guid? AlteradoPorDispositivo { get; set; }
    public bool Excluido { get; set; }
    public long Versao { get; set; }
    /// <summary>Criado automaticamente a partir de uma recorrência.</summary>
    public bool Gerado { get; set; }
    public bool PendenteEnvio { get; set; }
    public IntencaoAlteracao Intencao { get; set; }
}
