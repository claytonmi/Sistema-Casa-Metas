using Financas.Domain;

namespace Financas.Application.Abstracoes;

/// <summary>Quem está gravando: o papel do banco (PC ou celular) e o dispositivo local.</summary>
public interface IContextoSincronizacao
{
    PapelBanco Papel { get; }
    Guid? DispositivoId { get; }
}
