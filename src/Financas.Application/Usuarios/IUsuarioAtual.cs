namespace Financas.Application.Usuarios;

/// <summary>Usuário em nome de quem os lançamentos novos são criados.</summary>
public interface IUsuarioAtual
{
    Guid UsuarioId { get; }
}
