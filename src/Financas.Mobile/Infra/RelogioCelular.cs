using Financas.Domain;

namespace Financas.Mobile.Infra;

/// <summary>Relógio do aparelho: o único lugar do app que lê a hora do sistema.</summary>
public sealed class RelogioCelular : IRelogio
{
    public DateOnly Hoje => DateOnly.FromDateTime(DateTime.Now);
    public DateTime AgoraUtc => DateTime.UtcNow;
}
