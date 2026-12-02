namespace Financas.Domain;

public interface IRelogio
{
    DateOnly Hoje { get; }
    DateTime AgoraUtc { get; }
}
