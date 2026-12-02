using Financas.Domain;

namespace Financas.App.Infra;

/// <summary>Único lugar autorizado a ler a data do sistema.</summary>
public sealed class RelogioSistema : IRelogio
{
    public DateOnly Hoje => DateOnly.FromDateTime(DateTime.Now);
    public DateTime AgoraUtc => DateTime.UtcNow;
}
