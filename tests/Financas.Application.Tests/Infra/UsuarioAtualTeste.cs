using Financas.Application.Abstracoes;
using Financas.Application.Usuarios;

namespace Financas.Application.Tests.Infra;

public static class UsuarioAtualTeste
{
    /// <summary>UsuarioAtualService já carregado (o primeiro usuário ativo do banco).</summary>
    public static UsuarioAtualService Criar(IUnitOfWorkFactory fabrica)
    {
        var svc = new UsuarioAtualService(fabrica);
        svc.CarregarAsync().GetAwaiter().GetResult();
        return svc;
    }
}
