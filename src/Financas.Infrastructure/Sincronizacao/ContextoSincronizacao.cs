using Financas.Application.Abstracoes;
using Financas.Domain;

namespace Financas.Infrastructure.Sincronizacao;

/// <summary>Contexto de sincronização do processo; o dispositivo é definido quando o app o conhece.</summary>
public class ContextoSincronizacao(PapelBanco papel) : IContextoSincronizacao
{
    public PapelBanco Papel { get; } = papel;
    public Guid? DispositivoId { get; set; }
}
