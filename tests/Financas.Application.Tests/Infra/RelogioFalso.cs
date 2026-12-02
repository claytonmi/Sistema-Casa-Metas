using Financas.Domain;

namespace Financas.Application.Tests.Infra;

public sealed class RelogioFalso(DateOnly hoje) : IRelogio
{
    public DateOnly Hoje { get; set; } = hoje;

    /// <summary>Padrão: <see cref="Hoje"/> ao meio-dia UTC.</summary>
    public DateTime? AgoraUtcFixo { get; set; }

    public DateTime AgoraUtc => AgoraUtcFixo ?? Hoje.ToDateTime(new TimeOnly(12, 0), DateTimeKind.Utc);
}
