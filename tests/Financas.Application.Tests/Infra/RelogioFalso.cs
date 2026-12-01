using Financas.Domain;

namespace Financas.Application.Tests.Infra;

public sealed class RelogioFalso(DateOnly hoje) : IRelogio
{
    public DateOnly Hoje { get; set; } = hoje;
}
